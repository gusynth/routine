const $ = (s) => document.querySelector(s),
  esc = (s) =>
    String(s ?? "").replace(
      /[&<>"']/g,
      (c) =>
        ({
          "&": "&amp;",
          "<": "&lt;",
          ">": "&gt;",
          '"': "&quot;",
          "'": "&#39;",
        })[c],
    ),
  id = () =>
    crypto.randomUUID?.() ||
    Date.now().toString(36) + Math.random().toString(36).slice(2),
  date = (d = new Date()) =>
    `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`,
  initialDate = date();
let today = initialDate;
const ex = (name, block, type, target, sets, rest) => ({
  id: id(),
  name,
  block,
  type,
  target,
  sets,
  rest,
});
function defaults() {
  const warm = () => [
    ex("Polichinelo", "Aquecimento", "time", "30", 2, 60),
    ex("Corrida Estacionária", "Aquecimento", "time", "25", 2, 60),
  ];
  const c = id();
  return {
    profile: { height: 1.7, weight: 69, notes: "", weights: [] },
    currentCycle: c,
    cycles: [
      {
        id: c,
        name: "Mês 1 — Adaptação",
        goal: 20,
        start: today,
        workouts: [
          {
            id: id(),
            name: "Treino A",
            schedule: "Seg / Qua / Sex",
            exercises: [
              ...warm(),
              ex("Flexão de Braço", "Força", "reps", "10-12", 2, 75),
              ex("Superman Pull sem toalha", "Força", "reps", "15", 2, 75),
              ex(
                "Back Widow / Empurrada de Cotovelos",
                "Força",
                "reps",
                "15",
                2,
                75,
              ),
              ex("Prancha", "Finalizador", "time", "30", 2, 60),
              ex("Escalador", "Finalizador", "time", "25", 2, 60),
            ],
          },
          {
            id: id(),
            name: "Treino B",
            schedule: "Ter / Qui",
            exercises: [
              ...warm(),
              ex("Agachamento Controlado", "Força", "reps", "15-18", 2, 75),
              ex("Afundo no lugar", "Força", "reps", "8-10 reps/perna", 2, 75),
              ex("Ponte de Glúteo", "Força", "reps", "20", 2, 75),
              ex("Abdominal Bicicleta", "Finalizador", "reps", "20", 2, 60),
              ex("Prancha", "Finalizador", "time", "30", 2, 60),
            ],
          },
        ],
      },
    ],
    history: [],
    diary: {},
    goals: [
      { id: id(), name: "Bati proteína nas refeições" },
      { id: id(), name: "Controlei o óleo" },
    ],
  };
}
let state,
  revision = 0,
  page = "dashboard",
  busy = false,
  editing = null,
  session = null,
  mealDate = today,
  reportRange = "week",
  reportDate = today,
  timerInterval,
  wake,
  audioCtx;
const clone = (value) => structuredClone(value);
const memCache = new Map();
const cache = {
  get(key) {
    try {
      const raw = localStorage.getItem("routine:" + key);
      const cached = memCache.get(key);
      if (cached && cached.raw === raw) return cached.val;
      const val = JSON.parse(raw);
      memCache.set(key, { raw, val });
      return val;
    } catch {
      return null;
    }
  },
  set(key, value) {
    try {
      const name = "routine:" + key,
        serialized = JSON.stringify(value);
      memCache.set(key, { raw: serialized, val: value });
      if (localStorage.getItem(name) !== serialized)
        localStorage.setItem(name, serialized);
      return true;
    } catch {
      window.RoutineDiagnostics?.record("R-STORE-001", "storage");
      toast(
        "Não foi possível guardar a recuperação local. Salve antes de fechar.",
      );
      return false;
    }
  },
  remove(key) {
    memCache.delete(key);
    try {
      localStorage.removeItem("routine:" + key);
    } catch {}
  },
};
window.addEventListener("storage", (e) => {
  if (e.key?.startsWith("routine:")) memCache.delete(e.key.slice(8));
});
let diaryBase = null,
  diaryDirty = false,
  editingBase = null,
  editingCycleId = null;
let alertVolume = Math.min(
  1,
  Math.max(0.2, Number(cache.get("alert-volume")) || 0.8),
);
function setAlertVolume(value) {
  alertVolume = Math.min(1, Math.max(0.2, Number(value) || 0.8));
  cache.set("alert-volume", alertVolume);
  const pctText = Math.round(alertVolume * 100) + "%";
  if ($("#alertVolumeValue")) $("#alertVolumeValue").textContent = pctText;
  if ($("#alertVolumeBadge")) $("#alertVolumeBadge").textContent = pctText;
}
const same = (a, b) => JSON.stringify(a ?? null) === JSON.stringify(b ?? null);
function captureDiary() {
  if (!$("#diaryForm") || !diaryDirty) return;
  const checks = {};
  document
    .querySelectorAll("[data-goal]")
    .forEach((el) => (checks[el.dataset.goal] = el.checked));
  cache.set("diary:" + mealDate, {
    base: diaryBase,
    entry: {
      meals: Object.fromEntries(meals.map((m, i) => [m, $("#meal" + i).value])),
      checks,
      goalNames: Object.fromEntries(state.goals.map((g) => [g.id, g.name])),
      status: "draft",
    },
  });
}
function persistSession() {
  if (session) cache.set("session", { session, timer });
  else cache.remove("session");
}
function preserveWork() {
  if (page === "diary") captureDiary();
  if (editing && $("#editorForm")) {
    readEditor();
    cache.set("editor", {
      editing,
      base: editingBase,
      cycleId: editingCycleId,
    });
  }
  if (session) {
    if ($("#sessionNotes")) session.notes = $("#sessionNotes").value;
    if ($("#actual")) session.actual = $("#actual").value;
    persistSession();
  }
}
window.addEventListener("pagehide", preserveWork);
window.addEventListener("beforeunload", preserveWork);
document.addEventListener("freeze", preserveWork);
document.addEventListener("visibilitychange", () => {
  if (document.hidden) {
    preserveWork();
    return;
  }
  if (!window.RoutineAccess?.locked) {
    window.reconnectRoutineEvents?.();
    if (outbox) retryPending();
  }
});
document.addEventListener("resume", () => {
  if (!window.RoutineAccess?.locked) {
    window.reconnectRoutineEvents?.();
    if (outbox) retryPending();
  }
});
let inputSyncTimer = null;
document.addEventListener("input", () => {
  if (session) preserveWork();
  if (editing && $("#editorForm")) preserveWork();
  clearTimeout(inputSyncTimer);
  inputSyncTimer = setTimeout(updateSyncStatus, 250);
});
const cycle = () =>
  state.cycles.find((c) => c.id === state.currentCycle) || state.cycles[0];
function toast(s) {
  if (window.RoutineAccess?.locked) return;
  $("#toast").textContent = s;
  $("#toast").hidden = false;
  clearTimeout(toast.t);
  toast.t = setTimeout(() => {
    RoutineMotion.snapshot($("#toast"));
    $("#toast").hidden = true;
  }, 5500);
}
async function save(next) {
  return saveState(next);
}

function applySidebar() {
  const compact = cache.get("sidebar-collapsed") === true;
  document.body.classList.toggle("sidebar-collapsed", compact);
  const toggle = $("#sidebarToggle");
  if (toggle) {
    toggle.setAttribute("aria-expanded", String(!compact));
    toggle.title = compact
      ? "Expandir barra lateral"
      : "Recolher barra lateral";
    toggle.setAttribute("aria-label", toggle.title);
  }
}
function toggleSidebar() {
  cache.set("sidebar-collapsed", cache.get("sidebar-collapsed") !== true);
  applySidebar();
}
const PAGE_ORDER = {
  dashboard: 0,
  profile: 1,
  history: 1,
  workouts: 2,
  diary: 3,
  report: 4,
  mobile: 5,
  settings: 6,
  session: 2,
};
let lastNavDir = "neutral";
let profileSubTab = "summary";
let evoWorkoutFilter = "all";
let evoSelectedExercise = null;
let evoVisibleHistory = 8;

function nav(p, subTab = null) {
  closeControlPopover();
  if (busy) {
    toast("Aguarde o salvamento antes de trocar de tela.");
    return;
  }
  if (session && p !== "session") {
    toast("Finalize ou encerre o treino em andamento.");
    return;
  }
  if (p === "history") {
    p = "profile";
    subTab = subTab || "evolution";
  }
  if (p === "profile" && subTab) profileSubTab = subTab;
  clearTimeout(diaryAutoTimer);
  preserveWork();
  const prevIdx = PAGE_ORDER[page] ?? 0;
  const nextIdx = PAGE_ORDER[p] ?? 0;
  lastNavDir = nextIdx > prevIdx ? "forward" : nextIdx < prevIdx ? "back" : "neutral";
  page = p;
  editing = null;
  if (typeof window.scrollTo === "function")
    window.scrollTo({ top: 0, behavior: "instant" });
  render();
}
function heading(k, t, sub, action = "") {
  return `<div class="heading"><div><div class="eyebrow" style="margin-bottom:12px">${k}</div><h1>${t}</h1><p>${sub}</p></div>${action}</div>`;
}
const icons = {
  dashboard:
    '<rect x="5" y="1" width="2" height="1"/><rect x="3" y="2" width="6" height="1"/><rect x="2" y="3" width="8" height="1"/><rect x="1" y="4" width="10" height="1"/><rect x="2" y="5" width="3" height="6"/><rect x="7" y="5" width="3" height="6"/><rect x="5" y="5" width="2" height="2"/>',
  workouts:
    '<rect x="1" y="3" width="2" height="6"/><rect x="3" y="4" width="1" height="4"/><rect x="4" y="5" width="4" height="2"/><rect x="8" y="4" width="1" height="4"/><rect x="9" y="3" width="2" height="6"/>',
  diary:
    '<rect x="2" y="1" width="8" height="10"/><rect x="4" y="3" width="4" height="1" fill="var(--bg)"/><rect x="4" y="5" width="4" height="1" fill="var(--bg)"/><rect x="4" y="7" width="3" height="1" fill="var(--bg)"/>',
  history:
    '<rect x="1" y="7" width="2" height="4"/><rect x="5" y="4" width="2" height="7"/><rect x="9" y="1" width="2" height="10"/>',
  profile:
    '<rect x="4" y="1" width="4" height="4"/><rect x="2" y="6" width="8" height="2"/><rect x="2" y="8" width="8" height="3"/>',
  report:
    '<rect x="1" y="10" width="10" height="1"/><rect x="2" y="6" width="2" height="3"/><rect x="5" y="4" width="2" height="5"/><rect x="8" y="1" width="2" height="8"/>',
  mobile:
    '<rect x="3" y="1" width="6" height="1"/><rect x="3" y="10" width="6" height="1"/><rect x="3" y="2" width="1" height="8"/><rect x="8" y="2" width="1" height="8"/><rect x="5" y="8" width="2" height="1"/>',
  settings:
    '<rect x="5" y="1" width="2" height="2"/><rect x="5" y="9" width="2" height="2"/><rect x="1" y="5" width="2" height="2"/><rect x="9" y="5" width="2" height="2"/><rect x="3" y="3" width="6" height="6"/><rect x="5" y="5" width="2" height="2" fill="var(--bg)"/>',
  more:
    '<rect x="1" y="5" width="2" height="2"/><rect x="5" y="5" width="2" height="2"/><rect x="9" y="5" width="2" height="2"/>',
};
function decorate(root = document) {
  elementsWithin(root, "input,textarea,select").forEach((el) => {
    const label = el.previousElementSibling;
    if (label?.tagName === "LABEL") {
      el.id ||= "field-" + id();
      label.htmlFor = el.id;
    }
  });
  elementsWithin(root, "input[type=number]").forEach(
    (el) => (el.inputMode = el.step === "0.1" ? "decimal" : "numeric"),
  );
  refineControls(root);
}
function observeControls() {
  for (const selector of ["#app", "#modal"])
    observer.observe($(selector), { childList: true, subtree: true });
}
const observer = new MutationObserver((records) => {
  // Timer digits and status text do not require a complete controls scan.
  // Disconnect while decorating so generated icons cannot trigger another scan.
  const roots = new Set();
  for (const record of records) {
    if (
      ![...record.addedNodes].some(
        (node) =>
          node.nodeType === 1 ||
          (node.nodeType === 3 && /[↗→←▾›▷✓♪]/.test(node.textContent)),
      )
    )
      continue;
    // A small popup or feedback update must not rescan a large report behind it.
    // Include the source select when its option nodes are what changed.
    const root = record.target.closest?.("select") || record.target;
    if (!root.isConnected || [...roots].some((parent) => parent.contains(root)))
      continue;
    for (const child of roots) if (root.contains(child)) roots.delete(child);
    roots.add(root);
  }
  if (!roots.size) return;
  observer.disconnect();
  try {
    roots.forEach(decorate);
  } finally {
    observeControls();
  }
});
observeControls();
function renderNav() {
  const navEl = $("#nav");
  if (!navEl) return;
  const items = [
    ["dashboard", "Início", "Visão geral", 0],
    ["profile", "Perfil", "Perfil", 0],
    ["workouts", "Treinos", "Meus treinos", 1],
    ["diary", "Diário", "Diário alimentar", 1],
    ["report", "Relatórios", "Relatórios", 1],
    ["mobile", "Celular", "Usar no celular", 2],
    ["settings", "Ajustes", "Configurações", 2],
    ["more", "Mais", "Mais", 3],
  ];
  if (!navEl.dataset.built) {
    let lastGroup = -1;
    navEl.innerHTML = items
      .map(([p, shortName, fullName, group]) => {
        const sep = lastGroup !== -1 && group !== lastGroup && p !== "more"
          ? '<span class="nav-sep" aria-hidden="true"></span>'
          : "";
        lastGroup = group;
        return `${sep}<button data-nav="${p}" title="${fullName}" aria-label="${fullName}" onclick="${p === "more" ? "moreMenu()" : `nav('${p}')`}"><b aria-hidden="true"><svg viewBox="0 0 12 12" fill="currentColor" shape-rendering="crispEdges">${icons[p]}</svg></b><span class="nav-label-full">${fullName}</span><span class="nav-label-short" aria-hidden="true">${shortName}</span></button>`;
      })
      .join("");
    navEl.dataset.built = "1";
  }
  const morePages = ["profile", "report", "settings", "mobile"];
  navEl.querySelectorAll("button[data-nav]").forEach((btn) => {
    const p = btn.dataset.nav;
    const isActive =
      page === p ||
      (p === "more" && morePages.includes(page)) ||
      (page === "session" && p === "workouts");
    btn.classList.toggle("active", isActive);
    if (!isActive) btn.classList.remove("dock-pop");
    if (isActive) btn.setAttribute("aria-current", "page");
    else btn.removeAttribute("aria-current");
  });
}
function render() {
  const renderStarted = performance.now();
  if (page !== "mobile") window.stopMobileAccess?.();
  clearTimeout(homeDayTimer);
  disposeHomeScenes();
  applySidebar();
  applyExperience();
  document.body.classList.toggle("training-view", page === "session");
  if (page !== "session") {
    document.body.classList.remove("timer-mini-hud");
    if (typeof cleanupTimerPiP === "function" && typeof pipState !== "undefined" && pipState.active) {
      cleanupTimerPiP();
    }
  }
  today = date();
  renderNav();
  $("#dateLabel").textContent = new Date().toLocaleDateString("pt-BR", {
    day: "2-digit",
    month: "short",
    year: "numeric",
  });
  if (page === "dashboard") dashboard();
  if (page === "workouts") workouts();
  if (page === "diary") diary();
  if (page === "history") {
    profileSubTab = "evolution";
    profileView();
  }
  if (page === "profile") profileView();
  if (page === "report") report();
  if (page === "settings") settings();
  if (page === "mobile") mobileAccess();
  if (page === "session") training();
  triggerPocketKinetic();
  updateSyncStatus();
  window.RoutineDiagnostics?.paint(page, performance.now() - renderStarted);
}
let kineticParity = 0;
let eyebrowTypeTimer = null;
function animateTerminalEyebrow() {
  clearInterval(eyebrowTypeTimer);
  if (
    document.body.classList.contains("quiet-motion") ||
    /jsdom/i.test(navigator.userAgent || "")
  )
    return;
  const el = document.querySelector("#app .heading .eyebrow");
  if (!el) return;
  const full = el.textContent || "";
  if (full.length <= 2) return;
  let pos = Math.min(full.length, 2);
  el.textContent = full.slice(0, pos);
  eyebrowTypeTimer = setInterval(() => {
    if (!el.isConnected) {
      clearInterval(eyebrowTypeTimer);
      return;
    }
    pos = Math.min(full.length, pos + 2);
    el.textContent = full.slice(0, pos);
    if (pos >= full.length) clearInterval(eyebrowTypeTimer);
  }, 16);
}
function triggerPocketKinetic() {
  const app = $("#app");
  if (!app) return;
  const dir = lastNavDir;
  lastNavDir = "neutral";
  app.dataset.navDir = dir;
  app.classList.remove("page-enter", "page-enter-a", "page-enter-b");
  const quiet = document.body.classList.contains("quiet-motion");
  if (quiet) return;

  kineticParity = (kineticParity + 1) % 2;
  app.classList.add(kineticParity === 0 ? "page-enter-a" : "page-enter-b");
  animateTerminalEyebrow();

  const activeNav = $("#nav button.active");
  if (activeNav) {
    activeNav.classList.remove("dock-pop");
    activeNav.classList.add("dock-pop");
  }
}
function streak() {
  if (typeof calculateStreakWithShields === "function")
    return calculateStreakWithShields(state.history).activeStreak;
  const days = new Set(state.history.map((h) => h.date));
  let d = new Date();
  if (!days.has(date(d))) d.setDate(d.getDate() - 1);
  let n = 0;
  while (days.has(date(d))) {
    n++;
    d.setDate(d.getDate() - 1);
  }
  return n;
}
let modalCloseTimer = null;
function modalBackdropClick(event) {
  const modal = $("#modal");
  if (!modal || event.target !== modal) return;
  const rect = modal.getBoundingClientRect();
  const outside =
    event.clientX < rect.left ||
    event.clientX > rect.right ||
    event.clientY < rect.top ||
    event.clientY > rect.bottom;
  if (outside) closeModal();
}
function openModal(html) {
  clearTimeout(modalCloseTimer);
  closeControlPopover();
  const modal = $("#modal");
  modal.classList.remove("command-dialog", "closing");
  modal.oncancel = null;
  if (modal.open) modal.close();
  modal.innerHTML = html;
  modal.showModal();
  modal.scrollTop = 0;
  modal.removeEventListener("click", modalBackdropClick);
  modal.addEventListener("click", modalBackdropClick);
  modal.addEventListener("cancel", modalEscape, { once: true });
}
function modalEscape(event) {
  event.preventDefault();
  closeModal();
}
function closeModal() {
  clearTimeout(modalCloseTimer);
  closeControlPopover();
  const modal = $("#modal");
  if (!modal) return;
  modal.removeEventListener("cancel", modalEscape);
  modal.removeEventListener("click", modalBackdropClick);
  if (!modal.open) return;
  const instant =
    /jsdom/i.test(navigator.userAgent || "") ||
    document.body.classList.contains("quiet-motion");
  if (instant) {
    RoutineMotion.snapshot(modal, true);
    modal.classList.remove("closing");
    modal.close();
    return;
  }
  modal.classList.add("closing");
  modalCloseTimer = setTimeout(() => {
    modal.classList.remove("closing");
    if (modal.open) modal.close();
  }, 135);
}
function cycleDialog() {
  openModal(
    `<h2>Seus ciclos</h2><label>Ciclo atual</label><select id="cycleSelect">${state.cycles.map((c) => `<option value="${c.id}" ${c.id === cycle().id ? "selected" : ""}>${esc(c.name)}</option>`).join("")}</select><button class="btn action-after" onclick="selectCycle()">Selecionar</button><label>Nome do ciclo atual</label><input id="cycleName" value="${esc(cycle().name)}"><label>Meta de treinos</label><input id="cycleGoal" type="number" min="1" max="999" value="${cycle().goal}"><div class="timeractions"><button class="btn" onclick="closeModal()">Cancelar</button><button class="btn" onclick="newCycle()">+ Novo ciclo</button><button class="btn primary" onclick="updateCycle()">Salvar ciclo</button></div><p class="footnote">Novos ciclos copiam os treinos atuais para você ajustar a progressão. O histórico é preservado.</p>`,
  );
}
async function selectCycle() {
  let n = structuredClone(state);
  n.currentCycle = $("#cycleSelect").value;
  if (await save(n)) {
    closeModal();
    render();
  }
}
async function updateCycle() {
  let name = $("#cycleName").value.trim(),
    goal = +$("#cycleGoal").value;
  if (!name || !Number.isInteger(goal) || goal < 1 || goal > 999)
    return toast("Informe nome e meta entre 1 e 999.");
  let n = structuredClone(state),
    c = n.cycles.find((c) => c.id === n.currentCycle);
  Object.assign(c, { name, goal });
  if (await save(n)) {
    closeModal();
    render();
  }
}
async function newCycle() {
  let n = structuredClone(state),
    c = structuredClone(cycle());
  c.id = id();
  c.name = `Mês ${n.cycles.length + 1} — Progressão`;
  c.start = today;
  n.cycles.push(c);
  n.currentCycle = c.id;
  if (await save(n)) {
    closeModal();
    render();
    cycleDialog();
  }
}
function profileDialog() {
  openModal(
    `<h2>Como você está evoluindo?</h2><p class="muted">Registro opcional. Observe também sua força e suas roupas.</p><label>Peso (kg)</label><input id="weight" type="number" step="0.1" min="1" max="500" value="${state.profile.weight}"><label>Data do registro</label><input id="weightDate" type="date" value="${today}"><label>Percepção visual / roupas / anotações gerais</label><textarea id="profileNotes">${esc(state.profile.notes)}</textarea><div class="timeractions"><button class="btn" onclick="closeModal()">Cancelar</button><button class="btn primary" onclick="saveProfile()">Salvar registro</button></div>`,
  );
}
async function saveProfile() {
  const weight = +$("#weight").value,
    d = $("#weightDate").value;
  if (!d || !Number.isFinite(weight) || weight <= 0 || weight > 500)
    return toast("Informe data e peso válido.");
  let n = structuredClone(state);
  n.profile.weight = weight;
  n.profile.weightKnown = true;
  n.profile.notes = $("#profileNotes").value;
  n.profile.weights.push({ date: d, weight, notes: n.profile.notes });
  if (await save(n)) {
    closeModal();
    render();
  }
}
function resumeEditor() {
  const saved = cache.get("editor");
  if (!saved || saved.cycleId !== cycle().id) return;
  editing = saved.editing;
  editingBase = saved.base;
  editingCycleId = saved.cycleId;
  editor();
}
async function cancelEditor() {
  if (
    await confirmRoutine(
      "Descartar esta edição?",
      "As alterações não salvas serão removidas. O treino salvo continua no seu plano.",
      "Descartar edição",
    )
  ) {
    cache.remove("editor");
    editing = null;
    workouts();
  }
}
function workouts() {
  if (editing) return editor();
  paintWorkouts();
}
function paintWorkouts() {
  $("#app").innerHTML =
    heading(
      "SEU PLANO, SUAS REGRAS",
      "Meus treinos.",
      esc(cycle().name),
      '<button class="btn primary" onclick="editWorkout()">+ Criar treino</button>',
    ) +
    audioControls() +
    `<div class="grid workout-library">${
      cycle()
        .workouts.map((w, wIdx) => {
          const tint = typeof workoutThemeTint === "function" ? workoutThemeTint(wIdx) : "var(--accent)";
          return `<div class="card workout-library-card" style="--workout-tint:${tint}"><div class="row"><div><span class="eyebrow workout-index-tag">${String(wIdx + 1).padStart(2, "0")} · ${esc(w.schedule || "Ritmo livre")}</span><h2>${esc(w.name)}</h2></div><button class="btn" onclick="editWorkout('${w.id}')">Editar ↗</button></div><details class="workout-outline"><summary>${w.exercises.length} exercícios · conferir sequência</summary>${w.exercises.map((e) => `<div class="line row"><div><span class="tag block-tag" data-block="${typeof blockKey === "function" ? blockKey(e.block) : "forca"}">${esc(e.block)}</span><p style="margin-top:9px">${esc(e.name)}</p></div><span class="muted">${e.sets} × ${esc(e.target)}${e.type === "time" ? "s" : /reps/i.test(e.target) ? "" : " reps"}<br>${e.rest}s descanso</span></div>`).join("")}</details><div class="row action-after"><button class="btn danger" onclick="deleteWorkout('${w.id}')">Excluir treino</button><button class="btn primary" onclick="configureTraining('${w.id}')">Treinar agora ↗</button></div></div>`;
        })
        .join("") ||
      '<p class="empty">Nenhum treino. Crie um plano para começar.</p>'
    }</div>`;
  if (cache.get("editor")?.cycleId === cycle().id) {
    $("#app").insertAdjacentHTML(
      "afterbegin",
      '<div class="recovery-banner"><span>Você tem uma edição de treino guardada neste dispositivo.</span><button class="btn small" onclick="resumeEditor()">Retomar edição</button></div>',
    );
  }
}
async function editWorkout(wid) {
  const initialCycleId = cycle().id;
  const pending = cache.get("editor");
  if (pending && pending.cycleId === cycle().id) {
    if (
      !(await confirmRoutine(
        "Você tem uma edição guardada.",
        "Deseja descartar esse rascunho para abrir outro treino?",
        "Descartar e abrir",
      ))
    )
      return;
    if (cycle().id !== initialCycleId || busy)
      return toast(
        "O ciclo mudou ou há um salvamento em andamento. Tente novamente.",
      );
    cache.remove("editor");
  }
  editingCycleId = cycle().id;
  editingBase = clone(cycle().workouts.find((w) => w.id === wid) || null);

  editing = wid
    ? structuredClone(cycle().workouts.find((w) => w.id === wid))
    : { id: id(), name: "Novo treino", schedule: "", exercises: [] };
  editor();
}
function editor() {
  const entering = !$("#editorForm");
  $("#app").innerHTML =
    heading(
      "EDITOR DE TREINO",
      "Seu plano em movimento.",
      "Ajuste séries, metas e descanso para seu momento.",
    ) +
    `<form id="editorForm"><div class="card"><div class="formgrid"><div><label>Nome do treino</label><input id="wname" required value="${esc(editing.name)}"></div><div><label for="wschedule">Dias / programação</label><input id="wschedule" oninput="syncWorkoutDays()" value="${esc(editing.schedule)}" placeholder="Seg / Qua / Sex"></div></div>${workoutDayPicker(editing.schedule)}<div id="exercises">${editing.exercises.map((e, i) => `<div class="exercise" data-index="${i}"><div class="row"><span class="eyebrow">EXERCÍCIO ${i + 1}</span><button type="button" class="btn small danger" onclick="removeExercise(${i})">Remover</button></div><div class="formgrid"><div><label>Exercício</label><input name="name" required value="${esc(e.name)}"></div><div><label>Bloco</label><select name="block">${["Aquecimento", "Força", "Finalizador"].map((b) => `<option ${b === e.block ? "selected" : ""}>${b}</option>`).join("")}</select></div><div><label>Tipo</label><select name="type"><option value="reps" ${e.type === "reps" ? "selected" : ""}>Repetições</option><option value="time" ${e.type === "time" ? "selected" : ""}>Segundos</option></select></div><div><label>Meta (ex: 10-12 ou 30)</label><input name="target" required value="${esc(e.target)}"></div><div><label>Séries / voltas</label><input name="sets" required type="number" min="1" max="30" value="${e.sets}"></div><div><label>Descanso (segundos)</label><input name="rest" required type="number" min="0" max="3600" value="${e.rest}"></div></div></div>`).join("")}</div><button type="button" class="btn action-after" onclick="addExercise()">+ Adicionar exercício</button><div class="timeractions"><button type="button" class="btn" onclick="cancelEditor()">Cancelar</button><button class="btn primary">Salvar treino</button></div></div></form>`;
  $("#editorForm").onsubmit = saveWorkout;
  if (entering) RoutineMotion.enter($("#app"));
}
function readEditor() {
  editing.name = $("#wname").value;
  editing.schedule = $("#wschedule").value;
  document.querySelectorAll(".exercise").forEach((el) => {
    let e = editing.exercises[+el.dataset.index];
    ["name", "block", "type", "target", "sets", "rest"].forEach(
      (k) =>
        (e[k] = ["sets", "rest"].includes(k)
          ? +el.querySelector(`[name=${k}]`).value
          : el.querySelector(`[name=${k}]`).value),
    );
    delete e.autoSeconds;
  });
}
function addExercise() {
  readEditor();
  editing.exercises.push(ex("", "Força", "reps", "12", 2, 75));
  editor();
  RoutineMotion.enter(document.querySelector(".exercise:last-child"));
  preserveWork();
}
function removeExercise(i) {
  readEditor();
  editing.exercises.splice(i, 1);
  editor();
  preserveWork();
}
async function saveWorkout(ev) {
  ev.preventDefault();
  readEditor();
  editing.name = editing.name.trim();
  editing.exercises.forEach((e) => {
    e.name = e.name.trim();
    e.target = e.target.trim();
  });
  if (
    !editing.name ||
    editing.exercises.some(
      (e) =>
        !e.name ||
        !e.target ||
        !Number.isInteger(e.sets) ||
        e.sets < 1 ||
        e.sets > 30 ||
        !Number.isInteger(e.rest) ||
        e.rest < 0 ||
        e.rest > 3600,
    )
  )
    return toast("Confira nomes, séries (1–30) e descanso (0–3600s).");
  const latest =
    state.cycles
      .find((c) => c.id === editingCycleId)
      ?.workouts.find((w) => w.id === editing.id) || null;
  if (!same(latest, editingBase)) {
    preserveWork();
    return toast(
      "Este treino mudou em outro dispositivo. Sua edição foi guardada; reabra o treino atualizado antes de salvar.",
    );
  }
  if (!editing.exercises.length)
    return toast("Adicione ao menos um exercício.");
  if (
    editing.exercises.some(
      (e) =>
        e.type === "time" &&
        (!Number.isInteger(+e.target) || +e.target < 1 || +e.target > 3600),
    )
  )
    return toast("Metas por tempo: use segundos inteiros entre 1 e 3600.");
  let n = structuredClone(state),
    ws = n.cycles.find((c) => c.id === editingCycleId).workouts,
    index = ws.findIndex((w) => w.id === editing.id);
  if (index < 0) ws.push(editing);
  else ws[index] = editing;
  if (await save(n)) {
    cache.remove("editor");
    editing = null;
    render();
    toast("Treino salvo.");
  }
}
async function deleteWorkout(wid) {
  const cycleId = cycle().id;
  if (
    !(await confirmRoutine(
      "Excluir este treino?",
      "O plano será removido deste ciclo. As sessões já realizadas continuam no histórico.",
      "Excluir treino",
    ))
  )
    return;
  if (cycle().id !== cycleId || busy)
    return toast(
      "O ciclo mudou ou há um salvamento em andamento. Tente novamente.",
    );
  let n = structuredClone(state);
  n.cycles.find((c) => c.id === n.currentCycle).workouts =
    cycle().workouts.filter((w) => w.id !== wid);
  if (await save(n)) render();
}
async function lock() {
  try {
    if (wake && !wake.released) return;
    if (navigator.wakeLock) wake = await navigator.wakeLock.request("screen");
    else toast("Tela ativa indisponível neste navegador.");
  } catch {
    toast("Tela ativa exige HTTPS no celular. Use o endereço HTTPS do Ngrok.");
  }
}
document.addEventListener("visibilitychange", () => {
  if (document.visibilityState === "hidden") preserveWork();
  if (
    document.visibilityState === "visible" &&
    page === "dashboard" &&
    today !== date()
  )
    render();
  if (document.visibilityState === "visible" && session) lock();
  if (document.visibilityState === "visible" && timer) {
    tick();
    if (timer?.waitingForScreen)
      toast(
        "Próximo exercício em pausa. Toque em Retomar quando estiver pronto.",
      );
  }
});
function audio() {
  try {
    // Ambient is mixable: do not request an exclusive playback/music session.
    try {
      if (navigator.audioSession) navigator.audioSession.type = "ambient";
    } catch {}
    audioCtx ||= new (window.AudioContext || window.webkitAudioContext)();
    audioCtx.resume().catch(() => {});
    return audioCtx;
  } catch {}
  return null;
}
function beep(long = false) {
  try {
    const ctx = audio();
    if (ctx) {
      const now = ctx.currentTime;
      const dur = long ? 0.62 : 0.14;
      const freq = long ? 1500 : 1100;
      const o1 = ctx.createOscillator(),
        o2 = ctx.createOscillator(),
        g1 = ctx.createGain(),
        g2 = ctx.createGain();
      o1.type = "sine";
      o2.type = "triangle";
      o1.frequency.value = freq;
      o2.frequency.value = freq * 2;
      g1.gain.setValueAtTime(0.001, now);
      g1.gain.exponentialRampToValueAtTime(alertVolume, now + 0.012);
      g1.gain.exponentialRampToValueAtTime(0.001, now + dur);
      g2.gain.setValueAtTime(0.001, now);
      g2.gain.exponentialRampToValueAtTime(alertVolume * 0.24, now + 0.012);
      g2.gain.exponentialRampToValueAtTime(0.001, now + dur);
      o1.connect(g1);
      o2.connect(g2);
      g1.connect(ctx.destination);
      g2.connect(ctx.destination);
      o1.start(now);
      o2.start(now);
      o1.stop(now + dur);
      o2.stop(now + dur);
    }
  } catch {}
  try {
    navigator.vibrate?.(long ? [180, 70, 260] : 40);
  } catch {}
}
async function testSound() {
  const context = audio();
  if (!context) {
    toast(
      "Este navegador não conseguiu ativar o áudio. Tente Chrome ou Safari atualizado.",
    );
    return;
  }
  try {
    await context.resume();
    if (context.state !== "running") {
      toast(
        "O áudio está bloqueado. Toque novamente e confira o volume de mídia.",
      );
      return;
    }
    beep(true);
    toast("Apito disparado. Confira se ouviu por cima da música.");
  } catch {
    toast(
      "Não foi possível ativar o som. Confira o volume de mídia do celular.",
    );
  }
}
function audioControls() {
  const pct = Math.round(alertVolume * 100) + "%";
  return `<details class="audio-settings"><summary><span class="audio-summary-title">&gt; som do treino · apito</span><span class="audio-summary-badge" id="alertVolumeBadge">${pct}</span></summary><div class="audio-settings-body"><div class="row"><label for="alertVolume" style="margin:0">volume do apito</label><output id="alertVolumeValue" for="alertVolume">${pct}</output></div><input id="alertVolume" aria-label="Volume do apito" type="range" min="0.2" max="1" step="0.05" value="${alertVolume}" oninput="setAlertVolume(this.value)"><button type="button" class="btn primary small" onclick="testSound()">▶ testar apito</button><p class="footnote">Teste com sua música tocando em segundo plano e o Routine aberto na tela.</p></div></details>`;
}
async function finishTraining() {
  if (!session || busy || session.step < session.steps.length) return;
  session.notes = $("#sessionNotes").value;
  persistSession();
  let n = structuredClone(state);
  const { steps, ...record } = session;
  record.duration = Math.round(
    ((record.completed || Date.now()) - record.started) / 1000,
  );
  if (!n.history.some((h) => h.id === record.id)) n.history.push(record);
  if (await save(n)) {
    wake?.release().catch(() => {});
    stopTrainingTimer();
    if (typeof cleanupTimerPiP === "function") cleanupTimerPiP();
    session = null;
    persistSession();
    page = "dashboard";
    render();
    toast("Treino registrado. Mais um passo dado.");
  }
}
const essentialMeals = [
  "Café da Manhã",
  "Almoço",
  "Café da Tarde",
  "Janta",
];
const extraMeal = "Lanches/Doces extras";
const meals = [...essentialMeals, extraMeal];
let diaryCurrentStatus = "";

function updateDiaryProgressiveUi() {
  const form = $("#diaryForm");
  if (!form) return;
  const essentialCount = essentialMeals.filter((_, i) => $("#meal" + i)?.value?.trim()).length;
  const hasExtra = !!$("#meal4")?.value?.trim();
  const allEssential = essentialCount >= essentialMeals.length;

  if (!allEssential && diaryCurrentStatus === "complete") {
    diaryCurrentStatus = "draft";
  }

  const counter = $("#diaryMealCounter");
  if (counter) {
    counter.textContent = `${essentialCount}/4 essenciais${hasExtra ? " (+ extras)" : ""}`;
  }

  const isComplete = diaryCurrentStatus === "complete";
  const finishBtn = form.querySelector('[data-status="complete"]');
  const draftBtn = form.querySelector('[data-status="draft"]');
  const copyBtn = $("#copyDiaryButton");
  const pendingHint = $("#diaryPendingHint");
  const goalsReminder = $("#diaryGoalsReminder");
  const stateTag = form.querySelector(".diary-state .tag");

  if (finishBtn) finishBtn.hidden = !(allEssential && !isComplete);
  if (copyBtn) copyBtn.hidden = !isComplete;
  if (draftBtn) draftBtn.hidden = isComplete;
  if (pendingHint) {
    if (isComplete) {
      pendingHint.hidden = true;
    } else if (allEssential) {
      pendingHint.hidden = false;
      pendingHint.textContent = "4/4 essenciais prontas. Finalize o diário para liberar a cópia p/ IA.";
    } else {
      const missing = essentialMeals.length - essentialCount;
      pendingHint.hidden = false;
      pendingHint.textContent = `Preencha mais ${missing} ${missing === 1 ? "refeição essencial" : "refeições essenciais"} para finalizar (extras é opcional).`;
    }
  }
  if (goalsReminder) {
    const uncheckedCount = [...form.querySelectorAll("[data-goal]")].filter((el) => !el.checked).length;
    if (!isComplete && state.goals.length > 0 && uncheckedCount > 0) {
      goalsReminder.hidden = false;
      goalsReminder.textContent = `Lembrete: ${uncheckedCount} ${uncheckedCount === 1 ? "meta do dia ainda desmarcada" : "metas do dia ainda desmarcadas"} — confira antes de finalizar.`;
    } else {
      goalsReminder.hidden = true;
    }
  }
  if (stateTag) {
    stateTag.textContent = isComplete ? "FINALIZADO" : (diaryCurrentStatus === "draft" || essentialCount > 0 || hasExtra ? "RASCUNHO" : "ABERTO");
  }
}

function syncDiaryGoalFromModal(goalId, checked) {
  const input = [...document.querySelectorAll("#diaryForm [data-goal]")].find(
    (el) => el.dataset.goal === goalId,
  );
  if (input) input.checked = !!checked;
  diaryDirty = true;
  updateDiaryProgressiveUi();
  captureDiary();
  scheduleDiaryAutosave();
}

function confirmFinishDiaryFromModal() {
  document.querySelectorAll("[data-modal-goal]").forEach((cb) => {
    syncDiaryGoalFromModal(cb.dataset.modalGoal, cb.checked);
  });
  closeModal();
  return saveDiary("complete");
}

function requestFinishDiary() {
  const form = $("#diaryForm");
  if (!form) return saveDiary("complete");
  const goalInputs = [...form.querySelectorAll("[data-goal]")];
  const uncheckedCount = goalInputs.filter((el) => !el.checked).length;
  if (uncheckedCount === 0 || state.goals.length === 0) {
    return saveDiary("complete");
  }
  const listHtml = state.goals
    .map((g) => {
      const checked = goalInputs.some((el) => el.dataset.goal === g.id && el.checked);
      return `<label class="check"><input type="checkbox" data-modal-goal="${esc(g.id)}" ${checked ? "checked" : ""} onchange="syncDiaryGoalFromModal('${esc(g.id)}', this.checked)"><span>${esc(g.name)}</span></label>`;
    })
    .join("");
  openModal(
    `<h2>&gt; conferir metas do dia</h2><p class="footnote">Você ainda deixou ${uncheckedCount} ${uncheckedCount === 1 ? "meta desmarcada" : "metas desmarcadas"} hoje. Marque o que cumpriu ou finalize assim mesmo:</p><div class="diary-goals-grid diary-goals-modal-list">${listHtml}</div><div class="timeractions"><button type="button" class="btn" onclick="closeModal()">Voltar</button><button type="button" class="btn primary" onclick="confirmFinishDiaryFromModal()">✓ Finalizar diário</button></div>`,
  );
}
function diaryStatus(entry) {
  if (!entry?.updatedAt)
    return entry?.status === "draft"
      ? "Rascunho salvo"
      : entry?.meals
        ? "Diário salvo"
        : "Preencha aos poucos e salve para continuar depois.";
  const stamp = new Date(entry.updatedAt).toLocaleString("pt-BR", {
    day: "2-digit",
    month: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
  });
  return `${entry.status === "draft" ? "Rascunho salvo" : "Diário finalizado"} · ${stamp}`;
}
function changeDiaryDate(value) {
  clearTimeout(diaryAutoTimer);
  captureDiary();
  mealDate = value || date();
  diary();
  const entries = document.querySelector(".diary-entries");
  if (entries && !document.body.classList.contains("quiet-motion")) {
    entries.classList.remove("kinetic-pulse");
    void entries.offsetWidth;
    entries.classList.add("kinetic-pulse");
  }
}
function useRemoteDiary() {
  cache.remove("diary:" + mealDate);
  diaryDirty = false;
  closeModal();
  diary();
}
async function overwriteDiary(status) {
  diaryBase = clone(state.diary[mealDate] || null);
  closeModal();
  await saveDiary(status);
}
function diary() {
  let saved = cache.get("diary:" + mealDate);
  const remote = state.diary[mealDate];
  if (
    saved &&
    remote &&
    same(saved.entry.meals, remote.meals) &&
    same(saved.entry.checks, remote.checks) &&
    same(saved.entry.goalNames, remote.goalNames)
  ) {
    cache.remove("diary:" + mealDate);
    saved = null;
  }
  diaryDirty = !!saved;
  diaryBase = clone(saved ? saved.base : state.diary[mealDate] || null);
  const d = saved?.entry || state.diary[mealDate] || {};
  const filledEssential = essentialMeals.filter((m) => d.meals?.[m]?.trim()).length;
  const hasExtra = !!d.meals?.[extraMeal]?.trim();
  diaryCurrentStatus = d.status === "complete" && filledEssential >= 4 ? "complete" : (d.status || "");
  $("#app").innerHTML =
    heading(
      "03 // DIÁRIO TÁTICO",
      "Diário alimentar.",
      "4 refeições essenciais contam para fechar o dia. Lanches/Doces extras é opcional.",
    ) +
    `<form id="diaryForm" class="card"><div class="diary-state"><span class="tag">${diaryCurrentStatus === "complete" ? "FINALIZADO" : d.meals ? "RASCUNHO" : "ABERTO"}</span><span id="diaryMealCounter" class="diary-meal-counter">${filledEssential}/4 essenciais${hasExtra ? " (+ extras)" : ""}</span><span id="diarySaveStatus" class="muted" role="status" aria-live="polite">${esc(saved ? "Recuperado neste dispositivo — salve para sincronizar." : diaryStatus(d))}</span></div><label class="diary-date-label">Data</label><input id="mealDate" type="date" value="${mealDate}" onchange="changeDiaryDate(this.value)"><div class="formgrid">${meals.map((m, i) => `<div class="meal-card ${d.meals?.[m]?.trim() ? "has-entry" : ""} ${m === extraMeal ? "meal-optional" : ""}"><div class="meal-card-head"><label for="meal${i}"><span class="meal-num">${String(i + 1).padStart(2, "0")}</span> ${m}${m === extraMeal ? ' <small class="meal-opt-tag">(opcional)</small>' : ""}</label><span class="meal-status">${d.meals?.[m]?.trim() ? "[✓]" : "[ ]"}</span></div><textarea id="meal${i}" placeholder="o que você comeu?">${esc(d.meals?.[m] || "")}</textarea></div>`).join("")}</div><div class="sectionhead" style="margin-top:20px"><h3>&gt; pequenos compromissos</h3><button type="button" class="btn small" onclick="goalDialog()">personalizar</button></div><div class="diary-goals-grid">${state.goals.map((g) => `<label class="check"><input type="checkbox" data-goal="${g.id}" ${d.checks?.[g.id] ? "checked" : ""}><span>${esc(g.name)}</span></label>`).join("")}</div><p id="diaryPendingHint" class="footnote"></p><p id="diaryGoalsReminder" class="diary-goals-reminder" hidden></p><div class="diary-savebar"><button type="submit" class="btn" data-status="draft">salvar rascunho</button><button type="submit" class="btn primary" data-status="complete">✓ finalizar diário</button><button type="button" id="copyDiaryButton" class="btn primary" onclick="copyDiaryForGemini()">copiar dia p/ ia ↗</button></div><p class="footnote">O rascunho mantém refeições e metas salvas automaticamente neste aparelho e no PC.</p></form>`;
  $("#diaryForm").onsubmit = (ev) => {
    ev.preventDefault();
    const st = ev.submitter?.dataset.status || "draft";
    if (st === "complete") requestFinishDiary();
    else saveDiary(st);
  };
  $("#diaryForm").addEventListener("input", (ev) => {
    if (ev.target.id !== "mealDate") {
      diaryDirty = true;
      const card = ev.target.closest(".meal-card");
      if (card) {
        const filled = ev.target.value.trim().length > 0;
        card.classList.toggle("has-entry", filled);
        card.querySelector(".meal-status").textContent = filled
          ? "[✓]"
          : "[ ]";
      }
      updateDiaryProgressiveUi();
      captureDiary();
      $("#diarySaveStatus").textContent =
        "Guardado neste aparelho. Salvando rascunho automaticamente…";
      scheduleDiaryAutosave();
    }
  });
  enhanceDiary();
  updateDiaryProgressiveUi();
}

function diaryMarkdown() {
  const form = $("#diaryForm");
  const lines = [
    `# Routine — Diário alimentar`,
    `Data: ${fmtDateBr(mealDate)}`,
    "Conteúdo atual do diário (pode estar em preenchimento).",
    "",
    "## Refeições",
  ];
  for (const [i, meal] of meals.entries())
    lines.push(
      `### ${meal}`,
      $("#meal" + i).value.trim() || "Não registrado.",
      "",
    );
  lines.push("## Metas diárias");
  for (const goal of state.goals) {
    const checked = [...form.querySelectorAll("[data-goal]")].some(
      (el) => el.dataset.goal === goal.id && el.checked,
    );
    lines.push(`- [${checked ? "x" : " "}] ${goal.name}`);
  }
  return lines.join("\n");
}
async function copyDiaryForGemini() {
  const text = diaryMarkdown();
  try {
    await navigator.clipboard.writeText(text);
    toast("Diário copiado. Pronto para colar no Gemini.");
  } catch {
    openModal(
      `<h2>Copiar diário</h2><p class="footnote">Use Copiar no menu do celular ou Ctrl+C. O conteúdo inclui os campos atuais, mesmo sem salvar.</p><textarea id="diaryCopyText" class="report" readonly aria-label="Diário em Markdown">${esc(text)}</textarea><button class="btn primary action-after" onclick="closeModal()">Fechar</button>`,
    );
    $("#diaryCopyText").focus();
    $("#diaryCopyText").select();
  }
}
async function saveDiary(status, automatic = false) {
  clearTimeout(diaryAutoTimer);
  if (busy) {
    toast("Aguarde o salvamento em andamento e tente novamente.");
    return;
  }
  const form = $("#diaryForm");
  if (!same(state.diary[mealDate] || null, diaryBase)) {
    diaryDirty = true;
    captureDiary();
    const remote = state.diary[mealDate];
    openModal(
      `<h2>Este dia mudou na rede</h2><p class="footnote">Outro dispositivo atualizou o diário. Seu texto está guardado neste dispositivo. Escolha qual versão manter.</p><label>Versão da rede</label><textarea readonly>${esc(meals.map((m) => m + ": " + (remote?.meals?.[m] || "Não registrado")).join("\n"))}</textarea><div class="timeractions"><button class="btn" onclick="useRemoteDiary()">Usar versão da rede</button><button class="btn primary" onclick="overwriteDiary('${status}')">Salvar minha versão</button></div>`,
    );
    return;
  }
  const entryDate = mealDate,
    checks = {};
  form
    .querySelectorAll("[data-goal]")
    .forEach((el) => (checks[el.dataset.goal] = el.checked));
  const entry = {
    meals: Object.fromEntries(meals.map((m, i) => [m, $("#meal" + i).value])),
    checks,
    goalNames: Object.fromEntries(state.goals.map((g) => [g.id, g.name])),
    status,
  };
  const previous = state.diary[entryDate],
    unchanged =
      !!previous &&
      same(entry.meals, previous.meals) &&
      same(entry.checks, previous.checks) &&
      same(entry.goalNames, previous.goalNames) &&
      entry.status === previous.status;
  // Repeated Save/Finish clicks still get feedback, but do not rewrite the
  // entire database or generate a new update timestamp for identical content.
  entry.updatedAt = unchanged ? previous.updatedAt : new Date().toISOString();
  const n = structuredClone(state);
  n.diary[entryDate] = entry;
  const controls = [...form.querySelectorAll("[data-status]")];
  if (!automatic) controls.forEach((el) => (el.disabled = true));
  $("#diarySaveStatus").textContent = "Salvando…";
  const ok = unchanged || (await save(n));
  controls.forEach((el) => (el.disabled = false));
  if ($("#diaryForm") !== form) return;
  if (ok) {
    diaryBase = clone(entry);
    const changed =
      !same(
        entry.meals,
        Object.fromEntries(meals.map((m, i) => [m, $("#meal" + i).value])),
      ) ||
      [...form.querySelectorAll("[data-goal]")].some(
        (el) => entry.checks[el.dataset.goal] !== el.checked,
      );
    diaryDirty = changed;
    cache.remove("diary:" + entryDate);
    if (changed) {
      captureDiary();
      scheduleDiaryAutosave();
    }
    $("#diarySaveStatus").textContent = outbox
      ? syncLabel()
      : changed
        ? "Novas alterações guardadas; salvando novamente…"
        : diaryStatus(entry);
    diaryCurrentStatus = status;
    updateDiaryProgressiveUi();
    if (!automatic) {
      const button = form.querySelector(`[data-status="${status}"]`);
      if (button) {
        clearTimeout(button._feedbackTimer);
        button._label ||=
          status === "draft" ? "Salvar rascunho" : "Finalizar diário ✓";
        button.textContent = outbox
          ? "✓ Guardado neste aparelho"
          : status === "draft"
            ? "✓ Rascunho salvo"
            : "✓ Diário finalizado";
        button.dataset.saved = "true";
        RoutineMotion.animate(
          button,
          [{ transform: "scale(.98)" }, { transform: "scale(1)" }],
          420,
        );
        button._feedbackTimer = setTimeout(() => {
          if (button.isConnected) {
            button.textContent = button._label;
            delete button.dataset.saved;
          }
        }, 2200);
      }
      toast(
        status === "draft"
          ? "Rascunho salvo. Continue quando quiser."
          : "Diário finalizado e salvo.",
      );
    }
  } else
    $("#diarySaveStatus").textContent =
      "Não foi possível salvar. Seus campos foram preservados; tente novamente.";
  updateSyncStatus();
}

function goalDialog() {
  openModal(
    `<h2>Metas diárias</h2><p class="footnote">Uma meta por linha. Salve o diário antes de editar metas.</p><textarea id="goalNames" style="margin-top:18px">${esc(state.goals.map((g) => g.name).join("\n"))}</textarea><div class="timeractions"><button class="btn" onclick="closeModal()">Cancelar</button><button class="btn primary" onclick="saveGoals()">Salvar metas</button></div>`,
  );
}
async function saveGoals() {
  captureDiary();
  let n = structuredClone(state);
  n.goals = [
    ...new Set(
      $("#goalNames")
        .value.split("\n")
        .map((s) => s.trim())
        .filter(Boolean),
    ),
  ].map(
    (name) => state.goals.find((g) => g.name === name) || { id: id(), name },
  );
  if (await save(n)) {
    closeModal();
    diary();
  }
}
function badgeGroupMarkup(title, subtitle, items) {
  return `<section class="card"><h2>${esc(title)}</h2><p class="footnote" style="margin-bottom:14px">${esc(subtitle)}</p><div class="badge-grid">${items
    .map((b) => {
      const pct = Math.min(100, Math.round((b.current / Math.max(1, b.target)) * 100));
      const spriteId = b.sprite || b.icon || "s5";
      const src = `/badges/${spriteId}${b.unlocked ? "" : "-locked"}.png`;
      return `<article class="badge-card ${b.unlocked ? "unlocked" : "locked"} ${b.gold ? "gold" : ""}" data-badge="${esc(b.id)}"><div class="badge-icon-wrap sprite-wrap"><img class="badge-sprite" src="${src}" width="48" height="48" alt="" loading="lazy" decoding="async"></div><div class="badge-body"><div class="badge-head"><b>${esc(b.title)}</b><span class="badge-status">${b.unlocked ? "✓ conquistado" : `${b.current}/${b.target}`}</span></div><p>${b.unlocked ? esc(b.desc) : `??? · ${esc(b.desc)}`}</p><div class="progress badge-bar"><i style="width:${pct}%"></i></div></div></article>`;
    })
    .join("")}</div></section>`;
}
const PROFILE_SUBTAB_ORDER = { summary: 0, evolution: 1 };
let subTabParity = 0;

function profileSummaryMarkup() {
  const { streakInfo, milestones, quarterly, volume, hydration } = evaluateBadges(state);
  const hMeters = normalizeHeightMeters(state.profile.height);
  const shieldPips = [0, 1]
    .map(
      (i) =>
        `<span class="shield-slot ${i < streakInfo.availableShields ? "armed" : ""}">${i < streakInfo.availableShields ? "◈ escudo ativo" : "◇ slot vazio"}</span>`,
    )
    .join("");
  return (
    `<div class="grid twocol"><section class="card"><span class="eyebrow">&gt; FICHA DO ATLETA</span><h2>Resumo atual</h2><div class="profile-metrics"><div class="cycle-fact-box"><b>${state.profile.weightKnown === false ? "—" : esc(state.profile.weight) + " kg"}</b><span>peso atual</span></div><div class="cycle-fact-box"><b>${hMeters.toFixed(2)} m</b><span>altura</span></div><div class="cycle-fact-box"><b>${streakInfo.activeStreak}d</b><span>sequência atual</span></div><div class="cycle-fact-box"><b>${streakInfo.bestStreak}d</b><span>melhor sequência</span></div></div><p class="footnote" style="margin-top:12px">${esc(state.profile.notes || "Sem observações no perfil.")}</p><div class="settings-actions" style="margin-top:12px"><button class="btn small" onclick="welcomeRoutine()">Editar idade e altura</button></div></section><section class="card"><span class="eyebrow">&gt; ESCUDO DE CONSTÂNCIA</span><h2>Proteção automática</h2><p class="footnote">A cada 5 dias seguidos de treino você ganha 1 escudo (máximo 2). Se precisar faltar por descanso, doença ou imprevisto, o escudo protege sua sequência automaticamente.</p><div class="shield-slots">${shieldPips}</div><p class="footnote" style="margin-top:10px">${streakInfo.availableShields >= 2 ? "Escudos no limite máximo (2/2)." : `Faltam <b>${streakInfo.daysToNextShield}</b> dia(s) para o próximo escudo.`}</p></section></div>` +
    badgeGroupMarkup("Selos Trimestrais", "Criaturas das 4 estações · 24+ treinos no trimestre", quarterly) +
    badgeGroupMarkup("Marcos de Constância", "Linha evolutiva de disciplina (incluindo dias protegidos)", milestones) +
    badgeGroupMarkup("Volume &amp; Ciclos", "Sessões totais e ciclos concluídos", volume) +
    badgeGroupMarkup("Hidratação", "Monstrinhos aquáticos desbloqueados ao bater sua meta de água", hydration)
  );
}

function renderProfileSubBody(dir = "neutral") {
  const host = $("#profileSubContent");
  if (!host) {
    profileView();
    return;
  }
  if (profileSubTab === "evolution") {
    host.innerHTML = evolutionSubtabMarkup();
    wireEvolutionHandlers();
  } else {
    host.innerHTML = profileSummaryMarkup();
  }
  host.classList.remove("subtab-enter-a", "subtab-enter-b");
  host.dataset.subDir = dir;
  if (!document.body.classList.contains("quiet-motion")) {
    subTabParity = (subTabParity + 1) % 2;
    host.classList.add(subTabParity === 0 ? "subtab-enter-a" : "subtab-enter-b");
  }
}

function switchProfileSubTab(nextTab) {
  if (!["summary", "evolution"].includes(nextTab)) return;
  if (profileSubTab === nextTab && $("#profileSubContent")) return;
  const prevIdx = PROFILE_SUBTAB_ORDER[profileSubTab] ?? 0;
  const nextIdx = PROFILE_SUBTAB_ORDER[nextTab] ?? 0;
  const dir = nextIdx > prevIdx ? "forward" : nextIdx < prevIdx ? "back" : "neutral";
  profileSubTab = nextTab;

  const buttons = document.querySelectorAll(".profile-subtabs button");
  const keys = ["summary", "evolution"];
  buttons.forEach((btn, idx) => {
    btn.setAttribute("aria-pressed", String(keys[idx] === profileSubTab));
  });

  if ($("#profileSubContent")) {
    renderProfileSubBody(dir);
  } else {
    profileView();
  }
}

function profileView() {
  if (profileSubTab !== "evolution") profileSubTab = "summary";
  const { milestones, quarterly, volume, hydration } = evaluateBadges(state);
  const unlockedCount = [...milestones, ...quarterly, ...volume, ...hydration].filter((b) => b.unlocked).length;
  const totalCount = milestones.length + quarterly.length + volume.length + hydration.length;
  const subBar = `<div class="segmented-control profile-subtabs" role="tablist" aria-label="Seções do perfil"><button type="button" role="tab" aria-pressed="${profileSubTab === "summary"}" onclick="switchProfileSubTab('summary')">Resumo &amp; Selos</button><button type="button" role="tab" aria-pressed="${profileSubTab === "evolution"}" onclick="switchProfileSubTab('evolution')">Evolução</button></div>`;
  const headerHtml = heading(
    "02 // PERFIL",
    "Perfil.",
    `${unlockedCount} de ${totalCount} monstrinhos 32-bit desbloqueados`,
    '<button class="btn" onclick="profileDialog()">+ Registrar peso ↗</button>',
  );
  $("#app").innerHTML = headerHtml + subBar + `<div id="profileSubContent" data-sub-dir="neutral"></div>`;
  renderProfileSubBody("neutral");
}

function evolutionSubtabMarkup() {
  const c = cycle();
  const cycleHistory = state.history.filter((h) => h.cycleId === c.id).slice().reverse();
  const totalSets = cycleHistory.reduce((n, h) => n + h.results.length, 0);
  const avgMin = cycleHistory.length ? Math.round(cycleHistory.reduce((n, h) => n + (Number(h.duration) || 0), 0) / cycleHistory.length / 60) : 0;
  let perWeek = 0;
  if (cycleHistory.length) {
    const firstIso = cycleHistory[cycleHistory.length - 1].date;
    const spanWeeks = Math.max(1, (new Date(today + "T12:00:00") - new Date(firstIso + "T12:00:00")) / 604800000);
    perWeek = (cycleHistory.length / spanWeeks).toFixed(1);
  }
  const orderedW = state.profile.weights.slice().sort((a, b) => a.date.localeCompare(b.date)).slice(-16);
  const wSvg = orderedW.length >= 2
    ? (() => {
        const vals = orderedW.map((w) => w.weight);
        const min = Math.min(...vals), max = Math.max(...vals);
        const span = Math.max(0.5, max - min);
        const pts = orderedW.map((w, i) => [16 + (i * 568) / Math.max(1, orderedW.length - 1), 95 - ((w.weight - min) / span) * 70]);
        return `<svg class="trend-chart evo-weight-chart" viewBox="0 0 600 110" role="img" aria-label="Evolução de peso"><path d="M16 95H584" stroke="var(--border-strong)" fill="none"/><polyline points="${pts.map((p) => p.join(",")).join(" ")}" fill="none" stroke="var(--accent)" stroke-width="3"/>${pts.map(([x, y], i) => `<rect x="${x - 4}" y="${y - 4}" width="8" height="8" fill="var(--accent)"><title>${fmtDateBr(orderedW[i].date)}: ${orderedW[i].weight} kg</title></rect>`).join("")}</svg>`;
      })()
    : '<p class="footnote">Registre pelo menos 2 pesagens para ver a linha de tendência.</p>';

  const allowedNames = evoWorkoutFilter === "all"
    ? null
    : new Set((c.workouts.find((w) => w.id === evoWorkoutFilter)?.exercises || []).map((e) => e.name.trim().toLowerCase()));

  const exMap = new Map();
  for (const h of state.history) {
    for (const r of h.results) {
      if (r.estimated) continue;
      const k = exerciseKey(r);
      if (allowedNames && !allowedNames.has(r.name.trim().toLowerCase())) continue;
      if (!exMap.has(k)) exMap.set(k, r);
    }
  }
  const prCards = [...exMap.entries()].map(([k, r]) => {
    const pts = exerciseSessions(k, "all");
    if (!pts.length) return "";
    const unit = r.type === "time" ? "s" : " reps";
    const pr = Math.max(...pts.flatMap((p) => p.results.map((s) => s.actual)));
    const lastAvg = pts[pts.length - 1].average;
    const prevAvg = pts.length >= 2 ? pts[pts.length - 2].average : lastAvg;
    const delta = lastAvg - prevAvg;
    const deltaLabel = pts.length < 2 ? `${pts.length} sessão` : (delta > 0.05 ? `+${delta.toFixed(1)}${unit}` : delta < -0.05 ? `${delta.toFixed(1)}${unit}` : "= estável");
    const active = evoSelectedExercise === k;
    return `<button type="button" class="evo-pr-card ${active ? "active" : ""}" data-ex-key="${esc(k)}"><b>${esc(r.name)}</b><span>PR: ${pr}${unit} · média: ${lastAvg.toFixed(1)}${unit}</span><small>${deltaLabel}</small></button>`;
  }).join("") || '<p class="empty">Conclua um treino para desbloquear os cards de recorde.</p>';

  const filterChips = `<div class="evo-filter-row"><button type="button" class="btn small ${evoWorkoutFilter === "all" ? "primary" : ""}" data-evo-filter="all">Todos</button>${c.workouts.map((w) => `<button type="button" class="btn small ${evoWorkoutFilter === w.id ? "primary" : ""}" data-evo-filter="${w.id}">${esc(w.name)}</button>`).join("")}</div>`;

  const slice = cycleHistory.slice(0, evoVisibleHistory);
  const rem = cycleHistory.length - slice.length;
  const histRows = slice.map((h) => {
    const timeStr = fmtTimeOfDay(h.started);
    const durStr = fmtDurationHuman(h.duration);
    const when = timeStr ? `${fmtDateBr(h.date)} · ${timeStr}` : fmtDateBr(h.date);
    return `<details class="history-entry"><summary><span><b>${esc(h.workout.name)}</b><small>${esc(when)} · ${esc(durStr)} · ${h.results.length} séries</small></span>${h.results.some((r) => r.estimated) ? '<span class="tag pending-tag">Revisar</span>' : ""}</summary>${resultsPreview(h.results)}<p class="history-note">${esc(h.notes || "Sem observações.")}</p><button class="btn small" onclick="editHistoryResults('${h.id}')">Editar resultados</button></details>`;
  }).join("") || '<p class="empty">Seu próximo treino começa este histórico.</p>';

  return `<div class="grid twocol"><section class="card"><span class="eyebrow">&gt; RITMO DO CICLO</span><h2>${esc(c.name)}</h2><div class="profile-metrics"><div class="cycle-fact-box"><b>${cycleHistory.length}/${c.goal}</b><span>concluídos</span></div><div class="cycle-fact-box"><b>${perWeek}/sem</b><span>ritmo</span></div><div class="cycle-fact-box"><b>${totalSets}</b><span>séries</span></div><div class="cycle-fact-box"><b>${avgMin} min</b><span>duração média</span></div></div></section><section class="card"><span class="eyebrow">&gt; PESO CORPORAL</span><h2>${state.profile.weightKnown === false ? "Não informado" : esc(state.profile.weight) + " kg"}</h2>${wSvg}</section></div><section class="card"><span class="eyebrow">&gt; RECORDES (PR) &amp; PROGRESSO</span><h2>Clique em um exercício para ver o gráfico</h2>${filterChips}<div class="evo-pr-grid">${prCards}</div><div id="evoChartHost"></div></section><section class="card"><span class="eyebrow">&gt; HISTÓRICO DO CICLO</span><h2>Sessões registradas (${cycleHistory.length})</h2>${histRows}${rem > 0 ? `<button type="button" class="btn small action-after" id="evoLoadMoreBtn">Mostrar mais (+${Math.min(8, rem)} de ${rem})</button>` : ""}</section>`;
}

function wireEvolutionHandlers() {
  document.querySelectorAll("[data-evo-filter]").forEach((btn) => {
    btn.onclick = () => {
      evoWorkoutFilter = btn.dataset.evoFilter;
      profileView();
    };
  });
  const paintSelectedChart = () => {
    const host = $("#evoChartHost");
    if (!host) return;
    if (!evoSelectedExercise) {
      host.innerHTML = "";
      return;
    }
    const points = exerciseSessions(evoSelectedExercise, "all").slice(-30);
    const unit = evoSelectedExercise.endsWith("|time") ? "s" : "reps";
    if (!points.length) {
      host.innerHTML = "";
      return;
    }
    const max = Math.max(1, ...points.map((p) => p.average));
    const coords = points.map((p, i) => [20 + (i * 560) / Math.max(1, points.length - 1), 150 - (p.average / max) * 120]);
    const current = points[points.length - 1];
    const previous = points[points.length - 2];
    const delta = previous ? current.average - previous.average : 0;
    host.innerHTML = `<div class="evo-chart-drawer"><p class="footnote">Última sessão: <b>${current.average.toFixed(1)} ${unit}/série</b>${previous ? ` · ${delta > 0 ? "+" : ""}${delta.toFixed(1)} ${unit}/série` : ""}</p><svg class="trend-chart" viewBox="0 0 600 180"><path d="M20 150H580" stroke="var(--border-strong)" fill="none"/><polyline points="${coords.map((p) => p.join(",")).join(" ")}" fill="none" stroke="var(--accent)" stroke-width="3"/>${coords.map(([x, y], i) => `<rect x="${x - 4}" y="${y - 4}" width="8" height="8" fill="var(--accent)" stroke="var(--bg-deep)" stroke-width="1.5"><title>${fmtDateBr(points[i].date)}: ${points[i].average.toFixed(1)} ${unit}/série</title></rect>`).join("")}</svg></div>`;
  };
  document.querySelectorAll("[data-ex-key]").forEach((btn) => {
    btn.onclick = () => {
      evoSelectedExercise = evoSelectedExercise === btn.dataset.exKey ? null : btn.dataset.exKey;
      document.querySelectorAll("[data-ex-key]").forEach((b) => b.classList.toggle("active", b.dataset.exKey === evoSelectedExercise));
      paintSelectedChart();
    };
  });
  paintSelectedChart();
  const moreBtn = $("#evoLoadMoreBtn");
  if (moreBtn) {
    moreBtn.onclick = () => {
      evoVisibleHistory += 8;
      profileView();
    };
  }
}

function renderHistory() {
  profileSubTab = "evolution";
  profileView();
}

function reportSectionMarkup() {
  return `<div class="card"><div class="formgrid"><div><label>Período</label><select id="range" onchange="changeReportRange(this.value)"><option value="day">1 dia</option><option value="week" ${reportRange === "week" ? "selected" : ""}>Últimos 7 dias</option><option value="month" ${reportRange === "month" ? "selected" : ""}>Últimos 30 dias</option></select></div><div><label>Data de referência</label><input id="reportDate" type="date" value="${reportDate}" onchange="changeReportDate(this.value)"></div></div><div class="report-toolbar"><span class="eyebrow">SEU PROGRESSO, EM PERSPECTIVA</span><div class="report-actions"><button type="button" class="btn primary small" onclick="downloadReport('md')">Baixar .md ↗</button><button type="button" class="btn small" onclick="downloadReport('txt')">Baixar .txt</button><button type="button" class="btn small" onclick="copyReport()">Copiar</button><button type="button" class="btn small" id="reportSourceButton" onclick="toggleReportSource()">Ver Markdown</button></div></div><article id="reportPreview" class="report-document" aria-label="Relatório formatado"></article><textarea class="report" id="reportText" aria-label="Relatório em Markdown" readonly hidden></textarea><p class="footnote">Baixar .md ou .txt evita travamentos ao colar relatórios longos no Gemini. Nenhum dado é enviado automaticamente.</p></div>` + aiExplanation();
}

function changeReportRange(value) {
  reportRange = value;
  generateReport();
}
function changeReportDate(value) {
  reportDate = value || date();
  if ($("#reportDate")) $("#reportDate").value = reportDate;
  generateReport();
}
function report() {
  $("#app").innerHTML =
    heading(
      "05 // RELATÓRIOS",
      "Relatórios.",
      "Exporte treinos, diário alimentar e hidratação em Markdown ou texto.",
    ) + reportSectionMarkup();
  if ($("#range")) $("#range").value = reportRange;
  generateReport();
}
function generateReport() {
  const ref = $("#reportDate").value;
  if (!ref) return;
  let start = ref,
    end = ref;
  if (reportRange === "week") {
    const d = new Date(ref + "T12:00:00");
    d.setDate(d.getDate() - 6);
    start = date(d);
  }
  if (reportRange === "month") {
    const d = new Date(ref + "T12:00:00");
    d.setDate(d.getDate() - 29);
    start = date(d);
  }
  const hs = state.history.filter((h) => h.date >= start && h.date <= end);
  const hMeters = normalizeHeightMeters(state.profile.height);
  let text = `# Routine — Relatório\nPeríodo: ${fmtDateBr(start)} a ${fmtDateBr(end)}\nPerfil: ${hMeters.toFixed(2)} m | Peso atual: ${state.profile.weightKnown === false ? "Não informado" : state.profile.weight + " kg"}\nPercepções gerais atuais: ${state.profile.notes || "Não registradas"}\n\n## Treinos (${hs.length})\n`;
  for (const h of hs) {
    const timeStr = fmtTimeOfDay(h.started);
    const durStr = fmtDurationHuman(h.duration);
    const stamp = timeStr ? `${fmtDateBr(h.date)} · ${timeStr} (${durStr})` : `${fmtDateBr(h.date)} (${durStr})`;
    text += `\n### ${stamp} — ${h.workout.name} (${h.cycleName})\n`;
    for (const e of h.results)
      text += `- ${e.block} / ${e.name}: série ${e.series}, realizado ${e.actual} ${e.type === "time" ? "s" : "reps"} vs meta ${e.target}; descanso planejado ${e.rest}s${e.estimated ? " [ESTIMATIVA — revisar repetições]" : ""}\n`;
    text += `Observações: ${h.notes || "Sem observações"}\n`;
  }
  if (!hs.length) text += "Nenhum treino registrado.\n";
  text += "\n## Alimentação\n";
  let entries = Object.entries(state.diary)
    .filter(([d]) => d >= start && d <= end)
    .sort();
  for (const [d, v] of entries) {
    text += `\n### ${fmtDateBr(d)}${v.status === "draft" ? " — Rascunho (dia em preenchimento)" : ""}\n`;
    for (const m of meals)
      text += `- ${m}: ${v.meals?.[m] || "Não registrado"}\n`;
    for (const [gid, name] of Object.entries(v.goalNames || {}))
      text += `- [${v.checks?.[gid] ? "x" : " "}] ${name}\n`;
  }
  if (!entries.length) text += "Nenhuma refeição registrada.\n";
  const hyd = state.hydration || {};
  const hydGoal = Number.isInteger(hyd.goalMl) && hyd.goalMl >= 250 ? hyd.goalMl : 3000;
  const hydDays = Object.entries(hyd.days || {})
    .filter(([d, v]) => d >= start && d <= end && (Number(v?.totalMl) || 0) > 0)
    .sort();
  text += "\n## Hidratação\n";
  if (hydDays.length) {
    const avgMl = Math.round(hydDays.reduce((n, [, v]) => n + (Number(v.totalMl) || 0), 0) / hydDays.length);
    const met = hydDays.filter(([, v]) => (Number(v.totalMl) || 0) >= hydGoal).length;
    text += `Meta diária: ${formatMlBr(hydGoal)} | Média nos dias registrados: ${formatMlBr(avgMl)} | Metas batidas: ${met}/${hydDays.length} dias\n`;
    for (const [d, v] of hydDays) {
      const pct = Math.round(((Number(v.totalMl) || 0) * 100) / hydGoal);
      text += `- ${fmtDateBr(d)}: ${formatMlBr(v.totalMl)} / ${formatMlBr(hydGoal)} (${pct}%)\n`;
    }
  } else {
    text += "Nenhum registro de água no período.\n";
  }
  text += "\n## Registros de peso no período\n";
  text +=
    state.profile.weights
      .filter((w) => w.date >= start && w.date <= end)
      .map((w) => `- ${fmtDateBr(w.date)}: ${w.weight} kg; ${w.notes}`)
      .join("\n") || "Nenhum registro.";
  text += reportComparison(start, end);
  $("#reportText").value = text;
  renderReportOverview(text, { start, end, history: hs, entries });
}
function downloadReport(ext = "md") {
  const safeExt = ext === "txt" ? "txt" : "md";
  const content = $("#reportText")?.value || "";
  if (!content) return toast("Gere o relatório antes de baixar.");
  const rangeTag = reportRange === "day" ? "1d" : reportRange === "month" ? "30d" : "7d";
  const dateTag = fmtDateBr($("#reportDate")?.value || date()).replaceAll("/", "-");
  const filename = `routine-relatorio-${rangeTag}-${dateTag}.${safeExt}`;
  if (typeof URL?.createObjectURL === "function") {
    const blob = new Blob([content], { type: safeExt === "md" ? "text/markdown;charset=utf-8" : "text/plain;charset=utf-8" });
    const url = URL.createObjectURL(blob);
    const link = document.createElement("a");
    link.href = url;
    link.download = filename;
    document.body.append(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 1000);
    toast(`Arquivo ${filename} baixado.`);
  } else {
    copyReport();
  }
}
async function copyReport() {
  try {
    await navigator.clipboard.writeText($("#reportText").value);
    toast("Relatório completo copiado. Pronto para guardar ou compartilhar.");
  } catch {
    $("#reportText").hidden = false;
    $("#reportPreview").hidden = true;
    $("#reportSourceButton").textContent = "Ver relatório formatado";
    $("#reportText").focus();
    $("#reportText").select();
    toast("Selecionei o relatório. Use Copiar no menu do celular ou Ctrl+C.");
  }
}
async function refresh() {
  const r = await fetch("/api/state", { signal: AbortSignal.timeout(10000) });
  if (!r.ok) throw Error("Servidor indisponível");
  const data = await r.json();
  cacheServerState(data);
  return data;
}
let accessEvents;
if (window.RoutineAccess)
  window.RoutineAccess.onLost = () => {
    preserveWork();
    if (timer && !timer.paused) {
      timer.remaining = Math.max(0, timer.end - Date.now());
      timer.paused = true;
      clearInterval(timerInterval);
      persistSession();
    }
    clearTimeout(diaryAutoTimer);
    clearTimeout(homeDayTimer);
    clearTimeout(syncRetry);
    clearTimeout(presenceDelay);
    clearInterval(presenceTimer);
    window.stopMobileAccess?.();
    accessEvents?.close?.();
    disposeHomeScenes();
    closeControlPopover();
    try {
      Promise.resolve(wake?.release?.()).catch(() => {});
    } catch {}
    if (typeof cleanupTimerPiP === "function") cleanupTimerPiP();
    connected = false;
  };
(async () => {
  initSync();
  try {
    let d;
    try {
      d = await refresh();
    } catch (error) {
      if (window.RoutineAccess?.locked) throw error;
      d = cache.get("last-state");
      if (!d?.state && !outbox?.next) throw error;
      connected = false;
      d ||= { state: outbox.next, revision: 0 };
    }
    state = outbox?.next || d.state;
    revision = d.revision;
    if (!state) {
      if (!(await save(defaults()))) {
        d = await refresh();
        state = d.state;
        revision = d.revision;
        if (!state) throw Error("Falha ao iniciar banco de dados");
      }
    }
    const recovered = cache.get("session");
    if (
      recovered?.session?.steps?.length &&
      !state.history.some((h) => h.id === recovered.session.id)
    ) {
      session = recovered.session;
      page = "session";
      toast("Treino recuperado. Continue de onde parou.");
      RoutineNotify?.push(
        "treino recuperado · continuando de onde parou",
        "ok",
        4500,
      );
    } else cache.remove("session");
    window.RoutineBoot?.step?.("abrindo interface...");
    render();
    window.RoutineBoot?.done?.();
    if (session) {
      lock();
      restoreTraining(recovered.timer);
      training();
    }
    let reconnectProbeTimer;
    function connectEvents() {
      if (window.RoutineAccess?.locked) return;
      try {
        accessEvents?.close?.();
      } catch {}
      const events = (accessEvents = new EventSource("/api/events"));
      events.onopen = () => {
        clearTimeout(reconnectProbeTimer);
        connected = true;
        serverClosing = false;
        syncAttempt = 0;
        updateSyncStatus();
        if (outbox) retryPending();
      };
      events.addEventListener?.("shutdown", () => {
        preserveWork();
        serverClosing = true;
        connected = false;
        updateSyncStatus();
        try {
          events.close();
        } catch {}
        scheduleEventReconnect();
      });
      events.onerror = () => {
        if (window.RoutineAccess?.locked) return events.close?.();
        window.RoutineAccess?.check();
        window.RoutineDiagnostics?.record("R-SYNC-001", "sync");
        connected = false;
        updateSyncStatus();
        scheduleEventReconnect();
      };
      events.onmessage = async (ev) => {
        if (outbox) {
          await retryPending();
          return;
        }
        if (+ev.data <= revision) return;
        if (busy) {
          setTimeout(() => events.onmessage(ev), 350);
          return;
        }
        try {
          const d = await refresh();
          if (d.revision <= revision) return;
          state = d.state;
          revision = d.revision;
          if (
            !session &&
            !editing &&
            !$("#modal").open &&
            (page !== "diary" || !diaryDirty)
          )
            render();
          else
            RoutineNotify?.push(
              "dados atualizados no pc · seu preenchimento foi preservado",
              "info",
              4200,
            );
        } catch {
          connected = false;
          updateSyncStatus();
        }
      };
    }
    function scheduleEventReconnect() {
      clearTimeout(reconnectProbeTimer);
      if (window.RoutineAccess?.locked || document.hidden) return;
      const delays = [3500, 6500, 12000, 20000];
      const wait = delays[Math.min(syncAttempt, delays.length - 1)];
      reconnectProbeTimer = setTimeout(async () => {
        if (window.RoutineAccess?.locked || document.hidden) return;
        try {
          const r = await fetch("/api/health", {
            cache: "no-store",
            signal: AbortSignal.timeout(3000),
          });
          if (r.ok) {
            connectEvents();
            if (outbox) retryPending();
            return;
          }
        } catch {}
        syncAttempt = Math.min(syncAttempt + 1, delays.length - 1);
        scheduleEventReconnect();
      }, wait);
    }
    window.reconnectRoutineEvents = async () => {
      if (window.RoutineAccess?.locked) return;
      if (accessEvents?.readyState === 1 && connected) return;
      try {
        const r = await fetch("/api/health", {
          cache: "no-store",
          signal: AbortSignal.timeout(3000),
        });
        if (r.ok) {
          connectEvents();
          if (outbox) retryPending();
          return;
        }
      } catch {
        connected = false;
        updateSyncStatus();
      }
      scheduleEventReconnect();
    };
    connectEvents();
    updateSyncStatus();
    if (outbox && connected) retryPending();
    if (
      !session &&
      !state.history.length &&
      !state.profile.setupComplete &&
      !cache.get("welcome-seen")
    )
      welcomeRoutine();
    window.RoutineDiagnostics?.ready();
  } catch (e) {
    window.RoutineBoot?.done?.();
    if (window.RoutineAccess?.locked) return;
    window.RoutineDiagnostics?.record("R-INIT-001", "startup");
    $("#app").innerHTML =
      '<div class="card">R-INIT-001 · Não foi possível conectar ao servidor. Inicie npm start e recarregue a página.</div>';
    toast(e.message);
  }
})();
