using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using RoutineDesktop.Controls;
using RoutineDesktop.Models;
using RoutineDesktop.Services;

namespace RoutineDesktop.Views;

/// <summary>
/// Aba de Evolução redesenhada (enxuta e sem scroll infinito):
/// 1. Topo 2 colunas: Ritmo do Ciclo + Peso Corporal com mini gráfico 16-bit
/// 2. Recordes (PR) & Progresso por exercício com filtro rápido por treino (gráfico sob clique)
/// 3. Histórico do Ciclo em acordeão de 1 linha por sessão, paginado de 8 em 8.
/// </summary>
public sealed class EvolutionView : UserControl
{
    private readonly RoutineApiClient _api;
    private readonly Action<UIElement> _showModal;
    private readonly Action _closeModal;
    private readonly bool _embedded;

    private string _workoutFilterId = "all";
    private string? _selectedExercise;
    private int _visibleHistoryCount = 8;

    private ContentControl? _prCardsHost;
    private ContentControl? _chartHost;
    private StackPanel? _historyListPanel;
    private Button? _loadMoreBtn;

    public EvolutionView(RoutineApiClient api, Action<UIElement> showModal, Action closeModal, bool embedded = false)
    {
        _api = api;
        _showModal = showModal;
        _closeModal = closeModal;
        _embedded = embedded;
        Render();
    }

