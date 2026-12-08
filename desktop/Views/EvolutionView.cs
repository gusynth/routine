using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using RoutineDesktop.Controls;
using RoutineDesktop.Models;
using RoutineDesktop.Services;

namespace RoutineDesktop.Views;

public sealed class EvolutionView : UserControl
{
    private readonly RoutineApiClient _api;
    private readonly Action<UIElement> _showModal;
    private readonly Action _closeModal;
    private string? _selectedExercise;

    public EvolutionView(RoutineApiClient api, Action<UIElement> showModal, Action closeModal)
    {
        _api = api;
        _showModal = showModal;
        _closeModal = closeModal;
        Render();
    }

    private void Render()
    {
        var scroller = UiFactory.CreateCenteredPage(out var root);
        var state = _api.State;
        var cycle = _api.GetCurrentCycle();
        var cycleHistory = state.History.Where(h => h.CycleId == cycle.Id).OrderByDescending(h => h.Date).ThenByDescending(h => h.Started).ToList();

        var weightBtn = UiFactory.CreateButton("+ registrar peso", OpenWeightModal, "PrimaryButtonStyle");
        root.Children.Add(UiFactory.CreatePageHeader(
            "04", "history", "evolução",
            $"ciclo: {cycle.Name.ToLowerInvariant()} · {cycleHistory.Count} sessão(ões) registrada(s)",
            weightBtn));

        // 1. Gráfico Nativo 16-bit de Tendência por Exercício
        var exerciseNames = state.History
            .SelectMany(h => h.Results)
            .Select(r => r.Name)
            .Where(n => !string.IsNullOrWhiteSpace(n))
            .Distinct()
            .OrderBy(n => n)
            .ToList();

        if (exerciseNames.Count > 0)
        {
            _selectedExercise ??= exerciseNames[0];
            if (!exerciseNames.Contains(_selectedExercise)) _selectedExercise = exerciseNames[0];

            var chartSp = new StackPanel();
            var top = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(280) });
            top.Children.Add(new TextBlock { Text = "> tendência por exercício (média por série)", Style = UiFactory.StyleOf("EyebrowStyle"), VerticalAlignment = VerticalAlignment.Center });

            var cb = new ComboBox { ItemsSource = exerciseNames, SelectedItem = _selectedExercise };
            cb.SelectionChanged += (_, _) =>
            {
                _selectedExercise = cb.SelectedItem?.ToString();
                Render();
            };
            Grid.SetColumn(cb, 1);
            top.Children.Add(cb);
            chartSp.Children.Add(top);

            var points = state.History
                .OrderBy(h => h.Date).ThenBy(h => h.Started)
                .Select(h => (h.Date, Sets: h.Results.Where(r => r.Name == _selectedExercise).ToList()))
                .Where(x => x.Sets.Count > 0)
                .TakeLast(30)
                .Select(x => (x.Date, Avg: x.Sets.Average(s => s.Actual)))
                .ToList();

