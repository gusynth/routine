using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using RoutineDesktop.Services;

namespace RoutineDesktop;

/// <summary>
/// Mini-painel flutuante 16-bit da bandeja do sistema.
/// Funciona tanto com a janela principal aberta quanto no modo leve (apenas servidor).
/// </summary>
public partial class TrayPopupWindow : Window
{
    private static readonly Color WaterBarColor = Color.FromRgb(34, 184, 240);
    private static readonly Color WaterBarDimColor = Color.FromRgb(14, 116, 184);
    private static readonly Color WaterCrestColor = Color.FromRgb(147, 233, 255);

    private readonly RoutineApiClient _api;
    private readonly Func<bool> _isServerOnly;
    private readonly Action _openMain;
    private readonly Action _openMobile;
    private readonly Action _requestExit;

    private readonly List<Border> _waterSegments = [];
    private readonly List<SolidColorBrush> _segBgBrushes = [];
    private readonly List<SolidColorBrush> _segBorderBrushes = [];
    private readonly List<TranslateTransform> _segTranslates = [];

    private readonly DispatcherTimer _tweenTimer;
    private int _prevLitSegs = -1;
    private double _displayMl;
    private double _startMl;
    private int _targetMl;
    private double _displayPct;
    private double _startPct;
    private int _targetPct;
    private int _goalMl = 3000;
    private double _tweenProgress = 1.0;

