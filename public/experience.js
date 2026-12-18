let settingsSection = "appearance";
const SUITE_THEMES = [
  { id: "phosphor", name: "phosphor", bg: "#080910", surface: "#171A30", accent: "#82FB9C" },
  { id: "nocturne", name: "nocturne", bg: "#000000", surface: "#121212", accent: "#34D374" },
  { id: "tokyo-night", name: "tokyo night", bg: "#13141C", surface: "#24283B", accent: "#9ECE6A" },
  { id: "matte-black", name: "matte black", bg: "#0A0A0A", surface: "#212121", accent: "#E68E0D" },
  { id: "osaka-jade", name: "osaka jade", bg: "#0B1411", surface: "#1D2F29", accent: "#50C878" },
  { id: "gruvbox", name: "gruvbox", bg: "#1D2021", surface: "#3C3836", accent: "#B8BB26" },
  { id: "vantablack", name: "vantablack", bg: "#000000", surface: "#111111", accent: "#D4D4D4" },
];
const PIXEL_BANNER_PRESETS = [
  { label: "matriz", tint: "#82FB9C", blend: 0.0 },
  { label: "cascata", tint: "#4FE8FF", blend: 0.3 },
  { label: "chevron", tint: "#F7C65E", blend: 0.32 },
  { label: "radar", tint: "#A78BFA", blend: 0.32 },
  { label: "ondas", tint: "#34F5B2", blend: 0.28 },
  { label: "colmeia", tint: "#FB7185", blend: 0.3 },
  { label: "sonar", tint: "#60A5FA", blend: 0.3 },
  { label: "cluster", tint: "#BEF264", blend: 0.28 },
  { label: "horizonte", tint: "#CBD5E1", blend: 0.3 },
  { label: "vórtice", tint: "#F472B6", blend: 0.3 },
];
const PIXEL_PRESET_LABELS = PIXEL_BANNER_PRESETS.map((p) => p.label);
function workoutThemeTint(index = 0) {
  const safe = ((Math.trunc(Number(index) || 0) % PIXEL_BANNER_PRESETS.length) + PIXEL_BANNER_PRESETS.length) % PIXEL_BANNER_PRESETS.length;
  return PIXEL_BANNER_PRESETS[safe].tint;
}
function parseHexRgb(hex) {
  const clean = String(hex || "").replace("#", "");
  if (clean.length === 3) {
    return [
      parseInt(clean[0] + clean[0], 16),
      parseInt(clean[1] + clean[1], 16),
      parseInt(clean[2] + clean[2], 16),
    ];
  }
  if (clean.length === 6) {
    return [
      parseInt(clean.slice(0, 2), 16),
      parseInt(clean.slice(2, 4), 16),
      parseInt(clean.slice(4, 6), 16),
    ];
  }
  return [130, 251, 156];
}
function blendHex(baseHex, tintHex, factor) {
  if (!factor || factor <= 0) return baseHex;
  const [r1, g1, b1] = parseHexRgb(baseHex);
  const [r2, g2, b2] = parseHexRgb(tintHex);
  const f = Math.min(1, Math.max(0, factor));
  const r = Math.round(r1 + (r2 - r1) * f);
  const g = Math.round(g1 + (g2 - g1) * f);
  const b = Math.round(b1 + (b2 - b1) * f);
  return `rgb(${r},${g},${b})`;
}
function currentSuiteTheme() {
  const saved = cache.get("suite-theme");
  return SUITE_THEMES.find((t) => t.id === saved) || SUITE_THEMES[0];
}
let themeSweepTimer = null;
function runThemeSweepTransition(accentColor) {
  if (
    document.body.classList.contains("quiet-motion") ||
    /jsdom/i.test(navigator.userAgent || "")
  )
    return;
  document.body.classList.add("theme-transitioning");
  clearTimeout(themeSweepTimer);

  let beam = document.querySelector("#themeSweepBeam");
  if (!beam) {
    beam = document.createElement("div");
    beam.id = "themeSweepBeam";
    beam.setAttribute("aria-hidden", "true");
    document.body.appendChild(beam);
  }
  beam.style.setProperty("--sweep-accent", accentColor || "var(--accent)");
  beam.classList.remove("sweeping-a", "sweeping-b");
  beam.dataset.sweepParity = beam.dataset.sweepParity === "1" ? "0" : "1";
  beam.classList.add(beam.dataset.sweepParity === "1" ? "sweeping-a" : "sweeping-b");

  themeSweepTimer = setTimeout(() => {
    document.body.classList.remove("theme-transitioning");
    beam?.classList.remove("sweeping-a", "sweeping-b");
  }, 300);
}
function setSuiteTheme(id) {
  const found = SUITE_THEMES.find((t) => t.id === id) || SUITE_THEMES[0];
  runThemeSweepTransition(found.accent);
  cache.set("suite-theme", found.id);
  applyExperience();
  document.querySelectorAll(".mobile-theme-btn").forEach((btn) => {
    btn.classList.toggle("active", btn.dataset.themeId === found.id);
  });
  if (page === "dashboard") renderMobilePixelBanner();
  toast(`tema: ${found.name}`);
}
function applyExperience() {
  const theme = currentSuiteTheme();
  document.body.dataset.theme = theme.id;
  const metaTheme = document.querySelector('meta[name="theme-color"]');
  if (metaTheme) metaTheme.setAttribute("content", theme.bg);
  document.body.classList.toggle("graphics-safe", graphicsSafeMode());
  document.body.classList.toggle(
    "quiet-motion",
    cache.get("reduce-motion") === true,
  );
  document.body.classList.toggle(
    "quiet-glass",
    cache.get("reduce-glass") === true,
  );
  document.body.dataset.page = page;
}
function preference(key, value) {
  cache.set(key, value);
  applyExperience();
}
function moreMenu() {
  const isLocalPc =
    location.hostname === "localhost" || location.hostname === "127.0.0.1";
  openModal(
    `<h2>&gt; seu espaço</h2><div class="settings-actions"><button class="btn" onclick="closeModal();nav('profile','summary')">perfil &amp; selos</button><button class="btn" onclick="closeModal();nav('profile','evolution')">evolução</button><button class="btn" onclick="closeModal();nav('report')">relatórios</button>${isLocalPc ? `<button class="btn" onclick="closeModal();nav('mobile')">usar no celular</button>` : ""}<button class="btn" onclick="closeModal();nav('settings')">ajustes</button></div>`,
  );
}
const workoutWeek = ["Dom", "Seg", "Ter", "Qua", "Qui", "Sex", "Sáb"];
function scheduledDays(schedule = "") {
  const words = schedule
    .normalize("NFD")
    .replace(/[\u0300-\u036f]/g, "")
    .toLowerCase()
    .split(/[^a-z]+/);
  const aliases = [
    ["dom", "domingo"],
    ["seg", "segunda"],
    ["ter", "terca"],
    ["qua", "quar", "quarta"],
    ["qui", "quinta"],
    ["sex", "sexta"],
    ["sab", "sabado"],
  ];
  return aliases.flatMap((names, day) =>
    names.some((name) => words.includes(name)) ? [day] : [],
  );
}
function workoutDayPicker(schedule) {
  const days = scheduledDays(schedule);
  return `<fieldset class="workout-week"><legend>Dias da semana</legend><div>${[1, 2, 3, 4, 5, 6, 0].map((day) => `<label><input type="checkbox" data-workout-day="${day}" ${days.includes(day) ? "checked" : ""} onchange="updateWorkoutDays()"><span>${workoutWeek[day]}</span></label>`).join("")}</div><p class="footnote">O início sugere automaticamente o treino marcado para hoje. Sem dias selecionados, ele fica disponível para escolha manual.</p></fieldset>`;
}
function updateWorkoutDays() {
  $("#wschedule").value = [
    ...document.querySelectorAll("[data-workout-day]:checked"),
  ]
    .map((el) => workoutWeek[Number(el.dataset.workoutDay)])
    .join(" / ");
  preserveWork();
}
function syncWorkoutDays() {
  const days = scheduledDays($("#wschedule").value);
  document
    .querySelectorAll("[data-workout-day]")
    .forEach(
      (el) => (el.checked = days.includes(Number(el.dataset.workoutDay))),
    );
}
function homeWorkoutPlan(c, day = date()) {
  const scheduled = c.workouts.filter((w) =>
    scheduledDays(w.schedule).includes(new Date(day + "T12:00:00").getDay()),
  );
  const completed = new Set(
    state.history
      .filter((h) => h.cycleId === c.id && h.date === day)
      .map((h) => h.workout?.id),
  );
  const choice = cache.get("home-choice-" + c.id);
  const selected =
    c.workouts.find((w) => choice?.date === day && choice.id === w.id) ||
    scheduled.find((w) => !completed.has(w.id)) ||
    scheduled[0] ||
    c.workouts[0];
  return { scheduled, selected, completed };
}
function chooseHomeWorkout(wid) {
  cache.set("home-choice-" + cycle().id, { date: date(), id: wid });
  dashboard();
  const hero = document.querySelector(".training-hero");
  if (hero && !document.body.classList.contains("quiet-motion")) {
    hero.classList.remove("kinetic-pulse");
    void hero.offsetWidth;
    hero.classList.add("kinetic-pulse");
  }
}
let homeDayTimer;
let disposeHomeScenes = () => {};
let disposeMobileBanner = () => {};
function graphicsSafeMode() {
  try {
    return sessionStorage.getItem("routine:graphics-safe") === "true";
  } catch {
    return false;
  }
}
function useGraphicsSafeMode() {
  document.body.classList.add("graphics-safe");
  try {
    sessionStorage.setItem("routine:graphics-safe", "true");
  } catch {}
  window.RoutineDiagnostics?.record("R-GFX-006", "desktop");
  disposeHomeScenes();
  document.querySelectorAll(".home-layout iframe").forEach((frame) => {
    const poster = document.createElement("img");
    const query = new URL(frame.src).searchParams;
    poster.src = frame.closest(".workout-banner")
      ? `/brand/workout-banner-${Math.max(0, Math.min(2, Number(query.get("palette")) || 0))}.svg`
      : "/brand/routine-symbol.svg";
    poster.alt = "Routine · visual estático";
    poster.style.cssText =
      "display:block;width:100%;height:100%;object-fit:contain";
    frame.replaceWith(poster);
  });
  document.querySelectorAll(".workout-banner").forEach((banner) => {
    if (!banner.querySelector("img")) {
      const poster = document.createElement("img");
      const preset = Math.max(0, Math.min(2, (Number(banner.querySelector(".pixel-banner-canvas")?.dataset.preset) || 0) % 3));
      poster.src = `/brand/workout-banner-${preset}.svg`;
      poster.alt = "Routine · visual estático";
      poster.style.cssText = "display:block;width:100%;height:100%;object-fit:contain";
      banner.prepend(poster);
    }
  });
}
window.addEventListener("routine:graphics-safe-mode", useGraphicsSafeMode);
function diagnosticsDialog() {
  const report = window.RoutineDiagnostics?.report() || { events: [] };
  openModal(
    `<h2>Diagnóstico do Routine</h2><p class="footnote">Códigos e horários deste aparelho. Não inclui refeições, perfil ou conteúdo dos treinos.</p><pre class="diagnostics-report" tabindex="0">${esc(JSON.stringify(report, null, 2))}</pre><div class="settings-actions"><button class="btn" onclick="copyDiagnostics()">Copiar diagnóstico</button><button class="btn" onclick="useGraphicsSafeMode();closeModal();toast('Efeitos desativados nesta sessão.')">Usar visual estático nesta sessão</button><button class="btn" onclick="closeModal()">Fechar</button></div>`,
  );
}
async function copyDiagnostics() {
  try {
    await navigator.clipboard.writeText(
      JSON.stringify(window.RoutineDiagnostics?.report(), null, 2),
    );
    toast("Diagnóstico copiado.");
  } catch {
    document.querySelector(".diagnostics-report")?.focus();
    toast("Selecione e copie o texto do diagnóstico.");
  }
}
function sceneDissolve() {
  return (
    '<div class="scene-dissolve" aria-hidden="true">' +
    "<i></i>".repeat(6) +
    "</div>"
  );
}
function workoutAverageMinutes(workout) {
  if (!workout) return 0;
  const norm = (s) => String(s || "").trim().toLowerCase();
  const targetName = norm(workout.name);
  const matches = (state?.history || []).filter(
    (h) =>
      Number.isFinite(h?.duration) &&
      h.duration > 0 &&
      (h.workout?.id === workout.id ||
        (targetName && norm(h.workout?.name) === targetName)),
  );
  if (matches.length) {
    const sum = matches.reduce((acc, h) => acc + Number(h.duration), 0);
    return Math.max(1, Math.round(sum / matches.length / 60));
  }
  const totalSec = (workout.exercises || []).reduce((acc, e) => {
    const sets = Math.max(1, Number(e.sets) || 1);
    const workSec =
      e.type === "time"
        ? Math.max(10, Number((String(e.target || "").match(/\d+/g) || ["30"]).at(-1)) || 30)
        : 35;
    const restSec = Math.max(0, Number(e.rest) || 45);
    return acc + sets * (workSec + restSec);
  }, 0);
  return Math.max(1, Math.round(totalSec / 60));
}
function workoutBannerMarkup(index, name, presetIndex = index, workout = null) {
  const safeBanner = Math.max(0, Math.min(2, index % 3));
  const preset = Math.abs(presetIndex) % PIXEL_BANNER_PRESETS.length;
  const totalSets = workout
    ? (workout.exercises || []).reduce((n, e) => n + Math.max(1, Number(e.sets) || 1), 0)
    : 0;
  const avgMin = workout ? workoutAverageMinutes(workout) : 0;
  const tagText = workout
    ? `&gt; ${totalSets} séries · ~${avgMin} min`
    : "&gt; pronto para começar";
  const image = (graphicsSafeMode() || cache.get("reduce-glass") === true)
    ? `<img src="/brand/workout-banner-${safeBanner}.svg" width="1200" height="420" alt="" aria-hidden="true" loading="lazy" decoding="async">`
    : "";
  return `<div class="workout-banner" data-preset-label="${PIXEL_BANNER_PRESETS[preset].label}">${image}<canvas class="pixel-banner-canvas" data-preset="${preset}" aria-hidden="true"></canvas><div class="pixel-banner-center" aria-hidden="true"><div class="pixel-wordmark-badge">ROUTINE</div><div class="pixel-preset-tag">${tagText}</div></div><span aria-hidden="true">${String(preset + 1).padStart(2, "0")}</span></div>`;
}
function renderMobilePixelBanner() {
  disposeMobileBanner();
  const canvas = document.querySelector(".pixel-banner-canvas");
  if (
    !canvas ||
    /jsdom/i.test(navigator.userAgent || "") ||
    typeof canvas.getContext !== "function"
  )
    return;
  const ctx = canvas.getContext("2d");
  if (!ctx) return;
  const banner = canvas.closest(".workout-banner");
  const rect = canvas.getBoundingClientRect();
  const w = Math.max(240, Math.round(rect.width || 360));
  const h = Math.max(140, Math.round(rect.height || 158));
  canvas.width = w;
  canvas.height = h;
  const preset = ((Number(canvas.dataset.preset) || 0) % PIXEL_BANNER_PRESETS.length + PIXEL_BANNER_PRESETS.length) % PIXEL_BANNER_PRESETS.length;
  const spec = PIXEL_BANNER_PRESETS[preset];
  const styles = getComputedStyle(document.body);
  const bg = styles.getPropertyValue("--bg-deep").trim() || "#080910";
  const blendWeights = [0.35, 0.7, 1.0, 0.85, 0.45];
  const ramp = [0, 1, 2, 3, 4].map((i) => {
    const baseColor = styles.getPropertyValue(`--field-${i}`).trim() || "#82fb9c";
    return spec.blend > 0
      ? blendHex(baseColor, spec.tint, spec.blend * blendWeights[i])
      : baseColor;
  });
  const cell = 10;
  const px = 8;
  const cols = Math.ceil(w / cell);
  const rows = Math.ceil(h / cell);
  const hash = (x, y) => {
    let v = (x * 374761393 + y * 668265263 + (preset + 1) * 1442695041) >>> 0;
    v = Math.imul(v ^ (v >>> 13), 1274126177) >>> 0;
    return ((v ^ (v >>> 16)) & 0xffff) / 65535;
  };
  // Precompute eligible edge cells (strictly outside center safe zone)
  const cells = [];
  for (let r = 0; r < rows; r++) {
    const ny = r / Math.max(1, rows - 1);
    for (let c = 0; c < cols; c++) {
      const nx = c / Math.max(1, cols - 1);
      const dx = (nx - 0.5) / 0.36;
      const dy = (ny - 0.5) / 0.38;
      const d2 = dx * dx + dy * dy;
      if (d2 < 1.0) continue;
      const clearance = Math.min(1, (d2 - 1.0) / 0.55);
      const edgeX = Math.abs(nx - 0.5) * 2;
      const edgeY = Math.abs(ny - 0.5) * 2;
      let base = Math.pow(edgeX, 1.55) * 0.72 + Math.pow(ny, 2.0) * 0.52;
      if (preset === 1) base += (r % 3 === 0 ? 0.25 : -0.08) * edgeX;
      else if (preset === 2)
        base += (Math.abs(((c + r) % 6) - 3) < 2 ? 0.28 : -0.1) * Math.max(edgeX, edgeY);
      else if (preset === 3)
        base += (0.5 + 0.5 * Math.sin(Math.hypot(nx - 0.5, ny - 0.5) * 26)) * 0.35;
      else if (preset === 4)
        base += (0.5 + 0.5 * Math.sin(nx * 10 + Math.cos(ny * 6))) * 0.32;
      else if (preset === 5)
        base += (((c + r) & 1) === 0 ? 0.24 : -0.12) * Math.max(edgeX, edgeY);
      else if (preset >= 6)
        base += (0.5 + 0.5 * Math.cos(Math.atan2(ny - 0.5, nx - 0.5) * (preset + 1))) * 0.34;
      const threshold = Math.max(0, Math.min(0.92, base * clearance));
      const h1 = hash(c, r);
      const h2 = hash(c + 17, r + 31);
      if (h1 > threshold + 0.14) continue;
      cells.push({
        c,
        r,
        x: c * cell,
        y: r * cell,
        nx,
        ny,
        threshold,
        h1,
        h2,
        phase: h2 * Math.PI * 2,
        angle: Math.atan2(ny - 0.5, nx - 0.5),
        dist: Math.hypot(nx - 0.5, ny - 0.5),
      });
    }
  }

  const ripples = [];
  const spawnRipple = (clientX, clientY) => {
    const bounds = canvas.getBoundingClientRect();
    if (!bounds.width || !bounds.height) return;
    ripples.push({
      x: (clientX - bounds.left) / bounds.width,
      y: (clientY - bounds.top) / bounds.height,
      born: performance.now(),
    });
    if (ripples.length > 5) ripples.shift();
  };
  let lastDrag = 0;
  const onPointerDown = (e) => spawnRipple(e.clientX, e.clientY);
  const onPointerMove = (e) => {
    if (e.buttons || e.pointerType === "touch") {
      const now = performance.now();
      if (now - lastDrag > 90) {
        lastDrag = now;
        spawnRipple(e.clientX, e.clientY);
      }
    }
  };
  banner?.addEventListener("pointerdown", onPointerDown, { passive: true });
  banner?.addEventListener("pointermove", onPointerMove, { passive: true });

  const drawFrame = (now) => {
    const t = now * 0.001;
    // Prune expired ripples (> 950ms)
    while (ripples.length && now - ripples[0].born > 950) ripples.shift();
    ctx.fillStyle = bg;
    ctx.fillRect(0, 0, w, h);
    for (let i = 0; i < cells.length; i++) {
      const p = cells[i];
      let wave = Math.sin(t * 1.9 + p.phase) * 0.11;
      if (preset === 1) wave += Math.sin(p.ny * 10 - t * 3.2 + p.c * 0.6) * 0.13;
      else if (preset === 2) wave += Math.sin((p.c + p.r) * 0.7 - t * 2.8) * 0.13;
      else if (preset === 3) wave += Math.sin(p.dist * 18 - t * 3.4) * 0.14;
      else if (preset === 4) wave += Math.sin(p.nx * 9 + t * 2.4 + Math.cos(p.ny * 5)) * 0.13;
      else if (preset >= 6) wave += Math.sin(p.angle * 3 - t * 2.6) * 0.12;

      let rippleBoost = 0;
      for (let k = 0; k < ripples.length; k++) {
        const rp = ripples[k];
        const age = (now - rp.born) / 950;
        const radius = age * 0.85;
        const d = Math.hypot(p.nx - rp.x, (p.ny - rp.y) * (h / w));
        const band = Math.max(0, 1 - Math.abs(d - radius) / 0.14);
        rippleBoost = Math.max(rippleBoost, band * (1 - age) * 0.85);
      }

      const activeThreshold = p.threshold + wave + rippleBoost * 0.35;
      if (p.h1 > activeThreshold) continue;
      const shimmer = 0.5 + 0.5 * Math.sin(t * 2.5 + p.phase);
      const energy = Math.min(
        0.999,
        p.threshold * 0.52 + p.h2 * 0.25 + shimmer * 0.22 + rippleBoost * 0.55,
      );
      ctx.fillStyle = ramp[Math.min(4, Math.max(0, Math.floor(energy * 5)))];
      ctx.fillRect(p.x, p.y, px, px);
    }
  };

  drawFrame(performance.now());
  const quiet =
    document.body.classList.contains("quiet-motion") ||
    window.matchMedia?.("(prefers-reduced-motion: reduce)").matches;
  if (quiet || typeof requestAnimationFrame !== "function") {
    disposeMobileBanner = () => {
      banner?.removeEventListener("pointerdown", onPointerDown);
      banner?.removeEventListener("pointermove", onPointerMove);
      disposeMobileBanner = () => {};
    };
    return;
  }

  let rafId = 0;
  let lastTick = 0;
  let stopped = false;
  let inView = true;

  const stopLoop = () => {
    if (rafId) {
      cancelAnimationFrame(rafId);
      rafId = 0;
    }
  };
  const loop = (now) => {
    rafId = 0;
    if (stopped || !canvas.isConnected || document.hidden || !inView) return;
    if (now - lastTick >= 66) {
      lastTick = now;
      drawFrame(now);
    }
    rafId = requestAnimationFrame(loop);
  };
  const startLoop = () => {
    if (stopped || !canvas.isConnected || document.hidden || !inView || rafId) return;
    rafId = requestAnimationFrame(loop);
  };
  const onVisibility = () => {
    if (document.hidden) stopLoop();
    else startLoop();
  };
  const bannerObserver =
    typeof IntersectionObserver === "function"
      ? new IntersectionObserver(
          (entries) => {
            inView = entries[0]?.isIntersecting !== false;
            if (inView) startLoop();
            else stopLoop();
          },
          { threshold: 0.05 },
        )
      : null;
  bannerObserver?.observe(canvas);
  document.addEventListener("visibilitychange", onVisibility);
  startLoop();

  disposeMobileBanner = () => {
    stopped = true;
    stopLoop();
    bannerObserver?.disconnect();
    document.removeEventListener("visibilitychange", onVisibility);
    banner?.removeEventListener("pointerdown", onPointerDown);
    banner?.removeEventListener("pointermove", onPointerMove);
    disposeMobileBanner = () => {};
  };
}
function reliquaryTierMarkup(streakInfo) {
  const currentStreak =
    typeof streakInfo === "object" ? streakInfo.activeStreak : Number(streakInfo) || 0;
  const shields = typeof streakInfo === "object" ? streakInfo.availableShields : 0;
  let tier = null;
  if (currentStreak >= 30) tier = "✦ 30d · lendário";
  else if (currentStreak >= 21) tier = "★★★ 21d · hábito forjado";
  else if (currentStreak >= 10) tier = "★★ 10d · consistência bruta";
  else if (currentStreak >= 5) tier = "★ 5d · ritmo travado";
  const shieldHint = shields
    ? `<span class="reliquary-shield-pill" title="Escudo protege a sequência automaticamente em dias sem treino">◈ ${shields}/2 ${shields === 1 ? "escudo" : "escudos"}</span>`
    : "";
  if (tier) {
    return `<div class="reliquary-tier-row"><span class="reliquary-tier-badge">${tier}</span>${shieldHint}</div>`;
  }
  const pips = [0, 1, 2, 3, 4]
    .map((i) => `<i class="${i < currentStreak ? "lit" : ""}"></i>`)
    .join("");
  return `<div class="reliquary-5d-row"><div class="reliquary-5d-pips" aria-hidden="true">${pips}</div><span class="reliquary-5d-label">selo 5d · ${currentStreak}/5</span>${shieldHint}</div>`;
}
function reliquaryBadgeMarkup(currentStreak) {
  const unlocked = currentStreak >= 5;
  return `<div class="reliquary-plaque ${unlocked ? "unlocked" : ""}"><img src="/brand/routine-symbol.svg" alt="Routine" width="44" height="44"></div>`;
}
function mobileHeatmapMarkup(streakInfo = null) {
  const trained = new Set(state.history.map((h) => h.date));
  const protectedSet = streakInfo?.protectedDates || new Set();
  const nowDate = new Date();
  const todayIso = date(nowDate);
  const weekEnd = new Date(
    nowDate.getFullYear(),
    nowDate.getMonth(),
    nowDate.getDate() + (6 - nowDate.getDay()),
    12,
    0,
    0,
  );
  const startDay = new Date(weekEnd);
  startDay.setDate(startDay.getDate() - 27);
  const dowHeaders = ["D", "S", "T", "Q", "Q", "S", "S"]
    .map((d) => `<span class="mobile-heatmap-dow">${d}</span>`)
    .join("");
  const cells = [];
  let activeDays = 0;
  let elapsedDays = 0;
  for (let i = 0; i < 28; i++) {
    const d = new Date(startDay);
    d.setDate(d.getDate() + i);
    const key = date(d);
    const brDate = typeof fmtDateBr === "function" ? fmtDateBr(key) : key;
    const isFuture = key > todayIso;
    const isTrained = !isFuture && trained.has(key);
    const isProtected = !isFuture && !isTrained && protectedSet.has(key);
    const cls = ["mobile-heatmap-cell"];
    if (!isFuture) elapsedDays++;
    if (isFuture) cls.push("future");
    else if (isTrained) {
      cls.push("done");
      activeDays++;
    } else if (isProtected) {
      cls.push("protected");
    }
    if (key === todayIso) cls.push("today");
    const statusText = isFuture
      ? "por vir"
      : isTrained
        ? "treino concluído"
        : isProtected
          ? "protegido por escudo"
          : "sem treino";
    cells.push(`<i class="${cls.join(" ")}" title="${brDate} · ${statusText}"></i>`);
  }
  return `<div class="mobile-heatmap"><div class="mobile-heatmap-head"><span class="mobile-heatmap-title">&gt; calendário (dom–sáb)</span><span class="mobile-heatmap-count">${activeDays}/${elapsedDays} dias ativos</span></div><div class="mobile-heatmap-dows" aria-hidden="true">${dowHeaders}</div><div class="mobile-heatmap-grid" aria-hidden="true">${cells.join("")}</div></div>`;
}
function manageHomeScenes() {
  disposeHomeScenes();
  const frames = [...document.querySelectorAll(".home-layout iframe")];
  const ratios = new Map(frames.map((frame) => [frame, 1]));
  function onSceneMessage(event) {
    if (
      event.origin !== location.origin ||
      !frames.some((f) => f.contentWindow === event.source)
    )
      return;
    if (event.data?.type === "routine:scene-ready") update();
    if (event.data?.type === "routine:scene-state") {
      const data = event.data;
      if (
        [data.paused, data.hostActive, data.running, data.failed].every(
          (v) => typeof v === "boolean",
        ) &&
        Number.isFinite(data.elapsed)
      ) {
        window.RoutineSceneStatuses ||= [];
        window.RoutineSceneStatuses[
          frames.findIndex((f) => f.contentWindow === event.source)
        ] = {
          time: new Date().toISOString(),
          paused: data.paused,
          hostActive: data.hostActive,
          running: data.running,
          documentHidden: data.documentHidden === true,
          visible: data.visible !== false,
          failed: data.failed,
          elapsed: data.elapsed,
        };
      }
    }
    if (event.data?.type === "routine:scene-error")
      window.RoutineDiagnostics?.record(event.data.code, "graphics");
    if (event.data?.type === "routine:scene-metrics") {
      const index = frames.findIndex((f) => f.contentWindow === event.source);
      const data = event.data;
      if (
        [data.fps, data.width, data.height, data.quality].every(Number.isFinite)
      ) {
        window.RoutineSceneMetrics ||= [];
        window.RoutineSceneMetrics[index] = {
          time: new Date().toISOString(),
          fps: data.fps,
          width: data.width,
          height: data.height,
          quality: data.quality,
        };
      }
    }
  }
  window.addEventListener("message", onSceneMessage);
  function update() {
    const candidates = frames.filter((frame) => {
      const bounds = frame.getBoundingClientRect();
      // Recheck actual layout on readiness/focus, not a stale initial IO result.
      if (bounds.width && bounds.height)
        return (
          bounds.bottom > 0 &&
          bounds.right > 0 &&
          bounds.top < innerHeight &&
          bounds.left < innerWidth
        );
      return ratios.get(frame) > 0;
    });
    for (const frame of frames) {
      const active = !document.hidden && candidates.includes(frame);
      frame.contentWindow?.postMessage(
        {
          type: "routine:scene-visibility",
          active,
          compact: innerWidth <= 640,
        },
        location.origin,
      );
    }
  }
  const observer =
    typeof IntersectionObserver === "function"
      ? new IntersectionObserver(
          (entries) => {
            for (const entry of entries)
              ratios.set(
                entry.target,
                entry.isIntersecting ? entry.intersectionRatio : 0,
              );
            update();
          },
          { threshold: [0, 0.1, 0.25, 0.5, 0.75, 1] },
        )
      : null;
  frames.forEach((frame) => {
    observer?.observe(frame);
    frame.addEventListener("load", update);
  });
  document.addEventListener("visibilitychange", update);
  window.addEventListener("pageshow", update);
  window.addEventListener("focus", update);
  update();
  disposeHomeScenes = () => {
    disposeMobileBanner();
    observer?.disconnect();
    frames.forEach((frame) => {
      frame.removeEventListener("load", update);
    });
    window.removeEventListener("message", onSceneMessage);
    document.removeEventListener("visibilitychange", update);
    window.removeEventListener("pageshow", update);
    window.removeEventListener("focus", update);
    disposeHomeScenes = () => {};
  };
}
function getHydrationDayData(targetDate = date()) {
  const hyd = state.hydration || {};
  const goalMl = Number.isInteger(hyd.goalMl) && hyd.goalMl >= 250 ? hyd.goalMl : 3000;
  const presetMl = Number.isInteger(hyd.presetMl) && hyd.presetMl >= 50 ? hyd.presetMl : 1000;
  const presetName = String(hyd.presetName || "").trim() || formatMlBr(presetMl);
  const day = hyd.days?.[targetDate] || { totalMl: 0, entries: [] };
  const totalMl = Math.max(0, Number(day.totalMl) || 0);
  const pct = goalMl > 0 ? Math.round((totalMl * 100) / goalMl) : 0;
  return { goalMl, presetMl, presetName, totalMl, pct, canUndo: totalMl > 0 };
}

