const { test } = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs");
const { JSDOM } = require("jsdom");
const source = fs.readFileSync("public/access.js", "utf8");
const html = fs
  .readFileSync("public/index.html", "utf8")
  .replace(/<script\b[^>]*>[\s\S]*?<\/script>/g, "");
const token = "a".repeat(43);
async function settle() {
  for (let i = 0; i < 8; i++) await new Promise(setImmediate);
}
async function client(t, response, hash = "", prepare = () => {}) {
  const dom = new JSDOM(html, {
    url: "http://192.168.1.2:4148/" + hash,
    runScripts: "outside-only",
    pretendToBeVisual: true,
  });
  t.after(() => dom.window.close());
  const w = dom.window,
    calls = [],
    loaded = [];
  w.document.querySelector("#modal").close = function () {
    this.open = false;
  };
  const append = w.document.body.append.bind(w.document.body);
  w.document.body.append = (...nodes) => {
    append(...nodes);
    for (const node of nodes)
      if (node.tagName === "SCRIPT") {
        loaded.push(new URL(node.src).pathname);
        queueMicrotask(() => node.onload());
      }
  };
  w.fetch = async (url, options = {}) => {
    calls.push({ url, options, hash: w.location.hash });
    const result = await response(url, options);
    if (result instanceof Error) throw result;
    return {
      ok: !result.httpStatus || result.httpStatus < 400,
      status: result.httpStatus || 200,
      json: async () => result.body || result,
    };
  };
  prepare(w);
  w.eval(source);
  await settle();
  return { w, calls, loaded, $: (s) => w.document.querySelector(s) };
}

test("an unapproved LAN browser never loads the application or cached records", async (t) => {
  const c = await client(t, async () => ({
    authenticated: false,
    local: false,
  }));
  assert.equal(c.$(".shell").hidden, true);
  assert.equal(c.loaded.length, 0);
  assert.match(c.$("#accessScreen").textContent, /QR Code/);
  assert.deepEqual(
    c.calls.map((x) => x.url),
    ["/api/access/status"],
  );
  assert.equal(c.w.localStorage.length, 0);
});

test("a QR fragment is removed before fetch and PC approval gates all application scripts", async (t) => {
  let approved = false,
    requested = false;
  const c = await client(
    t,
    async (url, options) => {
      if (url === "/api/access/status")
        return { authenticated: approved, local: false };
      if (url === "/api/access/requests") {
        requested = true;
        assert.deepEqual(JSON.parse(options.body), {
          token,
          name: "Celular de teste",
        });
        return {
          id: "request-id",
          claim: "short-lived-claim",
          code: "103582",
          expiresAt: new Date(Date.now() + 60000).toISOString(),
        };
      }
      assert.equal(options.headers["X-Routine-Claim"], "short-lived-claim");
      return { status: approved ? "approved" : "pending" };
    },
    "#pair=" + token,
  );
  assert.equal(c.w.location.hash, "");
  assert.ok(c.calls.every((x) => x.hash === ""));
  assert.equal(c.loaded.length, 0);
  c.$("#pairName").value = "Celular de teste";
  c.$("#pairForm").dispatchEvent(
    new c.w.Event("submit", { bubbles: true, cancelable: true }),
  );
  await settle();
  assert.equal(requested, true);
  assert.equal(c.$("#pairCode").textContent, "103582");
  assert.equal(c.loaded.length, 0);
  assert.equal(
    c.w.localStorage.length,
    0,
    "invitation and claim never enter localStorage",
  );
  approved = true;
  c.w.document.dispatchEvent(new c.w.Event("visibilitychange"));
  await settle();
  assert.equal(c.$(".shell").hidden, false);
  assert.equal(c.$("#accessScreen").hidden, true);
  assert.equal(c.loaded.at(-2), "/app.js");
  assert.equal(c.loaded[0], "/diagnostics.js");
  assert.equal(c.loaded.filter((s) => s === "/app.js").length, 1);
  assert.ok(c.calls.every((x) => x.options.credentials === "same-origin"));
});

