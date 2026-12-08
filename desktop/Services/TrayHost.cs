using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace RoutineDesktop.Services;

/// <summary>
/// Ícone nativo na bandeja do Windows via Shell_NotifyIconW (sem depender de WinForms).
/// Permite modo "somente celular" mantendo o servidor Node ativo em segundo plano.
/// </summary>
public sealed class TrayHost : IDisposable
{
    private const int WmTray = 0x8000 + 0x77;
    private const uint NifMessage = 0x01;
    private const uint NifIcon = 0x02;
    private const uint NifTip = 0x04;
    private const uint NimAdd = 0x00;
    private const uint NimDelete = 0x02;
    private const uint WmLButtonUp = 0x0202;
    private const uint WmRButtonUp = 0x0205;
    private const uint WmLButtonDblClk = 0x0203;
    private const uint TpmReturnCmd = 0x0100;
    private const uint TpmRightButton = 0x0002;
    private const uint MfString = 0x0000;
    private const uint MfSeparator = 0x0800;

    private readonly HwndSource _source;
    private IntPtr _iconHandle;
    private bool _added;

    public event Action? OpenRequested;
    public event Action? MobileTabRequested;
    public event Action? ExitRequested;

    public TrayHost()
    {
        var p = new HwndSourceParameters("RoutineTraySink")
        {
            Width = 0,
            Height = 0,
            WindowStyle = 0
        };
        _source = new HwndSource(p);
        _source.AddHook(WndProc);
        _iconHandle = LoadTrayIcon();
        AddIcon();
    }

    private void AddIcon()
    {
        var data = new NOTIFYICONDATA
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = _source.Handle,
            uID = 1,
            uFlags = NifMessage | NifIcon | NifTip,
            uCallbackMessage = WmTray,
            hIcon = _iconHandle,
            szTip = "routine — serviço ativo"
        };
        _added = Shell_NotifyIconW(NimAdd, ref data);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmTray)
        {
            var evt = (uint)(lParam.ToInt64() & 0xFFFF);
            if (evt == WmLButtonUp || evt == WmLButtonDblClk)
            {
                OpenRequested?.Invoke();
                handled = true;
            }
            else if (evt == WmRButtonUp)
            {
                ShowContextMenu();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private void ShowContextMenu()
    {
        var menu = CreatePopupMenu();
        if (menu == IntPtr.Zero) return;
        try
        {
            AppendMenuW(menu, MfString, 1, "abrir routine");
            AppendMenuW(menu, MfString, 2, "usar no celular (qr)");
            AppendMenuW(menu, MfSeparator, 0, null);
            AppendMenuW(menu, MfString, 3, "encerrar routine");

            GetCursorPos(out var pt);
            SetForegroundWindow(_source.Handle);
            var cmd = TrackPopupMenuEx(menu, TpmReturnCmd | TpmRightButton, pt.X, pt.Y, _source.Handle, IntPtr.Zero);
            if (cmd == 1) OpenRequested?.Invoke();
            else if (cmd == 2) MobileTabRequested?.Invoke();
            else if (cmd == 3) ExitRequested?.Invoke();
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    private static IntPtr LoadTrayIcon()
    {
        try
        {
            var sri = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/routine-tray.ico"));
            if (sri is not null)
            {
                var tmp = Path.Combine(Path.GetTempPath(), "routine-tray-icon.ico");
                using (var fs = File.Create(tmp)) sri.Stream.CopyTo(fs);
                var h = LoadImageW(IntPtr.Zero, tmp, 1 /* IMAGE_ICON */, 16, 16, 0x10 /* LR_LOADFROMFILE */);
                if (h != IntPtr.Zero) return h;
            }
        }
        catch { }
        return LoadIconW(IntPtr.Zero, (IntPtr)32512);
    }

    public void Dispose()
    {
        if (_added)
        {
            var data = new NOTIFYICONDATA
            {
                cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
                hWnd = _source.Handle,
                uID = 1
            };
            Shell_NotifyIconW(NimDelete, ref data);
            _added = false;
        }
        if (_iconHandle != IntPtr.Zero)
        {
            DestroyIcon(_iconHandle);
            _iconHandle = IntPtr.Zero;
        }
        _source.RemoveHook(WndProc);
        _source.Dispose();
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATA
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATA lpData);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, uint uIDNewItem, string? lpNewItem);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(IntPtr hmenu, uint fuFlags, int x, int y, IntPtr hwnd, IntPtr lptpm);

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadImageW(IntPtr hinst, string name, uint type, int cx, int cy, uint fuLoad);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadIconW(IntPtr hinst, IntPtr name);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
