// Session player. A single absolute deadline drives each phase; no per-second saves.
let timer;
let resultEdit = null;
let manualMiniHud = false;
let timerDeltaToast = null;
let lastBeatSecond = null;
const pipState = {
  canvas: null,
  ctx: null,
  video: null,
  stream: null,
  active: false,
};

function haptic(pattern) {
  try {
    if (document.body.classList.contains("quiet-motion")) return;
    if (typeof navigator?.vibrate === "function") navigator.vibrate(pattern);
  } catch {}
}

function isPiPSupported() {
  try {
    return (
      typeof HTMLVideoElement !== "undefined" &&
      Boolean(document.pictureInPictureEnabled) &&
      typeof HTMLCanvasElement?.prototype?.captureStream === "function"
    );
  } catch {
    return false;
  }
}

function isCompactViewport() {
  try {
    if (/jsdom/i.test(navigator.userAgent || "")) return false;
    return window.innerWidth <= 340 || window.innerHeight <= 460;
  } catch {
    return false;
  }
}

function syncMiniHudState() {
  const active = Boolean(session && (manualMiniHud || isCompactViewport()));
  document.body.classList.toggle("timer-mini-hud", active);
}

function toggleMiniHud() {
  if (!session) return;
  manualMiniHud = !manualMiniHud;
  syncMiniHudState();
  haptic(20);
  const btn = $("#miniHudToggleBtn");
  if (btn) btn.textContent = manualMiniHud ? "expandir ↗" : "tela mini";
  const exitBtn = $("#miniHudExitBtn");
  if (exitBtn) exitBtn.hidden = !manualMiniHud;
}

if (typeof window !== "undefined" && typeof window.addEventListener === "function") {
  window.addEventListener("resize", () => {
    if (session) syncMiniHudState();
  });
  window.visualViewport?.addEventListener?.("resize", () => {
    if (session) syncMiniHudState();
  });
}

function cssVar(name, fallback) {
  try {
    const val = getComputedStyle(document.body).getPropertyValue(name).trim();
    return val || fallback;
  } catch {
    return fallback;
  }
}

function truncatePiPText(ctx, text, maxWidth) {
  const raw = String(text || "");
  if (ctx.measureText(raw).width <= maxWidth) return raw;
  let out = raw;
  while (out.length > 3 && ctx.measureText(out + "…").width > maxWidth) {
    out = out.slice(0, -1);
  }
  return out + "…";
}

function drawTimerPiP() {
  if (!pipState.canvas || !pipState.ctx || !session) return;
  const ctx = pipState.ctx;
  const W = pipState.canvas.width;
  const H = pipState.canvas.height;
  const bg = cssVar("--bg-deep", "#080910");
  const surface = cssVar("--surface", "#171A30");
  const edge = cssVar("--border-strong", "#444E82");
  const accent = cssVar("--accent", "#82FB9C");
  const warn = cssVar("--warn", "#F6C453");
  const text = cssVar("--text", "#E6FAFF");
  const secondary = cssVar("--secondary", "#9FB0D9");

  const remaining = timer
    ? timer.paused
      ? timer.remaining
      : Math.max(0, timer.end - Date.now())
    : 0;
  const secsLeft = timer ? Math.max(0, Math.ceil(remaining / 1000)) : 0;
  const isAlert3 = Boolean(timer && !timer.paused && secsLeft > 0 && secsLeft <= 3);
  const activeColor = isAlert3 ? warn : accent;
  const frac = timer && timer.total > 0 ? Math.max(0, Math.min(1, remaining / timer.total)) : 0;

  ctx.fillStyle = bg;
  ctx.fillRect(0, 0, W, H);
  ctx.strokeStyle = activeColor;
  ctx.lineWidth = 4;
  ctx.strokeRect(4, 4, W - 8, H - 8);

  // Header strip
  ctx.fillStyle = surface;
  ctx.fillRect(6, 6, W - 12, 38);
  ctx.fillStyle = activeColor;
  ctx.font = "bold 18px 'JetBrains Mono', monospace";
  ctx.textBaseline = "middle";
  ctx.textAlign = "left";
  const label = (phaseLabel() + (timer?.paused ? " · PAUSADO" : "")).toUpperCase();
  ctx.fillText(truncatePiPText(ctx, `> ${label}`, W - 150), 18, 25);

  ctx.fillStyle = text;
  ctx.textAlign = "right";
  ctx.font = "bold 16px 'JetBrains Mono', monospace";
  ctx.fillText(`${Math.min(session.step + 1, Math.max(1, session.steps.length))}/${session.steps.length}`, W - 18, 25);

  // Main giant readout
  const step = session.steps[session.step];
  const readout = timer
    ? formatSeconds(remaining / 1000)
    : step
      ? step.e.type === "time"
        ? `${step.e.target}s`
        : String(step.e.target).replace(/\s*reps/gi, "")
      : "OK";
  ctx.fillStyle = activeColor;
  ctx.textAlign = "center";
  ctx.font = timer
    ? "bold 112px 'Jersey 15', 'JetBrains Mono', monospace"
    : "bold 88px 'Jersey 15', 'JetBrains Mono', monospace";
  ctx.fillText(readout, W / 2, timer ? 124 : 112);

  if (!timer && step) {
    ctx.fillStyle = secondary;
    ctx.font = "bold 16px 'JetBrains Mono', monospace";
    ctx.fillText(
      truncatePiPText(ctx, step.e.name.toUpperCase(), W - 36),
      W / 2,
      166,
    );
  }

  // 16-bit segmented bar
  const segCount = 16;
  const gap = 4;
  const barX = 18;
  const barY = 188;
  const barW = W - 36;
  const segW = (barW - gap * (segCount - 1)) / segCount;
  const lit = timer ? Math.round(frac * segCount) : Math.round((session.step / Math.max(1, session.steps.length)) * segCount);
  for (let i = 0; i < segCount; i++) {
    ctx.fillStyle = i < lit ? activeColor : surface;
    ctx.fillRect(barX + i * (segW + gap), barY, segW, 18);
    ctx.strokeStyle = i < lit ? activeColor : edge;
    ctx.lineWidth = 1;
    ctx.strokeRect(barX + i * (segW + gap), barY, segW, 18);
  }

  // Bottom next-exercise bar
  ctx.fillStyle = surface;
  ctx.fillRect(6, 222, W - 12, 42);
  ctx.fillStyle = secondary;
  ctx.textAlign = "left";
  ctx.font = "bold 13px 'JetBrains Mono', monospace";
  ctx.fillText("A SEGUIR:", 18, 243);
  ctx.fillStyle = text;
  ctx.font = "bold 15px 'JetBrains Mono', monospace";
  ctx.fillText(truncatePiPText(ctx, nextDescription(), W - 120), 104, 243);

  try {
    if (typeof navigator?.mediaSession !== "undefined" && typeof MediaMetadata === "function") {
      navigator.mediaSession.metadata = new MediaMetadata({
        title: `${phaseLabel()} · ${readout}`,
        artist: `${session.workout?.name || "Routine"} — ${nextDescription()}`,
      });
    }
  } catch {}
}

