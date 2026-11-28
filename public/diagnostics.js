/* Local, bounded diagnostics. Never store diary text, API bodies or profiles. */
(() => {
  const key = "routine:diagnostics";
  let entries = [];
  let flushTimer = null,
    dirty = false,
    lastFlush = -Infinity;
  let readyMs = null;
  const paints = new Map();
  const longTasks = { supported: false, count: 0, totalMs: 0, maxMs: 0 };
  let taskObserver;
  const collectTasks = (tasks) => {
    for (const task of tasks) {
      if (!Number.isFinite(task.duration) || task.duration < 0) continue;
      longTasks.count++;
      longTasks.totalMs += task.duration;
      longTasks.maxMs = Math.max(longTasks.maxMs, task.duration);
    }
  };
  try {
    if (window.PerformanceObserver?.supportedEntryTypes?.includes("longtask")) {
      taskObserver = new PerformanceObserver((list) =>
        collectTasks(list.getEntries()),
      );
      taskObserver.observe({ type: "longtask", buffered: true });
      longTasks.supported = true;
    }
  } catch {
    taskObserver = null;
  }
  // Bounded, in-memory measurements only: no timer, storage or user content.
  const round = (value) => Math.round(value * 10) / 10;
  try {
    entries = JSON.parse(localStorage.getItem(key) || "[]")
      .filter((e) => /^R-[A-Z]+-\d{3}$/.test(e.code))
      .slice(-80);
  } catch {}
  function flush() {
    clearTimeout(flushTimer);
    flushTimer = null;
    if (!dirty) return;
    try {
      localStorage.setItem(key, JSON.stringify(entries));
      dirty = false;
      lastFlush = Date.now();
    } catch {}
  }
  function record(code, component = "app") {
    if (!/^R-[A-Z]+-\d{3}$/.test(code)) return;
    component = String(component)
      .replace(/[^a-z-]/gi, "")
      .slice(0, 40);
    const now = Date.now();
    if (
      entries.some(
        (entry) =>
          entry.code === code &&
          entry.component === component &&
          now - Date.parse(entry.time) < 10000,
      )
    )
      return;
    entries.push({
      time: new Date(now).toISOString(),
      code,
      component,
    });
    entries = entries.slice(-80);
    dirty = true;
    // Keep the first failure immediately; collapse a burst into at most one
    // persisted log per second. These are diagnostics, never user records.
    if (now - lastFlush >= 1000) flush();
    else if (flushTimer === null)
      flushTimer = setTimeout(flush, 1000 - (now - lastFlush));
  }
  function report() {
    if (taskObserver) collectTasks(taskObserver.takeRecords());
    let graphicsSafeMode = false;
    try {
      graphicsSafeMode =
        sessionStorage.getItem("routine:graphics-safe") === "true";
    } catch {}
    return {
      version: 1,
      graphics: window.RoutineSceneMetrics || [],
      sceneStates: window.RoutineSceneStatuses || [],
      events: entries.slice(),
      viewport: { width: innerWidth, height: innerHeight },
      graphicsSafeMode,
      performance: {
        readyMs,
        longTasks: {
          ...longTasks,
          totalMs: round(longTasks.totalMs),
          maxMs: round(longTasks.maxMs),
        },
        paints: Object.fromEntries(paints),
      },
    };
  }
  window.RoutineDiagnostics = {
    record,
    report,
    ready() {
      readyMs ??= round(performance.now());
    },
    paint(page, duration) {
      if (
        !/^(dashboard|workouts|diary|history|report|mobile|settings|session)$/.test(
          page,
        ) ||
        !Number.isFinite(duration) ||
        duration < 0
      )
        return;
      const previous = paints.get(page) || { count: 0, lastMs: 0, maxMs: 0 };
      paints.set(page, {
        count: previous.count + 1,
        lastMs: round(duration),
        maxMs: round(Math.max(previous.maxMs, duration)),
      });
    },
    clear() {
      clearTimeout(flushTimer);
      flushTimer = null;
      dirty = false;
      entries = [];
      try {
        localStorage.removeItem(key);
      } catch {}
    },
  };
  window.addEventListener("pagehide", () => {
    flush();
    if (taskObserver) {
      collectTasks(taskObserver.takeRecords());
      taskObserver.disconnect();
    }
  });
  window.addEventListener("pageshow", (event) => {
    if (event.persisted && taskObserver) {
      try {
        taskObserver.observe({ type: "longtask" });
      } catch {}
    }
  });
  document.addEventListener("visibilitychange", () => {
    if (document.hidden) flush();
  });
  window.addEventListener("error", () => record("R-APP-001"));
  window.addEventListener("unhandledrejection", () => record("R-APP-002"));
  const original = window.fetch;
  if (original)
    window.fetch = async (...args) => {
      try {
        const response = await original(...args);
        if (!response.ok) {
          record(
            `R-HTTP-${String(response.status).padStart(3, "0")}`,
            "network",
          );
          response
            .clone?.()
            .json()
            .then((body) => record(body.code, "api"))
            .catch(() => {});
        }
        return response;
      } catch (error) {
        if (error?.name !== "AbortError") record("R-NET-001", "network");
        throw error;
      }
    };
  window.chrome?.webview?.addEventListener("message", (event) => {
    if (event.data?.type === "routine-graphics-failure")
      window.dispatchEvent(new Event("routine:graphics-safe-mode"));
  });
})();
