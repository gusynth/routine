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

    public static bool IsRestDayForCycle(CycleData cycle, DateTime? date = null)
    {
        var d = (date ?? DateTime.Now).DayOfWeek;
        var hasAnySchedule = cycle.Workouts.Any(w => ParseScheduledDays(w.Schedule).Count > 0);
        if (!hasAnySchedule)
            return d is DayOfWeek.Saturday or DayOfWeek.Sunday;
        return !cycle.Workouts.Any(w => ParseScheduledDays(w.Schedule).Contains(d));
    }

    public sealed record StreakSummary(
        int ActiveStreak,
        int BestStreak,
        int AvailableShields,
        int DaysTowardShield,
        int DaysToNextShield,
        HashSet<string> ProtectedDates,
        int ShieldsEarnedTotal,
        int ShieldsUsedTotal);

    public sealed record BadgeInfo(
        string Id,
        string Icon,
        string Group,
        string Title,
        string Description,
        int Current,
        int Target,
        bool Unlocked,
        bool Gold);

    public static StreakSummary CalculateStreakWithShields(IEnumerable<HistoryEntry> history, DateOnly? refToday = null)
    {
        var today = refToday ?? DateOnly.FromDateTime(DateTime.Now);
        var dates = history
            .Select(h => DateOnly.TryParse(h.Date, out var d) ? d : (DateOnly?)null)
            .Where(d => d.HasValue)
            .Select(d => d!.Value)
            .Distinct()
            .OrderBy(d => d)
            .ToList();

        var protectedDates = new HashSet<string>(StringComparer.Ordinal);
        if (dates.Count == 0)
            return new StreakSummary(0, 0, 0, 0, 5, protectedDates, 0, 0);

        var streak = 1;
        var bestStreak = 1;
        var shields = 0;
        var daysTowardShield = 1;
        var shieldsEarned = 0;
        var shieldsUsed = 0;

        for (var i = 1; i < dates.Count; i++)
        {
            var prev = dates[i - 1];
            var curr = dates[i];
            var gap = curr.DayNumber - prev.DayNumber;
            if (gap == 1)
            {
                streak++;
                daysTowardShield++;
            }
            else if (gap > 1)
            {
                var missed = gap - 1;
                if (shields >= missed)
                {
                    shields -= missed;
                    shieldsUsed += missed;
                    for (var k = 1; k <= missed; k++)
                        protectedDates.Add(prev.AddDays(k).ToString("yyyy-MM-dd"));
                    streak++;
                    daysTowardShield++;
                }
                else
                {
                    streak = 1;
                    daysTowardShield = 1;
                    shields = 0;
                }
            }

            if (daysTowardShield >= 5)
            {
                if (shields < 2)
                {
                    shields++;
                    shieldsEarned++;
                }
                daysTowardShield = 0;
            }
            if (streak > bestStreak) bestStreak = streak;
        }

        var last = dates[^1];
        var diffFromToday = today.DayNumber - last.DayNumber;
        int activeStreak;
        int availableShields;
        var finalDaysToward = daysTowardShield;
        if (diffFromToday <= 1)
        {
            activeStreak = streak;
            availableShields = shields;
        }
        else
        {
            var missedSinceLast = diffFromToday - 1;
            if (shields >= missedSinceLast)
            {
                activeStreak = streak;
                availableShields = shields - missedSinceLast;
                shieldsUsed += missedSinceLast;
                for (var k = 1; k <= missedSinceLast; k++)
                    protectedDates.Add(last.AddDays(k).ToString("yyyy-MM-dd"));
            }
            else
            {
                activeStreak = 0;
                availableShields = 0;
                finalDaysToward = 0;
            }
        }

        var daysToNext = availableShields >= 2 ? 0 : Math.Max(1, 5 - finalDaysToward);
        return new StreakSummary(activeStreak, bestStreak, availableShields, finalDaysToward, daysToNext, protectedDates, shieldsEarned, shieldsUsed);
    }

    public static int CalculateStreak(IEnumerable<HistoryEntry> history) =>
        CalculateStreakWithShields(history).ActiveStreak;

    public static HydrationStats CalculateHydrationStats(RoutineState state, DateOnly? refToday = null)
    {
        var today = refToday ?? DateOnly.FromDateTime(DateTime.Now);
        var todayIso = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var hyd = state.Hydration ?? new HydrationData();
        var goalMl = hyd.GoalMl >= 250 ? hyd.GoalMl : 3000;
        var presetMl = hyd.PresetMl >= 50 ? hyd.PresetMl : 1000;
        var presetName = string.IsNullOrWhiteSpace(hyd.PresetName) ? FormatMlBr(presetMl) : hyd.PresetName!;
        var todayMl = hyd.Days.TryGetValue(todayIso, out var td) ? Math.Max(0, td.TotalMl) : 0;
        var pct = goalMl > 0 ? Math.Clamp((int)Math.Round(todayMl * 100.0 / goalMl), 0, 999) : 0;

        var metDates = hyd.Days
            .Where(kv => kv.Value.TotalMl >= goalMl && DateOnly.TryParseExact(kv.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            .Select(kv => DateOnly.ParseExact(kv.Key, "yyyy-MM-dd", CultureInfo.InvariantCulture))
            .OrderBy(d => d)
            .ToList();

        var bestWater = 0;
        var run = 0;
        DateOnly? prev = null;
        foreach (var d in metDates)
        {
            if (prev is null || d.DayNumber - prev.Value.DayNumber == 1)
                run++;
            else
                run = 1;
            if (run > bestWater) bestWater = run;
            prev = d;
        }

        var curWater = 0;
        if (metDates.Count > 0)
        {
            var last = metDates[^1];
            if (today.DayNumber - last.DayNumber <= 1)
            {
                curWater = 1;
                for (var i = metDates.Count - 2; i >= 0; i--)
                {
                    if (metDates[i + 1].DayNumber - metDates[i].DayNumber == 1) curWater++;
                    else break;
                }
            }
        }

        return new HydrationStats(goalMl, presetMl, presetName, todayMl, pct, metDates.Count, curWater, bestWater);
    }

    public static string FormatMlBr(int ml)
    {
        if (ml >= 1000)
        {
            var liters = ml / 1000.0;
            return liters % 1 == 0
                ? $"{liters:0} L"
                : liters.ToString("0.##", CultureInfo.GetCultureInfo("pt-BR")) + " L";
        }
        return $"{ml} ml";
    }

    public static (StreakSummary StreakInfo, List<BadgeInfo> Milestones, List<BadgeInfo> Quarterly, List<BadgeInfo> Volume, List<BadgeInfo> Hydration) EvaluateBadges(RoutineState state, DateOnly? refToday = null)
    {
        var today = refToday ?? DateOnly.FromDateTime(DateTime.Now);
        var info = CalculateStreakWithShields(state.History, today);
        var best = info.BestStreak;
        var total = state.History.Count;
        var closedCycle = state.Cycles.Any(c => c.Goal > 0 && state.History.Count(h => h.CycleId == c.Id) >= c.Goal);
        var water = CalculateHydrationStats(state, today);

        var milestones = new List<BadgeInfo>
        {
            new("s5",  "s5",  "marcos", "5d · ritmo travado",     "alcance 5 dias seguidos de constância",                  Math.Min(5, best),  5,  best >= 5,  false),
            new("s10", "s10", "marcos", "10d · consistência bruta","mantenha 10 dias seguidos (com ou sem escudo)",         Math.Min(10, best), 10, best >= 10, false),
            new("s21", "s21", "marcos", "21d · hábito forjado",   "chegue a 21 dias seguidos de treino",                    Math.Min(21, best), 21, best >= 21, true),
            new("s30", "s30", "marcos", "30d · lendário",         "30 dias seguidos de disciplina",                         Math.Min(30, best), 30, best >= 30, true),
        };

        var volume = new List<BadgeInfo>
        {
            new("v1",    "v1",    "volume", "1º treino",    "conclua seu primeiro treino completo", Math.Min(1, total),  1,  total >= 1,  false),
            new("v10",   "v10",   "volume", "10 treinos",   "complete 10 sessões registradas",     Math.Min(10, total), 10, total >= 10, false),
            new("v50",   "v50",   "volume", "50 treinos",   "alcance a marca de 50 sessões",       Math.Min(50, total), 50, total >= 50, true),
            new("cycle", "cycle", "volume", "ciclo fechado","atinja 100% da meta de um ciclo",     closedCycle ? 1 : 0, 1, closedCycle, true),
        };

        var quarterNames = new[] { "Q1 · jan–mar", "Q2 · abr–jun", "Q3 · jul–set", "Q4 · out–dez" };
        var years = state.History
            .Select(h => DateOnly.TryParse(h.Date, out var d) ? d.Year : 0)
            .Where(y => y > 2000)
            .Append(today.Year)
            .Distinct()
            .OrderByDescending(y => y)
            .ToList();

        var quarterly = new List<BadgeInfo>();
        foreach (var year in years)
        {
            for (var q = 0; q < 4; q++)
            {
                var mStart = q * 3 + 1;
                var mEnd = q * 3 + 3;
                var count = state.History.Count(h => DateOnly.TryParse(h.Date, out var d) && d.Year == year && d.Month >= mStart && d.Month <= mEnd);
                if (year != today.Year && count == 0) continue;
                quarterly.Add(new BadgeInfo(
                    $"q-{year}-{q + 1}",
                    $"q{q + 1}",
                    "trimestral",
                    $"{quarterNames[q]} ({year})",
                    "24+ treinos no trimestre (~2/semana, folgas liberadas)",
                    Math.Min(24, count),
                    24,
                    count >= 24,
                    count >= 36));
            }
        }

        var hydration = new List<BadgeInfo>
        {
            new("w1",  "w1",  "hidratação", "1º dia na meta",     "bata sua meta diária de água pela primeira vez", Math.Min(1, water.DaysMetTotal),    1,  water.DaysMetTotal >= 1,    false),
            new("w5",  "w5",  "hidratação", "5d hidratado",       "bata a meta de água 5 dias seguidos",          Math.Min(5, water.BestWaterStreak), 5,  water.BestWaterStreak >= 5, false),
            new("w14", "w14", "hidratação", "14d fluxo constante","mantenha a meta de água por 14 dias seguidos", Math.Min(14, water.BestWaterStreak),14, water.BestWaterStreak >= 14,true),
            new("w30", "w30", "hidratação", "30d leviatã",        "complete 30 dias seguidos batendo a meta",     Math.Min(30, water.BestWaterStreak),30, water.BestWaterStreak >= 30,true),
        };

        return (info, milestones, quarterly, volume, hydration);
    }

    public static double NormalizeHeightMeters(double raw)
    {
        if (double.IsNaN(raw) || double.IsInfinity(raw) || raw <= 0) return 1.70;
        return raw >= 3.0 ? raw / 100.0 : raw;
    }

    public static string FormatHeightBr(double raw) =>
        NormalizeHeightMeters(raw).ToString("0.00", CultureInfo.GetCultureInfo("pt-BR")) + " m";

    public static string FormatDateBr(string? iso)
    {
        if (DateOnly.TryParseExact(iso ?? "", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            return d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        if (DateOnly.TryParse(iso, out d))
            return d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        return iso ?? "";
    }

    public static string FormatTimeOfDay(long startedMs)
    {
        if (startedMs <= 0) return "";
        try
        {
            var local = DateTimeOffset.FromUnixTimeMilliseconds(startedMs).LocalDateTime;
            return local.ToString("HH:mm", CultureInfo.InvariantCulture);
        }
        catch { return ""; }
    }

    public static string FormatDurationHuman(int totalSec)
    {
        var s = Math.Max(0, totalSec);
        var h = s / 3600;
        var m = (s % 3600) / 60;
        var rem = s % 60;
        if (h > 0) return $"{h}h {m:00}m";
        if (m > 0) return rem > 0 ? $"{m}m {rem:00}s" : $"{m}m";
        return $"{rem}s";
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
        sb.AppendLine($"# Routine - Diário Alimentar ({FormatDateBr(date)})");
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
        sb.AppendLine($"# Routine - Relatório ({label})");
        sb.AppendLine($"Período: {from:dd/MM/yyyy} até {to:dd/MM/yyyy}");
        sb.AppendLine($"Treinos concluídos: {sessions.Count} | Dias com diário: {diaryDays.Count}");
        sb.AppendLine($"Perfil: {FormatHeightBr(state.Profile.Height)} · {state.Profile.Weight:0.#} kg");
        if (!string.IsNullOrWhiteSpace(state.Profile.Notes))
            sb.AppendLine($"Notas: {state.Profile.Notes.Trim()}");
        sb.AppendLine();

        if (sessions.Count > 0)
        {
            sb.AppendLine("## Treinos");
            foreach (var s in sessions)
            {
                var timeStr = FormatTimeOfDay(s.Started);
                var durStr = FormatDurationHuman(s.Duration);
                var when = string.IsNullOrEmpty(timeStr)
                    ? $"{FormatDateBr(s.Date)} ({durStr})"
                    : $"{FormatDateBr(s.Date)} · {timeStr} ({durStr})";
                sb.AppendLine($"### {when} - {s.WorkoutName}");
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
                sb.AppendLine($"### {FormatDateBr(date)} ({entry.Status ?? "salvo"})");
                foreach (var (meal, txt) in entry.Meals.Where(m => !string.IsNullOrWhiteSpace(m.Value)))
                    sb.AppendLine($"- **{meal}:** {txt.Trim()}");
                sb.AppendLine();
            }
        }

        var hyd = state.Hydration ?? new HydrationData();
        var goalMl = hyd.GoalMl >= 250 ? hyd.GoalMl : 3000;
        var waterDays = hyd.Days
            .Where(kv => DateOnly.TryParse(kv.Key, out var d) && d >= from && d <= to && kv.Value.TotalMl > 0)
            .OrderByDescending(kv => kv.Key)
            .ToList();
        if (waterDays.Count > 0)
        {
            var avgMl = (int)Math.Round(waterDays.Average(kv => kv.Value.TotalMl));
            var metCount = waterDays.Count(kv => kv.Value.TotalMl >= goalMl);
            sb.AppendLine("## Hidratação");
            sb.AppendLine($"Meta diária: {FormatMlBr(goalMl)} | Média nos dias registrados: {FormatMlBr(avgMl)} | Metas batidas: {metCount}/{waterDays.Count} dias");
            foreach (var (date, day) in waterDays)
            {
                var pct = (int)Math.Round(day.TotalMl * 100.0 / goalMl);
                sb.AppendLine($"- {FormatDateBr(date)}: {FormatMlBr(day.TotalMl)} / {FormatMlBr(goalMl)} ({pct}%)");
            }
            sb.AppendLine();
        }

        return sb.ToString().TrimEnd();
    }

    public sealed record HydrationStats(
        int GoalMl,
        int PresetMl,
        string PresetName,
        int TodayMl,
        int TodayPercent,
        int DaysMetTotal,
        int CurrentWaterStreak,
        int BestWaterStreak);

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
