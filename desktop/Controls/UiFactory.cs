using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RoutineDesktop.Theme;

namespace RoutineDesktop.Controls;

/// <summary>
/// Helpers de layout Omarchy / Terminal 16-bit: centralização estrita, bordas 1px,
/// cabeçalhos numerados ("01 // visão geral") e cards padronizados.
/// </summary>
public static class UiFactory
{
    public static Brush Brush(string key) => (Brush)Application.Current.FindResource(key);
    public static Style StyleOf(string key) => (Style)Application.Current.FindResource(key);

    public static ScrollViewer CreateCenteredPage(out StackPanel content, double maxWidth = 1220)
    {
        content = new StackPanel
        {
            MaxWidth = maxWidth,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 10, 0, 38)
        };

        var centerHost = new Grid
        {
            MaxWidth = maxWidth,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        centerHost.Children.Add(content);

        var scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(34, 24, 34, 28),
            Content = centerHost
        };
        scroller.SizeChanged += (_, e) =>
        {
            var available = Math.Max(400, e.NewSize.Width - 76);
            centerHost.Width = Math.Min(maxWidth, available);
        };
        return scroller;
    }

    public static bool TryCopyToClipboard(string text)
    {
        for (var i = 0; i < 3; i++)
        {
            try
            {
                Clipboard.SetDataObject(text, true);
                return true;
            }
            catch
            {
                Thread.Sleep(25);
            }
        }
        return false;
    }

    public static UIElement CreatePageHeader(string index, string icon, string title, string subtitle, UIElement? rightAction = null)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var left = new StackPanel();
        var eyebrow = new TextBlock
        {
            Text = $"{index} // routine",
            Style = StyleOf("EyebrowStyle"),
            Margin = new Thickness(0, 0, 0, 4)
        };
        left.Children.Add(eyebrow);

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var ico = PixelIcons.Create(icon, 22, Brush("AccentBrush"));
        ico.Margin = new Thickness(0, 0, 12, 0);
        ico.VerticalAlignment = VerticalAlignment.Center;
        titleRow.Children.Add(ico);
        titleRow.Children.Add(new TextBlock
        {
            Text = title.ToLowerInvariant(),
            Style = StyleOf("PageTitleStyle"),
            VerticalAlignment = VerticalAlignment.Center
        });
        left.Children.Add(titleRow);

        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            left.Children.Add(new TextBlock
            {
                Text = subtitle,
                Style = StyleOf("SecondaryTextStyle"),
                Margin = new Thickness(0, 4, 0, 0)
            });
        }

        Grid.SetColumn(left, 0);
        grid.Children.Add(left);

        if (rightAction is not null)
        {
            if (rightAction is FrameworkElement fe) fe.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(rightAction, 1);
            grid.Children.Add(rightAction);
        }

        var container = new Border
        {
            BorderBrush = Brush("EdgeBrush"),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 0, 0, 14),
            Margin = new Thickness(0, 0, 0, 18),
            Child = grid
        };
        return container;
    }

    public static Border CreateCard(UIElement child, Thickness? margin = null, Brush? borderBrush = null, Brush? background = null, bool tacticalCorners = false)
    {
        if (!tacticalCorners)
        {
            return new Border
            {
                Style = StyleOf("TerminalCardStyle"),
                BorderBrush = borderBrush ?? Brush("EdgeBrush"),
                Background = background ?? Brush("SurfaceBrush"),
                Margin = margin ?? new Thickness(0, 0, 0, 14),
                Child = child
            };
        }

        var cornerBrush = new SolidColorBrush(SuiteThemes.Parse(SuiteThemes.Current.EdgeStrong));
        var grid = new Grid();
        var inner = new Border { Padding = new Thickness(22), Child = child };
        grid.Children.Add(inner);

        // Micro-cantoneiras táticas Omarchy (5x5px nos 4 cantos)
        static UIElement Corner(HorizontalAlignment h, VerticalAlignment v, Thickness bt, Brush b) => new Border
        {
            Width = 6,
            Height = 6,
            HorizontalAlignment = h,
            VerticalAlignment = v,
            BorderThickness = bt,
            BorderBrush = b,
            IsHitTestVisible = false,
            SnapsToDevicePixels = true
        };

        grid.Children.Add(Corner(HorizontalAlignment.Left, VerticalAlignment.Top, new Thickness(1, 1, 0, 0), cornerBrush));
        grid.Children.Add(Corner(HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 1, 1, 0), cornerBrush));
        grid.Children.Add(Corner(HorizontalAlignment.Left, VerticalAlignment.Bottom, new Thickness(1, 0, 0, 1), cornerBrush));
        grid.Children.Add(Corner(HorizontalAlignment.Right, VerticalAlignment.Bottom, new Thickness(0, 0, 1, 1), cornerBrush));

        var card = new Border
        {
            Background = background ?? Brush("SurfaceBrush"),
            BorderBrush = borderBrush ?? Brush("EdgeBrush"),
            BorderThickness = new Thickness(1),
            Margin = margin ?? new Thickness(0, 0, 0, 14),
            SnapsToDevicePixels = true,
            Child = grid
        };

        card.MouseEnter += (_, _) =>
        {
            var anim = new System.Windows.Media.Animation.ColorAnimation(
                SuiteThemes.Parse(SuiteThemes.Current.Accent), TimeSpan.FromMilliseconds(160));
            cornerBrush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
        };
        card.MouseLeave += (_, _) =>
        {
            var anim = new System.Windows.Media.Animation.ColorAnimation(
                SuiteThemes.Parse(SuiteThemes.Current.EdgeStrong), TimeSpan.FromMilliseconds(220));
            cornerBrush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
        };
        return card;
    }

    public static Border CreateKbdChip(string keyText)
    {
        return new Border
        {
            Style = StyleOf("KbdChipStyle"),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = keyText,
                FontSize = 10.5,
                Foreground = Brush("SecondaryBrush")
            }
        };
    }

    public static Border CreateBadge(string text, string fgKey = "AccentBrush", string bgKey = "AccentSurfaceBrush", string borderKey = "AccentDimBrush")
    {
        return new Border
        {
            Background = Brush(bgKey),
            BorderBrush = Brush(borderKey),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 3, 8, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = text.ToLowerInvariant(),
                Foreground = Brush(fgKey),
                FontSize = 11,
                FontWeight = FontWeights.SemiBold
            }
        };
    }

    public static Border CreateStatCell(string label, string value, string? sub = null, string valueColorKey = "TextBrush")
    {
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        sp.Children.Add(new TextBlock
        {
            Text = label.ToLowerInvariant(),
            Style = StyleOf("EyebrowStyle"),
            HorizontalAlignment = HorizontalAlignment.Center
        });
        sp.Children.Add(new TextBlock
        {
            Text = value,
            FontFamily = (FontFamily)Application.Current.FindResource("DisplayFont"),
            FontSize = 36,
            Foreground = Brush(valueColorKey),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 5, 0, 0)
        });
        if (!string.IsNullOrWhiteSpace(sub))
        {
            sp.Children.Add(new TextBlock
            {
                Text = sub,
                Style = StyleOf("EyebrowStyle"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 3, 0, 0)
            });
        }
        return new Border
        {
            Background = Brush("BgBrush"),
            BorderBrush = Brush("EdgeBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18, 16, 18, 16),
            Child = sp
        };
    }

    public static Button CreateButton(string label, Action onClick, string styleKey = "TerminalButtonStyle")
    {
        var btn = new Button
        {
            Content = label.ToLowerInvariant(),
            Style = StyleOf(styleKey)
        };
        btn.Click += (_, _) => onClick();
        return btn;
    }

    public static Grid CreateUniformRow(params UIElement[] items)
    {
        var g = new Grid();
        for (var i = 0; i < items.Length; i++)
        {
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (i > 0 && items[i] is FrameworkElement fe)
                fe.Margin = new Thickness(10, fe.Margin.Top, fe.Margin.Right, fe.Margin.Bottom);
            Grid.SetColumn(items[i], i);
            g.Children.Add(items[i]);
        }
        return g;
    }

    public static StackPanel CreateLabeledField(string label, UIElement input)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        sp.Children.Add(new TextBlock
        {
            Text = $"> {label.ToLowerInvariant()}",
            Style = StyleOf("EyebrowStyle"),
            Margin = new Thickness(0, 0, 0, 5)
        });
        sp.Children.Add(input);
        return sp;
    }
}
