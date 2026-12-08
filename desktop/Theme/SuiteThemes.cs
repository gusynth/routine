using System.Windows;
using System.Windows.Media;

namespace RoutineDesktop.Theme;

public sealed record SuitePalette(
    string Id,
    string DisplayName,
    string BgDeep,
    string Bg,
    string Surface,
    string Surface2,
    string Edge,
    string EdgeStrong,
    string Text,
    string Secondary,
    string Meta,
    string Accent,
    string AccentSurface,
    string AccentDim,
    string AccentInk,
    string Warn,
    string WarnSurface,
    string Danger,
    string DangerSurface,
    string FieldDim,
    string FieldMid,
    string FieldLit,
    string FieldHover,
    string FieldCrest
);

/// <summary>
/// Motor de temas ao vivo da suíte (Phosphor padrão do Routine + presets irmãos).
/// Configurável na tela de Ajustes para experimentação ao vivo.
/// </summary>
public static class SuiteThemes
{
    public static readonly IReadOnlyList<SuitePalette> All =
    [
        new SuitePalette(
            Id: "phosphor", DisplayName: "phosphor",
            BgDeep: "#080910", Bg: "#0B0C16", Surface: "#101222", Surface2: "#171A30",
            Edge: "#232949", EdgeStrong: "#444E82",
            Text: "#E6FAFF", Secondary: "#B8D6EA", Meta: "#93B4CC",
            Accent: "#82FB9C", AccentSurface: "#0E2819", AccentDim: "#1D5E36", AccentInk: "#080910",
            Warn: "#F6D365", WarnSurface: "#27200D",
            Danger: "#FF5C77", DangerSurface: "#2E0E17",
            FieldDim: "#153826", FieldMid: "#2E8A57", FieldLit: "#82FB9C", FieldHover: "#B2FDCB", FieldCrest: "#E2FFE9"
        ),
        new SuitePalette(
            Id: "nocturne", DisplayName: "nocturne",
            BgDeep: "#000000", Bg: "#040404", Surface: "#090909", Surface2: "#121212",
            Edge: "#242424", EdgeStrong: "#525252",
            Text: "#F2F2F2", Secondary: "#C2C2C2", Meta: "#9A9A9A",
            Accent: "#34D374", AccentSurface: "#081F12", AccentDim: "#14532D", AccentInk: "#000000",
            Warn: "#E5B95C", WarnSurface: "#221A08",
            Danger: "#DC2626", DangerSurface: "#2A0404",
            FieldDim: "#0D2B1A", FieldMid: "#1B5E36", FieldLit: "#34D374", FieldHover: "#6EE7A0", FieldCrest: "#C7F9DC"
        ),
        new SuitePalette(
            Id: "tokyo-night", DisplayName: "tokyo night",
            BgDeep: "#13141C", Bg: "#1A1B26", Surface: "#1F2230", Surface2: "#24283B",
            Edge: "#2E344D", EdgeStrong: "#4C557A",
            Text: "#D0DAFF", Secondary: "#B5BFE6", Meta: "#97A3CE",
            Accent: "#9ECE6A", AccentSurface: "#1C261B", AccentDim: "#39482E", AccentInk: "#0C0E10",
            Warn: "#E0AF68", WarnSurface: "#2A2215",
            Danger: "#F7768E", DangerSurface: "#2E151B",
            FieldDim: "#39482E", FieldMid: "#678549", FieldLit: "#9ECE6A", FieldHover: "#BBDD97", FieldCrest: "#DAECC6"
        ),
        new SuitePalette(
            Id: "matte-black", DisplayName: "matte black",
            BgDeep: "#0A0A0A", Bg: "#121212", Surface: "#171717", Surface2: "#212121",
            Edge: "#2E2E2E", EdgeStrong: "#545454",
            Text: "#F0F0F0", Secondary: "#C4C4C4", Meta: "#9E9E9E",
            Accent: "#E68E0D", AccentSurface: "#261905", AccentDim: "#5C3A08", AccentInk: "#0A0A0A",
            Warn: "#F2C94C", WarnSurface: "#262009",
            Danger: "#E5484D", DangerSurface: "#2B0D0F",
            FieldDim: "#382406", FieldMid: "#8A5608", FieldLit: "#E68E0D", FieldHover: "#F5B349", FieldCrest: "#FCE0A8"
        ),
        new SuitePalette(
            Id: "osaka-jade", DisplayName: "osaka jade",
            BgDeep: "#0B1411", Bg: "#111C18", Surface: "#16241F", Surface2: "#1D2F29",
            Edge: "#274138", EdgeStrong: "#466E60",
            Text: "#E2F7EE", Secondary: "#B2D9C9", Meta: "#8BB8A6",
            Accent: "#50C878", AccentSurface: "#0D291A", AccentDim: "#1E5C38", AccentInk: "#0B1411",
            Warn: "#E5C07B", WarnSurface: "#261F10",
            Danger: "#E06C75", DangerSurface: "#2A1215",
            FieldDim: "#153624", FieldMid: "#2B7A4B", FieldLit: "#50C878", FieldHover: "#86E0A4", FieldCrest: "#D1F7DE"
        ),
        new SuitePalette(
            Id: "gruvbox", DisplayName: "gruvbox",
            BgDeep: "#1D2021", Bg: "#282828", Surface: "#2E2C2B", Surface2: "#3C3836",
            Edge: "#44403E", EdgeStrong: "#72675E",
            Text: "#F2E5BC", Secondary: "#D5C4A1", Meta: "#B5A48B",
            Accent: "#B8BB26", AccentSurface: "#292B14", AccentDim: "#575B1A", AccentInk: "#1D2021",
            Warn: "#FABD2F", WarnSurface: "#30240C",
            Danger: "#FB4934", DangerSurface: "#33120E",
            FieldDim: "#3B3E16", FieldMid: "#7A7E1E", FieldLit: "#B8BB26", FieldHover: "#D5D862", FieldCrest: "#EFF0AD"
        ),
        new SuitePalette(
            Id: "vantablack", DisplayName: "vantablack",
            BgDeep: "#000000", Bg: "#000000", Surface: "#060606", Surface2: "#111111",
            Edge: "#242424", EdgeStrong: "#4E4E4E",
            Text: "#F5F5F5", Secondary: "#C0C0C0", Meta: "#969696",
            Accent: "#D4D4D4", AccentSurface: "#141414", AccentDim: "#3A3A3A", AccentInk: "#000000",
            Warn: "#E5B95C", WarnSurface: "#1F1807",
            Danger: "#DC2626", DangerSurface: "#260404",
            FieldDim: "#1E1E1E", FieldMid: "#4C4C4C", FieldLit: "#8D8D8D", FieldHover: "#C2C2C2", FieldCrest: "#F2F2F2"
        )
    ];

