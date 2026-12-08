using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RoutineDesktop.Services;

namespace RoutineDesktop;

public partial class App : Application
{
    private RoutinePaths? _paths;
    private SingleInstanceHost? _singleInstance;
    private ServerProcessManager? _server;
    private RoutineApiClient? _api;
    private TrayHost? _tray;
    private MainWindow? _mainWindow;
    private bool _exiting;

    [STAThread]
    public static void Main(string[] args)
    {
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

        _server = new ServerProcessManager(_paths);
        var (ok, err) = await _server.EnsureStartedAsync();
        if (!ok)
        {
            MessageBox.Show(
                $"Não foi possível iniciar o serviço local do Routine.\n\n{err}",
                "routine :: erro de inicialização",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            await ShutdownAllAsync();
            return;
        }

        _api = new RoutineApiClient(_server.BaseUrl, _paths);
        await _api.InitializeAsync();

        var previewDir = e.Args.FirstOrDefault(a => a.StartsWith("--render-preview=", StringComparison.Ordinal))?["--render-preview=".Length..];
        if (!string.IsNullOrWhiteSpace(previewDir))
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

        _tray = new TrayHost();
        _mainWindow = new MainWindow(_api, _server, _paths, EnterPhoneOnlyMode, () => _ = RequestExitAsync());

        _tray.OpenRequested += () => Dispatcher.Invoke(RestoreMainWindow);
        _tray.MobileTabRequested += () => Dispatcher.Invoke(() =>
        {
            RestoreMainWindow();
            _mainWindow.NavigateTo("mobile");
        });
        _tray.ExitRequested += () => Dispatcher.Invoke(() => _ = RequestExitAsync());

        _singleInstance.OpenRequested += () => Dispatcher.Invoke(RestoreMainWindow);
        _singleInstance.PhoneOnlyRequested += () => Dispatcher.Invoke(EnterPhoneOnlyMode);
        _singleInstance.StopRequested += () => Dispatcher.Invoke(() => _ = ShutdownAllAsync());

        MainWindow = _mainWindow;
        _mainWindow.Show();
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

    private void RestoreMainWindow()
    {
        if (_mainWindow is null) return;
        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized)
            _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
        _mainWindow.Focus();
    }

    private void EnterPhoneOnlyMode()
    {
        _mainWindow?.Hide();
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

        try { _api?.Dispose(); } catch { }
        try { if (_server is not null) await _server.ShutdownGracefullyAsync(); } catch { }
        try { _server?.Dispose(); } catch { }
        try { _tray?.Dispose(); } catch { }
        try { _singleInstance?.Dispose(); } catch { }

        Shutdown(0);
    }
}