const WATER_PIXEL_UNDO_SVG =
  '<svg viewBox="0 0 12 12" width="13" height="13" fill="currentColor" shape-rendering="crispEdges" aria-hidden="true"><rect x="4" y="2" width="1" height="1"/><rect x="3" y="3" width="1" height="1"/><rect x="2" y="4" width="7" height="1"/><rect x="3" y="5" width="1" height="1"/><rect x="4" y="6" width="1" height="1"/><rect x="9" y="5" width="1" height="4"/><rect x="4" y="9" width="5" height="1"/></svg>';
const WATER_PIXEL_GEAR_SVG =
  '<svg viewBox="0 0 12 12" width="12" height="12" fill="currentColor" shape-rendering="crispEdges" aria-hidden="true"><rect x="5" y="1" width="2" height="2"/><rect x="5" y="9" width="2" height="2"/><rect x="1" y="5" width="2" height="2"/><rect x="9" y="5" width="2" height="2"/><rect x="3" y="3" width="6" height="6"/><rect x="5" y="5" width="2" height="2" fill="var(--bg)"/></svg>';

function hydrationWidgetMarkup(targetDate = date(), compact = false) {
  const d = getHydrationDayData(targetDate);
  const fillPct = Math.min(100, Math.max(0, d.pct));
  const remaining = Math.max(0, d.goalMl - d.totalMl);
  const met = d.totalMl >= d.goalMl;
  const segCount = compact ? 6 : 10;
  const litSegs = Math.round((fillPct / 100) * segCount);
  const segs = Array.from({ length: segCount }, (_, i) => `<i class="${i < litSegs ? "lit" : ""}"></i>`).join("");
  const statusLine = met
    ? `Meta batida! · padrão: ${esc(formatMlBr(d.presetMl))}`
    : `Faltam ${esc(formatMlBr(remaining))} · padrão: ${esc(formatMlBr(d.presetMl))}`;
  return `<section class="card hydration-card ${compact ? "compact" : ""} ${met ? "goal-met" : ""}" data-water-date="${esc(targetDate)}" data-ml="${d.totalMl}" data-pct="${d.pct}" data-lit="${litSegs}"><div class="sectionhead"><span class="eyebrow">${compact ? "&gt; HIDRATAÇÃO" : "&gt; HIDRATAÇÃO DE HOJE"}</span><div class="water-head-right"><span class="tag water-pct-tag">${met ? "✓ " : ""}${d.pct}%</span><button type="button" class="btn small water-cfg-btn" title="Configurar meta diária e recipiente" aria-label="Configurar meta de água" onclick="openWaterConfigModal()">${WATER_PIXEL_GEAR_SVG}</button></div></div><div class="water-layout"><div class="water-tank" aria-hidden="true"><div class="water-cap"></div><div class="water-body"><div class="water-fill" style="--water-offset:${100 - fillPct}%"><div class="water-wave"></div><div class="water-bubbles"><i></i><i></i><i></i></div></div><div class="water-ticks"><i></i><i></i><i></i></div></div></div><div class="water-info"><div class="water-amount"><strong>${esc(formatMlBr(d.totalMl))}</strong><span>/ ${esc(formatMlBr(d.goalMl))}</span></div><p class="water-sub">${statusLine}</p><div class="water-segments">${segs}</div><div class="water-actions"><button type="button" class="btn primary small water-preset-btn" onclick="addWater(${d.presetMl}, '${esc(targetDate)}')">+ ${esc(formatMlBr(d.presetMl))}</button><button type="button" class="btn small water-manual-btn" onclick="openWaterManualModal('${esc(targetDate)}')">+ manual</button><button type="button" class="btn small water-undo-btn" ${d.canUndo ? "" : "disabled"} title="Desfazer último registro" aria-label="Desfazer último registro de água" onclick="undoWater('${esc(targetDate)}')">${WATER_PIXEL_UNDO_SVG}</button></div></div></div></section>`;
}

