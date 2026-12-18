using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using RoutineDesktop.Controls;
using RoutineDesktop.Services;

namespace RoutineDesktop.Views;

/// <summary>
/// Aba unificada de Perfil:
/// - Sub-aba 1: Resumo & Selos (16 monstrinhos 32-bit com silhueta misteriosa + Escudo de Constância)
/// - Sub-aba 2: Evolução (ritmo do ciclo, peso, recordes PR, histórico em acordeão paginado)
/// </summary>
public sealed class ProfileView : UserControl
{
    private static readonly Dictionary<string, BitmapImage> SpriteCache = [];

    private readonly RoutineApiClient _api;
    private readonly Action<string> _navigate;
    private readonly Action<UIElement> _showModal;
    private readonly Action _closeModal;
    private readonly Action<string>? _onSubTabChanged;
    private readonly Dictionary<string, Button> _subTabButtons = [];
    private ContentControl? _subTabHost;
    private string _subTab;

    private static readonly Dictionary<string, int> SubTabOrder = new()
    {
        ["summary"] = 0,
        ["evolution"] = 1
    };

    public ProfileView(
        RoutineApiClient api,
        Action<string> navigate,
        Action<UIElement> showModal,
        Action closeModal,
        string initialSubTab = "summary",
        Action<string>? onSubTabChanged = null)
    {
        _api = api;
        _navigate = navigate;
        _showModal = showModal;
        _closeModal = closeModal;
        _subTab = initialSubTab == "evolution" ? "evolution" : "summary";
        _onSubTabChanged = onSubTabChanged;
        Render();
    }

    private void SwitchSubTab(string next)
    {
        if (_subTab == next) return;
        var prevIdx = SubTabOrder.GetValueOrDefault(_subTab, 0);
        var nextIdx = SubTabOrder.GetValueOrDefault(next, 0);
        var direction = Math.Sign(nextIdx - prevIdx);
        _subTab = next;
        _onSubTabChanged?.Invoke(next);

        if (_subTabHost is null)
        {
            Render();
            return;
        }

        foreach (var (key, btn) in _subTabButtons)
            btn.Style = UiFactory.StyleOf(_subTab == key ? "PrimaryButtonStyle" : "TerminalButtonStyle");

        var nextContent = BuildSubTabContent();
        MotionKit.TransitionSubTab(
            _subTabHost,
            nextContent,
            _api.Preferences.ReducedMotion,
            direction);
    }

    private void Render()
    {
        var scroller = UiFactory.CreateCenteredPage(out var root);
        var state = _api.State;
        var (_, milestones, quarterly, volume, hydration) = TrainingEngine.EvaluateBadges(state);

        var unlockedTotal = milestones.Count(b => b.Unlocked) + quarterly.Count(b => b.Unlocked) + volume.Count(b => b.Unlocked) + hydration.Count(b => b.Unlocked);
        var allTotal = milestones.Count + quarterly.Count + volume.Count + hydration.Count;

        var editBtn = UiFactory.CreateButton("editar nos ajustes ↗", () => _navigate("settings"));
        root.Children.Add(UiFactory.CreatePageHeader(
            "02", "profile", "perfil",
            $"{unlockedTotal} de {allTotal} monstrinhos 32-bit desbloqueados",
            editBtn));

        // Barra segmentada de sub-abas dentro de Perfil
        _subTabButtons.Clear();
        var subTabBar = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        subTabBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        subTabBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        subTabBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var tabDefs = new (string Key, string Label, int Col)[]
        {
            ("summary", "resumo & selos", 0),
            ("evolution", "evolução", 2)
        };
        foreach (var (key, label, col) in tabDefs)
        {
            var isSel = _subTab == key;
            var b = UiFactory.CreateButton(label, () => SwitchSubTab(key), isSel ? "PrimaryButtonStyle" : "TerminalButtonStyle");
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.Padding = new Thickness(12, 8, 12, 8);
            Grid.SetColumn(b, col);
            subTabBar.Children.Add(b);
            _subTabButtons[key] = b;
        }
        root.Children.Add(subTabBar);

        _subTabHost = new ContentControl { Content = BuildSubTabContent() };
        root.Children.Add(_subTabHost);

        Content = scroller;
    }

