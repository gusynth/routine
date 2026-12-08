using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using RoutineDesktop.Theme;

namespace RoutineDesktop.Controls;

/// <summary>
/// Campo Vivo de Blocos Pixelados 5-tons para o Hero Banner:
/// - Zona central 100% protegida (nem o campo estático nem o hover iluminam atrás do texto).
/// - 10 presets distintos (treinos 01..10) combinando geometria pixelada única e leve matiz na rampa.
/// - Respeita ReducedMotion e tema ativo.
/// </summary>
public sealed class PixelBannerCanvas : FrameworkElement
{
    private readonly record struct PresetSpec(string Label, string TintHex, double TintBlend);

    private static readonly PresetSpec[] Presets =
    [
        new("matriz",    "#82FB9C", 0.00), // 01 — 100% cor pura do tema ativo
        new("cascata",   "#4FE8FF", 0.30), // 02 — chuva vertical · toque ciano-gelo
        new("chevron",   "#F7C65E", 0.32), // 03 — diagonais cinéticas · toque âmbar
        new("radar",     "#A78BFA", 0.32), // 04 — anéis concêntricos · toque violeta
        new("ondas",     "#34F5B2", 0.28), // 05 — ondas senoidais · toque esmeralda
        new("colmeia",   "#FB7185", 0.30), // 06 — grade isométrica · toque coral
        new("sonar",     "#60A5FA", 0.30), // 07 — feixes radiais · toque azul-sonar
        new("cluster",   "#BEF264", 0.28), // 08 — constelação · toque lima
        new("horizonte", "#CBD5E1", 0.30), // 09 — scanlines · toque prata-titânio
        new("vórtice",   "#F472B6", 0.30)  // 10 — espiral · toque magenta-neon
    ];

    private readonly int _presetIndex;
    private readonly int _seed;
    private readonly bool _reducedMotion;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private Point? _pointerPos;
    private double _pointerHeat;

    public static string GetPresetLabel(int index) => Presets[Math.Abs(index) % Presets.Length].Label;

