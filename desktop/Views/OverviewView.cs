using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using RoutineDesktop.Controls;
using RoutineDesktop.Models;
using RoutineDesktop.Services;

namespace RoutineDesktop.Views;

public sealed class OverviewView : UserControl
{
    private readonly RoutineApiClient _api;
    private readonly Action<WorkoutData> _startWorkout;
    private readonly Action<string> _navigate;
    private readonly Action<UIElement> _showModal;
    private readonly Action _closeModal;
    private string? _selectedWorkoutId;
    private HydrationWidget? _hydrationWidget;

    public void SyncHydration() => _hydrationWidget?.SyncFromState(instant: false);

    public OverviewView(
        RoutineApiClient api,
        Action<WorkoutData> startWorkout,
        Action<string> navigate,
        Action<UIElement> showModal,
        Action closeModal)
    {
        _api = api;
        _startWorkout = startWorkout;
        _navigate = navigate;
        _showModal = showModal;
        _closeModal = closeModal;
        Render();
    }

    private static int _lastFanfarePlayedMilestone;

    private void Render()
    {
        var scroller = UiFactory.CreateCenteredPage(out var root, maxWidth: 1280);
        var state = _api.State;
        var cycle = _api.GetCurrentCycle();
        var todayKey = DateTime.Now.ToString("yyyy-MM-dd");
        var reduced = _api.Preferences.ReducedMotion;

        var cycleBtn = UiFactory.CreateButton($"ciclo: {cycle.Name} ▾", OpenCycleDialog);
        root.Children.Add(UiFactory.CreatePageHeader(
            "01", "overview", "visão geral",
            $"hoje · {DateTime.Now.ToString("dddd, dd/MM/yyyy", CultureInfo.GetCultureInfo("pt-BR"))}".ToLowerInvariant(),
            cycleBtn));

        // Celebração especial ao cruzar marcos de constância (5d, 10d, 21d, 30d)
        var streakInfo = TrainingEngine.CalculateStreakWithShields(state.History);
        var streak = streakInfo.ActiveStreak;
        var tier = ConstancyReliquary.EvaluateTier(streak);
        if (tier.Milestone >= 5 && tier.Milestone > _api.Preferences.LastCelebratedStreakMilestone)
        {
            if (_lastFanfarePlayedMilestone < tier.Milestone)
            {
                _lastFanfarePlayedMilestone = tier.Milestone;
                TonePlayer.PlayMilestoneFanfare(_api.Preferences.BeepVolume);
                ToastHub.Ok($"{tier.BadgeIcon} marco desbloqueado: {tier.Title}");
            }

            var celGrid = new Grid();
            celGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            celGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var celInfo = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            celInfo.Children.Add(new TextBlock
            {
                Text = $"{tier.BadgeIcon} conquista de constância · {streak} dias seguidos!",
                Foreground = tier.IsGoldTier ? UiFactory.Brush("WarnBrush") : UiFactory.Brush("AccentBrush"),
                FontWeight = FontWeights.Bold,
                FontSize = 13,
                Margin = new Thickness(0, 0, 0, 3)
            });
            celInfo.Children.Add(new TextBlock
            {
                Text = $"selo \"{tier.Title}\" desbloqueado no relicário — sua placa R agora brilha com aura 16-bit.",
                Style = UiFactory.StyleOf("SecondaryTextStyle")
            });
            celGrid.Children.Add(celInfo);

            var ackBtn = UiFactory.CreateButton("✓  receber selo", () =>
            {
                _api.Preferences.LastCelebratedStreakMilestone = tier.Milestone;
                _api.SavePreferences(_api.Preferences);
                Render();
            }, "PrimaryButtonStyle");
            ackBtn.Margin = new Thickness(14, 0, 0, 0);
            ackBtn.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(ackBtn, 1);
            celGrid.Children.Add(ackBtn);

            root.Children.Add(UiFactory.CreateCard(
                celGrid,
                margin: new Thickness(0, 0, 0, 14),
                borderBrush: tier.IsGoldTier ? UiFactory.Brush("WarnBrush") : UiFactory.Brush("AccentBrush"),
                tacticalCorners: true));
        }

        // Grade 2 colunas: 62% Banner Hero 16-bit | 38% Card Relicário de Constância
        var heroGrid = new Grid { Margin = new Thickness(0, 0, 0, 18) };
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62, GridUnitType.Star) });
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        heroGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(38, GridUnitType.Star) });

        // 1. Banner Hero 16-bit (Esquerda 62%)
        var suggested = cycle.Workouts.FirstOrDefault(w => w.Id == _selectedWorkoutId)
                        ?? TrainingEngine.SuggestWorkoutForToday(cycle);
        var workoutIdx = suggested is not null ? Math.Max(0, cycle.Workouts.FindIndex(w => w.Id == suggested.Id)) : 0;
        var doneToday = state.History.Any(h => h.Date == todayKey && h.CycleId == cycle.Id);

        var heroContainer = new Grid { MinHeight = 376 };
        var bannerCanvas = new PixelBannerCanvas(workoutIdx, reduced);
        heroContainer.Children.Add(bannerCanvas);
        heroContainer.MouseMove += (_, e) => bannerCanvas.SetPointerPosition(e.GetPosition(heroContainer));
        heroContainer.MouseLeave += (_, _) => bannerCanvas.SetPointerPosition(null);

        var heroOverlay = new Grid { Margin = new Thickness(28, 22, 28, 26) };
        heroOverlay.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        heroOverlay.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        heroOverlay.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Topo do Hero: Pílula Inversora estilo Omarchy (resumo operacional real)
        var cycleSessions = state.History.Count(h => h.CycleId == cycle.Id);
        var avgMin = suggested is not null ? EstimateWorkoutMinutes(suggested, state.History) : 0;
        var pillLabel = doneToday
            ? $"✓ treino concluído hoje  ·  ciclo {cycleSessions}/{cycle.Goal}  ·  {streak}d constância  →"
            : suggested is not null
                ? $"> ciclo {cycleSessions}/{cycle.Goal}  ·  {streak}d constância  ·  ~{avgMin} min  →"
                : $"> ciclo {cycleSessions}/{cycle.Goal}  ·  {streak}d constância  →";
        var statusPill = new Button
        {
            Content = pillLabel,
            Style = UiFactory.StyleOf("StatusPillButtonStyle"),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        statusPill.Click += (_, _) => _navigate("history");
        Grid.SetRow(statusPill, 0);
        heroOverlay.Children.Add(statusPill);

        // Centro do Hero: Wordmark 5-faixas ROUTINE + treino sugerido centralizado
        var centerSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 18) };
        var wordmark = new PixelWordmark(6.2)
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 16)
        };
        centerSp.Children.Add(wordmark);

        if (suggested is not null)
        {
            centerSp.Children.Add(new TextBlock
            {
                Text = suggested.Name.ToLowerInvariant(),
                FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("DisplayFont"),
                FontSize = 38,
                TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 0, 0, 6)
            });

            var metaLine = $"{suggested.Exercises.Count} exercícios · {suggested.Exercises.Sum(e => Math.Max(1, e.Sets))} séries · ~{avgMin} min · {(string.IsNullOrWhiteSpace(suggested.Schedule) ? "sem dias fixos" : suggested.Schedule.ToLowerInvariant())}";
            centerSp.Children.Add(new TextBlock
            {
                Text = metaLine,
                Style = UiFactory.StyleOf("SecondaryTextStyle"),
                HorizontalAlignment = HorizontalAlignment.Center,
                TextAlignment = TextAlignment.Center
            });
        }
        else
        {
            centerSp.Children.Add(new TextBlock
            {
                Text = "nenhum treino cadastrado neste ciclo.",
                Style = UiFactory.StyleOf("SecondaryTextStyle"),
                HorizontalAlignment = HorizontalAlignment.Center
            });
        }
        Grid.SetRow(centerSp, 1);
        heroOverlay.Children.Add(centerSp);

        // Rodapé do Hero (botões + seletor direto 01 · 02 · 03)
        var footerSp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (suggested is not null)
        {
            var startBtn = UiFactory.CreateButton("▶  treinar agora", () => _startWorkout(suggested), "PrimaryButtonStyle");
            startBtn.Padding = new Thickness(32, 13, 32, 13);
            startBtn.FontSize = 15;
            actions.Children.Add(startBtn);
        }
        else
        {
            actions.Children.Add(UiFactory.CreateButton("+ criar primeiro treino", () => _navigate("workouts"), "PrimaryButtonStyle"));
        }
        footerSp.Children.Add(actions);

        if (cycle.Workouts.Count > 1)
        {
            var selectorRow = new WrapPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 14, 0, 0)
            };
            for (var i = 0; i < cycle.Workouts.Count; i++)
            {
                var wItem = cycle.Workouts[i];
                var isCurrent = suggested is not null && wItem.Id == suggested.Id;
                var chip = UiFactory.CreateButton(
                    $"{i + 1:00}",
                    () => { _selectedWorkoutId = wItem.Id; Render(); },
                    isCurrent ? "PrimaryButtonStyle" : "TerminalButtonStyle");
                chip.Padding = new Thickness(13, 6, 13, 6);
                chip.FontSize = 12.5;
                chip.ToolTip = $"{wItem.Name} · preset {i + 1:00} ({PixelBannerCanvas.GetPresetLabel(i)})";
                chip.Margin = new Thickness(4, 0, 4, 4);
                selectorRow.Children.Add(chip);
            }
            footerSp.Children.Add(selectorRow);
        }
        Grid.SetRow(footerSp, 2);
        heroOverlay.Children.Add(footerSp);

        heroContainer.Children.Add(heroOverlay);

        var heroCard = new Border
        {
            Background = UiFactory.Brush("BgBrush"),
            BorderBrush = UiFactory.Brush("EdgeStrongBrush"),
            BorderThickness = new Thickness(1),
            SnapsToDevicePixels = true,
            Child = heroContainer
        };
        Grid.SetColumn(heroCard, 0);
        heroGrid.Children.Add(heroCard);

        // 2. Card Relicário de Constância (Direita 38%, heatmap clicável)
        var reliquary = ConstancyReliquary.Create(state, cycle, reduced, () => _navigate("settings"), OpenDaySummaryModal, () => _navigate("profile"));
        Grid.SetColumn(reliquary, 2);
        heroGrid.Children.Add(reliquary);

        root.Children.Add(heroGrid);

        // 3. Rastreador Animado 16-bit de Hidratação
        _hydrationWidget = new HydrationWidget(_api, todayKey, compact: false, _showModal, _closeModal);
        root.Children.Add(_hydrationWidget);

        // 4. Acessos Rápidos (3 colunas simétricas)
        state.Diary.TryGetValue(todayKey, out var todayDiary);
        var diaryStatus = todayDiary?.Status == "complete" ? "finalizado hoje" : (todayDiary is not null ? "rascunho salvo" : "em aberto hoje");

        var lane1 = BuildLane("diário alimentar", diaryStatus, "abrir diário", () => _navigate("diary"));
        var lane2 = BuildLane("relatórios & evolução", $"{state.History.Count} sessões registradas", "ver relatórios", () => _navigate("report"));
        var lane3 = BuildLane("usar no celular", "pareamento via qr na rede local", "abrir painel", () => _navigate("mobile"));

        root.Children.Add(UiFactory.CreateUniformRow(lane1, lane2, lane3));

        Content = scroller;
    }

    private static Border BuildLane(string title, string sub, string cta, Action onClick)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock
        {
            Text = $"> {title}",
            Style = UiFactory.StyleOf("EyebrowStyle"),
            Margin = new Thickness(0, 0, 0, 6)
        });
        sp.Children.Add(new TextBlock
        {
            Text = sub,
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            Margin = new Thickness(0, 0, 0, 14)
        });
        var btn = UiFactory.CreateButton(cta, onClick);
        btn.HorizontalAlignment = HorizontalAlignment.Stretch;
        sp.Children.Add(btn);
        return UiFactory.CreateCard(sp, margin: new Thickness(0), tacticalCorners: true);
    }

    private void OpenDaySummaryModal(string dateKey, List<HistoryEntry> entries)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock
        {
            Text = $"> registros de {TrainingEngine.FormatDateBr(dateKey)}",
            Style = UiFactory.StyleOf("SectionTitleStyle"),
            Margin = new Thickness(0, 0, 0, 12)
        });

        foreach (var h in entries)
        {
            var timeStr = TrainingEngine.FormatTimeOfDay(h.Started);
            var durStr = TrainingEngine.FormatDurationHuman(h.Duration);
            var timeBadge = string.IsNullOrEmpty(timeStr) ? "" : $" · {timeStr}";
            sp.Children.Add(new TextBlock
            {
                Text = $"[{h.WorkoutName.ToLowerInvariant()}{timeBadge}]  ·  {h.Results.Count} séries · {durStr}",
                Foreground = UiFactory.Brush("AccentBrush"),
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 6)
            });
            foreach (var grp in h.Results.GroupBy(r => r.Name))
            {
                var vals = string.Join(" · ", grp.Select(r => $"{r.Actual}{(r.Type == "time" ? "s" : "")}"));
                sp.Children.Add(new TextBlock
                {
                    Text = $"  • {grp.Key}: {vals}",
                    Style = UiFactory.StyleOf("SecondaryTextStyle"),
                    Margin = new Thickness(0, 0, 0, 3)
                });
            }
            if (!string.IsNullOrWhiteSpace(h.Notes))
                sp.Children.Add(new TextBlock { Text = $"  > {h.Notes}", Style = UiFactory.StyleOf("EyebrowStyle"), Margin = new Thickness(0, 4, 0, 10) });
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var goEvo = UiFactory.CreateButton("ver evolução →", () => { _closeModal(); _navigate("history"); });
        goEvo.Margin = new Thickness(0, 0, 8, 0);
        var close = UiFactory.CreateButton("fechar", _closeModal, "PrimaryButtonStyle");
        row.Children.Add(goEvo);
        row.Children.Add(close);
        sp.Children.Add(row);
        _showModal(sp);
    }

    private void OpenCycleDialog()
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock
        {
            Text = "> gerenciar ciclos",
            Style = UiFactory.StyleOf("SectionTitleStyle"),
            Margin = new Thickness(0, 0, 0, 12)
        });

        var current = _api.GetCurrentCycle();
        foreach (var c in _api.State.Cycles)
        {
            var isCurrent = c.Id == current.Id;
            var btn = UiFactory.CreateButton(
                $"{(isCurrent ? "[ativo] " : "")}{c.Name} ({_api.State.History.Count(h => h.CycleId == c.Id)}/{c.Goal})",
                async () =>
                {
                    var next = _api.CloneState();
                    next.CurrentCycle = c.Id;
                    _closeModal();
                    await _api.SaveStateAsync(next);
                },
                isCurrent ? "PrimaryButtonStyle" : "TerminalButtonStyle");
            btn.HorizontalAlignment = HorizontalAlignment.Stretch;
            btn.Margin = new Thickness(0, 0, 0, 6);
            sp.Children.Add(btn);
        }

        var nameBox = new TextBox { Text = $"Ciclo {_api.State.Cycles.Count + 1}" };
        var goalBox = new TextBox { Text = "30" };
        sp.Children.Add(new Border { Height = 1, Background = UiFactory.Brush("EdgeBrush"), Margin = new Thickness(0, 10, 0, 12) });
        sp.Children.Add(UiFactory.CreateLabeledField("novo ciclo (clona treinos atuais)", nameBox));
        sp.Children.Add(UiFactory.CreateLabeledField("meta de sessões", goalBox));

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = UiFactory.CreateButton("fechar", _closeModal);
        cancel.Margin = new Thickness(0, 0, 8, 0);
        var create = UiFactory.CreateButton("+ criar ciclo", async () =>
        {
            var name = nameBox.Text.Trim();
            if (string.IsNullOrEmpty(name)) return;
            var goal = int.TryParse(goalBox.Text.Trim(), out var g) && g >= 1 && g <= 999 ? g : 30;
            var next = _api.CloneState();
            var src = next.Cycles.First(x => x.Id == next.CurrentCycle);
            var newId = $"cycle-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
            next.Cycles.Add(new CycleData
            {
                Id = newId,
                Name = name,
                Goal = goal,
                Start = DateTime.Now.ToString("yyyy-MM-dd"),
                Workouts = src.Workouts.Select(w => new WorkoutData
                {
                    Id = $"w-{Guid.NewGuid():N}"[..10],
                    Name = w.Name,
                    Schedule = w.Schedule,
                    Exercises = w.Exercises.Select(e => new ExerciseData
                    {
                        Id = $"ex-{Guid.NewGuid():N}"[..10],
                        Name = e.Name,
                        Block = e.Block,
                        Type = e.Type,
                        Target = e.Target,
                        Sets = e.Sets,
                        AutoSeconds = e.AutoSeconds,
                        Rest = e.Rest
                    }).ToList()
                }).ToList()
            });
            next.CurrentCycle = newId;
            _closeModal();
            await _api.SaveStateAsync(next);
        }, "PrimaryButtonStyle");
        row.Children.Add(cancel);
        row.Children.Add(create);
        sp.Children.Add(row);

        _showModal(sp);
    }

    private static int EstimateWorkoutMinutes(WorkoutData workout, List<HistoryEntry> history)
    {
        var targetName = (workout.Name ?? "").Trim().ToLowerInvariant();
        var matches = history
            .Where(h => h.Duration > 0 &&
                        (string.Equals(h.Workout?.Id, workout.Id, StringComparison.OrdinalIgnoreCase) ||
                         (!string.IsNullOrEmpty(targetName) &&
                          string.Equals((h.Workout?.Name ?? "").Trim(), targetName, StringComparison.OrdinalIgnoreCase))))
            .ToList();
        if (matches.Count > 0)
            return Math.Max(1, (int)Math.Round(matches.Average(h => h.Duration) / 60.0));

        var totalSec = 0;
        foreach (var e in workout.Exercises)
        {
            var sets = Math.Max(1, e.Sets);
            var workSec = string.Equals(e.Type, "time", StringComparison.OrdinalIgnoreCase)
                ? ExtractTargetSeconds(e.Target)
                : 35;
            var restSec = Math.Max(0, e.Rest);
            totalSec += sets * (workSec + restSec);
        }
        return Math.Max(1, (int)Math.Round(totalSec / 60.0));
    }

    private static int ExtractTargetSeconds(string? target)
    {
        if (string.IsNullOrWhiteSpace(target)) return 30;
        var matches = System.Text.RegularExpressions.Regex.Matches(target, @"\d+");
        if (matches.Count > 0 && int.TryParse(matches[^1].Value, out var sec) && sec >= 10)
            return sec;
        return 30;
    }
}
