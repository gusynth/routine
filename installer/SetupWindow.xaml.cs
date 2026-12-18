using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace RoutineSetup;

public partial class SetupWindow : Window
{
    private readonly bool _launchedAsUninstaller;
    private bool _removing;
    private readonly string _installationRoot;
    private readonly string? _installedVersion;
    private readonly string _releaseVersion;
    private readonly string _installAction;
    private readonly SetupPixelBackdrop _backdrop;
    private string _screen = "welcome";
    private int _transitionSeq;
    private bool _busy, _allowClose, _closeAfterWork, _programRemoved;
    private bool _createDesktopShortcut = true;
    private bool _deleteRecords;
    private string _browserPath = "";
    private bool _folderModalOpen;
    private CancellationTokenSource? _cancellation;
    private TaskCompletionSource<bool>? _decision;

    public FrameworkElement PreviewRoot => DesignRoot;

    private static SolidColorBrush Ink(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
    private static Color ParseColor(string hex) => (Color)ColorConverter.ConvertFromString(hex)!;

    public SetupWindow(bool uninstall = false, string? root = null)
    {
        InitializeComponent();
        _launchedAsUninstaller = uninstall;
        _removing = uninstall;
        _releaseVersion = typeof(SetupWindow).Assembly.GetName().Version?.ToString(3) ?? "1.1.0";
        _installedVersion = WindowsIntegration.InstalledVersion;
        _installationRoot = root ?? WindowsIntegration.InstalledDirectory ?? WindowsIntegration.DefaultDirectory;
        _installAction = InstallEngine.InstallAction(_installedVersion, _releaseVersion);
        _createDesktopShortcut = _installedVersion is null || WindowsIntegration.HasDesktopShortcut(_installationRoot);

        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/routine.ico"));
        FolderPath.Text = _installationRoot;
        FooterVersion.Text = $"[ routine v{_releaseVersion} · phosphor 16-bit ]";

        // Fundo pixelado 16-bit nos cantos (centro 100% limpo e legível)
        _backdrop = new SetupPixelBackdrop();
        PixelBackdropHost.Content = _backdrop;
        BodyHost.MouseMove += (_, e) => _backdrop.SetPointer(e.GetPosition(BodyHost));
        BodyHost.MouseLeave += (_, _) => _backdrop.SetPointer(null);

        StartAmbientAnimations();
        UpdateDesktopShortcutVisual(animate: false);
        UpdateRemovalCardsVisual(animate: false);

        PrimaryAction.Click += async (_, _) => await PrimaryAsync();
        OptionsAction.Click += async (_, _) => await SecondaryAsync();
        ExtraAction.Click += (_, _) => OnExtraAction();
        BrowseAction.Click += (_, _) => OpenFolderBrowser(FolderPath.Text);
        CloseAction.Click += async (_, _) => await RequestCloseAsync();
        CancelDialogAction.Click += (_, _) => Answer(false);
        ConfirmAction.Click += (_, _) => Answer(true);

        // Native 16-bit Folder Browser events
        FolderCloseBtn.Click += (_, _) => CloseFolderBrowser();
        FolderCancelBtn.Click += (_, _) => CloseFolderBrowser();
        FolderUpBtn.Click += (_, _) => NavigateUpFolder();
        CreateFolderBtn.Click += (_, _) => CreateSubFolder();
        NewFolderName.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; CreateSubFolder(); }
        };
        FolderSelectBtn.Click += (_, _) => ConfirmFolderSelection();

        PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                if (_decision is not null) Answer(false);
                else if (_folderModalOpen) CloseFolderBrowser();
                else await RequestCloseAsync();
            }
        };
        Closing += (_, e) =>
        {
            if (!_allowClose)
            {
                e.Cancel = true;
                Dispatcher.BeginInvoke(() => _ = RequestCloseAsync());
            }
        };
        Closed += (_, _) => _cancellation?.Dispose();

        ApplyScreen(animate: false);
        Loaded += (_, _) => AnimatePageEnter(++_transitionSeq);
    }

    private void StartAmbientAnimations()
    {
        var blink = new DoubleAnimationUsingKeyFrames { RepeatBehavior = RepeatBehavior.Forever };
        blink.KeyFrames.Add(new DiscreteDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        blink.KeyFrames.Add(new DiscreteDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(540))));
        blink.KeyFrames.Add(new DiscreteDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1080))));
        TitleCursor.BeginAnimation(OpacityProperty, blink);

        UpdatePlaquePulse();
    }

    private void UpdatePlaquePulse()
    {
        var accentHex = _removing
            ? "#FF5C77"
            : _installAction == "downgrade"
                ? "#F6C453"
                : "#82FB9C";
        var plaqueBrush = new SolidColorBrush(ParseColor("#444E82"));
        MonogramPlaque.BorderBrush = plaqueBrush;
        var pulse = new ColorAnimation(
            ParseColor("#232949"),
            ParseColor(accentHex),
            TimeSpan.FromSeconds(2.2))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        plaqueBrush.BeginAnimation(SolidColorBrush.ColorProperty, pulse);
    }

    private static void PulseScale(ScaleTransform transform, double peak = 1.04)
    {
        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(peak, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(95))) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(210))) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
        transform.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        transform.BeginAnimation(ScaleTransform.ScaleYProperty, anim.Clone());
    }

    private void OnDesktopShortcutToggle(object sender, MouseButtonEventArgs e)
    {
        if (_busy) return;
        _createDesktopShortcut = !_createDesktopShortcut;
        UpdateDesktopShortcutVisual(animate: true);
    }

    private void UpdateDesktopShortcutVisual(bool animate)
    {
        DesktopShortcutCard.BorderBrush = Ink(_createDesktopShortcut ? "#82FB9C" : "#444E82");
        DesktopShortcutCard.Background = Ink(_createDesktopShortcut ? "#0E2819" : "#101222");
        ShortcutCheckBox.BorderBrush = Ink(_createDesktopShortcut ? "#82FB9C" : "#444E82");
        ShortcutCheckBox.Background = Ink(_createDesktopShortcut ? "#0E2819" : "#080910");
        ShortcutCheckMark.Visibility = _createDesktopShortcut ? Visibility.Visible : Visibility.Collapsed;
        ShortcutStateTag.Text = _createDesktopShortcut ? "[ativo]" : "[desativado]";
        ShortcutStateTag.Foreground = Ink(_createDesktopShortcut ? "#82FB9C" : "#93B4CC");
        if (animate)
        {
            PulseScale(ShortcutCardScale, 0.985);
            PulseScale(ShortcutMarkScale, 1.25);
        }
    }

    private void OnSelectKeepData(object sender, MouseButtonEventArgs e)
    {
        if (_busy || !_deleteRecords) return;
        _deleteRecords = false;
        UpdateRemovalCardsVisual(animate: true);
    }

    private void OnSelectFullRemoval(object sender, MouseButtonEventArgs e)
    {
        if (_busy || _deleteRecords) return;
        _deleteRecords = true;
        UpdateRemovalCardsVisual(animate: true);
    }

    private void UpdateRemovalCardsVisual(bool animate)
    {
        var keep = !_deleteRecords;
        KeepDataCard.Background = Ink(keep ? "#0E2819" : "#101222");
        KeepDataCard.BorderBrush = Ink(keep ? "#82FB9C" : "#444E82");
        KeepDataRadio.BorderBrush = Ink(keep ? "#82FB9C" : "#444E82");
        KeepDataDot.Visibility = keep ? Visibility.Visible : Visibility.Collapsed;
        KeepDataTag.Text = keep ? "[selecionado]" : "";

        FullRemovalCard.Background = Ink(!keep ? "#240D15" : "#101222");
        FullRemovalCard.BorderBrush = Ink(!keep ? "#FF5C77" : "#444E82");
        FullRemovalRadio.BorderBrush = Ink(!keep ? "#FF5C77" : "#444E82");
        FullRemovalDot.Visibility = !keep ? Visibility.Visible : Visibility.Collapsed;
        FullRemovalTag.Text = !keep ? "[apagar tudo]" : "";

        if (_removing && _screen == "welcome")
            PrimaryAction.Content = _deleteRecords ? "apagar tudo e desinstalar →" : "desinstalar mantendo dados →";

        if (animate)
            PulseScale(keep ? KeepDataScale : FullRemovalScale, 0.985);
    }

    private void AnimatePageEnter(int seq)
    {
        var tt = new TranslateTransform(0, 10);
        Page.RenderTransform = tt;
        Page.Opacity = 0;

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (seq != _transitionSeq) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(250)) { EasingFunction = ease });
        });
    }

    private void TransitionToScreen(string nextScreen, Action? afterApply = null)
    {
        var seq = ++_transitionSeq;
        var fadeOut = new DoubleAnimation(Page.Opacity, 0, TimeSpan.FromMilliseconds(95))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            if (seq != _transitionSeq) return;
            _screen = nextScreen;
            ApplyScreen(animate: false);
            afterApply?.Invoke();
            AnimatePageEnter(seq);
        };
        Page.BeginAnimation(OpacityProperty, fadeOut);
    }

    private void PulsePlaqueCelebration()
    {
        var sx = new DoubleAnimationUsingKeyFrames();
        sx.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        sx.KeyFrames.Add(new EasingDoubleKeyFrame(1.16, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(160))) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        sx.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(380))) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
        PlaqueScale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
        PlaqueScale.BeginAnimation(ScaleTransform.ScaleYProperty, sx.Clone());
    }

    private void ApplyScreen(bool animate = true)
    {
        if (animate)
        {
            TransitionToScreen(_screen);
            return;
        }
        SuccessNote.Visibility = Visibility.Collapsed;
        ErrorCodeBox.Visibility = Visibility.Collapsed;
        VersionBadge.Visibility = Visibility.Collapsed;
        DesktopShortcutCard.Visibility = Visibility.Collapsed;
        RemovalOptions.Visibility = Visibility.Collapsed;
        ProgressArea.Visibility = Visibility.Collapsed;
        Actions.Visibility = Visibility.Visible;
        OptionsPanel.Visibility = Visibility.Collapsed;
        ExtraAction.Visibility = Visibility.Collapsed;
        OptionsAction.Style = (Style)FindResource("GhostBtn");
        _backdrop.SetBusy(_screen == "progress");

        Title = _removing ? "routine :: desinstalar" : "routine :: instalação";
        TitleModeText.Text = _removing ? " :: desinstalar" : $" :: {_installAction}";
        UpdatePlaquePulse();

        var accent = _removing
            ? "#FF5C77"
            : _installAction == "downgrade"
                ? "#F6C453"
                : "#82FB9C";
        PrimaryAction.Background = Ink(accent);
        PrimaryAction.BorderBrush = Ink(accent);
        PrimaryAction.Foreground = Ink("#080910");
        Overline.Foreground = Ink(accent);
        FooterNote.Text = "[ no seu pc · no seu ritmo ]";

        if (_screen == "welcome")
        {
            if (_removing)
            {
                Overline.Text = "> 01 // remover aplicativo";
                Heading.Text = "até o próximo movimento.";
                Description.Text = "escolha abaixo se deseja manter seus registros (padrão) ou remover completamente.";
                RemovalOptions.Visibility = Visibility.Visible;
                UpdateRemovalCardsVisual(animate: false);
                OptionsAction.Content = "↓ exportar backup";
                PrimaryAction.Content = _deleteRecords ? "apagar tudo e desinstalar →" : "desinstalar mantendo dados →";
                if (!_launchedAsUninstaller && _installedVersion is not null)
                {
                    ExtraAction.Content = "← voltar";
                    ExtraAction.Visibility = Visibility.Visible;
                }
            }
            else if (_installAction == "update")
            {
                Overline.Text = $"> 01 // atualização · v{_installedVersion} → v{_releaseVersion}";
                Heading.Text = "nova versão pronta.";
                Description.Text = $"atualiza o routine em {_installationRoot}. seus treinos, diário e evolução permanecem intactos.";
                VersionBadge.Visibility = Visibility.Visible;
                VersionBadge.BorderBrush = Ink("#82FB9C");
                VersionBadgeText.Foreground = Ink("#82FB9C");
                VersionBadgeText.Text = $"[ atualização ]  v{_installedVersion}  →  v{_releaseVersion}";
                DesktopShortcutCard.Visibility = Visibility.Visible;
                OptionsAction.Content = "desinstalar";
                OptionsAction.Style = (Style)FindResource("DangerGhostBtn");
                PrimaryAction.Content = "atualizar routine →";
            }
            else if (_installAction == "repair")
            {
                Overline.Text = $"> 01 // instalado · v{_installedVersion}";
                Heading.Text = "routine já está instalado.";
                Description.Text = $"você já tem a v{_installedVersion} em {_installationRoot}. repare os arquivos mantendo seus dados ou desinstale.";
                VersionBadge.Visibility = Visibility.Visible;
                VersionBadge.BorderBrush = Ink("#444E82");
                VersionBadgeText.Foreground = Ink("#82FB9C");
                VersionBadgeText.Text = $"[ mesma versão ]  v{_installedVersion}  ·  reparo seguro";
                DesktopShortcutCard.Visibility = Visibility.Visible;
                OptionsAction.Content = "desinstalar";
                OptionsAction.Style = (Style)FindResource("DangerGhostBtn");
                PrimaryAction.Content = "reparar instalação →";
            }
            else if (_installAction == "downgrade")
            {
                Overline.Text = $"> 01 // downgrade · v{_installedVersion} → v{_releaseVersion}";
                Heading.Text = "versão anterior detectada.";
                Description.Text = $"a versão v{_installedVersion} está instalada e este pacote é v{_releaseVersion}. seus registros serão mantidos, mas recomendamos exportar um backup.";
                VersionBadge.Visibility = Visibility.Visible;
                VersionBadge.BorderBrush = Ink("#F6C453");
                VersionBadgeText.Foreground = Ink("#F6C453");
                VersionBadgeText.Text = $"[ downgrade ]  v{_installedVersion}  →  v{_releaseVersion}";
                DesktopShortcutCard.Visibility = Visibility.Visible;
                ExtraAction.Content = "↓ backup";
                ExtraAction.Visibility = Visibility.Visible;
                OptionsAction.Content = "desinstalar";
                OptionsAction.Style = (Style)FindResource("DangerGhostBtn");
                PrimaryAction.Content = "fazer downgrade →";
            }
            else
            {
                Overline.Text = $"> 01 // instalação nativa · v{_releaseVersion}";
                Heading.Text = "sua rotina começa aqui.";
                Description.Text = "aplicativo windows 100% nativo em estética terminal 16-bit, com acesso pelo navegador do celular na rede local.";
                DesktopShortcutCard.Visibility = Visibility.Visible;
                OptionsAction.Content = "[ pasta ]";
                PrimaryAction.Content = "instalar routine →";
            }
        }
        else if (_screen == "progress")
        {
            Overline.Text = _removing
                ? "> 02 // removendo arquivos"
                : _installAction == "update"
                    ? "> 02 // atualizando arquivos"
                    : _installAction == "downgrade"
                        ? "> 02 // aplicando downgrade"
                        : _installAction == "repair"
                            ? "> 02 // reparando arquivos"
                            : "> 02 // instalando arquivos";
            Heading.Text = _removing ? "saindo com tudo em ordem." : "preparando seu espaço.";
            Description.Text = _removing
                ? "nenhum outro programa ou componente do windows será alterado."
                : "seus registros existentes serão preservados automaticamente.";
            Actions.Visibility = Visibility.Collapsed;
            ProgressArea.Visibility = Visibility.Visible;
            ProgressFill.BeginAnimation(WidthProperty, null);
            ProgressFill.Width = 0;
            PercentText.Text = "";
            StageText.Text = "conferindo ambiente…";
        }
        else if (_screen == "success")
        {
            Overline.Text = "> ok // concluído";
            Overline.Foreground = Ink("#82FB9C");
            Heading.Text = _removing
                ? "aplicativo removido."
                : _installAction == "update"
                    ? "routine atualizado."
                    : _installAction == "downgrade"
                        ? "downgrade concluído."
                        : _installAction == "repair"
                            ? "instalação reparada."
                            : "routine pronto para abrir.";
            Description.Text = _removing
                ? (_deleteRecords ? "o aplicativo e todos os registros locais foram removidos." : "o aplicativo foi removido e seus registros continuam preservados neste pc.")
                : "abra o aplicativo, monte seu treino e conecte seu celular pelo qr code.";
            SuccessNote.Visibility = Visibility.Visible;
            SuccessText.Text = _removing
                ? (_deleteRecords ? "[ok] remoção completa concluída" : "[ok] dados preservados em %LOCALAPPDATA%\\Routine")
                : $"[ok] routine v{_releaseVersion} pronto" + (_createDesktopShortcut ? " · atalho na área de trabalho criado" : "");
            PrimaryAction.Background = Ink("#82FB9C");
            PrimaryAction.BorderBrush = Ink("#82FB9C");
            PrimaryAction.Foreground = Ink("#080910");
            PrimaryAction.Content = _removing ? "concluir →" : "abrir routine →";
            OptionsAction.Content = _removing && !_deleteRecords ? "abrir pasta de dados" : "fechar";
            PulsePlaqueCelebration();
        }
        else
        {
            ErrorCodeBox.Visibility = Visibility.Visible;
            PrimaryAction.Content = "tentar novamente →";
            OptionsAction.Content = "voltar";
        }
    }

    private async void OnExtraAction()
    {
        if (_busy) return;
        if (_removing && !_launchedAsUninstaller)
        {
            _removing = false;
            TransitionToScreen("welcome");
        }
        else if (!_removing && _installAction == "downgrade")
        {
            await ExportBackupAsync();
        }
    }

    private async Task SecondaryAsync()
    {
        if (_busy) return;
        if (_screen == "welcome" && !_removing)
        {
            if (_installedVersion is not null)
            {
                // Entrar no fluxo de desinstalação com transição suave
                _removing = true;
                _deleteRecords = false;
                TransitionToScreen("welcome");
                return;
            }
            var opening = OptionsPanel.Visibility != Visibility.Visible;
            if (opening)
            {
                OptionsPanel.Visibility = Visibility.Visible;
                OptionsAction.Content = "[ ocultar pasta ]";
                var tt = new TranslateTransform(0, -8);
                OptionsPanel.RenderTransform = tt;
                OptionsPanel.Opacity = 0;
                OptionsPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-8, 0, TimeSpan.FromMilliseconds(200))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
            }
            else
            {
                OptionsAction.Content = "[ pasta ]";
                var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(130));
                fade.Completed += (_, _) => OptionsPanel.Visibility = Visibility.Collapsed;
                OptionsPanel.BeginAnimation(OpacityProperty, fade);
            }
        }
        else if (_screen == "welcome" && _removing)
        {
            await ExportBackupAsync();
        }
        else if (_screen == "success")
        {
            if (_removing && !_deleteRecords && Directory.Exists(WindowsIntegration.DataDirectory))
                Process.Start(new ProcessStartInfo(WindowsIntegration.DataDirectory) { UseShellExecute = true });
            else
            {
                _allowClose = true;
                Close();
            }
        }
        else
        {
            TransitionToScreen("welcome");
        }
    }

    private async Task PrimaryAsync()
    {
        if (_busy || _decision is not null) return;

        if (_screen == "success")
        {
            if (!_removing)
            {
                Process.Start(new ProcessStartInfo(Path.Combine(FolderPath.Text, "Routine.exe"))
                {
                    WorkingDirectory = FolderPath.Text,
                    UseShellExecute = true
                });
            }
            _allowClose = true;
            Close();
            return;
        }

        if (!_removing && _installAction == "downgrade")
        {
            if (!await ConfirmAsync(
                "confirmar downgrade?",
                $"a versão instalada é v{_installedVersion} e este pacote é v{_releaseVersion}. seus registros serão mantidos, mas versões anteriores podem não reconhecer recursos mais novos. deseja continuar?",
                "aplicar downgrade"))
                return;
        }

        if (_removing && _deleteRecords && !_programRemoved)
        {
            if (!await ConfirmAsync(
                "apagar também seus registros?",
                "isso remove permanentemente treinos, diário alimentar, evolução e backups locais em %LOCALAPPDATA%\\Routine. essa ação não pode ser desfeita.",
                "apagar tudo e desinstalar",
                danger: true))
                return;
        }

        if (_screen == "error" && (WindowsIntegration.Running(_installationRoot) || await Task.Run(WindowsIntegration.DataServerRunning)))
        {
            if (!await ConfirmAsync("encerrar o routine?", "o aplicativo e o servidor local serão encerrados para concluir a operação.", "fechar e continuar"))
                return;
            WindowsIntegration.RequestClose(_installationRoot);
            WindowsIntegration.RequestDataServerClose();
            await Task.Delay(1200);
        }

        _busy = true;
        _closeAfterWork = false;
        _cancellation?.Dispose();
        _cancellation = new CancellationTokenSource();
        var token = _cancellation.Token;

        TransitionToScreen("progress");

        var progress = new Progress<InstallProgress>(p =>
        {
            StageText.Text = p.Stage.ToLowerInvariant();
            if (p.Fraction.HasValue)
            {
                var frac = Math.Clamp(p.Fraction.Value, 0, 1);
                PercentText.Text = $"{Math.Round(frac * 100)}%";
                if (ProgressFill.Parent is FrameworkElement track)
                {
                    var targetW = Math.Max(0, (track.ActualWidth - 2) * frac);
                    ProgressFill.BeginAnimation(WidthProperty, new DoubleAnimation(targetW, TimeSpan.FromMilliseconds(180))
                    {
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                    });
                }
            }
        });

        try
        {
            if (WindowsIntegration.Running(_installationRoot) || await Task.Run(WindowsIntegration.DataServerRunning))
                throw new SetupFailure("R-IN-005", "o routine ainda está aberto. feche o aplicativo e o ícone na bandeja para continuar.");

            if (_removing)
            {
                if (!_programRemoved)
                {
                    var failures = await Task.Run(() => InstallEngine.RemoveProgram(_installationRoot, progress));
                    if (failures.Count > 0)
                        throw new SetupFailure("R-UN-002", "alguns arquivos ainda estão em uso. feche o routine e tente novamente.");
                    WindowsIntegration.Unregister(_installationRoot);
                    _programRemoved = true;
                }
                if (_deleteRecords)
                    await Task.Run(() => InstallEngine.RemoveData(WindowsIntegration.DataDirectory));
            }
            else
            {
                var target = Path.GetFullPath(FolderPath.Text);
                var registered = WindowsIntegration.InstalledDirectory;
                if (registered is not null && Directory.Exists(registered) &&
                    !InstallEngine.Full(registered).Equals(InstallEngine.Full(target), StringComparison.OrdinalIgnoreCase))
                    throw new SetupFailure("R-IN-014", "o routine já está instalado em outra pasta. atualize no mesmo local ou desinstale antes.");

                var snapshot = new WindowsIntegration.IntegrationSnapshot();
                var shortcut = _createDesktopShortcut;
                await Task.Run(() =>
                {
                    var exePath = Environment.ProcessPath ?? "";
                    if (PayloadOverlay.TryInspect(exePath, out var overlay))
                    {
                        using var payload = PayloadOverlay.OpenZipStream(exePath, overlay);
                        InstallEngine.Install(payload, target, WindowsIntegration.DataDirectory,
                            r => Dispatcher.Invoke(() => WindowsIntegration.Register(r, shortcut)),
                            () => Dispatcher.Invoke(snapshot.Restore),
                            progress, token,
                            extractHostExe: dest => PayloadOverlay.CopyBaseExecutable(exePath, overlay, dest));
                        return;
                    }
                    using var embedded = Assembly.GetExecutingAssembly().GetManifestResourceStream("Routine.Payload.zip")
                        ?? throw new SetupFailure("R-IN-002", "este arquivo é o aplicativo instalado. abra o instalador Routine-Setup.exe para instalar ou atualizar.");
                    InstallEngine.Install(embedded, target, WindowsIntegration.DataDirectory,
                        r => Dispatcher.Invoke(() => WindowsIntegration.Register(r, shortcut)),
                        () => Dispatcher.Invoke(snapshot.Restore),
                        progress, token);
                });
            }

            _busy = false;
            if (_closeAfterWork) { _allowClose = true; Close(); return; }
            TransitionToScreen("success");
        }
        catch (OperationCanceledException)
        {
            _busy = false;
            if (_closeAfterWork) { _allowClose = true; Close(); }
            else { TransitionToScreen("welcome"); }
        }
        catch (Exception error)
        {
            _busy = false;
            Log(error);
            var known = error.GetBaseException() as SetupFailure;
            TransitionToScreen("error", () =>
            {
                Overline.Text = "> erro // ação necessária";
                Heading.Text = known?.Code == "R-IN-005" ? "o routine está aberto." : "não foi possível concluir.";
                Description.Text = known?.Message ?? "confira as permissões da pasta e tente novamente. seus registros foram preservados.";
                ErrorCode.Text = known?.Code ?? (_removing ? "R-UN-001" : "R-IN-001");
            });
        }
    }

    // ─── Native 16-bit In-App Folder Browser ────────────────────────────────
    private void OpenFolderBrowser(string initial)
    {
        if (_busy || _folderModalOpen) return;
        _folderModalOpen = true;
        var start = initial;
        if (string.IsNullOrWhiteSpace(start) || !Directory.Exists(start))
            start = Path.GetDirectoryName(initial) ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!Directory.Exists(start))
            start = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        PopulateDrives();
        LoadFolderDirectory(start);

        FolderOverlay.Visibility = Visibility.Visible;
        FolderOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        var pop = new DoubleAnimation(0.95, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        FolderScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        FolderScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop.Clone());
        MainContent.IsEnabled = false;
    }

    private void CloseFolderBrowser()
    {
        if (!_folderModalOpen) return;
        _folderModalOpen = false;
        MainContent.IsEnabled = true;

        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(FolderOverlay.Opacity, 0, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease };
        var shrink = new DoubleAnimation(1.0, 0.96, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            if (!_folderModalOpen) FolderOverlay.Visibility = Visibility.Collapsed;
        };
        FolderOverlay.BeginAnimation(OpacityProperty, fade);
        FolderScale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
        FolderScale.BeginAnimation(ScaleTransform.ScaleYProperty, shrink.Clone());
    }

    private void OnFolderBackdropClick(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, FolderOverlay))
        {
            e.Handled = true;
            CloseFolderBrowser();
        }
    }

    private void PopulateDrives()
    {
        DrivePills.Children.Clear();
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.IsReady))
        {
            var root = drive.RootDirectory.FullName;
            var btn = new Button
            {
                Content = root.TrimEnd('\\'),
                Style = (Style)FindResource("GhostBtn"),
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(0, 0, 6, 4)
            };
            btn.Click += (_, _) => LoadFolderDirectory(root);
            DrivePills.Children.Add(btn);
        }
    }

    private void LoadFolderDirectory(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            if (!Directory.Exists(full)) return;
            _browserPath = full;
            FolderCurrentPath.Text = full;
            var resolved = string.Equals(Path.GetFileName(full.TrimEnd('\\')), "Routine", StringComparison.OrdinalIgnoreCase)
                ? full
                : Path.Combine(full, "Routine");
            FolderPreviewTarget.Text = $"destino: {resolved}";

            FolderList.Children.Clear();
            var dirs = Directory.EnumerateDirectories(full)
                .Where(d =>
                {
                    try
                    {
                        var attr = File.GetAttributes(d);
                        return (attr & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) == 0;
                    }
                    catch { return false; }
                })
                .OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (dirs.Count == 0)
            {
                FolderList.Children.Add(new TextBlock
                {
                    Text = "(nenhuma subpasta visível aqui)",
                    FontFamily = (FontFamily)FindResource("MonoFont"),
                    FontSize = 11.5,
                    Foreground = Ink("#93B4CC"),
                    Margin = new Thickness(10, 12, 10, 12)
                });
                return;
            }

            foreach (var dir in dirs)
            {
                var name = Path.GetFileName(dir);
                var row = new Button
                {
                    Content = $"> {name}/",
                    Style = (Style)FindResource("FolderRowBtn"),
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                row.Click += (_, _) => LoadFolderDirectory(dir);
                FolderList.Children.Add(row);
            }
        }
        catch
        {
            FolderList.Children.Clear();
            FolderList.Children.Add(new TextBlock
            {
                Text = "sem permissão para listar esta pasta.",
                FontFamily = (FontFamily)FindResource("MonoFont"),
                FontSize = 11.5,
                Foreground = Ink("#FF5C77"),
                Margin = new Thickness(10, 12, 10, 12)
            });
        }
    }

    private void NavigateUpFolder()
    {
        if (string.IsNullOrWhiteSpace(_browserPath)) return;
        var parent = Directory.GetParent(_browserPath.TrimEnd('\\'));
        if (parent is not null) LoadFolderDirectory(parent.FullName);
    }

    private void CreateSubFolder()
    {
        var name = (NewFolderName.Text ?? "").Trim();
        if (string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return;
        try
        {
            var next = Path.Combine(_browserPath, name);
            Directory.CreateDirectory(next);
            NewFolderName.Text = "";
            LoadFolderDirectory(next);
        }
        catch { }
    }

    private void ConfirmFolderSelection()
    {
        if (!string.IsNullOrWhiteSpace(_browserPath))
        {
            FolderPath.Text = string.Equals(Path.GetFileName(_browserPath.TrimEnd('\\')), "Routine", StringComparison.OrdinalIgnoreCase)
                ? _browserPath
                : Path.Combine(_browserPath, "Routine");
        }
        CloseFolderBrowser();
    }

    private async Task ExportBackupAsync()
    {
        if (await Task.Run(WindowsIntegration.DataServerRunning))
        {
            await ConfirmAsync("feche o routine primeiro", "encerre o routine para exportar uma cópia consistente dos seus registros.", "entendi");
            return;
        }
        var picker = new SaveFileDialog
        {
            Title = "guardar backup do routine",
            Filter = "Backup Routine (*.zip)|*.zip",
            FileName = $"Routine-registros-{DateTime.Now:yyyy-MM-dd}.zip",
            OverwritePrompt = true
        };
        if (picker.ShowDialog(this) != true) return;
        try
        {
            WindowsIntegration.ExportData(picker.FileName);
            if (_removing) OptionsAction.Content = "✓ backup exportado";
            else ExtraAction.Content = "✓ backup salvo";
        }
        catch (Exception e)
        {
            Log(e);
            await ConfirmAsync("erro ao exportar", e.GetBaseException().Message, "entendi");
        }
    }

    private Task<bool> ConfirmAsync(string title, string text, string action, bool danger = false)
    {
        if (_decision is not null) return Task.FromResult(false);
        _decision = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        DialogHeading.Text = $"> {title}";
        DialogDescription.Text = text;
        ConfirmAction.Content = action;
        ConfirmAction.Background = Ink(danger ? "#FF5C77" : "#82FB9C");
        ConfirmAction.BorderBrush = Ink(danger ? "#FF5C77" : "#82FB9C");
        ConfirmAction.Foreground = Ink("#080910");
        DialogOverlay.Visibility = Visibility.Visible;
        DialogOverlay.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        var pop = new DoubleAnimation(0.95, 1.0, TimeSpan.FromMilliseconds(180)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        DialogScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        DialogScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop.Clone());
        MainContent.IsEnabled = false;
        return _decision.Task;
    }

    private void OnDialogBackdropClick(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, DialogOverlay))
        {
            e.Handled = true;
            Answer(false);
        }
    }

    private void Answer(bool value)
    {
        if (_decision is null) return;
        var pending = _decision;
        _decision = null;
        MainContent.IsEnabled = true;

        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var fade = new DoubleAnimation(DialogOverlay.Opacity, 0, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease };
        var shrink = new DoubleAnimation(1.0, 0.96, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            if (_decision is null) DialogOverlay.Visibility = Visibility.Collapsed;
        };
        DialogOverlay.BeginAnimation(OpacityProperty, fade);
        DialogScale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
        DialogScale.BeginAnimation(ScaleTransform.ScaleYProperty, shrink.Clone());

        pending.TrySetResult(value);
    }

    private async Task RequestCloseAsync()
    {
        if (_decision is not null || _allowClose) return;
        if (_busy)
        {
            if (!await ConfirmAsync("interromper operação?", "os arquivos temporários serão limpos e seus registros existentes permanecerão intactos.", "interromper"))
                return;
            _closeAfterWork = true;
            _cancellation?.Cancel();
            if (_busy) return;
        }
        _allowClose = true;
        Close();
    }

    private static void Log(Exception error)
    {
        try
        {
            var folder = Path.Combine(WindowsIntegration.DataDirectory, ".runtime");
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, "setup-diagnostics.log");
            File.AppendAllText(file, $"{DateTimeOffset.Now:O} {error}{Environment.NewLine}");
        }
        catch { }
    }

    /// <summary>
    /// Campo pixelado vivo 5-tons Phosphor nas bordas do instalador (zona central 100% protegida).
    /// </summary>
    private sealed class SetupPixelBackdrop : FrameworkElement
    {
        private readonly DispatcherTimer _timer;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly SolidColorBrush[] _ramp;
        private Point? _pointer;
        private double _heat;
        private bool _busy;

        public SetupPixelBackdrop()
        {
            ClipToBounds = true;
            SnapsToDevicePixels = true;
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);

            var hexes = new[] { "#122B20", "#1E593B", "#39A66A", "#82FB9C", "#D6FFE0" };
            _ramp = new SolidColorBrush[hexes.Length];
            for (var i = 0; i < hexes.Length; i++)
            {
                var b = new SolidColorBrush(ParseColor(hexes[i]));
                b.Freeze();
                _ramp[i] = b;
            }

            _timer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(60)
            };
            _timer.Tick += (_, _) =>
            {
                if (!_pointer.HasValue && _heat > 0.01)
                    _heat = Math.Max(0, _heat - 0.08);
                InvalidateVisual();
            };

            Loaded += (_, _) => _timer.Start();
            Unloaded += (_, _) => _timer.Stop();
        }

        public void SetPointer(Point? pt)
        {
            _pointer = pt;
            if (pt.HasValue) _heat = 1.0;
        }

        public void SetBusy(bool busy) => _busy = busy;

        private static double Hash(int x, int y)
        {
            unchecked
            {
                var h = (uint)(x * 374761393 + y * 668265263 + 1013904223);
                h = (h ^ (h >> 13)) * 1274126177;
                h ^= h >> 16;
                return (h & 0xFFFF) / 65535.0;
            }
        }

        protected override void OnRender(DrawingContext dc)
        {
            var w = ActualWidth;
            var h = ActualHeight;
            if (w <= 8 || h <= 8) return;

            const double cell = 12.0;
            const double px = 9.0;
            var cols = (int)Math.Ceiling(w / cell);
            var rows = (int)Math.Ceiling(h / cell);
            var speed = _busy ? 2.4 : 1.05;
            var t = _clock.Elapsed.TotalSeconds * speed;

            for (var r = 0; r < rows; r++)
            {
                var ny = r / (double)Math.Max(1, rows - 1);
                for (var c = 0; c < cols; c++)
                {
                    var nx = c / (double)Math.Max(1, cols - 1);

                    // Zona central 100% protegida para leitura impecável do instalador
                    var dx = (nx - 0.5) / 0.42;
                    var dy = (ny - 0.5) / 0.43;
                    var dist2 = dx * dx + dy * dy;
                    if (dist2 < 1.0) continue;

                    var clearance = Math.Clamp((dist2 - 1.0) / 0.65, 0.0, 1.0);
                    var edgeX = Math.Abs(nx - 0.5) * 2.0;
                    var edgeY = Math.Abs(ny - 0.5) * 2.0;
                    var corner = (Math.Pow(edgeX, 2.0) * 0.55 + Math.Pow(edgeY, 2.0) * 0.45) * clearance;

                    var boost = 0.0;
                    if (_pointer is Point mp && _heat > 0.01)
                    {
                        var d = double.Hypot(c * cell + px * 0.5 - mp.X, r * cell + px * 0.5 - mp.Y);
                        if (d < 110)
                        {
                            var n = 1.0 - d / 110.0;
                            boost = n * n * _heat * clearance;
                        }
                    }

                    var rnd = Hash(c, r);
                    if (rnd > corner && boost < 0.25) continue;

                    var phase = Hash(c + 19, r + 37) * Math.PI * 2.0;
                    var wave = 0.5 + 0.5 * Math.Sin(t + phase + nx * 2.0 - ny * 1.8);
                    var energy = Math.Clamp(corner * 0.48 + wave * 0.36 + boost * 0.72, 0.0, 0.999);
                    var idx = Math.Clamp((int)(energy * _ramp.Length), 0, _ramp.Length - 1);
                    dc.DrawRectangle(_ramp[idx], null, new Rect(c * cell, r * cell, px, px));
                }
            }
        }
    }
}
