using System.Globalization;
using System.Text;
using RoutineDesktop.Models;

namespace RoutineDesktop.Services;

public sealed record TrainingStep(
    ExerciseData Exercise,
    int Series,
    int TotalSeries,
    bool IsCircuit,
    int RestAfterSeconds
);

/// <summary>
/// Motor puro de treino, agendamento, constância e relatórios Markdown.
/// Espelha fielmente as regras de training.js, app.js e insights.js.
/// </summary>
public static class TrainingEngine
{
    public static List<TrainingStep> BuildSteps(WorkoutData workout, string circuitRestMode = "round")
    {
        var steps = new List<TrainingStep>();
        var blocks = new[] { "Aquecimento", "Força", "Finalizador" };

        foreach (var block in blocks)
        {
            var group = workout.Exercises
                .Where(e => string.Equals(e.Block, block, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (group.Count == 0) continue;

            if (block.Equals("Força", StringComparison.OrdinalIgnoreCase) || group.Count == 1)
            {
                // Séries sequenciais
                foreach (var ex in group)
                {
                    var total = Math.Max(1, ex.Sets);
                    for (var s = 1; s <= total; s++)
                    {
                        steps.Add(new TrainingStep(ex, s, total, false, ex.Rest));
                    }
                }
            }
            else
            {
                // Circuito alternado por rodada (Aquecimento / Finalizador)
                var maxRounds = group.Max(e => Math.Max(1, e.Sets));
                for (var round = 1; round <= maxRounds; round++)
                {
                    var activeInRound = group.Where(e => round <= Math.Max(1, e.Sets)).ToList();
                    for (var i = 0; i < activeInRound.Count; i++)
                    {
                        var ex = activeInRound[i];
                        var isLastInRound = i == activeInRound.Count - 1;
                        var rest = circuitRestMode == "exercise" || isLastInRound ? ex.Rest : 0;
                        steps.Add(new TrainingStep(ex, round, Math.Max(1, ex.Sets), true, rest));
                    }
                }
            }
        }

        // Remove descanso após a última série do treino inteiro
        if (steps.Count > 0)
        {
            var last = steps[^1];
            steps[^1] = last with { RestAfterSeconds = 0 };
        }
        return steps;
    }

    public static HashSet<DayOfWeek> ParseScheduledDays(string? schedule)
    {
        var result = new HashSet<DayOfWeek>();
        if (string.IsNullOrWhiteSpace(schedule)) return result;
        var norm = RemoveDiacritics(schedule).ToLowerInvariant();
        if (norm.Contains("dom")) result.Add(DayOfWeek.Sunday);
        if (norm.Contains("seg")) result.Add(DayOfWeek.Monday);
        if (norm.Contains("ter")) result.Add(DayOfWeek.Tuesday);
        if (norm.Contains("qua")) result.Add(DayOfWeek.Wednesday);
        if (norm.Contains("qui")) result.Add(DayOfWeek.Thursday);
        if (norm.Contains("sex")) result.Add(DayOfWeek.Friday);
        if (norm.Contains("sab")) result.Add(DayOfWeek.Saturday);
        return result;
    }

    public static WorkoutData? SuggestWorkoutForToday(CycleData cycle)
    {
        if (cycle.Workouts.Count == 0) return null;
        var todayDow = DateTime.Now.DayOfWeek;
        return cycle.Workouts.FirstOrDefault(w => ParseScheduledDays(w.Schedule).Contains(todayDow))
               ?? cycle.Workouts[0];
    }

    public static int CalculateStreak(IEnumerable<HistoryEntry> history)
    {
        var dates = history
            .Select(h => DateOnly.TryParse(h.Date, out var d) ? d : (DateOnly?)null)
            .Where(d => d.HasValue)
            .Select(d => d!.Value)
            .Distinct()
            .OrderByDescending(d => d)
            .ToList();

        if (dates.Count == 0) return 0;
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (dates[0] < today.AddDays(-1)) return 0;

        var streak = 1;
        for (var i = 1; i < dates.Count; i++)
        {
            if (dates[i] == dates[i - 1].AddDays(-1)) streak++;
            else break;
        }
        return streak;
    }

    public static int ParseDefaultActual(ExerciseData ex)
    {
        if (int.TryParse(ex.Target, out var n) && n > 0) return n;
        var digits = new string((ex.Target ?? "").TakeWhile(char.IsDigit).ToArray());
        return int.TryParse(digits, out var d) && d > 0 ? d : (ex.Type == "time" ? 30 : 10);
    }

    public static string FormatSeconds(int totalSec)
    {
        var s = Math.Max(0, totalSec);
        return $"{s / 60:00}:{s % 60:00}";
    }

    public static string BuildDiaryMarkdown(string date, DiaryEntry entry, List<GoalData> goals)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# Routine — Diário Alimentar ({date})");
        sb.AppendLine();
        var mealNames = new[] { "Café da Manhã", "Almoço", "Café da Tarde", "Janta", "Lanches/Doces extras" };
        foreach (var m in mealNames)
        {
            entry.Meals.TryGetValue(m, out var val);
            sb.AppendLine($"## {m}");
            sb.AppendLine(string.IsNullOrWhiteSpace(val) ? "_(em aberto)_" : val.Trim());
            sb.AppendLine();
        }
        if (goals.Count > 0)
        {
            sb.AppendLine("## Metas do dia");
            foreach (var g in goals)
            {
                var done = entry.Checks.TryGetValue(g.Id, out var c) && c;
                sb.AppendLine($"- [{(done ? "x" : " ")}] {g.Name}");
            }
        }
        return sb.ToString().TrimEnd();
    }

    public static string BuildPeriodReportMarkdown(RoutineState state, DateOnly from, DateOnly to, string label)
    {
        var sessions = state.History
            .Where(h => DateOnly.TryParse(h.Date, out var d) && d >= from && d <= to)
            .OrderByDescending(h => h.Date)
            .ToList();

        var diaryDays = state.Diary
            .Where(kv => DateOnly.TryParse(kv.Key, out var d) && d >= from && d <= to)
            .OrderByDescending(kv => kv.Key)
            .ToList();

        var sb = new StringBuilder();
        sb.AppendLine($"# Routine — Relatório ({label})");
        sb.AppendLine($"Período: {from:yyyy-MM-dd} até {to:yyyy-MM-dd}");
        sb.AppendLine($"Treinos concluídos: {sessions.Count} | Dias com diário: {diaryDays.Count}");
        sb.AppendLine($"Perfil: {state.Profile.Height:0.#} cm · {state.Profile.Weight:0.#} kg");
        if (!string.IsNullOrWhiteSpace(state.Profile.Notes))
            sb.AppendLine($"Notas: {state.Profile.Notes.Trim()}");
        sb.AppendLine();

        if (sessions.Count > 0)
        {
            sb.AppendLine("## Treinos");
            foreach (var s in sessions)
            {
                sb.AppendLine($"### {s.Date} — {s.WorkoutName} ({FormatSeconds(s.Duration)})");
                foreach (var grp in s.Results.GroupBy(r => r.Name))
                {
                    var vals = string.Join(", ", grp.Select(r => $"{r.Actual}{(r.Type == "time" ? "s" : "")}"));
                    sb.AppendLine($"- {grp.Key}: {vals}");
                }
                if (!string.IsNullOrWhiteSpace(s.Notes))
                    sb.AppendLine($"  > {s.Notes.Trim()}");
                sb.AppendLine();
            }
        }

        if (diaryDays.Count > 0)
        {
            sb.AppendLine("## Diário Alimentar");
            foreach (var (date, entry) in diaryDays)
            {
                sb.AppendLine($"### {date} ({entry.Status ?? "salvo"})");
                foreach (var (meal, txt) in entry.Meals.Where(m => !string.IsNullOrWhiteSpace(m.Value)))
                    sb.AppendLine($"- **{meal}:** {txt.Trim()}");
                sb.AppendLine();
            }
        }

        return sb.ToString().TrimEnd();
    }

    private static string RemoveDiacritics(string text)
    {
        var normalized = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
                sb.Append(ch);
        }
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }
}
