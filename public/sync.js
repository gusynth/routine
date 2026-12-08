// Device-local outbox. Replay only changed records, never a stale full database.
let outbox = null,
  connected = true,
  syncConflict = null,
  syncRetry,
  syncAttempt = 0,
  wasDisconnected = false,
  serverClosing = false,
  presenceTimer,
  presenceDelay;
let deviceId;

// Compact 16-bit animated mini-notification stack (top of viewport, below topbar)
const RoutineNotify = (() => {
  const persistent = new Map();
  const timers = new Map();
  const stack = () => document.querySelector("#notifyStack");
  const quiet = () => document.body.classList.contains("quiet-motion");

  function removeEl(el) {
    if (!el || !el.isConnected) return;
    if (quiet()) {
      el.remove();
      return;
    }
    el.classList.add("notify-leave");
    const done = () => el.remove();
    el.addEventListener("animationend", done, { once: true });
    setTimeout(done, 240);
  }

  function build(kind, text, opts = {}) {
    const item = document.createElement("div");
    item.className = `notify-pill notify-${kind}`;
    item.setAttribute("role", kind === "danger" ? "alert" : "status");
    const dot = document.createElement("span");
    dot.className = "notify-dot";
    dot.setAttribute("aria-hidden", "true");
    const msg = document.createElement("span");
    msg.className = "notify-text";
    msg.textContent = text;
    item.append(dot, msg);
    if (opts.actionLabel && typeof opts.onAction === "function") {
      const btn = document.createElement("button");
      btn.type = "button";
      btn.className = "notify-action";
      btn.textContent = opts.actionLabel;
      btn.onclick = (e) => {
        e.stopPropagation();
        opts.onAction();
      };
      item.append(btn);
    }
    if (!opts.persistent) {
      item.classList.add("notify-dismissible");
      item.onclick = () => removeEl(item);
    }
    return item;
  }

  return {
    push(text, kind = "info", duration = 4200, opts = {}) {
      if (window.RoutineAccess?.locked) return;
      const host = stack();
      if (!host) return;
      // Keep stack compact (max 2 transient pills at once)
      const transients = [...host.querySelectorAll(".notify-pill:not([data-key])")];
      while (transients.length >= 2) removeEl(transients.shift());
      const el = build(kind, text, opts);
      host.append(el);
      if (duration > 0) {
        setTimeout(() => removeEl(el), duration);
      }
    },
    setPersistent(key, text, kind = "warn", opts = {}) {
      if (window.RoutineAccess?.locked) return;
      const host = stack();
      if (!host) return;
      const existing = persistent.get(key);
      if (existing && existing.isConnected) {
        const msg = existing.querySelector(".notify-text");
        if (msg && msg.textContent !== text) msg.textContent = text;
        existing.className = `notify-pill notify-${kind}`;
        return;
      }
      const el = build(kind, text, { ...opts, persistent: true });
      el.dataset.key = key;
      persistent.set(key, el);
      host.prepend(el);
    },
    clearPersistent(key) {
      const el = persistent.get(key);
      persistent.delete(key);
      clearTimeout(timers.get(key));
      timers.delete(key);
      if (el) removeEl(el);
    },
    clearAll() {
      for (const [k, el] of persistent) {
        persistent.delete(k);
        el?.remove();
      }
      const host = stack();
      if (host) host.replaceChildren();
    },
  };
})();
window.RoutineNotify = RoutineNotify;
function stateChanges(base, next) {
  const changes = [];
  for (const key of ["profile", "goals", "currentCycle", "favorites"]) {
    if (!same(base?.[key], next?.[key]))
      changes.push({
        key,
        before: base?.[key],
        after: next?.[key],
        label: {
          profile: "Perfil",
          goals: "Metas alimentares",
          favorites: "Refeições favoritas",
          currentCycle: "Ciclo atual",
        }[key],
      });
  }
  for (const key of ["cycles", "history", "diary"]) {
    const entries = (value) =>
      new Map(
        key === "diary"
          ? Object.entries(value || {})
          : (value || []).map((v) => [v.id, v]),
      );
    const old = entries(base?.[key]),
      updated = entries(next?.[key]);
    for (const id of new Set([...old.keys(), ...updated.keys()])) {
      if (!same(old.get(id), updated.get(id)))
        changes.push({
          key,
          id,
          before: old.get(id),
          after: updated.get(id),
          label:
            key === "diary"
              ? `Diário ${id}`
              : key === "history"
                ? `Treino ${updated.get(id)?.workout?.name || old.get(id)?.workout?.name || id}`
                : `Ciclo ${updated.get(id)?.name || old.get(id)?.name || id}`,
        });
    }
  }
  return changes;
}
function mergeState(base, next, remote, choice) {
  if (!remote) return { merged: clone(next), conflicts: [] };
  const merged = clone(remote),
    conflicts = [];
  for (const change of stateChanges(base, next)) {
    const { key, id, after, before } = change;
    const current =
      id === undefined
        ? remote[key]
        : key === "diary"
          ? remote[key][id]
          : remote[key].find((v) => v.id === id);
    const conflict = !same(current, before) && !same(current, after);
    if (conflict) {
      conflicts.push(change);
      if (choice !== "local") continue;
    }
    if (id === undefined) merged[key] = clone(after);
    else if (key === "diary") {
      if (after === undefined) delete merged[key][id];
      else merged[key][id] = clone(after);
    } else {
      const index = merged[key].findIndex((v) => v.id === id);
      if (after === undefined) {
        if (index >= 0) merged[key].splice(index, 1);
      } else if (index < 0) merged[key].push(clone(after));
      else merged[key][index] = clone(after);
    }
  }
  return { merged, conflicts };
}
function localWorkPending(ignoreBusy = false) {
  if (
    session ||
    (busy && !ignoreBusy) ||
    outbox ||
    diaryDirty ||
    (editing && !same(editing, editingBase))
  )
    return true;
  try {
    for (let i = 0; i < localStorage.length; i++) {
      const key = localStorage.key(i);
      if (
        key.startsWith("routine:diary:") ||
        key === "routine:editor" ||
        key === "routine:session"
      )
        return true;
    }
  } catch {}
  return false;
}
function syncLabel() {
  if (busy) return "Sincronizando…";
  if (outbox)
    return syncConflict
      ? "Há alterações em conflito · revise antes de sincronizar"
      : "Salvo neste aparelho · aguardando sincronização com o PC";
  if (!connected)
    return "Sem conexão com o PC · preenchimento guardado neste aparelho";
  if (localWorkPending())
    return "Guardado neste aparelho · alterações ainda não enviadas";
  return "Salvo no PC · sincronizado";
}
function updateSyncStatus() {
  const label = syncLabel();
  const clean = connected && !outbox && !localWorkPending(true);
  const panel = $("#syncPanel"),
    nextState = clean ? "clean" : "pending";
  if (panel && panel.dataset.state !== nextState)
    RoutineMotion.sync(panel, () => (panel.dataset.state = nextState));
  const dot = $("#topbarSyncDot");
  if (dot) {
    dot.dataset.state = !connected
      ? "offline"
      : syncConflict
        ? "conflict"
        : clean
          ? busy
            ? "saving"
            : "clean"
          : "pending";
    dot.title = label;
  }
  if ($("#syncStatus")) {
    const text = clean ? (busy ? "Salvando…" : "Sincronizado") : label;
    if ($("#syncStatus").textContent !== text)
      $("#syncStatus").textContent = text;
    $("#syncStatus").title = label;
  }
  if (!window.RoutineAccess?.locked) {
    if (!connected) {
      wasDisconnected = true;
      const msg = serverClosing
        ? "pc encerrou o routine · dados protegidos neste aparelho"
        : outbox
          ? "sem conexão com o pc · alterações salvas localmente"
          : "sem conexão com o pc · reconectando automaticamente…";
      RoutineNotify.setPersistent("connection", msg, "warn", outbox ? {
        actionLabel: "tentar",
        onAction: () => retryPending(),
      } : {});
    } else if (syncConflict) {
      RoutineNotify.setPersistent(
        "connection",
        "conflito de sincronização · toque para revisar",
        "danger",
        { actionLabel: "revisar", onAction: () => showPendingConflict() },
      );
    } else if (outbox) {
      RoutineNotify.setPersistent(
        "connection",
        busy ? "sincronizando registros locais com o pc…" : "registros locais aguardando envio ao pc",
        "info",
        { actionLabel: "enviar", onAction: () => retryPending() },
      );
    } else {
      RoutineNotify.clearPersistent("connection");
      if (wasDisconnected) {
        wasDisconnected = false;
        serverClosing = false;
        RoutineNotify.push("✓ reconectado · tudo sincronizado com o pc", "ok", 3800);
      }
    }
  }
  if ($("#connection"))
    $("#connection").textContent = connected
      ? "Conectado ao PC"
      : "Sem conexão com o PC";
  const button = $("#syncAction");
  if (button) {
    button.hidden = !outbox;
    button.textContent = syncConflict ? "Revisar" : "Reenviar";
    button.disabled = busy;
  }
  try {
    window.chrome?.webview?.postMessage({
      type: "routine-pending",
      pending: localWorkPending(),
    });
  } catch {}
  clearTimeout(presenceDelay);
  if (!window.RoutineAccess?.locked)
    presenceDelay = setTimeout(reportPresence, 400);
}
async function reportPresence() {
  if (!deviceId || !state || window.RoutineAccess?.locked) return;
  try {
    await fetch("/api/presence", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({
        id: deviceId,
        pending: localWorkPending(),
        description: session
          ? "treino em andamento"
          : outbox
            ? "registros aguardando sincronização"
            : "preenchimento local",
      }),
      signal: AbortSignal.timeout(2000),
      keepalive: true,
    });
  } catch {}
}
function initSync() {
  outbox = cache.get("outbox");
  deviceId = cache.get("device-id") || id();
  cache.set("device-id", deviceId);
  presenceTimer = setInterval(reportPresence, 20000);
}
function cacheServerState(data) {
  if (data?.state) cache.set("last-state", data);
}
function retryLater() {
  clearTimeout(syncRetry);
  if (window.RoutineAccess?.locked) return;
  syncRetry = setTimeout(() => retryPending(), 30000);
}
async function saveState(next) {
  if (busy) {
    // Never drop a save while another request is in flight (e.g. hanging on dead PC).
    const base = outbox?.base ? clone(outbox.base) : clone(state);
    const pending = {
      base,
      next: clone(next),
      createdAt: outbox?.createdAt || new Date().toISOString(),
    };
    if (!cache.set("outbox", pending)) return false;
    outbox = pending;
    state = clone(next);
    updateSyncStatus();
    return true;
  }
  if (outbox) {
    const pending = { ...outbox, next: clone(next) };
    if (!cache.set("outbox", pending)) return false;
    outbox = pending;
    state = clone(next);
    updateSyncStatus();
    await retryPending();
    return true;
  }
  busy = true;
  updateSyncStatus();
  const base = clone(state);
  try {
    let response, data;
    try {
      response = await fetch("/api/state", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ state: next, revision }),
        signal: AbortSignal.timeout(10000),
      });
      if (response.status === 401) throw Error("Acesso expirado");
      if (response.status === 503) {
        serverClosing = true;
        throw Error("Servidor encerrando");
      }
      // Fetch can resolve after headers and still lose the response body when
      // mobile connectivity drops. Until the body is decoded, the save has not
      // been acknowledged and must keep the same replay/recovery guarantee.
      data = await response.json();
    } catch {
      const pending = {
        base,
        next: clone(next),
        createdAt: new Date().toISOString(),
      };
      if (!cache.set("outbox", pending)) return false;
      outbox = pending;
      state = clone(next);
      connected = false;
      retryLater();
      toast("Salvo neste aparelho. Será enviado ao PC ao reconectar.");
      return true;
    }
    connected = true;
    syncAttempt = 0;
    serverClosing = false;
    if (!response.ok) {
      if (response.status === 409) {
        state = data.state;
        revision = data.revision;
        cacheServerState(data);
      }
      throw Error(data.error || "Não foi possível salvar.");
    }
    state = data.state;
    revision = data.revision;
    cacheServerState(data);
    return true;
  } catch (error) {
    toast(
      error.message + " Seus campos continuam disponíveis para tentar de novo.",
    );
    return false;
  } finally {
    busy = false;
    updateSyncStatus();
    if (outbox && connected) retryPending();
  }
}
async function retryPending() {
  if (busy || !outbox || window.RoutineAccess?.locked) return;
  busy = true;
  updateSyncStatus();
  try {
    for (let attempt = 0; attempt < 3; attempt++) {
      const remote = await refresh();
      connected = true;
      const { merged, conflicts } = mergeState(
        outbox.base,
        outbox.next,
        remote.state,
      );
      if (conflicts.length) {
        syncConflict = { ...remote, conflicts };
        return;
      }
      if (same(merged, remote.state)) {
        state = merged;
        revision = remote.revision;
        cacheServerState(remote);
        outbox = null;
        syncConflict = null;
        cache.remove("outbox");
        break;
      }
      const response = await fetch("/api/state", {
        method: "POST",
        headers: { "Content-Type": "application/json" },
        body: JSON.stringify({ state: merged, revision: remote.revision }),
        signal: AbortSignal.timeout(10000),
      });
      if (response.status === 401) return;
      if (response.status === 409) continue;
      const data = await response.json();
      if (!response.ok) {
        syncConflict = {
          ...remote,
          conflicts: [],
          error: data.error || "Não foi possível sincronizar.",
        };
        if (
          response.status === 408 ||
          response.status === 429 ||
          response.status >= 500
        )
          retryLater();
        return;
      }
      state = data.state;
      revision = data.revision;
      cacheServerState(data);
      outbox = null;
      syncConflict = null;
      cache.remove("outbox");
      break;
    }
      if (outbox) retryLater();
      else {
        clearTimeout(syncRetry);
        syncAttempt = 0;
        serverClosing = false;
        if (!session && !editing && !diaryDirty && !$("#modal").open) render();
      }
  } catch {
    connected = false;
    retryLater();
  } finally {
    busy = false;
    updateSyncStatus();
  }
}
function describeConflictValue(change, value) {
  if (!value) return "Registro ausente.";
  if (change.key === "diary")
    return (
      Object.entries(value.meals || {})
        .map(([meal, text]) => `${meal}: ${text || "Não registrado"}`)
        .join("\n") +
      "\nSituação: " +
      (value.status === "complete" ? "Finalizado" : "Rascunho")
    );
  if (change.key === "profile")
    return `Altura: ${value.height} m\nPeso: ${value.weight} kg\nObservações: ${value.notes || "Sem observações"}`;
  if (change.key === "goals" || change.key === "favorites")
    return value.map((goal) => goal.name).join("\n");
  if (change.key === "cycles")
    return `${value.name} · meta de ${value.goal} treinos\n${value.workouts.map((workout) => workout.name + ": " + workout.exercises.length + " exercícios").join("\n")}`;
  if (change.key === "history")
    return `${value.workout.name} · ${value.date}\n${value.results.map((result) => result.name + ", série " + result.series + ": " + result.actual + (result.type === "time" ? "s" : " reps")).join("\n")}\n${value.notes || "Sem observações"}`;
  return (
    state.cycles.find((cycle) => cycle.id === value)?.name ||
    "Ciclo selecionado"
  );
}
function showPendingConflict() {
  if (!outbox) return;
  if (!syncConflict) {
    retryPending();
    return;
  }
  openModal(
    `<h2>Revisar sincronização</h2><p class="footnote">Seu preenchimento continua salvo neste aparelho. Confira as diferenças antes de escolher. Os demais registros serão preservados.</p>${syncConflict.error ? `<p class="estimate-note">${esc(syncConflict.error)}</p>` : syncConflict.conflicts.map((c) => `<details class="sequence-panel"><summary>${esc(c.label)}</summary><label>Neste aparelho</label><pre class="backup-preview">${esc(describeConflictValue(c, c.after))}</pre><label>Versão do PC</label><pre class="backup-preview">${esc(describeConflictValue(c, c.id === undefined ? syncConflict.state[c.key] : c.key === "diary" ? syncConflict.state[c.key][c.id] : syncConflict.state[c.key].find((v) => v.id === c.id)))}</pre></details>`).join("")}<div class="timeractions"><button class="btn" onclick="closeModal()">Decidir depois</button>${syncConflict.conflicts.length ? '<button class="btn" onclick="resolvePending(\'remote\')">Manter versão do PC nos conflitos</button><button class="btn primary" onclick="resolvePending(\'local\')">Manter minha versão nos conflitos</button>' : syncConflict.error ? '<button class="btn primary" id="retryPendingButton">Tentar sincronizar novamente</button>' : ""}</div>`,
  );
  const retry = $("#retryPendingButton");
  if (retry)
    retry.onclick = () => {
      closeModal();
      retryPending();
    };
}
async function resolvePending(choice) {
  if (busy || !outbox || !syncConflict || !["local", "remote"].includes(choice))
    return;
  const snapshot = syncConflict;
  try {
    const remote = await refresh();
    if (remote.revision !== snapshot.revision) {
      syncConflict = {
        ...remote,
        ...mergeState(outbox.base, outbox.next, remote.state),
      };
      showPendingConflict();
      toast("O PC recebeu novas alterações. Confira novamente.");
      return;
    }
    const { merged } = mergeState(
      outbox.base,
      outbox.next,
      remote.state,
      choice,
    );
    const pending = {
      base: clone(remote.state),
      next: merged,
      createdAt: outbox.createdAt,
    };
    if (!cache.set("outbox", pending)) return;
    outbox = pending;
    state = clone(merged);
    syncConflict = null;
    closeModal();
    await retryPending();
  } catch {
    connected = false;
    toast("Reconecte ao PC antes de resolver o conflito.");
    updateSyncStatus();
  }
}
window.addEventListener("online", () => {
  syncAttempt = 0;
  if (outbox) retryPending();
  else window.reconnectRoutineEvents?.();
});
window.addEventListener("offline", () => {
  preserveWork?.();
  connected = false;
  updateSyncStatus();
});
window.addEventListener("pagehide", () => {
  clearTimeout(syncRetry);
  clearTimeout(presenceDelay);
  clearInterval(presenceTimer);
  reportPresence();
});
window.addEventListener("pageshow", () => {
  if (deviceId && !window.RoutineAccess?.locked) {
    clearInterval(presenceTimer);
    presenceTimer = setInterval(reportPresence, 20000);
    syncAttempt = 0;
    if (outbox) retryPending();
    window.reconnectRoutineEvents?.();
  }
});