function animateHydrationNumbers(card, amountEl, pctTagEl, fromMl, toMl, fromPct, toPct, met) {
  if (card._waterNumRaf) cancelAnimationFrame(card._waterNumRaf);
  const quiet =
    document.body.classList.contains("quiet-motion") ||
    /jsdom/i.test(navigator.userAgent || "") ||
    typeof requestAnimationFrame !== "function";
  if (quiet || (fromMl === toMl && fromPct === toPct)) {
    if (amountEl) amountEl.textContent = formatMlBr(toMl);
    if (pctTagEl) pctTagEl.textContent = `${met ? "✓ " : ""}${toPct}%`;
    return;
  }
  const start = performance.now();
  const duration = 320;
  const step = (now) => {
    if (!card.isConnected) return;
    const t = Math.min(1, (now - start) / duration);
    const eased = 1 - Math.pow(1 - t, 3);
    const curMl = Math.round(fromMl + (toMl - fromMl) * eased);
    const curPct = Math.round(fromPct + (toPct - fromPct) * eased);
    if (amountEl) amountEl.textContent = formatMlBr(curMl);
    if (pctTagEl) pctTagEl.textContent = `${met && t >= 1 ? "✓ " : ""}${curPct}%`;
    if (t < 1) {
      card._waterNumRaf = requestAnimationFrame(step);
    } else {
      card._waterNumRaf = 0;
    }
  };
  card._waterNumRaf = requestAnimationFrame(step);
}

