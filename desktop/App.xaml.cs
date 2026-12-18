using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RoutineDesktop.Services;
using RoutineDesktop.Theme;

namespace RoutineDesktop;

public partial class App : Application
{
    private const int SwRestore = 9;
    private const int SwShow = 5;

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("kernel32.dll")]
    private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

    private RoutinePaths? _paths;
    private SingleInstanceHost? _singleInstance;
    private ServerProcessManager? _server;
    private RoutineApiClient? _api;
    private TrayHost? _tray;
    private TrayPopupWindow? _trayPopup;
    private MainWindow? _mainWindow;
    private SplashWindow? _splash;
    private bool _exiting;
    private bool _pendingRestore;
    private bool _startupComplete;

    [STAThread]
    public static void Main(string[] args)
    {
        var isSetupOrUninstall =
            args.Contains("--uninstall") ||
            args.Any(a => a.StartsWith("--uninstall-root=", StringComparison.Ordinal)) ||
            args.Any(a => a.StartsWith("--render-setup-preview=", StringComparison.Ordinal)) ||
            RoutineSetup.PayloadOverlay.TryInspect(Environment.ProcessPath, out _);

        if (isSetupOrUninstall)
        {
            Environment.ExitCode = RoutineSetup.Entry.Run(args);
            return;
        }

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _paths = RoutinePaths.Resolve();
        _singleInstance = new SingleInstanceHost(_paths.ProjectId);

        if (!_singleInstance.IsPrimary)
        {
            _singleInstance.SignalExistingOpen();
            Shutdown(0);
            return;
        }

        // Assina eventos de instância única imediatamente para não perder cliques durante o boot frio
        _singleInstance.OpenRequested += () => Dispatcher.Invoke(() =>
        {
            if (!_startupComplete) { _pendingRestore = true; return; }
            RestoreMainWindow();
        });
        _singleInstance.PhoneOnlyRequested += () => Dispatcher.Invoke(() =>
        {
            if (_startupComplete) EnterServerOnlyMode();
        });
        _singleInstance.StopRequested += () => Dispatcher.Invoke(() => _ = ShutdownAllAsync());

        var previewDir = e.Args.FirstOrDefault(a => a.StartsWith("--render-preview=", StringComparison.Ordinal))?["--render-preview=".Length..];
        var isPreview = !string.IsNullOrWhiteSpace(previewDir);

        // Carrega preferências locais instantaneamente antes do Node para exibir o Splash já no tema do usuário
        var earlyPrefs = RoutineApiClient.LoadPreferencesOnly(_paths);
        SuiteThemes.Apply(earlyPrefs.ThemeId);

        if (!isPreview)
        {
            _splash = new SplashWindow(SuiteThemes.Current.DisplayName, earlyPrefs.ReducedMotion);
            _splash.Show();
            _splash.SetStep("subindo servidor local...", 30);
        }

        _server = new ServerProcessManager(_paths);
        var (ok, err) = await _server.EnsureStartedAsync();
        if (!ok)
        {
            _splash?.Close();
            _splash = null;
            MessageBox.Show(
                $"Não foi possível iniciar o serviço local do Routine.\n\n{err}",
                "routine :: erro de inicialização",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            await ShutdownAllAsync();
            return;
        }

        _splash?.SetStep("carregando registros...", 65, okPrevious: true);

        _api = new RoutineApiClient(_server.BaseUrl, _paths);
        await _api.InitializeAsync();
        SuiteThemes.Apply(_api.Preferences.ThemeId);

        if (isPreview && previewDir is not null)
        {
            try
            {
                Directory.CreateDirectory(previewDir);
                _api.Preferences.ReducedMotion = true;
                _mainWindow = new MainWindow(_api, _server, _paths, () => { }, () => { });
                RenderTab(_mainWindow, "overview", Path.Combine(previewDir, "overview-desktop.png"));
                RenderTab(_mainWindow, "diary", Path.Combine(previewDir, "diary-desktop.png"));
            }
            finally
            {
                await ShutdownAllAsync();
            }
            return;
        }

        _splash?.SetStep("montando interface...", 90, okPrevious: true);

        _tray = new TrayHost();
        _tray.PopupRequested += (px, py) => Dispatcher.Invoke(() => ToggleOrShowTrayPopup(px, py));
        _tray.OpenRequested += () => Dispatcher.Invoke(RestoreMainWindow);

        var splashDismissedByUser = _splash?.WasDismissedByUser == true;
        CreateAndShowMainWindow(stealFocus: !splashDismissedByUser);
        _startupComplete = true;

        _splash?.CompleteAndClose();
        _splash = null;

        if (_pendingRestore)
        {
            _pendingRestore = false;
            RestoreMainWindow();
        }
    }

    private static void RenderTab(MainWindow window, string tab, string outputPath)
    {
        window.NavigateTo(tab);
        if (window.Content is not FrameworkElement root) return;
        const double w = 1320, h = 820;
        root.Measure(new Size(w, h));
        root.Arrange(new Rect(0, 0, w, h));
        root.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)(w * 1.5), (int)(h * 1.5), 144, 144, PixelFormats.Pbgra32);
        bmp.Render(root);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(outputPath);
        enc.Save(fs);
    }

    private MainWindow CreateMainWindow()
    {
        var win = new MainWindow(_api!, _server!, _paths!, EnterServerOnlyMode, () => _ = RequestExitAsync());
        _mainWindow = win;
        MainWindow = win;
        return win;
    }

    private void CreateAndShowMainWindow(bool stealFocus = true)
    {
        var win = _mainWindow ?? CreateMainWindow();
        _tray?.SetToolTip("routine — serviço ativo");
        if (stealFocus)
        {
            BringToForeground(win);
        }
        else
        {
            if (!win.IsVisible) win.Show();
        }
    }

    private void ToggleOrShowTrayPopup(int px, int py)
    {
        if (_exiting || _api is null || _server is null || _paths is null) return;
        if (_trayPopup is null)
        {
            _trayPopup = new TrayPopupWindow(
                _api,
                isServerOnly: () => _mainWindow is null,
                openMain: RestoreMainWindow,
                openMobile: () =>
                {
                    RestoreMainWindow();
                    _mainWindow?.NavigateTo("mobile");
                },
                requestExit: () => _ = RequestExitAsync());
        }
        if (_trayPopup.IsVisible)
        {
            _trayPopup.HideImmediate();
            return;
        }
        _trayPopup.ShowAtScreenPoint(px, py);
    }

    private void RestoreMainWindow()
    {
        if (_exiting || _api is null || _server is null || _paths is null) return;
        _trayPopup?.HideImmediate();
        _api.SetSsePaused(false);
        if (_mainWindow is null)
        {
            _ = _api.LoadStateAsync();
            CreateMainWindow();
        }
        _tray?.SetToolTip("routine — serviço ativo");
        BringToForeground(_mainWindow!);
    }

    private static void BringToForeground(Window win)
    {
        if (!win.IsVisible) win.Show();
        if (win.WindowState == WindowState.Minimized)
            win.WindowState = WindowState.Normal;

        try
        {
            var hwnd = new WindowInteropHelper(win).Handle;
            if (hwnd != IntPtr.Zero)
            {
                ShowWindow(hwnd, win.WindowState == WindowState.Minimized ? SwRestore : SwShow);
                SetForegroundWindow(hwnd);
            }
        }
        catch { }

        win.Activate();
        win.Topmost = true;
        win.Topmost = false;
        win.Focus();
    }

    private void EnterServerOnlyMode()
    {
        if (_mainWindow is null) return;

        void ReleaseWindow()
        {
            if (_mainWindow is null) return;
            var old = _mainWindow;
            _mainWindow = null;
            if (ReferenceEquals(MainWindow, old)) MainWindow = null;

            _api?.SetSsePaused(true);
            _tray?.SetToolTip("routine — servidor ativo (modo leve p/ celular)");
            old.ForceCloseAndCleanup();

            // Libera memória da árvore WPF e GPU imediatamente no modo apenas servidor
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
            {
                try
                {
                    GC.Collect(2, GCCollectionMode.Forced, false);
                    using var proc = System.Diagnostics.Process.GetCurrentProcess();
                    SetProcessWorkingSetSize(proc.Handle, (IntPtr)(-1), (IntPtr)(-1));
                }
                catch { }
            }));
        }

        if (_mainWindow.HasActiveTraining)
        {
            _mainWindow.ShowConfirmModal(
                "treino em andamento",
                "existe um treino em andamento no pc. deseja fechar a janela mesmo assim e manter apenas o servidor para o celular?",
                "fechar janela",
                ReleaseWindow,
                danger: true);
            return;
        }

        ReleaseWindow();
    }

    private async Task RequestExitAsync()
    {
        if (_exiting) return;
        if (_server is not null && _mainWindow is not null)
        {
            var (pending, desc) = await _server.CheckShutdownPendingAsync();
            if (pending > 0 || _mainWindow.HasActiveTraining)
            {
                var detail = desc.Count > 0 ? string.Join(", ", desc) : "treino em andamento";
                var res = MessageBox.Show(
                    $"Existem atividades pendentes ({detail}).\nDeseja encerrar o Routine mesmo assim?",
                    "routine :: confirmar encerramento",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (res != MessageBoxResult.Yes) return;
            }
        }
        await ShutdownAllAsync();
    }

    private async Task ShutdownAllAsync()
    {
        if (_exiting) return;
        _exiting = true;

        try { _singleInstance?.Dispose(); } catch { }
        try { _trayPopup?.Close(); } catch { }
        try { _tray?.Dispose(); } catch { }
        try { _mainWindow?.ForceCloseAndCleanup(); } catch { }
        try { _api?.Dispose(); } catch { }
        try { if (_server is not null) await _server.ShutdownGracefullyAsync(); } catch { }
        try { _server?.Dispose(); } catch { }

        Shutdown(0);
    }
}
