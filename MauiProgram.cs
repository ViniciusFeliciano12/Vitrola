namespace Vitrola;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiApp<App>()
        .ConfigureMauiHandlers(handlers => handlers.AddHandler<MusicView, MusicViewHandler>())
        .Build();
}
