const { test } = require("node:test");
const assert = require("node:assert/strict");
const fs = require("node:fs/promises");
const path = require("node:path");
const os = require("node:os");
const { EventEmitter } = require("node:events");
const {
  createAccess,
  localAdmin,
  expireStream,
  INVITE_MS,
  SESSION_MS,
} = require("../lib/access");

function request(headers = {}, remoteAddress = "192.168.1.20") {
  return {
    socket: { remoteAddress },
    get(key) {
      return { host: "192.168.1.2:3000", ...headers }[key.toLowerCase()];
    },
  };
}
async function fixture(t) {
  const directory = await fs.mkdtemp(path.join(os.tmpdir(), "routine-access-"));
  t.after(async () => {
    const resolved = path.resolve(directory);
    assert.equal(path.dirname(resolved), path.resolve(os.tmpdir()));
    assert.match(path.basename(resolved), /^routine-access-[a-z0-9]+$/i);
    assert.equal((await fs.lstat(resolved)).isSymbolicLink(), false);
    await fs.rm(resolved, { recursive: true, force: true });
  });
  const file = path.join(directory, ".runtime", "access.json");
  let time = Date.now(),
    failures = false,
    writes = 0;
  const options = {
    now: () => time,
    io: {
      ...fs,
      async writeFile(...args) {
        if (failures) throw Error("fixture write failure");
        writes++;
        return fs.writeFile(...args);
      },
    },
  };
  const access = createAccess(file, options);
  await access.load();
  return {
    access,
    file,
    options,
    advance(ms) {
      time += ms;
    },
    get writes() {
      return writes;
    },
    fail(value) {
      failures = value;
    },
  };
}
async function paired(access, name = "Telefone de teste") {
  const invitation = access.issueInvite();
  const pending = access.request(request(), { token: invitation.token, name });
  access.decision(pending.id, true);
  const claimed = await access.claim(
    request({ "x-routine-claim": pending.claim }),
    pending.id,
  );
  return { pending, claimed, cookie: claimed.cookie.split(";")[0] };
}

test("administration requires both direct loopback and loopback Host", () => {
  assert.equal(
    localAdmin(request({ host: "localhost:3000" }, "127.0.0.1")),
    true,
  );
  assert.equal(localAdmin(request({ host: "[::1]:3000" }, "::1")), true);
  assert.equal(
    localAdmin(request({ host: "127.0.0.1:3000" }, "::ffff:127.0.0.1")),
    true,
  );
  assert.equal(
    localAdmin(
      request({ host: "localhost:3000", "x-forwarded-for": "127.0.0.1" }),
    ),
    false,
  );
  assert.equal(localAdmin(request({}, "127.0.0.1")), false);
  assert.equal(
    localAdmin(request({ host: "evil.localhost:3000" }, "127.0.0.1")),
    false,
  );
});

test("single-use invitations expire, supersede old links and keep claims private", async (t) => {
  const f = await fixture(t),
    a = f.access;
  const old = a.issueInvite(),
    current = a.issueInvite();
  assert.equal(a.inviteToken(old.id), null);
  assert.throws(
    () => a.request(request(), { token: old.token, name: "Celular" }),
    (e) => e.code === "R-AUTH-002",
  );
  const pending = a.request(request(), {
    token: current.token,
    name: "Celular",
  });
  assert.match(pending.code, /^\d{6}$/);
  assert.match(pending.claim, /^[A-Za-z0-9_-]{43}$/);
  assert.equal(a.inviteToken(current.id), null);
  assert.throws(
    () => a.request(request(), { token: current.token, name: "Outro" }),
    (e) => e.status === 400,
  );
  await assert.rejects(
    a.claim(request({ "x-routine-claim": "x".repeat(43) }), pending.id),
    (e) => e.status === 404,
  );
  assert.equal(
    (await a.claim(request({ "x-routine-claim": pending.claim }), pending.id))
      .status,
    "pending",
  );
  assert.equal(f.writes, 0);
  f.advance(INVITE_MS + 1);
  assert.equal(
    (await a.claim(request({ "x-routine-claim": pending.claim }), pending.id))
      .status,
    "expired",
  );
  assert.throws(
    () => a.decision(pending.id, true),
    (e) => e.status === 404,
  );
  const expired = a.issueInvite();
  f.advance(INVITE_MS + 1);
  assert.equal(a.inviteToken(expired.id), null);
});