    private bool _hiding;
    private bool _busy;

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    public TrayPopupWindow(
        RoutineApiClient api,
        Func<bool> isServerOnly,
        Action openMain,
        Action openMobile,
        Action requestExit)
    {
        InitializeComponent();
        UndoWaterBtn.Content = Theme.PixelIcons.Create("undo", 12);
        _api = api;
        _isServerOnly = isServerOnly;
        _openMain = openMain;
        _openMobile = openMobile;
        _requestExit = requestExit;

        _tweenTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _tweenTimer.Tick += (_, _) => StepCountUp();

        BuildWaterSegments();

        Deactivated += (_, _) => HideSmooth();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                HideSmooth();
            }
        };
    }

    private Color ThemeColor(string key) =>
        TryFindResource(key) is SolidColorBrush sb ? sb.Color : Colors.White;

    private void BuildWaterSegments()
    {
        WaterSegmentsHost.ColumnDefinitions.Clear();
        _waterSegments.Clear();
        _segBgBrushes.Clear();
        _segBorderBrushes.Clear();
        _segTranslates.Clear();

        var bg = ThemeColor("BgDeepBrush");
        var edge = ThemeColor("EdgeBrush");
        const int count = 10;
        for (var i = 0; i < count; i++)
        {
            WaterSegmentsHost.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var bgBrush = new SolidColorBrush(bg);
            var bdBrush = new SolidColorBrush(edge);
            var tt = new TranslateTransform(0, 0);
            var seg = new Border
            {
                Margin = new Thickness(i == 0 ? 0 : 2, 0, 0, 0),
                BorderThickness = new Thickness(1),
                Background = bgBrush,
                BorderBrush = bdBrush,
                RenderTransform = tt,
                SnapsToDevicePixels = true
            };
            Grid.SetColumn(seg, i);
            WaterSegmentsHost.Children.Add(seg);
            _waterSegments.Add(seg);
            _segBgBrushes.Add(bgBrush);
            _segBorderBrushes.Add(bdBrush);
            _segTranslates.Add(tt);
        }
    }

    public void ShowAtScreenPoint(int physicalX, int physicalY)
    {
        _hiding = false;
        WaterFeedbackText.Visibility = Visibility.Collapsed;
        RefreshUi(animateHydration: false);

        if (!IsVisible)
        {
            Opacity = 0;
            Show();
        }

        OuterFrame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = OuterFrame.DesiredSize.Width > 0 ? OuterFrame.DesiredSize.Width : 304;
        var height = OuterFrame.DesiredSize.Height > 0 ? OuterFrame.DesiredSize.Height : 340;

        var scale = 1.0;
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                var dpi = GetDpiForWindow(hwnd);
                if (dpi > 0) scale = dpi / 96.0;
            }
            else
            {
                var src = PresentationSource.FromVisual(this);
                if (src?.CompositionTarget is not null)
                    scale = src.CompositionTarget.TransformToDevice.M11;
            }
        }
        catch { }

        var dipX = physicalX / scale;
        var dipY = physicalY / scale;
        var work = SystemParameters.WorkArea;

        var left = dipX - width + 24;
        var top = dipY - height - 10;
        Left = Math.Clamp(left, work.Left + 8, Math.Max(work.Left + 8, work.Right - width - 8));
        Top = Math.Clamp(top, work.Top + 8, Math.Max(work.Top + 8, work.Bottom - height - 8));

        Activate();
        PlayEntranceAnimation();

        if (_isServerOnly())
        {
            _ = RefreshFromServerAsync();
        }
    }

    public void HideImmediate()
    {
        _hiding = true;
        _tweenTimer.Stop();
        if (IsVisible) Hide();
    }

    private void HideSmooth()
    {
        if (_hiding || !IsVisible) return;
        _hiding = true;
        _tweenTimer.Stop();
        if (_api.Preferences.ReducedMotion)
        {
            Hide();
            return;
        }
        var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(110));
        fade.Completed += (_, _) => { if (_hiding) Hide(); };
        BeginAnimation(OpacityProperty, fade);
    }

    private void PlayEntranceAnimation()
    {
        if (_api.Preferences.ReducedMotion)
        {
            BeginAnimation(OpacityProperty, null);
            Opacity = 1;
            FrameSlide.BeginAnimation(TranslateTransform.YProperty, null);
            FrameSlide.Y = 0;
            return;
        }
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        var slide = new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(150)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        BeginAnimation(OpacityProperty, fade);
        FrameSlide.BeginAnimation(TranslateTransform.YProperty, slide);
    }

    private async Task RefreshFromServerAsync()
    {
        if (await _api.LoadStateAsync())
        {
            if (IsVisible && !_hiding)
                Dispatcher.Invoke(() => RefreshUi(animateHydration: false));
        }
    }

    public void RefreshUi() => RefreshUi(animateHydration: false);

    public void RefreshUi(bool animateHydration, int? overrideTodayMl = null)
    {
        var serverOnly = _isServerOnly();
        ModeBadgeText.Text = serverOnly ? "modo leve" : "ativo";

        var state = _api.State;
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        var stats = TrainingEngine.CalculateHydrationStats(state);
        var todayMl = overrideTodayMl ?? stats.TodayMl;
        var goalMl = stats.GoalMl;
        var pct = goalMl > 0 ? (int)Math.Round(todayMl * 100.0 / goalMl) : 0;
        var met = todayMl >= goalMl;
        _goalMl = goalMl;

        QuickAddWaterBtn.Content = $"+ {TrainingEngine.FormatMlBr(stats.PresetMl)}";
        UndoWaterBtn.IsEnabled = todayMl > 0;
        UndoWaterBtn.Opacity = todayMl > 0 ? 1.0 : 0.45;

        if (!animateHydration || _api.Preferences.ReducedMotion)
        {
            _tweenTimer.Stop();
            _displayMl = todayMl;
            _targetMl = todayMl;
            _displayPct = pct;
            _targetPct = pct;
            _tweenProgress = 1.0;
            UpdateWaterTexts(todayMl, pct, goalMl, met);
        }
        else if (todayMl != _targetMl || pct != _targetPct)
        {
            _startMl = _displayMl;
            _targetMl = todayMl;
            _startPct = _displayPct;
            _targetPct = pct;
            _tweenProgress = 0.0;
            _tweenTimer.Start();
        }

        var ratio = goalMl > 0 ? Math.Clamp(todayMl / (double)goalMl, 0, 1) : 0;
        var litSegs = (int)Math.Round(ratio * _waterSegments.Count);
        AnimateSegments(litSegs, met, !animateHydration || _api.Preferences.ReducedMotion);

        var cycle = _api.GetCurrentCycle();
        var trainedToday = state.History.Any(h => h.Date == today);
        var isRestDay = TrainingEngine.IsRestDayForCycle(cycle);
        var workoutStatus = trainedToday
            ? "concluído ✓"
            : (isRestDay ? "descanso" : "pendente");

        state.Diary.TryGetValue(today, out var diary);
        var essentialKeys = new[] { "Café da Manhã", "Almoço", "Café da Tarde", "Janta" };
        var filledMeals = diary is null ? 0 : essentialKeys.Count(k => diary.Meals.TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v));
        var diaryDone = diary?.Status == "complete";
        TodaySummaryText.Text = $"treino: {workoutStatus}  ·  diário: {(diaryDone ? "finalizado ✓" : $"{filledMeals}/4")}";
    }

    private void StepCountUp()
    {
        if (_tweenProgress >= 1.0 || !IsVisible)
        {
            _tweenTimer.Stop();
            return;
        }
        _tweenProgress = Math.Min(1.0, _tweenProgress + 0.06);
        var eased = 1.0 - Math.Pow(1.0 - _tweenProgress, 3);
        _displayMl = _startMl + (_targetMl - _startMl) * eased;
        _displayPct = _startPct + (_targetPct - _startPct) * eased;
        var done = _tweenProgress >= 1.0;
        if (done)
        {
            _displayMl = _targetMl;
            _displayPct = _targetPct;
            _tweenTimer.Stop();
        }
        UpdateWaterTexts((int)Math.Round(_displayMl), (int)Math.Round(_displayPct), _goalMl, _targetMl >= _goalMl);
    }

    private void UpdateWaterTexts(int ml, int pct, int goalMl, bool met)
    {
        WaterAmountText.Text = $"{TrainingEngine.FormatMlBr(ml)} / {TrainingEngine.FormatMlBr(goalMl)}";
        WaterPctText.Text = met && ml >= goalMl ? $"✓ {pct}%" : $"{pct}%";
    }

    private void AnimateSegments(int litSegs, bool met, bool instant)
    {
        var litBg = met ? ThemeColor("AccentBrush") : WaterBarColor;
        var litBd = met ? ThemeColor("AccentDimBrush") : WaterBarDimColor;
        var offBg = ThemeColor("BgDeepBrush");
        var offBd = ThemeColor("EdgeBrush");

        if (instant || _prevLitSegs < 0)
        {
            for (var i = 0; i < _waterSegments.Count; i++)
            {
                var lit = i < litSegs;
                _segBgBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty, null);
                _segBorderBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty, null);
                _segTranslates[i].BeginAnimation(TranslateTransform.YProperty, null);
                _segBgBrushes[i].Color = lit ? litBg : offBg;
                _segBorderBrushes[i].Color = lit ? litBd : offBd;
                _segTranslates[i].Y = 0;
            }
            _prevLitSegs = litSegs;
            return;
        }

        var oldLit = _prevLitSegs;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        for (var i = 0; i < _waterSegments.Count; i++)
        {
            var lit = i < litSegs;
            var wasLit = i < oldLit;
            if (lit && !wasLit)
            {
                var delay = TimeSpan.FromMilliseconds((i - oldLit) * 35);
                _segBgBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty,
                    new ColorAnimation { From = WaterCrestColor, To = litBg, BeginTime = delay, Duration = TimeSpan.FromMilliseconds(220), EasingFunction = ease });
                _segBorderBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty,
                    new ColorAnimation { From = WaterCrestColor, To = litBd, BeginTime = delay, Duration = TimeSpan.FromMilliseconds(220), EasingFunction = ease });

                var lift = new DoubleAnimationUsingKeyFrames { BeginTime = delay, Duration = TimeSpan.FromMilliseconds(180) };
                lift.KeyFrames.Add(new EasingDoubleKeyFrame(-2.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(70)), ease));
                lift.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(180)), ease));
                _segTranslates[i].BeginAnimation(TranslateTransform.YProperty, lift);
            }
            else if (!lit && wasLit)
            {
                var delay = TimeSpan.FromMilliseconds(Math.Max(0, (oldLit - 1 - i) * 26));
                _segBgBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty,
                    new ColorAnimation(offBg, TimeSpan.FromMilliseconds(140)) { BeginTime = delay, EasingFunction = ease });
                _segBorderBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty,
                    new ColorAnimation(offBd, TimeSpan.FromMilliseconds(140)) { BeginTime = delay, EasingFunction = ease });
                _segTranslates[i].Y = 0;
            }
            else
            {
                _segBgBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty, null);
                _segBorderBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty, null);
                _segBgBrushes[i].Color = lit ? litBg : offBg;
                _segBorderBrushes[i].Color = lit ? litBd : offBd;
            }
        }
        _prevLitSegs = litSegs;
    }

    private async void OnQuickAddWaterClick(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            if (_isServerOnly()) await _api.LoadStateAsync();
            var stats = TrainingEngine.CalculateHydrationStats(_api.State);
            var today = DateTime.Now.ToString("yyyy-MM-dd");
            var optimisticMl = Math.Min(50000, stats.TodayMl + stats.PresetMl);
            RefreshUi(animateHydration: true, overrideTodayMl: optimisticMl);

            var ok = await _api.AddHydrationAsync(today, stats.PresetMl);
            RefreshUi(animateHydration: true);
            WaterFeedbackText.Text = ok
                ? $"+{TrainingEngine.FormatMlBr(stats.PresetMl)} registrado ✓"
                : (_api.LastSyncError ?? "falha ao sincronizar água");
            WaterFeedbackText.Visibility = Visibility.Visible;
        }
        finally { _busy = false; }
    }

    private async void OnUndoWaterClick(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            var stats = TrainingEngine.CalculateHydrationStats(_api.State);
            var today = DateTime.Now.ToString("yyyy-MM-dd");
            var lastMl = stats.PresetMl;
            if (_api.State.Hydration?.Days.TryGetValue(today, out var dayData) == true && dayData is { Entries.Count: > 0 })
                lastMl = dayData.Entries[^1].Ml;
            var optimisticMl = Math.Max(0, stats.TodayMl - lastMl);
            RefreshUi(animateHydration: true, overrideTodayMl: optimisticMl);

            var ok = await _api.UndoHydrationAsync(today);
            RefreshUi(animateHydration: true);
            WaterFeedbackText.Text = ok ? "último registro desfeito ↺" : "nada para desfazer";
            WaterFeedbackText.Visibility = Visibility.Visible;
        }
        finally { _busy = false; }
    }

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        HideImmediate();
        _openMain();
    }

    private void OnMobileClick(object sender, RoutedEventArgs e)
    {
        HideImmediate();
        _openMobile();
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        HideImmediate();
        _requestExit();
    }
}