function refreshHydrationWidgetsInDom(targetDate, splash = false) {
  const d = getHydrationDayData(targetDate);
  const fillPct = Math.min(100, Math.max(0, d.pct));
  const remaining = Math.max(0, d.goalMl - d.totalMl);
  const met = d.totalMl >= d.goalMl;
  const statusLine = met
    ? `Meta batida! · padrão: ${formatMlBr(d.presetMl)}`
    : `Faltam ${formatMlBr(remaining)} · padrão: ${formatMlBr(d.presetMl)}`;
  const quiet = document.body.classList.contains("quiet-motion");

  document.querySelectorAll(`.hydration-card[data-water-date="${targetDate}"]`).forEach((card) => {
    const prevMl = Number(card.dataset.ml ?? d.totalMl);
    const prevPct = Number(card.dataset.pct ?? d.pct);
    const prevLit = Number(card.dataset.lit ?? 0);

    card.classList.toggle("goal-met", met);
    card.dataset.ml = String(d.totalMl);
    card.dataset.pct = String(d.pct);

    const fillEl = card.querySelector(".water-fill");
    if (fillEl) fillEl.style.setProperty("--water-offset", `${100 - fillPct}%`);

    const segs = card.querySelectorAll(".water-segments i");
    const segCount = segs.length || (card.classList.contains("compact") ? 6 : 10);
    const litSegs = Math.round((fillPct / 100) * segCount);
    card.dataset.lit = String(litSegs);
    segs.forEach((seg, idx) => {
      const lit = idx < litSegs;
      const wasLit = idx < prevLit;
      seg.classList.toggle("lit", lit);
      seg.classList.remove("lit-pop");
      if (!quiet && lit && !wasLit) {
        seg.style.setProperty("--seg-delay", `${Math.max(0, idx - prevLit) * 40}ms`);
        seg.classList.add("lit-pop");
      } else {
        seg.style.removeProperty("--seg-delay");
      }
    });

    const amountStrong = card.querySelector(".water-amount strong");
    const amountGoal = card.querySelector(".water-amount span");
    if (amountGoal) amountGoal.textContent = `/ ${formatMlBr(d.goalMl)}`;
    const pctTag = card.querySelector(".water-pct-tag");
    animateHydrationNumbers(card, amountStrong, pctTag, prevMl, d.totalMl, prevPct, d.pct, met);

    const subEl = card.querySelector(".water-sub");
    if (subEl) subEl.textContent = statusLine;

    const presetBtn = card.querySelector(".water-preset-btn");
    if (presetBtn) {
      presetBtn.textContent = `+ ${formatMlBr(d.presetMl)}`;
      presetBtn.setAttribute("onclick", `addWater(${d.presetMl}, '${targetDate}')`);
    }
    const undoBtn = card.querySelector(".water-undo-btn");
    if (undoBtn) undoBtn.disabled = !d.canUndo;

    if (splash && !quiet) {
      card.classList.remove("water-splash");
      clearTimeout(card._waterSplashTimer);
      pctTag?.classList.remove("pct-pop");
      const applySplash = () => {
        if (!card.isConnected) return;
        card.classList.add("water-splash");
        pctTag?.classList.add("pct-pop");
      };
      if (typeof requestAnimationFrame === "function" && !/jsdom/i.test(navigator.userAgent || "")) {
        requestAnimationFrame(applySplash);
      } else {
        applySplash();
      }
      card._waterSplashTimer = setTimeout(() => {
        card.classList.remove("water-splash");
        pctTag?.classList.remove("pct-pop");
      }, 560);
    }
  });
}

