using System.Runtime.InteropServices;

namespace Vitrola;

/// <summary>Ícone na área de notificação do Windows, com menu. Usa a janela indicada para receber os eventos.</summary>
internal sealed class TrayIcon : IDisposable
{
    private const uint Callback = 0x8000 + 1; // WM_APP + 1
    private const uint NimAdd = 0, NimModify = 1, NimDelete = 2;
    private const uint NifMessage = 1, NifIcon = 2, NifTip = 4, NifInfo = 0x10;
    private const int LeftUp = 0x202, RightUp = 0x205, BalloonClick = 0x405;

    private static readonly uint TaskbarCreated = RegisterWindowMessage("TaskbarCreated");

    private readonly nint _window, _icon;
    private readonly SubclassProc _proc; // referência mantida: o Windows guarda só o ponteiro
    private readonly Action _open;
    private readonly (string Text, Action Run)?[] _menu;

    /// <param name="menu">Itens do menu; nulo é um separador.</param>
    public TrayIcon(nint window, Action open, params (string Text, Action Run)?[] menu)
    {
        (_window, _open, _menu, _proc) = (window, open, menu, WindowProc);
        var size = GetSystemMetricsForDpi(49 /* SM_CXSMICON */, GetDpiForWindow(window));
        PrivateExtractIcons(Environment.ProcessPath!, 0, size, size, out _icon, 0, 1, 0);
        SetWindowSubclass(window, _proc, 1, 0);
        Add();
    }

    public void Notify(string title, string text)
    {
        var data = Data(NifInfo);
        (data.InfoTitle, data.Info) = (title, text);
        Shell_NotifyIcon(NimModify, ref data);
    }

    private void Add()
    {
        var data = Data(NifMessage | NifIcon | NifTip);
        Shell_NotifyIcon(NimAdd, ref data);
    }

    private NotifyIconData Data(uint flags) => new()
    {
        Size = (uint)Marshal.SizeOf<NotifyIconData>(), Window = _window, Id = 1, Flags = flags,
        CallbackMessage = Callback, Icon = _icon, Tip = "Vitrola", Info = "", InfoTitle = "",
    };

    private nint WindowProc(nint window, uint message, nint w, nint l, nuint id, nuint data)
    {
        if (message == TaskbarCreated) Add(); // o Explorer reiniciou e perdeu os ícones
        else if (message == Callback)
        {
            if ((int)l is LeftUp or BalloonClick) _open();
            else if ((int)l == RightUp) ShowMenu();
            return 0;
        }
        return DefSubclassProc(window, message, w, l);
    }

    private void ShowMenu()
    {
        var menu = CreatePopupMenu();
        for (var i = 0; i < _menu.Length; i++)
            AppendMenu(menu, _menu[i] is null ? 0x800u : 0, (nuint)(i + 1), _menu[i]?.Text);
        GetCursorPos(out var at);
        Native.SetForegroundWindow(_window); // sem isto o menu não fecha ao clicar fora
        var choice = TrackPopupMenuEx(menu, 0x100 | 0x2 /* TPM_RETURNCMD | TPM_RIGHTBUTTON */, at.X, at.Y, _window, 0);
        DestroyMenu(menu);
        if (choice > 0) _menu[choice - 1]?.Run();
    }

    public void Dispose()
    {
        var data = Data(0);
        Shell_NotifyIcon(NimDelete, ref data);
        RemoveWindowSubclass(_window, _proc, 1);
        DestroyIcon(_icon);
    }

    private delegate nint SubclassProc(nint window, uint message, nint w, nint l, nuint id, nuint data);

    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint Size;
        public nint Window;
        public uint Id, Flags, CallbackMessage;
        public nint Icon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
        public uint State, StateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string InfoTitle;
        public uint InfoFlags;
        public Guid Item;
        public nint BalloonIcon;
    }

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIcon(uint message, ref NotifyIconData data);
    [DllImport("comctl32.dll")]
    private static extern bool SetWindowSubclass(nint window, SubclassProc proc, nuint id, nuint data);
    [DllImport("comctl32.dll")]
    private static extern bool RemoveWindowSubclass(nint window, SubclassProc proc, nuint id);
    [DllImport("comctl32.dll")]
    private static extern nint DefSubclassProc(nint window, uint message, nint w, nint l);
    [DllImport("user32.dll", EntryPoint = "RegisterWindowMessageW", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll", EntryPoint = "PrivateExtractIconsW", CharSet = CharSet.Unicode)]
    private static extern uint PrivateExtractIcons(string file, int index, int width, int height, out nint icon, nint id, uint count, uint flags);
    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint icon);
    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint window);
    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")]
    private static extern nint CreatePopupMenu();
    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(nint menu);
    [DllImport("user32.dll", EntryPoint = "AppendMenuW", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenu(nint menu, uint flags, nuint id, string? text);
    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);
    [DllImport("user32.dll")]
    private static extern int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint window, nint parameters);
}
