using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using RoutineDesktop.Controls;
using RoutineDesktop.Models;
using RoutineDesktop.Services;
using RoutineDesktop.Theme;
using RoutineDesktop.Views;

namespace RoutineDesktop;

public partial class MainWindow : Window
{
    private readonly RoutineApiClient _api;
    private readonly ServerProcessManager _server;
    private readonly RoutinePaths _paths;
    private readonly Action _enterPhoneOnly;
    private readonly Action _requestExit;

    private readonly Dictionary<string, Button> _navButtons = [];
    private readonly Dictionary<string, Action<bool>> _navActiveUpdaters = [];
    private readonly ToastHost _toasts;
    private readonly MiniHudWidget _miniHud;
    private string _currentTab = "overview";
    private string _profileSubTab = "summary";
    private bool _sidebarCollapsed;
    private bool _allowClose;
    private readonly Action<SuitePalette> _themeChangedHandler;
    private readonly Action _stateChangedHandler;
    private readonly Action _hydrationChangedHandler;
    private readonly Action _syncStatusHandler;
    private readonly Action<RoutineState, int> _conflictHandler;
    private int _themeSweepSeq;
    private TrainingSessionView? _activeTrainingView;
    private TrainingSessionView? _pausedTrainingView;

    public bool HasActiveTraining => _activeTrainingView is not null || _pausedTrainingView is not null;

    private static readonly (string Key, string Icon, string Label, string Path, int Group)[] NavItems =
    [
        ("overview", "overview", "visão geral",  "~/visao-geral", 0),
        ("profile",  "profile",  "perfil",       "~/perfil",      0),
        ("workouts", "workouts", "meus treinos", "~/treinos",     1),
        ("diary",    "diary",    "diário",       "~/diario",      1),
        ("reports",  "report",   "relatórios",   "~/relatorios",  1),
        ("mobile",   "mobile",   "celular",      "~/celular",     2),
        ("settings", "settings", "ajustes",      "~/ajustes",     2)
    ];

    public MainWindow(
        RoutineApiClient api,
        ServerProcessManager server,
        RoutinePaths paths,
        Action enterPhoneOnly,
        Action requestExit)
    {
        InitializeComponent();
        _api = api;
        _server = server;
        _paths = paths;
        _enterPhoneOnly = enterPhoneOnly;
        _requestExit = requestExit;

        _sidebarCollapsed = _api.Preferences.SidebarCollapsed;
        SuiteThemes.Apply(_api.Preferences.ThemeId);
        _toasts = new ToastHost(ToastStack, () => _api.Preferences.ReducedMotion);
        _miniHud = new MiniHudWidget();
        MiniHudHost.Content = _miniHud;

        BuildNavigation();
        ApplySidebarState();
        ApplyAtmosphere();

        _themeChangedHandler = palette => Dispatcher.Invoke(() =>
        {
            VersionLabel.Text = $"v.1.2 - {palette.DisplayName}";
            ApplyAtmosphere();
            UpdateChromeStatus();
            if (_currentTab != "training") RenderCurrentTab(animate: false, preserveScroll: true);
        });
        SuiteThemes.ThemeChanged += _themeChangedHandler;
        VersionLabel.Text = $"v.1.2 - {SuiteThemes.Current.DisplayName}";

        _stateChangedHandler = () => Dispatcher.Invoke(() =>
        {
            UpdateChromeStatus();
            if (_currentTab == "training") return;
            if (Viewport.Content is DiaryView diary)
            {
                diary.HandleExternalStateChanged();
                return;
            }
            if (Viewport.Content is OverviewView ov)
                ov.SyncHydration();
            if (ModalOverlay.Visibility == Visibility.Visible ||
                Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase)
            {
                return;
            }
            RenderCurrentTab(animate: false, preserveScroll: true);
        });
        _hydrationChangedHandler = () => Dispatcher.Invoke(() =>
        {
            UpdateChromeStatus();
            if (_currentTab == "training") return;
            if (Viewport.Content is OverviewView ov)
            {
                ov.SyncHydration();
                return;
            }
            if (Viewport.Content is DiaryView dv)
            {
                dv.SyncHydration();
                return;
            }
            if (Viewport.Content is ProfileView or ReportsView)
                RenderCurrentTab(animate: false, preserveScroll: true);
        });
        _syncStatusHandler = () => Dispatcher.Invoke(UpdateChromeStatus);
        _conflictHandler = (remote, rev) => Dispatcher.Invoke(() => ShowConflictModal(remote, rev));

        _api.StateChanged += _stateChangedHandler;
        _api.HydrationChanged += _hydrationChangedHandler;
        _api.SyncStatusChanged += _syncStatusHandler;
        _api.ConflictDetected += _conflictHandler;

        PreviewKeyDown += OnWindowPreviewKeyDown;
        StateChanged += (_, _) =>
        {
            MaxRestoreBtn.Content = WindowState == WindowState.Maximized ? "❐" : "□";
            RootBorder.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        };

        UpdateChromeStatus();
        NavigateTo("overview");
    }

