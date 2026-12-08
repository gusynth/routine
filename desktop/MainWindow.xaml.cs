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
    private bool _sidebarCollapsed;
    private TrainingSessionView? _activeTrainingView;
    private TrainingSessionView? _pausedTrainingView;

    public bool HasActiveTraining => _activeTrainingView is not null || _pausedTrainingView is not null;

    private static readonly (string Key, string Icon, string Label, string Path)[] NavItems =
    [
        ("overview", "overview", "visão geral", "~/visao-geral"),
        ("workouts", "workouts", "meus treinos", "~/treinos"),
        ("diary",    "diary",    "diário",       "~/diario"),
        ("history",  "history",  "evolução",     "~/evolucao"),
        ("report",   "report",   "relatórios",   "~/relatorios"),
        ("mobile",   "mobile",   "celular",      "~/celular"),
        ("settings", "settings", "ajustes",      "~/ajustes")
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

        SuiteThemes.ThemeChanged += palette => Dispatcher.Invoke(() =>
        {
            VersionLabel.Text = $"v.1.1 - {palette.DisplayName}";
            UpdateChromeStatus();
            if (_currentTab != "training") RenderCurrentTab(animate: false);
        });
        VersionLabel.Text = $"v.1.1 - {SuiteThemes.Current.DisplayName}";

        _api.StateChanged += () => Dispatcher.Invoke(() =>
        {
            UpdateChromeStatus();
            if (_currentTab == "training") return;
            if (Viewport.Content is DiaryView diary)
            {
                diary.HandleExternalStateChanged();
                return;
            }
            if (ModalOverlay.Visibility == Visibility.Visible ||
                Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase)
            {
                return;
            }
            RenderCurrentTab(animate: false);
        });
        _api.SyncStatusChanged += () => Dispatcher.Invoke(UpdateChromeStatus);
        _api.ConflictDetected += (remote, rev) => Dispatcher.Invoke(() => ShowConflictModal(remote, rev));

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

        for (var i = 0; i < NavItems.Length; i++)
        {
            var (key, icon, label, _) = NavItems[i];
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

    public void NavigateTo(string tab)
    {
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
                    NavigateTo(tab);
                });
            return;
        }

        if (Viewport.Content is DiaryView currentDiary && tab != "diary")
            currentDiary.FlushPendingSave();

        _currentTab = tab;
        foreach (var (k, btn) in _navButtons)
        {
            var active = k == tab;
            btn.Tag = active ? "active" : null;
            if (_navActiveUpdaters.TryGetValue(k, out var setActive))
                setActive(active);
        }

        var info = NavItems.FirstOrDefault(n => n.Key == tab);
        BreadcrumbText.Text = string.IsNullOrEmpty(info.Path) ? $"~/{tab}" : info.Path;
        RenderCurrentTab(animate: true);
        UpdateMiniHud();
    }

    public void StartWorkout(WorkoutData workout)
    {
        _pausedTrainingView = null;
        _currentTab = "training";
        foreach (var btn in _navButtons.Values) btn.Tag = null;
        BreadcrumbText.Text = $"~/treino/{workout.Name.ToLowerInvariant()}";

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
        MotionKit.TransitionViewport(Viewport, _activeTrainingView, _api.Preferences.ReducedMotion);
        UpdateMiniHud();
    }

    private void ResumePausedWorkout()
    {
        if (_pausedTrainingView is null) return;
        _activeTrainingView = _pausedTrainingView;
        _pausedTrainingView = null;
        _currentTab = "training";
        foreach (var btn in _navButtons.Values) btn.Tag = null;
        BreadcrumbText.Text = $"~/treino/{_activeTrainingView.WorkoutName.ToLowerInvariant()}";
        _activeTrainingView.ResumeFromNavigation();
        _ = _api.SendPresenceAsync(true, "treino em andamento");
        MotionKit.TransitionViewport(Viewport, _activeTrainingView, _api.Preferences.ReducedMotion);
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

    private void RenderCurrentTab(bool animate = false)
    {
        UIElement nextView = _currentTab switch
        {
            "overview" => new OverviewView(_api, StartWorkout, NavigateTo, ShowModal, CloseModal),
            "workouts" => new WorkoutsView(_api, StartWorkout, ShowModal, CloseModal),
            "diary"    => new DiaryView(_api, ShowModal, CloseModal),
            "history"  => new EvolutionView(_api, ShowModal, CloseModal),
            "report"   => new ReportsView(_api),
            "mobile"   => new MobileView(_api, _enterPhoneOnly, ShowConfirmModal),
            "settings" => new SettingsView(_api, _paths, ShowModal, CloseModal, UpdateChromeStatus),
            _          => new OverviewView(_api, StartWorkout, NavigateTo, ShowModal, CloseModal)
        };

        if (animate)
            MotionKit.TransitionViewport(Viewport, nextView, _api.Preferences.ReducedMotion);
        else
            Viewport.Content = nextView;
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
        ApplyAtmosphere();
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
            btn.Padding = _sidebarCollapsed ? new Thickness(0, 12, 0, 12) : new Thickness(16, 12, 16, 12);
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

    private void OnOpenCommandPalette(object sender, RoutedEventArgs e) => OpenCommandPalette();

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
        foreach (var (key, _, label, path) in NavItems)
            commands.Add(($"ir para {label}", path, () => NavigateTo(key)));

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
    private void OnCloseClick(object sender, RoutedEventArgs e) => _requestExit();

    protected override void OnClosing(CancelEventArgs e)
    {
        e.Cancel = true;
        _requestExit();
    }
}
