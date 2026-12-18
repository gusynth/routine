using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using RoutineDesktop.Models;
using RoutineDesktop.Services;
using RoutineDesktop.Theme;

namespace RoutineDesktop.Controls;

/// <summary>
/// Rastreador 16-bit animado de hidratação diária em 60fps:
/// recipiente proporcional com física suave de nível, ondas/bolhas contínuas,
/// respingos ao adicionar, cascata nos segmentos azuis e count-up numérico.
/// </summary>
public sealed class HydrationWidget : UserControl
{
    private static readonly Color WaterDeepColor = Color.FromRgb(14, 116, 184);
    private static readonly Color WaterMidColor = Color.FromRgb(34, 184, 240);
    private static readonly Color WaterCrestColor = Color.FromRgb(147, 233, 255);

    private static readonly SolidColorBrush WaterDeep = Freeze(WaterDeepColor);
    private static readonly SolidColorBrush WaterMid = Freeze(WaterMidColor);
    private static readonly SolidColorBrush WaterCrest = Freeze(WaterCrestColor);
    private static readonly SolidColorBrush WaterBubble = Freeze(Color.FromRgb(224, 249, 255));

    private readonly RoutineApiClient _api;
    private readonly string _dateKey;
    private readonly bool _compact;
    private readonly Action<UIElement> _showModal;
    private readonly Action _closeModal;
    private readonly Action? _onChanged;

    private readonly DispatcherTimer _animTimer;
    private readonly Stopwatch _clock = new();
    private long _lastElapsedMs;

    private Canvas? _bottleCanvas;
    private Rectangle? _outerBodyRect;
    private Rectangle? _liquidDeepRect;
    private Rectangle? _liquidMidRect;
    private readonly List<Rectangle> _waveCols = [];
    private readonly List<Rectangle> _bubbleRects = [];
    private readonly List<Rectangle> _dropletRects = [];

    private double _displayRatio;
    private double _targetRatio;
    private double _ratioVelocity;
    private double _displayMl;
    private double _startMl;
    private int _targetMl;
    private double _displayPct;
    private double _startPct;
    private int _targetPct;
    private double _tweenProgress = 1.0;
    private double _splashEnergy;
    private double _phase;
    private bool _hasTargetGoalMet;
    private string _lastAmountFormatted = "";
    private string _lastPctFormatted = "";
    private int _prevLitSegs = -1;
    private bool _busy;

    private TextBlock? _amountText;
    private TextBlock? _metaSubText;
    private TextBlock? _pctBadgeText;
    private Border? _pctBadge;
    private ScaleTransform? _pctBadgeScale;
    private ScaleTransform? _bottleScale;
    private Button? _presetBtn;
    private Button? _undoBtn;
    private readonly List<Border> _segments = [];
    private readonly List<SolidColorBrush> _segBgBrushes = [];
    private readonly List<SolidColorBrush> _segBorderBrushes = [];
    private readonly List<TranslateTransform> _segTranslates = [];

    public HydrationWidget(
        RoutineApiClient api,
        string dateKey,
        bool compact,
        Action<UIElement> showModal,
        Action closeModal,
        Action? onChanged = null)
    {
        _api = api;
        _dateKey = dateKey;
        _compact = compact;
        _showModal = showModal;
        _closeModal = closeModal;
        _onChanged = onChanged;

        _animTimer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _animTimer.Tick += (_, _) => StepAnimation();

        Loaded += (_, _) =>
        {
            _clock.Restart();
            _lastElapsedMs = 0;
            if (!_api.Preferences.ReducedMotion) _animTimer.Start();
            UpdateBottleVisuals();
        };
        Unloaded += (_, _) =>
        {
            _animTimer.Stop();
            _clock.Stop();
        };

        BuildUi();
        SyncFromState(instant: true);
    }

