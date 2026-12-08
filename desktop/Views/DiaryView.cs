using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using RoutineDesktop.Controls;
using RoutineDesktop.Models;
using RoutineDesktop.Services;

namespace RoutineDesktop.Views;

/// <summary>
/// Diário Alimentar — Painel Tático em 2 Colunas (sem favoritos):
/// - Faixa rápida dos últimos 7 dias com indicador de status (● finalizado / ◐ rascunho / ○ aberto)
/// - Coluna esquerda: 5 blocos compactos de refeição com indicador [✓]/[ ] ao vivo e "copiar de ontem"
/// - Coluna direita: resumo fixo do dia, metas em chips clicáveis e ações finalizar / copiar p/ IA.
/// </summary>
public sealed class DiaryView : UserControl
{
    private static readonly string[] MealNames =
    [
        "Café da Manhã",
        "Almoço",
        "Café da Tarde",
        "Janta",
        "Lanches/Doces extras"
    ];

    private static readonly CultureInfo PtBr = new("pt-BR");

    private readonly RoutineApiClient _api;
    private readonly Action<UIElement> _showModal;
    private readonly Action _closeModal;
    private readonly DispatcherTimer _autosaveTimer;

    private DateOnly _selectedDate = DateOnly.FromDateTime(DateTime.Now);
    private readonly Dictionary<string, TextBox> _mealInputs = [];
    private readonly Dictionary<string, TextBlock> _mealCheckLabels = [];
    private readonly Dictionary<string, Border> _mealCards = [];
    private readonly Dictionary<string, bool> _goalStates = [];
    private readonly List<Border> _progressSegments = [];

    private TextBlock? _statusHint;
    private TextBlock? _summaryPctText;
    private TextBlock? _summaryCountsText;
    private TextBlock? _dayStatusBadgeText;
    private Border? _dayStatusBadge;
    private string _currentStatus = "";
    private bool _savingSelf;
    private int _lastSelfSavedRevision = -1;