    private void Render()
    {
        StackPanel root;
        ScrollViewer? scroller = null;
        if (_embedded)
        {
            root = new StackPanel();
        }
        else
        {
            scroller = UiFactory.CreateCenteredPage(out root);
        }

        var state = _api.State;
        var cycle = _api.GetCurrentCycle();
        var cycleHistory = state.History
            .Where(h => h.CycleId == cycle.Id)
            .OrderByDescending(h => h.Date)
            .ThenByDescending(h => h.Started)
            .ToList();

        var weightBtn = UiFactory.CreateButton("+ registrar peso", OpenWeightModal, "PrimaryButtonStyle");
        if (!_embedded)
        {
            root.Children.Add(UiFactory.CreatePageHeader(
                "04", "history", "evolução",
                $"ciclo: {cycle.Name.ToLowerInvariant()} · {cycleHistory.Count} sessão(ões) registrada(s)",
                weightBtn));
        }
        else
        {
            var bar = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.Children.Add(new TextBlock
            {
                Text = $"ciclo: {cycle.Name.ToLowerInvariant()} · {cycleHistory.Count} sessão(ões)",
                Style = UiFactory.StyleOf("SecondaryTextStyle"),
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetColumn(weightBtn, 1);
            bar.Children.Add(weightBtn);
            root.Children.Add(bar);
        }

        // 1. Topo Compacto (2 colunas): Ritmo do Ciclo | Peso Corporal
        var topGrid = new Grid { Margin = new Thickness(0, 0, 0, 16) };
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var rhythmCard = BuildCycleRhythmCard(cycle, cycleHistory);
        Grid.SetColumn(rhythmCard, 0);
        topGrid.Children.Add(rhythmCard);

        var weightCard = BuildWeightCard(state);
        Grid.SetColumn(weightCard, 2);
        topGrid.Children.Add(weightCard);

        root.Children.Add(topGrid);

        // 2. Recordes (PR) & Progresso por Exercício
        var prSection = new StackPanel();
        var prHead = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        prHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        prHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var prTitleSp = new StackPanel();
        prTitleSp.Children.Add(new TextBlock { Text = "> recordes (pr) & progresso", Style = UiFactory.StyleOf("EyebrowStyle") });
        prTitleSp.Children.Add(new TextBlock
        {
            Text = "clique em um exercício para abrir o gráfico detalhado sem precisar caçar em listas.",
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            FontSize = 11.5,
            Margin = new Thickness(0, 2, 0, 0)
        });
        prHead.Children.Add(prTitleSp);

        var filterWrap = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var filterButtons = new Dictionary<string, Button>();

        void RefreshPrSection()
        {
            foreach (var (fid, btn) in filterButtons)
                btn.Style = UiFactory.StyleOf(fid == _workoutFilterId ? "PrimaryButtonStyle" : "TerminalButtonStyle");
            RebuildPrCardsAndChart(state, cycle);
        }

        var allBtn = UiFactory.CreateButton("todos", () => { _workoutFilterId = "all"; RefreshPrSection(); },
            _workoutFilterId == "all" ? "PrimaryButtonStyle" : "TerminalButtonStyle");
        allBtn.Padding = new Thickness(10, 4, 10, 4);
        allBtn.FontSize = 11;
        allBtn.Margin = new Thickness(0, 0, 6, 4);
        filterButtons["all"] = allBtn;
        filterWrap.Children.Add(allBtn);

        foreach (var w in cycle.Workouts)
        {
            var wid = w.Id;
            var wBtn = UiFactory.CreateButton(w.Name.ToLowerInvariant(), () => { _workoutFilterId = wid; RefreshPrSection(); },
                _workoutFilterId == wid ? "PrimaryButtonStyle" : "TerminalButtonStyle");
            wBtn.Padding = new Thickness(10, 4, 10, 4);
            wBtn.FontSize = 11;
            wBtn.Margin = new Thickness(0, 0, 6, 4);
            filterButtons[wid] = wBtn;
            filterWrap.Children.Add(wBtn);
        }

        Grid.SetColumn(filterWrap, 1);
        prHead.Children.Add(filterWrap);
        prSection.Children.Add(prHead);

        _prCardsHost = new ContentControl();
        _chartHost = new ContentControl { Margin = new Thickness(0, 10, 0, 0) };
        prSection.Children.Add(_prCardsHost);
        prSection.Children.Add(_chartHost);
        root.Children.Add(UiFactory.CreateCard(prSection, tacticalCorners: true));

        RebuildPrCardsAndChart(state, cycle);

        // 3. Histórico do Ciclo em Acordeão Paginado (8 em 8)
        var histSp = new StackPanel();
        var histHead = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        histHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        histHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        histHead.Children.Add(new TextBlock { Text = "> histórico do ciclo (clique para expandir)", Style = UiFactory.StyleOf("EyebrowStyle"), VerticalAlignment = VerticalAlignment.Center });
        histHead.Children.Add(new TextBlock
        {
            Text = $"{cycleHistory.Count} sessões",
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center
        });
        Grid.SetColumn(histHead.Children[1], 1);
        histSp.Children.Add(histHead);

        _historyListPanel = new StackPanel();
        histSp.Children.Add(_historyListPanel);

        _loadMoreBtn = UiFactory.CreateButton("mostrar mais (+8)", () =>
        {
            _visibleHistoryCount += 8;
            PopulateHistoryRows(cycleHistory);
        });
        _loadMoreBtn.HorizontalAlignment = HorizontalAlignment.Center;
        _loadMoreBtn.Margin = new Thickness(0, 10, 0, 0);
        histSp.Children.Add(_loadMoreBtn);

        PopulateHistoryRows(cycleHistory);
        root.Children.Add(UiFactory.CreateCard(histSp));

        Content = _embedded ? root : scroller!;
    }

    private Border BuildCycleRhythmCard(CycleData cycle, List<HistoryEntry> cycleHistory)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "> ritmo do ciclo", Style = UiFactory.StyleOf("EyebrowStyle"), Margin = new Thickness(0, 0, 0, 10) });

        var totalSets = cycleHistory.Sum(h => h.Results.Count);
        var avgMin = cycleHistory.Count > 0 ? (int)Math.Round(cycleHistory.Average(h => h.Duration) / 60.0) : 0;

