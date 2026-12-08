using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace RoutineDesktop.Controls;

/// <summary>
/// Pílula limpa de "treino pausado" exibida no canto inferior esquerdo APENAS
/// quando o usuário sai no meio de uma sessão ativa. Oculta quando ociosa.
/// </summary>
public sealed class MiniHudWidget : Border
{
    private readonly TextBlock _titleText;
    private readonly TextBlock _subText;
    private readonly Rectangle _progressLine;
    private Action? _onResume;
    private Action? _onDiscard;

    public MiniHudWidget()
    {
        Height = 46;
        MinWidth = 264;
        MaxWidth = 360;
        SnapsToDevicePixels = true;
        BorderThickness = new Thickness(1);
        SetResourceReference(BackgroundProperty, "SurfaceBrush");
        SetResourceReference(BorderBrushProperty, "AccentBrush");

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(2) });

        var content = new Grid { Margin = new Thickness(10, 0, 8, 0) };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Indicador quadrado estático (sem barrinhas de player de áudio)
        var badge = new Rectangle
        {
            Width = 8,
            Height = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 10, 0)
        };
        badge.SetResourceReference(Shape.FillProperty, "WarnBrush");
        Grid.SetColumn(badge, 0);
        content.Children.Add(badge);

        var info = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand
        };
        _titleText = new TextBlock
        {
            Text = "treino pausado",
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _titleText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        _subText = new TextBlock
        {
            Text = "clique para retomar",
            FontSize = 10.5,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _subText.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryBrush");
        info.Children.Add(_titleText);
        info.Children.Add(_subText);
        info.MouseLeftButtonUp += (_, _) => _onResume?.Invoke();
        Grid.SetColumn(info, 1);
        content.Children.Add(info);

        var resumeBtn = UiFactory.CreateButton("retomar →", () => _onResume?.Invoke(), "PrimaryButtonStyle");
        resumeBtn.Padding = new Thickness(10, 4, 10, 4);
        resumeBtn.FontSize = 11;
        resumeBtn.Margin = new Thickness(10, 0, 4, 0);
        resumeBtn.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(resumeBtn, 2);
        content.Children.Add(resumeBtn);

        var discardBtn = UiFactory.CreateButton("×", () => _onDiscard?.Invoke());
        discardBtn.Padding = new Thickness(7, 4, 7, 4);
        discardBtn.FontSize = 11;
        discardBtn.VerticalAlignment = VerticalAlignment.Center;
        discardBtn.ToolTip = "descartar treino pausado";
        Grid.SetColumn(discardBtn, 3);
        content.Children.Add(discardBtn);

        Grid.SetRow(content, 0);
        root.Children.Add(content);

        var track = new Grid();
        track.SetResourceReference(Panel.BackgroundProperty, "EdgeBrush");
        _progressLine = new Rectangle { HorizontalAlignment = HorizontalAlignment.Left, Width = 0 };
        _progressLine.SetResourceReference(Shape.FillProperty, "AccentBrush");
        track.Children.Add(_progressLine);
        Grid.SetRow(track, 1);
        root.Children.Add(track);

        Child = root;
    }

    public void UpdatePausedSession(
        string workoutName,
        string progressSubtitle,
        double progressFraction,
        Action onResume,
        Action onDiscard)
    {
        _titleText.Text = $"pausado · {workoutName.ToLowerInvariant()}";
        _subText.Text = progressSubtitle.ToLowerInvariant();
        _onResume = onResume;
        _onDiscard = onDiscard;

        var width = ActualWidth > 0 ? ActualWidth : MinWidth;
        _progressLine.Width = Math.Clamp(progressFraction, 0, 1) * width;
    }
}
