using System.Windows;
using System.Windows.Controls;
using RoutineDesktop.Controls;
using RoutineDesktop.Models;
using RoutineDesktop.Services;

namespace RoutineDesktop.Views;

public sealed class WorkoutsView : UserControl
{
    private readonly RoutineApiClient _api;
    private readonly Action<WorkoutData> _startWorkout;
    private readonly Action<UIElement> _showModal;
    private readonly Action _closeModal;

    private WorkoutData? _editingWorkout;
    private bool _isNewWorkout;
    private readonly HashSet<string> _collapsedWorkouts = [];

    private static readonly (string Label, string Full)[] WeekDays =
    [
        ("seg", "Segunda"), ("ter", "Terça"), ("qua", "Quarta"),
        ("qui", "Quinta"), ("sex", "Sexta"), ("sab", "Sábado"), ("dom", "Domingo")
    ];

    public WorkoutsView(
        RoutineApiClient api,
        Action<WorkoutData> startWorkout,
        Action<UIElement> showModal,
        Action closeModal)
    {
        _api = api;
        _startWorkout = startWorkout;
        _showModal = showModal;
        _closeModal = closeModal;
        Render();
    }

    private void Render()
    {
        if (_editingWorkout is not null)
        {
            RenderEditor();
            return;
        }

        var scroller = UiFactory.CreateCenteredPage(out var root);
        var cycle = _api.GetCurrentCycle();

        var newBtn = UiFactory.CreateButton("+ novo treino", () =>
        {
            _isNewWorkout = true;
            _editingWorkout = new WorkoutData
            {
                Id = $"w-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
                Name = "",
                Schedule = "",
                Exercises = [new ExerciseData { Id = $"ex-{Guid.NewGuid():N}"[..10], Name = "", Block = "Força", Type = "reps", Target = "10", Sets = 3, Rest = 60 }]
            };
            Render();
        }, "PrimaryButtonStyle");

        root.Children.Add(UiFactory.CreatePageHeader(
            "02", "workouts", "meus treinos",
            $"ciclo ativo: {cycle.Name.ToLowerInvariant()} · {cycle.Workouts.Count} treino(s)",
            newBtn));

        if (cycle.Workouts.Count == 0)
        {
            var empty = new TextBlock
            {
                Text = "nenhum treino cadastrado neste ciclo. clique em '+ novo treino' para criar o primeiro.",
                Style = UiFactory.StyleOf("SecondaryTextStyle"),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            root.Children.Add(UiFactory.CreateCard(empty));
        }

        foreach (var w in cycle.Workouts)
        {
            var sp = new StackPanel();
            var top = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var titleSp = new StackPanel();
            titleSp.Children.Add(new TextBlock
            {
                Text = w.Name.ToLowerInvariant(),
                Style = UiFactory.StyleOf("SectionTitleStyle")
            });
            titleSp.Children.Add(new TextBlock
            {
                Text = $"{w.Exercises.Count} exercícios · {w.Exercises.Sum(e => Math.Max(1, e.Sets))} séries · {(string.IsNullOrWhiteSpace(w.Schedule) ? "sem agenda fixa" : w.Schedule.ToLowerInvariant())}",
                Style = UiFactory.StyleOf("EyebrowStyle"),
                Margin = new Thickness(0, 3, 0, 0)
            });
            top.Children.Add(titleSp);

            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var isCollapsed = _collapsedWorkouts.Contains(w.Id);
            var toggleSeqBtn = UiFactory.CreateButton(isCollapsed ? "ver lista ▾" : "recolher ▴", () =>
            {
                if (_collapsedWorkouts.Contains(w.Id)) _collapsedWorkouts.Remove(w.Id);
                else _collapsedWorkouts.Add(w.Id);
                Render();
            });
            var trainBtn = UiFactory.CreateButton("▶ treinar", () => _startWorkout(w), "PrimaryButtonStyle");
            var editBtn = UiFactory.CreateButton("editar", () =>
            {
                _isNewWorkout = false;
                _editingWorkout = CloneWorkout(w);
                Render();
            });
            var delBtn = UiFactory.CreateButton("excluir", () => ConfirmDelete(w), "DangerButtonStyle");
            trainBtn.Margin = new Thickness(8, 0, 0, 0);
            editBtn.Margin = new Thickness(8, 0, 0, 0);
            delBtn.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(toggleSeqBtn);
            actions.Children.Add(trainBtn);
            actions.Children.Add(editBtn);
            actions.Children.Add(delBtn);
            Grid.SetColumn(actions, 1);
            top.Children.Add(actions);
            sp.Children.Add(top);

            if (!isCollapsed)
            {
                foreach (var ex in w.Exercises)
                {
                    var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
                    var (fg, bg, bd) = ex.Block.ToLowerInvariant() switch
                    {
                        "aquecimento" => ("WarnBrush", "WarnSurfaceBrush", "WarnBrush"),
                        "força"       => ("AccentBrush", "AccentSurfaceBrush", "AccentDimBrush"),
                        _             => ("TextBrush", "BgBrush", "EdgeStrongBrush")
                    };
                    var blkBadge = UiFactory.CreateBadge(ex.Block, fg, bg, bd);
                    blkBadge.Margin = new Thickness(0, 0, 10, 0);
                    row.Children.Add(blkBadge);
                    row.Children.Add(new TextBlock
                    {
                        Text = $"{ex.Name}  —  {ex.Sets}× {ex.Target}{(ex.Type == "time" ? "s" : " reps")} · descanso {ex.Rest}s",
                        Style = UiFactory.StyleOf("SecondaryTextStyle"),
                        VerticalAlignment = VerticalAlignment.Center
                    });
                    sp.Children.Add(row);
                }
            }

            root.Children.Add(UiFactory.CreateCard(sp, tacticalCorners: true));
        }

        Content = scroller;
    }

    private void RenderEditor()
    {
        var w = _editingWorkout!;
        var scroller = UiFactory.CreateCenteredPage(out var root);

        var backBtn = UiFactory.CreateButton("← voltar", () => { _editingWorkout = null; Render(); });
        root.Children.Add(UiFactory.CreatePageHeader(
            "02", "edit", _isNewWorkout ? "novo treino" : $"editar: {w.Name}",
            "defina agenda, blocos e parâmetros de cada exercício",
            backBtn));

        var form = new StackPanel();
        var nameBox = new TextBox { Text = w.Name };
        nameBox.TextChanged += (_, _) => w.Name = nameBox.Text;

        var schedBox = new TextBox { Text = w.Schedule };
        schedBox.TextChanged += (_, _) => w.Schedule = schedBox.Text;

        form.Children.Add(UiFactory.CreateLabeledField("nome do treino", nameBox));
        form.Children.Add(UiFactory.CreateLabeledField("dias da semana (texto ou marque abaixo)", schedBox));

        var dayChecks = new WrapPanel { Margin = new Thickness(0, 0, 0, 14) };
        var parsedDays = TrainingEngine.ParseScheduledDays(w.Schedule);
        var activeDayNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (_, full) in WeekDays)
        {
            if (w.Schedule.Contains(full[..3], StringComparison.OrdinalIgnoreCase))
                activeDayNames.Add(full);
        }

        foreach (var (shortLbl, full) in WeekDays)
        {
            var cb = new CheckBox
            {
                Content = shortLbl,
                IsChecked = activeDayNames.Contains(full),
                Margin = new Thickness(0, 0, 14, 6)
            };
            cb.Checked += (_, _) => { activeDayNames.Add(full); schedBox.Text = string.Join(", ", WeekDays.Where(d => activeDayNames.Contains(d.Full)).Select(d => d.Full)); };
            cb.Unchecked += (_, _) => { activeDayNames.Remove(full); schedBox.Text = string.Join(", ", WeekDays.Where(d => activeDayNames.Contains(d.Full)).Select(d => d.Full)); };
            dayChecks.Children.Add(cb);
        }
        form.Children.Add(dayChecks);

        root.Children.Add(UiFactory.CreateCard(form));

        // Exercícios
        for (var i = 0; i < w.Exercises.Count; i++)
        {
            var idx = i;
            var ex = w.Exercises[i];
            var exSp = new StackPanel();

            var exHead = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            exHead.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            exHead.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            exHead.Children.Add(new TextBlock { Text = $"> exercício #{idx + 1:00}", Style = UiFactory.StyleOf("EyebrowStyle"), VerticalAlignment = VerticalAlignment.Center });
            if (w.Exercises.Count > 1)
            {
                var rmBtn = UiFactory.CreateButton("remover", () => { w.Exercises.RemoveAt(idx); Render(); }, "DangerButtonStyle");
                rmBtn.Padding = new Thickness(9, 4, 9, 4);
                Grid.SetColumn(rmBtn, 1);
                exHead.Children.Add(rmBtn);
            }
            exSp.Children.Add(exHead);

            var exName = new TextBox { Text = ex.Name };
            exName.TextChanged += (_, _) => ex.Name = exName.Text;
            exSp.Children.Add(UiFactory.CreateLabeledField("nome do exercício", exName));

            var blockCb = new ComboBox { ItemsSource = new[] { "Aquecimento", "Força", "Finalizador" }, SelectedItem = ex.Block };
            blockCb.SelectionChanged += (_, _) => ex.Block = blockCb.SelectedItem?.ToString() ?? "Força";

            var typeCb = new ComboBox { ItemsSource = new[] { "reps", "time" }, SelectedItem = ex.Type };
            typeCb.SelectionChanged += (_, _) => ex.Type = typeCb.SelectedItem?.ToString() ?? "reps";

            var targetTb = new TextBox { Text = ex.Target };
            targetTb.TextChanged += (_, _) => ex.Target = targetTb.Text;

            var setsTb = new TextBox { Text = ex.Sets.ToString() };
            setsTb.TextChanged += (_, _) => { if (int.TryParse(setsTb.Text, out var n)) ex.Sets = Math.Clamp(n, 1, 30); };

            var restTb = new TextBox { Text = ex.Rest.ToString() };
            restTb.TextChanged += (_, _) => { if (int.TryParse(restTb.Text, out var n)) ex.Rest = Math.Clamp(n, 0, 3600); };

            exSp.Children.Add(UiFactory.CreateUniformRow(
                UiFactory.CreateLabeledField("bloco", blockCb),
                UiFactory.CreateLabeledField("tipo", typeCb),
                UiFactory.CreateLabeledField("meta", targetTb),
                UiFactory.CreateLabeledField("séries", setsTb),
                UiFactory.CreateLabeledField("descanso (s)", restTb)));

            root.Children.Add(UiFactory.CreateCard(exSp));
        }

        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 12) };
        var addEx = UiFactory.CreateButton("+ adicionar exercício", () =>
        {
            w.Exercises.Add(new ExerciseData { Id = $"ex-{Guid.NewGuid():N}"[..10], Name = "", Block = "Força", Type = "reps", Target = "10", Sets = 3, Rest = 60 });
            Render();
        });
        var saveBtn = UiFactory.CreateButton("✓  salvar treino", async () =>
        {
            if (string.IsNullOrWhiteSpace(w.Name)) return;
            w.Exercises.RemoveAll(e => string.IsNullOrWhiteSpace(e.Name));
            if (w.Exercises.Count == 0) return;

            var next = _api.CloneState();
            var cycle = next.Cycles.First(c => c.Id == next.CurrentCycle);
            var existingIdx = cycle.Workouts.FindIndex(x => x.Id == w.Id);
            if (existingIdx >= 0) cycle.Workouts[existingIdx] = w;
            else cycle.Workouts.Add(w);

            _editingWorkout = null;
            await _api.SaveStateAsync(next);
            ToastHub.Ok($"treino '{w.Name}' salvo");
            Render();
        }, "PrimaryButtonStyle");
        saveBtn.Margin = new Thickness(12, 0, 0, 0);
        footer.Children.Add(addEx);
        footer.Children.Add(saveBtn);
        root.Children.Add(footer);

        Content = scroller;
    }

    private void ConfirmDelete(WorkoutData w)
    {
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = $"> excluir treino '{w.Name}'?", Style = UiFactory.StyleOf("SectionTitleStyle"), Margin = new Thickness(0, 0, 0, 10) });
        sp.Children.Add(new TextBlock { Text = "o histórico de sessões anteriores será preservado.", Style = UiFactory.StyleOf("SecondaryTextStyle"), Margin = new Thickness(0, 0, 0, 16) });
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = UiFactory.CreateButton("cancelar", _closeModal);
        cancel.Margin = new Thickness(0, 0, 8, 0);
        var del = UiFactory.CreateButton("excluir", async () =>
        {
            var next = _api.CloneState();
            var cycle = next.Cycles.First(c => c.Id == next.CurrentCycle);
            cycle.Workouts.RemoveAll(x => x.Id == w.Id);
            _closeModal();
            await _api.SaveStateAsync(next);
            ToastHub.Ok("treino removido");
            Render();
        }, "DangerButtonStyle");
        row.Children.Add(cancel);
        row.Children.Add(del);
        sp.Children.Add(row);
        _showModal(sp);
    }

    private static WorkoutData CloneWorkout(WorkoutData w) => new()
    {
        Id = w.Id,
        Name = w.Name,
        Schedule = w.Schedule,
        Exercises = w.Exercises.Select(e => new ExerciseData
        {
            Id = e.Id, Name = e.Name, Block = e.Block, Type = e.Type,
            Target = e.Target, Sets = e.Sets, AutoSeconds = e.AutoSeconds, Rest = e.Rest
        }).ToList()
    };
}