function updatePiPButtonUi() {
  const btn = $("#pipToggleBtn");
  if (!btn) return;
  const active = Boolean(pipState.active || document.pictureInPictureElement);
  btn.textContent = active ? "sair PiP" : "flutuar (PiP)";
  btn.classList.toggle("active", active);
}

async function toggleTimerPiP() {
  if (!session) return;
  try {
    if (document.pictureInPictureElement) {
      await document.exitPictureInPicture();
      return;
    }
    if (!isPiPSupported()) {
      toast("PiP indisponível neste navegador. Use o botão \"tela mini\".");
      return;
    }
    if (!pipState.canvas) {
      const canvas = document.createElement("canvas");
      canvas.width = 480;
      canvas.height = 270;
      pipState.canvas = canvas;
      pipState.ctx = canvas.getContext("2d");
    }
    if (!pipState.video) {
      const video = document.createElement("video");
      video.muted = true;
      video.playsInline = true;
      video.setAttribute("aria-hidden", "true");
      video.style.cssText =
        "position:fixed;width:1px;height:1px;opacity:0;pointer-events:none;bottom:0;right:0;";
      video.addEventListener("enterpictureinpicture", () => {
        pipState.active = true;
        updatePiPButtonUi();
      });
      video.addEventListener("leavepictureinpicture", () => {
        pipState.active = false;
        updatePiPButtonUi();
      });
      document.body.appendChild(video);
      pipState.video = video;
    }
    drawTimerPiP();
    if (!pipState.stream) {
      pipState.stream = pipState.canvas.captureStream(5);
      pipState.video.srcObject = pipState.stream;
    }
    await pipState.video.play();
    await pipState.video.requestPictureInPicture();
    haptic(20);
  } catch {
    pipState.active = false;
    updatePiPButtonUi();
    toast("Não foi possível abrir o PiP. Use \"tela mini\" p/ janela flutuante.");
  }
}

function cleanupTimerPiP() {
  manualMiniHud = false;
  document.body.classList.remove("timer-mini-hud");
  try {
    if (document.pictureInPictureElement) {
      document.exitPictureInPicture().catch(() => {});
    }
  } catch {}
  try {
    pipState.stream?.getTracks?.().forEach((t) => t.stop());
  } catch {}
  try {
    pipState.video?.remove?.();
  } catch {}
  pipState.stream = null;
  pipState.video = null;
  pipState.active = false;
}

function adjustActualInput(delta) {
  const input = $("#actual");
  if (!input) return;
  const cur = Number.parseInt(input.value, 10);
  const base = Number.isFinite(cur) ? cur : 0;
  const next = Math.max(0, Math.min(100000, base + delta));
  input.value = String(next);
  if (session) session.actual = String(next);
  haptic(20);
}

