using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
using RoutineDesktop.Controls;

namespace RoutineDesktop;

public partial class SplashWindow : Window
{
    private const int TotalSegments = 14;
    private readonly List<Border> _segments = [];
    private readonly List<string> _lines = [];
    private readonly bool _reducedMotion;
    private bool _dismissed;
    private bool _closing;

    public bool WasDismissedByUser { get; private set; }

    public SplashWindow(string themeDisplayName, bool reducedMotion)
    {
        InitializeComponent();
        _reducedMotion = reducedMotion;
        ThemeTag.Text = $"tema: {themeDisplayName} · v1.2.0";

        Deactivated += (_, _) => DismissSoftly(byUser: true);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                DismissSoftly(byUser: true);
            }
        };

        for (var i = 0; i < TotalSegments; i++)
        {
            SegmentsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var seg = new Border
            {
                Margin = new Thickness(i == 0 ? 0 : 3, 0, 0, 0),
                Background = UiFactory.Brush("BgDeepBrush"),
                BorderBrush = UiFactory.Brush("EdgeBrush"),
                BorderThickness = new Thickness(1)
            };
            Grid.SetColumn(seg, i);
            SegmentsGrid.Children.Add(seg);
            _segments.Add(seg);
        }
    }

    public void DismissSoftly(bool byUser = false)
    {
        if (_dismissed || _closing) return;
        _dismissed = true;
        if (byUser) WasDismissedByUser = true;

        if (_reducedMotion)
        {
            Hide();
            return;
        }

        var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(140))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        fade.Completed += (_, _) =>
        {
            if (_dismissed && !_closing) Hide();
        };
        BeginAnimation(OpacityProperty, fade);
    }

    public void SetStep(string message, int progressPercent, bool okPrevious = false)
    {
        if (_dismissed || _closing) return;

        if (okPrevious && _lines.Count > 0)
            _lines[^1] = _lines[^1] + "  [ok]";

        _lines.Add(message);
        if (_lines.Count > 4) _lines.RemoveAt(0);

        LogPanel.Children.Clear();
        for (var i = 0; i < _lines.Count; i++)
        {
            var isLast = i == _lines.Count - 1;
            LogPanel.Children.Add(new TextBlock
            {
                Text = isLast ? $"> {_lines[i]}_" : $"> {_lines[i]}",
                FontSize = 11.5,
                Foreground = isLast ? UiFactory.Brush("TextBrush") : UiFactory.Brush("AccentBrush"),
                Margin = new Thickness(0, i == 0 ? 0 : 3, 0, 0)
            });
        }

        var lit = Math.Clamp((int)Math.Ceiling(TotalSegments * (progressPercent / 100.0)), 1, TotalSegments);
        for (var i = 0; i < _segments.Count; i++)
        {
            var active = i < lit;
            _segments[i].Background = active ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("BgDeepBrush");
            _segments[i].BorderBrush = active ? UiFactory.Brush("AccentDimBrush") : UiFactory.Brush("EdgeBrush");
        }
    }

    public void CompleteAndClose()
    {
        if (_closing) return;
        _closing = true;

        if (_dismissed)
        {
            Close();
            return;
        }

        if (_lines.Count > 0 && !_lines[^1].EndsWith("[ok]"))
            _lines[^1] += "  [ok]";
        SetStepInternalFinish();

        if (_reducedMotion)
        {
            Close();
            return;
        }

        var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(160));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }

    private void SetStepInternalFinish()
    {
        _lines.Add("pronto");
        if (_lines.Count > 4) _lines.RemoveAt(0);
        LogPanel.Children.Clear();
        for (var i = 0; i < _lines.Count; i++)
        {
            var isLast = i == _lines.Count - 1;
            LogPanel.Children.Add(new TextBlock
            {
                Text = isLast ? $"> {_lines[i]}_" : $"> {_lines[i]}",
                FontSize = 11.5,
                Foreground = isLast ? UiFactory.Brush("TextBrush") : UiFactory.Brush("AccentBrush"),
                Margin = new Thickness(0, i == 0 ? 0 : 3, 0, 0)
            });
        }
        for (var i = 0; i < _segments.Count; i++)
        {
            _segments[i].Background = UiFactory.Brush("AccentBrush");
            _segments[i].BorderBrush = UiFactory.Brush("AccentDimBrush");
        }
    }
}
