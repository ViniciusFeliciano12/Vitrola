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

    /// <summary>
    /// Executa o instalador. Devolve true quando ele já tem permissão e espera este processo terminar;
    /// false se foi recusado ou falhou antes disso. O instalador reabre o app no final.
    /// </summary>
    public static async Task<bool> InstallAsync(string installer, string reopenArgs)
    {
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var app = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
        var mode = AppContext.BaseDirectory.StartsWith(programFiles + "\\", StringComparison.OrdinalIgnoreCase) ? "/ALLUSERS" : "/CURRENTUSER";
        Instance.ReleaseRunning(); // senão o instalador pediria para fechar o app
        try
        {
            using var setup = Process.Start(new ProcessStartInfo(installer)
            {
                UseShellExecute = true,
                Arguments = $"/SILENT /SUPPRESSMSGBOXES /NORESTART /NOCANCEL {mode} \"/DIR={app}\" \"/REABRIR={reopenArgs}\"",
            });
            while (setup is { HasExited: false })
            {
                if (Instance.SetupIsWaiting()) return true;
                await Task.Delay(150);
            }
        }
        catch (Win32Exception) { }
        Instance.HoldRunning();
        return false;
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
