namespace Vitrola;

public class App : Application
{
    // O launcher procura atualização e só então abre a MainWindow.
    protected override Window CreateWindow(IActivationState? activationState) => new LauncherWindow();

    /// <summary>Chamado quando o Vitrola é aberto de novo com outra instância já em execução.</summary>
    public static void ShowExisting()
    {
        if (MainWindow.Current is { } main) main.BringToFront();
        else (Current?.Windows.FirstOrDefault()?.Handler?.PlatformView as Microsoft.UI.Xaml.Window)?.Activate();
    }
}