async function applyHydrationMutation(body, targetDate, splash = false) {
  if (busy) return toast("Aguarde a sincronização atual.");
  const previous = clone(state);
  const optimisticHyd = structuredClone(state.hydration || { goalMl: 3000, presetMl: 1000, presetName: "garrafa 1L", days: {} });
  optimisticHyd.days = optimisticHyd.days || {};

  if (body.action === "add") {
    const prevDay = optimisticHyd.days[targetDate] || { totalMl: 0, entries: [] };
    const nextTotal = Math.min(50000, (prevDay.totalMl || 0) + body.ml);
    const entries = [...(prevDay.entries || []).slice(-199), { id: "h_" + id(), ml: body.ml, at: Date.now() }];
    optimisticHyd.days[targetDate] = { totalMl: nextTotal, entries };
  } else if (body.action === "undo") {
    const prevDay = optimisticHyd.days[targetDate];
    if (!prevDay || prevDay.totalMl <= 0) return;
    const entries = [...(prevDay.entries || [])];
    const last = entries.pop();
    const delta = last ? last.ml : optimisticHyd.presetMl || 1000;
    optimisticHyd.days[targetDate] = { totalMl: Math.max(0, prevDay.totalMl - delta), entries };
  } else if (body.action === "config") {
    optimisticHyd.goalMl = body.goalMl;
    optimisticHyd.presetMl = body.presetMl;
    optimisticHyd.presetName = body.presetName;
  }

  state.hydration = optimisticHyd;
  refreshHydrationWidgetsInDom(targetDate, splash);

  try {
    const response = await fetch("/api/hydration", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify(body),
      signal: AbortSignal.timeout(8000),
    });
    const data = await response.json();
    if (!response.ok) throw Error(data.error || "Falha ao registrar hidratação.");
    state = data.state;
    revision = data.revision;
    cacheServerState(data);
    connected = true;
    updateSyncStatus();
    refreshHydrationWidgetsInDom(targetDate, false);
    return true;
  } catch {
    // Offline fallback: salva via outbox local sem perder registros
    const next = clone(previous);
    next.hydration = optimisticHyd;
    await save(next);
    refreshHydrationWidgetsInDom(targetDate, false);
    return true;
  }
}

