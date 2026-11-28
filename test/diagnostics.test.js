const { test } = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const { JSDOM } = require("jsdom");

function scene(t, query = "") {
  const dom = new JSDOM(fs.readFileSync("public/scene/index.html", "utf8"), {
    url: "http://routine.test/scene/index.html" + query,
    runScripts: "outside-only",
  });
  t.after(() => dom.window.close());
  dom.window.eval(fs.readFileSync("public/scene/guard.js", "utf8"));
  return dom.window;
}
test("a scene keeps its poster until an actual frame, then restores it on context loss", (t) => {
  const w = scene(t, "?view=workout&palette=1"),
    root = w.document.querySelector("#routine-raycast-glass-final");
  assert.equal(root.classList.contains("rr-rendered"), false);
  assert.match(
    w.document.querySelector(".rr-poster").src,
    /workout-banner-1.svg/,
  );
  w.RoutineSceneGuard.ready();
  assert.equal(root.classList.contains("rr-rendered"), true);
  w.RoutineSceneGuard.pending();
  assert.equal(root.classList.contains("rr-rendered"), true);
  w.RoutineSceneGuard.ready();
  assert.equal(root.classList.contains("rr-rendered"), true);
  const event = new w.Event("webglcontextlost", { cancelable: true });
  w.document.querySelector("canvas").dispatchEvent(event);
  assert.equal(event.defaultPrevented, true);
  assert.equal(root.classList.contains("rr-rendered"), false);
  assert.match(w.document.querySelector(".rr-status").textContent, /R-GFX-002/);
  assert.equal(
    w.document.querySelector(".rr-play").textContent,
    "Tentar animação",
  );
  w.RoutineSceneGuard.ready();
  assert.equal(root.classList.contains("rr-rendered"), false);
});
test("initialization and shader failures preserve a local poster and an actionable code", (t) => {
  const w = scene(t);
  w.RoutineSceneGuard.fail("R-GFX-005");
  assert.equal(w.RoutineSceneGuard.failed, true);
  assert.match(
    w.document.querySelector(".rr-poster").src,
    /routine-symbol.svg/,
  );
  assert.equal(w.document.querySelector(".rr-status").hidden, false);
  assert.match(w.document.querySelector(".rr-status").textContent, /R-GFX-005/);
});
test("diagnostics bound and deduplicate local entries, never capturing API bodies", async (t) => {
  const dom = new JSDOM("", {
    url: "http://routine.test",
    runScripts: "outside-only",
  });
  t.after(() => dom.window.close());
  const w = dom.window;
  w.fetch = async () => ({
    ok: false,
    status: 503,
    json: async () => ({ private: "meal text" }),
  });
  w.eval(fs.readFileSync("public/diagnostics.js", "utf8"));
  await w.fetch("/api/state", { body: '{"meals":"private diary"}' });
  const diag = w.RoutineDiagnostics;
  assert.equal(diag.report().events[0].code, "R-HTTP-503");
  diag.record("R-GFX-002", "graphics");
  diag.record("R-GFX-002", "graphics");
  assert.equal(diag.report().events.length, 2);
  diag.record("R-HTTP-503", "network");
  assert.equal(
    diag.report().events.length,
    2,
    "interleaved failures remain deduplicated",
  );
  for (let i = 0; i < 200; i++)
    diag.record(`R-TEST-${String(i).padStart(3, "0")}`, "test");
  assert.equal(diag.report().events.length, 80);
  w.dispatchEvent(new w.Event("pagehide"));
  assert.doesNotMatch(
    w.localStorage.getItem("routine:diagnostics"),
    /private|meal text|meals/,
  );
  diag.clear();
  assert.equal(diag.report().events.length, 0);
});

