<p align="center">
  <img src="docs/assets/routine-readme-banner-phosphor.svg" width="100%" alt="Routine v1.1 Phosphor 16-bit">
</p>

<p align="center">
  <strong>Um espaço 100% seu pra treinar, anotar o dia e ver sua evolução.</strong><br>
  Fiz esse app pra organizar minha própria rotina de calistenia, e deixei aberto aqui caso ajude na sua também.
</p>

<p align="center">
  <a href="#-05--instalar"><img src="docs/assets/badge-windows-16bit.svg" height="30" alt="Windows x64 WPF nativo"></a>
  <a href="#-06--usar-no-celular"><img src="docs/assets/badge-mobile-16bit.svg" height="30" alt="Acesso pelo navegador do celular sem APK"></a>
  <a href="#-07--seus-dados-são-seus"><img src="docs/assets/badge-native-16bit.svg" height="30" alt="100% local-first"></a>
  <a href="LICENSE"><img src="docs/assets/badge-mit-16bit.svg" height="30" alt="Licença MIT"></a>
</p>

<p align="center">
  <code><a href="#-01--o-que-é">01 o que é</a></code> ·
  <code><a href="#-02--como-ficou">02 como ficou</a></code> ·
  <code><a href="#-03--o-que-tem-nele">03 recursos</a></code> ·
  <code><a href="#-04--temas">04 temas</a></code> ·
  <code><a href="#-05--instalar">05 instalar</a></code> ·
  <code><a href="#-06--usar-no-celular">06 celular</a></code> ·
  <code><a href="#-08--rodando-local">07 dev</a></code>
</p>

---

## `> 01 // o que é`

Criei o **Routine** porque eu queria um lugar simples pra acompanhar meus treinos de calistenia, anotar o que eu como no dia e ver se estou mantendo a constância. Sem conta obrigatória, sem assinatura, sem nuvem de terceiros e sem ficar travando no meio do treino.

Na **v1.1**, o Routine virou um app **100% nativo de Windows (WPF / .NET 10)** com visual **terminal 16-bit (`phosphor`)**, e a versão de celular (**Pocket Terminal 16-bit**) foi refeita do zero pra rodar direto no navegador pelo Wi-Fi de casa. Tudo fica salvo no seu PC em JSON simples, com backup automático.

---

## `> 02 // como ficou`

### Desktop nativo (Windows / WPF)

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/assets/screenshots/overview-desktop.png" alt="Routine Desktop: Visão Geral 16-bit Phosphor" width="100%">
      <br><sub><code>01 // visão geral</code> · banner 16-bit animado, média real de tempo e constância</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/assets/screenshots/diary-desktop.png" alt="Routine Desktop: Diário Alimentar" width="100%">
      <br><sub><code>03 // diário alimentar</code> · faixa de 7 dias, copiar de ontem e metas clicáveis</sub>
    </td>
  </tr>
</table>

### Celular (Wi-Fi local) & Instalador nativo

<table>
  <tr>
    <td width="27%" align="center">
      <img src="docs/assets/screenshots/mobile-home.png" alt="Routine Mobile: Tela Inicial 16-bit" width="100%">
      <br><sub><code>mobile // início</code></sub>
    </td>
    <td width="27%" align="center">
      <img src="docs/assets/screenshots/mobile-diary.png" alt="Routine Mobile: Diário Alimentar" width="100%">
      <br><sub><code>mobile // diário</code></sub>
    </td>
    <td width="46%" align="center">
      <img src="docs/assets/screenshots/installer-setup.png" alt="Routine Setup: Instalador Nativo 16-bit" width="100%">
      <br><sub><code>setup // instalador nativo</code> · atualiza, repara, faz downgrade e desinstala sem apagar seus dados</sub>
    </td>
  </tr>
</table>

---

## `> 03 // o que tem nele`

