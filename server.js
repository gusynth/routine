const express = require("express");
const fs = require("node:fs/promises");
const path = require("node:path");
const { isDeepStrictEqual } = require("node:util");
const { validateState } = require("./lib/state");
const { mobileUrl, mobileQr, mobileNetworks } = require("./lib/mobile");
const { createBackups, validateBackup, summary } = require("./lib/backups");
const app = express();
app.disable("x-powered-by");
app.use((req, res, next) => {
  res.set("X-Content-Type-Options", "nosniff");
  res.set("Referrer-Policy", "same-origin");
  next();
});
app.use(
  require("./lib/network-guard").networkGuard(
    process.env.ROUTINE_ALLOWED_HOSTS,
  ),
);
const projectId = require("node:crypto")
  .createHash("sha256")
  .update(path.resolve(__dirname).toLowerCase())
  .digest("hex");
const file = require("./lib/paths").resolvePaths(__dirname).database;
const controlFile = path.join(
  path.dirname(file),
  ".runtime",
  "server-control.json",
);
const access = require("./lib/access").createAccess(
  path.join(path.dirname(controlFile), "access.json"),
);
const backups = createBackups(file);
const devices = new Map(),
  restorePreviews = new Map();
function pendingDevices(exclude) {
  const now = Date.now();
  for (const [id, device] of devices)
    if (now - device.seen > 45000) devices.delete(id);
  return [...devices.entries()]
    .filter(([id, d]) => id !== exclude && d.pending)
    .map(([, d]) => d.description);
}
function authorizedLocal(req) {
  return (
    ["127.0.0.1", "::1", "::ffff:127.0.0.1"].includes(
      req.socket.remoteAddress,
    ) && req.get("X-Routine-Token") === shutdownToken
  );
}
function enqueue(task, res) {
  queue = queue
    .then(() => {
      if (
        res.req?.access?.deviceId &&
        !access.sessionActive(res.req.access.deviceId)
      )
        return res.status(401).json({
          error: "O acesso deste aparelho expirou ou foi removido.",
          code: "R-AUTH-001",
        });
      return task();
    })
    .catch((error) => {
      console.error(error);
      if (!res.headersSent)
        res.status(500).json({
          error:
            "Não foi possível salvar no disco. Nenhuma restauração foi concluída.",
          code: "R-DISK-001",
        });
    });
}
async function writeState(next) {
  const payload = { state: next, revision: revision + 1 };
  await backups.write(state ? { state, revision } : payload, "auto");
  await fs.writeFile(file + ".tmp", JSON.stringify(payload, null, 2), "utf8");
  await fs.rename(file + ".tmp", file);
  state = next;
  revision = payload.revision;
  for (const client of clients) client.write(`data: ${revision}\n\n`);
  return payload;
}
function broadcastAccess() {
  for (const client of clients)
    if (!client.accessDeviceId) client.write("event: access\ndata: 1\n\n");
}
const shutdownToken = require("node:crypto").randomBytes(32).toString("hex");
let activeServer,
  closing = false;
let state = null,
  revision = 0;
const clients = new Set();
let queue = Promise.resolve();
// Stable error codes on every JSON API failure, without recording request bodies.
app.use("/api", (req, res, next) => {
  const json = res.json.bind(res);
  res.json = (payload) => {
    if (payload?.error && !payload.code)
      payload = { ...payload, code: `R-HTTP-${res.statusCode}` };
    return json(payload);
  };
  next();
});
app.use(express.json({ limit: "2mb" }));
app.use("/api", (req, res, next) => {
  res.set("Cache-Control", "no-store");
  next();
});
const accessRoute = (handler) => (req, res, next) =>
  Promise.resolve()
    .then(() => handler(req, res))
    .catch((error) => {
      if (error.status === 429) res.set("Retry-After", "60");
      res.status(error.status || 500).json({
        error: error.status
          ? error.message
          : "Não foi possível verificar o acesso. Tente novamente.",
        code: error.code || "R-AUTH-006",
      });
    });
const localOnly = (req, res, next) =>
  access.localAdmin(req)
    ? next()
    : res.status(403).json({
        error:
          "Gerencie os aparelhos no Routine aberto neste PC por localhost.",
        code: "R-AUTH-003",
      });