test("diagnostic bursts persist once initially and once on lifecycle flush", (t) => {
  const dom = new JSDOM("", {
    url: "http://routine.test",
    runScripts: "outside-only",
  });
  t.after(() => dom.window.close());
  const w = dom.window,
    proto = w.localStorage.constructor.prototype,
    original = proto.setItem;
  let writes = 0;
  proto.setItem = function (key, value) {
    writes++;
    return original.call(this, key, value);
  };
  w.eval(fs.readFileSync("public/diagnostics.js", "utf8"));
  for (let i = 0; i < 80; i++)
    w.RoutineDiagnostics.record(`R-TEST-${String(i).padStart(3, "0")}`);
  assert.equal(writes, 1);
  assert.equal(w.RoutineDiagnostics.report().events.length, 80);
  w.dispatchEvent(new w.Event("pagehide"));
  assert.equal(writes, 2);
  assert.equal(
    JSON.parse(w.localStorage.getItem("routine:diagnostics")).length,
    80,
  );
  w.dispatchEvent(new w.Event("pagehide"));
  assert.equal(writes, 2, "clean lifecycle flushes never rewrite the log");
  w.RoutineDiagnostics.record("R-TEST-100");
  w.RoutineDiagnostics.clear();
  w.dispatchEvent(new w.Event("pagehide"));
  assert.equal(w.localStorage.getItem("routine:diagnostics"), null);
});

test("performance diagnostics stay in memory, bound screen names and survive browser cache return", (t) => {
  const dom = new JSDOM("", {
    url: "http://routine.test",
    runScripts: "outside-only",
  });
  t.after(() => dom.window.close());
  const w = dom.window;
  let deliver,
    observer,
    disconnected = 0;
  const observations = [];
  w.PerformanceObserver = class {
    static supportedEntryTypes = ["longtask"];
    constructor(callback) {
      deliver = callback;
      observer = this;
      this.pending = [];
    }
    observe(options) {
      observations.push(options);
    }
    takeRecords() {
      return this.pending.splice(0);
    }
    disconnect() {
      disconnected++;
    }
  };
  w.eval(fs.readFileSync("public/diagnostics.js", "utf8"));
  deliver({
    getEntries: () => [
      { duration: 55, name: "private ignored metadata" },
      { duration: 90 },
    ],
  });
  observer.pending.push({ duration: 75 });
  w.RoutineDiagnostics.ready();
  const ready = w.RoutineDiagnostics.report().performance.readyMs;
  w.RoutineDiagnostics.ready();
  for (let i = 0; i < 200; i++) w.RoutineDiagnostics.paint("diary", i / 10);
  w.RoutineDiagnostics.paint("personal text", 12);
  w.RoutineDiagnostics.paint("report", Infinity);
  const report = w.RoutineDiagnostics.report();
  assert.equal(report.performance.readyMs, ready);
  assert.equal(report.performance.longTasks.count, 3);
  assert.equal(report.performance.longTasks.totalMs, 220);
  assert.equal(report.performance.longTasks.maxMs, 90);
  assert.deepEqual(Object.keys(report.performance.paints), ["diary"]);
  assert.equal(report.performance.paints.diary.count, 200);
  assert.equal(report.performance.paints.diary.lastMs, 19.9);
  assert.equal(w.localStorage.length, 0, "measurements never persist");
  assert.doesNotMatch(JSON.stringify(report), /private ignored|personal text/);
  w.dispatchEvent(new w.PageTransitionEvent("pagehide", { persisted: true }));
  assert.equal(disconnected, 1);
  w.dispatchEvent(new w.PageTransitionEvent("pageshow", { persisted: true }));
  assert.equal(observations.length, 2);
  assert.equal(
    observations[1].buffered,
    undefined,
    "return must not count buffered tasks twice",
  );
});

test("diagnostic report works without performance observers or storage access", (t) => {
  const dom = new JSDOM("", {
    url: "http://routine.test",
    runScripts: "outside-only",
  });
  t.after(() => dom.window.close());
  const w = dom.window;
  Object.defineProperty(w, "sessionStorage", {
    get() {
      throw Error("blocked");
    },
  });
  w.eval(fs.readFileSync("public/diagnostics.js", "utf8"));
  assert.equal(
    w.RoutineDiagnostics.report().performance.longTasks.supported,
    false,
  );
  assert.equal(w.RoutineDiagnostics.report().graphicsSafeMode, false);
});