    public PixelBannerCanvas(int workoutIndex, bool reducedMotion)
    {
        _presetIndex = Math.Abs(workoutIndex) % Presets.Length;
        _seed = _presetIndex * 97 + 13;
        _reducedMotion = reducedMotion;
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);

        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(55) // ~18 fps orgânico retro-pixel
        };
        _timer.Tick += (_, _) =>
        {
            if (!_pointerPos.HasValue && _pointerHeat > 0.01)
                _pointerHeat = Math.Max(0, _pointerHeat - 0.09);
            InvalidateVisual();
        };

        Loaded += (_, _) =>
        {
            SuiteThemes.ThemeChanged += OnThemeChanged;
            if (!_reducedMotion) _timer.Start();
        };
        Unloaded += (_, _) =>
        {
            SuiteThemes.ThemeChanged -= OnThemeChanged;
            _timer.Stop();
        };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible && !_reducedMotion) _timer.Start();
            else _timer.Stop();
        };
    }

    public void SetPointerPosition(Point? pos)
    {
        _pointerPos = pos;
        if (pos.HasValue) _pointerHeat = 1.0;
        InvalidateVisual();
    }

    private void OnThemeChanged(SuitePalette _) => InvalidateVisual();

    private static double Hash(int x, int y, int seed)
    {
        unchecked
        {
            var h = (uint)(x * 374761393 + y * 668265263 + seed * 1442695041);
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0xFFFF) / 65535.0;
        }
    }

    private static Color Blend(Color baseCol, Color tintCol, double amount)
    {
        if (amount <= 0.001) return baseCol;
        var a = Math.Clamp(amount, 0.0, 1.0);
        return Color.FromRgb(
            (byte)Math.Clamp(baseCol.R + (tintCol.R - baseCol.R) * a, 0, 255),
            (byte)Math.Clamp(baseCol.G + (tintCol.G - baseCol.G) * a, 0, 255),
            (byte)Math.Clamp(baseCol.B + (tintCol.B - baseCol.B) * a, 0, 255));
    }

    private static SolidColorBrush[] BuildRamp(SuitePalette p, PresetSpec spec)
    {
        var tint = SuiteThemes.Parse(spec.TintHex);
        var rawHexes = new[] { p.FieldDim, p.FieldMid, p.FieldLit, p.FieldHover, p.FieldCrest };
        var blendWeights = new[] { 0.35, 0.70, 1.0, 0.85, 0.45 };
        var ramp = new SolidColorBrush[rawHexes.Length];
        for (var i = 0; i < rawHexes.Length; i++)
        {
            var c = Blend(SuiteThemes.Parse(rawHexes[i]), tint, spec.TintBlend * blendWeights[i]);
            var b = new SolidColorBrush(c);
            b.Freeze();
            ramp[i] = b;
        }
        return ramp;
    }

    private static double ComputePresetDensity(int preset, double nx, double ny, int col, int row, double t)
    {
        var edgeX = Math.Abs(nx - 0.5) * 2.0; // 0 centro -> 1 laterais
        var edgeY = Math.Abs(ny - 0.5) * 2.0; // 0 centro -> 1 topo/base
        var frame = Math.Pow(edgeX, 1.65) * 0.68 + Math.Pow(ny, 2.2) * 0.58;

        return preset switch
        {
            // 01: Matriz orgânica nos cantos e laterais
            0 => frame,

            // 02: Cascata / chuva vertical nas bordas laterais
            1 => Math.Pow(edgeX, 1.45) * 0.78
                 + (0.5 + 0.5 * Math.Sin((row * 0.45) - t * 2.2 + Hash(col, 0, 7) * 6.28)) * 0.28 * edgeX,

            // 03: Diagonais cinéticas (chevron 45°)
            2 => frame * 0.75
                 + (Math.Abs(((col + row) % 6) - 3) < 2 ? 0.32 : -0.10) * Math.Max(edgeX, edgeY),

            // 04: Radar concêntrico em anéis
            3 => frame * 0.65
                 + (0.5 + 0.5 * Math.Sin(double.Hypot((nx - 0.5) * 2.0, (ny - 0.5) * 2.0) * 14.0 - t * 1.8)) * 0.38 * Math.Max(edgeX, edgeY),

            // 05: Ondas senoidais horizontais
            4 => frame * 0.68
                 + (0.5 + 0.5 * Math.Sin(nx * 10.0 + Math.Cos(ny * 6.0) + t * 1.4)) * 0.36 * Math.Max(edgeX, ny),

            // 06: Grade isométrica / colmeia (xadrez diagonal nas margens)
            5 => frame * 0.72
                 + (((col + row) & 1) == 0 ? 0.26 : -0.14) * Math.Max(edgeX, edgeY),

            // 07: Feixes radiais / sonar
            6 => frame * 0.64
                 + (0.5 + 0.5 * Math.Cos(Math.Atan2(ny - 0.5, nx - 0.5) * 8.0 + t * 0.9)) * 0.40 * Math.Max(edgeX, edgeY),

            // 08: Constelação em clusters (blocos agrupados 3×3)
            7 => frame * 0.55 + Hash(col / 3, row / 3, 811) * 0.55 * Math.Max(edgeX, edgeY),

            // 09: Linhas de horizonte / scanlines alternadas
            8 => frame * 0.70 + (row % 2 == 0 ? 0.30 : -0.22) * Math.Max(edgeX, edgeY),

            // 10: Vórtice espiral suave ao redor da moldura
            _ => frame * 0.64
                 + (0.5 + 0.5 * Math.Sin(Math.Atan2(ny - 0.5, nx - 0.5) * 3.0 + double.Hypot(nx - 0.5, ny - 0.5) * 12.0 - t * 1.5)) * 0.40 * Math.Max(edgeX, edgeY)
        };
    }

    protected override void OnRender(DrawingContext dc)
    {
        var w = ActualWidth;
        var h = ActualHeight;
        if (w <= 8 || h <= 8) return;

        var p = SuiteThemes.Current;
        var bgBrush = new SolidColorBrush(SuiteThemes.Parse(p.BgDeep));
        bgBrush.Freeze();
        dc.DrawRectangle(bgBrush, null, new Rect(0, 0, w, h));

        var ramp = BuildRamp(p, Presets[_presetIndex]);

        const double cell = 10.0;
        const double px = 8.0;
        var cols = (int)Math.Ceiling(w / cell);
        var rows = (int)Math.Ceiling(h / cell);
        var t = _reducedMotion ? 1.2 : _clock.Elapsed.TotalSeconds;

        for (var r = 0; r < rows; r++)
        {
            var ny = r / (double)Math.Max(1, rows - 1);
            for (var c = 0; c < cols; c++)
            {
                var nx = c / (double)Math.Max(1, cols - 1);

                // ZONA DE SEGURANÇA CENTRAL: protege 100% da pílula, wordmark ROUTINE, título, subtítulo e botões.
                // Nem o campo estático nem o hover do mouse acendem pixels dentro dessa elipse.
                var dxCenter = (nx - 0.5) / 0.37;
                var dyCenter = (ny - 0.50) / 0.40;
                var centerDist2 = dxCenter * dxCenter + dyCenter * dyCenter;
                if (centerDist2 < 1.0) continue;

                // Transição suave na borda da zona protegida (1.0 -> 1.55)
                var clearance = Math.Clamp((centerDist2 - 1.0) / 0.55, 0.0, 1.0);

                var density = ComputePresetDensity(_presetIndex, nx, ny, c, r, t);
                var threshold = Math.Clamp(density * clearance, 0.0, 0.94);
                var rnd = Hash(c, r, _seed);

                // Onda do cursor reage APENAS na moldura pixelada (respeitando clearance!)
                var pointerBoost = 0.0;
                if (_pointerPos is Point mp && _pointerHeat > 0.01)
                {
                    var cx = c * cell + px * 0.5;
                    var cy = r * cell + px * 0.5;
                    var dist = double.Hypot(cx - mp.X, cy - mp.Y);
                    if (dist < 108)
                    {
                        var norm = 1.0 - dist / 108.0;
                        pointerBoost = norm * norm * _pointerHeat * clearance;
                    }
                }

                if (rnd > threshold && pointerBoost < 0.28) continue;

                // Respiração orgânica por bloco
                var phase = Hash(c + 17, r + 31, _seed) * Math.PI * 2.0;
                var wave = 0.5 + 0.5 * Math.Sin(t * 1.15 + phase + nx * 2.2 - ny * 1.6);

                var energy = Math.Clamp(
                    (threshold * 0.52) + (wave * 0.36) + (pointerBoost * 0.72),
                    0.0, 0.999);

                var idx = Math.Clamp((int)(energy * ramp.Length), 0, ramp.Length - 1);
                dc.DrawRectangle(ramp[idx], null, new Rect(c * cell, r * cell, px, px));
            }
        }
    }
}
