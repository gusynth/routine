function fmtDateBr(iso) {
  const s = String(iso || "").trim();
  const m = s.match(/^(\d{4})-(\d{2})-(\d{2})/);
  return m ? `${m[3]}/${m[2]}/${m[1]}` : s;
}
function fmtTimeOfDay(ms) {
  if (!Number.isFinite(ms) || ms <= 0) return "";
  const d = new Date(ms);
  if (Number.isNaN(d.getTime())) return "";
  return `${String(d.getHours()).padStart(2, "0")}:${String(d.getMinutes()).padStart(2, "0")}`;
}
function fmtDurationHuman(totalSec) {
  const s = Math.max(0, Math.round(Number(totalSec) || 0));
  const h = Math.floor(s / 3600);
  const m = Math.floor((s % 3600) / 60);
  const rem = s % 60;
  if (h > 0) return `${h}h ${String(m).padStart(2, "0")}m`;
  if (m > 0) return rem > 0 ? `${m}m ${String(rem).padStart(2, "0")}s` : `${m}m`;
  return `${rem}s`;
}
function normalizeHeightMeters(raw) {
  const n = Number(raw);
  if (!Number.isFinite(n) || n <= 0) return 1.7;
  return n >= 3 ? n / 100 : n;
}
function blockKey(block) {
  const s = String(block || "")
    .normalize("NFD")
    .replace(/[\u0300-\u036f]/g, "")
    .toLowerCase();
  if (s.includes("aquec")) return "aquecimento";
  if (s.includes("forc")) return "forca";
  return "finalizador";
}
function calculateStreakWithShields(history = [], refDate = new Date()) {
  const dayIso = (d) =>
    `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
  const parseIso = (iso) => new Date(iso + "T12:00:00");
  const sorted = [
    ...new Set(
      (history || [])
        .map((h) => String(h?.date || "").trim())
        .filter((d) => /^\d{4}-\d{2}-\d{2}$/.test(d)),
    ),
  ].sort();
  const protectedDates = new Set();
  if (!sorted.length) {
    return {
      activeStreak: 0,
      bestStreak: 0,
      availableShields: 0,
      daysTowardShield: 0,
      daysToNextShield: 5,
      protectedDates,
      shieldsEarnedTotal: 0,
      shieldsUsedTotal: 0,
    };
  }
  let streak = 1;
  let bestStreak = 1;
  let shields = 0;
  let daysTowardShield = 1;
  let shieldsEarnedTotal = 0;
  let shieldsUsedTotal = 0;

  for (let i = 1; i < sorted.length; i++) {
    const prev = parseIso(sorted[i - 1]);
    const curr = parseIso(sorted[i]);
    const gap = Math.round((curr - prev) / 86400000);
    if (gap === 1) {
      streak++;
      daysTowardShield++;
    } else if (gap > 1) {
      const missed = gap - 1;
      if (shields >= missed) {
        shields -= missed;
        shieldsUsedTotal += missed;
        for (let k = 1; k <= missed; k++) {
          const pd = new Date(prev);
          pd.setDate(pd.getDate() + k);
          protectedDates.add(dayIso(pd));
        }
        streak++;
        daysTowardShield++;
      } else {
        streak = 1;
        daysTowardShield = 1;
        shields = 0;
      }
    }
    if (daysTowardShield >= 5) {
      if (shields < 2) {
        shields++;
        shieldsEarnedTotal++;
      }
      daysTowardShield = 0;
    }
    if (streak > bestStreak) bestStreak = streak;
  }

  const todayD = new Date(
    refDate.getFullYear(),
    refDate.getMonth(),
    refDate.getDate(),
    12,
    0,
    0,
  );
  const lastD = parseIso(sorted[sorted.length - 1]);
  const diffFromToday = Math.round((todayD - lastD) / 86400000);

  let activeStreak = 0;
  let availableShields = 0;
  let finalDaysToward = daysTowardShield;
  if (diffFromToday <= 1) {
    activeStreak = streak;
    availableShields = shields;
  } else {
    const missedSinceLast = diffFromToday - 1;
    if (shields >= missedSinceLast) {
      activeStreak = streak;
      availableShields = shields - missedSinceLast;
      shieldsUsedTotal += missedSinceLast;
      for (let k = 1; k <= missedSinceLast; k++) {
        const pd = new Date(lastD);
        pd.setDate(pd.getDate() + k);
        protectedDates.add(dayIso(pd));
      }
    } else {
      activeStreak = 0;
      availableShields = 0;
      finalDaysToward = 0;
    }
  }
  return {
    activeStreak,
    bestStreak,
    availableShields,
    daysTowardShield: finalDaysToward,
    daysToNextShield: availableShields >= 2 ? 0 : Math.max(1, 5 - finalDaysToward),
    protectedDates,
    shieldsEarnedTotal,
    shieldsUsedTotal,
  };
}
function formatMlBr(ml) {
  const n = Math.max(0, Math.round(Number(ml) || 0));
  if (n >= 1000) {
    const l = n / 1000;
    return (Number.isInteger(l) ? String(l) : l.toFixed(2).replace(/\.?0+$/, "").replace(".", ",")) + " L";
  }
  return `${n} ml`;
}
function calculateHydrationStats(targetState, refDate = new Date()) {
  const dayIso = (d) =>
    `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
  const todayIso = dayIso(refDate);
  const hyd = targetState?.hydration || {};
  const goalMl = Number.isInteger(hyd.goalMl) && hyd.goalMl >= 250 ? hyd.goalMl : 3000;
  const presetMl = Number.isInteger(hyd.presetMl) && hyd.presetMl >= 50 ? hyd.presetMl : 1000;
  const presetName = String(hyd.presetName || "").trim() || formatMlBr(presetMl);
  const days = hyd.days && typeof hyd.days === "object" ? hyd.days : {};
  const todayMl = Math.max(0, Number(days[todayIso]?.totalMl) || 0);
  const todayPercent = goalMl > 0 ? Math.min(999, Math.round((todayMl * 100) / goalMl)) : 0;

  const metDates = Object.entries(days)
    .filter(([k, v]) => /^\d{4}-\d{2}-\d{2}$/.test(k) && (Number(v?.totalMl) || 0) >= goalMl)
    .map(([k]) => k)
    .sort();

  let bestWaterStreak = 0;
  let run = 0;
  let prevD = null;
  for (const iso of metDates) {
    const curD = new Date(iso + "T12:00:00");
    if (!prevD || Math.round((curD - prevD) / 86400000) === 1) run++;
    else run = 1;
    if (run > bestWaterStreak) bestWaterStreak = run;
    prevD = curD;
  }

  let currentWaterStreak = 0;
  if (metDates.length) {
    const todayNoon = new Date(refDate.getFullYear(), refDate.getMonth(), refDate.getDate(), 12, 0, 0);
    const lastD = new Date(metDates[metDates.length - 1] + "T12:00:00");
    if (Math.round((todayNoon - lastD) / 86400000) <= 1) {
      currentWaterStreak = 1;
      for (let i = metDates.length - 2; i >= 0; i--) {
        const d1 = new Date(metDates[i] + "T12:00:00");
        const d2 = new Date(metDates[i + 1] + "T12:00:00");
        if (Math.round((d2 - d1) / 86400000) === 1) currentWaterStreak++;
        else break;
      }
    }
  }

  return {
    goalMl,
    presetMl,
    presetName,
    todayMl,
    todayPercent,
    daysMetTotal: metDates.length,
    currentWaterStreak,
    bestWaterStreak,
  };
}
function evaluateBadges(targetState, refDate = new Date()) {
  const history = targetState?.history || [];
  const cycles = targetState?.cycles || [];
  const streakInfo = calculateStreakWithShields(history, refDate);
  const best = streakInfo.bestStreak;
  const totalSessions = history.length;
  const water = calculateHydrationStats(targetState, refDate);

  const closedCycle = cycles.some(
    (c) => c.goal > 0 && history.filter((h) => h.cycleId === c.id).length >= c.goal,
  );

  const milestones = [
    { id: "s5", sprite: "s5", icon: "star1", group: "marcos", title: "5d · ritmo travado", desc: "alcance 5 dias seguidos de constância", current: Math.min(5, best), target: 5, unlocked: best >= 5, gold: false },
    { id: "s10", sprite: "s10", icon: "star2", group: "marcos", title: "10d · consistência bruta", desc: "mantenha 10 dias seguidos (com ou sem escudo)", current: Math.min(10, best), target: 10, unlocked: best >= 10, gold: false },
    { id: "s21", sprite: "s21", icon: "crown", group: "marcos", title: "21d · hábito forjado", desc: "chegue a 21 dias seguidos de treino", current: Math.min(21, best), target: 21, unlocked: best >= 21, gold: true },
    { id: "s30", sprite: "s30", icon: "flame", group: "marcos", title: "30d · lendário", desc: "30 dias seguidos de disciplina", current: Math.min(30, best), target: 30, unlocked: best >= 30, gold: true },
  ];

  const volume = [
    { id: "v1", sprite: "v1", icon: "bolt", group: "volume", title: "1º treino", desc: "conclua seu primeiro treino completo", current: Math.min(1, totalSessions), target: 1, unlocked: totalSessions >= 1, gold: false },
    { id: "v10", sprite: "v10", icon: "shield", group: "volume", title: "10 treinos", desc: "complete 10 sessões registradas", current: Math.min(10, totalSessions), target: 10, unlocked: totalSessions >= 10, gold: false },
    { id: "v50", sprite: "v50", icon: "trophy", group: "volume", title: "50 treinos", desc: "alcance a marca de 50 sessões", current: Math.min(50, totalSessions), target: 50, unlocked: totalSessions >= 50, gold: true },
    { id: "cycle", sprite: "cycle", icon: "check", group: "volume", title: "ciclo fechado", desc: "atinja 100% da meta de um ciclo", current: closedCycle ? 1 : 0, target: 1, unlocked: closedCycle, gold: true },
  ];

  const quarterNames = ["Q1 · jan–mar", "Q2 · abr–jun", "Q3 · jul–set", "Q4 · out–dez"];
  const curYear = refDate.getFullYear();
  const years = new Set([curYear]);
  for (const h of history) {
    const y = Number(String(h?.date || "").slice(0, 4));
    if (Number.isInteger(y) && y > 2000) years.add(y);
  }
  const quarterly = [];
  for (const year of [...years].sort((a, b) => b - a)) {
    for (let q = 0; q < 4; q++) {
      const mStart = q * 3 + 1;
      const mEnd = q * 3 + 3;
      const count = history.filter((h) => {
        const parts = String(h?.date || "").split("-");
        if (parts.length < 2) return false;
        const hy = Number(parts[0]), hm = Number(parts[1]);
        return hy === year && hm >= mStart && hm <= mEnd;
      }).length;
      if (year !== curYear && count === 0) continue;
      quarterly.push({
        id: `q-${year}-${q + 1}`,
        sprite: `q${q + 1}`,
        icon: "quarter",
        group: "trimestral",
        title: `${quarterNames[q]} (${year})`,
        desc: "24+ treinos no trimestre (~2/semana, folgas liberadas)",
        current: Math.min(24, count),
        rawCount: count,
        target: 24,
        unlocked: count >= 24,
        gold: count >= 36,
      });
    }
  }

  const hydration = [
    { id: "w1", sprite: "w1", icon: "w1", group: "hidratação", title: "1º dia na meta", desc: "bata sua meta diária de água pela primeira vez", current: Math.min(1, water.daysMetTotal), target: 1, unlocked: water.daysMetTotal >= 1, gold: false },
    { id: "w5", sprite: "w5", icon: "w5", group: "hidratação", title: "5d hidratado", desc: "bata a meta de água 5 dias seguidos", current: Math.min(5, water.bestWaterStreak), target: 5, unlocked: water.bestWaterStreak >= 5, gold: false },
    { id: "w14", sprite: "w14", icon: "w14", group: "hidratação", title: "14d fluxo constante", desc: "mantenha a meta de água por 14 dias seguidos", current: Math.min(14, water.bestWaterStreak), target: 14, unlocked: water.bestWaterStreak >= 14, gold: true },
    { id: "w30", sprite: "w30", icon: "w30", group: "hidratação", title: "30d leviatã", desc: "complete 30 dias seguidos batendo a meta", current: Math.min(30, water.bestWaterStreak), target: 30, unlocked: water.bestWaterStreak >= 30, gold: true },
  ];

  return { streakInfo, milestones, quarterly, volume, hydration };
}

