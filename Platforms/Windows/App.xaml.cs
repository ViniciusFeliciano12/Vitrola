namespace Vitrola.WinUI;

public partial class App : MauiWinUIApplication
{
    private static EventWaitHandle? _showSignal;
    private static Mutex? _running; // o instalador consulta este nome para pedir que o app seja fechado

    public App()
    {
        // Uma única instância: abrir de novo apenas traz a janela existente para frente.
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Vitrola.Show", out var isFirst);
        if (!isFirst)
        {
            _showSignal.Set();
            Environment.Exit(0);
        }

        _running = new Mutex(false, @"Local\Vitrola.Running");
        InitializeComponent();
        ThreadPool.RegisterWaitForSingleObject(_showSignal, (_, _) =>
            MainWindow.Current?.Dispatcher.Dispatch(MainWindow.Current.BringToFront),
            null, Timeout.Infinite, executeOnlyOnce: false);
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
