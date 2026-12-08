using System.Windows;
using System.Windows.Controls;
using RoutineDesktop.Controls;
using RoutineDesktop.Services;

namespace RoutineDesktop.Views;

public sealed class ReportsView : UserControl
{
    private readonly RoutineApiClient _api;
    private string _period = "7d"; // day | 7d | month
    private bool _showMarkdown;

    public ReportsView(RoutineApiClient api)
    {
        _api = api;
        Render();
    }

    private void Render()
    {
        var scroller = UiFactory.CreateCenteredPage(out var root);

        var today = DateOnly.FromDateTime(DateTime.Now);
        var (from, to, label) = _period switch
        {
            "day"   => (today, today, "hoje"),
            "month" => (new DateOnly(today.Year, today.Month, 1), today, "mês atual"),
            _       => (today.AddDays(-6), today, "últimos 7 dias")
        };

        var controls = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var bDay = UiFactory.CreateButton("dia", () => { _period = "day"; Render(); }, _period == "day" ? "PrimaryButtonStyle" : "TerminalButtonStyle");
        var b7 = UiFactory.CreateButton("7 dias", () => { _period = "7d"; Render(); }, _period == "7d" ? "PrimaryButtonStyle" : "TerminalButtonStyle");
        var bMonth = UiFactory.CreateButton("mês", () => { _period = "month"; Render(); }, _period == "month" ? "PrimaryButtonStyle" : "TerminalButtonStyle");
        b7.Margin = new Thickness(6, 0, 6, 0);
        controls.Children.Add(bDay);
        controls.Children.Add(b7);
        controls.Children.Add(bMonth);

        root.Children.Add(UiFactory.CreatePageHeader(
            "05", "report", "relatórios",
            $"recorte: {from:dd/MM/yyyy} até {to:dd/MM/yyyy} ({label})",
            controls));

        var sessions = _api.State.History
            .Where(h => DateOnly.TryParse(h.Date, out var d) && d >= from && d <= to)
            .OrderByDescending(h => h.Date)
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

        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
        var toggleBtn = UiFactory.CreateButton(_showMarkdown ? "ver formatado" : "ver markdown", () => { _showMarkdown = !_showMarkdown; Render(); });
        var copyBtn = UiFactory.CreateButton("copiar markdown ↗", () =>
        {
            if (UiFactory.TryCopyToClipboard(md))
                ToastHub.Ok("relatório markdown copiado");
            else
                ToastHub.Warn("não foi possível acessar a área de transferência");
        }, "PrimaryButtonStyle");
        copyBtn.Margin = new Thickness(10, 0, 0, 0);
        bar.Children.Add(toggleBtn);
        bar.Children.Add(copyBtn);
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
                sp.Children.Add(new TextBlock
                {
                    Text = $"[{s.Date}]  {s.WorkoutName}  ·  {s.Results.Count} séries  ·  {TrainingEngine.FormatSeconds(s.Duration)}",
                    Margin = new Thickness(0, 0, 0, 6)
                });
            }
            foreach (var (date, d) in diaryDays)
            {
                var filled = d.Meals.Count(m => !string.IsNullOrWhiteSpace(m.Value));
                sp.Children.Add(new TextBlock
                {
                    Text = $"[{date}]  diário alimentar  ·  {filled} refeição(ões)  ·  {d.Status ?? "salvo"}",
                    Style = UiFactory.StyleOf("SecondaryTextStyle"),
                    Margin = new Thickness(0, 0, 0, 4)
                });
            }
            root.Children.Add(UiFactory.CreateCard(sp));
        }

        Content = scroller;
    }
}
