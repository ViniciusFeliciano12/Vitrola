using Microsoft.UI.Windowing;

namespace Vitrola;

/// <summary>
/// Janela principal: liga o YouTube Music (WebView2) ao controle remoto do celular.
/// Fechá-la só a esconde: a música e o celular continuam, e o app fica no ícone ao lado do relógio.
/// </summary>
public class MainWindow : Window
{
    private static readonly string DataDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Vitrola");

    private readonly RemoteServer _remote;
    private readonly MusicView _music;
    private TrayIcon? _tray;

    public static MainWindow? Current { get; private set; }

    public MainWindow()
    {
        Current = this;
        Title = "Vitrola";
        Width = 1280;
        Height = 800;

        Directory.CreateDirectory(DataDir);
        _remote = new RemoteServer(DataDir);
        _remote.Start();

        _music = new MusicView(_remote, Path.Combine(DataDir, "WebView2"));
        _music.ExitRequested += Exit;
        _music.FullscreenRequested += () => SetFullscreen(!IsFullscreen);
        Page = new ContentPage { Content = _music, BackgroundColor = Colors.Black, Padding = 0 };

        _remote.Command = (name, arg) => Dispatcher.DispatchAsync(() => _music.CommandAsync(name, arg));
        Activated += OnFirstActivated;
        Destroying += (_, _) => { _tray?.Dispose(); _remote.Dispose(); };
    }

    private Microsoft.UI.Xaml.Window? Native => Handler?.PlatformView as Microsoft.UI.Xaml.Window;

    private bool IsFullscreen => Native?.AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen;

    // Só na primeira ativação: antes disso o MAUI ainda refaz a barra de título.
    private void OnFirstActivated(object? sender, EventArgs e)
    {
        Activated -= OnFirstActivated;
        if (Native is not { } window) return;
        window.ExtendsContentIntoTitleBar = false;
        _tray = new TrayIcon(WinRT.Interop.WindowNative.GetWindowHandle(window), BringToFront,
            ("Abrir o Vitrola", BringToFront),
            null,
            ("Tocar / pausar", () => _ = _music.CommandAsync("toggle", null)),
            ("Próxima", () => _ = _music.CommandAsync("next", null)),
            ("Anterior", () => _ = _music.CommandAsync("previous", null)),
            null,
            ("Sair", Exit));
        var media = new MediaCard(WinRT.Interop.WindowNative.GetWindowHandle(window),
            (name, arg) => Dispatcher.DispatchAsync(() => _music.CommandAsync(name, arg)));
        _music.MediaChanged += media.Update;
        window.AppWindow.Closing += (appWindow, args) =>
        {
            args.Cancel = true;
            appWindow.Hide();
            ExplainTrayOnce();
        };
        if (Environment.GetCommandLineArgs().Contains("--tela-cheia")) SetFullscreen(true);
    }

    private void ExplainTrayOnce()
    {
        var shown = Path.Combine(DataDir, "aviso-bandeja");
        if (File.Exists(shown)) return;
        File.WriteAllText(shown, "");
        _tray?.Notify("O Vitrola continua aberto", "A música e o controle pelo celular seguem funcionando. Para encerrar, clique com o botão direito neste ícone e escolha Sair.");
    }

    private void Exit()
    {
        _tray?.Dispose(); // senão o ícone fica até o mouse passar por cima
        _tray = null;
        Application.Current?.Quit();
    }

    private void SetFullscreen(bool on) =>
        Native?.AppWindow.SetPresenter(on ? AppWindowPresenterKind.FullScreen : AppWindowPresenterKind.Overlapped);

    public void BringToFront()
    {
        if (Native is not { } window) return;
        window.AppWindow.Show();
        if (window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
        window.Activate();
        Vitrola.Native.SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(window));
        _music.FocusWeb();
    }
}