    private static SolidColorBrush Freeze(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Color BrushColor(string key) =>
        UiFactory.Brush(key) is SolidColorBrush sb ? sb.Color : Colors.White;

    private (int GoalMl, int PresetMl, string PresetName, int DayMl, bool CanUndo) ReadDayValues()
    {
        var hyd = _api.State.Hydration ?? new HydrationData();
        var goal = hyd.GoalMl >= 250 ? hyd.GoalMl : 3000;
        var preset = hyd.PresetMl >= 50 ? hyd.PresetMl : 1000;
        var name = string.IsNullOrWhiteSpace(hyd.PresetName) ? TrainingEngine.FormatMlBr(preset) : hyd.PresetName!;
        hyd.Days.TryGetValue(_dateKey, out var day);
        var dayMl = day?.TotalMl ?? 0;
        return (goal, preset, name, dayMl, dayMl > 0);
    }

    private void BuildUi()
    {
        var root = new StackPanel();
        var header = new Grid { Margin = new Thickness(0, 0, 0, _compact ? 8 : 12) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        header.Children.Add(new TextBlock
        {
            Text = _compact ? "> hidratação" : "> hidratação de hoje",
            Style = UiFactory.StyleOf("EyebrowStyle"),
            VerticalAlignment = VerticalAlignment.Center
        });

        _pctBadgeText = new TextBlock { FontSize = 10.5, FontWeight = FontWeights.Bold };
        _pctBadgeScale = new ScaleTransform(1, 1);
        _pctBadge = new Border
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(7, 2, 7, 2),
            VerticalAlignment = VerticalAlignment.Center,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = _pctBadgeScale,
            Child = _pctBadgeText
        };

        var cfgBtn = new Button
        {
            Style = UiFactory.StyleOf("TerminalButtonStyle"),
            Content = PixelIcons.Create("settings", _compact ? 11 : 12),
            ToolTip = "configurar meta diária e recipiente padrão",
            Padding = _compact ? new Thickness(6, 4, 6, 4) : new Thickness(7, 5, 7, 5),
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        cfgBtn.Click += (_, _) => OpenConfigModal();

        var headRight = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            VerticalAlignment = VerticalAlignment.Center
        };
        headRight.Children.Add(_pctBadge);
        headRight.Children.Add(cfgBtn);
        Grid.SetColumn(headRight, 1);
        header.Children.Add(headRight);
        root.Children.Add(header);

        var bodyGrid = new Grid();
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bodyGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var cw = _compact ? 40.0 : 58.0;
        var ch = _compact ? 60.0 : 88.0;
        _bottleScale = new ScaleTransform(1, 1);
        _bottleCanvas = new Canvas
        {
            Width = cw,
            Height = ch,
            Margin = new Thickness(0, 0, _compact ? 12 : 18, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ClipToBounds = true,
            RenderTransformOrigin = new Point(0.5, 1.0),
            RenderTransform = _bottleScale
        };
        RenderOptions.SetEdgeMode(_bottleCanvas, EdgeMode.Aliased);
        BuildBottleLayers();
        bodyGrid.Children.Add(_bottleCanvas);

        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center };

        _amountText = new TextBlock
        {
            FontFamily = (FontFamily)Application.Current.FindResource("DisplayFont"),
            FontSize = _compact ? 24 : 32,
            Foreground = UiFactory.Brush("TextBrush"),
            Margin = new Thickness(0, 0, 0, 2)
        };
        right.Children.Add(_amountText);

        _metaSubText = new TextBlock
        {
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            FontSize = _compact ? 11 : 12,
            Margin = new Thickness(0, 0, 0, 8)
        };
        right.Children.Add(_metaSubText);

        var segCount = _compact ? 6 : 10;
        var segGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        var bgDeep = BrushColor("BgDeepBrush");
        var edge = BrushColor("EdgeBrush");

        for (var i = 0; i < segCount; i++)
        {
            segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var bgBrush = new SolidColorBrush(bgDeep);
            var borderBrush = new SolidColorBrush(edge);
            var tt = new TranslateTransform(0, 0);
            var seg = new Border
            {
                Height = _compact ? 6 : 8,
                Margin = new Thickness(i == 0 ? 0 : 3, 0, 0, 0),
                BorderThickness = new Thickness(1),
                Background = bgBrush,
                BorderBrush = borderBrush,
                RenderTransform = tt,
                SnapsToDevicePixels = true
            };
            Grid.SetColumn(seg, i);
            segGrid.Children.Add(seg);
            _segments.Add(seg);
            _segBgBrushes.Add(bgBrush);
            _segBorderBrushes.Add(borderBrush);
            _segTranslates.Add(tt);
        }
        right.Children.Add(segGrid);

        var actions = new Grid { VerticalAlignment = VerticalAlignment.Center };
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = _compact ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = _compact ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _presetBtn = UiFactory.CreateButton("+ 1 L", async () =>
        {
            var (_, preset, _, _, _) = ReadDayValues();
            await AddAsync(preset);
        }, "PrimaryButtonStyle");
        _presetBtn.Padding = _compact ? new Thickness(8, 5, 8, 5) : new Thickness(14, 7, 14, 7);
        _presetBtn.FontSize = _compact ? 11 : 12;
        Grid.SetColumn(_presetBtn, 0);
        actions.Children.Add(_presetBtn);

        var manualBtn = UiFactory.CreateButton("+ manual", OpenManualModal);
        manualBtn.Padding = _compact ? new Thickness(8, 5, 8, 5) : new Thickness(11, 7, 11, 7);
        manualBtn.FontSize = _compact ? 11 : 11.5;
        Grid.SetColumn(manualBtn, 2);
        actions.Children.Add(manualBtn);

        _undoBtn = new Button
        {
            Style = UiFactory.StyleOf("TerminalButtonStyle"),
            Content = PixelIcons.Create("undo", _compact ? 12 : 13),
            ToolTip = "desfazer último registro de água",
            Padding = _compact ? new Thickness(9, 5, 9, 5) : new Thickness(10, 7, 10, 7),
            VerticalAlignment = VerticalAlignment.Stretch
        };
        _undoBtn.Click += (_, _) => _ = UndoAsync();
        Grid.SetColumn(_undoBtn, 4);
        actions.Children.Add(_undoBtn);

        right.Children.Add(actions);

        Grid.SetColumn(right, 1);
        bodyGrid.Children.Add(right);
        root.Children.Add(bodyGrid);

        Content = UiFactory.CreateCard(
            root,
            margin: _compact ? new Thickness(0, 12, 0, 0) : new Thickness(0, 0, 0, 16),
            tacticalCorners: true);
    }

    private void BuildBottleLayers()
    {
        if (_bottleCanvas is null) return;
        _bottleCanvas.Children.Clear();
        _waveCols.Clear();
        _bubbleRects.Clear();
        _dropletRects.Clear();

        var w = _bottleCanvas.Width;
        var h = _bottleCanvas.Height;
        var capW = Math.Round(w * 0.44);
        var capH = Math.Round(h * 0.11);
        var capX = Math.Round((w - capW) / 2.0);
        var bodyTop = capH + 2;
        var bodyH = h - bodyTop - 2;
        var innerLeft = 4.0;
        var innerTop = bodyTop + 3;
        var innerW = w - 8.0;
        var innerH = bodyH - 6.0;

        AddStaticRect(capX, 1, capW, capH, UiFactory.Brush("EdgeStrongBrush"), UiFactory.Brush("SurfaceElevatedBrush"));
        _outerBodyRect = AddRect(2, bodyTop, w - 4, bodyH, UiFactory.Brush("EdgeStrongBrush"), UiFactory.Brush("BgDeepBrush"), 1.5);

        _liquidDeepRect = AddRect(innerLeft, innerTop + innerH, innerW, 0, null, WaterDeep, 0);
        _liquidMidRect = AddRect(innerLeft, innerTop + innerH, innerW, 0, null, WaterMid, 0);

        var cols = _compact ? 6 : 8;
        var colW = innerW / cols;
        for (var c = 0; c < cols; c++)
        {
            var r = AddRect(innerLeft + c * colW, innerTop + innerH, Math.Ceiling(colW), 3, null, WaterCrest, 0);
            r.Visibility = Visibility.Collapsed;
            _waveCols.Add(r);
        }

        for (var b = 0; b < 5; b++)
        {
            var r = AddRect(innerLeft + 4, innerTop + innerH, 3, 3, null, WaterBubble, 0);
            r.Visibility = Visibility.Collapsed;
            _bubbleRects.Add(r);
        }

        for (var d = 0; d < 3; d++)
        {
            var r = AddRect(innerLeft + 4, innerTop + innerH, 2, 2, null, WaterCrest, 0);
            r.Visibility = Visibility.Collapsed;
            _dropletRects.Add(r);
        }

        for (var m = 1; m <= 3; m++)
        {
            var my = Math.Round(innerTop + innerH * (1 - m * 0.25));
            AddStaticRect(innerLeft, my, 5, 1, null, UiFactory.Brush("EdgeStrongBrush"));
        }

        AddStaticRect(innerLeft + innerW - 4, innerTop + 4, 2, Math.Max(6, innerH * 0.35), null, UiFactory.Brush("EdgeBrush"));
    }

    private void AddStaticRect(double x, double y, double w, double h, Brush? stroke, Brush? fill)
        => _ = AddRect(x, y, w, h, stroke, fill, stroke is null ? 0 : 1.5);

    private Rectangle AddRect(double x, double y, double w, double h, Brush? stroke, Brush? fill, double thickness)
    {
        var r = new Rectangle
        {
            Width = Math.Max(0, w),
            Height = Math.Max(0, h),
            Fill = fill,
            Stroke = stroke,
            StrokeThickness = thickness
        };
        Canvas.SetLeft(r, x);
        Canvas.SetTop(r, y);
        _bottleCanvas?.Children.Add(r);
        return r;
    }

    public void SyncFromState(bool instant = false)
    {
        var (goal, preset, presetName, dayMl, canUndo) = ReadDayValues();
        ApplyDisplayTarget(goal, preset, presetName, dayMl, canUndo, instant, triggerSplash: false);
    }

    private void ApplyDisplayTarget(int goal, int preset, string presetName, int dayMl, bool canUndo, bool instant, bool triggerSplash)
    {
        var ratio = goal > 0 ? Math.Clamp(dayMl / (double)goal, 0, 1) : 0;
        var pct = goal > 0 ? (int)Math.Round(dayMl * 100.0 / goal) : 0;
        var reduced = _api.Preferences.ReducedMotion;
        var met = dayMl >= goal;
        var prevGoalMet = _hasTargetGoalMet;
        _hasTargetGoalMet = met;

        _targetRatio = ratio;

        if (instant || reduced)
        {
            _displayRatio = _targetRatio;
            _ratioVelocity = 0;
            _displayMl = dayMl;
            _startMl = dayMl;
            _targetMl = dayMl;
            _displayPct = pct;
            _startPct = pct;
            _targetPct = pct;
            _tweenProgress = 1.0;
        }
        else
        {
            if (dayMl != _targetMl || pct != _targetPct)
            {
                _startMl = _displayMl;
                _targetMl = dayMl;
                _startPct = _displayPct;
                _targetPct = pct;
                _tweenProgress = 0.0;
            }
            if (triggerSplash)
            {
                _splashEnergy = 1.0;
                PulseBottleAndBadge();
            }
        }

        UpdateNumericTexts((int)Math.Round(_displayMl), (int)Math.Round(_displayPct), goal, met);

        if (_metaSubText is not null)
        {
            var remaining = Math.Max(0, goal - dayMl);
            _metaSubText.Text = remaining == 0
                ? $"meta batida! · recipiente padrão: {TrainingEngine.FormatMlBr(preset)} ({presetName.ToLowerInvariant()})"
                : $"faltam {TrainingEngine.FormatMlBr(remaining)} · padrão: {TrainingEngine.FormatMlBr(preset)} ({presetName.ToLowerInvariant()})";
        }

        if (_pctBadge is not null && _pctBadgeText is not null)
        {
            _pctBadgeText.Foreground = met ? UiFactory.Brush("AccentBrush") : WaterCrest;
            _pctBadge.Background = met ? UiFactory.Brush("AccentSurfaceBrush") : UiFactory.Brush("BgDeepBrush");
            _pctBadge.BorderBrush = met ? UiFactory.Brush("AccentBrush") : WaterDeep;
        }

        if (_presetBtn is not null)
            _presetBtn.Content = $"+ {TrainingEngine.FormatMlBr(preset)}";

        if (_undoBtn is not null)
        {
            _undoBtn.IsEnabled = canUndo;
            _undoBtn.Opacity = canUndo ? 1.0 : 0.45;
        }

        var filledSegs = (int)Math.Round(ratio * _segments.Count);
        AnimateSegments(filledSegs, met, prevGoalMet != met, instant || reduced);
        UpdateBottleVisuals();
    }

    private void PulseBottleAndBadge()
    {
        if (_api.Preferences.ReducedMotion) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        if (_bottleScale is not null)
        {
            var sy = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(240) };
            sy.KeyFrames.Add(new EasingDoubleKeyFrame(1.045, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(85)), ease));
            sy.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(240)), ease));
            _bottleScale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
        }

        if (_pctBadgeScale is not null)
        {
            var pop = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(220) };
            pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(80)), ease));
            pop.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(220)), ease));
            _pctBadgeScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
            _pctBadgeScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop.Clone());
        }
    }

    private void AnimateSegments(int filledSegs, bool goalMet, bool goalStateFlipped, bool instant)
    {
        var litBgColor = goalMet ? BrushColor("AccentBrush") : WaterMidColor;
        var litBorderColor = goalMet ? BrushColor("AccentDimBrush") : WaterDeepColor;
        var offBgColor = BrushColor("BgDeepBrush");
        var offBorderColor = BrushColor("EdgeBrush");

        if (instant || _prevLitSegs < 0)
        {
            for (var i = 0; i < _segments.Count; i++)
            {
                var lit = i < filledSegs;
                _segBgBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty, null);
                _segBorderBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty, null);
                _segTranslates[i].BeginAnimation(TranslateTransform.YProperty, null);
                _segBgBrushes[i].Color = lit ? litBgColor : offBgColor;
                _segBorderBrushes[i].Color = lit ? litBorderColor : offBorderColor;
                _segTranslates[i].Y = 0;
            }
            _prevLitSegs = filledSegs;
            return;
        }

        var oldLit = _prevLitSegs;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        for (var i = 0; i < _segments.Count; i++)
        {
            var lit = i < filledSegs;
            var wasLit = i < oldLit;

            if (lit && !wasLit)
            {
                var delay = TimeSpan.FromMilliseconds((i - oldLit) * 42);
                var bgAnim = new ColorAnimation
                {
                    From = WaterCrestColor,
                    To = litBgColor,
                    BeginTime = delay,
                    Duration = TimeSpan.FromMilliseconds(260),
                    EasingFunction = ease
                };
                var bdAnim = new ColorAnimation
                {
                    From = WaterCrestColor,
                    To = litBorderColor,
                    BeginTime = delay,
                    Duration = TimeSpan.FromMilliseconds(260),
                    EasingFunction = ease
                };
                var liftAnim = new DoubleAnimationUsingKeyFrames { BeginTime = delay, Duration = TimeSpan.FromMilliseconds(200) };
                liftAnim.KeyFrames.Add(new EasingDoubleKeyFrame(-2.5, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(75)), ease));
                liftAnim.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200)), ease));

                _segBgBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty, bgAnim);
                _segBorderBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty, bdAnim);
                _segTranslates[i].BeginAnimation(TranslateTransform.YProperty, liftAnim);
            }
            else if (!lit && wasLit)
            {
                var delay = TimeSpan.FromMilliseconds(Math.Max(0, (oldLit - 1 - i) * 28));
                _segBgBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty,
                    new ColorAnimation(offBgColor, TimeSpan.FromMilliseconds(160)) { BeginTime = delay, EasingFunction = ease });
                _segBorderBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty,
                    new ColorAnimation(offBorderColor, TimeSpan.FromMilliseconds(160)) { BeginTime = delay, EasingFunction = ease });
                _segTranslates[i].BeginAnimation(TranslateTransform.YProperty, null);
                _segTranslates[i].Y = 0;
            }
            else if (lit && goalStateFlipped)
            {
                _segBgBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty,
                    new ColorAnimation(litBgColor, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
                _segBorderBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty,
                    new ColorAnimation(litBorderColor, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
            }
            else
            {
                _segBgBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty, null);
                _segBorderBrushes[i].BeginAnimation(SolidColorBrush.ColorProperty, null);
                _segBgBrushes[i].Color = lit ? litBgColor : offBgColor;
                _segBorderBrushes[i].Color = lit ? litBorderColor : offBorderColor;
            }
        }

        _prevLitSegs = filledSegs;
    }

    private void UpdateNumericTexts(int dispMl, int dispPct, int goalMl, bool met)
    {
        if (_amountText is not null)
        {
            var text = $"{TrainingEngine.FormatMlBr(dispMl)} / {TrainingEngine.FormatMlBr(goalMl)}";
            if (!string.Equals(text, _lastAmountFormatted, StringComparison.Ordinal))
            {
                _lastAmountFormatted = text;
                _amountText.Text = text;
            }
        }

        if (_pctBadgeText is not null)
        {
            var pctText = met && dispMl >= goalMl ? $"✓ {dispPct}%" : $"{dispPct}%";
            if (!string.Equals(pctText, _lastPctFormatted, StringComparison.Ordinal))
            {
                _lastPctFormatted = pctText;
                _pctBadgeText.Text = pctText;
            }
        }
    }

    private void StepAnimation()
    {
        if (!IsVisible) return;

        var nowMs = _clock.ElapsedMilliseconds;
        var dt = _lastElapsedMs <= 0 ? 0.016 : Math.Clamp((nowMs - _lastElapsedMs) / 1000.0, 0.001, 0.05);
        _lastElapsedMs = nowMs;

        _phase += dt * (4.8 + _splashEnergy * 5.2);
        if (_splashEnergy > 0)
            _splashEnergy = Math.Max(0, _splashEnergy - dt * 1.45);

        // Física amortecida suave no nível do líquido
        var diff = _targetRatio - _displayRatio;
        if (Math.Abs(diff) > 0.0008 || Math.Abs(_ratioVelocity) > 0.002)
        {
            var accel = diff * 52.0 - _ratioVelocity * 11.5;
            _ratioVelocity += accel * dt;
            _displayRatio = Math.Clamp(_displayRatio + _ratioVelocity * dt, 0.0, 1.04);
        }
        else
        {
            _displayRatio = _targetRatio;
            _ratioVelocity = 0;
        }

        // Count-up rápido (~320ms) nos números de ml e %
        if (_tweenProgress < 1.0)
        {
            _tweenProgress = Math.Min(1.0, _tweenProgress + dt / 0.32);
            var eased = 1.0 - Math.Pow(1.0 - _tweenProgress, 3);
            _displayMl = _startMl + (_targetMl - _startMl) * eased;
            _displayPct = _startPct + (_targetPct - _startPct) * eased;
            if (_tweenProgress >= 1.0)
            {
                _displayMl = _targetMl;
                _displayPct = _targetPct;
            }
            var (goal, _, _, _, _) = ReadDayValues();
            UpdateNumericTexts((int)Math.Round(_displayMl), (int)Math.Round(_displayPct), goal, _hasTargetGoalMet);
        }

        UpdateBottleVisuals();
    }

    private void UpdateBottleVisuals()
    {
        if (_bottleCanvas is null || _outerBodyRect is null || _liquidDeepRect is null || _liquidMidRect is null) return;

        var w = _bottleCanvas.Width;
        var h = _bottleCanvas.Height;
        var capH = Math.Round(h * 0.11);
        var bodyTop = capH + 2;
        var bodyH = h - bodyTop - 2;
        var innerLeft = 4.0;
        var innerTop = bodyTop + 3;
        var innerW = w - 8.0;
        var innerH = bodyH - 6.0;

        _outerBodyRect.Stroke = _hasTargetGoalMet ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("EdgeStrongBrush");

        var clampedRatio = Math.Clamp(_displayRatio, 0, 1);
        var fillH = innerH * clampedRatio;

        if (fillH > 0.5)
        {
            var liquidTop = innerTop + (innerH - fillH);

            _liquidDeepRect.Visibility = Visibility.Visible;
            _liquidDeepRect.Width = innerW;
            _liquidDeepRect.Height = fillH;
            Canvas.SetLeft(_liquidDeepRect, innerLeft);
            Canvas.SetTop(_liquidDeepRect, liquidTop);

            var midH = Math.Min(fillH, Math.Max(2, fillH * 0.45));
            _liquidMidRect.Visibility = Visibility.Visible;
            _liquidMidRect.Width = innerW;
            _liquidMidRect.Height = midH;
            Canvas.SetLeft(_liquidMidRect, innerLeft);
            Canvas.SetTop(_liquidMidRect, liquidTop);

            var reduced = _api.Preferences.ReducedMotion;
            var waveAmp = reduced ? 0.0 : (1.5 + _splashEnergy * 2.3 + Math.Min(1.2, Math.Abs(_ratioVelocity) * 2.5));
            var cols = _waveCols.Count;
            var colW = cols > 0 ? innerW / cols : innerW;

            for (var c = 0; c < cols; c++)
            {
                var r = _waveCols[c];
                r.Visibility = Visibility.Visible;
                var phase = _phase + (c * 0.85);
                var offset = waveAmp > 0 ? Math.Round(Math.Sin(phase) * waveAmp) : 0;
                var y = Math.Clamp(liquidTop + offset, innerTop, innerTop + innerH - 3);
                r.Width = Math.Ceiling(colW);
                r.Height = 3;
                Canvas.SetLeft(r, innerLeft + c * colW);
                Canvas.SetTop(r, y);
            }

            // Bolhas pixeladas subindo continuamente
            var activeBubbles = !reduced && fillH > 10 ? (_splashEnergy > 0.15 ? 5 : 2) : 0;
            for (var b = 0; b < _bubbleRects.Count; b++)
            {
                var br = _bubbleRects[b];
                if (b >= activeBubbles)
                {
                    br.Visibility = Visibility.Collapsed;
                    continue;
                }
                var prog = ((_phase * 0.18) + b * 0.29) % 1.0;
                var by = liquidTop + fillH - 4 - prog * (fillH - 6);
                var drift = Math.Sin(_phase * 0.7 + b * 1.9) * 2.0;
                var baseX = innerLeft + 4 + ((b * 11) % Math.Max(4, (int)innerW - 10));
                var bx = Math.Clamp(Math.Round(baseX + drift), innerLeft + 2, innerLeft + innerW - 5);
                if (by >= liquidTop + 3 && by <= innerTop + innerH - 4)
                {
                    br.Visibility = Visibility.Visible;
                    Canvas.SetLeft(br, bx);
                    Canvas.SetTop(br, Math.Round(by));
                }
                else
                {
                    br.Visibility = Visibility.Collapsed;
                }
            }

            // Gotículas rápidas de splash ao adicionar água
            var showDrops = !reduced && _splashEnergy > 0.2 && fillH < innerH - 6;
            for (var d = 0; d < _dropletRects.Count; d++)
            {
                var dr = _dropletRects[d];
                if (!showDrops)
                {
                    dr.Visibility = Visibility.Collapsed;
                    continue;
                }
                var arc = Math.Sin((1.0 - _splashEnergy) * Math.PI);
                var dy = Math.Clamp(liquidTop - 3 - arc * (8.0 + d * 2.5), innerTop, innerTop + innerH - 3);
                var dx = Math.Clamp(innerLeft + innerW * (0.22 + d * 0.28) + (d - 1) * (1.0 - _splashEnergy) * 5.0, innerLeft + 1, innerLeft + innerW - 3);
                dr.Visibility = Visibility.Visible;
                dr.Opacity = Math.Clamp(_splashEnergy * 1.4, 0, 1);
                Canvas.SetLeft(dr, Math.Round(dx));
                Canvas.SetTop(dr, Math.Round(dy));
            }
        }
        else
        {
            _liquidDeepRect.Visibility = Visibility.Collapsed;
            _liquidMidRect.Visibility = Visibility.Collapsed;
            foreach (var wcol in _waveCols) wcol.Visibility = Visibility.Collapsed;
            foreach (var br in _bubbleRects) br.Visibility = Visibility.Collapsed;
            foreach (var dr in _dropletRects) dr.Visibility = Visibility.Collapsed;
        }
    }

    private async Task AddAsync(int ml)
    {
        if (_busy) return;
        _busy = true;
        var before = ReadDayValues();
        try
        {
            var optimisticDayMl = Math.Min(50000, before.DayMl + ml);
            ApplyDisplayTarget(before.GoalMl, before.PresetMl, before.PresetName, optimisticDayMl, canUndo: true, instant: false, triggerSplash: true);

            var ok = await _api.AddHydrationAsync(_dateKey, ml);
            if (ok)
            {
                SyncFromState(instant: false);
                var after = ReadDayValues();
                if (after.DayMl >= after.GoalMl && before.DayMl < after.GoalMl)
                    ToastHub.Ok("meta de hidratação batida! +1 selo mais perto");
                else
                    ToastHub.Ok($"+{TrainingEngine.FormatMlBr(ml)} registrado ({TrainingEngine.FormatMlBr(after.DayMl)})");
                _onChanged?.Invoke();
            }
            else
            {
                SyncFromState(instant: false);
                ToastHub.Warn(_api.LastSyncError ?? "erro ao registrar água");
            }
        }
        finally { _busy = false; }
    }

    private async Task UndoAsync()
    {
        if (_busy) return;
        _busy = true;
        var before = ReadDayValues();
        try
        {
            var lastMl = before.PresetMl;
            if (_api.State.Hydration?.Days.TryGetValue(_dateKey, out var dayData) == true && dayData is { Entries.Count: > 0 })
                lastMl = dayData.Entries[^1].Ml;
            var optimisticDayMl = Math.Max(0, before.DayMl - lastMl);
            ApplyDisplayTarget(before.GoalMl, before.PresetMl, before.PresetName, optimisticDayMl, canUndo: optimisticDayMl > 0, instant: false, triggerSplash: false);

            var ok = await _api.UndoHydrationAsync(_dateKey);
            SyncFromState(instant: false);
            if (ok)
            {
                ToastHub.Ok("último registro de água desfeito");
                _onChanged?.Invoke();
            }
        }
        finally { _busy = false; }
    }

    private void OpenManualModal()
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "> registrar água manualmente", Style = UiFactory.StyleOf("SectionTitleStyle"), Margin = new Thickness(0, 0, 0, 8) });
        sp.Children.Add(new TextBlock { Text = "escolha um atalho rápido ou digite qualquer volume em ml:", Style = UiFactory.StyleOf("SecondaryTextStyle"), Margin = new Thickness(0, 0, 0, 12) });

        var quickRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        foreach (var preset in new[] { 200, 250, 350, 500, 750, 1000 })
        {
            var b = UiFactory.CreateButton($"+ {TrainingEngine.FormatMlBr(preset)}", async () =>
            {
                _closeModal();
                await AddAsync(preset);
            });
            b.Margin = new Thickness(0, 0, 6, 6);
            quickRow.Children.Add(b);
        }
        sp.Children.Add(quickRow);

        var mlBox = new TextBox { Text = "300" };
        sp.Children.Add(UiFactory.CreateLabeledField("volume personalizado (ml)", mlBox));

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = UiFactory.CreateButton("cancelar", _closeModal);
        cancel.Margin = new Thickness(0, 0, 8, 0);
        var save = UiFactory.CreateButton("registrar", async () =>
        {
            if (!int.TryParse(mlBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var ml) || ml < 1 || ml > 5000)
            {
                ToastHub.Warn("informe entre 1 e 5000 ml");
                return;
            }
            _closeModal();
            await AddAsync(ml);
        }, "PrimaryButtonStyle");
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        sp.Children.Add(actions);
        _showModal(sp);
    }

    private void OpenConfigModal()
    {
        var (goal, preset, presetName, _, _) = ReadDayValues();
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "> configurar meta de água", Style = UiFactory.StyleOf("SectionTitleStyle"), Margin = new Thickness(0, 0, 0, 8) });
        sp.Children.Add(new TextBlock { Text = "defina sua meta diária e o tamanho do seu recipiente favorito para somar em 1 clique.", Style = UiFactory.StyleOf("SecondaryTextStyle"), Margin = new Thickness(0, 0, 0, 12) });

        var goalBox = new TextBox { Text = goal.ToString(CultureInfo.InvariantCulture) };
        var presetBox = new TextBox { Text = preset.ToString(CultureInfo.InvariantCulture) };
        var nameBox = new TextBox { Text = presetName };

        var quickRecs = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
        foreach (var (ml, lbl) in new[] { (250, "copo 250 ml"), (500, "garrafa 500 ml"), (750, "squeeze 750 ml"), (1000, "garrafa 1 L") })
        {
            var chip = UiFactory.CreateButton(lbl, () =>
            {
                presetBox.Text = ml.ToString(CultureInfo.InvariantCulture);
                nameBox.Text = lbl;
            });
            chip.Margin = new Thickness(0, 0, 6, 6);
            quickRecs.Children.Add(chip);
        }
        sp.Children.Add(quickRecs);
        sp.Children.Add(UiFactory.CreateLabeledField("meta diária (ml) — ex: 3000 = 3 L", goalBox));
        sp.Children.Add(UiFactory.CreateLabeledField("recipiente padrão em 1 clique (ml)", presetBox));
        sp.Children.Add(UiFactory.CreateLabeledField("rótulo do recipiente", nameBox));

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = UiFactory.CreateButton("cancelar", _closeModal);
        cancel.Margin = new Thickness(0, 0, 8, 0);
        var save = UiFactory.CreateButton("salvar meta", async () =>
        {
            if (!int.TryParse(goalBox.Text.Trim(), out var gMl) || gMl < 250 || gMl > 15000)
            {
                ToastHub.Warn("meta deve estar entre 250 e 15000 ml");
                return;
            }
            if (!int.TryParse(presetBox.Text.Trim(), out var pMl) || pMl < 50 || pMl > 5000)
            {
                ToastHub.Warn("recipiente padrão deve estar entre 50 e 5000 ml");
                return;
            }
            var lbl = string.IsNullOrWhiteSpace(nameBox.Text) ? TrainingEngine.FormatMlBr(pMl) : nameBox.Text.Trim();
            _closeModal();
            var ok = await _api.SaveHydrationConfigAsync(gMl, pMl, lbl);
            if (ok)
            {
                SyncFromState();
                ToastHub.Ok($"meta atualizada: {TrainingEngine.FormatMlBr(gMl)} ({TrainingEngine.FormatMlBr(pMl)} por clique)");
                _onChanged?.Invoke();
            }
        }, "PrimaryButtonStyle");
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        sp.Children.Add(actions);
        _showModal(sp);
    }
}
