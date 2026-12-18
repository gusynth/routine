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

    private static int _subTabTransitionSeq;
    private static readonly Dictionary<TextBlock, System.Windows.Threading.DispatcherTimer> TypeTimers = [];

    /// <summary>
    /// Transição Terminal Reveal para Viewport principal:
    /// cortina CRT revelando o buffer de cima para baixo (~300ms) + acomodação vertical sutil,
    /// sem flash vazio e sem linha piscando no topo.
    /// </summary>
    public static void TransitionViewport(
        ContentControl viewport,
        UIElement nextContent,
        bool reducedMotion,
        int direction = 0)
    {
        var token = ++_viewportTransitionSeq;

        if (reducedMotion)
        {
            viewport.BeginAnimation(UIElement.OpacityProperty, null);
            viewport.Opacity = 1;
            nextContent.Clip = null;
            viewport.Content = nextContent;
            return;
        }

        var fromY = direction < 0 ? -6.0 : 6.0;
        var tt = new TranslateTransform(0, fromY);
        nextContent.RenderTransform = tt;
        nextContent.Clip = new RectangleGeometry(new Rect(0, 0, 2000, 1));
        viewport.Content = nextContent;
        viewport.BeginAnimation(UIElement.OpacityProperty, null);
        viewport.Opacity = 1;

        viewport.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            if (token != _viewportTransitionSeq) return;

            var w = Math.Max(viewport.ActualWidth, nextContent is FrameworkElement fe ? fe.ActualWidth : 0);
            var h = Math.Max(viewport.ActualHeight, nextContent is FrameworkElement fe2 ? fe2.ActualHeight : 0);
            if (w < 320) w = 960;
            if (h < 240) h = 720;

            var clipRect = new RectangleGeometry(new Rect(0, 0, w + 24, Math.Max(12, h * 0.08)));
            nextContent.Clip = clipRect;

            var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
            var rectAnim = new RectAnimation(
                new Rect(0, 0, w + 24, Math.Max(12, h * 0.08)),
                new Rect(0, 0, w + 24, h + 24),
                TimeSpan.FromMilliseconds(300))
            {
                EasingFunction = ease
            };
            rectAnim.Completed += (_, _) =>
            {
                if (token == _viewportTransitionSeq)
                    nextContent.Clip = null;
            };

            clipRect.BeginAnimation(RectangleGeometry.RectProperty, rectAnim);
            tt.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(fromY, 0, TimeSpan.FromMilliseconds(260)) { EasingFunction = ease });
        });
    }

    public static void TransitionSubTab(
        ContentControl host,
        UIElement nextContent,
        bool reducedMotion,
        int direction = 0)
    {
        var token = ++_subTabTransitionSeq;

        if (reducedMotion)
        {
            host.BeginAnimation(UIElement.OpacityProperty, null);
            host.Opacity = 1;
            nextContent.Clip = null;
            host.Content = nextContent;
            return;
        }

        var fromX = direction > 0 ? 12.0 : (direction < 0 ? -12.0 : 0.0);
        var tt = new TranslateTransform(fromX, 4);
        nextContent.RenderTransform = tt;
        nextContent.Clip = new RectangleGeometry(new Rect(0, 0, 2000, 1));
        host.Content = nextContent;
        host.BeginAnimation(UIElement.OpacityProperty, null);
        host.Opacity = 1;

        host.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            if (token != _subTabTransitionSeq) return;

            var w = Math.Max(host.ActualWidth, nextContent is FrameworkElement fe ? fe.ActualWidth : 0);
            var h = Math.Max(host.ActualHeight, nextContent is FrameworkElement fe2 ? fe2.ActualHeight : 0);
            if (w < 320) w = 960;
            if (h < 240) h = 640;
            var revealH = Math.Min(h, 960);

            var clipRect = new RectangleGeometry(new Rect(0, 0, w + 24, Math.Max(16, revealH * 0.1)));
            nextContent.Clip = clipRect;

            var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
            var rectAnim = new RectAnimation(
                new Rect(0, 0, w + 24, Math.Max(16, revealH * 0.1)),
                new Rect(0, 0, w + 24, h + 24),
                TimeSpan.FromMilliseconds(260))
            {
                EasingFunction = ease
            };
            rectAnim.Completed += (_, _) =>
            {
                if (token == _subTabTransitionSeq)
                    nextContent.Clip = null;
            };

            clipRect.BeginAnimation(RectangleGeometry.RectProperty, rectAnim);
            tt.BeginAnimation(TranslateTransform.XProperty,
                new DoubleAnimation(fromX, 0, TimeSpan.FromMilliseconds(230)) { EasingFunction = ease });
            tt.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(4, 0, TimeSpan.FromMilliseconds(230)) { EasingFunction = ease });
        });
    }

    public static void AnimateTerminalText(TextBlock target, string fullText, bool reducedMotion)
    {
        if (TypeTimers.TryGetValue(target, out var existing))
        {
            existing.Stop();
            TypeTimers.Remove(target);
        }

        if (reducedMotion || string.IsNullOrEmpty(fullText) || fullText.Length <= 2)
        {
            target.Text = fullText;
            return;
        }

        var prefixLen = fullText.StartsWith("~/", StringComparison.Ordinal) ? 2 : 0;
        var current = Math.Min(fullText.Length, prefixLen + 1);
        target.Text = fullText[..current];

        var timer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        TypeTimers[target] = timer;
        timer.Tick += (_, _) =>
        {
            current = Math.Min(fullText.Length, current + 2);
            target.Text = fullText[..current];
            if (current >= fullText.Length)
            {
                timer.Stop();
                if (TypeTimers.TryGetValue(target, out var cur) && ReferenceEquals(cur, timer))
                    TypeTimers.Remove(target);
            }
        };
        timer.Start();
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
        var bouncing = false;

        void GlideTo(double toX, int ms = 170)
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

        void PlayClickNudgeAndRecenter()
        {
            if (isReducedMotion())
            {
                translate.BeginAnimation(TranslateTransform.XProperty, null);
                translate.X = 0;
                return;
            }

            bouncing = true;
            var xKeyframes = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(290) };
            xKeyframes.KeyFrames.Add(new EasingDoubleKeyFrame(
                5.0,
                KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(95)),
                new CubicEase { EasingMode = EasingMode.EaseOut }));
            xKeyframes.KeyFrames.Add(new EasingDoubleKeyFrame(
                0.0,
                KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(290)),
                new QuinticEase { EasingMode = EasingMode.EaseOut }));
            xKeyframes.Completed += (_, _) =>
            {
                bouncing = false;
            };
            translate.BeginAnimation(TranslateTransform.XProperty, xKeyframes);

            var scaleEase = new CubicEase { EasingMode = EasingMode.EaseOut };
            var scaleX = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(240) };
            scaleX.KeyFrames.Add(new EasingDoubleKeyFrame(1.08, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(85)), scaleEase));
            scaleX.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(240)), scaleEase));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleX.Clone());
        }

        button.MouseEnter += (_, _) =>
        {
            if (!bouncing) GlideTo(2.5, 130);
        };
        button.MouseLeave += (_, _) =>
        {
            if (!bouncing) GlideTo(0.0, 170);
        };
        button.Click += (_, _) => PlayClickNudgeAndRecenter();

        return active =>
        {
            var wasActive = isActive;
            isActive = active;
            if (active && !wasActive)
            {
                if (!bouncing) PlayClickNudgeAndRecenter();
            }
            else if (!bouncing)
            {
                GlideTo(0.0, 170);
            }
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
