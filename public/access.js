/* Pairing gate. Never load records or recovery state before server approval. */
(() => {
  const scripts = [
    "diagnostics",
    "motion",
    "interface",
    "training",
    "sync",
    "backups",
    "diary-tools",
    "insights",
    "experience",
    "mobile-access",
    "app",
    "brand-motion",
  ];
  const screen = document.querySelector("#accessScreen");
  const bootEl = document.querySelector("#bootSplash");
  const bootLine = document.querySelector("#bootLine");
  const bootBar = document.querySelector("#bootBarFill");
  const setBoot = (text, pct) => {
    if (bootLine) bootLine.innerHTML = `&gt; ${text}<span class="boot-cursor">_</span>`;
    if (bootBar && Number.isFinite(pct)) bootBar.style.width = `${pct}%`;
  };
  const hideBoot = () => {
    if (!bootEl || bootEl.hidden) return;
    setBoot("pronto", 100);
    if (document.body.classList.contains("quiet-motion")) {
      bootEl.hidden = true;
      return;
    }
    bootEl.classList.add("boot-leaving");
    setTimeout(() => {
      bootEl.hidden = true;
    }, 180);
  };
  window.RoutineBoot = { step: setBoot, done: hideBoot };
  let status = { authenticated: false, local: false },
    loaded = false,
    loading,
    checking,
    request,
    pollTimer,
    expiryTimer,
    offlineTimer,
    offlineAttempt = 0,
    invite = null,
    invitationError = false,
    polling = false;
  function hasProtectedLocalWork() {
    try {
      for (let i = 0; i < localStorage.length; i++) {
        const key = localStorage.key(i);
        if (
          key === "routine:session" ||
          key === "routine:outbox" ||
          key === "routine:editor" ||
          key?.startsWith("routine:diary:")
        )
          return true;
      }
    } catch {}
    return false;
  }
  function scheduleOfflineRetry() {
    clearTimeout(offlineTimer);
    if (status.authenticated || document.hidden || request) return;
    const delays = [4000, 8000, 15000];
    const wait = delays[Math.min(offlineAttempt, delays.length - 1)];
    offlineAttempt = Math.min(offlineAttempt + 1, delays.length - 1);
    offlineTimer = setTimeout(() => {
      if (!status.authenticated && !document.hidden && !request) check();
    }, wait);
  }
  const fragment = new URLSearchParams(location.hash.slice(1));
  if (fragment.has("pair")) {
    const value = fragment.get("pair");
    // Remove the secret before any request, resource loading or status check.
    try {
      history.replaceState(null, "", location.pathname + location.search);
      if (/^[A-Za-z0-9_-]{43}$/.test(value || "")) invite = value;
      else invitationError = true;
    } catch {
      invitationError = true;
    }
  }
  const fetchOriginal = window.fetch.bind(window);
  const message = (el, text) => {
    el.textContent = text;
  };
  function deadline(value) {
    return typeof value === "number" ? value : Date.parse(value);
  }
  function hideApplication() {
    hideBoot();
    document.body.classList.remove("access-checking");
    document.body.classList.add("access-locked");
    // hidden is also applied in JS so a failed stylesheet cannot reveal records.
    document.querySelector(".shell").hidden = true;
    const modal = document.querySelector("#modal");
    if (modal?.open) modal.close();
    if (modal) modal.hidden = true;
    const toast = document.querySelector("#toast");
    if (toast) toast.hidden = true;
    screen.hidden = false;
  }
  function card(title, description) {
    hideApplication();
    screen.replaceChildren();
    const panel = document.createElement("div");
    panel.className = "card access-card";
    const brandRow = document.createElement("div");
    brandRow.className = "access-brand-row";
    const symbol = document.createElement("img");
    symbol.src = "/brand/routine-symbol.svg";
    symbol.alt = "";
    symbol.className = "access-symbol";
    symbol.width = 34;
    symbol.height = 34;
    const brand = document.createElement("img");
    brand.src = "/brand/routine-wordmark.svg";
    brand.alt = "Routine";
    brand.className = "access-brand";
    brand.width = 148;
    brand.height = 31;
    brandRow.append(symbol, brand);
    const heading = document.createElement("h1");
    heading.textContent = title;
    const text = document.createElement("p");
    text.className = "muted";
    text.textContent = description;
    panel.append(brandRow, heading, text);
    screen.append(panel);
    window.RoutineMotion?.enter(panel);
    return panel;
  }
  function button(panel, label, action, primary = false) {
    const button = document.createElement("button");
    button.type = "button";
    button.className = "btn" + (primary ? " primary" : "");
    button.textContent = label;
    button.onclick = action;
    panel.append(button);
    return button;
  }
  function showGate(reason = "") {
    const panel = card(
      "Seu celular, autorizado por você.",
      reason ||
        "No PC, abra Usar no celular e gere um convite. Digite abaixo o código de 6 dígitos da tela do computador ou escaneie o QR Code.",
    );

    const form = document.createElement("form");
    form.id = "pairCodeForm";
    form.style.display = "grid";
    form.style.gap = "10px";
    form.style.margin = "14px 0";

    const codeLabel = document.createElement("label");
    codeLabel.htmlFor = "pairCodeInput";
    codeLabel.textContent = "Código exibido na tela do PC";

    const codeInput = document.createElement("input");
    codeInput.id = "pairCodeInput";
    codeInput.name = "pairCode";
    codeInput.type = "text";
    codeInput.inputMode = "numeric";
    codeInput.autocomplete = "one-time-code";
    codeInput.maxLength = 7;
    codeInput.placeholder = "000-000";
    codeInput.style.textAlign = "center";
    codeInput.style.fontSize = "1.5rem";
    codeInput.style.letterSpacing = "0.22em";
    codeInput.style.fontWeight = "700";
    codeInput.oninput = () => {
      const digits = codeInput.value.replace(/\D/g, "").slice(0, 6);
      codeInput.value =
        digits.length > 3 ? `${digits.slice(0, 3)}-${digits.slice(3)}` : digits;
    };

    const nameLabel = document.createElement("label");
    nameLabel.htmlFor = "pairCodeName";
    nameLabel.textContent = "Nome deste aparelho";

    const nameInput = document.createElement("input");
    nameInput.id = "pairCodeName";
    nameInput.name = "deviceName";
    nameInput.maxLength = 60;
    nameInput.autocomplete = "off";
    nameInput.placeholder = "Meu celular";

    const submit = document.createElement("button");
    submit.id = "pairCodeSubmit";
    submit.type = "submit";
    submit.className = "btn primary";
    submit.textContent = "Conectar com código →";

    const hint = document.createElement("p");
    hint.id = "pairCodeStatus";
    hint.className = "footnote";
    hint.setAttribute("role", "status");

    form.append(codeLabel, codeInput, nameLabel, nameInput, submit, hint);
    panel.append(form);

    form.onsubmit = async (event) => {
      event.preventDefault();
      const digits = codeInput.value.replace(/\D/g, "");
      if (digits.length !== 6) {
        hint.textContent = "Digite os 6 dígitos exibidos na tela do PC.";
        codeInput.focus();
        return;
      }
      const name = nameInput.value.trim() || "Celular";
      submit.disabled = true;
      hint.textContent = "Conectando ao PC…";
      try {
        const result = await api("/api/access/requests", {
          method: "POST",
          body: JSON.stringify({ pairCode: digits, name }),
        });
        if (
          !result.id ||
          !result.claim ||
          !/^\d{6}$/.test(result.code) ||
          !Number.isFinite(deadline(result.expiresAt))
        )
          throw Error("Solicitação inválida. Gere outro convite no PC.");
        request = result;
        showWaiting();
        poll();
      } catch (error) {
        hint.textContent = error.message;
        submit.disabled = false;
      }
    };

    const retry = button(
      panel,
      "Verificar acesso novamente",
      () => check(true),
      false,
    );
    retry.id = "accessRetry";

    const note = document.createElement("p");
    note.className = "footnote";
    note.textContent =
      "Mantenha o PC ligado e os dois aparelhos na mesma rede Wi-Fi. Rascunhos guardados neste aparelho são preservados.";
    panel.append(note);
  }
  function showInvitation() {
    const panel = card(
      "Conectar este celular.",
      "Dê um nome ao aparelho. Depois, confira o código na tela do PC antes de autorizar.",
    );
    const form = document.createElement("form");
    form.id = "pairForm";
    const label = document.createElement("label");
    label.htmlFor = "pairName";
    label.textContent = "Nome do aparelho";
    const input = document.createElement("input");
    input.id = "pairName";
    input.name = "deviceName";
    input.maxLength = 60;
    input.required = true;
    input.autocomplete = "off";
    input.placeholder = "Meu celular";
    const submit = document.createElement("button");
    submit.id = "pairSubmit";
    submit.className = "btn primary";
    submit.textContent = "Solicitar acesso";
    const hint = document.createElement("p");
    hint.id = "pairStatus";
    hint.className = "footnote";
    hint.setAttribute("role", "status");
    form.append(label, input, submit, hint);
    panel.append(form);
    form.onsubmit = async (event) => {
      event.preventDefault();
      const name = input.value.trim();
      if (!name || !invite) return;
      submit.disabled = true;
      hint.textContent = "Enviando solicitação…";
      try {
        const result = await api("/api/access/requests", {
          method: "POST",
          body: JSON.stringify({ token: invite, name }),
        });
        if (
          !result.id ||
          !result.claim ||
          !/^\d{6}$/.test(result.code) ||
          !Number.isFinite(deadline(result.expiresAt))
        )
          throw Error("Solicitação inválida. Gere outro convite no PC.");
        invite = null;
        request = result;
        showWaiting();
        poll();
      } catch (error) {
        hint.textContent = error.message;
        submit.disabled = false;
      }
    };
    input.focus();
  }
  function showWaiting() {
    const panel = card(
      "Confira o código no PC.",
      "Autorize somente se este mesmo código aparecer na aba Usar no celular do Routine.",
    );
    const code = document.createElement("strong");
    code.id = "pairCode";
    code.className = "pair-code";
    code.textContent = request.code;
    code.setAttribute(
      "aria-label",
      "Código de confirmação: " + request.code.split("").join(" "),
    );
    const text = document.createElement("p");
    text.id = "pairStatus";
    text.setAttribute("role", "status");
    text.textContent = "Aguardando autorização no PC…";
    panel.append(code, text);
  }
  async function api(path, options = {}) {
    const controller = new AbortController();
    const timeout = setTimeout(() => controller.abort(), 6000);
    try {
      const response = await fetchOriginal(path, {
        ...options,
        credentials: "same-origin",
        cache: "no-store",
        headers: { "Content-Type": "application/json", ...options.headers },
        signal: controller.signal,
      });
      const body = await response.json();
      if (!response.ok)
        throw Error(
          body.error || "Não foi possível confirmar o acesso. Tente novamente.",
        );
      return body;
    } finally {
      clearTimeout(timeout);
    }
  }
  async function poll() {
    clearTimeout(pollTimer);
    if (polling) return;
    const current = request;
    if (!current) return;
    if (Date.now() >= deadline(current.expiresAt)) {
      request = null;
      return showGate(
        "A solicitação expirou. Gere outro convite no PC e escaneie o novo QR Code.",
      );
    }
    if (document.hidden) return;
    polling = true;
    try {
      const result = await api(
        "/api/access/requests/" + encodeURIComponent(current.id),
        {
          headers: { "X-Routine-Claim": current.claim },
        },
      );
      if (request !== current) return;
      if (result.status === "approved") {
        request = null;
        return check(true);
      }
      if (["denied", "expired"].includes(result.status)) {
        request = null;
        return showGate(
          result.status === "denied"
            ? "A solicitação não foi autorizada. Gere outro convite no PC se quiser tentar novamente."
            : "O convite expirou. Gere outro QR Code no PC.",
        );
      }
      const label = document.querySelector("#pairStatus");
      if (label) message(label, "Aguardando autorização no PC…");
    } catch {
      if (request !== current) return;
      const label = document.querySelector("#pairStatus");
      if (label)
        message(
          label,
          "Conexão interrompida. Tentando novamente enquanto a solicitação estiver válida…",
        );
    } finally {
      polling = false;
    }
    if (request === current) pollTimer = setTimeout(poll, 1500);
  }
  async function startApp() {
    if (loaded) {
      location.reload();
      return;
    }
    if (loading) return loading;
    loading = (async () => {
      try {
        setBoot("carregando módulos...", 55);
        const nodes = [];
        const promises = scripts.map(
          (name) =>
            new Promise((resolve, reject) => {
              const script = document.createElement("script");
              script.src = "/" + name + ".js";
              script.async = false;
              script.onload = resolve;
              script.onerror = () =>
                reject(
                  Error(
                    "Não foi possível carregar o Routine. Recarregue a página.",
                  ),
                );
              nodes.push(script);
            }),
        );
        document.body.append(...nodes);
        await Promise.all(promises);
        loaded = true;
        if (!status.authenticated) return;
        document.body.classList.remove("access-checking", "access-locked");
        document.querySelector(".shell").hidden = false;
        document.querySelector("#modal").hidden = false;
        screen.hidden = true;
        setBoot("sincronizando registros...", 85);
      } catch (error) {
        hideBoot();
        const panel = card("Recarregar o Routine.", error.message);
        button(panel, "Recarregar", () => location.reload(), true);
      }
    })();
    return loading;
  }
  function lost() {
    if (!status.authenticated) return;
    status = { authenticated: false, local: false };
    clearTimeout(expiryTimer);
    try {
      window.RoutineAccess.onLost?.();
    } finally {
      showGate(
        "O acesso deste aparelho expirou ou foi revogado. Seus registros locais foram preservados; autorize novamente pelo PC.",
      );
    }
  }
  async function check(explicit = false) {
    if (
      status.authenticated &&
      !status.local &&
      Number.isFinite(deadline(status.expiresAt)) &&
      Date.now() >= deadline(status.expiresAt)
    ) {
      lost();
      return null;
    }
    if (checking) return checking;
    checking = (async () => {
      try {
        const next = await api("/api/access/status");
        clearTimeout(offlineTimer);
        offlineAttempt = 0;
        const wasAuthenticated = status.authenticated;
        status = next;
        if (next.authenticated) {
          invite = null;
          clearTimeout(expiryTimer);
          const end = deadline(next.expiresAt);
          if (!next.local && Number.isFinite(end))
            expiryTimer = setTimeout(
              () => {
                if (Date.now() >= end) lost();
                else check();
              },
              Math.min(2147483647, Math.max(0, end - Date.now())),
            );
          if (!wasAuthenticated) await startApp();
        } else {
          if (wasAuthenticated) {
            status = { authenticated: true, local: false };
            lost();
          } else if (invite) showInvitation();
          else
            showGate(
              invitationError
                ? "O convite é inválido. Gere outro QR Code no PC."
                : "",
            );
        }
        return next;
      } catch {
        if (!status.authenticated) {
          const protectedNote = hasProtectedLocalWork()
            ? " Seus registros locais e treino em andamento estão protegidos neste aparelho e voltarão automaticamente assim que o PC reconectar."
            : " Seus rascunhos não foram apagados. Reconectando automaticamente assim que o PC voltar…";
          showGate(
            "Não foi possível alcançar o PC. Confira se o Routine está aberto e os aparelhos estão na mesma rede." +
              protectedNote,
          );
          scheduleOfflineRetry();
        }
        return null;
      } finally {
        checking = null;
      }
    })();
    return checking;
  }
  window.RoutineAccess = {
    get status() {
      return { ...status };
    },
    get local() {
      return status.local === true;
    },
    get locked() {
      return !status.authenticated;
    },
    check,
    lost,
    async logout() {
      await api("/api/access/logout", { method: "POST" });
      lost();
    },
  };
  window.fetch = async (...args) => {
    const response = await fetchOriginal(...args);
    const input = args[0];
    const url = new URL(
      typeof input === "string"
        ? input
        : input instanceof URL
          ? input.href
          : input.url,
      location.href,
    );
    if (
      url.origin === location.origin &&
      url.pathname.toLowerCase().startsWith("/api/") &&
      response.status === 401
    )
      lost();
    return response;
  };
  document.addEventListener("visibilitychange", () => {
    if (document.hidden) {
      clearTimeout(pollTimer);
      clearTimeout(offlineTimer);
      return;
    }
    offlineAttempt = 0;
    if (request) poll();
    else check();
  });
  window.addEventListener("online", () => {
    if (!status.authenticated && !request) {
      offlineAttempt = 0;
      check();
    }
  });
  window.addEventListener("pageshow", (event) => {
    if (event.persisted) check();
  });
  window.addEventListener("pagehide", () => {
    clearTimeout(pollTimer);
    clearTimeout(expiryTimer);
    clearTimeout(offlineTimer);
  });
  hideApplication();
  if (bootEl) {
    bootEl.hidden = false;
    bootEl.classList.remove("boot-leaving");
    setBoot("verificando sessão...", 25);
  }
  check();
})();