app.get("/api/access/status", (req, res) => res.json(access.authenticate(req)));
app.post(
  "/api/access/requests",
  accessRoute((req, res) => {
    const created = access.request(req, req.body);
    broadcastAccess();
    res.status(201).json(created);
  }),
);
app.get(
  "/api/access/requests/:id",
  accessRoute(async (req, res) => {
    const result = await access.claim(req, req.params.id);
    if (result.cookie) res.set("Set-Cookie", result.cookie);
    res.json({
      status: result.status,
      ...(result.deviceId ? { deviceId: result.deviceId } : {}),
    });
  }),
);
app.use("/api", (req, res, next) => {
  // Health is public, but only loopback receives controller identification.
  if (req.path === "/health") return next();
  req.access = access.authenticate(req);
  if (!req.access.authenticated)
    return res.status(401).json({
      error: "Autorize este aparelho pelo QR Code no PC.",
      code: "R-AUTH-001",
    });
  next();
});
app.post(
  "/api/access/invites",
  localOnly,
  accessRoute((req, res) => res.status(201).json(access.issueInvite())),
);
app.get("/api/access/devices", localOnly, (req, res) =>
  res.json(access.list()),
);
app.post(
  "/api/access/requests/:id/decision",
  localOnly,
  accessRoute((req, res) => {
    const out = access.decision(req.params.id, req.body?.approve);
    broadcastAccess();
    res.json(out);
  }),
);
app.delete(
  "/api/access/devices/:id",
  localOnly,
  accessRoute(async (req, res) => {
    const out = await access.revoke(req.params.id);
    broadcastAccess();
    res.json(out);
  }),
);
app.post(
  "/api/access/logout",
  accessRoute(async (req, res) => {
    res.set("Set-Cookie", await access.logout(req));
    broadcastAccess();
    res.json({ ok: true });
  }),
);
app.get("/api/state", (req, res) => res.json({ state, revision }));
app.get("/api/mobile", localOnly, (req, res) =>
  res.json({
    active: true,
    port: req.socket.localPort,
    networks: mobileNetworks(undefined, req.socket.localPort),
  }),
);
app.get("/api/mobile/qr", localOnly, async (req, res, next) => {
  if (!mobileUrl(req.query.ip))
    return res.status(400).json({ error: "Endereço de rede inválido" });
  try {
    const token = access.inviteToken(req.query.invite);
    if (!token)
      return res.status(400).json({
        error: "Convite expirado. Gere outro QR Code no PC.",
        code: "R-AUTH-002",
      });
    res
      .type("png")
      .send(await mobileQr(req.query.ip, req.socket.localPort, token));
  } catch (error) {
    next(error);
  }
});
app.get("/api/health", (req, res) =>
  res.json(
    access.localAdmin(req)
      ? {
          app: "routine",
          projectId,
          pid: process.pid,
          version: require("./package.json").version,
        }
      : { app: "routine", version: require("./package.json").version },
  ),
);
app.post("/api/presence", (req, res) => {
  const { id, pending, description } = req.body || {};
  if (
    typeof id !== "string" ||
    !/^[a-zA-Z0-9_-]{1,100}$/.test(id) ||
    typeof pending !== "boolean"
  )
    return res.status(400).json({ error: "Presença inválida" });
  pendingDevices();
  const presenceId = req.access.deviceId || id;
  if (devices.size >= 200 && !devices.has(presenceId))
    return res.status(429).json({ error: "Muitos dispositivos" });
  devices.set(presenceId, {
    seen: Date.now(),
    pending,
    description: [
      "treino em andamento",
      "registros aguardando sincronização",
    ].includes(description)
      ? description
      : "preenchimento local",
  });
  res.json({ ok: true });
});
app.get("/api/shutdown-check", (req, res) => {
  if (!authorizedLocal(req))
    return res.status(403).json({ error: "Não autorizado" });
  const pending = pendingDevices();
  res.json({ pending: pending.length, descriptions: [...new Set(pending)] });
});
app.get("/api/backups", async (req, res, next) => {
  try {
    res.json({ backups: await backups.list() });
  } catch (e) {
    next(e);
  }
});
app.post("/api/backups", (req, res) => {
  if (closing)
    return res.status(503).json({ error: "Routine está encerrando" });
  enqueue(async () => {
    if (!state)
      return res.status(400).json({
        error: "Salve seu primeiro registro antes de criar um backup.",
      });
    const id = await backups.write({ state, revision }, "manual");
    res.json({ id });
  }, res);
});
app.get("/api/backups/export", (req, res) => {
  if (!state) return res.status(400).json({ error: "Nenhum registro salvo" });
  res
    .attachment(`routine-backup-${new Date().toISOString().slice(0, 10)}.json`)
    .json({
      format: "routine-backup-v1",
      createdAt: new Date().toISOString(),
      state,
      revision,
    });
});
app.post("/api/backups/preview", async (req, res) => {
  try {
    const payload = validateBackup(
      req.body?.backupId
        ? await backups.read(req.body.backupId)
        : req.body?.backup,
    );
    for (const [token, preview] of restorePreviews)
      if (Date.now() - preview.created > 600000) restorePreviews.delete(token);
    if (restorePreviews.size >= 10)
      return res.status(429).json({
        error: "Feche as prévias antigas e tente novamente em alguns minutos.",
      });
    const token = require("node:crypto").randomBytes(24).toString("hex"),
      deviceId = req.access.deviceId || req.body?.deviceId;
    restorePreviews.set(token, {
      payload,
      revision,
      created: Date.now(),
      deviceId,
    });
    res.json({
      token,
      revision,
      current: summary(state),
      backup: summary(payload.state),
      pendingDevices: pendingDevices(deviceId).length,
    });
  } catch {
    res.status(400).json({
      error: "Backup inválido ou indisponível. Nenhum dado foi alterado.",
    });
  }
});
app.post("/api/backups/restore", (req, res) => {
  if (closing)
    return res.status(503).json({ error: "Routine está encerrando" });
  enqueue(async () => {
    const preview = restorePreviews.get(req.body?.token);
    if (!preview || Date.now() - preview.created > 600000)
      return res
        .status(400)
        .json({ error: "Prévia expirada. Confira o backup novamente." });
    if (req.body.revision !== revision || preview.revision !== revision)
      return res.status(409).json({
        error: "O banco mudou. Reabra a prévia antes de restaurar.",
        state,
        revision,
      });
    if (pendingDevices(preview.deviceId).length)
      return res.status(409).json({
        error:
          "Há outro aparelho com alterações pendentes. Termine esse uso antes de restaurar.",
      });
    if (state) await backups.write({ state, revision }, "restore");
    const result = await writeState(preview.payload.state);
    restorePreviews.delete(req.body.token);
    res.json(result);
  }, res);
});
function beginShutdown() {
  if (closing) return false;
  closing = true;
  for (const client of clients) {
    try {
      client.write("event: shutdown\ndata: closing\n\n");
    } catch {}
  }
  // Finish accepted disk writes before disconnecting devices and releasing the port.
  queue.finally(() => {
    for (const client of clients) {
      try {
        client.end();
      } catch {}
    }
    activeServer?.close();
    activeServer?.closeAllConnections?.();
  });
  return true;
}
app.post("/api/shutdown", (req, res) => {
  if (!authorizedLocal(req))
    return res.status(403).json({ error: "Não autorizado" });
  if (closing) return res.status(409).json({ error: "Encerrando" });
  res.json({ closing: true });
  beginShutdown();
});
app.get("/api/events", (req, res) => {
  res.set({
    "Content-Type": "text/event-stream",
    "Cache-Control": "no-cache",
    Connection: "keep-alive",
  });
  res.flushHeaders();
  res.write(`data: ${revision}\n\n`);
  clients.add(res);
  res.accessDeviceId = req.access.deviceId;
  if (res.accessDeviceId)
    require("./lib/access").expireStream(res, req.access.expiresAt);
  const heartbeat = setInterval(() => {
    if (res.accessDeviceId && !access.sessionActive(res.accessDeviceId))
      return res.end();
    res.write(": heartbeat\n\n");
  }, 20000);
  req.on("close", () => {
    clearInterval(heartbeat);
    clients.delete(res);
  });
});
access.onRevoke((id) => {
  devices.delete(id);
  for (const client of clients) if (client.accessDeviceId === id) client.end();
});
app.post("/api/state", (req, res) => {
  if (closing)
    return res.status(503).json({
      error: "Routine está encerrando. Reabra pelo atalho do aplicativo.",
    });
  const task = async () => {
    if (!req.body || !Number.isInteger(req.body.revision))
      return res.status(400).json({ error: "Revisão inválida" });
    if (req.body.revision !== revision)
      return res.status(409).json({
        error:
          "Os dados mudaram em outro dispositivo. Recarregue e tente novamente.",
        state,
        revision,
      });
    const next = req.body.state;
    if (!validateState(next))
      return res.status(400).json({ error: "Estado inválido" });
    // An acknowledged duplicate is already durable. Keep the revision and avoid
    // rewriting the full database, touching backups or notifying other clients.
    // Revision validation stays first so stale clients still see a conflict.
    if (isDeepStrictEqual(next, state)) return res.json({ state, revision });
    const payload = await writeState(next);
    res.json(payload);
  };
  enqueue(task, res);
});