test("invalid and expired invitations stay locked without reading records", async (t) => {
  const invalid = await client(
    t,
    async () => ({ authenticated: false, local: false }),
    "#pair=invalid",
  );
  assert.equal(invalid.w.location.hash, "");
  assert.match(invalid.$("#accessScreen").textContent, /inválido/);
  assert.equal(invalid.loaded.length, 0);
  const expired = await client(
    t,
    async (url) =>
      url === "/api/access/status"
        ? { authenticated: false, local: false }
        : {
            id: "expired",
            claim: "claim",
            code: "123456",
            expiresAt: new Date(Date.now() - 100).toISOString(),
          },
    "#pair=" + token,
  );
  expired.$("#pairName").value = "Teste";
  expired
    .$("#pairForm")
    .dispatchEvent(new expired.w.Event("submit", { cancelable: true }));
  await settle();
  assert.match(expired.$("#accessScreen").textContent, /expirou/);
  assert.equal(expired.loaded.length, 0);
  assert.ok(expired.calls.every((x) => !x.url.startsWith("/api/state")));
});

test("401 locks once, invokes recovery hook and retains drafts without restarting scripts", async (t) => {
  const c = await client(t, async (url) =>
    url === "/api/access/status"
      ? { authenticated: true, local: false }
      : { httpStatus: 401, body: { error: "Acesso necessário" } },
  );
  const loaded = c.loaded.length;
  let preserved = 0;
  c.w.RoutineAccess.onLost = () => {
    preserved++;
  };
  c.w.localStorage.setItem("routine:diary:fixture", "local draft");
  await c.w.fetch("/API/state");
  await c.w.fetch("/api/events");
  assert.equal(preserved, 1);
  assert.equal(c.$(".shell").hidden, true);
  assert.equal(c.w.RoutineAccess.locked, true);
  assert.equal(
    c.w.localStorage.getItem("routine:diary:fixture"),
    "local draft",
  );
  assert.equal(c.loaded.length, loaded);
  assert.match(c.$("#accessScreen").textContent, /revogado/);
});

test("an unreachable PC never starts the app from unverified cache", async (t) => {
  const c = await client(t, async () => Error("offline"));
  assert.equal(c.loaded.length, 0);
  assert.equal(c.$(".shell").hidden, true);
  assert.match(c.$("#accessScreen").textContent, /alcançar o PC/);
});

test("known session expiry locks offline without relying on another response", async (t) => {
  let now = Date.now(),
    online = true,
    preserved = 0;
  const callbacks = new Map();
  let serial = 0;
  const c = await client(
    t,
    async () =>
      online
        ? {
            authenticated: true,
            local: false,
            expiresAt: new Date(now + 2000).toISOString(),
          }
        : Error("PC offline"),
    "",
    (w) => {
      w.Date.now = () => now;
      w.setTimeout = (callback, delay) => {
        const id = ++serial;
        callbacks.set(id, { callback, delay });
        return id;
      };
      w.clearTimeout = (id) => callbacks.delete(id);
    },
  );
  assert.equal(c.w.RoutineAccess.locked, false);
  c.w.RoutineAccess.onLost = () => {
    preserved++;
  };
  c.w.localStorage.setItem("routine:outbox", "preserved pending records");
  const expiry = [...callbacks.values()].find((entry) => entry.delay === 2000);
  assert.ok(expiry);
  online = false;
  now += 2001;
  expiry.callback();
  await settle();
  assert.equal(c.w.RoutineAccess.locked, true);
  assert.equal(c.$(".shell").hidden, true);
  assert.equal(preserved, 1);
  assert.equal(
    c.w.localStorage.getItem("routine:outbox"),
    "preserved pending records",
  );
  assert.equal(
    c.calls.length,
    1,
    "expiry does not need a new network response",
  );
});

test("returning after an expired hidden session locks before checking a disconnected PC", async (t) => {
  let now = Date.now(),
    online = true;
  const c = await client(
    t,
    async () =>
      online
        ? {
            authenticated: true,
            local: false,
            expiresAt: new Date(now + 5000).toISOString(),
          }
        : Error("PC offline"),
    "",
    (w) => {
      w.Date.now = () => now;
    },
  );
  now += 5001;
  online = false;
  await c.w.RoutineAccess.check();
  assert.equal(c.w.RoutineAccess.locked, true);
  assert.equal(c.$(".shell").hidden, true);
  assert.equal(c.calls.length, 1);
});