test("approved sessions persist only hashes, survive restart and never write during polls", async (t) => {
  const f = await fixture(t),
    a = f.access;
  const { pending, claimed, cookie } = await paired(a);
  assert.match(claimed.cookie, /HttpOnly; SameSite=Strict; Max-Age=2592000/);
  const retry = await a.claim(
    request({ "x-routine-claim": pending.claim }),
    pending.id,
  );
  assert.equal(retry.cookie, claimed.cookie);
  assert.equal(
    f.writes,
    1,
    "replaying a lost response must not write a new session",
  );
  const stored = await fs.readFile(f.file, "utf8");
  assert.doesNotMatch(stored, new RegExp(pending.claim));
  assert.equal(stored.includes(cookie.split("=")[1]), false);
  assert.match(JSON.parse(stored).devices[0].hash, /^[a-f0-9]{64}$/);
  const next = createAccess(f.file, f.options);
  await next.load();
  for (let i = 0; i < 20; i++)
    assert.equal(next.authenticate(request({ cookie })).authenticated, true);
  assert.equal(f.writes, 1);
  assert.equal(
    next.authenticate(request({ cookie: `${cookie}; ${cookie}` }))
      .authenticated,
    false,
  );
  assert.equal(next.list().devices[0].id, claimed.deviceId);
  assert.equal("hash" in next.list().devices[0], false);
  f.advance(SESSION_MS + 1);
  assert.equal(next.authenticate(request({ cookie })).authenticated, false);
  assert.equal(next.sessionActive(claimed.deviceId), false);
  assert.equal(next.list().devices.length, 0);
  assert.equal(f.writes, 1);
});

test("denial, revocation and logout remove access without changing other sessions", async (t) => {
  const f = await fixture(t),
    a = f.access;
  const invitation = a.issueInvite(),
    denied = a.request(request(), {
      token: invitation.token,
      name: "Não aprovado",
    });
  a.decision(denied.id, false);
  assert.equal(
    (await a.claim(request({ "x-routine-claim": denied.claim }), denied.id))
      .status,
    "denied",
  );
  const first = await paired(a, "Primeiro"),
    second = await paired(a, "Segundo");
  const revoked = [];
  a.onRevoke((id) => revoked.push(id));
  await a.revoke(first.claimed.deviceId);
  const replay = await a.claim(
    request({ "x-routine-claim": first.pending.claim }),
    first.pending.id,
  );
  assert.equal(replay.status, "denied");
  assert.equal(replay.cookie, undefined);
  assert.equal(
    a.authenticate(request({ cookie: first.cookie })).authenticated,
    false,
  );
  assert.equal(
    a.authenticate(request({ cookie: second.cookie })).authenticated,
    true,
  );
  assert.deepEqual(revoked, [first.claimed.deviceId]);
  const clear = await a.logout(request({ cookie: second.cookie }));
  assert.match(clear, /Max-Age=0/);
  assert.equal(
    a.authenticate(request({ cookie: second.cookie })).authenticated,
    false,
  );
});

test("failed persistence never grants a session and a claim can safely retry", async (t) => {
  const f = await fixture(t),
    a = f.access,
    invitation = a.issueInvite();
  const pending = a.request(request(), {
    token: invitation.token,
    name: "Telefone",
  });
  a.decision(pending.id, true);
  f.fail(true);
  await assert.rejects(
    a.claim(request({ "x-routine-claim": pending.claim }), pending.id),
    (e) => e.code === "R-AUTH-006",
  );
  assert.equal(a.list().devices.length, 0);
  f.fail(false);
  const results = await Promise.all([
    a.claim(request({ "x-routine-claim": pending.claim }), pending.id),
    a.claim(request({ "x-routine-claim": pending.claim }), pending.id),
  ]);
  assert.equal(results.filter((r) => r.cookie).length, 1);
  assert.equal(a.list().devices.length, 1);
  assert.equal(f.writes, 1);
});

test("names are validated after normalization so every accepted device reloads", async (t) => {
  const f = await fixture(t),
    a = f.access,
    invitation = a.issueInvite();
  assert.throws(
    () =>
      a.request(request(), {
        token: invitation.token,
        name: "\u0344".repeat(60),
      }),
    (e) => e.status === 400,
  );
  const { cookie } = await paired(a, "  Cafe\u0301  ");
  assert.equal(a.list().devices[0].name, "Café");
  const restarted = createAccess(f.file, f.options);
  await restarted.load();
  assert.equal(restarted.authenticate(request({ cookie })).name, "Café");
});