    private void BuildNavigation()
    {
        NavStack.Children.Clear();
        _navButtons.Clear();
        _navActiveUpdaters.Clear();

        var lastGroup = -1;
        for (var i = 0; i < NavItems.Length; i++)
        {
            var (key, icon, label, _, group) = NavItems[i];
            if (lastGroup != -1 && group != lastGroup)
            {
                NavStack.Children.Add(new Border
                {
                    Height = 1,
                    Background = UiFactory.Brush("EdgeBrush"),
                    Margin = new Thickness(10, 8, 10, 8),
                    SnapsToDevicePixels = true
                });
            }
            lastGroup = group;
            var shortcutNum = (i + 1).ToString();

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var ico = PixelIcons.Create(icon, 16);
            ico.VerticalAlignment = VerticalAlignment.Center;
            ico.Margin = new Thickness(0, 0, 12, 0);
            Grid.SetColumn(ico, 0);
            row.Children.Add(ico);

            var txt = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, Tag = "nav-label" };
            Grid.SetColumn(txt, 1);
            row.Children.Add(txt);

            var num = new TextBlock
            {
                Text = shortcutNum,
                FontSize = 10,
                Foreground = UiFactory.Brush("MetaBrush"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0),
                Tag = "nav-hint"
            };
            Grid.SetColumn(num, 2);
            row.Children.Add(num);

            var btn = new Button
            {
                Style = UiFactory.StyleOf("NavButtonStyle"),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = row,
                ToolTip = $"{label}  [ctrl+{shortcutNum}]"
            };
            _navActiveUpdaters[key] = MotionKit.AttachNavPulse(ico, btn, () => _api.Preferences.ReducedMotion);
            btn.Click += (_, _) => NavigateTo(key);
            _navButtons[key] = btn;
            NavStack.Children.Add(btn);
        }
    }

    public void NavigateTo(string tab) => NavigateTo(tab, null);

    public void NavigateTo(string tab, string? subTab)
    {
        if (tab == "history") { tab = "profile"; subTab ??= "evolution"; }
        else if (tab == "report") { tab = "reports"; }

        if (tab == "profile" && !string.IsNullOrWhiteSpace(subTab))
            _profileSubTab = subTab;

        if (_activeTrainingView is not null && tab != "training")
        {
            ShowConfirmModal(
                "treino em andamento",
                "você tem um treino ativo. deseja pausar e navegar? você pode retomar pela pílula no canto inferior esquerdo.",
                "pausar e sair",
                () =>
                {
                    _activeTrainingView.PauseForNavigation();
                    _pausedTrainingView = _activeTrainingView;
                    _activeTrainingView = null;
                    _ = _api.SendPresenceAsync(false);
                    NavigateTo(tab, subTab);
                });
            return;
        }

        if (Viewport.Content is DiaryView currentDiary && tab != "diary")
            currentDiary.FlushPendingSave();

        var prevTab = _currentTab;
        var prevIdx = Array.FindIndex(NavItems, n => n.Key == prevTab);
        var nextIdx = Array.FindIndex(NavItems, n => n.Key == tab);
        var navDirection = prevIdx >= 0 && nextIdx >= 0 ? Math.Sign(nextIdx - prevIdx) : 0;

        _currentTab = tab;
        foreach (var (k, btn) in _navButtons)
        {
            var active = k == tab;
            btn.Tag = active ? "active" : null;
            if (_navActiveUpdaters.TryGetValue(k, out var setActive))
                setActive(active);
        }

        var info = NavItems.FirstOrDefault(n => n.Key == tab);
        var nextCrumb = tab == "profile" && _profileSubTab == "evolution"
            ? "~/perfil/evolucao"
            : (string.IsNullOrEmpty(info.Path) ? $"~/{tab}" : info.Path);
        MotionKit.AnimateTerminalText(BreadcrumbText, nextCrumb, _api.Preferences.ReducedMotion);
        RenderCurrentTab(animate: true, navDirection: navDirection);
        UpdateMiniHud();
    }

    public void StartWorkout(WorkoutData workout)
    {
        _pausedTrainingView = null;
        _currentTab = "training";
        foreach (var btn in _navButtons.Values) btn.Tag = null;
        foreach (var setActive in _navActiveUpdaters.Values) setActive(false);
        MotionKit.AnimateTerminalText(BreadcrumbText, $"~/treino/{workout.Name.ToLowerInvariant()}", _api.Preferences.ReducedMotion);

        _activeTrainingView = new TrainingSessionView(
            _api,
            workout,
            onFinish: () =>
            {
                _activeTrainingView = null;
                _pausedTrainingView = null;
                _ = _api.SendPresenceAsync(false);
                NavigateTo("overview");
            },
            showModal: ShowModal,
            closeModal: CloseModal);

        _ = _api.SendPresenceAsync(true, "treino em andamento");
        MotionKit.TransitionViewport(Viewport, _activeTrainingView, _api.Preferences.ReducedMotion, 1);
        UpdateMiniHud();
    }

    private void ResumePausedWorkout()
    {
        if (_pausedTrainingView is null) return;
        _activeTrainingView = _pausedTrainingView;
        _pausedTrainingView = null;
        _currentTab = "training";
        foreach (var btn in _navButtons.Values) btn.Tag = null;
        foreach (var setActive in _navActiveUpdaters.Values) setActive(false);
        MotionKit.AnimateTerminalText(BreadcrumbText, $"~/treino/{_activeTrainingView.WorkoutName.ToLowerInvariant()}", _api.Preferences.ReducedMotion);
        _activeTrainingView.ResumeFromNavigation();
        _ = _api.SendPresenceAsync(true, "treino em andamento");
        MotionKit.TransitionViewport(Viewport, _activeTrainingView, _api.Preferences.ReducedMotion, 1);
        UpdateMiniHud();
    }

    private void UpdateMiniHud()
    {
        // Oculto quando ocioso ou já dentro do treino; aparece APENAS se houver treino pausado.
        if (_currentTab == "training" || _pausedTrainingView is null)
        {
            MiniHudHost.Visibility = Visibility.Collapsed;
            return;
        }

        MiniHudHost.Visibility = Visibility.Visible;
        _miniHud.UpdatePausedSession(
            _pausedTrainingView.WorkoutName,
            _pausedTrainingView.ProgressSummary,
            _pausedTrainingView.ProgressFraction,
            onResume: ResumePausedWorkout,
            onDiscard: () =>
            {
                ShowConfirmModal(
                    "descartar treino pausado",
                    $"deseja descartar o progresso pausado de \"{_pausedTrainingView.WorkoutName}\"?",
                    "descartar",
                    () =>
                    {
                        _pausedTrainingView = null;
                        UpdateMiniHud();
                        ToastHub.Ok("treino pausado descartado");
                    },
                    danger: true);
            });
    }

    private double CaptureCurrentScrollOffset() =>
        (Viewport.Content as UserControl)?.Content is ScrollViewer sv ? sv.VerticalOffset : 0;

    private void RenderCurrentTab(bool animate = false, bool preserveScroll = false, int navDirection = 0)
    {
        var savedScroll = preserveScroll ? CaptureCurrentScrollOffset() : 0;

        UIElement nextView = _currentTab switch
        {
            "overview" => new OverviewView(_api, StartWorkout, NavigateTo, ShowModal, CloseModal),
            "workouts" => new WorkoutsView(_api, StartWorkout, ShowModal, CloseModal),
            "diary"    => new DiaryView(_api, ShowModal, CloseModal),
            "reports"  => new ReportsView(_api, embedded: false),
            "profile"  => new ProfileView(_api, NavigateTo, ShowModal, CloseModal, _profileSubTab, s => { _profileSubTab = s; MotionKit.AnimateTerminalText(BreadcrumbText, s == "evolution" ? "~/perfil/evolucao" : "~/perfil", _api.Preferences.ReducedMotion); }),
            "mobile"   => new MobileView(_api, _enterPhoneOnly, ShowConfirmModal),
            "settings" => new SettingsView(_api, _paths, ShowModal, CloseModal, () => { ApplyAtmosphere(); UpdateChromeStatus(); }, ApplyThemeWithTransition),
            _          => new OverviewView(_api, StartWorkout, NavigateTo, ShowModal, CloseModal)
        };

        if (preserveScroll && savedScroll > 0 && (nextView as UserControl)?.Content is ScrollViewer nextSv)
            nextSv.Loaded += (_, _) => nextSv.ScrollToVerticalOffset(savedScroll);

        if (animate)
            MotionKit.TransitionViewport(Viewport, nextView, _api.Preferences.ReducedMotion, navDirection);
        else
            Viewport.Content = nextView;
    }

    public void ApplyThemeWithTransition(string themeId)
    {
        var w = RootBorder.ActualWidth;
        var h = RootBorder.ActualHeight;
        if (_api.Preferences.ReducedMotion || w <= 1 || h <= 1)
        {
            SuiteThemes.Apply(themeId);
            return;
        }

        var seq = ++_themeSweepSeq;
        try
        {
            var dpi = VisualTreeHelper.GetDpi(RootBorder);
            var pxW = Math.Max(1, (int)Math.Round(w * dpi.DpiScaleX));
            var pxH = Math.Max(1, (int)Math.Round(h * dpi.DpiScaleY));
            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(pxW, pxH, dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            rtb.Render(RootBorder);
            rtb.Freeze();

            ThemeSnapshotImage.Source = rtb;
            var clipRect = new RectangleGeometry(new Rect(0, 0, w, h));
            ThemeSnapshotImage.Clip = clipRect;
            ThemeSweepOverlay.Visibility = Visibility.Visible;

            SuiteThemes.Apply(themeId);

            var accentColor = SuiteThemes.Parse(SuiteThemes.Current.Accent);
            ThemeSweepTrail.Background = new LinearGradientBrush(
                Color.FromArgb(0x00, accentColor.R, accentColor.G, accentColor.B),
                Color.FromArgb(0x48, accentColor.R, accentColor.G, accentColor.B),
                90.0);

            var ease = new System.Windows.Media.Animation.QuinticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
            var duration = TimeSpan.FromMilliseconds(250);

            var beamAnim = new System.Windows.Media.Animation.DoubleAnimation(-22, h, duration) { EasingFunction = ease };
            var clipAnim = new System.Windows.Media.Animation.RectAnimation(
                new Rect(0, 0, w, h),
                new Rect(0, h, w, 0),
                duration) { EasingFunction = ease };

            beamAnim.Completed += (_, _) =>
            {
                if (seq != _themeSweepSeq) return;
                ThemeSweepOverlay.Visibility = Visibility.Collapsed;
                ThemeSnapshotImage.Source = null;
                ThemeSnapshotImage.Clip = null;
            };

            ThemeSweepBeamTranslate.BeginAnimation(TranslateTransform.YProperty, beamAnim);
            clipRect.BeginAnimation(RectangleGeometry.RectProperty, clipAnim);
        }
        catch
        {
            ThemeSweepOverlay.Visibility = Visibility.Collapsed;
            ThemeSnapshotImage.Source = null;
            SuiteThemes.Apply(themeId);
        }
    }

    private int _modalAnimSeq;

    public void ShowModal(UIElement content)
    {
        var seq = ++_modalAnimSeq;
        ModalContent.Content = content;
        ModalOverlay.Visibility = Visibility.Visible;

        if (_api.Preferences.ReducedMotion)
        {
            ModalOverlay.BeginAnimation(OpacityProperty, null);
            ModalOverlay.Opacity = 1;
            ModalScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            ModalScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            ModalScale.ScaleX = 1;
            ModalScale.ScaleY = 1;
            return;
        }

        var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut };
        ModalOverlay.BeginAnimation(OpacityProperty,
            new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
        var pop = new System.Windows.Media.Animation.DoubleAnimation(0.96, 1.0, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease };
        ModalScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        ModalScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop.Clone());
        _ = seq;
    }

    public void CloseModal()
    {
        if (ModalOverlay.Visibility != Visibility.Visible) return;
        var seq = ++_modalAnimSeq;

        if (_api.Preferences.ReducedMotion)
        {
            ModalOverlay.Visibility = Visibility.Collapsed;
            ModalContent.Content = null;
            return;
        }

        var ease = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn };
        var fade = new System.Windows.Media.Animation.DoubleAnimation(ModalOverlay.Opacity, 0, TimeSpan.FromMilliseconds(135)) { EasingFunction = ease };
        var shrink = new System.Windows.Media.Animation.DoubleAnimation(1.0, 0.96, TimeSpan.FromMilliseconds(135)) { EasingFunction = ease };
        fade.Completed += (_, _) =>
        {
            if (seq != _modalAnimSeq) return;
            ModalOverlay.Visibility = Visibility.Collapsed;
            ModalContent.Content = null;
        };
        ModalOverlay.BeginAnimation(OpacityProperty, fade);
        ModalScale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
        ModalScale.BeginAnimation(ScaleTransform.ScaleYProperty, shrink.Clone());
    }

    private void OnModalBackdropClick(object sender, MouseButtonEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, ModalOverlay))
        {
            e.Handled = true;
            CloseModal();
        }
    }

    public void ShowConfirmModal(string title, string message, string confirmLabel, Action onConfirm, bool danger = false)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock
        {
            Text = $"> {title.ToLowerInvariant()}",
            Style = UiFactory.StyleOf("SectionTitleStyle"),
            Margin = new Thickness(0, 0, 0, 10)
        });
        sp.Children.Add(new TextBlock
        {
            Text = message,
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            Margin = new Thickness(0, 0, 0, 18)
        });
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var cancel = UiFactory.CreateButton("cancelar", CloseModal);
        cancel.Margin = new Thickness(0, 0, 8, 0);
        var confirm = UiFactory.CreateButton(confirmLabel, () =>
        {
            CloseModal();
            onConfirm();
        }, danger ? "DangerButtonStyle" : "PrimaryButtonStyle");
        actions.Children.Add(cancel);
        actions.Children.Add(confirm);
        sp.Children.Add(actions);
        ShowModal(sp);
    }

    private void ShowConflictModal(RoutineState remote, int remoteRev)
    {
        ShowConfirmModal(
            "conflito de sincronização",
            $"o servidor recebeu uma revisão mais nova (rev {remoteRev}, provavelmente do celular). deseja recarregar a versão mais recente do servidor?",
            "carregar servidor",
            () => _ = _api.LoadStateAsync());
    }

    private void UpdateChromeStatus()
    {
        var cycle = _api.GetCurrentCycle();
        StatusCenter.Text = $"[ ciclo: {cycle.Name.ToLowerInvariant()} · rev {_api.Revision} ]";

        if (_api.IsConnected && !_api.HasPendingOutbox)
        {
            ConnectionPill.Background = UiFactory.Brush("AccentSurfaceBrush");
            ConnectionPill.BorderBrush = UiFactory.Brush("AccentDimBrush");
            ConnectionPillText.Foreground = UiFactory.Brush("AccentBrush");
            ConnectionPillText.Text = $"online · rev {_api.Revision}";
            SyncBanner.Visibility = Visibility.Collapsed;
        }
        else
        {
            ConnectionPill.Background = UiFactory.Brush("WarnSurfaceBrush");
            ConnectionPill.BorderBrush = UiFactory.Brush("WarnBrush");
            ConnectionPillText.Foreground = UiFactory.Brush("WarnBrush");
            ConnectionPillText.Text = _api.HasPendingOutbox ? "pendente" : "offline";
            SyncBannerText.Text = _api.HasPendingOutbox
                ? "alterações locais aguardando sincronização com o servidor."
                : $"sem conexão com o serviço local ({_api.LastSyncError ?? "tentando reconectar"}).";
            SyncBanner.Visibility = Visibility.Visible;
        }
    }

    private void ApplyAtmosphere()
    {
        MotionKit.AttachCursorBlink(TerminalCursor, _api.Preferences.ReducedMotion);
        if (_api.Preferences.AmbientDither)
        {
            DitherLayer.Fill = MotionKit.CreateBayerDitherBrush();
            DitherLayer.OpacityMask = new RadialGradientBrush
            {
                Center = new Point(0.5, 0.45),
                GradientOrigin = new Point(0.5, 0.45),
                RadiusX = 0.65,
                RadiusY = 0.65,
                GradientStops =
                [
                    new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 0.35),
                    new GradientStop(Color.FromArgb(0xFF, 0, 0, 0), 0.98)
                ]
            };
            DitherLayer.Visibility = Visibility.Visible;
        }
        else
        {
            DitherLayer.Visibility = Visibility.Collapsed;
        }
    }

    private void ApplySidebarState(bool animate = false)
    {
        var targetWidth = _sidebarCollapsed ? 60.0 : 240.0;
        var reduced = _api.Preferences.ReducedMotion;
        if (animate)
            MotionKit.AnimateSidebarWidth(SidebarBorder, targetWidth, reduced);
        else
            SidebarBorder.Width = targetWidth;

        CollapseSidebarBtn.Content = _sidebarCollapsed ? "»" : "«";
        VersionLabel.Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;

        foreach (var btn in _navButtons.Values)
        {
            if (btn.Content is Grid g && g.Children.Count >= 3)
            {
                var ico = (FrameworkElement)g.Children[0];
                var txt = (FrameworkElement)g.Children[1];
                var num = (FrameworkElement)g.Children[2];

                ico.Margin = _sidebarCollapsed ? new Thickness(0) : new Thickness(0, 0, 12, 0);
                if (_sidebarCollapsed)
                {
                    txt.Visibility = Visibility.Collapsed;
                    num.Visibility = Visibility.Collapsed;
                }
                else
                {
                    txt.Visibility = Visibility.Visible;
                    num.Visibility = Visibility.Visible;
                    if (animate && !reduced)
                    {
                        var fade = new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160));
                        txt.BeginAnimation(OpacityProperty, fade);
                        num.BeginAnimation(OpacityProperty, fade);
                    }
                    else
                    {
                        txt.Opacity = 1;
                        num.Opacity = 1;
                    }
                }
            }
            btn.HorizontalContentAlignment = _sidebarCollapsed ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            btn.Padding = _sidebarCollapsed ? new Thickness(0, 12, 2, 12) : new Thickness(16, 12, 16, 12);
        }
    }

    private void OnToggleSidebar(object sender, RoutedEventArgs e)
    {
        _sidebarCollapsed = !_sidebarCollapsed;
        _api.Preferences.SidebarCollapsed = _sidebarCollapsed;
        _api.SavePreferences(_api.Preferences);
        ApplySidebarState(animate: true);
    }

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            if (e.Key == Key.K)
            {
                e.Handled = true;
                OpenCommandPalette();
                return;
            }
            var idx = e.Key switch
            {
                Key.D1 or Key.NumPad1 => 0,
                Key.D2 or Key.NumPad2 => 1,
                Key.D3 or Key.NumPad3 => 2,
                Key.D4 or Key.NumPad4 => 3,
                Key.D5 or Key.NumPad5 => 4,
                Key.D6 or Key.NumPad6 => 5,
                Key.D7 or Key.NumPad7 => 6,
                _ => -1
            };
            if (idx >= 0 && idx < NavItems.Length)
            {
                e.Handled = true;
                NavigateTo(NavItems[idx].Key);
                return;
            }
        }
        else if (e.Key == Key.Escape && ModalOverlay.Visibility == Visibility.Visible)
        {
            e.Handled = true;
            CloseModal();
        }
    }

    private void OpenCommandPalette()
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock
        {
            Text = "> command palette",
            Style = UiFactory.StyleOf("SectionTitleStyle"),
            Margin = new Thickness(0, 0, 0, 10)
        });

        var search = new TextBox { Margin = new Thickness(0, 0, 0, 10) };
        var list = new StackPanel();

        var commands = new List<(string Label, string Hint, Action Run)>();
        foreach (var (key, _, label, path, _) in NavItems)
            commands.Add(($"ir para {label}", path, () => NavigateTo(key)));
        commands.Add(("ir para perfil · evolução", "~/perfil/evolucao", () => NavigateTo("profile", "evolution")));

        foreach (var w in _api.GetCurrentCycle().Workouts)
            commands.Add(($"treinar: {w.Name.ToLowerInvariant()}", "iniciar", () => StartWorkout(w)));

        commands.Add(("trocar tema da suíte", "ajustes", () => NavigateTo("settings")));
        commands.Add(("continuar somente no celular", "tray", _enterPhoneOnly));

        void Rebuild(string q)
        {
            list.Children.Clear();
            var filtered = commands
                .Where(c => string.IsNullOrWhiteSpace(q) || c.Label.Contains(q, StringComparison.OrdinalIgnoreCase))
                .Take(9);

            foreach (var cmd in filtered)
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(new TextBlock { Text = $"> {cmd.Label}", VerticalAlignment = VerticalAlignment.Center });
                var hint = new TextBlock { Text = $"[{cmd.Hint}]", Foreground = UiFactory.Brush("MetaBrush"), FontSize = 11 };
                Grid.SetColumn(hint, 1);
                row.Children.Add(hint);

                var btn = new Button
                {
                    Style = UiFactory.StyleOf("NavButtonStyle"),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Content = row,
                    Margin = new Thickness(0, 0, 0, 2)
                };
                btn.Click += (_, _) =>
                {
                    CloseModal();
                    cmd.Run();
                };
                list.Children.Add(btn);
            }
        }

        search.TextChanged += (_, _) => Rebuild(search.Text);
        Rebuild("");

        sp.Children.Add(search);
        sp.Children.Add(list);
        ShowModal(sp);
        search.Focus();
    }

    private async void OnRetrySyncClick(object sender, RoutedEventArgs e) => await _api.RetryOutboxAsync();
    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaxRestoreClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnCloseClick(object sender, RoutedEventArgs e) => HandleCloseRequest();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_allowClose) return;
        e.Cancel = true;
        HandleCloseRequest();
    }

    public void ForceCloseAndCleanup()
    {
        _allowClose = true;
        SuiteThemes.ThemeChanged -= _themeChangedHandler;
        _api.StateChanged -= _stateChangedHandler;
        _api.HydrationChanged -= _hydrationChangedHandler;
        _api.SyncStatusChanged -= _syncStatusHandler;
        _api.ConflictDetected -= _conflictHandler;
        _toasts.Dispose();
        Viewport.Content = null;
        Close();
    }

    private void HandleCloseRequest()
    {
        var behavior = _api.Preferences.CloseBehavior ?? "ask";
        if (string.Equals(behavior, "exit", StringComparison.OrdinalIgnoreCase))
        {
            _requestExit();
            return;
        }
        if (string.Equals(behavior, "server-only", StringComparison.OrdinalIgnoreCase))
        {
            _enterPhoneOnly();
            return;
        }

        ShowCloseChoiceModal();
    }

    private void ShowCloseChoiceModal()
    {
        var sp = new StackPanel { MaxWidth = 460 };
        sp.Children.Add(new TextBlock
        {
            Text = "> encerrar janela do routine?",
            Style = UiFactory.StyleOf("SectionTitleStyle"),
            Margin = new Thickness(0, 0, 0, 8)
        });
        sp.Children.Add(new TextBlock
        {
            Text = "escolha se deseja manter apenas o servidor leve na bandeja para o celular ou fechar tudo.",
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            Margin = new Thickness(0, 0, 0, 14)
        });

        var remember = false;
        var rememberBtn = UiFactory.CreateButton("[ ] lembrar minha escolha (muda em ajustes)", () => { });
        rememberBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        rememberBtn.FontSize = 12;
        rememberBtn.Margin = new Thickness(0, 0, 0, 14);
        rememberBtn.Click += (_, _) =>
        {
            remember = !remember;
            rememberBtn.Content = remember
                ? "[x] lembrar minha escolha (muda em ajustes)"
                : "[ ] lembrar minha escolha (muda em ajustes)";
        };

        void ApplyChoice(string choice)
        {
            if (remember)
            {
                _api.Preferences.CloseBehavior = choice;
                _api.SavePreferences(_api.Preferences);
            }
            CloseModal();
            if (choice == "server-only") _enterPhoneOnly();
            else _requestExit();
        }

        var serverBtn = UiFactory.CreateButton("manter na bandeja (modo leve)", () => ApplyChoice("server-only"), "PrimaryButtonStyle");
        serverBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        serverBtn.Margin = new Thickness(0, 0, 0, 8);

        var exitBtn = UiFactory.CreateButton("fechar definitivamente", () => ApplyChoice("exit"), "DangerButtonStyle");
        exitBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        exitBtn.Margin = new Thickness(0, 0, 0, 12);

        sp.Children.Add(serverBtn);
        sp.Children.Add(exitBtn);
        sp.Children.Add(rememberBtn);

        var cancelBtn = UiFactory.CreateButton("cancelar", CloseModal);
        cancelBtn.HorizontalAlignment = HorizontalAlignment.Right;
        sp.Children.Add(cancelBtn);

        ShowModal(sp);
    }
}