| Parte | O que faz |
| :--- | :--- |
| **`01` Visão Geral** | Banner pixelado animado que reage ao toque/mouse, sugere o treino do dia sozinho e calcula o tempo médio real (`~16 min`) com base nos treinos que você já fez. |
| **`02` Constância** | Mostra seu progresso no ciclo, heatmap dos últimos 28 dias e desbloqueia selos e efeitos na placa `R` quando você bate sequências de **5, 10, 21 e 30 dias**. |
| **`03` Player de Treino** | Exercícios por repetições esperam você confirmar no seu ritmo; exercícios por tempo têm cronômetro 16-bit, barra segmentada, alerta nos últimos 3 segundos, apito que não pausa sua música, vibração no celular e botão de desfazer. |
| **`04` Diário Alimentar** | Faixa rápida dos últimos 7 dias, 5 refeições com status ao vivo, botão de **copiar de ontem** em 1 toque, metas diárias clicáveis e exportação em Markdown. |
| **`05` Evolução e Relatórios** | Histórico completo, gráficos por exercício, controle opcional de peso e relatórios por dia, semana ou mês prontos pra copiar. |
| **`06` PC + Celular sem dor de cabeça** | Conecta digitando um **código de 6 dígitos** ou lendo o **QR Code**. Tem modo **"Continuar somente no celular"** na bandeja do Windows, e mesmo se o PC fechar, o servidor cair e o celular suspender a aba, nada se perde: fica salvo no aparelho e sincroniza sozinho assim que o PC volta (com mini-notificações animadas avisando tudo). |
| **`07` Atalhos rápidos** | `Ctrl+K` abre a busca pra pular pra qualquer tela ou começar um treino na hora; `Ctrl+1..7` troca de aba; `Esc` ou clicar fora fecha qualquer modal. |

> O plano A/B que já vem nele é só um ponto de partida. Você pode editar tudo ou montar sua própria divisão do zero.

---

## `> 04 // temas`

O padrão é o **`phosphor`**, mas coloquei mais 6 temas da suíte pra trocar na hora em **Ajustes** (funciona tanto no PC quanto no celular):

| Tema | Fundo | Superfície | Destaque | Pegada |
| :--- | :---: | :---: | :---: | :--- |
| **`phosphor`** *(padrão)* | `#080910` | `#101222` | `#82FB9C` | Monitor CRT verde-fósforo sobre azul escuro |
| **`nocturne`** | `#000000` | `#090909` | `#34D374` | Preto puro com verde seco |
| **`tokyo night`** | `#13141C` | `#1F2230` | `#9ECE6A` | Índigo noturno com verde-lima suave |
| **`matte black`** | `#0A0A0A` | `#171717` | `#E68E0D` | Grafite fosco com âmbar |
| **`osaka jade`** | `#0B1411` | `#16241F` | `#50C878` | Floresta escura com jade |
| **`gruvbox`** | `#1D2021` | `#2E2C2B` | `#B8BB26` | Terminal retrô quente com oliva |
| **`vantablack`** | `#000000` | `#060606` | `#D4D4D4` | Preto e branco de alto contraste |

---

## `> 05 // instalar`

<p align="center">
  <a href="https://github.com/gusynth/routine/releases"><strong>Baixar instalador para Windows (x64) →</strong></a>
</p>

1. Vai na aba de **Releases** e baixa o `Routine-1.1.1-Setup.exe`.
2. Abre o instalador. Ele já detecta sozinho se é instalação nova, atualização, reparo ou downgrade, deixa escolher o atalho na área de trabalho e tem navegador de pastas próprio.
3. Terminou, só clicar em **Abrir Routine**.

O instalador já leva tudo junto (WPF `.NET 10` + `Node.js` local). Você **não precisa instalar `.NET`, `Node.js` nem `WebView2`** por fora.

> [!NOTE]
> Como é um projeto pessoal sem certificado pago de assinatura digital, o Windows SmartScreen pode avisar na primeira vez que você abrir. Tem mais detalhes e checksums em [docs/INSTALLATION.md](docs/INSTALLATION.md).

---

## `> 06 // usar no celular`

No celular ele abre direto no navegador pelo Wi-Fi de casa, **sem precisar baixar APK**:

