using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace RoutineDesktop.Services;

/// <summary>
/// Ícone nativo na bandeja do Windows via Shell_NotifyIconW (sem depender de WinForms).
/// Clique esquerdo ou direito dispara PopupRequested para o mini-painel 16-bit interativo;
/// duplo clique dispara OpenRequested para restaurar a janela principal.
/// </summary>
public sealed class TrayHost : IDisposable
{
    private const int WmTray = 0x8000 + 0x77;
    private const uint NifMessage = 0x01;
    private const uint NifIcon = 0x02;
    private const uint NifTip = 0x04;
    private const uint NimAdd = 0x00;
    private const uint NimModify = 0x01;
    private const uint NimDelete = 0x02;
    private const uint WmLButtonUp = 0x0202;
    private const uint WmRButtonUp = 0x0205;
    private const uint WmLButtonDblClk = 0x0203;

    private readonly HwndSource _source;
    private IntPtr _iconHandle;
    private bool _added;
    private long _lastDblClickTick;

    public event Action<int, int>? PopupRequested;
    public event Action? OpenRequested;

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

    public void SetToolTip(string tip)
    {
        if (!_added) return;
        var data = new NOTIFYICONDATA
        {
            cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATA>(),
            hWnd = _source.Handle,
            uID = 1,
            uFlags = NifTip,
            szTip = tip
        };
        Shell_NotifyIconW(NimModify, ref data);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmTray)
        {
            var evt = (uint)(lParam.ToInt64() & 0xFFFF);
            if (evt == WmLButtonDblClk)
            {
                _lastDblClickTick = Environment.TickCount64;
                OpenRequested?.Invoke();
                handled = true;
            }
            else if (evt == WmLButtonUp || evt == WmRButtonUp)
            {
                if (evt == WmLButtonUp && Environment.TickCount64 - _lastDblClickTick < 320)
                {
                    handled = true;
                    return IntPtr.Zero;
                }
                GetCursorPos(out var pt);
                PopupRequested?.Invoke(pt.X, pt.Y);
                handled = true;
            }
        }
        return IntPtr.Zero;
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
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadImageW(IntPtr hinst, string name, uint type, int cx, int cy, uint fuLoad);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr LoadIconW(IntPtr hinst, IntPtr name);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
