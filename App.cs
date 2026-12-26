namespace Vitrola;

public class App : Application
{
    protected override Window CreateWindow(IActivationState? activationState) => new MainWindow();
}
