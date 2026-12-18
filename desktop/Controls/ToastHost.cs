using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace RoutineDesktop.Controls;

/// <summary>
/// HUD Toast Terminal 16-bit no canto inferior direito (estilo HudNoticeWindow do Krono),
/// com barra regressiva em #34D374 / #E5B95C / #DC2626 e entrada seca 8px.
/// </summary>
public static class ToastHub
{
    public static event Action<string, string>? Posted;

    public static void Ok(string message) => Posted?.Invoke(message, "ok");
    public static void Warn(string message) => Posted?.Invoke(message, "warn");
    public static void Error(string message) => Posted?.Invoke(message, "error");
}

public sealed class ToastHost : IDisposable
{
    private readonly StackPanel _container;
    private readonly Func<bool> _isReducedMotion;
    private readonly Action<string, string> _handler;

    public ToastHost(StackPanel container, Func<bool> isReducedMotion)
    {
        _container = container;
        _isReducedMotion = isReducedMotion;
        _handler = (msg, kind) => _container.Dispatcher.Invoke(() => Show(msg, kind));
        ToastHub.Posted += _handler;
    }

    public void Dispose()
    {
        ToastHub.Posted -= _handler;
    }

    public void Show(string message, string kind = "ok")
    {
        var (prefix, colorHex, bgHex) = kind switch
        {
            "warn"  => ("[ ! ]", "#E5B95C", "#161104"),
            "error" => ("[ x ]", "#DC2626", "#1D0303"),
            _       => ("[ok]",  "#34D374", "#06150C")
        };

        var accent = (SolidColorBrush)new BrushConverter().ConvertFromString(colorHex)!;
        var bg = (SolidColorBrush)new BrushConverter().ConvertFromString(bgHex)!;

        var body = new StackPanel();
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 9, 14, 9) };
        row.Children.Add(new TextBlock
        {
            Text = prefix,
            Foreground = accent,
            FontWeight = FontWeights.Bold,
            FontSize = 11.5,
            Margin = new Thickness(0, 0, 8, 0)
        });
        row.Children.Add(new TextBlock
        {
            Text = message.ToLowerInvariant(),
            Foreground = UiFactory.Brush("TextBrush"),
            FontSize = 11.5,
            MaxWidth = 320,
            TextWrapping = TextWrapping.Wrap
        });
        body.Children.Add(row);

        var barScale = new ScaleTransform(1, 1);
        var bar = new Rectangle
        {
            Height = 2,
            Fill = accent,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            RenderTransformOrigin = new Point(0, 0.5),
            RenderTransform = barScale
        };
        body.Children.Add(bar);

        var translate = new TranslateTransform(0, 10);
        var card = new Border
        {
            Background = bg,
            BorderBrush = accent,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 8, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            SnapsToDevicePixels = true,
            RenderTransform = translate,
            Child = body
        };

        while (_container.Children.Count >= 3)
            _container.Children.RemoveAt(0);

        _container.Children.Add(card);

        const int lifeMs = 2800;
        if (!_isReducedMotion())
        {
            card.Opacity = 0;
            var ease = new QuarticEase { EasingMode = EasingMode.EaseOut };
            card.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
            translate.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
            barScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(lifeMs)));
        }

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(lifeMs) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (_isReducedMotion())
            {
                _container.Children.Remove(card);
                return;
            }
            var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(180));
            fadeOut.Completed += (_, _) => _container.Children.Remove(card);
            card.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        };
        timer.Start();
    }
}
