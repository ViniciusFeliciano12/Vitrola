namespace Vitrola;

/// <summary>Controle MAUI que mostra o YouTube Music.</summary>
public class MusicView(RemoteServer remote, string profileDir) : View
{
    public RemoteServer Remote { get; } = remote;
    public string ProfileDir { get; } = profileDir;

    public event Action? ExitRequested;
    public event Action? FullscreenRequested;

    public void FocusWeb() => (Handler as MusicViewHandler)?.FocusWeb();

    /// <summary>Executa um comando na página e devolve o estado do player em JSON.</summary>
    public Task<string> CommandAsync(string name, string? arg) =>
        (Handler as MusicViewHandler)?.CommandAsync(name, arg) ?? Task.FromResult("{}");

    internal void RequestExit() => ExitRequested?.Invoke();
    internal void RequestFullscreen() => FullscreenRequested?.Invoke();
}