    public DiaryView(RoutineApiClient api, Action<UIElement> showModal, Action closeModal)
    {
        _api = api;
        _showModal = showModal;
        _closeModal = closeModal;

        _autosaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1400) };
        _autosaveTimer.Tick += async (_, _) =>
        {
            _autosaveTimer.Stop();
            await SaveEntryAsync(_currentStatus == "complete" ? "complete" : "draft");
        };

        Unloaded += (_, _) => FlushPendingSave();

        Render();
    }

    public void FlushPendingSave()
    {
        if (!_autosaveTimer.IsEnabled) return;
        _autosaveTimer.Stop();
        _ = SaveEntryAsync(_currentStatus == "complete" ? "complete" : "draft");
    }

    public void HandleExternalStateChanged()
    {
        if (_savingSelf || _api.Revision == _lastSelfSavedRevision) return;
        if (_autosaveTimer.IsEnabled || _mealInputs.Values.Any(tb => tb.IsKeyboardFocused))
        {
            ToastHub.Ok("dados atualizados externamente · seu texto foi preservado");
            return;
        }
        Render();
    }

    private void SwitchDate(DateOnly nextDate)
    {
        if (nextDate == _selectedDate) return;
        FlushPendingSave();
        _selectedDate = nextDate;
        Render();
    }

    private string DateKey => _selectedDate.ToString("yyyy-MM-dd");
    private string YesterdayKey => _selectedDate.AddDays(-1).ToString("yyyy-MM-dd");

    private void Render()
    {
        _autosaveTimer.Stop();
        _mealInputs.Clear();
        _mealCheckLabels.Clear();
        _mealCards.Clear();
        _goalStates.Clear();
        _progressSegments.Clear();

        var scroller = UiFactory.CreateCenteredPage(out var root, maxWidth: 1280);
        _api.State.Diary.TryGetValue(DateKey, out var entry);
        entry ??= new DiaryEntry();
        _api.State.Diary.TryGetValue(YesterdayKey, out var yesterdayEntry);
        _currentStatus = entry.Status ?? "";

        foreach (var g in _api.State.Goals)
        {
            _goalStates[g.Id] = entry.Checks.TryGetValue(g.Id, out var c) && c;
        }

        // Cabeçalho com navegação de data
        var navRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var prevBtn = UiFactory.CreateButton("←", () => SwitchDate(_selectedDate.AddDays(-1)));
        var todayBtn = UiFactory.CreateButton("hoje", () => SwitchDate(DateOnly.FromDateTime(DateTime.Now)));
        var nextBtn = UiFactory.CreateButton("→", () => SwitchDate(_selectedDate.AddDays(1)));
        todayBtn.Margin = new Thickness(6, 0, 6, 0);
        navRow.Children.Add(prevBtn);
        navRow.Children.Add(todayBtn);
        navRow.Children.Add(nextBtn);

        var dayLabel = _selectedDate.ToDateTime(TimeOnly.MinValue).ToString("dddd, dd/MM/yyyy", PtBr).ToLowerInvariant();
        root.Children.Add(UiFactory.CreatePageHeader(
            "03", "diary", "diário alimentar",
            dayLabel,
            navRow));

        // Faixa dos últimos 7 dias (acesso instantâneo com indicador visual de completude)
        root.Children.Add(BuildWeekStrip());

        // Grade tática em 2 colunas: Esquerda (Refeições *) | Direita (Resumo + Metas 360px)
        var mainGrid = new Grid();
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        mainGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });

        // COLUNA ESQUERDA: 5 refeições compactas
        var leftStack = new StackPanel();
        var leftHead = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        leftHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        leftHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        leftHead.Children.Add(new TextBlock
        {
            Text = "> registro das 5 refeições",
            Style = UiFactory.StyleOf("EyebrowStyle"),
            VerticalAlignment = VerticalAlignment.Center
        });

        var hasYesterdayMeals = yesterdayEntry is not null &&
            MealNames.Any(m => yesterdayEntry.Meals.TryGetValue(m, out var yv) && !string.IsNullOrWhiteSpace(yv));
        if (hasYesterdayMeals)
        {
            var copyAllBtn = UiFactory.CreateButton("↳ copiar de ontem", () => CopyAllFromYesterday(yesterdayEntry!));
            copyAllBtn.Padding = new Thickness(10, 4, 10, 4);
            copyAllBtn.FontSize = 11;
            Grid.SetColumn(copyAllBtn, 1);
            leftHead.Children.Add(copyAllBtn);
        }
        leftStack.Children.Add(leftHead);

        for (var i = 0; i < MealNames.Length; i++)
        {
            var meal = MealNames[i];
            entry.Meals.TryGetValue(meal, out var mealText);
            string? yText = null;
            yesterdayEntry?.Meals.TryGetValue(meal, out yText);
            leftStack.Children.Add(BuildMealBlock(i + 1, meal, mealText ?? "", yText));
        }
        Grid.SetColumn(leftStack, 0);
        mainGrid.Children.Add(leftStack);

        // COLUNA DIREITA: Resumo Fixo + Metas Clicáveis
        var rightStack = new StackPanel { VerticalAlignment = VerticalAlignment.Top };
        rightStack.Children.Add(BuildSummaryCard());
        rightStack.Children.Add(BuildGoalsCard());
        Grid.SetColumn(rightStack, 2);
        mainGrid.Children.Add(rightStack);

        root.Children.Add(mainGrid);

        RefreshLiveIndicators();
        Content = scroller;
    }

    private Border BuildWeekStrip()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var stripGrid = new Grid();
        for (var i = 0; i < 7; i++)
        {
            stripGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var day = today.AddDays(-(6 - i));
            var key = day.ToString("yyyy-MM-dd");
            var isSelected = day == _selectedDate;
            _api.State.Diary.TryGetValue(key, out var dEntry);

            var hasContent = dEntry is not null &&
                (dEntry.Meals.Values.Any(v => !string.IsNullOrWhiteSpace(v)) || dEntry.Checks.Values.Any(c => c));
            var isDone = dEntry?.Status == "complete";
            var dot = isDone ? "●" : (hasContent ? "◐" : "○");
            var dotBrush = isSelected
                ? UiFactory.Brush("AccentInkBrush")
                : (isDone ? UiFactory.Brush("AccentBrush") : (hasContent ? UiFactory.Brush("WarnBrush") : UiFactory.Brush("MetaBrush")));

            var dow = day.ToDateTime(TimeOnly.MinValue).ToString("ddd", PtBr).TrimEnd('.').ToLowerInvariant();
            var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            sp.Children.Add(new TextBlock
            {
                Text = $"{dot} ",
                Foreground = dotBrush,
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center
            });
            sp.Children.Add(new TextBlock
            {
                Text = $"{dow} {day:dd/MM}",
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center
            });

            var btn = new Button
            {
                Content = sp,
                Style = UiFactory.StyleOf(isSelected ? "PrimaryButtonStyle" : "TerminalButtonStyle"),
                Padding = new Thickness(6, 5, 6, 5),
                Margin = new Thickness(i == 0 ? 0 : 6, 0, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            btn.Click += (_, _) => SwitchDate(day);
            Grid.SetColumn(btn, i);
            stripGrid.Children.Add(btn);
        }

        return UiFactory.CreateCard(stripGrid, margin: new Thickness(0, 0, 0, 14), tacticalCorners: true);
    }

    private Border BuildMealBlock(int index, string meal, string text, string? yesterdayText)
    {
        var filled = !string.IsNullOrWhiteSpace(text);

        var sp = new StackPanel();
        var head = new Grid { Margin = new Thickness(0, 0, 0, 7) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var checkLbl = new TextBlock
        {
            Text = filled ? "[✓]" : "[ ]",
            Foreground = filled ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("MetaBrush"),
            FontWeight = FontWeights.Bold,
            FontSize = 12,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        _mealCheckLabels[meal] = checkLbl;
        titleRow.Children.Add(checkLbl);

        titleRow.Children.Add(new TextBlock
        {
            Text = $"{index:00} · {meal.ToLowerInvariant()}",
            Foreground = UiFactory.Brush("TextBrush"),
            FontWeight = FontWeights.SemiBold,
            FontSize = 12.5,
            VerticalAlignment = VerticalAlignment.Center
        });
        head.Children.Add(titleRow);

        var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (!string.IsNullOrWhiteSpace(yesterdayText))
        {
            var copyOne = UiFactory.CreateButton("copiar de ontem", () =>
            {
                _mealInputs[meal].Text = yesterdayText!;
                ToastHub.Ok($"{meal.ToLowerInvariant()} copiado de ontem");
            });
            copyOne.Padding = new Thickness(8, 2, 8, 2);
            copyOne.FontSize = 10.5;
            tools.Children.Add(copyOne);
        }
        Grid.SetColumn(tools, 1);
        head.Children.Add(tools);
        sp.Children.Add(head);

        var tb = new TextBox
        {
            Text = text,
            AcceptsReturn = true,
            VerticalContentAlignment = VerticalAlignment.Top,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 66,
            MaxHeight = 160,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        tb.TextChanged += (_, _) =>
        {
            ScheduleAutosave();
            RefreshLiveIndicators();
        };
        _mealInputs[meal] = tb;
        sp.Children.Add(tb);

        var card = new Border
        {
            Background = UiFactory.Brush("SurfaceBrush"),
            BorderBrush = filled ? UiFactory.Brush("AccentDimBrush") : UiFactory.Brush("EdgeBrush"),
            BorderThickness = new Thickness(2, 1, 1, 1),
            Padding = new Thickness(14, 11, 14, 12),
            Margin = new Thickness(0, 0, 0, 10),
            SnapsToDevicePixels = true,
            Child = sp
        };
        _mealCards[meal] = card;
        return card;
    }

    private Border BuildSummaryCard()
    {
        var sp = new StackPanel();

        var head = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        head.Children.Add(new TextBlock
        {
            Text = "> resumo do dia",
            Style = UiFactory.StyleOf("EyebrowStyle"),
            VerticalAlignment = VerticalAlignment.Center
        });

        _dayStatusBadgeText = new TextBlock { FontSize = 10.5, FontWeight = FontWeights.Bold };
        _dayStatusBadge = new Border
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(7, 2, 7, 2),
            Child = _dayStatusBadgeText
        };
        Grid.SetColumn(_dayStatusBadge, 1);
        head.Children.Add(_dayStatusBadge);
        sp.Children.Add(head);

        // Percentual grande + contadores ao vivo
        var metricRow = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        metricRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        metricRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _summaryPctText = new TextBlock
        {
            Text = "0%",
            FontFamily = (System.Windows.Media.FontFamily)Application.Current.FindResource("DisplayFont"),
            FontSize = 40,
            Foreground = UiFactory.Brush("AccentBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0)
        };
        metricRow.Children.Add(_summaryPctText);

        _summaryCountsText = new TextBlock
        {
            Style = UiFactory.StyleOf("SecondaryTextStyle"),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(_summaryCountsText, 1);
        metricRow.Children.Add(_summaryCountsText);
        sp.Children.Add(metricRow);

        // Barra segmentada de 5 refeições
        var segGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        for (var i = 0; i < MealNames.Length; i++)
        {
            segGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var seg = new Border
            {
                Height = 7,
                Margin = new Thickness(i == 0 ? 0 : 4, 0, 0, 0),
                BorderThickness = new Thickness(1),
                SnapsToDevicePixels = true
            };
            Grid.SetColumn(seg, i);
            segGrid.Children.Add(seg);
            _progressSegments.Add(seg);
        }
        sp.Children.Add(segGrid);

        // Ações empilhadas (limpas e diretas)
        var finishBtn = UiFactory.CreateButton("✓  finalizar diário", async () =>
        {
            _currentStatus = "complete";
            await SaveEntryAsync("complete");
            ToastHub.Ok("diário finalizado");
            Render();
        }, "PrimaryButtonStyle");
        finishBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        finishBtn.Margin = new Thickness(0, 0, 0, 8);
        sp.Children.Add(finishBtn);

        var copyAiBtn = UiFactory.CreateButton("copiar markdown p/ ia ↗", CopyMarkdown);
        copyAiBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        copyAiBtn.Margin = new Thickness(0, 0, 0, 8);
        sp.Children.Add(copyAiBtn);

        var draftBtn = UiFactory.CreateButton("salvar rascunho", async () =>
        {
            _currentStatus = "draft";
            await SaveEntryAsync("draft");
            ToastHub.Ok("rascunho salvo");
        });
        draftBtn.HorizontalAlignment = HorizontalAlignment.Stretch;
        draftBtn.Margin = new Thickness(0, 0, 0, 10);
        sp.Children.Add(draftBtn);

        _statusHint = new TextBlock
        {
            Text = "autosave ativo",
            Style = UiFactory.StyleOf("EyebrowStyle"),
            HorizontalAlignment = HorizontalAlignment.Center
        };
        sp.Children.Add(_statusHint);

        return UiFactory.CreateCard(sp, margin: new Thickness(0, 0, 0, 12), tacticalCorners: true);
    }

    private Border BuildGoalsCard()
    {
        var sp = new StackPanel();
        var head = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        head.Children.Add(new TextBlock
        {
            Text = "> metas do dia",
            Style = UiFactory.StyleOf("EyebrowStyle"),
            VerticalAlignment = VerticalAlignment.Center
        });
        var editBtn = UiFactory.CreateButton("editar", OpenGoalsEditor);
        editBtn.Padding = new Thickness(8, 3, 8, 3);
        editBtn.FontSize = 10.5;
        Grid.SetColumn(editBtn, 1);
        head.Children.Add(editBtn);
        sp.Children.Add(head);

        if (_api.State.Goals.Count == 0)
        {
            sp.Children.Add(new TextBlock
            {
                Text = "nenhuma meta cadastrada. clique em editar para adicionar.",
                Style = UiFactory.StyleOf("SecondaryTextStyle")
            });
        }
        else
        {
            foreach (var g in _api.State.Goals)
            {
                var goal = g;
                sp.Children.Add(BuildGoalChip(goal));
            }
        }

        return UiFactory.CreateCard(sp, margin: new Thickness(0), tacticalCorners: true);
    }

    private Border BuildGoalChip(GoalData goal)
    {
        var mark = new TextBlock
        {
            FontWeight = FontWeights.Bold,
            FontSize = 12,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var label = new TextBlock
        {
            Text = goal.Name,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(mark);
        Grid.SetColumn(label, 1);
        row.Children.Add(label);

        var chip = new Border
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8, 10, 8),
            Margin = new Thickness(0, 0, 0, 7),
            Cursor = Cursors.Hand,
            SnapsToDevicePixels = true,
            Child = row
        };

        void ApplyVisual()
        {
            var active = _goalStates.TryGetValue(goal.Id, out var v) && v;
            chip.Background = active ? UiFactory.Brush("AccentSurfaceBrush") : UiFactory.Brush("BgDeepBrush");
            chip.BorderBrush = active ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("EdgeStrongBrush");
            mark.Text = active ? "[✓]" : "[ ]";
            mark.Foreground = active ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("MetaBrush");
            label.Foreground = active ? UiFactory.Brush("TextBrush") : UiFactory.Brush("SecondaryBrush");
        }

        ApplyVisual();

        chip.MouseEnter += (_, _) =>
        {
            var active = _goalStates.TryGetValue(goal.Id, out var v) && v;
            chip.BorderBrush = active ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("TextBrush");
        };
        chip.MouseLeave += (_, _) => ApplyVisual();
        chip.MouseLeftButtonUp += (_, _) =>
        {
            _goalStates[goal.Id] = !(_goalStates.TryGetValue(goal.Id, out var cur) && cur);
            ApplyVisual();
            ScheduleAutosave();
            RefreshLiveIndicators();
        };

        return chip;
    }

    private void ScheduleAutosave()
    {
        _autosaveTimer.Stop();
        _autosaveTimer.Start();
        if (_statusHint is not null) _statusHint.Text = "editando... (autosave)";
    }

    private void RefreshLiveIndicators()
    {
        var filledMeals = 0;
        for (var i = 0; i < MealNames.Length; i++)
        {
            var meal = MealNames[i];
            var hasText = _mealInputs.TryGetValue(meal, out var tb) && !string.IsNullOrWhiteSpace(tb.Text);
            if (hasText) filledMeals++;

            if (_mealCheckLabels.TryGetValue(meal, out var lbl))
            {
                lbl.Text = hasText ? "[✓]" : "[ ]";
                lbl.Foreground = hasText ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("MetaBrush");
            }
            if (_mealCards.TryGetValue(meal, out var card))
            {
                card.BorderBrush = hasText ? UiFactory.Brush("AccentDimBrush") : UiFactory.Brush("EdgeBrush");
            }
        }

        var doneGoals = _api.State.Goals.Count(g => _goalStates.TryGetValue(g.Id, out var v) && v);
        var pct = (int)Math.Round(filledMeals * 100.0 / MealNames.Length);

        if (_summaryPctText is not null) _summaryPctText.Text = $"{pct}%";
        if (_summaryCountsText is not null)
            _summaryCountsText.Text = $"{filledMeals}/{MealNames.Length} refeições\n{doneGoals}/{_api.State.Goals.Count} metas";

        for (var i = 0; i < _progressSegments.Count; i++)
        {
            var lit = i < filledMeals;
            _progressSegments[i].Background = lit ? UiFactory.Brush("AccentBrush") : UiFactory.Brush("BgDeepBrush");
            _progressSegments[i].BorderBrush = lit ? UiFactory.Brush("AccentDimBrush") : UiFactory.Brush("EdgeBrush");
        }

        if (_dayStatusBadge is not null && _dayStatusBadgeText is not null)
        {
            if (_currentStatus == "complete")
            {
                _dayStatusBadge.Background = UiFactory.Brush("AccentSurfaceBrush");
                _dayStatusBadge.BorderBrush = UiFactory.Brush("AccentBrush");
                _dayStatusBadgeText.Foreground = UiFactory.Brush("AccentBrush");
                _dayStatusBadgeText.Text = "finalizado";
            }
            else if (_currentStatus == "draft" || filledMeals > 0 || doneGoals > 0)
            {
                _dayStatusBadge.Background = UiFactory.Brush("WarnSurfaceBrush");
                _dayStatusBadge.BorderBrush = UiFactory.Brush("WarnBrush");
                _dayStatusBadgeText.Foreground = UiFactory.Brush("WarnBrush");
                _dayStatusBadgeText.Text = "rascunho";
            }
            else
            {
                _dayStatusBadge.Background = UiFactory.Brush("BgDeepBrush");
                _dayStatusBadge.BorderBrush = UiFactory.Brush("EdgeStrongBrush");
                _dayStatusBadgeText.Foreground = UiFactory.Brush("SecondaryBrush");
                _dayStatusBadgeText.Text = "em aberto";
            }
        }
    }

    private void CopyAllFromYesterday(DiaryEntry yesterday)
    {
        var copied = 0;
        foreach (var meal in MealNames)
        {
            if (yesterday.Meals.TryGetValue(meal, out var yText) && !string.IsNullOrWhiteSpace(yText) &&
                _mealInputs.TryGetValue(meal, out var tb) && string.IsNullOrWhiteSpace(tb.Text))
            {
                tb.Text = yText;
                copied++;
            }
        }
        if (copied == 0)
        {
            foreach (var meal in MealNames)
            {
                if (yesterday.Meals.TryGetValue(meal, out var yText) && !string.IsNullOrWhiteSpace(yText) &&
                    _mealInputs.TryGetValue(meal, out var tb))
                {
                    tb.Text = yText;
                    copied++;
                }
            }
        }
        ToastHub.Ok(copied > 0 ? $"{copied} refeições copiadas de ontem" : "ontem não tinha refeições registradas");
    }

    private DiaryEntry CollectCurrentEntry(string status)
    {
        var entry = new DiaryEntry
        {
            Status = status,
            UpdatedAt = DateTimeOffset.UtcNow.ToString("O")
        };
        foreach (var (meal, tb) in _mealInputs)
            entry.Meals[meal] = tb.Text.Trim();
        foreach (var g in _api.State.Goals)
        {
            entry.GoalNames[g.Id] = g.Name;
            entry.Checks[g.Id] = _goalStates.TryGetValue(g.Id, out var v) && v;
        }
        return entry;
    }

    private async Task SaveEntryAsync(string status)
    {
        var targetDateKey = DateKey;
        var entry = CollectCurrentEntry(status);
        var next = _api.CloneState();
        next.Diary[targetDateKey] = entry;
        _savingSelf = true;
        try
        {
            var ok = await _api.SaveStateAsync(next);
            if (ok) _lastSelfSavedRevision = _api.Revision;
            if (targetDateKey == DateKey)
            {
                _currentStatus = status;
                RefreshLiveIndicators();
                if (_statusHint is not null)
                    _statusHint.Text = ok ? $"salvo às {DateTime.Now:HH:mm:ss}" : "salvo localmente (aguardando sync)";
            }
        }
        finally
        {
            _savingSelf = false;
        }
    }

    private void CopyMarkdown()
    {
        var md = TrainingEngine.BuildDiaryMarkdown(DateKey, CollectCurrentEntry(_currentStatus == "complete" ? "complete" : "draft"), _api.State.Goals);
        if (UiFactory.TryCopyToClipboard(md))
        {
            if (_statusHint is not null) _statusHint.Text = "markdown copiado!";
            ToastHub.Ok("markdown do diário copiado");
        }
        else
        {
            ToastHub.Warn("não foi possível acessar a área de transferência");
        }
    }

    private void OpenGoalsEditor()
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = "> personalizar metas diárias", Style = UiFactory.StyleOf("SectionTitleStyle"), Margin = new Thickness(0, 0, 0, 8) });
        sp.Children.Add(new TextBlock { Text = "uma meta por linha:", Style = UiFactory.StyleOf("SecondaryTextStyle"), Margin = new Thickness(0, 0, 0, 8) });
        var tb = new TextBox
        {
            AcceptsReturn = true,
            VerticalContentAlignment = VerticalAlignment.Top,
            Height = 160,
            Text = string.Join(Environment.NewLine, _api.State.Goals.Select(g => g.Name))
        };
        sp.Children.Add(tb);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        var cancel = UiFactory.CreateButton("cancelar", _closeModal);
        cancel.Margin = new Thickness(0, 0, 8, 0);
        var save = UiFactory.CreateButton("salvar metas", async () =>
        {
            var lines = tb.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var next = _api.CloneState();
            next.Goals = lines.Select((name, i) => new GoalData { Id = $"g-{i + 1}-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}", Name = name }).ToList();
            _closeModal();
            await _api.SaveStateAsync(next);
            Render();
        }, "PrimaryButtonStyle");
        row.Children.Add(cancel);
        row.Children.Add(save);
        sp.Children.Add(row);
        _showModal(sp);
    }
}
