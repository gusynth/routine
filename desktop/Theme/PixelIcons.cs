using System.Windows;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace RoutineDesktop.Theme;

/// <summary>
/// Biblioteca de ícones 8-bit em grade 12x12 (RenderOptions.EdgeMode = Aliased),
/// alinhada à linguagem visual de PixelIcons do Krono.
/// Quando fill é omitido, herda automaticamente o Foreground do controle pai.
/// </summary>
public static class PixelIcons
{
    private static readonly Dictionary<string, string> Paths = new(StringComparer.OrdinalIgnoreCase)
    {
        ["overview"] = "M1,5 L6,1 L11,5 L10,5 L10,11 L7,11 L7,7 L5,7 L5,11 L2,11 L2,5 Z",
        ["workouts"] = "M1,4 H3 V8 H1 Z M3,5 H9 V7 H3 Z M9,4 H11 V8 H9 Z M0,5 H1 V7 H0 Z M11,5 H12 V7 H11 Z",
        ["diary"]    = "M2,1 H10 V11 H2 Z M4,3 H8 V4 H4 Z M4,6 H8 V7 H4 Z M4,9 H7 V10 H4 Z",
        ["history"]  = "M1,10 H11 V11 H1 Z M2,7 H4 V10 H2 Z M5,4 H7 V10 H5 Z M8,2 H10 V10 H8 Z",
        ["report"]   = "M1,10 H11 V11 H1 Z M2,6 H4 V9 H2 Z M5,4 H7 V9 H5 Z M8,1 H10 V9 H8 Z",
        ["mobile"]   = "M3,1 H9 V11 H3 Z M4,2 H8 V8 H4 Z M5,9 H7 V10 H5 Z",
        ["settings"] = "M5,1 H7 V3 H9 V5 H11 V7 H9 V9 H7 V11 H5 V9 H3 V7 H1 V5 H3 V3 H5 Z M5,5 H7 V7 H5 Z",
        ["play"]     = "M3,2 L10,6 L3,10 Z",
        ["pause"]    = "M2,2 H5 V10 H2 Z M7,2 H10 V10 H7 Z",
        ["check"]    = "M1,6 L4,9 L11,2 L10,1 L4,7 L2,5 Z",
        ["plus"]     = "M5,2 H7 V5 H10 V7 H7 V10 H5 V7 H2 V5 H5 Z",
        ["trash"]    = "M3,2 H9 V3 H10 V4 H2 V3 H3 Z M3,4 H9 V11 H3 Z M5,5 V9 M7,5 V9",
        ["edit"]     = "M8,1 L11,4 L4,11 H1 V8 Z",
        ["search"]   = "M2,2 H7 V7 H2 Z M7,7 L11,11 L10,11 L6,7 Z",
        ["qr"]       = "M1,1 H5 V5 H1 Z M2,2 H4 V4 H2 Z M7,1 H11 V5 H7 Z M8,2 H10 V4 H8 Z M1,7 H5 V11 H1 Z M2,8 H4 V10 H2 Z M7,7 H9 V9 H7 Z M9,9 H11 V11 H9 Z",
        ["terminal"] = "M1,2 L5,6 L1,10 L2,10 L6,6 L2,2 Z M6,9 H11 V10 H6 Z",
        ["flame"]    = "M6,1 L8,4 L9,7 L8,10 L6,11 L4,10 L3,7 L4,4 Z",
        ["refresh"]  = "M2,3 H9 V5 H10 V2 H2 Z M10,9 H3 V7 H2 V10 H10 Z",
        ["undo"]     = "M4,2 H5 V3 H4 Z M3,3 H4 V4 H3 Z M2,4 H9 V5 H2 Z M3,5 H4 V6 H3 Z M4,6 H5 V7 H4 Z M9,5 H10 V9 H9 Z M4,9 H9 V10 H4 Z",
        ["profile"]  = "M4,1 H8 V5 H4 Z M2,6 H10 V11 H2 Z"
    };

    private static readonly Dictionary<string, Geometry> GeometryCache = new(StringComparer.OrdinalIgnoreCase);

    public static FrameworkElement Create(string name, double size = 14, Brush? fill = null)
    {
        var key = Paths.ContainsKey(name) ? name : "terminal";
        if (!GeometryCache.TryGetValue(key, out var geo))
        {
            geo = Geometry.Parse(Paths[key]).GetAsFrozen() as Geometry ?? Geometry.Parse(Paths[key]);
            GeometryCache[key] = geo;
        }
        var path = new Path
        {
            Data = geo,
            Stretch = Stretch.Uniform,
            Width = size,
            Height = size,
            SnapsToDevicePixels = true
        };
        if (fill is not null)
        {
            path.Fill = fill;
        }
        else
        {
            path.SetBinding(Shape.FillProperty, new Binding
            {
                Path = new PropertyPath(TextElement.ForegroundProperty),
                RelativeSource = RelativeSource.Self
            });
        }
        RenderOptions.SetEdgeMode(path, EdgeMode.Aliased);
        return path;
    }
}
