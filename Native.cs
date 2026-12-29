using System.Runtime.InteropServices;

namespace Vitrola;

internal static class Native
{
    public const byte VolumeMute = 0xAD;
    public const byte VolumeDown = 0xAE;
    public const byte VolumeUp = 0xAF;

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte key, byte scan, uint flags, nuint extra);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(nint window);

    [DllImport("user32.dll")]
    public static extern bool AllowSetForegroundWindow(int process);

    public static void TapKey(byte key)
    {
        keybd_event(key, 0, 0, 0);
        keybd_event(key, 0, 2, 0);
    }
}
