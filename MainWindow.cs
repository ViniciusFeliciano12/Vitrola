using Microsoft.UI.Windowing;

namespace Vitrola;

/// <summary>Janela única do app: liga o YouTube Music (WebView2) ao controle remoto do celular.</summary>
public class MainWindow : Window
{
    private static readonly string DataDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Vitrola");

    private readonly RemoteServer _remote;
    private readonly MusicView _music;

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
        _music.ExitRequested += () => Application.Current?.Quit();
        _music.FullscreenRequested += () => SetFullscreen(!IsFullscreen);
        Page = new ContentPage { Content = _music, BackgroundColor = Colors.Black, Padding = 0 };

        _remote.Command = (name, arg) => Dispatcher.DispatchAsync(() => _music.CommandAsync(name, arg));
        Activated += OnFirstActivated;
        Destroying += (_, _) => _remote.Dispose();
    }

    private Microsoft.UI.Xaml.Window? Native => Handler?.PlatformView as Microsoft.UI.Xaml.Window;

    private bool IsFullscreen => Native?.AppWindow.Presenter.Kind == AppWindowPresenterKind.FullScreen;

    // Só na primeira ativação: antes disso o MAUI ainda refaz a barra de título.
    private void OnFirstActivated(object? sender, EventArgs e)
    {
        Activated -= OnFirstActivated;
        if (Native is not { } window) return;
        window.ExtendsContentIntoTitleBar = false;
        if (Environment.GetCommandLineArgs().Contains("--tela-cheia")) SetFullscreen(true);
    }

    private void SetFullscreen(bool on) =>
        Native?.AppWindow.SetPresenter(on ? AppWindowPresenterKind.FullScreen : AppWindowPresenterKind.Overlapped);

    public void BringToFront()
    {
        if (Native is not { } window) return;
        if (window.AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } p) p.Restore();
        window.Activate();
        Vitrola.Native.SetForegroundWindow(WinRT.Interop.WindowNative.GetWindowHandle(window));
        _music.FocusWeb();
    }
}
