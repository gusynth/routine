const crypto = require("node:crypto");
const fs = require("node:fs/promises");
const path = require("node:path");
const INVITE_MS = 5 * 60 * 1000;
const SESSION_MS = 30 * 24 * 60 * 60 * 1000;
const COOKIE = "routine_session";
const TOKEN = /^[A-Za-z0-9_-]{43}$/;
const ID = /^[A-Za-z0-9_-]{22}$/;
function fault(status, code, message) {
  return Object.assign(new Error(message), { status, code });
}
function localAdmin(req) {
  if (
    !["127.0.0.1", "::1", "::ffff:127.0.0.1"].includes(req.socket.remoteAddress)
  )
    return false;
  try {
    const host = new URL("http://" + req.get("host")).hostname;
    return ["localhost", "127.0.0.1", "[::1]"].includes(host);
  } catch {
    return false;
  }
}
function digest(value) {
  return crypto.createHash("sha256").update(value).digest("hex");
}
function matches(value, expected) {
  return (
    typeof value === "string" &&
    TOKEN.test(value) &&
    crypto.timingSafeEqual(
      Buffer.from(digest(value), "hex"),
      Buffer.from(expected, "hex"),
    )
  );
}
function sessionCookie(req) {
  const found = (req.get("cookie") || "")
    .split(";")
    .map((v) => v.trim())
    .filter((v) => v.startsWith(COOKIE + "="));
  return found.length === 1 ? found[0].slice(COOKIE.length + 1) : "";
}
function cookie(req, token, clear = false) {
  return `${COOKIE}=${clear ? "" : token}; Path=/; HttpOnly; SameSite=Strict; Max-Age=${clear ? 0 : SESSION_MS / 1000}${req.socket.encrypted ? "; Secure" : ""}`;
}
function expireStream(response, expiresAt, clock = globalThis) {
  let timer;
  const deadline = Date.parse(expiresAt);
  function arm() {
    const remaining = deadline - clock.Date.now();
    if (!(remaining > 0)) return response.end();
    timer = clock.setTimeout(arm, Math.min(remaining, 2147483647));
    timer.unref?.();
  }
  response.once("close", () => clock.clearTimeout(timer));
  arm();
}
function createAccess(filename, { now = Date.now, io = fs } = {}) {
  let sessions = new Map(),
    invite = null,
    writes = Promise.resolve();
  const pending = new Map(),
    seen = new Map(),
    limits = new Map(),
    listeners = new Set();
  const random = (size) => crypto.randomBytes(size).toString("base64url");
  function view(session) {
    return {
      id: session.id,
      name: session.name,
      createdAt: new Date(session.createdAt).toISOString(),
      expiresAt: new Date(session.expiresAt).toISOString(),
      ...(seen.has(session.id)
        ? { lastSeen: new Date(seen.get(session.id)).toISOString() }
        : {}),
    };
  }
  async function load() {
    let data;
    try {
      data = JSON.parse(await io.readFile(filename, "utf8"));
    } catch (e) {
      if (e.code === "ENOENT") {
        sessions = new Map();
        pending.clear();
        invite = null;
        return;
      }
      throw fault(
        500,
        "R-AUTH-006",
        "Não foi possível ler os aparelhos autorizados. O arquivo foi preservado.",
      );
    }
    if (
      data?.version !== 1 ||
      !Array.isArray(data.devices) ||
      data.devices.length > 50 ||
      data.devices.some(
        (s) =>
          !ID.test(s?.id || "") ||
          typeof s.name !== "string" ||
          !s.name.trim() ||
          s.name.length > 60 ||
          /[\x00-\x1f\x7f]/.test(s.name) ||
          !/^[a-f0-9]{64}$/.test(s.hash || "") ||
          !Number.isSafeInteger(s.createdAt) ||
          !Number.isSafeInteger(s.expiresAt) ||
          s.expiresAt <= s.createdAt ||
          s.expiresAt - s.createdAt > SESSION_MS,
      ) ||
      new Set(data.devices.map((s) => s.id)).size !== data.devices.length
    )
      throw fault(
        500,
        "R-AUTH-006",
        "O cadastro de aparelhos está inválido. O arquivo foi preservado.",
      );
    sessions = new Map(
      data.devices.map((s) => [
        s.id,
        {
          id: s.id,
          name: s.name,
          hash: s.hash,
          createdAt: s.createdAt,
          expiresAt: s.expiresAt,
        },
      ]),
    );
    pending.clear();
    seen.clear();
    invite = null;
  }
  function transact(change) {
    const task = writes.then(async () => {
      const next = new Map(
        [...sessions].filter(([, s]) => s.expiresAt > now()),
      );
      const result = change(next);
      await io.mkdir(path.dirname(filename), { recursive: true });
      try {
        await io.writeFile(
          filename + ".tmp",
          JSON.stringify({ version: 1, devices: [...next.values()] }),
          { encoding: "utf8", mode: 0o600 },
        );
        await io.rename(filename + ".tmp", filename);
      } catch {
        throw fault(
          500,
          "R-AUTH-006",
          "Não foi possível salvar a autorização. Tente novamente no PC.",
        );
      }
      sessions = next;
      return result;
    });
    writes = task.catch(() => {});
    return task;
  }
  function rate(req, action, maximum) {
    const time = now();
    for (const [key, item] of limits)
      if (item.reset <= time) limits.delete(key);
    const key = `${action}:${req.socket.remoteAddress}`;
    let item = limits.get(key);
    if (!item) {
      if (limits.size >= 1000)
        throw fault(429, "R-AUTH-004", "Muitas tentativas. Aguarde um minuto.");
      item = { count: 0, reset: time + 60000 };
      limits.set(key, item);
    }
    if (++item.count > maximum)
      throw fault(429, "R-AUTH-004", "Muitas tentativas. Aguarde um minuto.");
  }
  function findSession(req) {
    const token = sessionCookie(req);
    if (!TOKEN.test(token)) return null;
    for (const session of sessions.values())
      if (session.expiresAt > now() && matches(token, session.hash))
        return session;
    return null;
  }
  function authenticate(req) {
    if (localAdmin(req)) return { authenticated: true, local: true };
    const session = findSession(req);
    if (!session) return { authenticated: false, local: false };
    seen.set(session.id, now());
    return {
      authenticated: true,
      local: false,
      deviceId: session.id,
      name: session.name,
      expiresAt: new Date(session.expiresAt).toISOString(),
    };
  }
  function cleanPending() {
    for (const [id, p] of pending) {
      if (p.expiresAt <= now()) delete p.delivery;
      if (p.expiresAt + 60000 < now()) pending.delete(id);
    }
  }
  function issueInvite() {
    invite = {
      id: random(16),
      token: random(32),
      pairCode: String(crypto.randomInt(1000000)).padStart(6, "0"),
      expiresAt: now() + INVITE_MS,
      used: false,
    };
    return {
      id: invite.id,
      token: invite.token,
      pairCode: invite.pairCode,
      expiresAt: new Date(invite.expiresAt).toISOString(),
    };
  }
  function matchesPairCode(value, expected) {
    if (typeof value !== "string" || typeof expected !== "string") return false;
    const digits = value.replace(/\D/g, "");
    if (!/^\d{6}$/.test(digits) || !/^\d{6}$/.test(expected)) return false;
    return crypto.timingSafeEqual(
      Buffer.from(digits, "utf8"),
      Buffer.from(expected, "utf8"),
    );
  }
  function inviteToken(id) {
    return invite &&
      invite.id === id &&
      !invite.used &&
      invite.expiresAt > now()
      ? invite.token
      : null;
  }
  function request(req, body) {
    rate(req, "request", 10);
    cleanPending();
    const token = body?.token,
      pairCode = body?.pairCode,
      name =
        typeof body?.name === "string" ? body.name.trim().normalize("NFC") : "";
    if (
      typeof name !== "string" ||
      !name.trim() ||
      name.length > 60 ||
      /[\x00-\x1f\x7f]/.test(name)
    )
      throw fault(
        400,
        "R-AUTH-002",
        "Informe um nome de até 60 caracteres para este aparelho.",
      );
    const validSecret =
      invite &&
      !invite.used &&
      invite.expiresAt > now() &&
      (matches(token, digest(invite.token)) ||
        matchesPairCode(pairCode, invite.pairCode));
    if (!validSecret)
      throw fault(
        400,
        "R-AUTH-002",
        "O convite expirou, o código está incorreto ou já foi usado. Gere outro convite no PC.",
      );
    if (pending.size >= 20)
      throw fault(
        429,
        "R-AUTH-004",
        "Há muitos pedidos pendentes. Confira os pedidos no PC.",
      );
    const claim = random(32),
      item = {
        id: random(16),
        claimHash: digest(claim),
        name,
        code: String(crypto.randomInt(1000000)).padStart(6, "0"),
        expiresAt: now() + INVITE_MS,
        status: "pending",
      };
    invite.used = true;
    pending.set(item.id, item);
    return {
      id: item.id,
      claim,
      code: item.code,
      expiresAt: new Date(item.expiresAt).toISOString(),
    };
  }
  async function claim(req, id) {
    rate(req, "poll", 180);
    const item = pending.get(id);
    if (!item || !matches(req.get("X-Routine-Claim"), item.claimHash))
      throw fault(
        404,
        "R-AUTH-002",
        "Pedido não encontrado. Gere outro convite no PC.",
      );
    if (item.expiresAt <= now()) {
      delete item.delivery;
      return { status: "expired" };
    }
    if (item.status === "claimed") {
      if (
        !item.delivery ||
        !sessions.has(item.delivery.deviceId) ||
        !sessions.get(item.delivery.deviceId) ||
        sessions.get(item.delivery.deviceId).expiresAt <= now()
      )
        return { status: "denied" };
      return {
        status: "approved",
        cookie: cookie(req, item.delivery.token),
        deviceId: item.delivery.deviceId,
      };
    }
    if (item.status === "claiming") return { status: "pending" };
    if (item.status !== "approved") return { status: item.status };
    // Serialize concurrent polls too: only one may create a durable session.
    item.status = "claiming";
    let result;
    try {
      result = await transact((next) => {
        if (item.expiresAt <= now())
          throw fault(
            400,
            "R-AUTH-002",
            "O pedido expirou. Gere outro QR Code no PC.",
          );
        if (next.size >= 50)
          throw fault(
            429,
            "R-AUTH-004",
            "Limite de aparelhos atingido. Remova um aparelho no PC.",
          );
        const token = random(32),
          session = {
            id: random(16),
            name: item.name,
            hash: digest(token),
            createdAt: now(),
            expiresAt: now() + SESSION_MS,
          };
        next.set(session.id, session);
        return { token, session };
      });
    } catch (error) {
      item.status = "approved";
      throw error;
    }
    item.status = "claimed";
    // The short-lived claim can recover a lost Set-Cookie response. The raw
    // bearer exists only in this bounded RAM entry, never in the registry.
    item.delivery = { token: result.token, deviceId: result.session.id };
    return {
      status: "approved",
      cookie: cookie(req, result.token),
      deviceId: result.session.id,
    };
  }
  function list() {
    cleanPending();
    return {
      pending: [...pending.values()]
        .filter(
          (p) =>
            ["pending", "approved"].includes(p.status) && p.expiresAt > now(),
        )
        .map((p) => ({
          id: p.id,
          name: p.name,
          code: p.code,
          status: p.status,
          expiresAt: new Date(p.expiresAt).toISOString(),
        })),
      devices: [...sessions.values()]
        .filter((s) => s.expiresAt > now())
        .map(view),
    };
  }
  function decision(id, approve) {
    const item = pending.get(id);
    if (typeof approve !== "boolean")
      throw fault(400, "R-AUTH-002", "Confirmação inválida.");
    if (
      !item ||
      item.expiresAt <= now() ||
      !(approve
        ? item.status === "pending"
        : ["pending", "approved"].includes(item.status))
    )
      throw fault(404, "R-AUTH-002", "Pedido expirado ou já decidido.");
    item.status = approve ? "approved" : "denied";
    return { ok: true };
  }
  async function revoke(id) {
    if (!sessions.has(id))
      throw fault(404, "R-AUTH-002", "Aparelho não encontrado.");
    await transact((next) => next.delete(id));
    seen.delete(id);
    for (const item of pending.values())
      if (item.delivery?.deviceId === id) {
        item.status = "denied";
        delete item.delivery;
      }
    for (const notify of listeners) notify(id);
    return { ok: true };
  }
  async function logout(req) {
    const session = findSession(req);
    if (session) await revoke(session.id);
    return cookie(req, "", true);
  }
  return {
    load,
    authenticate,
    localAdmin,
    issueInvite,
    inviteToken,
    request,
    claim,
    list,
    decision,
    revoke,
    logout,
    sessionActive(id) {
      return sessions.has(id) && sessions.get(id).expiresAt > now();
    },
    onRevoke(fn) {
      listeners.add(fn);
      return () => listeners.delete(fn);
    },
  };
}
module.exports = {
  createAccess,
  localAdmin,
  expireStream,
  INVITE_MS,
  SESSION_MS,
  COOKIE,
};