async function addWater(ml, targetDate = date()) {
  const before = getHydrationDayData(targetDate);
  const ok = await applyHydrationMutation({ action: "add", date: targetDate, ml }, targetDate, true);
  if (ok) {
    const after = getHydrationDayData(targetDate);
    if (after.totalMl >= after.goalMl && before.totalMl < after.goalMl)
      toast("Meta de hidratação batida hoje!");
    else
      toast(`+${formatMlBr(ml)} registrado (${formatMlBr(after.totalMl)}).`);
  }
}

async function undoWater(targetDate = date()) {
  const ok = await applyHydrationMutation({ action: "undo", date: targetDate }, targetDate, false);
  if (ok) toast("Último registro de água desfeito.");
}

function openWaterManualModal(targetDate = date()) {
  openModal(
    `<h2>&gt; registrar água</h2><p class="footnote">Toque em um volume rápido ou digite os ml exatos.</p><div class="water-quick-chips">${[200, 250, 350, 500, 750, 1000].map((v) => `<button type="button" class="btn small" onclick="closeModal();addWater(${v}, '${esc(targetDate)}')">+ ${formatMlBr(v)}</button>`).join("")}</div><label for="waterManualMl">Volume personalizado (ml)</label><input id="waterManualMl" type="number" min="1" max="5000" value="300"><div class="timeractions"><button type="button" class="btn" onclick="closeModal()">Cancelar</button><button type="button" class="btn primary" onclick="submitManualWater('${esc(targetDate)}')">Registrar</button></div>`,
  );
}

function submitManualWater(targetDate) {
  const ml = Math.round(Number($("#waterManualMl")?.value));
  if (!Number.isInteger(ml) || ml < 1 || ml > 5000) return toast("Informe entre 1 e 5000 ml.");
  closeModal();
  addWater(ml, targetDate);
}

function openWaterConfigModal() {
  const d = getHydrationDayData(date());
  openModal(
    `<h2>&gt; meta de água</h2><p class="footnote">Configure sua meta diária e seu recipiente favorito de 1 clique.</p><div class="water-quick-chips"><button type="button" class="btn small" onclick="$('#waterPresetMl').value=250;$('#waterPresetName').value='copo 250 ml'">Copo 250 ml</button><button type="button" class="btn small" onclick="$('#waterPresetMl').value=500;$('#waterPresetName').value='garrafa 500 ml'">Garrafa 500 ml</button><button type="button" class="btn small" onclick="$('#waterPresetMl').value=1000;$('#waterPresetName').value='garrafa 1 L'">Garrafa 1 L</button></div><label for="waterGoalMl">Meta diária (ml)</label><input id="waterGoalMl" type="number" min="250" max="15000" value="${d.goalMl}"><label for="waterPresetMl">Recipiente padrão (ml)</label><input id="waterPresetMl" type="number" min="50" max="5000" value="${d.presetMl}"><label for="waterPresetName">Nome do recipiente</label><input id="waterPresetName" maxlength="40" value="${esc(d.presetName)}"><div class="timeractions"><button type="button" class="btn" onclick="closeModal()">Cancelar</button><button type="button" class="btn primary" onclick="submitWaterConfig()">Salvar meta</button></div>`,
  );
}

async function submitWaterConfig() {
  const goalMl = Math.round(Number($("#waterGoalMl")?.value));
  const presetMl = Math.round(Number($("#waterPresetMl")?.value));
  const presetName = ($("#waterPresetName")?.value || "").trim() || formatMlBr(presetMl);
  if (!Number.isInteger(goalMl) || goalMl < 250 || goalMl > 15000) return toast("Meta entre 250 e 15000 ml.");
  if (!Number.isInteger(presetMl) || presetMl < 50 || presetMl > 5000) return toast("Recipiente entre 50 e 5000 ml.");
  closeModal();
  await applyHydrationMutation({ action: "config", goalMl, presetMl, presetName }, date(), false);
  toast(`Meta atualizada: ${formatMlBr(goalMl)}`);
}

