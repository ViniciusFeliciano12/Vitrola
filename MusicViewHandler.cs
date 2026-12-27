using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Maui.Handlers;
using Microsoft.UI.Xaml;
using Microsoft.Web.WebView2.Core;
using WebView2 = Microsoft.UI.Xaml.Controls.WebView2;

namespace Vitrola;

/// <summary>Implementa o <see cref="MusicView"/> com o WebView2 nativo do Windows.</summary>
public partial class MusicViewHandler() : ViewHandler<MusicView, WebView2>(ViewMapper)
{
    private const string HomeUrl = "https://music.youtube.com/";

    private bool _showingOffline;
    private DispatcherTimer? _audioTimer;

    private CoreWebView2? Core => PlatformView?.CoreWebView2;

    protected override WebView2 CreatePlatformView() => new() { DefaultBackgroundColor = Microsoft.UI.Colors.Black };

    protected override async void ConnectHandler(WebView2 platformView)
    {
        base.ConnectHandler(platformView);
        try { await StartAsync(platformView); }
        catch (Exception ex)
        {
            if (VirtualView?.Window?.Page is { } page)
                await page.DisplayAlertAsync("Vitrola", "Não foi possível iniciar o WebView2 (Microsoft Edge WebView2 Runtime).\n\n" + ex.Message, "Fechar");
            VirtualView?.RequestExit();
        }
    }

    protected override void DisconnectHandler(WebView2 platformView)
    {
        _audioTimer?.Stop();
        platformView.Close();
        base.DisconnectHandler(platformView);
    }

    private async Task StartAsync(WebView2 web)
    {
        var env = await CoreWebView2Environment.CreateWithOptionsAsync(null, VirtualView.ProfileDir,
            new CoreWebView2EnvironmentOptions
            {
                // IntensiveWakeUpThrottling: após 5 min escondida e em pausa, a página só acordaria 1 vez por minuto e o celular
                // pareceria travado. HardwareMediaKeyHandling: cartão e teclas de mídia do WebView2; quem cuida disso é o MediaCard.
                AdditionalBrowserArguments = "--autoplay-policy=no-user-gesture-required --disable-features=IntensiveWakeUpThrottling,HardwareMediaKeyHandling",
            });
        await web.EnsureCoreWebView2Async(env);

        var core = web.CoreWebView2;
        var s = core.Settings;
        s.AreDefaultContextMenusEnabled = false; // o site tem o próprio menu de contexto
        s.AreBrowserAcceleratorKeysEnabled = false;
        s.IsStatusBarEnabled = false;
        s.IsBuiltInErrorPageEnabled = false;
#if !DEBUG
        s.AreDevToolsEnabled = false;
#endif

        core.NewWindowRequested += (sender, e) =>
        {
            e.Handled = true;
            if (IsAllowed(e.Uri)) sender.Navigate(e.Uri);
            else if (e.IsUserInitiated) OpenInBrowser(e.Uri);
        };
        core.NavigationStarting += OnNavigationStarting;
        core.NavigationCompleted += OnNavigationCompleted;
        core.WebMessageReceived += OnWebMessage;

        // Enquanto toca, repete: trocar de fone ou caixa de som cria outra sessão de áudio, sem nome.
        _audioTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _audioTimer.Tick += (_, _) => NameAudio(env);
        core.IsDocumentPlayingAudioChanged += (sender, _) =>
        {
            NameAudio(env);
            if (sender.IsDocumentPlayingAudio) _audioTimer.Start(); else _audioTimer.Stop();
        };

        var remote = VirtualView.Remote;
        await core.AddScriptToExecuteOnDocumentCreatedAsync(Resource("inject.js")
            .Replace("\"__CONFIG__\"", JsonSerializer.Serialize(new { remoteUrl = remote.Url, qr = remote.QrRows() })));

        core.Navigate(HomeUrl);
        FocusWeb();
    }

    private static void NameAudio(CoreWebView2Environment env) =>
        AudioIdentity.Apply(env.GetProcessInfos().Select(p => (int)p.ProcessId).ToHashSet());

    public void FocusWeb() => PlatformView?.Focus(FocusState.Programmatic);

    public async Task<string> CommandAsync(string name, string? arg)
    {
        switch (name)
        {
            case "volumeUp": Native.TapKey(Native.VolumeUp); break;
            case "volumeDown": Native.TapKey(Native.VolumeDown); break;
            case "mute": Native.TapKey(Native.VolumeMute); break;
        }
        if (Core is null || !IsMusic(Core.Source)) return "{}";
        // Serializados como JSON: nada vindo do celular é interpretado como código.
        return await Core.ExecuteScriptAsync(
            $"window.__vitrola?.command({JsonSerializer.Serialize(name)},{JsonSerializer.Serialize(arg)}) ?? {{}}");
    }

    private static bool IsMusic(string? uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var u) && u is { Scheme: "https", Host: "music.youtube.com" };

    /// <summary>YouTube Music e as páginas de login/consentimento do Google; o resto abre no navegador padrão.</summary>
    private static bool IsAllowed(string? uri)
    {
        if (IsMusic(uri)) return true;
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return false;
        return u.Host is "accounts.youtube.com" or "consent.youtube.com" or "consent.google.com" or "myaccount.google.com" or "gds.google.com"
            || (u.Host == "www.youtube.com" && u.AbsolutePath.StartsWith("/signin", StringComparison.Ordinal))
            || GoogleAccounts().IsMatch(u.Host);
    }

    [GeneratedRegex(@"^accounts\.google\.(com|[a-z]{2}|com?\.[a-z]{2})$")]
    private static partial Regex GoogleAccounts();

    private static void OpenInBrowser(string uri)
    {
        if (Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme is "https" or "http")
            _ = Launcher.Default.OpenAsync(u);
    }

    private void OnNavigationStarting(CoreWebView2 sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (IsAllowed(e.Uri)) { _showingOffline = false; return; }
        if (_showingOffline) return;
        e.Cancel = true;
        if (e.IsUserInitiated) OpenInBrowser(e.Uri);
    }

    private void OnNavigationCompleted(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (e.IsSuccess || _showingOffline || e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
        _showingOffline = true;
        sender.NavigateToString(Resource("offline.html"));
    }

    private void OnWebMessage(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!_showingOffline && !IsMusic(e.Source)) return;
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            switch (doc.RootElement.GetProperty("type").GetString())
            {
                case "volumeUp": Native.TapKey(Native.VolumeUp); break;
                case "volumeDown": Native.TapKey(Native.VolumeDown); break;
                case "fullscreen": VirtualView?.RequestFullscreen(); break;
                case "retry": sender.Navigate(HomeUrl); break;
                case "exit": VirtualView?.RequestExit(); break;
                case "media": VirtualView?.UpdateMedia(doc.RootElement.GetProperty("state")); break;
            }
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException) { }
    }

    internal static string Resource(string name)
    {
        using var reader = new StreamReader(typeof(MusicViewHandler).Assembly.GetManifestResourceStream(name)!);
        return reader.ReadToEnd();
    }
}
