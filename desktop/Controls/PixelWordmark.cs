using System.Windows;
using System.Windows.Media;
using RoutineDesktop.Theme;

namespace RoutineDesktop.Controls;

/// <summary>
/// Wordmark pixelada "ROUTINE" com rampa vertical de 5 faixas (estilo OMARCHY):
/// FieldCrest (topo) → FieldHover → FieldLit → FieldMid → FieldDim (base).
/// </summary>
public sealed class PixelWordmark : FrameworkElement
{
    // Matriz 5 linhas × 41 colunas para "ROUTINE"
    private static readonly string[] Rows =
    [
        "111100111100100010111110111010001011111",
        "100010100010100010001000010011001010000",
        "111100100010100010001000010010101011110",
        "100100100010100010001000010010011010000",
        "100010011100011100001000111010001011111"
    ];

    private readonly double _pixelSize;

    public PixelWordmark(double pixelSize = 5.0)
    {
        _pixelSize = pixelSize;
        Width = Rows[0].Length * pixelSize;
        Height = Rows.Length * pixelSize;
        SnapsToDevicePixels = true;
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);

        Loaded += (_, _) => SuiteThemes.ThemeChanged += OnThemeChanged;
        Unloaded += (_, _) => SuiteThemes.ThemeChanged -= OnThemeChanged;
    }

    private void OnThemeChanged(SuitePalette _) => InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        var p = SuiteThemes.Current;
        var bandColors = new[]
        {
            SuiteThemes.Parse(p.FieldCrest),
            SuiteThemes.Parse(p.FieldHover),
            SuiteThemes.Parse(p.FieldLit),
            SuiteThemes.Parse(p.FieldMid),
            SuiteThemes.Parse(p.FieldDim)
        };

        for (var r = 0; r < Rows.Length; r++)
        {
            var brush = new SolidColorBrush(bandColors[r]);
            brush.Freeze();
            var line = Rows[r];
            for (var c = 0; c < line.Length; c++)
            {
                if (line[c] == '1')
                {
                    dc.DrawRectangle(brush, null, new Rect(c * _pixelSize, r * _pixelSize, _pixelSize, _pixelSize));
                }
            }
        }
    }
}
