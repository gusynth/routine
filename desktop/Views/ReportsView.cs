using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using RoutineDesktop.Controls;
using RoutineDesktop.Services;

namespace RoutineDesktop.Views;

public sealed class ReportsView : UserControl
{
    private readonly RoutineApiClient _api;
    private readonly bool _embedded;
    private string _period = "7d"; // day | 7d | 30d
    private bool _showMarkdown;

    public ReportsView(RoutineApiClient api, bool embedded = false)
    {
        _api = api;
        _embedded = embedded;
        Render();
    }

    private void Render()
    {
        StackPanel root;
        ScrollViewer? scroller = null;
        if (_embedded)
            root = new StackPanel();
        else
            scroller = UiFactory.CreateCenteredPage(out root);

        var today = DateOnly.FromDateTime(DateTime.Now);
        var (from, to, label) = _period switch
        {
            "day" => (today, today, "hoje"),
            "30d" => (today.AddDays(-29), today, "últimos 30 dias"),
            _     => (today.AddDays(-6), today, "últimos 7 dias")
        };

        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var bDay = UiFactory.CreateButton("1 dia", () => { _period = "day"; Render(); }, _period == "day" ? "PrimaryButtonStyle" : "TerminalButtonStyle");
        var b7 = UiFactory.CreateButton("7 dias", () => { _period = "7d"; Render(); }, _period == "7d" ? "PrimaryButtonStyle" : "TerminalButtonStyle");
        var b30 = UiFactory.CreateButton("30 dias", () => { _period = "30d"; Render(); }, _period == "30d" ? "PrimaryButtonStyle" : "TerminalButtonStyle");
        b7.Margin = new Thickness(6, 0, 6, 0);
        controls.Children.Add(bDay);
        controls.Children.Add(b7);
        controls.Children.Add(b30);

        if (!_embedded)
        {
            root.Children.Add(UiFactory.CreatePageHeader(
                "05", "report", "relatórios",
                $"recorte: {from:dd/MM/yyyy} até {to:dd/MM/yyyy} ({label})",
                controls));
        }
        else
        {
            var barTop = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            barTop.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            barTop.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            barTop.Children.Add(new TextBlock
            {
                Text = $"recorte: {from:dd/MM/yyyy} até {to:dd/MM/yyyy} ({label})",
                Style = UiFactory.StyleOf("SecondaryTextStyle"),
                VerticalAlignment = VerticalAlignment.Center
            });
            Grid.SetColumn(controls, 1);
            barTop.Children.Add(controls);
            root.Children.Add(barTop);
        }

        var sessions = _api.State.History
            .Where(h => DateOnly.TryParse(h.Date, out var d) && d >= from && d <= to)
            .OrderByDescending(h => h.Date)
            .ThenByDescending(h => h.Started)
            .ToList();

        var diaryDays = _api.State.Diary
            .Where(kv => DateOnly.TryParse(kv.Key, out var d) && d >= from && d <= to)
            .OrderByDescending(kv => kv.Key)
            .ToList();

        var totalSets = sessions.Sum(s => s.Results.Count);
        var totalMin = sessions.Sum(s => s.Duration) / 60;

        root.Children.Add(UiFactory.CreateCard(UiFactory.CreateUniformRow(
            UiFactory.CreateStatCell("treinos", sessions.Count.ToString(), valueColorKey: "AccentBrush"),
            UiFactory.CreateStatCell("séries", totalSets.ToString()),
            UiFactory.CreateStatCell("tempo", $"{totalMin} min"),
            UiFactory.CreateStatCell("diários", diaryDays.Count.ToString()))));

        var md = TrainingEngine.BuildPeriodReportMarkdown(_api.State, from, to, label);

        var bar = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
        var downMdBtn = UiFactory.CreateButton("baixar .md ↗", () => SaveReportFile(md, "md", _period, to), "PrimaryButtonStyle");
        var downTxtBtn = UiFactory.CreateButton("baixar .txt", () => SaveReportFile(md, "txt", _period, to));
        var copyBtn = UiFactory.CreateButton("copiar", () =>
        {
            if (UiFactory.TryCopyToClipboard(md))
                ToastHub.Ok("relatório copiado");
            else
                ToastHub.Warn("não foi possível acessar a área de transferência");
        });
        var toggleBtn = UiFactory.CreateButton(_showMarkdown ? "ver formatado" : "ver markdown", () => { _showMarkdown = !_showMarkdown; Render(); });
        downMdBtn.Margin = new Thickness(0, 0, 8, 6);
        downTxtBtn.Margin = new Thickness(0, 0, 8, 6);
        copyBtn.Margin = new Thickness(0, 0, 8, 6);
        toggleBtn.Margin = new Thickness(0, 0, 0, 6);
        bar.Children.Add(downMdBtn);
        bar.Children.Add(downTxtBtn);
        bar.Children.Add(copyBtn);
        bar.Children.Add(toggleBtn);
        root.Children.Add(bar);

        if (_showMarkdown)
        {
            var tb = new TextBox
            {
                Text = md,
                IsReadOnly = true,
                AcceptsReturn = true,
                VerticalContentAlignment = VerticalAlignment.Top,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 320,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            root.Children.Add(UiFactory.CreateCard(tb));
        }
        else
        {
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = "> resumo detalhado do período", Style = UiFactory.StyleOf("EyebrowStyle"), Margin = new Thickness(0, 0, 0, 10) });
            if (sessions.Count == 0 && diaryDays.Count == 0)
            {
                sp.Children.Add(new TextBlock { Text = "nenhum registro encontrado neste período.", Style = UiFactory.StyleOf("SecondaryTextStyle") });
            }
            foreach (var s in sessions)
            {
                var timeStr = TrainingEngine.FormatTimeOfDay(s.Started);
                var durStr = TrainingEngine.FormatDurationHuman(s.Duration);
                var stamp = string.IsNullOrEmpty(timeStr)
                    ? TrainingEngine.FormatDateBr(s.Date)
                    : $"{TrainingEngine.FormatDateBr(s.Date)} · {timeStr}";
                sp.Children.Add(new TextBlock
                {
                    Text = $"[{stamp}]  {s.WorkoutName}  ·  {s.Results.Count} séries  ·  {durStr}",
                    Margin = new Thickness(0, 0, 0, 6)
                });
            }
            foreach (var (date, d) in diaryDays)
            {
                var filled = d.Meals.Count(m => !string.IsNullOrWhiteSpace(m.Value));
                sp.Children.Add(new TextBlock
                {
                    Text = $"[{TrainingEngine.FormatDateBr(date)}]  diário alimentar  ·  {filled} refeição(ões)  ·  {d.Status ?? "salvo"}",
                    Style = UiFactory.StyleOf("SecondaryTextStyle"),
                    Margin = new Thickness(0, 0, 0, 4)
                });
            }
            var hyd = _api.State.Hydration ?? new Models.HydrationData();
            var hydGoal = hyd.GoalMl >= 250 ? hyd.GoalMl : 3000;
            var waterDays = hyd.Days
                .Where(kv => DateOnly.TryParse(kv.Key, out var wd) && wd >= from && wd <= to && kv.Value.TotalMl > 0)
                .OrderByDescending(kv => kv.Key)
                .ToList();
            foreach (var (wDate, wDay) in waterDays)
            {
                var wPct = (int)Math.Round(wDay.TotalMl * 100.0 / hydGoal);
                sp.Children.Add(new TextBlock
                {
                    Text = $"[{TrainingEngine.FormatDateBr(wDate)}]  hidratação  ·  {TrainingEngine.FormatMlBr(wDay.TotalMl)} / {TrainingEngine.FormatMlBr(hydGoal)} ({wPct}%)",
                    Style = UiFactory.StyleOf("SecondaryTextStyle"),
                    Margin = new Thickness(0, 0, 0, 4)
                });
            }
            root.Children.Add(UiFactory.CreateCard(sp));
        }

        Content = _embedded ? root : scroller!;
    }

    private static void SaveReportFile(string content, string ext, string period, DateOnly refDate)
    {
        var periodTag = period == "day" ? "1d" : period == "30d" ? "30d" : "7d";
        var dlg = new SaveFileDialog
        {
            FileName = $"routine-relatorio-{periodTag}-{refDate:dd-MM-yyyy}.{ext}",
            Filter = ext == "md" ? "Markdown (*.md)|*.md|Texto (*.txt)|*.txt" : "Texto (*.txt)|*.txt|Markdown (*.md)|*.md"
        };
        if (dlg.ShowDialog() == true)
        {
            File.WriteAllText(dlg.FileName, content, new System.Text.UTF8Encoding(false));
            ToastHub.Ok($"relatório salvo (.{ext})");
        }
    }
}
