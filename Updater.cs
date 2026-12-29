using System.ComponentModel;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace Vitrola;

/// <summary>Procura, baixa e instala o release mais novo do GitHub.</summary>
public static class Updater
{
    public sealed record Release(Version Version, string Url, long Size, string Sha256);

    private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(6), StallTimeout = TimeSpan.FromSeconds(30);

    private static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Vitrola", "atualizacao");

    public static Version Current { get; } = Normalize(typeof(Updater).Assembly.GetName().Version!);

    private static readonly HttpClient Http = CreateClient(); // depois de Current, que ele usa

    /// <summary>Só a cópia feita pelo instalador ({app}\programa, com o desinstalador ao lado) se atualiza.</summary>
    public static bool IsInstalled { get; } =
        File.Exists(Path.Combine(AppContext.BaseDirectory, "..", "unins000.exe"));

    /// <summary>O release mais novo, ou nulo se este já é o atual.</summary>
    public static async Task<Release?> FindAsync(CancellationToken ct)
    {
        CleanUp();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(CheckTimeout);

        var feed = typeof(Updater).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(a => a.Key == "UrlAtualizacao").Value;
        using var doc = JsonDocument.Parse(await Http.GetStringAsync(feed, timeout.Token));
        var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var parsed) || Normalize(parsed) is var version && version <= Current) return null;

        foreach (var asset in doc.RootElement.GetProperty("assets").EnumerateArray())
        {
            if (asset.GetProperty("name").GetString()?.EndsWith("-instalador.exe", StringComparison.OrdinalIgnoreCase) != true) continue;
            // Sem o hash calculado pelo GitHub não há como conferir o arquivo: não atualiza.
            if (!asset.TryGetProperty("digest", out var d) || d.GetString() is not { } digest || !digest.StartsWith("sha256:")) continue;
            return new Release(version, asset.GetProperty("browser_download_url").GetString()!, asset.GetProperty("size").GetInt64(), digest[7..]);
        }
        return null;
    }

    /// <summary>Baixa o instalador, confere o hash e devolve o caminho.</summary>
    public static async Task<string> DownloadAsync(Release release, Action<double> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Folder);
        var path = Path.Combine(Folder, $"Vitrola-{release.Version}-instalador.exe");
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stall.CancelAfter(StallTimeout);

        using var response = await Http.GetAsync(release.Url, HttpCompletionOption.ResponseHeadersRead, stall.Token);
        response.EnsureSuccessStatusCode();
        await using (var source = await response.Content.ReadAsStreamAsync(stall.Token))
        await using (var target = File.Create(path))
        {
            var buffer = new byte[128 * 1024];
            long done = 0;
            for (int read; (read = await source.ReadAsync(buffer, stall.Token)) > 0;)
            {
                stall.CancelAfter(StallTimeout); // o limite é por trecho parado, não pelo download inteiro
                await target.WriteAsync(buffer.AsMemory(0, read), stall.Token);
                done += read;
                if (release.Size > 0) progress(Math.Min(1, (double)done / release.Size));
            }
        }

        await using var file = File.OpenRead(path);
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(file, ct));
        if (!hash.Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("O instalador baixado não confere com o publicado.");
        return path;
    }

    /// <summary>Instalado para todos os usuários, como até a 0.2.2: atualizar pede administrador, e o instalador passa o app para a pasta do usuário.</summary>
    public static bool IsAllUsersInstall { get; } = AppContext.BaseDirectory.StartsWith(
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + "\\", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Roda o instalador oculto. Ele extrai a versão nova ao lado desta, informando a porcentagem.
    /// True: só falta trocar as pastas, e o app deve fechar já (o instalador o reabre).
    /// False: a permissão foi recusada ou ele falhou, e o app segue na versão atual.
    /// </summary>
    public static async Task<bool> InstallAsync(string installer, string reopenArgs, Action<double> progress)
    {
        var app = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
        var percentFile = Path.Combine(Folder, "progresso");
        Instance.ReleaseRunning(); // senão o instalador pediria para fechar o app
        try
        {
            using var setup = Process.Start(new ProcessStartInfo(installer)
            {
                UseShellExecute = true,
                WorkingDirectory = Folder, // herdar a pasta do app a deixaria presa
                Arguments = $"/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /ATUALIZAR=2 /PROGRESSO=\"{percentFile}\" " +
                            $"{(IsAllUsersInstall ? "/ALLUSERS" : "/CURRENTUSER")} \"/DIR={app}\" \"/REABRIR={reopenArgs}\"",
            });
            while (setup is { HasExited: false })
            {
                if (Instance.SetupIsWaiting())
                {
                    Native.AllowSetForegroundWindow(-1); // para a versão nova abrir na frente
                    return true;
                }
                if (ReadPercent(percentFile) is { } percent) progress(percent / 100.0);
                await Task.Delay(150);
            }
        }
        catch (Win32Exception) { }
        Instance.HoldRunning();
        return false;
    }

    private static int? ReadPercent(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            return int.TryParse(reader.ReadToEnd(), out var percent) ? Math.Clamp(percent, 0, 100) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; } // ainda não criado
    }

    private static void CleanUp()
    {
        try { if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { } // instalador ainda aberto: fica para a próxima
    }

    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Vitrola", Current.ToString())); // o GitHub exige
        return http;
    }
}