        double perWeek = 0;
        if (cycleHistory.Count > 0)
        {
            var dates = cycleHistory
                .Select(h => DateOnly.TryParse(h.Date, out var d) ? d : DateOnly.MinValue)
                .Where(d => d != DateOnly.MinValue)
                .ToList();
            if (dates.Count > 0)
            {
                var spanWeeks = Math.Max(1.0, (DateOnly.FromDateTime(DateTime.Now).DayNumber - dates.Min().DayNumber + 1) / 7.0);
                perWeek = Math.Round(dates.Count / spanWeeks, 1);
            }
        }

        sp.Children.Add(UiFactory.CreateUniformRow(
            UiFactory.CreateStatCell("concluídos", $"{cycleHistory.Count}/{cycle.Goal}", valueColorKey: "AccentBrush"),
            UiFactory.CreateStatCell("ritmo", $"{perWeek:0.#}/sem"),
            UiFactory.CreateStatCell("séries", totalSets.ToString()),
            UiFactory.CreateStatCell("média", $"{avgMin} min")));

        var pct = cycle.Goal > 0 ? Math.Clamp(cycleHistory.Count / (double)cycle.Goal, 0, 1) : 0;
        var bar = new Grid { Height = 6, Margin = new Thickness(0, 12, 0, 0) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, pct), GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.01, 1 - pct), GridUnitType.Star) });
        bar.Children.Add(new Border { Background = UiFactory.Brush("AccentBrush") });
        var rest = new Border { Background = UiFactory.Brush("BgDeepBrush") };
        Grid.SetColumn(rest, 1);
        bar.Children.Add(rest);
        sp.Children.Add(bar);

        return UiFactory.CreateCard(sp, margin: new Thickness(0), tacticalCorners: true);
    }

    private static Border BuildWeightCard(RoutineState state)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "> peso corporal & evolução", Style = UiFactory.StyleOf("EyebrowStyle"), Margin = new Thickness(0, 0, 0, 8) });

        var orderedWeights = state.Profile.Weights
            .OrderBy(w => w.Date)
            .TakeLast(16)
            .ToList();

        var deltaStr = "";
        if (orderedWeights.Count >= 2)
        {
            var diff = orderedWeights[^1].Weight - orderedWeights[0].Weight;
            deltaStr = $"  ({(diff > 0 ? "+" : "")}{diff:0.#} kg nos últimos {orderedWeights.Count} registros)";
        }

        var weightVal = state.Profile.WeightKnown == false ? "não informado" : $"{state.Profile.Weight:0.#} kg";
        sp.Children.Add(new TextBlock
        {
            Text = $"atual: {weightVal} · altura: {TrainingEngine.FormatHeightBr(state.Profile.Height)}{deltaStr}",
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            Margin = new Thickness(0, 0, 0, 8)
        });

        if (orderedWeights.Count >= 2)
        {
            var pts = orderedWeights.Select(w => (w.Date, w.Weight)).ToList();
            sp.Children.Add(BuildPixelTrendChart(pts, "kg", 96));
        }
        else if (!string.IsNullOrWhiteSpace(state.Profile.Notes))
        {
            sp.Children.Add(new TextBlock { Text = state.Profile.Notes, Style = UiFactory.StyleOf("SecondaryTextStyle") });
        }
        else
        {
            sp.Children.Add(new TextBlock
            {
                Text = "registre pelo menos 2 pesagens para visualizar a linha de tendência 16-bit.",
                Style = UiFactory.StyleOf("SecondaryTextStyle")
            });
        }

        return UiFactory.CreateCard(sp, margin: new Thickness(0), tacticalCorners: true);
    }

    private void RebuildPrCardsAndChart(RoutineState state, CycleData cycle)
    {
        if (_prCardsHost is null || _chartHost is null) return;

        HashSet<string>? allowedNames = null;
        if (_workoutFilterId != "all")
        {
            var targetWorkout = cycle.Workouts.FirstOrDefault(w => w.Id == _workoutFilterId);
            if (targetWorkout is not null)
                allowedNames = targetWorkout.Exercises.Select(e => e.Name.Trim().ToLowerInvariant()).ToHashSet();
        }

        var allNames = state.History
            .SelectMany(h => h.Results)
            .Where(r => !string.IsNullOrWhiteSpace(r.Name))
            .Select(r => r.Name.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(n => allowedNames is null || allowedNames.Contains(n.ToLowerInvariant()))
            .OrderBy(n => n)
            .ToList();

        if (allNames.Count == 0)
        {
            _prCardsHost.Content = new TextBlock
            {
                Text = "conclua um treino para ver recordes e evolução automática dos exercícios.",
                Style = UiFactory.StyleOf("SecondaryTextStyle")
            };
            _chartHost.Content = null;
            return;
        }

        var wrap = new WrapPanel();
        foreach (var exName in allNames)
        {
            var sessions = state.History
                .OrderBy(h => h.Date).ThenBy(h => h.Started)
                .Select(h => (h.Date, Sets: h.Results.Where(r => string.Equals(r.Name.Trim(), exName, StringComparison.OrdinalIgnoreCase)).ToList()))
                .Where(x => x.Sets.Count > 0)
                .ToList();
            if (sessions.Count == 0) continue;

            var unit = sessions[^1].Sets[0].Type == "time" ? "s" : " reps";
            var pr = sessions.SelectMany(s => s.Sets).Max(s => s.Actual);
            var lastAvg = sessions[^1].Sets.Average(s => s.Actual);
            var prevAvg = sessions.Count >= 2 ? sessions[^2].Sets.Average(s => s.Actual) : lastAvg;
            var delta = lastAvg - prevAvg;
            var isSelected = string.Equals(_selectedExercise, exName, StringComparison.OrdinalIgnoreCase);

            var cardSp = new StackPanel { Width = 205 };
            cardSp.Children.Add(new TextBlock
            {
                Text = exName.ToLowerInvariant(),
                FontWeight = FontWeights.Bold,
                Foreground = isSelected ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("TextBrush"),
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 0, 4)
            });
            cardSp.Children.Add(new TextBlock
            {
                Text = $"PR: {pr}{unit}  ·  média: {lastAvg:0.#}{unit}",
                Style = UiFactory.StyleOf("SecondaryTextStyle"),
                FontSize = 11
            });

            var deltaText = sessions.Count < 2
                ? $"{sessions.Count} sessão"
                : delta > 0.05 ? $"+{delta:0.#}{unit} vs anterior"
                : delta < -0.05 ? $"{delta:0.#}{unit} vs anterior"
                : "= estável";
            cardSp.Children.Add(new TextBlock
            {
                Text = deltaText,
                Foreground = delta > 0.05 ? UiFactory.Brush("AccentBrush") : (delta < -0.05 ? UiFactory.Brush("WarnBrush") : UiFactory.Brush("MetaBrush")),
                FontSize = 10.5,
                Margin = new Thickness(0, 3, 0, 0)
            });

            var cardBtn = new Button
            {
                Content = cardSp,
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 0, 8, 8),
                Background = isSelected ? UiFactory.Brush("AccentSurfaceBrush") : UiFactory.Brush("BgDeepBrush"),
                BorderBrush = isSelected ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("EdgeBrush"),
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            cardBtn.Click += (_, _) =>
            {
                _selectedExercise = string.Equals(_selectedExercise, exName, StringComparison.OrdinalIgnoreCase) ? null : exName;
                RebuildPrCardsAndChart(state, cycle);
            };
            wrap.Children.Add(cardBtn);
        }

        _prCardsHost.Content = wrap;

        if (!string.IsNullOrWhiteSpace(_selectedExercise) && allNames.Any(n => string.Equals(n, _selectedExercise, StringComparison.OrdinalIgnoreCase)))
        {
            var points = state.History
                .OrderBy(h => h.Date).ThenBy(h => h.Started)
                .Select(h => (h.Date, Sets: h.Results.Where(r => string.Equals(r.Name.Trim(), _selectedExercise, StringComparison.OrdinalIgnoreCase)).ToList()))
                .Where(x => x.Sets.Count > 0)
                .TakeLast(30)
                .Select(x => (x.Date, Avg: x.Sets.Average(s => s.Actual)))
                .ToList();

            var chartSp = new StackPanel();
            var head = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            head.Children.Add(new TextBlock
            {
                Text = $"> tendência: {_selectedExercise.ToLowerInvariant()}",
                Style = UiFactory.StyleOf("EyebrowStyle"),
                Foreground = UiFactory.Brush("AccentBrush"),
                VerticalAlignment = VerticalAlignment.Center
            });
            var closeChart = UiFactory.CreateButton("fechar gráfico", () => { _selectedExercise = null; RebuildPrCardsAndChart(state, cycle); });
            closeChart.Padding = new Thickness(8, 3, 8, 3);
            closeChart.FontSize = 10.5;
            Grid.SetColumn(closeChart, 1);
            head.Children.Add(closeChart);
            chartSp.Children.Add(head);
            chartSp.Children.Add(BuildPixelTrendChart(points, "", 150));

            _chartHost.Content = new Border
            {
                Background = UiFactory.Brush("SurfaceBrush"),
                BorderBrush = UiFactory.Brush("EdgeStrongBrush"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(12),
                Child = chartSp
            };
        }
        else
        {
            _chartHost.Content = null;
        }
    }

    private void PopulateHistoryRows(List<HistoryEntry> cycleHistory)
    {
        if (_historyListPanel is null) return;
        _historyListPanel.Children.Clear();

        if (cycleHistory.Count == 0)
        {
            _historyListPanel.Children.Add(new TextBlock
            {
                Text = "nenhum treino concluído neste ciclo ainda.",
                Style = UiFactory.StyleOf("SecondaryTextStyle"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 8)
            });
            if (_loadMoreBtn is not null) _loadMoreBtn.Visibility = Visibility.Collapsed;
            return;
        }

        var slice = cycleHistory.Take(_visibleHistoryCount).ToList();
        foreach (var h in slice)
            _historyListPanel.Children.Add(BuildAccordionSessionRow(h));

        if (_loadMoreBtn is not null)
        {
            var remaining = cycleHistory.Count - slice.Count;
            if (remaining > 0)
            {
                _loadMoreBtn.Content = $"mostrar mais (+{Math.Min(8, remaining)} de {remaining} restantes)";
                _loadMoreBtn.Visibility = Visibility.Visible;
            }
            else
            {
                _loadMoreBtn.Visibility = Visibility.Collapsed;
            }
        }
    }

    private Border BuildAccordionSessionRow(HistoryEntry h)
    {
        var timeStr = TrainingEngine.FormatTimeOfDay(h.Started);
        var durStr = TrainingEngine.FormatDurationHuman(h.Duration);
        var stamp = string.IsNullOrEmpty(timeStr)
            ? TrainingEngine.FormatDateBr(h.Date)
            : $"{TrainingEngine.FormatDateBr(h.Date)} · {timeStr}";

        var sp = new StackPanel();
        var detailsPanel = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 10, 0, 0) };
        var chevron = new TextBlock
        {
            Text = "▸",
            Foreground = UiFactory.Brush("AccentBrush"),
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0)
        };

        var headerRow = new Grid { Cursor = System.Windows.Input.Cursors.Hand };
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        headerRow.Children.Add(new TextBlock
        {
            Text = $"[{stamp}]  {h.WorkoutName.ToLowerInvariant()}",
            FontWeight = FontWeights.SemiBold,
            Foreground = UiFactory.Brush("TextBrush"),
            VerticalAlignment = VerticalAlignment.Center
        });
        var summaryMeta = new TextBlock
        {
            Text = $"{h.Results.Count} séries · {durStr}",
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(summaryMeta, 1);
        headerRow.Children.Add(summaryMeta);
        Grid.SetColumn(chevron, 2);
        headerRow.Children.Add(chevron);

        var populated = false;
        headerRow.MouseLeftButtonUp += (_, _) =>
        {
            var opening = detailsPanel.Visibility != Visibility.Visible;
            if (opening && !populated)
            {
                populated = true;
                foreach (var grp in h.Results.GroupBy(r => r.Name))
                {
                    var vals = string.Join(" · ", grp.Select(r => $"{r.Actual}{(r.Type == "time" ? "s" : "")}"));
                    detailsPanel.Children.Add(new TextBlock { Text = $"  • {grp.Key}: {vals}", Style = UiFactory.StyleOf("SecondaryTextStyle"), Margin = new Thickness(0, 0, 0, 2) });
                }
                if (!string.IsNullOrWhiteSpace(h.Notes))
                {
                    detailsPanel.Children.Add(new TextBlock
                    {
                        Text = $"  > {h.Notes}",
                        Style = UiFactory.StyleOf("EyebrowStyle"),
                        Foreground = UiFactory.Brush("AccentBrush"),
                        Margin = new Thickness(0, 5, 0, 4)
                    });
                }
                var editBtn = UiFactory.CreateButton("editar séries", () => OpenEditHistoryModal(h));
                editBtn.Padding = new Thickness(9, 4, 9, 4);
                editBtn.HorizontalAlignment = HorizontalAlignment.Left;
                editBtn.Margin = new Thickness(0, 6, 0, 0);
                detailsPanel.Children.Add(editBtn);
            }
            detailsPanel.Visibility = opening ? Visibility.Visible : Visibility.Collapsed;
            chevron.Text = opening ? "▾" : "▸";
        };

        sp.Children.Add(headerRow);
        sp.Children.Add(detailsPanel);

        return new Border
        {
            Background = UiFactory.Brush("BgDeepBrush"),
            BorderBrush = UiFactory.Brush("EdgeBrush"),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 9, 12, 9),
            Margin = new Thickness(0, 0, 0, 6),
            SnapsToDevicePixels = true,
            Child = sp
        };
    }

    private static UIElement BuildPixelTrendChart(List<(string Date, double Avg)> points, string unitSuffix, double height)
    {
        if (points.Count == 0)
            return new TextBlock { Text = "sem dados suficientes.", Style = UiFactory.StyleOf("SecondaryTextStyle") };

        var best = points.Max(p => p.Avg);
        var u = string.IsNullOrEmpty(unitSuffix) ? "" : $" {unitSuffix}";

        string FormatHud(int idx)
        {
            var pt = points[idx];
            var delta = idx > 0 ? pt.Avg - points[idx - 1].Avg : 0;
            var sign = delta > 0 ? "+" : "";
            return $"[ {TrainingEngine.FormatDateBr(pt.Date)} ]  valor: {pt.Avg:0.#}{u}  ·  delta: {sign}{delta:0.#}{u}  ·  pico: {best:0.#}{u}";
        }

        var hudText = new TextBlock
        {
            Text = FormatHud(points.Count - 1),
            Style = UiFactory.StyleOf("EyebrowStyle"),
            Foreground = UiFactory.Brush("AccentBrush"),
            Margin = new Thickness(0, 0, 0, 6)
        };

        var canvas = new Canvas
        {
            Height = height,
            Background = UiFactory.Brush("BgBrush"),
            ClipToBounds = true,
            Cursor = System.Windows.Input.Cursors.Cross
        };
        RenderOptions.SetEdgeMode(canvas, EdgeMode.Aliased);

        var coords = new List<Point>();
        var dots = new List<Rectangle>();
        Line? crossV = null;
        Line? crossH = null;
        int? hoveredIndex = null;

        void UpdateHoverVisuals()
        {
            var show = hoveredIndex is int hi && hi >= 0 && hi < coords.Count;
            if (crossV is not null && crossH is not null)
            {
                if (show)
                {
                    var hp = coords[hoveredIndex!.Value];
                    crossV.X1 = crossV.X2 = hp.X;
                    crossH.Y1 = crossH.Y2 = hp.Y;
                    crossV.Visibility = crossH.Visibility = Visibility.Visible;
                }
                else
                {
                    crossV.Visibility = crossH.Visibility = Visibility.Collapsed;
                }
            }
            for (var i = 0; i < dots.Count && i < coords.Count; i++)
            {
                var isHot = hoveredIndex == i;
                var size = isHot ? 9.0 : 6.0;
                dots[i].Width = size;
                dots[i].Height = size;
                dots[i].Fill = isHot ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("TextBrush");
                Canvas.SetLeft(dots[i], coords[i].X - size / 2.0);
                Canvas.SetTop(dots[i], coords[i].Y - size / 2.0);
            }
        }

        void Draw(double width)
        {
            canvas.Children.Clear();
            coords.Clear();
            dots.Clear();
            var w = Math.Max(180, width);
            const double pad = 16;
            var min = points.Min(p => p.Avg);
            var max = points.Max(p => p.Avg);
            if (Math.Abs(max - min) < 0.01) { max += 1; min = Math.Max(0, min - 1); }

            for (var i = 0; i <= 3; i++)
            {
                var y = pad + (height - pad * 2) * (i / 3.0);
                canvas.Children.Add(new Line { X1 = 0, X2 = w, Y1 = y, Y2 = y, Stroke = UiFactory.Brush("EdgeBrush"), StrokeThickness = 1 });
            }

            var poly = new Polyline { Stroke = UiFactory.Brush("AccentBrush"), StrokeThickness = 2 };
            for (var i = 0; i < points.Count; i++)
            {
                var x = points.Count == 1 ? w / 2 : pad + (w - pad * 2) * (i / (double)(points.Count - 1));
                var y = height - pad - ((points[i].Avg - min) / (max - min)) * (height - pad * 2);
                coords.Add(new Point(x, y));
                poly.Points.Add(new Point(x, y));
            }
            canvas.Children.Add(poly);

            var dash = new DoubleCollection { 3, 3 };
            crossV = new Line { Y1 = 0, Y2 = height, Stroke = UiFactory.Brush("EdgeStrongBrush"), StrokeThickness = 1, StrokeDashArray = dash, Visibility = Visibility.Collapsed };
            crossH = new Line { X1 = 0, X2 = w, Stroke = UiFactory.Brush("EdgeStrongBrush"), StrokeThickness = 1, StrokeDashArray = dash, Visibility = Visibility.Collapsed };
            canvas.Children.Add(crossV);
            canvas.Children.Add(crossH);

            for (var i = 0; i < coords.Count; i++)
            {
                var dot = new Rectangle
                {
                    Width = 6,
                    Height = 6,
                    Fill = UiFactory.Brush("TextBrush"),
                    Stroke = UiFactory.Brush("BgBrush"),
                    StrokeThickness = 1
                };
                dots.Add(dot);
                canvas.Children.Add(dot);
            }
            UpdateHoverVisuals();
        }

        canvas.SizeChanged += (_, e) => Draw(e.NewSize.Width);
        canvas.MouseMove += (_, e) =>
        {
            if (coords.Count == 0) return;
            var mx = e.GetPosition(canvas).X;
            var nearest = 0;
            var bestDist = double.MaxValue;
            for (var i = 0; i < coords.Count; i++)
            {
                var d = Math.Abs(coords[i].X - mx);
                if (d < bestDist) { bestDist = d; nearest = i; }
            }
            if (hoveredIndex != nearest)
            {
                hoveredIndex = nearest;
                hudText.Text = FormatHud(nearest);
                UpdateHoverVisuals();
            }
        };
        canvas.MouseLeave += (_, _) =>
        {
            if (hoveredIndex is null) return;
            hoveredIndex = null;
            hudText.Text = FormatHud(points.Count - 1);
            UpdateHoverVisuals();
        };

        var wrap = new StackPanel();
        wrap.Children.Add(hudText);
        wrap.Children.Add(new Border
        {
            BorderBrush = UiFactory.Brush("EdgeBrush"),
            BorderThickness = new Thickness(1),
            Child = canvas
        });
        return wrap;
    }

    private void OpenWeightModal()
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "> registrar peso e percepções", Style = UiFactory.StyleOf("SectionTitleStyle"), Margin = new Thickness(0, 0, 0, 10) });
        var wBox = new TextBox { Text = _api.State.Profile.Weight.ToString("0.#") };
        var nBox = new TextBox { Text = _api.State.Profile.Notes };
        sp.Children.Add(UiFactory.CreateLabeledField("peso (kg)", wBox));
        sp.Children.Add(UiFactory.CreateLabeledField("percepções / notas", nBox));
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = UiFactory.CreateButton("cancelar", _closeModal);
        cancel.Margin = new Thickness(0, 0, 8, 0);
        var save = UiFactory.CreateButton("salvar", async () =>
        {
            if (!double.TryParse(wBox.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var kg))
                return;
            var next = _api.CloneState();
            next.Profile.Weight = Math.Clamp(kg, 1, 500);
            next.Profile.WeightKnown = true;
            next.Profile.Notes = nBox.Text.Trim();
            next.Profile.Weights.Add(new WeightEntry { Date = DateTime.Now.ToString("yyyy-MM-dd"), Weight = next.Profile.Weight, Notes = next.Profile.Notes });
            _closeModal();
            await _api.SaveStateAsync(next);
            ToastHub.Ok($"peso registrado ({next.Profile.Weight:0.#} kg)");
        }, "PrimaryButtonStyle");
        row.Children.Add(cancel);
        row.Children.Add(save);
        sp.Children.Add(row);
        _showModal(sp);
    }

    private void OpenEditHistoryModal(HistoryEntry entry)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = $"> editar sessão ({TrainingEngine.FormatDateBr(entry.Date)})", Style = UiFactory.StyleOf("SectionTitleStyle"), Margin = new Thickness(0, 0, 0, 10) });

        var scroller = new ScrollViewer { MaxHeight = 360, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var list = new StackPanel();
        var boxes = new List<(int Index, TextBox Box)>();

        for (var i = 0; i < entry.Results.Count; i++)
        {
            var r = entry.Results[i];
            var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            row.Children.Add(new TextBlock { Text = $"{r.Name} (série {r.Series})", VerticalAlignment = VerticalAlignment.Center });
            var tb = new TextBox { Text = r.Actual.ToString(), HorizontalContentAlignment = HorizontalAlignment.Center };
            Grid.SetColumn(tb, 1);
            row.Children.Add(tb);
            boxes.Add((i, tb));
            list.Children.Add(row);
        }
        scroller.Content = list;
        sp.Children.Add(scroller);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = UiFactory.CreateButton("cancelar", _closeModal);
        cancel.Margin = new Thickness(0, 0, 8, 0);
        var save = UiFactory.CreateButton("salvar alterações", async () =>
        {
            var next = _api.CloneState();
            var target = next.History.FirstOrDefault(h => h.Id == entry.Id);
            if (target is not null)
            {
                foreach (var (idx, box) in boxes)
                {
                    if (idx < target.Results.Count && int.TryParse(box.Text.Trim(), out var v))
                    {
                        target.Results[idx].Actual = Math.Clamp(v, 0, 100000);
                        target.Results[idx].Estimated = null;
                    }
                }
            }
            _closeModal();
            await _api.SaveStateAsync(next);
            ToastHub.Ok("séries da sessão atualizadas");
        }, "PrimaryButtonStyle");
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        sp.Children.Add(actions);
        _showModal(sp);
    }
}
