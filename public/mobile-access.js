let mobileRequest;
let mobileInvite = null;
let mobilePoll;
let mobileDevicesRequest;
function mobileIsLocal() {
  return window.RoutineAccess
    ? window.RoutineAccess.status?.local === true
    : true;
}
function stopMobileAccess() {
  mobileRequest?.abort();
  mobileDevicesRequest?.abort();
  clearTimeout(mobilePoll);
}
function mobileAccess() {
  stopMobileAccess();
  if (!mobileIsLocal()) {
    const access = window.RoutineAccess.status;
    $("#app").innerHTML =
      heading(
        "SEU APARELHO",
        "Conectado ao Routine.",
        "Seus registros continuam no PC. Mantenha os dois na mesma rede.",
      ) +
      `<section class="card phone-device-status"><span class="tag">APARELHO AUTORIZADO</span><h2>${esc(access.name || "Este celular")}</h2><p>Seu acesso termina em ${esc(new Date(access.expiresAt).toLocaleDateString("pt-BR"))}. Você pode desconectar este aparelho; seus rascunhos locais serão preservados.</p><div class="settings-actions"><button id="phoneLogout" class="btn">Desconectar este aparelho</button></div><p class="footnote">Para autorizar ou remover outros aparelhos, abra o Routine no PC usando localhost.</p></section>`;
    $("#phoneLogout").onclick = async () => {
      if (
        await confirmRoutine(
          "Desconectar este aparelho?",
          "O acesso ao PC será removido. Registros já enviados ficam no PC; rascunhos e alterações pendentes continuam neste navegador. Para voltar, será necessário parear novamente.",
          "Desconectar",
        )
      ) {
        try {
          await window.RoutineAccess.logout();
        } catch {
          await window.RoutineAccess.check();
          if (!window.RoutineAccess.locked)
            toast(
              "Não foi possível desconectar. Verifique o PC e tente novamente.",
            );
        }
      }
    };
    return;
  }
  $("#app").innerHTML =
    heading(
      "SEU TREINO VAI COM VOCÊ",
      "Usar no celular.",
      "Gere um convite, escaneie no celular e confirme o código no PC.",
    ) +
    `<div class="phone-layout"><section class="card phone-connect"><div id="phoneConnection" role="status" aria-live="polite">Verificando acesso…</div><div id="phoneNetworks"></div><div id="phoneQr" class="phone-qr" hidden><img width="256" height="256" alt="QR Code temporário para parear o celular"><p id="phoneQrError" class="footnote" hidden>O QR não carregou. Copie o link abaixo.</p></div><div id="phoneLinkGroup" hidden><label for="phoneLink">Link de pareamento</label><input id="phoneLink" readonly spellcheck="false" autocomplete="off"><p id="phoneInviteStatus" class="footnote" role="status"></p></div><div class="settings-actions phone-actions"><button id="phoneCreateInvite" class="btn primary" disabled>Gerar QR de pareamento</button><button id="phoneCopy" class="btn" hidden>Copiar link</button><button id="phoneRefresh" class="btn">Verificar novamente</button></div><p class="footnote">O Routine já iniciou o servidor. Gerar um convite não abre outro servidor; o QR vale por 5 minutos e autoriza uma solicitação. Gerar outro substitui o anterior.</p></section><section class="card phone-guide"><span class="eyebrow">DO PC PARA O CELULAR</span><h2>Você decide quem entra.</h2><ol><li><b>Conecte os dois à mesma rede.</b><p>Use o Wi-Fi de casa; o PC pode estar conectado por cabo ao mesmo roteador.</p></li><li><b>Gere e escaneie o QR.</b><p>No celular, dê um nome ao aparelho e solicite acesso. Você também pode tocar em "Adicionar à tela inicial" para abrir em tela cheia como app.</p></li><li><b>Compare o código e autorize no PC.</b><p>Os seis dígitos precisam ser iguais nas duas telas. Só autorize um pedido que você iniciou.</p></li></ol><details class="sequence-panel"><summary>Como manter o acesso funcionando?</summary><p class="footnote">O PC e o serviço do Routine precisam ficar ligados. Se o PC dormir ou o Wi-Fi cair, seus preenchimentos ficam neste aparelho para sincronizar depois. Reabra o Routine pelo atalho se o serviço encerrar.</p></details><details class="sequence-panel"><summary>Não abriu no telefone?</summary><p class="footnote">Confira a rede selecionada. VPN, Wi-Fi de convidados e isolamento do roteador podem impedir o acesso. No Firewall do Windows, permita Node.js somente na rede privada. Não abra portas no roteador.</p></details><p class="footnote">Parear controla o acesso aos registros. O endereço local usa HTTP, sem criptografia de transporte: use uma rede confiável. O QR é gerado no PC, sem serviço externo.</p></section><section class="card phone-access-list"><div class="sectionhead"><div><span class="eyebrow">CONFIRME NO PC</span><h2>Pedidos de acesso</h2></div></div><div id="phonePending" aria-live="polite"><p class="muted">Carregando pedidos…</p></div></section><section class="card phone-access-list"><span class="eyebrow">SEUS APARELHOS</span><h2>Aparelhos autorizados</h2><div id="phoneDevices"><p class="muted">Carregando aparelhos…</p></div><p class="footnote">A autorização dura até 30 dias. Remover um aparelho corta o acesso ao servidor; não apaga os registros já guardados no navegador dele.</p></section></div>`;
  $("#phoneCreateInvite").onclick = createMobileInvite;
  $("#phoneCopy").onclick = copyMobileLink;
  $("#phoneRefresh").onclick = refreshMobileAccess;
  if (window.routineDesktopPhoneOnly && window.chrome?.webview) {
    const button = document.createElement("button");
    button.className = "btn";
    button.textContent = "Continuar somente no celular";
    button.onclick = async () => {
      if (
        await confirmRoutine(
          "Continuar no celular?",
          "A janela do PC será fechada. O serviço continua no ícone do Routine perto do relógio. Autorize seu celular antes de continuar e mantenha o PC ligado.",
          "Continuar no celular",
        )
      )
        window.chrome.webview.postMessage({ type: "routine-phone-only" });
    };
    $(".phone-actions").append(button);
  }
  refreshMobileAccess();
}
function hideMobileInvite() {
  for (const id of ["phoneQr", "phoneLinkGroup", "phoneCopy"]) {
    const el = $("#" + id);
    if (el) el.hidden = true;
  }
  const input = $("#phoneLink");
  if (input) input.value = "";
}
function paintMobileInvite() {
  const select = $("#phoneNetwork");
  if (
    !select ||
    !mobileInvite ||
    Date.now() >= Date.parse(mobileInvite.expiresAt)
  ) {
    hideMobileInvite();
    return;
  }
  const base = select.selectedOptions[0]?.dataset.url;
  if (!base) return hideMobileInvite();
  $("#phoneLink").value = base + "/#pair=" + mobileInvite.token;
  const image = $("#phoneQr img");
  const src =
    "/api/mobile/qr?ip=" +
    encodeURIComponent(new URL(base).hostname) +
    "&invite=" +
    encodeURIComponent(mobileInvite.id);
  if (image.getAttribute("src") !== src) image.src = src;
  image.hidden = false;
  $("#phoneQrError").hidden = true;
  image.onerror = () => {
    if (image.isConnected) {
      image.hidden = true;
      $("#phoneQrError").hidden = false;
    }
  };
  for (const id of ["phoneQr", "phoneLinkGroup", "phoneCopy"])
    $("#" + id).hidden = false;
  const remaining = Math.max(
    1,
    Math.ceil((Date.parse(mobileInvite.expiresAt) - Date.now()) / 60000),
  );
  $("#phoneInviteStatus").textContent =
    "Convite temporário · expira em até " +
    remaining +
    (remaining === 1 ? " minuto." : " minutos.");
}
async function refreshMobileAccess() {
  mobileRequest?.abort();
  const request = (mobileRequest = new AbortController());
  const panel = $("#phoneConnection"),
    button = $("#phoneRefresh");
  if (!panel || !button) return;
  button.disabled = true;
  const timeout = setTimeout(() => request.abort(), 6000);
  try {
    const response = await fetch("/api/mobile", { signal: request.signal });
    if (!response.ok) throw Error("connection");
    const data = await response.json();
    if (!panel.isConnected || mobileRequest !== request) return;
    if (!data.active || !Array.isArray(data.networks))
      throw Error("connection");
    panel.textContent = "● Servidor ativo no PC";
    panel.className = "phone-online";
    const networks = data.networks.filter((network) => {
      try {
        const url = new URL(network.url);
        return (
          url.protocol === "http:" &&
          url.hostname === network.ip &&
          /^\d+\.\d+\.\d+\.\d+$/.test(network.ip) &&
          url.pathname === "/"
        );
      } catch {
        return false;
      }
    });
    const selected = $("#phoneNetwork")?.value;
    $("#phoneNetworks").replaceChildren();
    $("#phoneCreateInvite").disabled = !networks.length;
    if (!networks.length) {
      hideMobileInvite();
      $("#phoneNetworks").innerHTML =
        '<p class="muted">Nenhuma rede local encontrada. Conecte o PC ao Wi-Fi ou cabo e verifique novamente.</p>';
    } else {
      const select = document.createElement("select"),
        label = document.createElement("label");
      select.id = "phoneNetwork";
      label.htmlFor = select.id;
      label.textContent = "Rede do PC";
      for (const network of networks) {
        const option = new Option(
          network.name + " · " + network.ip,
          network.ip,
        );
        option.dataset.url = network.url;
        select.add(option);
      }
      if (networks.some((n) => n.ip === selected)) select.value = selected;
      select.onchange = paintMobileInvite;
      $("#phoneNetworks").append(label, select);
      paintMobileInvite();
    }
    await refreshMobileDevices();
  } catch {
    if (!panel.isConnected || mobileRequest !== request) return;
    panel.className = "";
    panel.textContent =
      "Não conseguimos confirmar o servidor. Reabra o Routine pelo atalho e tente novamente.";
    hideMobileInvite();
    $("#phoneNetworks").replaceChildren();
    $("#phoneCreateInvite").disabled = true;
  } finally {
    clearTimeout(timeout);
    if (button.isConnected && mobileRequest === request)
      button.disabled = false;
    scheduleMobileDevices();
  }
}
async function createMobileInvite() {
  const button = $("#phoneCreateInvite");
  if (!button || button.disabled) return;
  button.disabled = true;
  try {
    const response = await fetch("/api/access/invites", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: "{}",
      signal: AbortSignal.timeout(6000),
    });
    const data = await response.json();
    if (
      !response.ok ||
      !/^[A-Za-z0-9_-]{43}$/.test(data.token) ||
      typeof data.id !== "string" ||
      !Number.isFinite(Date.parse(data.expiresAt))
    )
      throw Error("invite");
    if (button.isConnected) {
      mobileInvite = data;
      paintMobileInvite();
      button.textContent = "Gerar novo convite";
      toast("Convite criado. Escaneie no celular e compare o código.");
    }
  } catch {
    if (button.isConnected)
      toast(
        "Não foi possível gerar o convite. Verifique o servidor e tente novamente.",
      );
  } finally {
    if (button.isConnected) button.disabled = !$("#phoneNetwork");
  }
}
function scheduleMobileDevices() {
  clearTimeout(mobilePoll);
  if (
    page !== "mobile" ||
    !mobileIsLocal() ||
    !$("#phonePending") ||
    document.hidden
  )
    return;
  mobilePoll = setTimeout(async () => {
    await refreshMobileDevices();
    scheduleMobileDevices();
  }, 4000);
}
async function refreshMobileDevices() {
  const pending = $("#phonePending"),
    devices = $("#phoneDevices");
  if (!pending || !devices || !mobileIsLocal() || document.hidden) return;
  mobileDevicesRequest?.abort();
  const request = (mobileDevicesRequest = new AbortController());
  const timeout = setTimeout(() => request.abort(), 6000);
  try {
    const response = await fetch("/api/access/devices", {
      signal: request.signal,
    });
    if (!response.ok) throw Error("devices");
    const data = await response.json();
    if (!Array.isArray(data.pending) || !Array.isArray(data.devices))
      throw Error("devices");
    if (!pending.isConnected || mobileDevicesRequest !== request) return;
    paintAccessRows(pending, data.pending, true);
    paintAccessRows(devices, data.devices, false);
    if (mobileInvite && Date.now() >= Date.parse(mobileInvite.expiresAt)) {
      mobileInvite = null;
      hideMobileInvite();
      $("#phoneCreateInvite").textContent = "Convite expirou · gerar outro";
    }
  } catch {
    if (
      !request.signal.aborted &&
      pending.isConnected &&
      mobileDevicesRequest === request &&
      !pending.querySelector(".phone-device-row")
    )
      pending.innerHTML =
        '<p class="muted">Não foi possível consultar os pedidos. Tente verificar novamente.</p>';
  } finally {
    clearTimeout(timeout);
  }
}
function paintAccessRows(container, rows, pending) {
  const signature = JSON.stringify(
    rows.map(({ id, name, code, expiresAt, status }) => ({
      id,
      name,
      code,
      expiresAt,
      status,
    })),
  );
  if (container.dataset.rows === signature) return;
  container.dataset.rows = signature;
  const fragment = document.createDocumentFragment();
  if (!rows.length) {
    const text = document.createElement("p");
    text.className = "muted";
    text.textContent = pending
      ? "Nenhum pedido aguardando. Escaneie o QR no celular para começar."
      : "Nenhum aparelho autorizado ainda.";
    fragment.append(text);
  }
  for (const row of rows) {
    const item = document.createElement("div");
    item.className = "phone-device-row";
    const title = document.createElement("h3");
    title.textContent = row.name || "Celular";
    item.append(title);
    const description = document.createElement("p");
    description.className = "footnote";
    description.textContent = pending
      ? row.status === "approved"
        ? "Autorizado. Aguardando o celular concluir a conexão…"
        : "Compare este código com o celular:"
      : "Autorizado até " + new Date(row.expiresAt).toLocaleDateString("pt-BR");
    item.append(description);
    if (pending) {
      const code = document.createElement("strong");
      code.className = "phone-pair-code";
      code.textContent = row.code;
      item.append(code);
    }
    const actions = document.createElement("div");
    actions.className = "settings-actions";
    const action = (label, fn, primary = false) => {
      const button = document.createElement("button");
      button.className = "btn" + (primary ? " primary" : "");
      button.textContent = label;
      button.onclick = () => fn(button);
      actions.append(button);
    };
    if (pending && row.status !== "approved") {
      action(
        "Autorizar",
        (button) => decideMobileRequest(row, true, button),
        true,
      );
      action("Recusar", (button) => decideMobileRequest(row, false, button));
    } else if (!pending)
      action("Remover acesso", (button) => revokeMobileDevice(row, button));
    item.append(actions);
    fragment.append(item);
  }
  container.replaceChildren(fragment);
  window.RoutineMotion?.enter(container, 300);
}
async function decideMobileRequest(row, approve, button) {
  if (
    approve &&
    !(await confirmRoutine(
      "Autorizar " + row.name + "?",
      "Confira se o celular mostra o código " +
        row.code +
        ". Só continue se você iniciou este pedido.",
      "Autorizar aparelho",
    ))
  )
    return;
  await mobileAccessMutation(
    "/api/access/requests/" + encodeURIComponent(row.id) + "/decision",
    "POST",
    { approve },
    button,
    approve ? "Aparelho autorizado." : "Pedido recusado.",
  );
}
async function revokeMobileDevice(row, button) {
  if (
    !(await confirmRoutine(
      "Remover acesso de " + row.name + "?",
      "Este aparelho perderá a conexão com o PC. Os registros no Routine serão mantidos; dados já guardados no navegador dele não são apagados.",
      "Remover acesso",
    ))
  )
    return;
  await mobileAccessMutation(
    "/api/access/devices/" + encodeURIComponent(row.id),
    "DELETE",
    null,
    button,
    "Acesso removido.",
  );
}
async function mobileAccessMutation(url, method, body, button, message) {
  button.disabled = true;
  try {
    const response = await fetch(url, {
      method,
      headers: { "Content-Type": "application/json" },
      ...(body ? { body: JSON.stringify(body) } : {}),
      signal: AbortSignal.timeout(6000),
    });
    if (!response.ok) throw Error("access");
    toast(message);
    await refreshMobileDevices();
  } catch {
    toast(
      "Não foi possível concluir. O pedido pode ter expirado; verifique novamente.",
    );
  } finally {
    if (button.isConnected) button.disabled = false;
  }
}
async function copyMobileLink() {
  const input = $("#phoneLink");
  if (!input?.value) return;
  try {
    if (!navigator.clipboard?.writeText) throw Error("clipboard");
    await navigator.clipboard.writeText(input.value);
    toast("Link copiado. Use no celular antes de expirar.");
  } catch {
    input.focus();
    input.select();
    toast("Link selecionado. Use Copiar para compartilhar.");
  }
}
document.addEventListener("visibilitychange", () => {
  if (document.hidden) clearTimeout(mobilePoll);
  else if (page === "mobile" && mobileIsLocal()) {
    refreshMobileDevices();
    scheduleMobileDevices();
  }
});
