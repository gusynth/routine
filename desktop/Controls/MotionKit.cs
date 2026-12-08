using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace RoutineDesktop.Controls;

/// <summary>
/// Motor de motion Cinética Terminal 16-bit:
/// - Entrada em cascata (stagger 35ms, slide vertical seco 8px)
/// - Animação mecânica nos ícones da sidebar
/// - Cursor terminal '_' piscante (stepped)
/// - Flash verde breve ao concluir/salvar
/// - Brush procedural Bayer dither 1-bit monocromático (zero peso GPU).
/// </summary>
public static class MotionKit
{
    private static int _viewportTransitionSeq;

    /// <summary>
    /// Transição suave de tela (cross-fade 90ms saída → troca → entrada sincronizada após layout em 220ms + slide 10px).
    /// Cancela transições anteriores se o usuário trocar de aba rapidamente, sem piscar nem travar.
    /// </summary>
    public static void TransitionViewport(ContentControl viewport, UIElement nextContent, bool reducedMotion)
    {
        var token = ++_viewportTransitionSeq;

        if (reducedMotion)
        {
            viewport.BeginAnimation(UIElement.OpacityProperty, null);
            viewport.Opacity = 1;
            viewport.Content = nextContent;
            return;
        }

        void MountAndEnter()
        {
            if (token != _viewportTransitionSeq) return;

            var tt = new TranslateTransform(0, 10);
            nextContent.RenderTransform = tt;
            nextContent.Opacity = 0;
            viewport.Content = nextContent;
            viewport.BeginAnimation(UIElement.OpacityProperty, null);
            viewport.Opacity = 1;

            // Dispara somente após WPF concluir a medição/layout da nova tela (evita saltos no frame 0)
            viewport.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
            {
                if (token != _viewportTransitionSeq) return;
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                nextContent.BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
                tt.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(10, 0, TimeSpan.FromMilliseconds(240)) { EasingFunction = ease });
            });
        }

        if (viewport.Content is UIElement current)
        {
            var fadeOut = new DoubleAnimation(current.Opacity, 0, TimeSpan.FromMilliseconds(90))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
            };
            fadeOut.Completed += (_, _) => MountAndEnter();
            current.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }
        else
        {
            MountAndEnter();
        }
    }

    public static void AnimateCascade(Panel container, bool reducedMotion)
    {
        if (reducedMotion) return;

        var index = 0;
        foreach (UIElement child in container.Children)
        {
            if (child is not FrameworkElement fe || fe.Visibility != Visibility.Visible) continue;
            var delay = TimeSpan.FromMilliseconds(Math.Min(index * 35, 240));
            index++;

            var translate = new TranslateTransform(0, 8);
            fe.RenderTransform = translate;
            fe.Opacity = 0;

            var ease = new QuarticEase { EasingMode = EasingMode.EaseOut };

            var fadeAnim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180))
            {
                BeginTime = delay,
                EasingFunction = ease
            };
            var slideAnim = new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(190))
            {
                BeginTime = delay,
                EasingFunction = ease
            };

            fe.BeginAnimation(UIElement.OpacityProperty, fadeAnim);
            translate.BeginAnimation(TranslateTransform.YProperty, slideAnim);
        }
    }

    public static void AttachCursorBlink(UIElement cursor, bool reducedMotion)
    {
        cursor.BeginAnimation(UIElement.OpacityProperty, null);
        if (reducedMotion)
        {
            cursor.Opacity = 1;
            return;
        }

        var anim = new DoubleAnimationUsingKeyFrames
        {
            Duration = TimeSpan.FromMilliseconds(1050),
            RepeatBehavior = RepeatBehavior.Forever
        };
        anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(1, KeyTime.FromPercent(0.0)));
        anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromPercent(0.52)));
        cursor.BeginAnimation(UIElement.OpacityProperty, anim);
    }

    public static Action<bool> AttachNavPulse(FrameworkElement icon, Button button, Func<bool> isReducedMotion)
    {
        var translate = new TranslateTransform(0, 0);
        var scale = new ScaleTransform(1, 1);
        var group = new TransformGroup();
        group.Children.Add(scale);
        group.Children.Add(translate);
        icon.RenderTransformOrigin = new Point(0.5, 0.5);
        icon.RenderTransform = group;

        var isActive = false;

        void GlideTo(double toX, int ms = 180)
        {
            if (isReducedMotion())
            {
                translate.BeginAnimation(TranslateTransform.XProperty, null);
                translate.X = toX;
                return;
            }
            var anim = new DoubleAnimation(toX, TimeSpan.FromMilliseconds(ms))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            translate.BeginAnimation(TranslateTransform.XProperty, anim);
        }

        void PulseScale()
        {
            if (isReducedMotion()) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var animX = new DoubleAnimation(1.16, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease };
            var animY = new DoubleAnimation(1.16, 1.0, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease };
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, animX);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, animY);
        }

        button.MouseEnter += (_, _) => GlideTo(isActive ? 3.0 : 3.0, 170);
        button.MouseLeave += (_, _) => GlideTo(isActive ? 2.0 : 0.0, 200);
        button.Click += (_, _) => PulseScale();

        return active =>
        {
            isActive = active;
            GlideTo(active ? 2.0 : 0.0, 200);
        };
    }

    public static void AnimateSidebarWidth(FrameworkElement sidebar, double toWidth, bool reducedMotion)
    {
        if (reducedMotion)
        {
            sidebar.BeginAnimation(FrameworkElement.WidthProperty, null);
            sidebar.Width = toWidth;
            return;
        }
        var fromWidth = double.IsNaN(sidebar.Width) ? sidebar.ActualWidth : sidebar.Width;
        if (fromWidth <= 0) fromWidth = toWidth;
        var anim = new DoubleAnimation(fromWidth, toWidth, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut }
        };
        sidebar.BeginAnimation(FrameworkElement.WidthProperty, anim);
    }

    public static void FlashAccent(Border target, bool reducedMotion)
    {
        if (reducedMotion) return;
        var accentColor = Theme.SuiteThemes.Parse(Theme.SuiteThemes.Current.Accent);
        var origBorder = target.BorderBrush is SolidColorBrush sb ? sb.Color : Theme.SuiteThemes.Parse(Theme.SuiteThemes.Current.Edge);
        var brush = new SolidColorBrush(accentColor);
        target.BorderBrush = brush;

        var anim = new ColorAnimation(accentColor, origBorder, TimeSpan.FromMilliseconds(420))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        brush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
    }

    public static Brush CreateBayerDitherBrush()
    {
        var group = new DrawingGroup();
        // Grade 8x8 com 2 pontos monocromáticos sutis (equivalente ao radial-gradient Bayer 1-bit do Krono)
        group.Children.Add(new GeometryDrawing(
            new SolidColorBrush(Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF)),
            null,
            new RectangleGeometry(new Rect(0, 0, 1, 1))));
        group.Children.Add(new GeometryDrawing(
            new SolidColorBrush(Color.FromArgb(0x10, 0x90, 0x90, 0x90)),
            null,
            new RectangleGeometry(new Rect(4, 4, 1, 1))));

        var brush = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, 8, 8),
            ViewportUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None
        };
        brush.Freeze();
        return brush;
    }
}