function flashTimerDelta(label) {
  const el = $("#timerDeltaFlash");
  if (!el) return;
  clearTimeout(timerDeltaToast);
  el.textContent = label;
  el.hidden = false;
  el.classList.remove("pop");
  void el.offsetWidth;
  el.classList.add("pop");
  timerDeltaToast = setTimeout(() => {
    if (el.isConnected) el.hidden = true;
  }, 900);
}
function trainingSettings() {
  const value = {
    mode: "auto",
    transition: 5,
    circuitRest: "round",
    ...cache.get("training-settings"),
  };
  value.mode = value.mode === "manual" ? "manual" : "auto";
  if (
    !Number.isInteger(value.transition) ||
    value.transition < 0 ||
    value.transition > 30
  )
    value.transition = 5;
  value.circuitRest = value.circuitRest === "exercise" ? "exercise" : "round";
  return {
    mode: value.mode,
    transition: value.transition,
    circuitRest: value.circuitRest,
  };
}
function defaultActual(e) {
  return Number((e.target.match(/\d+/g) || ["0"]).at(-1));
}
function buildWorkoutSteps(workout, config = trainingSettings()) {
  const steps = [];
  for (const block of ["Aquecimento", "Força", "Finalizador"]) {
    const exercises = workout.exercises.filter((e) => e.block === block);
    if (block === "Força") {
      exercises.forEach((e) => {
        for (let s = 1; s <= e.sets; s++)
          steps.push({
            e,
            s,
            round: s,
            rounds: e.sets,
            position: 1,
            roundSize: 1,
            restAfter: e.rest,
          });
      });
    } else {
      const rounds = Math.max(0, ...exercises.map((e) => e.sets));
      for (let round = 1; round <= rounds; round++) {
        const members = exercises.filter((e) => e.sets >= round);
        members.forEach((e, i) =>
          steps.push({
            e,
            s: round,
            round,
            rounds,
            position: i + 1,
            roundSize: members.length,
            restAfter:
              config.circuitRest === "exercise" || i === members.length - 1
                ? e.rest
                : 0,
          }),
        );
      }
    }
  }
  return steps;
}
function configureTraining(wid) {
  if (session) return toast("Já existe um treino em andamento.");
  const w = cycle().workouts.find((w) => w.id === wid),
    settings = trainingSettings();
  if (!w?.exercises.length) return toast("Adicione exercícios primeiro.");
  const overview = ["Aquecimento", "Força", "Finalizador"]
    .map((block) => {
      const es = w.exercises.filter((e) => e.block === block);
      if (!es.length) return "";
      const bk = typeof blockKey === "function" ? blockKey(block) : "forca";
      return `<div class="plan-block" data-block="${bk}"><b class="block-label" data-block="${bk}">${block}</b><p>${es.map((e) => esc(e.name)).join(' <span aria-hidden="true">→</span> ')}</p><small>${block === "Força" ? "Séries de cada exercício" : Math.max(...es.map((e) => e.sets)) + " voltas, alternando os exercícios"}</small></div>`;
    })
    .join("");
  openModal(
    `<h2>${esc(w.name)}</h2><p class="muted modal-intro">Confira a sequência e escolha como seguir.</p>${overview}<form id="trainingSetup"><label for="trainingMode">Modo de treino</label><select id="trainingMode" onchange="document.querySelector('#autoSettings').hidden=this.value!=='auto'"><option value="manual" ${settings.mode === "manual" ? "selected" : ""}>Manual · eu concluo cada série</option><option value="auto" ${settings.mode === "auto" ? "selected" : ""}>Automático · só exercícios por tempo</option></select><div id="autoSettings" ${settings.mode !== "auto" ? "hidden" : ""}><div class="formgrid"><div><label for="transitionSeconds">Preparação para exercícios por tempo (s)</label><input id="transitionSeconds" required type="number" min="0" max="30" value="${settings.transition}"></div></div><p class="footnote">Exercícios por tempo avançam ao terminar o cronômetro. Nas repetições, faça no seu ritmo, informe quantas fez e toque em Concluir série. O descanso começa após a confirmação.</p></div><label for="circuitRest">Descanso no aquecimento e finalizador</label><select id="circuitRest"><option value="round" ${settings.circuitRest === "round" ? "selected" : ""}>Ao final de cada volta</option><option value="exercise" ${settings.circuitRest === "exercise" ? "selected" : ""}>Após cada exercício</option></select><div class="timeractions"><button type="button" class="btn" onclick="closeModal()">Voltar</button><button class="btn primary">Iniciar treino</button></div></form>`,
  );
  $("#trainingSetup").onsubmit = (event) => {
    event.preventDefault();
    const config = {
      mode: $("#trainingMode").value,
      transition: Number($("#transitionSeconds").value),
      circuitRest: $("#circuitRest").value,
    };
    if (
      !Number.isInteger(config.transition) ||
      config.transition < 0 ||
      config.transition > 30
    )
      return toast("Confira os tempos antes de iniciar.");
    cache.set("training-settings", config);
    closeModal();
    startTraining(wid, config);
  };
}
function startTraining(wid, options = {}) {
  if (session) return toast("Já existe um treino em andamento.");
  const workout = cycle().workouts.find((w) => w.id === wid);
  if (!workout?.exercises.length) return toast("Adicione exercícios primeiro.");
  const config = { ...trainingSettings(), ...options };
  delete config.repSeconds;
  audio();
  lock();
  session = {
    id: id(),
    cycleId: cycle().id,
    cycleName: cycle().name,
    workout: clone(workout),
    date: date(),
    started: Date.now(),
    step: 0,
    results: [],
    config,
    notes: "",
  };
  session.steps = buildWorkoutSteps(session.workout, config);
  page = "session";
  persistSession();
  render();
  window.scrollTo({ top: 0, behavior: "instant" });
  if (config.mode === "auto" && session.steps[0].e.type === "time")
    startTimer(5, "prepare");
}
function phaseLabel() {
  return !timer
    ? session?.steps[session.step]?.e.type === "reps"
      ? "No seu ritmo"
      : "Sua série"
    : timer.kind === "rest"
      ? "Descanso"
      : timer.kind === "prepare"
        ? "Prepare-se"
        : timer.kind === "transition"
          ? "Próximo movimento"
          : "Em movimento";
}
function stepLabel(step) {
  return step.e.block === "Força"
    ? `Série ${step.s} de ${step.e.sets}`
    : `Volta ${step.round} de ${step.rounds} · exercício ${step.position} de ${step.roundSize}`;
}
function formatSeconds(value) {
  const s = Math.max(0, Math.ceil(value));
  return (
    String(Math.floor(s / 60)).padStart(2, "0") +
    ":" +
    String(s % 60).padStart(2, "0")
  );
}
function nextDescription() {
  if (!session) return "";
  const index = ["rest", "prepare", "transition"].includes(timer?.kind)
    ? session.step
    : session.step + 1;
  const next = session.steps[index];
  if (!next) return "Revisar resultados e salvar o treino";
  return `${next.e.name} · ${stepLabel(next)}`;
}
function sequenceMarkup(step) {
  const peers = session.steps.filter(
    (p) =>
      p.e.block === step.e.block &&
      (step.e.block === "Força"
        ? p.e.id === step.e.id
        : p.round === step.round),
  );
  const currentIndex = session.steps.indexOf(step);
  return `<details class="sequence-panel"><summary>Sequência ${step.e.block === "Força" ? "das séries" : "desta volta"}</summary><ol>${peers
    .map((p) => {
      const i = session.steps.indexOf(p),
        status =
          i < session.step
            ? "done"
            : i === currentIndex
              ? "current"
              : "pending";
      return `<li class="${status}"><span class="sequence-dot" aria-hidden="true">${status === "done" ? "✓" : peers.indexOf(p) + 1}</span><div><b>${step.e.block === "Força" ? "Série " + p.s : esc(p.e.name)}</b><small>${esc(p.e.target)} ${p.e.type === "time" ? "segundos" : /reps/i.test(p.e.target) ? "" : "repetições"}${p.restAfter ? " · depois " + p.restAfter + "s de descanso" : ""}</small></div>${i === session.step && timer?.kind !== "rest" ? '<span class="tag">Agora</span>' : ""}</li>`;
    })
    .join("")}</ol></details>`;
}
function circuitRoute(step) {
  if (step.e.block === "Força") return "";
  const members = session.steps.filter(
    (p) => p.e.block === step.e.block && p.round === step.round,
  );
  const visible =
    members.length <= 3
      ? members
      : members.filter((p) => Math.abs(p.position - step.position) <= 1);
  return `<div class="circuit-route" aria-label="Ordem da volta">${visible.map((p) => `<span class="${p.position === step.position ? "route-current" : ""}">${p.position}. ${esc(p.e.name)}</span>`).join('<i aria-hidden="true">→</i>')}</div>`;
}
function canUndoSet() {
  const last = session?.results.at(-1),
    step = session?.steps[session.step - 1];
  return !!last && !!step && last.id === step.e.id && last.series === step.s;
}
function undoControl() {
  return canUndoSet()
    ? `<button class="btn small undo-series" onclick="undoLastSet('${session.id}',${session.step})">${uiIcon("undo")}<span>Desfazer última série</span></button>`
    : "";
}
function undoLastSet(expectedId = session?.id, expectedStep = session?.step) {
  if (
    !session ||
    busy ||
    expectedId !== session.id ||
    expectedStep !== session.step ||
    !canUndoSet()
  )
    return;
  preserveWork();
  stopTrainingTimer();
  const last = session.results.pop();
  session.step--;
  session.actual = String(last.actual);
  session.redo = true;
  delete session.completed;
  persistSession();
  training();
  toast("Última série desfeita. Confira o valor ou repita no seu ritmo.");
}
function transitionMessage() {
  const current = session.steps[session.step],
    previous = session.steps[session.step - 1];
  if (!current)
    return "Todas as séries concluídas. Revise os resultados antes de salvar.";
  if (session.redo)
    return "Série desfeita. O valor anterior foi recuperado; corrija ou repita antes de confirmar.";
  if (!previous)
    return `Início do treino · ${current.e.block}. ${current.e.type === "reps" ? "Faça no seu ritmo e confirme cada série." : "Confira a sequência antes de começar."}`;
  if (previous.e.block !== current.e.block)
    return `${previous.e.block} concluído · próximo bloco: ${current.e.block}.`;
  if (previous.e.block !== "Força" && previous.round !== current.round)
    return `Volta ${previous.round} concluída · próxima: volta ${current.round} de ${current.rounds}.`;
  if (previous.e.block === "Força" && previous.e.id !== current.e.id)
    return `${previous.e.name} concluído · próximo: ${current.e.name}.`;
  if (previous.e.block !== "Força")
    return `Continue a volta ${current.round}: ${previous.e.name} → ${current.e.name}.`;
  return `Série ${previous.s} concluída · próxima: série ${current.s} de ${current.e.sets}.`;
}
function training() {
  if (!session) return;
  const s = session,
    step = s.steps[s.step];
  document.body.classList.add("training-view");
  syncMiniHudState();
  if ($("#app").dataset.trainingStep !== String(s.step) && !$("#modal").open)
    window.scrollTo({ top: 0, behavior: "instant" });
  $("#app").dataset.trainingStep = String(s.step);
  if (!step) {
    const pending = s.results.filter((r) => r.estimated).length;
    $("#app").innerHTML =
      `<div class="session">${heading("TREINO CONCLUÍDO", "Mais um passo dado.", "Revise os resultados e registre como você se sentiu.")}<div class="card"><div class="completion-stats"><b>${s.results.length}<small>séries realizadas</small></b><b>${Math.round(((s.completed || Date.now()) - s.started) / 60000)}<small>minutos</small></b></div>${pending ? `<p class="estimate-note">${pending} série(s) com repetições estimadas. Você pode corrigir agora ou depois no histórico.</p>` : ""}${resultsPreview(s.results)}<div class="completion-actions" aria-label="Ajustar resultados do treino">${undoControl()}<button class="btn completion-review" onclick="editSessionResults()">${uiIcon("edit")}<span>Revisar resultados</span></button></div><label for="sessionNotes">Observações de sensação / força</label><textarea id="sessionNotes" placeholder="Como estavam sua força e seu cansaço?">${esc(s.notes || "")}</textarea><div class="player-actions"><button class="btn primary" onclick="finishTraining()">Finalizar e salvar treino ✓</button><button class="btn danger" onclick="cancelTraining()">Encerrar sem salvar</button></div></div></div>`;
    if (pipState.active) drawTimerPiP();
    return;
  }
  const { e } = step,
    auto = s.config?.mode === "auto",
    isRest = timer?.kind === "rest",
    phase = timer?.kind || "ready";
  const contextStep = isRest ? s.steps[Math.max(0, s.step - 1)] : step;
  const title = isRest ? "Recupere o fôlego." : e.name;
  const subtitle = isRest
    ? "Série concluída. O próximo exercício está logo abaixo."
    : stepLabel(step);
  const controls = timer
    ? `<div class="timer-controls"><button class="btn" onclick="toggleTimer()">${timer.paused ? "Retomar" : "Pausar"}</button><button class="btn" onclick="endTimer(false,'${timer.id}')">${isRest ? "Pular descanso" : phase === "prepare" || phase === "transition" ? "Começar agora" : auto ? "Avançar série" : "Parar cronômetro"}</button><button class="btn restart-timer" onclick="restartTimer('${timer.id}')">${uiIcon("undo")}<span>${isRest ? "Reiniciar descanso" : phase === "exercise" ? "Reiniciar série" : "Reiniciar contagem"}</span></button></div>${isRest ? '<div class="rest-adjust"><button class="btn small" onclick="adjustTimer(-15)">−15s</button><button class="btn small" onclick="adjustTimer(15)">+15s</button><button class="btn small" onclick="adjustTimer(30)">+30s</button></div>' : ""}`
    : auto && e.type === "time" && !s.redo
      ? '<button class="btn primary" onclick="beginAutomaticStep()">Continuar treino automático</button>'
      : `${e.type === "reps" ? '<p class="footnote">Sem cronômetro. Confirme quando terminar.</p>' : ""}${e.type === "time" ? `<button class="btn primary" onclick="startTimer(${Number(e.target)},'exercise')">Iniciar (${esc(e.target)}s) ▷</button>` : ""}<label for="actual">${e.type === "time" ? "Quantos segundos você realizou?" : "Quantas repetições você fez?"}</label><div class="reps-stepper"><button type="button" class="btn step-btn" aria-label="Diminuir 1" onclick="adjustActualInput(-1)">−1</button><input id="actual" type="number" inputmode="numeric" min="0" max="100000" step="1" value="${esc(s.actual ?? defaultActual(e))}"><button type="button" class="btn step-btn" aria-label="Aumentar 1" onclick="adjustActualInput(1)">+1</button></div>${/perna/i.test(e.target) ? '<p class="footnote">Registre o resultado por perna, como na meta.</p>' : ""}<button class="btn primary" onclick="completeSet('${s.id}',${s.step})">Concluir série ✓</button>`;
  const wIdx = Math.max(0, (cycle()?.workouts || []).findIndex((w) => w.id === s.workout?.id));
  const wTint = typeof workoutThemeTint === "function" ? workoutThemeTint(wIdx) : "var(--accent)";
  const stepBk = typeof blockKey === "function" ? blockKey(contextStep.e.block) : "forca";
  const modeBar = `<div class="timer-mode-bar"><button type="button" class="btn small ${pipState.active ? "active" : ""}" id="pipToggleBtn" onclick="toggleTimerPiP()">${pipState.active ? "sair PiP" : "flutuar (PiP)"}</button><button type="button" class="btn small" id="miniHudToggleBtn" onclick="toggleMiniHud()">${manualMiniHud ? "expandir ↗" : "tela mini"}</button></div>`;
  $("#app").innerHTML =
    `<div class="session" style="--workout-tint:${wTint}"><div class="session-top"><span>${esc(s.workout.name)}</span><span class="tag">${auto ? "Timers automáticos" : "Manual"}</span></div><div class="session-progress"><span>${s.step} de ${s.steps.length} séries concluídas</span><div class="progress"><i style="width:${(s.step / s.steps.length) * 100}%"></i></div></div><p class="transition-notice" role="status">${esc(transitionMessage())}</p><section class="player" data-phase="${phase}" data-block="${stepBk}"><div class="player-meta"><span class="phase-label" role="status">${phaseLabel()}${timer?.paused ? " · pausado" : ""}</span><span class="tag block-tag" data-block="${stepBk}">${esc(contextStep.e.block)}</span></div><h1>${esc(title)}</h1><p class="player-subtitle">${esc(subtitle)}</p>${!isRest ? circuitRoute(step) : ""}${timer ? '<div class="clock-stage"><div class="timer" id="countdown" aria-live="off"></div><span id="timerDeltaFlash" class="timer-delta-flash" hidden aria-live="polite"></span></div><div class="timer-ring" aria-hidden="true"><i id="timerProgress"></i></div><div class="timer-segments" id="timerSegments" aria-hidden="true">' + '<i></i>'.repeat(16) + '</div>' : `<div class="target-display"><strong>${esc(e.target.replace(/\s*reps/gi, ""))}</strong><span>${e.type === "time" ? "segundos" : "repetições · meta"}</span></div>`}<div class="next-exercise"><span>A seguir</span><b>${esc(nextDescription())}</b></div>${controls}${modeBar}<button type="button" class="btn small mini-hud-exit" id="miniHudExitBtn" ${manualMiniHud ? "" : "hidden"} onclick="toggleMiniHud()">expandir ↗</button>${!isRest ? `<p class="rest-explanation">${s.step === s.steps.length - 1 ? "Depois: revisar resultados e salvar o treino." : step.restAfter ? `Depois desta série: ${step.restAfter}s de descanso.` : "Depois: próximo exercício da volta, sem descanso."}</p>` : ""}</section>${!isRest ? previousExerciseReference(e) : ""}${sequenceMarkup(contextStep)}<div class="session-tools">${undoControl()}${s.results.length ? '<button class="btn small" onclick="editSessionResults()">Editar séries concluídas</button>' : ""}<button class="btn small danger" onclick="cancelTraining()">Encerrar treino</button></div>${audioControls()}<label class="check"><input type="checkbox" ${cache.get("show-previous") !== false ? "checked" : ""} onchange="cache.set('show-previous',this.checked);training()">Mostrar referência da última sessão</label></div>`;
  if (timer) paintTimer();
  else if (pipState.active) drawTimerPiP();
}
function beginAutomaticStep() {
  if (timer) return;
  if (!session || session.step >= session.steps.length) {
    training();
    return;
  }
  const e = session.steps[session.step].e;
  if (e.type === "reps") {
    training();
    persistSession();
    return;
  }
  startTimer(Number(e.target), "exercise");
}
function startTimer(seconds, kind) {
  if (
    !session ||
    (kind === "exercise" &&
      (timer || session.steps[session.step]?.e.type !== "time"))
  )
    return;
  audio();
  clearInterval(timerInterval);
  timer = {
    id: id(),
    end: Date.now() + seconds * 1000,
    total: seconds * 1000,
    kind,
    last: null,
    paused: false,
  };
  if (
    kind === "exercise" &&
    session.config?.mode === "auto" &&
    document.visibilityState === "hidden"
  ) {
    timer.paused = true;
    timer.remaining = timer.total;
    timer.waitingForScreen = true;
  }
  training();
  if (!timer.paused) timerInterval = setInterval(tick, 200);
  persistSession();
  tick();
}
function paintTimer() {
  if (!timer || !$("#countdown")) return;
  const remaining = timer.paused
    ? timer.remaining
    : Math.max(0, timer.end - Date.now());
  const secsLeft = Math.ceil(remaining / 1000);
  const countdownEl = $("#countdown");
  countdownEl.textContent = formatSeconds(remaining / 1000);
  if (secsLeft !== lastBeatSecond) {
    lastBeatSecond = secsLeft;
    if (!timer.paused && !document.body.classList.contains("quiet-motion")) {
      countdownEl.classList.remove("tick-beat");
      void countdownEl.offsetWidth;
      countdownEl.classList.add("tick-beat");
    }
  }
  const frac = timer.total > 0 ? Math.max(0, Math.min(1, remaining / timer.total)) : 0;
  $("#timerProgress").style.width = frac * 100 + "%";
  const segHost = $("#timerSegments");
  if (segHost) {
    const lit = Math.round(frac * 16);
    const cells = segHost.children;
    for (let i = 0; i < cells.length; i++)
      cells[i].classList.toggle("lit", i < lit);
  }
  const player = document.querySelector(".player");
  if (player) {
    if (!timer.paused && secsLeft > 0 && secsLeft <= 3)
      player.dataset.alert = "3s";
    else if (!timer.paused && secsLeft > 3 && secsLeft <= 5)
      player.dataset.alert = "5s";
    else delete player.dataset.alert;
  }
  if (pipState.active) drawTimerPiP();
}
function tick() {
  if (!timer || timer.paused) return;
  const n = Math.max(0, Math.ceil((timer.end - Date.now()) / 1000));
  if (n !== timer.last) {
    paintTimer();
    if (n > 0 && n <= 3) {
      beep();
      haptic(40);
    }
    timer.last = n;
  }
  if (n === 0) endTimer(true);
}
function toggleTimer() {
  if (!timer) return;
  preserveWork();
  if (timer.paused) {
    timer.end = Date.now() + timer.remaining;
    timer.paused = false;
    delete timer.waitingForScreen;
    audio();
    timerInterval = setInterval(tick, 200);
  } else {
    timer.remaining = Math.max(0, timer.end - Date.now());
    timer.paused = true;
    clearInterval(timerInterval);
  }
  persistSession();
  training();
  if (!timer.paused) tick();
}
function adjustTimer(seconds) {
  if (!timer || timer.kind !== "rest") return;
  if (timer.paused)
    timer.remaining = Math.max(0, timer.remaining + seconds * 1000);
  else timer.end = Math.max(Date.now(), timer.end + seconds * 1000);
  timer.total = Math.max(
    timer.total,
    timer.paused ? timer.remaining : timer.end - Date.now(),
  );
  persistSession();
  paintTimer();
  flashTimerDelta(`${seconds > 0 ? "+" : "−"}${Math.abs(seconds)}s`);
  haptic(20);
  if (!timer.paused) tick();
}
async function restartTimer(expectedId = timer?.id) {
  if (!session || !timer || busy || $("#modal").open || timer.id !== expectedId)
    return;
  const current = timer,
    sessionId = session.id,
    step = session.step;
  const wasRunning = !current.paused;
  if (wasRunning) toggleTimer();
  const label =
    current.kind === "rest"
      ? "descanso"
      : current.kind === "exercise"
        ? "série"
        : "contagem";
  const seconds = current.total / 1000;
  const confirmed = await confirmRoutine(
    `Reiniciar ${label}?`,
    `Esta ${label === "descanso" ? "pausa" : label} voltará para ${seconds} segundos. O tempo atual será descartado. As séries já concluídas serão mantidas.`,
    `Reiniciar ${label}`,
  );
  // A stale dialog or double tap cannot restart a different set/session.
  if (
    !session ||
    session.id !== sessionId ||
    session.step !== step ||
    timer !== current
  )
    return;
  if (!confirmed) {
    if (wasRunning && timer.paused && document.visibilityState !== "hidden")
      toggleTimer();
    return;
  }
  clearInterval(timerInterval);
  const paused = !wasRunning || document.visibilityState === "hidden";
  timer = {
    id: id(),
    kind: current.kind,
    total: current.total,
    end: Date.now() + current.total,
    last: null,
    paused,
  };
  if (paused) timer.remaining = timer.total;
  if (document.visibilityState === "hidden") timer.waitingForScreen = true;
  persistSession();
  training();
  RoutineMotion.animate(
    $("#countdown"),
    [{ opacity: 0.4 }, { opacity: 1 }],
    420,
  );
  if (!paused) {
    audio();
    timerInterval = setInterval(tick, 200);
    tick();
  }
  toast(
    `${label === "série" ? "Série reiniciada" : label === "descanso" ? "Descanso reiniciado" : "Contagem reiniciada"}: ${seconds}s${paused ? " · em pausa" : ""}.`,
  );
}
function stopTrainingTimer() {
  clearInterval(timerInterval);
  timer = null;
  lastBeatSecond = null;
}
function cancelTraining() {
  if (!session || busy || $("#modal").open) return;
  const wasRunning = timer && !timer.paused;
  if (wasRunning) toggleTimer();
  openModal(
    '<h2>Encerrar este treino?</h2><p class="muted modal-intro">As séries desta sessão não serão salvas no histórico. Seus treinos anteriores continuam guardados.</p><div class="timeractions"><button class="btn" id="returnToTraining">Voltar ao treino</button><button class="btn danger" id="discardSession">Encerrar sem salvar</button></div>',
  );
  const goBack = () => {
    closeModal();
    if (wasRunning && timer?.paused) toggleTimer();
  };
  $("#returnToTraining").onclick = goBack;
  $("#modal").oncancel = (event) => {
    event.preventDefault();
    goBack();
  };
  $("#discardSession").onclick = () => {
    stopTrainingTimer();
    cleanupTimerPiP();
    session = null;
    persistSession();
    wake?.release().catch(() => {});
    page = "workouts";
    closeModal();
    render();
  };
}
function endTimer(natural, expectedTimerId = timer?.id) {
  if (!timer || !session || timer.id !== expectedTimerId) return;
  const ended = timer,
    remaining = ended.paused
      ? ended.remaining
      : Math.max(0, ended.end - Date.now());
  stopTrainingTimer();
  if (natural) {
    beep(true);
    haptic([90, 55, 130]);
  }
  if (ended.kind === "prepare" || ended.kind === "transition") {
    beginAutomaticStep();
    return;
  }
  if (ended.kind === "rest") {
    if (session.config?.mode === "auto") beginAutomaticStep();
    else training();
    persistSession();
    return;
  }
  const step = session.steps[session.step];
  // Older saved sessions may contain a timer for a repetition set.
  if (step.e.type === "reps") {
    training();
    persistSession();
    return;
  }
  if (session.config?.mode === "auto") {
    const actual = Math.min(
      Number(step.e.target),
      Math.max(0, Math.round((ended.total - remaining) / 1000)),
    );
    recordTrainingSet(actual);
  } else {
    if (step.e.type === "time")
      session.actual = String(
        Math.min(
          Number(step.e.target),
          Math.max(0, Math.round((ended.total - remaining) / 1000)),
        ),
      );
    training();
    if (natural)
      toast("Tempo concluído. Confira o resultado e conclua a série.");
    persistSession();
  }
}
function completeSet(expectedId = session?.id, expectedStep = session?.step) {
  if (
    !session ||
    timer ||
    busy ||
    session.id !== expectedId ||
    session.step !== expectedStep
  )
    return;
  const value = $("#actual")?.value,
    actual = Number(value);
  if (
    !value?.trim() ||
    !Number.isInteger(actual) ||
    actual < 0 ||
    actual > 100000
  )
    return toast("Informe um valor inteiro válido.");
  recordTrainingSet(actual);
}
function recordTrainingSet(actual) {
  const step = session.steps[session.step];
  if (!step) return;
  session.results.push({
    ...clone(step.e),
    series: step.s,
    actual,
    estimated: false,
    round: step.round,
  });
  session.step++;
  if (session.step === session.steps.length) session.completed = Date.now();
  delete session.actual;
  delete session.redo;
  persistSession();
  if (session.step === session.steps.length) {
    if (session.config?.mode !== "auto" || step.e.type === "reps") beep(true);
    training();
    return;
  }
  if (step.restAfter > 0) startTimer(step.restAfter, "rest");
  else if (session.config?.mode === "auto") {
    if (
      session.steps[session.step].e.type === "time" &&
      session.config.transition > 0
    )
      startTimer(session.config.transition, "transition");
    else beginAutomaticStep();
  } else training();
}
function restoreTraining(saved) {
  if (!session) return;
  session.config ||= {
    mode: "auto",
    transition: 5,
    circuitRest: "round",
  };
  session.steps = buildWorkoutSteps(session.workout, session.config);
  delete session.config.repSeconds;
  if (
    saved &&
    saved.kind !== "rest" &&
    session.steps[session.step]?.e.type === "reps"
  ) {
    stopTrainingTimer();
    persistSession();
    toast(
      "Série recuperada. Faça as repetições no seu ritmo e confirme ao terminar.",
    );
    return;
  }
  if (saved) {
    timer = {
      ...saved,
      id: saved.id || id(),
      remaining: saved.paused
        ? saved.remaining
        : Math.max(0, saved.end - Date.now()),
      paused: true,
      last: null,
    };
    training();
    persistSession();
    toast(
      "Treino recuperado em pausa. Toque em Retomar quando estiver pronto.",
    );
  }
}
function resultsPreview(results) {
  return `<div class="results-preview">${results.map((r) => `<div><span>${esc(r.name)}<small>Série ${r.series} · meta ${esc(r.target)}${r.estimated ? " · estimativa" : ""}</small></span><b>${r.actual}<small>${r.type === "time" ? "s" : "reps"}</small></b></div>`).join("")}</div>`;
}
function editSessionResults() {
  preserveWork();
  openResultsEditor("session", session);
}
function editHistoryResults(hid) {
  const entry = state.history.find((h) => h.id === hid);
  if (entry) openResultsEditor(hid, entry);
}
function openResultsEditor(key, record) {
  resultEdit = { key, base: clone(record), count: record.results.length };
  openModal(
    `<h2>Revisar resultados</h2><p class="muted modal-intro">${esc(record.workout.name)} · corrija o que você realizou em cada série.</p><form id="resultForm">${record.results.map((r, i) => `<div class="result-edit-row"><div><b>${esc(r.name)}</b><small>Série ${r.series} · meta ${esc(r.target)}${r.estimated ? " · estimativa" : ""}</small></div><div><label for="result-${i}" class="sr-only">${esc(r.name)}, série ${r.series}, ${r.type === "time" ? "segundos" : "repetições"} realizados</label><input id="result-${i}" data-result="${i}" type="number" min="0" max="100000" step="1" required value="${r.actual}"><span>${r.type === "time" ? "segundos" : "reps"}</span></div></div>`).join("")}<label for="resultNotes">Observações de sensação / força</label><textarea id="resultNotes">${esc(record.notes || "")}</textarea><p class="footnote">Ao salvar, você confirma os valores apresentados. O histórico e os relatórios usarão os resultados corrigidos.</p><div class="timeractions"><button class="btn" type="button" onclick="closeModal()">Voltar</button><button class="btn primary">Salvar e confirmar valores</button></div></form>`,
  );
  $("#resultForm").onsubmit = saveResultEdits;
}
async function saveResultEdits(event) {
  event.preventDefault();
  if (!resultEdit) return;
  const values = [...document.querySelectorAll("[data-result]")].map((el) =>
    el.value.trim() ? Number(el.value) : NaN,
  );
  if (values.some((v) => !Number.isInteger(v) || v < 0 || v > 100000))
    return toast("Confira os resultados de todas as séries.");
  const apply = (record) => {
    values.forEach((actual, i) => {
      record.results[i].actual = actual;
      record.results[i].estimated = false;
    });
    record.notes = $("#resultNotes").value;
    record.updatedAt = new Date().toISOString();
  };
  if (resultEdit.key === "session") {
    if (!session || session.id !== resultEdit.base.id)
      return toast("Essa sessão não está mais aberta.");
    apply(session);
    persistSession();
    closeModal();
    training();
    toast("Resultados corrigidos.");
  } else {
    const current = state.history.find((h) => h.id === resultEdit.key);
    if (!same(current, resultEdit.base))
      return toast(
        "Este treino mudou na rede. Reabra a revisão para conferir os dados atualizados.",
      );
    const next = clone(state);
    apply(next.history.find((h) => h.id === resultEdit.key));
    if (await save(next)) {
      closeModal();
      render();
      toast("Histórico e relatório atualizados.");
    }
  }
}