            chartSp.Children.Add(BuildPixelTrendChart(points));
            root.Children.Add(UiFactory.CreateCard(chartSp, tacticalCorners: true));
        }

        // 2. Peso e Percepções
        var profileSp = new StackPanel();
        profileSp.Children.Add(new TextBlock { Text = "> peso e percepções", Style = UiFactory.StyleOf("EyebrowStyle"), Margin = new Thickness(0, 0, 0, 8) });
        profileSp.Children.Add(new TextBlock
        {
            Text = $"atual: {state.Profile.Weight:0.#} kg · altura: {state.Profile.Height:0.#} cm" +
                   (string.IsNullOrWhiteSpace(state.Profile.Notes) ? "" : $" · {state.Profile.Notes}"),
            Style = UiFactory.StyleOf("SecondaryTextStyle")
        });
        foreach (var w in state.Profile.Weights.TakeLast(5).Reverse())
        {
            profileSp.Children.Add(new TextBlock
            {
                Text = $"  [{w.Date}]  {w.Weight:0.#} kg{(string.IsNullOrWhiteSpace(w.Notes) ? "" : $" — {w.Notes}")}",
                Style = UiFactory.StyleOf("EyebrowStyle"),
                Margin = new Thickness(0, 4, 0, 0)
            });
        }
        root.Children.Add(UiFactory.CreateCard(profileSp));

        // 3. Histórico de Treinos
        root.Children.Add(new TextBlock
        {
            Text = "> histórico do ciclo",
            Style = UiFactory.StyleOf("EyebrowStyle"),
            Margin = new Thickness(0, 6, 0, 10)
        });

        if (cycleHistory.Count == 0)
        {
            root.Children.Add(UiFactory.CreateCard(new TextBlock
            {
                Text = "nenhum treino concluído neste ciclo ainda.",
                Style = UiFactory.StyleOf("SecondaryTextStyle"),
                HorizontalAlignment = HorizontalAlignment.Center
            }));
        }

        foreach (var h in cycleHistory)
        {
            var sp = new StackPanel();
            var head = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            head.Children.Add(new TextBlock
            {
                Text = $"[{h.Date}]  {h.WorkoutName.ToLowerInvariant()}  ·  {TrainingEngine.FormatSeconds(h.Duration)}",
                Style = UiFactory.StyleOf("SectionTitleStyle"),
                FontSize = 20
            });
            var editBtn = UiFactory.CreateButton("editar séries", () => OpenEditHistoryModal(h));
            editBtn.Padding = new Thickness(9, 4, 9, 4);
            Grid.SetColumn(editBtn, 1);
            head.Children.Add(editBtn);
            sp.Children.Add(head);

            foreach (var grp in h.Results.GroupBy(r => r.Name))
            {
                var vals = string.Join(" · ", grp.Select(r => $"{r.Actual}{(r.Type == "time" ? "s" : "")}"));
                sp.Children.Add(new TextBlock { Text = $"  • {grp.Key}: {vals}", Style = UiFactory.StyleOf("SecondaryTextStyle") });
            }
            if (!string.IsNullOrWhiteSpace(h.Notes))
            {
                sp.Children.Add(new TextBlock
                {
                    Text = $"  > {h.Notes}",
                    Style = UiFactory.StyleOf("EyebrowStyle"),
                    Foreground = UiFactory.Brush("AccentBrush"),
                    Margin = new Thickness(0, 6, 0, 0)
                });
            }

            root.Children.Add(UiFactory.CreateCard(sp));
        }

        Content = scroller;
    }

    private static UIElement BuildPixelTrendChart(List<(string Date, double Avg)> points)
    {
        if (points.Count == 0)
            return new TextBlock { Text = "sem dados suficientes.", Style = UiFactory.StyleOf("SecondaryTextStyle") };

        var best = points.Max(p => p.Avg);

        string FormatHud(int idx)
        {
            var pt = points[idx];
            var delta = idx > 0 ? pt.Avg - points[idx - 1].Avg : 0;
            var sign = delta > 0 ? "+" : "";
            return $"[ {pt.Date} ]  média: {pt.Avg:0.#}  ·  delta: {sign}{delta:0.#}  ·  recorde: {best:0.#}";
        }

        var hudText = new TextBlock
        {
            Text = FormatHud(points.Count - 1),
            Style = UiFactory.StyleOf("EyebrowStyle"),
            Foreground = UiFactory.Brush("AccentBrush"),
            Margin = new Thickness(0, 0, 0, 8)
        };

        var canvas = new Canvas
        {
            Height = 160,
            Background = UiFactory.Brush("BgBrush"),
            ClipToBounds = true,
            Cursor = System.Windows.Input.Cursors.Cross
        };
        RenderOptions.SetEdgeMode(canvas, EdgeMode.Aliased);

        var coords = new List<Point>();
        int? hoveredIndex = null;

        void Draw(double width)
        {
            canvas.Children.Clear();
            coords.Clear();
            var w = Math.Max(200, width);
            const double h = 160;
            const double pad = 20;
            var min = points.Min(p => p.Avg);
            var max = points.Max(p => p.Avg);
            if (Math.Abs(max - min) < 0.01) { max += 1; min = Math.Max(0, min - 1); }

            for (var i = 0; i <= 3; i++)
            {
                var y = pad + (h - pad * 2) * (i / 3.0);
                canvas.Children.Add(new Line { X1 = 0, X2 = w, Y1 = y, Y2 = y, Stroke = UiFactory.Brush("EdgeBrush"), StrokeThickness = 1 });
            }

            var poly = new Polyline { Stroke = UiFactory.Brush("AccentBrush"), StrokeThickness = 2 };
            for (var i = 0; i < points.Count; i++)
            {
                var x = points.Count == 1 ? w / 2 : pad + (w - pad * 2) * (i / (double)(points.Count - 1));
                var y = h - pad - ((points[i].Avg - min) / (max - min)) * (h - pad * 2);
                coords.Add(new Point(x, y));
                poly.Points.Add(new Point(x, y));
            }
            canvas.Children.Add(poly);

            if (hoveredIndex is int hi && hi >= 0 && hi < coords.Count)
            {
                var hp = coords[hi];
                var dash = new DoubleCollection { 3, 3 };
                canvas.Children.Add(new Line { X1 = hp.X, X2 = hp.X, Y1 = 0, Y2 = h, Stroke = UiFactory.Brush("EdgeStrongBrush"), StrokeThickness = 1, StrokeDashArray = dash });
                canvas.Children.Add(new Line { X1 = 0, X2 = w, Y1 = hp.Y, Y2 = hp.Y, Stroke = UiFactory.Brush("EdgeStrongBrush"), StrokeThickness = 1, StrokeDashArray = dash });
            }

            for (var i = 0; i < coords.Count; i++)
            {
                var isHot = hoveredIndex == i;
                var size = isHot ? 10 : 6;
                var dot = new Rectangle
                {
                    Width = size,
                    Height = size,
                    Fill = isHot ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("TextBrush"),
                    Stroke = UiFactory.Brush("BgBrush"),
                    StrokeThickness = 1
                };
                Canvas.SetLeft(dot, coords[i].X - size / 2.0);
                Canvas.SetTop(dot, coords[i].Y - size / 2.0);
                canvas.Children.Add(dot);
            }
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
                Draw(canvas.ActualWidth);
            }
        };
        canvas.MouseLeave += (_, _) =>
        {
            hoveredIndex = null;
            hudText.Text = FormatHud(points.Count - 1);
            Draw(canvas.ActualWidth);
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
            if (!double.TryParse(wBox.Text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var kg))
                return;
            var next = _api.CloneState();
            next.Profile.Weight = Math.Clamp(kg, 1, 500);
            next.Profile.WeightKnown = true;
            next.Profile.Notes = nBox.Text.Trim();
            next.Profile.Weights.Add(new WeightEntry { Date = DateTime.Now.ToString("yyyy-MM-dd"), Weight = next.Profile.Weight, Notes = next.Profile.Notes });
            _closeModal();
            await _api.SaveStateAsync(next);
            ToastHub.Ok($"peso registrado ({next.Profile.Weight:0.#} kg)");
            Render();
        }, "PrimaryButtonStyle");
        row.Children.Add(cancel);
        row.Children.Add(save);
        sp.Children.Add(row);
        _showModal(sp);
    }

    private void OpenEditHistoryModal(HistoryEntry entry)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = $"> editar sessão ({entry.Date})", Style = UiFactory.StyleOf("SectionTitleStyle"), Margin = new Thickness(0, 0, 0, 10) });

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
            Render();
        }, "PrimaryButtonStyle");
        actions.Children.Add(cancel);
        actions.Children.Add(save);
        sp.Children.Add(actions);
        _showModal(sp);
    }
}
