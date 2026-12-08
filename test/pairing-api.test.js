const { test } = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs/promises");
const os = require("node:os");
const path = require("node:path");
const http = require("node:http");
const { Readable } = require("node:stream");

test("LAN API requires pairing, preserves sessions on restart and closes revoked streams", async (t) => {
  const directory = await fs.mkdtemp(
    path.join(os.tmpdir(), "routine-pair-api-"),
  );
  process.env.ROUTINE_DB = path.join(directory, "database.json");
  process.env.PORT = "0";
  const { start } = require("../server");
  let server = await start(),
    reader;
  t.after(async () => {
    if (reader) await reader.cancel();
    server.closeAllConnections();
    await new Promise((resolve) => server.close(resolve));
    const resolved = path.resolve(directory);
    assert.equal(path.dirname(resolved), path.resolve(os.tmpdir()));
    assert.match(path.basename(resolved), /^routine-pair-api-[a-z0-9]+$/i);
    assert.equal((await fs.lstat(resolved)).isSymbolicLink(), false);
    await fs.rm(resolved, { recursive: true, force: true });
  });
  function request(route, { remote = false, cookie, ...options } = {}) {
    const headers = { ...options.headers };
    if (remote) headers.Host = "192.168.1.2:" + server.address().port;
    if (cookie) headers.Cookie = cookie;
    // Native HTTP preserves the explicit Host header. Node fetch normalizes it
    // to the URL authority, which would accidentally exercise local admin.
    return new Promise((resolve, reject) => {
      const req = http.request(
        {
          hostname: "127.0.0.1",
          port: server.address().port,
          path: route,
          method: options.method || "GET",
          headers,
        },
        (res) => {
          let body;
          resolve({
            status: res.statusCode,
            headers: {
              get(name) {
                const value = res.headers[name.toLowerCase()];
                return Array.isArray(value)
                  ? value.join(", ")
                  : (value ?? null);
              },
            },
            json() {
              return (body ||= (async () => {
                const chunks = [];
                for await (const chunk of res) chunks.push(chunk);
                return JSON.parse(Buffer.concat(chunks).toString("utf8"));
              })());
            },
            get body() {
              return Readable.toWeb(res);
            },
          });
        },
      );
      req.on("error", reject);
      req.end(options.body);
    });
  }
  const post = (route, data, options = {}) =>
    request(route, {
      ...options,
      method: "POST",
      headers: { ...options.headers, "Content-Type": "application/json" },
      body: JSON.stringify(data),
    });
  for (const route of [
    "/api/state",
    "/api/backups",
    "/api/backups/export",
    "/api/events",
    "/api/mobile",
    "/api/mobile/qr?ip=192.168.1.2",
    "/api/access/devices",
  ]) {
    const response = await request(route, { remote: true });
    assert.equal(response.status, 401, route);
    assert.equal((await response.json()).code, "R-AUTH-001");
  }
  assert.deepEqual(
    await (await request("/api/access/status", { remote: true })).json(),
    { authenticated: false, local: false },
  );
  assert.equal((await request("/api/health", { remote: true })).status, 200);
  const health = await (await request("/api/health", { remote: true })).json();
  assert.deepEqual(Object.keys(health).sort(), ["app", "version"]);
  assert.equal(
    (
      await request("/api/state", {
        remote: true,
        headers: { "X-Forwarded-For": "127.0.0.1" },
      })
    ).status,
    401,
  );
  const localStatus = await (await request("/api/access/status")).json();
  assert.equal(localStatus.local, true);
  assert.equal((await request("/api/mobile/qr?ip=192.168.1.2")).status, 400);
  let invitation = await (await post("/api/access/invites", {})).json();
  assert.match(invitation.token, /^[A-Za-z0-9_-]{43}$/);
  const qr = await request(
    "/api/mobile/qr?ip=192.168.1.2&invite=" + invitation.id,
  );
  assert.equal(qr.status, 200);
  assert.match(qr.headers.get("content-type"), /image\/png/);
  const pending = await (
    await post(
      "/api/access/requests",
      { token: invitation.token, name: "Telefone QA" },
      { remote: true },
    )
  ).json();
  const claimOptions = {
    remote: true,
    headers: { "X-Routine-Claim": pending.claim },
  };
  assert.equal(
    (
      await (
        await request("/api/access/requests/" + pending.id, claimOptions)
      ).json()
    ).status,
    "pending",
  );
  assert.equal(
    (
      await post(
        "/api/access/requests/" + pending.id + "/decision",
        { approve: true },
        { remote: true },
      )
    ).status,
    401,
  );
  const listed = await (await request("/api/access/devices")).json();
  assert.equal(listed.pending[0].code, pending.code);
  assert.equal("claim" in listed.pending[0], false);
  assert.equal(
    (
      await post("/api/access/requests/" + pending.id + "/decision", {
        approve: true,
      })
    ).status,
    200,
  );
  const approved = await request(
    "/api/access/requests/" + pending.id,
    claimOptions,
  );
  const cookie = approved.headers.get("set-cookie").split(";")[0];
  assert.match(approved.headers.get("set-cookie"), /HttpOnly; SameSite=Strict/);
  const body = await approved.json();
  assert.equal(body.status, "approved");
  assert.equal("token" in body, false);
  assert.equal(
    (
      await request("/api/access/requests/" + pending.id, claimOptions)
    ).headers.get("set-cookie"),
    approved.headers.get("set-cookie"),
    "lost cookie response is repeatable",
  );
  assert.equal(
    (await request("/api/state", { remote: true, cookie })).status,
    200,
  );
  assert.equal(
    (await request("/api/mobile", { remote: true, cookie })).status,
    403,
  );
  assert.equal(
    (await request("/api/access/devices", { remote: true, cookie })).status,
    403,
  );
  assert.equal(
    (await post("/api/access/invites", {}, { remote: true, cookie })).status,
    403,
  );
  assert.equal(
    (
      await request("/api/state", {
        remote: true,
        cookie,
        headers: { Origin: "https://evil.example" },
      })
    ).status,
    403,
  );

  const state = {
    currentCycle: "c",
    cycles: [
      { id: "c", name: "QA", start: "2026-11-29", goal: 20, workouts: [] },
    ],
    history: [],
    diary: {},
    profile: { height: 1.7, weight: 70, notes: "fixture", weights: [] },
    goals: [],
  };
  assert.equal(
    (await post("/api/state", { state, revision: 0 }, { remote: true, cookie }))
      .status,
    200,
  );
  assert.equal(
    (await (await request("/api/state", { remote: true, cookie })).json()).state
      .profile.notes,
    "fixture",
  );
  const registry = await fs.readFile(
    path.join(directory, ".runtime", "access.json"),
    "utf8",
  );
  assert.equal(registry.includes(cookie.split("=")[1]), false);
  assert.equal(registry.includes(invitation.token), false);
  server.closeAllConnections();
  await new Promise((resolve) => server.close(resolve));
  server = await start();
  assert.equal(
    (
      await (
        await request("/api/access/status", { remote: true, cookie })
      ).json()
    ).authenticated,
    true,
  );
  const stream = await request("/api/events", { remote: true, cookie });
  reader = stream.body.getReader();
  assert.match(
    new TextDecoder().decode((await reader.read()).value),
    /data: 1/,
  );
  const next = reader.read();
  const originalWrite = fs.writeFile;
  let releaseWrite, enteredWrite;
  const writeEntered = new Promise((resolve) => (enteredWrite = resolve));
  fs.writeFile = async (file, ...args) => {
    if (file === path.join(directory, "database.json.tmp") && !releaseWrite)
      await new Promise((resolve) => {
        releaseWrite = resolve;
        enteredWrite();
      });
    return originalWrite(file, ...args);
  };
  const acceptedState = structuredClone(state);
  acceptedState.profile.notes = "accepted before revocation";
  const forbiddenState = structuredClone(state);
  forbiddenState.profile.notes = "must not be committed";
  let acceptedSave, queuedSave;
  try {
    acceptedSave = post(
      "/api/state",
      { state: acceptedState, revision: 1 },
      { remote: true, cookie },
    );
    await writeEntered;
    const queued = new Promise((resolve) =>
      server.once("request", (req) => req.once("end", resolve)),
    );
    queuedSave = post(
      "/api/state",
      { state: forbiddenState, revision: 1 },
      { remote: true, cookie },
    );
    await queued;
    assert.equal(
      (
        await request("/api/access/devices/" + body.deviceId, {
          method: "DELETE",
        })
      ).status,
      200,
    );
  } finally {
    fs.writeFile = originalWrite;
    releaseWrite?.();
  }
  assert.equal(
    (await acceptedSave).status,
    200,
    "an already executing commit completes durably",
  );
  assert.equal(
    (await queuedSave).status,
    401,
    "a queued save rechecks access after revocation",
  );
  assert.equal(
    (await (await request("/api/state")).json()).state.profile.notes,
    "accepted before revocation",
  );
  assert.equal(
    (await next).done,
    true,
    "revocation closes stream without waiting for heartbeat",
  );
  assert.equal(
    (await request("/api/state", { remote: true, cookie })).status,
    401,
  );
  // The short-lived claim must not resurrect a revoked authorization either.
  await reader.cancel();
  reader = null;
  assert.equal(
    (await request("/api/access/requests/" + pending.id, claimOptions)).status,
    404,
    "restart discarded pending claims",
  );

  invitation = await (await post("/api/access/invites", {})).json();
  const denied = await (
    await post(
      "/api/access/requests",
      { token: invitation.token, name: "Negado" },
      { remote: true },
    )
  ).json();
  await post("/api/access/requests/" + denied.id + "/decision", {
    approve: false,
  });
  assert.equal(
    (
      await (
        await request("/api/access/requests/" + denied.id, {
          remote: true,
          headers: { "X-Routine-Claim": denied.claim },
        })
      ).json()
    ).status,
    "denied",
  );
});
