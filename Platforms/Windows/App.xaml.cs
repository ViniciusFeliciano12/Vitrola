namespace Vitrola.WinUI;

public partial class App : MauiWinUIApplication
{
    private static EventWaitHandle? _showSignal;

    public App()
    {
        // Uma única instância: abrir de novo apenas traz a janela existente para frente.
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Vitrola.Show", out var isFirst);
        if (!isFirst)
        {
            _showSignal.Set();
            Environment.Exit(0);
        }

        Instance.Start();
        InitializeComponent();
        ThreadPool.RegisterWaitForSingleObject(_showSignal, (_, _) =>
            Vitrola.App.Current?.Dispatcher.Dispatch(Vitrola.App.ShowExisting),
            null, Timeout.Infinite, executeOnlyOnce: false);
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
