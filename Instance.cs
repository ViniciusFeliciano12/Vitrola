namespace Vitrola;

/// <summary>Nomes compartilhados com o instalador (instalador\Vitrola.iss).</summary>
internal static class Instance
{
    private static Mutex? _running; // enquanto existe, o instalador pede que o app seja fechado
    private static Mutex? _process; // existe até o processo terminar; o instalador espera por isso ao atualizar

    public static void Start()
    {
        _process = new Mutex(false, @"Local\Vitrola.Process");
        HoldRunning();
    }

    public static void HoldRunning() => _running ??= new Mutex(false, @"Local\Vitrola.Running");

    public static void ReleaseRunning()
    {
        _running?.Dispose();
        _running = null;
    }

    /// <summary>O instalador já começou e só espera este processo terminar.</summary>
    public static bool SetupIsWaiting()
    {
        try
        {
            if (!Mutex.TryOpenExisting(@"Local\Vitrola.Setup", out var setup)) return false;
            setup.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException) { return true; } // existe, mas é de um processo elevado
    }
}