function dashboard() {
  disposeHomeScenes();
  today = date();
  clearTimeout(homeDayTimer);
  const midnight = new Date();
  midnight.setHours(24, 0, 0, 50);
  homeDayTimer = setTimeout(() => {
    if (page === "dashboard") render();
  }, midnight - new Date());
  const c = cycle(),
    records = state.history.filter((h) => h.cycleId === c.id),
    pct = Math.min(100, Math.round((records.length / c.goal) * 100));
  const { selected, scheduled, completed } = homeWorkoutPlan(c);
  const isScheduled = selected && scheduled.some((w) => w.id === selected.id);
  const status = !selected
    ? "Seu plano começa aqui"
    : isScheduled
      ? completed.has(selected.id)
        ? "Treino de hoje concluído"
        : `Hoje é dia de ${selected.name}`
      : scheduled.length
        ? "Outro treino, no seu ritmo"
        : "Hoje é dia de descanso";
  const workoutIdx = Math.max(0, c.workouts.indexOf(selected));
  const banner = workoutIdx % 3;
  const heroTint = workoutThemeTint(workoutIdx);
  const streakInfo =
    typeof calculateStreakWithShields === "function"
      ? calculateStreakWithShields(state.history)
      : { activeStreak: streak(), availableShields: 0, protectedDates: new Set() };
  const currentStreak = streakInfo.activeStreak;
  const workoutPills =
    c.workouts.length > 1
      ? `<div class="mobile-workout-pills" aria-label="Alternar treino">${c.workouts
          .map(
            (w, idx) =>
              `<button type="button" style="--pill-tint:${workoutThemeTint(idx)}" class="${selected && selected.id === w.id ? "active-pill" : ""}" onclick="chooseHomeWorkout('${w.id}')">${String(idx + 1).padStart(2, "0")}</button>`,
          )
          .join("")}</div>`
      : "";
  const totalSets = selected
    ? selected.exercises.reduce((n, e) => n + e.sets, 0)
    : 0;
  const heroScheduleLine = selected
    ? `${selected.schedule || "Ritmo livre"} · ${totalSets} séries · ${selected.exercises.length} exercícios`
    : "Escolha seu ritmo e construa sua rotina.";
  const reliquaryScene = `<div class="routine-scene-static">${reliquaryBadgeMarkup(currentStreak)}</div>`;
  $("#app").innerHTML =
    `<section class="home-intro"><div><span class="eyebrow">01 // ROUTINE</span><h1>Sua rotina.<br>Em movimento<span>.</span></h1><p>Treine. Registre. Continue evoluindo.</p></div><button class="btn cycle-chip" onclick="cycleDialog()">${esc(c.name)} ▾</button></section><div class="home-layout"><section class="training-hero" style="--workout-tint:${heroTint}">${workoutBannerMarkup(banner, selected?.name, workoutIdx, selected)}<div class="hero-content"><div class="hero-head-row"><span class="eyebrow hero-status-pill">${esc(status)}</span>${workoutPills}</div><h2>${esc(selected?.name || "Seu plano começa aqui")}</h2><p class="hero-meta">${esc(heroScheduleLine)}</p>${!scheduled.length && selected ? '<p class="home-schedule-note">Nenhum treino marcado para hoje. Descanse ou escolha um treino acima.</p>' : scheduled.length > 1 ? `<p class="home-schedule-note">${scheduled.length} treinos marcados para hoje. Escolha qual fazer.</p>` : ""}${selected ? `<div class="home-workout-select-wrap"><label for="homeWorkout">Escolher treino</label><select id="homeWorkout" onchange="chooseHomeWorkout(this.value)">${c.workouts.map((w) => `<option value="${w.id}" ${selected.id === w.id ? "selected" : ""}>${esc(w.name)} · ${w.exercises.reduce((n, e) => n + e.sets, 0)} séries</option>`).join("")}</select></div><button class="btn primary hero-start" onclick="audio();configureTraining('${selected.id}')">▶ Treinar agora</button>` : '<button class="btn primary" onclick="nav(\'workouts\')">Criar meu treino</button>'}<button class="hero-link" onclick="nav('workouts')">Explorar meus treinos →</button></div></section><section class="cycle-panel"><div class="sectionhead"><span class="eyebrow">&gt; CONSTÂNCIA</span><button class="btn small" onclick="nav('profile','summary')">Perfil &amp; Selos ↗</button></div><div class="reliquary-hero-row">${reliquaryScene}<div class="reliquary-summary"><div class="cycle-total"><strong>${records.length}</strong><span>/ ${c.goal} treinos</span></div><p class="reliquary-pct">${pct}% do objetivo concluído</p>${reliquaryTierMarkup(streakInfo)}</div></div><div class="progress" role="progressbar" aria-label="Progresso dos treinos no ciclo" aria-valuemin="0" aria-valuemax="${c.goal}" aria-valuenow="${Math.min(records.length, c.goal)}"><i style="width:${pct}%"></i></div>${mobileHeatmapMarkup(streakInfo)}<div class="cycle-facts"><button type="button" class="cycle-fact-box cycle-weight-btn" onclick="nav('profile','summary')"><b>${currentStreak}d</b><span>sequência · selos ↗</span></button><button type="button" class="cycle-fact-box cycle-weight-btn" onclick="profileDialog()"><b>${state.profile.weightKnown === false ? "—" : esc(state.profile.weight) + " kg"}</b><span>peso · editar ↗</span></button></div></section>${hydrationWidgetMarkup(today, false)}<section class="daily-lanes"><button onclick="nav('diary')"><span class="lane-icon">${uiIcon("calendar")}</span><span><small>&gt; DIÁRIO ALIMENTAR</small><b>Como foi sua alimentação?</b><em>${state.diary[today]?.status === "complete" ? "Diário finalizado" : "Complete seu diário de hoje"}</em></span><i>${uiIcon("arrow")}</i></button><button onclick="nav('profile','reports')"><span class="lane-icon">${uiIcon("arrow")}</span><span><small>&gt; RELATÓRIOS &amp; EVOLUÇÃO</small><b>Sua evolução tem história.</b><em>Guarde e compartilhe seu progresso</em></span><i>${uiIcon("arrow")}</i></button></section></div>`;
  manageHomeScenes();
  if (typeof requestAnimationFrame === "function" && !/jsdom/i.test(navigator.userAgent || "")) {
    requestAnimationFrame(() => {
      if (page === "dashboard") renderMobilePixelBanner();
    });
  } else {
    renderMobilePixelBanner();
  }
}
function settings() {
  closeControlPopover();
  paintSettings();
}
function paintSettings() {
  const sections = [
    ["profile", "Seu perfil"],
    ["sound", "Som e música"],
    ["appearance", "Aparência"],
    ["training", "Treino"],
    ["data", "Dados e backups"],
    ["help", "Conhecer o Routine"],
  ];
  if (!$("#settingsContent"))
    $("#app").innerHTML =
      heading(
        "DO SEU JEITO",
        "Seu espaço. Suas escolhas.",
        "Ajustes simples para uma rotina que funciona para você.",
      ) +
      `<div class="settings-layout"><nav class="settings-nav" aria-label="Seções de configurações">${sections.map(([key, name]) => `<button class="${key === settingsSection ? "active" : ""}" data-settings-section="${key}">${name}<span>›</span></button>`).join("")}</nav><section id="settingsContent" class="settings-surface"></section></div>`;
  document.querySelectorAll("[data-settings-section]").forEach((button) => {
    button.onclick = () => {
      if (settingsSection === button.dataset.settingsSection) return;
      settingsSection = button.dataset.settingsSection;
      settings();
    };
    const selected = button.dataset.settingsSection === settingsSection;
    button.classList.toggle("active", selected);
    if (selected) button.setAttribute("aria-current", "page");
    else button.removeAttribute("aria-current");
  });
  const content = document.createElement("div");
  content.className = "settings-body";
  if (settingsSection === "profile")
    content.innerHTML = `<span class="eyebrow">PERFIL</span><h2>Seu ponto de partida.</h2><p class="muted">Informações opcionais, guardadas no banco local do Routine.</p><div class="settings-actions"><button class="btn" onclick="profileDialog()">Registrar peso e percepção</button><button class="btn" onclick="welcomeRoutine()">Editar idade, altura e apresentação</button></div>`;
  if (settingsSection === "appearance") {
    const activeTheme = currentSuiteTheme();
    const themeGallery = `<span class="eyebrow">&gt; TEMAS DA SUÍTE</span><div class="mobile-theme-grid">${SUITE_THEMES.map(
      (t) =>
        `<button type="button" data-theme-id="${t.id}" class="btn mobile-theme-btn ${t.id === activeTheme.id ? "active" : ""}" onclick="setSuiteTheme('${t.id}')"><span class="mobile-theme-swatches" aria-hidden="true"><i style="background:${t.bg}"></i><i style="background:${t.surface}"></i><i style="background:${t.accent}"></i></span><span>${esc(t.name)}</span></button>`,
    ).join("")}</div>`;
    content.innerHTML = `${themeGallery}<span class="eyebrow">CONFORTO VISUAL</span><h2>Mais leve, do seu jeito.</h2><p class="muted">O Routine respeita o movimento reduzido do sistema. Você pode reduzir os efeitos também neste aparelho.</p><label class="setting-switch"><span><b>Reduzir animações</b><small>Transições imediatas, com menos movimento.</small></span><input type="checkbox" ${cache.get("reduce-motion") ? "checked" : ""} onchange="preference('reduce-motion',this.checked)"></label><label class="setting-switch"><span><b>Reduzir transparência</b><small>Superfícies sólidas e sem blur.</small></span><input type="checkbox" ${cache.get("reduce-glass") ? "checked" : ""} onchange="preference('reduce-glass',this.checked)"></label><div class="settings-actions"><button class="btn" onclick="preference('reduce-motion',true);preference('reduce-glass',true);settings()">Ativar modo econômico</button><button class="btn" onclick="resetPreferences()">Restaurar preferências</button></div>`;
  }
  if (settingsSection === "sound")
    content.innerHTML = `<span class="eyebrow">ESCUTE SEU RITMO</span><h2>Um aviso na hora certa.</h2><p class="muted">Teste com a música tocando e o Routine na tela. O comportamento de mistura depende do aparelho e navegador; não podemos garantir que a música nunca será interrompida.</p>${audioControls()}<div class="settings-actions"><button class="btn" onclick="navigator.vibrate?.(200);toast('Vibração solicitada, se disponível no aparelho.')">Testar vibração</button><button class="btn" onclick="testScreenActive()">Testar tela ativa</button></div><details class="sequence-panel"><summary>Guia para meu aparelho</summary><p class="footnote"><b>Android:</b> confira o volume de mídia e teste no navegador que vai usar no treino.<br><b>iPhone/iPad:</b> confira o volume e o modo silencioso; o modo ambiente pode respeitá-lo.<br><b>Windows:</b> confira a saída de áudio e o volume do aplicativo no mixer.<br>Mantenha a música em segundo plano e o Routine visível. Tela ativa exige suporte do navegador e contexto seguro (HTTPS ou localhost). Não desativamos o bloqueio do sistema automaticamente.</p></details>`;
  if (settingsSection === "training") {
    const value = trainingSettings();
    content.innerHTML = `<span class="eyebrow">PREFERÊNCIAS</span><h2>Seu ritmo de treino.</h2><p class="muted">Repetições sempre esperam sua confirmação. Estes padrões ficam neste aparelho.</p><label for="defaultMode">Exercícios por tempo</label><select id="defaultMode"><option value="manual">Iniciar e concluir manualmente</option><option value="auto">Avançar com os cronômetros</option></select><label for="defaultTransition">Preparação entre exercícios por tempo (s)</label><input id="defaultTransition" type="number" min="0" max="30" value="${value.transition}"><label for="defaultRest">Aquecimento e finalizador</label><select id="defaultRest"><option value="round">Descansar ao fim da volta</option><option value="exercise">Descansar após cada exercício</option></select><div class="settings-actions"><button class="btn primary" onclick="saveTrainingDefaults()">Salvar preferências</button></div>`;
    content.querySelector("#defaultMode").value = value.mode;
    content.querySelector("#defaultRest").value = value.circuitRest;
  }
  if (settingsSection === "data")
    content.innerHTML = `<span class="eyebrow">SEUS REGISTROS</span><h2>Guarde o que você construiu.</h2><p class="muted">Exporte uma cópia, confira os backups e acompanhe a sincronização. Restaurar sempre exige uma prévia.</p><div class="settings-actions"><button class="btn primary" onclick="backupDialog()">Dados e backups</button><button class="btn" onclick="diagnosticsDialog()">Diagnóstico e códigos de erro</button><button class="btn" onclick="outbox ? showPendingConflict() : toast('Tudo sincronizado. Nenhuma alteração pendente.')">Revisar sincronização pendente</button></div><p class="footnote">${esc(syncLabel())}</p>`;
  if (settingsSection === "help")
    content.innerHTML = `<span class="eyebrow">BEM-VINDO AO ROUTINE</span><h2>Pequenos passos. Seu caminho.</h2><p class="muted">Crie treinos A, B, C… e personalize exercícios, séries, metas e descanso. Registre suas refeições e acompanhe a evolução pelos ciclos.</p><div class="settings-actions"><button class="btn primary" onclick="welcomeRoutine()">Conhecer o Routine</button><button class="btn" onclick="nav('workouts')">Organizar meus treinos</button></div>${aiExplanation()}<p class="footnote">Acesso pelo celular: abra Usar no celular no PC, gere o QR e confirme o código do aparelho na mesma rede Wi-Fi. Seus registros ficam no PC e os rascunhos neste aparelho; nenhum conteúdo é enviado automaticamente a uma IA.</p>`;
  RoutineMotion.replaceContent($("#settingsContent"), content);
}
function aiExplanation() {
  return '<div class="ai-context"><h3>Seu progresso, sempre em mãos.</h3><p>Guarde um relatório mensal ou copie seus registros para o Gemini ou outro chat de IA e converse sobre sua evolução. Essa é uma forma opcional de organizar e revisar seu acompanhamento.</p><p>Uma IA não substitui um profissional de educação física ou nutricionista. Nada é enviado automaticamente: você escolhe o que compartilhar.</p></div>';
}
function saveTrainingDefaults() {
  const transition = Number($("#defaultTransition").value);
  if (!Number.isInteger(transition) || transition < 0 || transition > 30)
    return toast("Use de 0 a 30 segundos.");
  cache.set("training-settings", {
    mode: $("#defaultMode").value,
    transition,
    circuitRest: $("#defaultRest").value,
  });
  toast("Preferências salvas neste aparelho.");
}
function resetPreferences() {
  for (const key of [
    "reduce-motion",
    "reduce-glass",
    "training-settings",
    "show-previous",
    "sidebar-collapsed",
    "alert-volume",
  ])
    cache.remove(key);
  alertVolume = 0.8;
  applyExperience();
  applySidebar();
  settings();
  toast("Preferências restauradas. Seus registros foram preservados.");
}
async function testScreenActive() {
  if (!navigator.wakeLock)
    return toast("Tela ativa indisponível neste navegador.");
  try {
    const testLock = await navigator.wakeLock.request("screen");
    await testLock.release();
    toast("Tela ativa disponível. Será mantida durante o treino.");
  } catch {
    toast(
      "Não foi possível ativar a tela. Confira o suporte e use HTTPS no celular.",
    );
  }
}
function skipWelcomeRoutine() {
  cache.set("welcome-seen", true);
  closeModal();
}
function welcomeRoutine() {
  openModal(
    `<span class="eyebrow">SEU PRIMEIRO PASSO</span><h2>Uma rotina com a sua cara.</h2><p class="footnote">Conte um pouco sobre você, se quiser. Esses dados não são usados para prescrever um treino.</p><form id="welcomeForm"><div class="formgrid"><div><label for="welcomeAge">Idade, opcional</label><input id="welcomeAge" type="number" min="1" max="120" value="${state.profile.age ?? ""}"></div><div><label for="welcomeWeight">Peso em kg, opcional</label><input id="welcomeWeight" type="number" step="0.1" min="1" max="500" value="${state.profile.setupComplete && state.profile.weightKnown !== false ? state.profile.weight : ""}"></div><div><label for="welcomeHeight">Altura em metros, opcional</label><input id="welcomeHeight" type="number" step="0.01" min="0.5" max="2.8" value="${state.profile.setupComplete ? state.profile.height : ""}"></div></div><label for="welcomePlan">Como quer começar?</label><select id="welcomePlan"><option value="existing">Explorar meu plano atual / exemplo A e B</option><option value="custom">Criar meu próprio treino</option></select><p class="footnote">O modelo inicial é um exemplo editável, não uma recomendação individual. Seus treinos e seu histórico existentes serão preservados.</p><div class="timeractions"><button type="button" class="btn" onclick="skipWelcomeRoutine()">Agora não</button><button class="btn primary">Continuar</button></div></form>`,
  );
  $("#welcomeForm").onsubmit = async (event) => {
    event.preventDefault();
    if (busy) return;
    const next = clone(state),
      age = $("#welcomeAge").value,
      weight = $("#welcomeWeight").value,
      height = $("#welcomeHeight").value,
      custom = $("#welcomePlan").value === "custom";
    if (age && (!Number.isInteger(+age) || +age < 1 || +age > 120))
      return toast("Confira a idade.");
    if (weight && (+weight <= 0 || +weight > 500))
      return toast("Confira o peso.");
    if (height && (+height < 0.5 || +height > 2.8))
      return toast("Confira a altura.");
    if (age) next.profile.age = +age;
    else delete next.profile.age;
    if (weight) {
      next.profile.weight = +weight;
      next.profile.weightKnown = true;
    } else if (!next.profile.setupComplete && !next.history.length)
      next.profile.weightKnown = false;
    if (height) next.profile.height = +height;
    next.profile.setupComplete = true;
    if (await save(next)) {
      cache.set("welcome-seen", true);
      closeModal();
      nav("workouts");
      if (custom) editWorkout();
      else
        toast(
          "Use Criar treino para adicionar A, B, C… ou Editar para ajustar o plano.",
        );
    }
  };
}