test("a claim expiring while queued behind storage cannot create another session", async (t) => {
  const f = await fixture(t),
    a = f.access;
  const original = f.options.io.writeFile;
  let release, entered;
  const waiting = new Promise((resolve) => (entered = resolve));
  f.options.io.writeFile = async (...args) => {
    if (!release) {
      await new Promise((resolve) => {
        release = resolve;
        entered();
      });
    }
    return original(...args);
  };
  const firstInvite = a.issueInvite(),
    first = a.request(request(), {
      token: firstInvite.token,
      name: "Primeiro",
    });
  a.decision(first.id, true);
  const firstClaim = a.claim(
    request({ "x-routine-claim": first.claim }),
    first.id,
  );
  await waiting;
  const secondInvite = a.issueInvite(),
    second = a.request(request(), {
      token: secondInvite.token,
      name: "Segundo",
    });
  a.decision(second.id, true);
  const secondClaim = a.claim(
    request({ "x-routine-claim": second.claim }),
    second.id,
  );
  const rejected = assert.rejects(secondClaim, (e) => e.code === "R-AUTH-002");
  f.advance(INVITE_MS + 1);
  release();
  await firstClaim;
  await rejected;
  assert.equal(a.list().devices.length, 1);
  assert.equal(f.writes, 1);
});

test("corrupt authorization stores fail closed and are preserved", async (t) => {
  const f = await fixture(t);
  await fs.mkdir(path.dirname(f.file), { recursive: true });
  for (const text of [
    "{broken",
    '{"version":1,"devices":[{}]}',
    '{"version":9,"devices":[]}',
  ]) {
    await fs.writeFile(f.file, text);
    const a = createAccess(f.file);
    await assert.rejects(a.load(), (e) => e.code === "R-AUTH-006");
    assert.equal(await fs.readFile(f.file, "utf8"), text);
  }
});

test("pairing limits attempts and pending requests without writing disk", async (t) => {
  const f = await fixture(t),
    a = f.access;
  for (let i = 0; i < 10; i++)
    assert.throws(() =>
      a.request(request(), { token: "invalid", name: "Telefone" }),
    );
  assert.throws(
    () => a.request(request(), { token: "invalid", name: "Telefone" }),
    (e) => e.status === 429,
  );
  f.advance(60001);
  for (let i = 0; i < 20; i++) {
    const invitation = a.issueInvite();
    a.request(request({}, `192.168.1.${30 + i}`), {
      token: invitation.token,
      name: "Telefone",
    });
  }
  const invitation = a.issueInvite();
  assert.throws(
    () =>
      a.request(request({}, "192.168.1.99"), {
        token: invitation.token,
        name: "Telefone",
      }),
    (e) => e.status === 429,
  );
  assert.equal(f.writes, 0);
});

test("authorized devices are capped without partially persisting another session", async (t) => {
  const f = await fixture(t),
    a = f.access;
  for (let i = 0; i < 50; i++) {
    f.advance(60001);
    await paired(a, "Aparelho " + i);
  }
  f.advance(60001);
  const invitation = a.issueInvite(),
    pending = a.request(request(), {
      token: invitation.token,
      name: "Excedente",
    });
  a.decision(pending.id, true);
  await assert.rejects(
    a.claim(request({ "x-routine-claim": pending.claim }), pending.id),
    (e) => e.status === 429,
  );
  assert.equal(a.list().devices.length, 50);
  assert.equal(f.writes, 50);
});

test("SSE expiration fires at the exact deadline and clears its timer on close", () => {
  let now = 1000,
    next,
    delay,
    cancelled = false,
    ended = false;
  const clock = {
    Date: { now: () => now },
    setTimeout(fn, ms) {
      next = fn;
      delay = ms;
      return 7;
    },
    clearTimeout(timer) {
      assert.equal(timer, 7);
      cancelled = true;
    },
  };
  const response = new EventEmitter();
  response.end = () => {
    ended = true;
    response.emit("close");
  };
  expireStream(response, new Date(1500).toISOString(), clock);
  assert.equal(delay, 500);
  assert.equal(ended, false);
  now = 1500;
  next();
  assert.equal(ended, true);
  assert.equal(cancelled, true);
});