    public static SuitePalette Current { get; private set; } = All[0];
    public static event Action<SuitePalette>? ThemeChanged;

    public static SuitePalette GetById(string? id) =>
        All.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase)) ?? All[0];

    public static SuitePalette CycleNext()
    {
        var idx = 0;
        for (var i = 0; i < All.Count; i++)
        {
            if (All[i].Id == Current.Id) { idx = i; break; }
        }
        var next = All[(idx + 1) % All.Count];
        Apply(next.Id);
        return next;
    }

    public static void Apply(string? themeId)
    {
        var p = GetById(themeId);
        Current = p;
        var res = Application.Current?.Resources;
        if (res is null) return;

        SetColorAndBrush(res, "BgDeep", p.BgDeep);
        SetColorAndBrush(res, "Bg", p.Bg);
        SetColorAndBrush(res, "Surface", p.Surface);
        SetColorAndBrush(res, "SurfaceElevated", p.Surface2);
        SetColorAndBrush(res, "Hover", p.Surface2);
        SetColorAndBrush(res, "Edge", p.Edge);
        SetColorAndBrush(res, "EdgeStrong", p.EdgeStrong);
        SetColorAndBrush(res, "Text", p.Text);
        SetColorAndBrush(res, "Secondary", p.Secondary);
        SetColorAndBrush(res, "Meta", p.Meta);
        SetColorAndBrush(res, "Accent", p.Accent);
        SetColorAndBrush(res, "AccentSurface", p.AccentSurface);
        SetColorAndBrush(res, "AccentDim", p.AccentDim);
        SetColorAndBrush(res, "AccentInk", p.AccentInk);
        SetColorAndBrush(res, "Warn", p.Warn);
        SetColorAndBrush(res, "WarnSurface", p.WarnSurface);
        SetColorAndBrush(res, "Danger", p.Danger);
        SetColorAndBrush(res, "DangerSurface", p.DangerSurface);

        ThemeChanged?.Invoke(p);
    }

    public static Color Parse(string hex) => (Color)ColorConverter.ConvertFromString(hex)!;

    private static void SetColorAndBrush(ResourceDictionary res, string prefix, string hex)
    {
        var c = Parse(hex);
        var b = new SolidColorBrush(c);
        b.Freeze();
        res[$"{prefix}Color"] = c;
        res[$"{prefix}Brush"] = b;
    }
}