    private UIElement BuildSubTabContent()
    {
        if (_subTab == "evolution")
            return new EvolutionView(_api, _showModal, _closeModal, embedded: true);

        var state = _api.State;
        var (streakInfo, milestones, quarterly, volume, hydration) = TrainingEngine.EvaluateBadges(state);
        var host = new StackPanel();

        // Sub-aba 1: Resumo & Selos (16 Monstrinhos 32-bit)
        var statsCard = UiFactory.CreateCard(UiFactory.CreateUniformRow(
            UiFactory.CreateStatCell("peso atual", state.Profile.WeightKnown == false ? "—" : $"{state.Profile.Weight:0.#} kg"),
            UiFactory.CreateStatCell("altura", TrainingEngine.FormatHeightBr(state.Profile.Height)),
            UiFactory.CreateStatCell("sequência atual", $"{streakInfo.ActiveStreak}d", valueColorKey: "AccentBrush"),
            UiFactory.CreateStatCell("melhor sequência", $"{streakInfo.BestStreak}d")));
        host.Children.Add(statsCard);

        var shieldSp = new StackPanel();
        shieldSp.Children.Add(new TextBlock { Text = "> escudo de constância automático", Style = UiFactory.StyleOf("EyebrowStyle"), Margin = new Thickness(0, 0, 0, 6) });
        shieldSp.Children.Add(new TextBlock
        {
            Text = "a cada 5 dias seguidos de treino você ganha 1 escudo (máximo 2). se precisar faltar por descanso, doença ou imprevisto, o escudo protege sua sequência automaticamente.",
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            Margin = new Thickness(0, 0, 0, 12)
        });

        var slotGrid = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        for (var i = 0; i < 2; i++)
        {
            slotGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var armed = i < streakInfo.AvailableShields;
            var slot = new Border
            {
                Margin = new Thickness(i == 0 ? 0 : 8, 0, 0, 0),
                Padding = new Thickness(12, 9, 12, 9),
                Background = armed ? UiFactory.Brush("WarnSurfaceBrush") : UiFactory.Brush("BgDeepBrush"),
                BorderBrush = armed ? UiFactory.Brush("WarnBrush") : UiFactory.Brush("EdgeStrongBrush"),
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = armed ? "◈ escudo armado" : "◇ slot vazio",
                    Foreground = armed ? UiFactory.Brush("WarnBrush") : UiFactory.Brush("SecondaryBrush"),
                    FontWeight = FontWeights.Bold,
                    HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            Grid.SetColumn(slot, i);
            slotGrid.Children.Add(slot);
        }
        shieldSp.Children.Add(slotGrid);
        shieldSp.Children.Add(new TextBlock
        {
            Text = streakInfo.AvailableShields >= 2
                ? "limite máximo de escudos atingido (2/2)."
                : $"faltam {streakInfo.DaysToNextShield} dia(s) para o próximo escudo.",
            Style = UiFactory.StyleOf("EyebrowStyle"),
            Foreground = UiFactory.Brush("AccentBrush")
        });
        host.Children.Add(UiFactory.CreateCard(shieldSp, tacticalCorners: true));

        host.Children.Add(BuildBadgeSection("selos trimestrais", "criaturas das 4 estações · 24+ treinos no trimestre", quarterly));
        host.Children.Add(BuildBadgeSection("marcos de constância", "linha evolutiva de disciplina (incluindo dias protegidos)", milestones));
        host.Children.Add(BuildBadgeSection("volume & ciclos", "sessões concluídas e metas de ciclo fechadas", volume));
        host.Children.Add(BuildBadgeSection("hidratação", "monstrinhos aquáticos · desbloqueados ao bater sua meta diária de água", hydration));

        return host;
    }

    private static Border BuildBadgeSection(string title, string subtitle, List<TrainingEngine.BadgeInfo> items)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = $"> {title}", Style = UiFactory.StyleOf("SectionTitleStyle"), FontSize = 22, Margin = new Thickness(0, 0, 0, 4) });
        sp.Children.Add(new TextBlock { Text = subtitle, Style = UiFactory.StyleOf("SecondaryTextStyle"), Margin = new Thickness(0, 0, 0, 12) });

        var grid = new WrapPanel();
        foreach (var b in items)
            grid.Children.Add(BuildBadgeCard(b));
        sp.Children.Add(grid);

        return UiFactory.CreateCard(sp);
    }

    private static BitmapImage? LoadBadgeSprite(string spriteId, bool unlocked)
    {
        var key = unlocked ? spriteId : $"{spriteId}-locked";
        if (SpriteCache.TryGetValue(key, out var cached)) return cached;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri($"pack://application:,,,/Assets/Badges/{key}.png", UriKind.Absolute);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            SpriteCache[key] = bmp;
            return bmp;
        }
        catch
        {
            return null;
        }
    }

    private static Border BuildBadgeCard(TrainingEngine.BadgeInfo b)
    {
        var borderColor = b.Unlocked
            ? (b.Gold ? UiFactory.Brush("WarnBrush") : UiFactory.Brush("AccentBrush"))
            : UiFactory.Brush("EdgeBrush");
        var bg = b.Unlocked
            ? (b.Gold ? UiFactory.Brush("WarnSurfaceBrush") : UiFactory.Brush("AccentSurfaceBrush"))
            : UiFactory.Brush("BgDeepBrush");
        var iconFg = b.Unlocked
            ? (b.Gold ? UiFactory.Brush("WarnBrush") : UiFactory.Brush("AccentBrush"))
            : UiFactory.Brush("SecondaryBrush");

        var row = new Grid { Width = 320 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var sprite = LoadBadgeSprite(b.Icon, b.Unlocked);
        var img = new Image
        {
            Source = sprite,
            Width = 48,
            Height = 48,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);

        var icoBox = new Border
        {
            Width = 56,
            Height = 56,
            Background = UiFactory.Brush("BgBrush"),
            BorderBrush = b.Unlocked ? iconFg : UiFactory.Brush("EdgeStrongBrush"),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 12, 0),
            Opacity = b.Unlocked ? 1.0 : 0.85,
            Child = img
        };
        row.Children.Add(icoBox);

        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(new TextBlock
        {
            Text = b.Title,
            FontWeight = FontWeights.Bold,
            Foreground = UiFactory.Brush("TextBrush"),
            FontSize = 12
        });
        var status = new TextBlock
        {
            Text = b.Unlocked ? "✓ obtido" : $"{b.Current}/{b.Target}",
            Foreground = b.Unlocked ? iconFg : UiFactory.Brush("SecondaryBrush"),
            FontWeight = FontWeights.Bold,
            FontSize = 11
        };
        Grid.SetColumn(status, 1);
        head.Children.Add(status);
        body.Children.Add(head);

        body.Children.Add(new TextBlock
        {
            Text = b.Unlocked ? b.Description : $"??? · {b.Description}",
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 3, 0, 6)
        });

        var pct = b.Target > 0 ? Math.Clamp((double)b.Current / b.Target, 0, 1) : 0;
        var barWrap = new Grid { Height = 5 };
        barWrap.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, pct), GridUnitType.Star) });
        barWrap.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, 1 - pct), GridUnitType.Star) });
        barWrap.Children.Add(new Border { Background = b.Unlocked ? iconFg : UiFactory.Brush("AccentDimBrush") });
        var rest = new Border { Background = UiFactory.Brush("SurfaceBrush") };
        Grid.SetColumn(rest, 1);
        barWrap.Children.Add(rest);
        body.Children.Add(barWrap);

        Grid.SetColumn(body, 1);
        row.Children.Add(body);

        return new Border
        {
            Background = bg,
            BorderBrush = borderColor,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(11),
            Margin = new Thickness(0, 0, 10, 10),
            SnapsToDevicePixels = true,
            Child = row
        };
    }
}