const isValidDayKey = (v) =>
  typeof v === "string" &&
  /^\d{4}-\d{2}-\d{2}$/.test(v) &&
  new Date(v + "T12:00:00Z").toISOString().slice(0, 10) === v;

function ensureHydration(next) {
  const cur = next.hydration || {};
  return {
    goalMl: Number.isInteger(cur.goalMl) ? cur.goalMl : 3000,
    presetMl: Number.isInteger(cur.presetMl) ? cur.presetMl : 1000,
    presetName:
      typeof cur.presetName === "string" && cur.presetName.trim()
        ? cur.presetName.trim().slice(0, 40)
        : "garrafa 1L",
    days: cur.days && typeof cur.days === "object" ? { ...cur.days } : {},
  };
}

app.post("/api/hydration", (req, res) => {
  if (closing)
    return res.status(503).json({
      error: "Routine está encerrando. Reabra pelo atalho do aplicativo.",
    });
  enqueue(async () => {
    if (!state)
      return res
        .status(400)
        .json({ error: "Inicialize o banco antes de registrar hidratação." });
    const body = req.body || {};
    const action = body.action;
    if (!["add", "undo", "config"].includes(action))
      return res.status(400).json({ error: "Ação de hidratação inválida." });

    const next = JSON.parse(JSON.stringify(state));
    const hyd = ensureHydration(next);
    const today = new Date().toISOString().slice(0, 10);
    const date = body.date === undefined ? today : body.date;
    if (action !== "config" && !isValidDayKey(date))
      return res.status(400).json({ error: "Data inválida." });

    if (action === "config") {
      const goalMl = Number(body.goalMl);
      const presetMl = Number(body.presetMl);
      if (
        !Number.isInteger(goalMl) ||
        goalMl < 250 ||
        goalMl > 15000 ||
        !Number.isInteger(presetMl) ||
        presetMl < 50 ||
        presetMl > 5000
      )
        return res
          .status(400)
          .json({ error: "Meta ou recipiente fora do limite permitido." });
      hyd.goalMl = goalMl;
      hyd.presetMl = presetMl;
      if (typeof body.presetName === "string") {
        const clean = body.presetName.trim().slice(0, 40);
        if (clean) hyd.presetName = clean;
      }
    } else if (action === "add") {
      const ml = Number(body.ml);
      if (!Number.isInteger(ml) || ml < 1 || ml > 5000)
        return res
          .status(400)
          .json({ error: "Quantidade de água inválida (1 a 5000 ml)." });
      const prevDay = hyd.days[date] || { totalMl: 0, entries: [] };
      const entries = Array.isArray(prevDay.entries)
        ? prevDay.entries.slice(-199)
        : [];
      const id =
        "h_" +
        Date.now().toString(36) +
        "_" +
        require("node:crypto").randomBytes(3).toString("hex");
      entries.push({ id, ml, at: Date.now() });
      const totalMl = Math.min(50000, Math.max(0, (prevDay.totalMl || 0) + ml));
      hyd.days[date] = { totalMl, entries };
    } else if (action === "undo") {
      const prevDay = hyd.days[date];
      if (!prevDay || (prevDay.totalMl <= 0 && !prevDay.entries?.length))
        return res.json({
          state,
          revision,
          hydration: hyd,
          day: { totalMl: 0, entries: [] },
        });
      const entries = Array.isArray(prevDay.entries) ? [...prevDay.entries] : [];
      const removed = entries.pop();
      const delta = removed ? removed.ml : hyd.presetMl;
      const totalMl = Math.max(0, (prevDay.totalMl || 0) - delta);
      hyd.days[date] = { totalMl, entries };
    }

    next.hydration = hyd;
    if (!validateState(next))
      return res.status(400).json({ error: "Estado de hidratação inválido." });
    const payload = await writeState(next);
    res.json({
      ...payload,
      hydration: payload.state.hydration,
      day: isValidDayKey(date) ? payload.state.hydration.days[date] || { totalMl: 0, entries: [] } : undefined,
    });
  }, res);
});