function exerciseKey(e) {
  return (
    e.name
      .normalize("NFD")
      .replace(/[\u0300-\u036f]/g, "")
      .trim()
      .toLowerCase() +
    "|" +
    e.block +
    "|" +
    e.type
  );
}
function exerciseSessions(key, cycleId = "all") {
  return state.history
    .filter((h) => cycleId === "all" || h.cycleId === cycleId)
    .map((h) => {
      const results = h.results.filter(
        (r) => exerciseKey(r) === key && !r.estimated,
      );
      if (!results.length) return null;
      return {
        date: h.date,
        started: h.started,
        cycle: h.cycleName,
        average: results.reduce((n, r) => n + r.actual, 0) / results.length,
        results,
        meta: [...new Set(results.map((r) => r.target))].join(", "),
        id: h.id,
      };
    })
    .filter(Boolean)
    .sort(
      (a, b) =>
        a.date.localeCompare(b.date) ||
        a.started - b.started ||
        a.id.localeCompare(b.id),
    );
}
function previousExerciseReference(e) {
  if (cache.get("show-previous") === false) return "";
  const previous = exerciseSessions(exerciseKey(e)).at(-1);
  if (!previous) return "";
  return `<details class="sequence-panel previous-reference"><summary>Última sessão · ${esc(fmtDateBr(previous.date))}</summary><p class="footnote">${previous.results.map((r) => `Série ${r.series}: ${r.actual}${e.type === "time" ? "s" : " reps"} (meta ${esc(r.target)})`).join("<br>")}</p><p class="footnote">Referência opcional; mantenha seu ritmo.${previous.meta !== e.target ? " A meta mudou desde essa sessão." : ""}</p></details>`;
}
function renderInsights() {
  const keys = [
    ...new Map(
      state.history.flatMap((h) =>
        h.results.filter((r) => !r.estimated).map((r) => [exerciseKey(r), r]),
      ),
    ).entries(),
  ];
  $("#app").insertAdjacentHTML(
    "beforeend",
    `<section class="card insights"><h2>Evolução por exercício</h2><p class="footnote">Média realizada por série em cada sessão, usando somente resultados confirmados. Mudanças de meta, descanso ou execução podem alterar a comparação.</p><div class="formgrid"><div><label for="insightExercise">Exercício</label><select id="insightExercise">${keys.map(([key, e]) => `<option value="${esc(key)}">${esc(e.name)} · ${e.type === "time" ? "segundos" : "repetições"} · ${esc(e.block)}</option>`).join("")}</select></div><div><label for="insightCycle">Ciclo</label><select id="insightCycle"><option value="all">Todos os ciclos</option>${state.cycles.map((c) => `<option value="${c.id}">${esc(c.name)}</option>`).join("")}</select></div></div><div id="insightChart"></div></section>`,
  );
  $("#insightExercise").onchange = paintInsights;
  $("#insightCycle").onchange = paintInsights;
  paintInsights();
}
function paintInsights() {
  const key = $("#insightExercise").value,
    points = exerciseSessions(key, $("#insightCycle").value).slice(-30),
    unit = key.endsWith("|time") ? "s" : "reps";
  if (!points.length) {
    $("#insightChart").innerHTML =
      '<p class="empty">Ainda não há resultados confirmados neste filtro.</p>';
    return;
  }
  const max = Math.max(1, ...points.map((p) => p.average));
  const coords = points.map((p, i) => [
    20 + (i * 560) / Math.max(1, points.length - 1),
    150 - (p.average / max) * 120,
  ]);
  const previous = points.at(-2),
    current = points.at(-1),
    delta = previous ? current.average - previous.average : 0;
  $("#insightChart").innerHTML =
    `<p class="footnote">Última sessão: <b>${current.average.toFixed(1)} ${unit}/série</b>${previous ? ` · variação de ${delta > 0 ? "+" : ""}${delta.toFixed(1)} ${unit}/série em relação à anterior${current.meta !== previous.meta ? " · meta alterada" : ""}` : " · registre outra sessão para comparar"}</p><svg class="trend-chart" viewBox="0 0 600 180" role="img" aria-label="Média realizada por série nas últimas ${points.length} sessões; valores na tabela abaixo"><path d="M20 150H580" stroke="var(--border-strong)" fill="none"/><polyline points="${coords.map((p) => p.join(",")).join(" ")}" fill="none" stroke="var(--accent)" stroke-width="3"/>${coords.map(([x, y], i) => `<rect x="${x - 4}" y="${y - 4}" width="8" height="8" fill="var(--accent)" stroke="var(--bg-deep)" stroke-width="1.5"><title>${fmtDateBr(points[i].date)}: ${points[i].average.toFixed(1)} ${unit}/série</title></rect>`).join("")}</svg><details><summary>Ver valores e metas</summary><div class="table-scroll"><table><thead><tr><th>Data</th><th>Ciclo</th><th>Média/série</th><th>Meta</th></tr></thead><tbody>${points.map((p) => `<tr><td>${fmtDateBr(p.date)}</td><td>${esc(p.cycle)}</td><td>${p.average.toFixed(1)} ${unit}</td><td>${esc(p.meta)}</td></tr>`).join("")}</tbody></table></div></details>`;
}
function reportComparison(start, end) {
  const first = new Date(start + "T12:00:00"),
    last = new Date(end + "T12:00:00");
  const length = Math.round((last - first) / 86400000) + 1;
  const d = new Date(first);
  d.setDate(d.getDate() - 1);
  const previousEnd = date(d);
  d.setDate(d.getDate() - length + 1);
  const previousStart = date(d);
  const now = state.history.filter((h) => h.date >= start && h.date <= end),
    before = state.history.filter(
      (h) => h.date >= previousStart && h.date <= previousEnd,
    );
  let text = `\n\n## Comparação com o período anterior\nAnterior: ${fmtDateBr(previousStart)} a ${fmtDateBr(previousEnd)}\nSessões: ${now.length} no período atual vs ${before.length} no anterior. Ausência de registros não significa ausência de treino.\n`;
  const keys = new Set(
    now.flatMap((h) => h.results.filter((r) => !r.estimated).map(exerciseKey)),
  );
  for (const key of keys) {
    const collect = (hs) =>
        hs.flatMap((h) =>
          h.results.filter((r) => !r.estimated && exerciseKey(r) === key),
        ),
      a = collect(now),
      b = collect(before);
    if (!b.length) continue;
    const avg = (rs) => rs.reduce((n, r) => n + r.actual, 0) / rs.length;
    const changed =
      [...new Set(a.map((r) => r.target))].join("|") !==
      [...new Set(b.map((r) => r.target))].join("|");
    text += `- ${a[0].name}: média ${avg(a).toFixed(1)} vs ${avg(b).toFixed(1)} ${a[0].type === "time" ? "s" : "reps"}/série${changed ? "; meta alterada — comparação com contexto" : ""}.\n`;
  }
  return (
    text +
    "\n### Percepções registradas\n" +
    (now
      .filter((h) => h.notes)
      .map((h) => `- ${fmtDateBr(h.date)}: ${h.notes}`)
      .join("\n") || "Sem observações no período.") +
    "\n"
  );
}