1. Deixa o **PC e o celular no mesmo Wi-Fi**.
2. No Routine do PC, abre a aba **Celular** e gera um convite.
3. No celular, você escolhe o jeito mais fácil:
   - **Por código:** abre o endereço curto que aparece no PC (vale salvar nos favoritos ou na tela inicial) e digita o **código de 6 dígitos**.
   - **Por QR Code:** só apontar a câmera pro QR na tela.
4. Confirma no PC clicando em **Autorizar** e pronto.

Se quiser fechar a janela do PC e ficar treinando só no celular, usa o **Continuar somente no celular** que o Routine fica quietinho na bandeja do Windows.

> [!IMPORTANT]
> A conexão local usa HTTP dentro da sua rede de casa (não expõe nada pra internet). Use só em Wi-Fi confiável e, se quiser desconectar algum aparelho, dá pra revogar na hora na aba **Celular**. Mais detalhes em [SECURITY.md](SECURITY.md).

---

## `> 07 // seus dados são seus`

Tudo fica salvo em `%LOCALAPPDATA%\Routine`, totalmente separado dos arquivos do programa:

- **Backups automáticos e manuais:** dá pra ver e restaurar em **Ajustes → Importar / Restaurar**, sempre mostrando uma prévia antes e salvando um backup de segurança antes de mexer em qualquer coisa.
- **Desinstalação segura:** se você desinstalar o app, seus treinos e diários continuam salvos por padrão. Só apaga tudo se você marcar a opção de remoção completa e confirmar duas vezes.
- **Relatório pra IA (opcional):** o botão de copiar em Markdown só copia o texto pro seu Ctrl+C. O Routine nunca manda seus dados pra fora sozinho.

> [!NOTE]
> O diário alimentar é só pra anotação pessoal do dia a dia e não substitui nutricionista nem profissional de educação física.

---

## `> 08 // rodando local`

Se quiser mexer no código ou compilar você mesmo, vai precisar de **Windows x64**, **Node.js 22+** e **.NET 10 SDK**.

```sh
# 1. Instalar dependências e gerar os arquivos compactados (Brotli/Gzip)
npm ci
npm run build

# 2. Abrir o app desktop em modo dev
npm run dev

# 3. Rodar os testes (117 testes backend/web + 20 testes do instalador)
npm test
npm run test:installer

# 4. Gerar o instalador completo em releases/
npm run installer:build
```

<details>
  <summary><strong>Onde fica cada coisa no repositório</strong></summary>

| Pasta | O que tem lá |
| :--- | :--- |
| `desktop/` | App Windows nativo em C# / WPF (`.NET 10`, temas, player e telas) |
| `public/` | Interface mobile/web 16-bit + assets Brotli/Gzip + fontes `Jersey 15` e `JetBrains Mono` |
| `lib/` | Persistência local, backups, pareamento na rede e proteção de rotas |
| `installer/` | Instalador e desinstalador nativo em WPF + testes isolados |
| `assets/` | Ícones 16-bit (`routine.ico`, `routine-tray.ico`, `routine.png`) e fontes |
| `scripts/` | Scripts de build, geração dos ícones pixelados e empacotamento do instalador |
| `test/` | Suíte de testes automatizados |
| `docs/` | Documentação técnica, arquitetura, segurança e prints |

</details>

<p align="center">
  <a href="docs/ROADMAP.md">Roadmap</a> ·
  <a href="DESIGN.md">Design</a> ·
  <a href="docs/ARCHITECTURE.md">Arquitetura</a> ·
  <a href="docs/QUALITY.md">Qualidade</a> ·
  <a href="CHANGELOG.md">Changelog</a> ·
  <a href="docs/DIAGNOSTICS.md">Diagnóstico</a> ·
  <a href="THIRD_PARTY_NOTICES.md">Créditos</a>
</p>

---

<p align="center">
  Feito por <a href="https://github.com/gusynth">gusynth</a> · Licença <a href="LICENSE">MIT</a>
</p>