app.use(
  require("./lib/static-assets").compressedAssets(
    path.join(__dirname, "public"),
  ),
);
app.use(
  express.static(path.join(__dirname, "public"), {
    setHeaders(res, filePath) {
      if (/\.(woff2|png|ico)$/i.test(filePath)) {
        res.set("Cache-Control", "public, max-age=604800, immutable");
      } else if (/\.webmanifest$/i.test(filePath)) {
        res.type("application/manifest+json");
        res.set("Cache-Control", "public, max-age=60, stale-while-revalidate=86400");
      } else if (/\.(js|css|svg)$/i.test(filePath)) {
        res.vary("Accept-Encoding");
        res.set("Cache-Control", "public, max-age=60, stale-while-revalidate=86400");
      }
    },
  }),
);
app.get("/favicon.ico", (req, res) =>
  res.sendFile(path.join(__dirname, "assets", "routine.ico")),
);
app.use((err, req, res, next) =>
  res.status(err.status || 500).json({ error: err.message }),
);
async function start() {
  await access.load();
  try {
    const data = JSON.parse(await fs.readFile(file, "utf8"));
    if (
      !Number.isInteger(data.revision) ||
      data.revision < 0 ||
      !validateState(data.state)
    )
      throw new Error(
        "O banco de dados é inválido. Restaure um backup; o arquivo não foi alterado.",
      );
    state = data.state;
    revision = data.revision;
  } catch (err) {
    if (err.code !== "ENOENT") throw err;
  }
  return new Promise((resolve, reject) => {
    const server = app.listen(process.env.PORT || 3000, "0.0.0.0", async () => {
      activeServer = server;
      closing = false;
      try {
        await fs.mkdir(path.dirname(controlFile), { recursive: true });
        await fs.writeFile(
          controlFile,
          JSON.stringify({
            projectId,
            pid: process.pid,
            token: shutdownToken,
            port: server.address().port,
          }),
          "utf8",
        );
      } catch (err) {
        server.close();
        reject(err);
        return;
      }
      console.log("Routine → http://localhost:" + server.address().port);
      resolve(server);
    });
    server.on("error", reject);
  });
}
if (require.main === module) {
  for (const sig of ["SIGINT", "SIGTERM"]) {
    process.on(sig, () => {
      if (!activeServer) process.exit(0);
      beginShutdown();
      setTimeout(() => process.exit(0), 2500).unref();
    });
  }
  start().catch(async (err) => {
    if (err.code === "EADDRINUSE") {
      try {
        const response = await fetch(
          "http://127.0.0.1:" + (process.env.PORT || 3000) + "/api/health",
          { signal: AbortSignal.timeout(1500) },
        );
        const health = await response.json();
        if (health.app === "routine" && health.projectId === projectId) {
          console.log(
            "Routine já está aberto → http://localhost:" +
              (process.env.PORT || 3000),
          );
          return;
        }
      } catch {}
      console.error(
        "A porta " +
          (process.env.PORT || 3000) +
          " já está ocupada. Abra o Routine pelo atalho do aplicativo para verificar o servidor existente.",
      );
    } else console.error(err);
    process.exitCode = 1;
  });
}
module.exports = { app, start };
