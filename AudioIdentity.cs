using System.Runtime.InteropServices;

namespace Vitrola;

/// <summary>
/// Põe o nome e o ícone do Vitrola nas sessões de áudio do WebView2, que no mixer de volume
/// do Windows apareceriam como "Microsoft Edge WebView2".
/// </summary>
internal static class AudioIdentity
{
    /// <param name="processes">Processos do WebView2 deste app; o som sai de um deles, não do Vitrola.exe.</param>
    public static void Apply(IReadOnlySet<int> processes)
    {
        try
        {
            var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
            devices.EnumAudioEndpoints(0 /* saída */, 1 /* ativos */, out var list);
            list.GetCount(out var count);
            for (var i = 0u; i < count; i++)
            {
                list.Item(i, out var device);
                var id = typeof(IAudioSessionManager2).GUID;
                device.Activate(ref id, 23 /* CLSCTX_ALL */, 0, out var manager);
                ((IAudioSessionManager2)manager).GetSessionEnumerator(out var sessions);
                sessions.GetCount(out var total);
                for (var j = 0; j < total; j++)
                {
                    sessions.GetSession(j, out var session);
                    if (session.GetProcessId(out var process) < 0 || !processes.Contains(process)) continue;
                    session.GetDisplayName(out var name);
                    if (name == "Vitrola") continue;
                    session.SetIconPath(Environment.ProcessPath!, 0);
                    session.SetDisplayName("Vitrola", 0);
                }
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or UnauthorizedAccessException) { } // só aparência: o som segue igual
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, uint states, out IMMDeviceCollection devices);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceCollection
    {
        void GetCount(out uint count);
        void Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        void Activate(ref Guid id, uint context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        void GetAudioSessionControl(nint group, uint flags, out nint session);
        void GetSimpleAudioVolume(nint group, uint flags, out nint volume);
        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, out IAudioSessionControl2 session);
    }

    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        void GetState(out int state);
        void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        void SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, nint context);
        void GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        void SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, nint context);
        void GetGroupingParam(out Guid group);
        void SetGroupingParam(ref Guid group, nint context);
        void RegisterAudioSessionNotification(nint events);
        void UnregisterAudioSessionNotification(nint events);
        void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetProcessId(out int process);
    }
}
