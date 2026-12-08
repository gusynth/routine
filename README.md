<p align="center">
  <img src="docs/assets/routine-readme-banner-phosphor.svg" width="100%" alt="Routine — v1.1 Phosphor 16-bit · Seu ritmo. Sua evolução.">
</p>

<p align="center">
  <strong>Um espaço 100% seu para treinar, registrar e continuar evoluindo.</strong><br>
  Feito a partir da minha rotina de calistenia. Compartilhado para fazer parte da sua também.
</p>

<p align="center">
  <a href="#-05--instalar"><img src="docs/assets/badge-windows-16bit.svg" height="30" alt="Windows x64 · WPF nativo"></a>
  <a href="#-06--usar-no-celular"><img src="docs/assets/badge-mobile-16bit.svg" height="30" alt="Acesso pelo navegador do celular sem APK"></a>
  <a href="#-07--seus-registros-ficam-com-você"><img src="docs/assets/badge-native-16bit.svg" height="30" alt="100% local-first"></a>
  <a href="LICENSE"><img src="docs/assets/badge-mit-16bit.svg" height="30" alt="Licença MIT"></a>
</p>

<p align="center">
  <code><a href="#-01--o-projeto">01 o projeto</a></code> ·
  <code><a href="#-02--interface">02 interface</a></code> ·
  <code><a href="#-03--funcionalidades">03 funcionalidades</a></code> ·
  <code><a href="#-04--temas-da-suíte">04 temas</a></code> ·
  <code><a href="#-05--instalar">05 instalar</a></code> ·
  <code><a href="#-06--usar-no-celular">06 celular</a></code> ·
  <code><a href="#-08--desenvolvimento">07 dev</a></code>
</p>

---

## `> 01 // o projeto`

Criei o **Routine** como um projeto pessoal para organizar meus treinos de calistenia, anotar as refeições do dia e acompanhar minha constância em um só lugar — sem nuvem obrigatória, sem assinaturas e sem distrações.

Na **v1.1**, o Routine ganhou um aplicativo **100% nativo para Windows (WPF · .NET 10)** em estética **terminal 16-bit (`phosphor`)** e uma experiência mobile renovada (**Pocket Terminal 16-bit**) acessível direto pelo navegador do celular na rede Wi-Fi local. Todos os seus registros ficam salvos no seu PC, em JSON legível e com backups automáticos.

---

## `> 02 // interface`

### Desktop nativo (Windows · WPF)

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/assets/screenshots/overview-desktop.png" alt="Routine Desktop — Visão Geral 16-bit Phosphor" width="100%">
      <br><sub><code>01 // visão geral</code> · Hero 16-bit vivo, duração média real e Relicário de Constância</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/assets/screenshots/diary-desktop.png" alt="Routine Desktop — Diário Alimentar Tático" width="100%">
      <br><sub><code>03 // diário alimentar</code> · faixa de 7 dias, copiar de ontem e metas clicáveis</sub>
    </td>
  </tr>
</table>

### Pocket Terminal 16-bit (Celular via Wi-Fi local) & Instalador nativo

<table>
  <tr>
    <td width="27%" align="center">
      <img src="docs/assets/screenshots/mobile-home.png" alt="Routine Mobile — Tela Inicial 16-bit" width="100%">
      <br><sub><code>mobile // início</code></sub>
    </td>
    <td width="27%" align="center">
      <img src="docs/assets/screenshots/mobile-diary.png" alt="Routine Mobile — Diário Alimentar Tático" width="100%">
      <br><sub><code>mobile // diário</code></sub>
    </td>
    <td width="46%" align="center">
      <img src="docs/assets/screenshots/installer-setup.png" alt="Routine Setup — Instalador Nativo 16-bit" width="100%">
      <br><sub><code>setup // instalador nativo</code> · atualização, reparo, downgrade e desinstalação segura</sub>
    </td>
  </tr>
</table>

---

## `> 03 // funcionalidades`

| Módulo | O que você encontra |
| :--- | :--- |
| **`01` Visão Geral & Hero 16-bit** | Campo pixelado vivo com **10 presets visuais distintos (`01` a `10`)**, toque interativo, sugestão automática do treino do dia e **estimativa de duração real (`~XX min`)** calculada pela média histórica daquele treino. |
| **`02` Relicário de Constância** | Monograma gótico `R` 16-bit, barra segmentada do ciclo, **heatmap dos últimos 28 dias** e **recompensa progressiva de sequência** (aos **5d, 10d, 21d e 30d** a placa `R` ganha aura pixelada, selo de marco e fanfarra 16-bit). |
| **`03` Player de Treino + Som 3-2-1** | Exercícios por repetições aguardam confirmação manual; exercícios por tempo têm cronômetro monotônico em `Jersey 15`, barra de **16 segmentos**, alerta âmbar nos últimos **3 segundos**, **apito PCM/Web Audio mixável com sua música**, vibração leve no Android, desfazer e edição pós-treino. |
| **`04` Diário Alimentar Tático** | Faixa dos últimos 7 dias (`●`/`◐`/`○`), 5 blocos compactos de refeição com `[✓]/[ ]` ao vivo, **copiar de ontem** em 1 toque, metas diárias em chips clicáveis e exportação em Markdown. |
| **`05` Evolução & Relatórios** | Histórico completo por ciclo, gráfico 16-bit interativo por exercício, acompanhamento opcional de peso e relatórios por dia, 7 dias ou mês prontos para copiar em Markdown. |
| **`06` PC + Celular (Zero Perda de Dados)** | Pareamento dinâmico por **código de 6 dígitos** ou **QR Code**, modo **"Continuar somente no celular"** na bandeja do Windows e **proteção extrema offline**: mesmo que o PC feche, o servidor encerre e o celular suspenda a aba, treinos, cronômetro e rascunhos ficam preservados localmente e sincronizam automaticamente ao reconectar — sempre avisando com **mini-notificações 16-bit animadas**. |
| **`07` Command Palette & Atalhos** | `Ctrl+K` para saltar para qualquer aba ou iniciar qualquer treino instantaneamente; `Ctrl+1..7` para navegação direta; `Esc` ou clique fora fecha qualquer modal com motion suave. |

> O plano A/B incluído é um **exemplo editável**. Você pode personalizá-lo livremente ou montar sua própria divisão de treinos.

---

## `> 04 // temas da suíte`

O tema padrão do Routine é o **`phosphor`** (azul-abissal + verde-fósforo), acompanhado por mais 6 paletas da suíte — todas testáveis ao vivo em **Ajustes** tanto no PC quanto no celular:

| Tema | Fundo | Superfície | Destaque | Clima |
| :--- | :---: | :---: | :---: | :--- |
| **`phosphor`** *(padrão)* | `#080910` | `#101222` | `#82FB9C` | Monitor CRT fósforo-verde sobre azul-abissal |
| **`nocturne`** | `#000000` | `#090909` | `#34D374` | Preto absoluto + esmeralda seco |
| **`tokyo night`** | `#13141C` | `#1F2230` | `#9ECE6A` | Índigo noturno + verde-lima suave |
| **`matte black`** | `#0A0A0A` | `#171717` | `#E68E0D` | Grafite fosco + âmbar tático |
| **`osaka jade`** | `#0B1411` | `#16241F` | `#50C878` | Floresta escura + jade |
| **`gruvbox`** | `#1D2021` | `#2E2C2B` | `#B8BB26` | Terminal retrô quente + oliva |
| **`vantablack`** | `#000000` | `#060606` | `#D4D4D4` | Monocromático puro de alto contraste |

---

## `> 05 // instalar`

<p align="center">
  <a href="https://github.com/gusynth/routine/releases"><strong>Ver versões e instalador para Windows (x64) →</strong></a>
</p>

1. Na página de **Releases**, baixe o instalador `Routine-<versão>-Setup.exe`.
2. Execute o instalador nativo 16-bit — ele reconhece automaticamente **instalação nova**, **atualização**, **reparo** ou **downgrade**, oferece opção direta de **atalho na área de trabalho** com o ícone oficial `R`, navegador de pastas integrado e **desinstalação mantendo seus dados** (padrão) ou remoção completa.
3. Ao concluir, clique em **Abrir Routine**.

O pacote Windows é **100% autocontido** (já inclui o executável nativo WPF `.NET 10` e o runtime `Node.js` local — **não precisa instalar `.NET`, `Node.js` nem `WebView2`**).

> [!NOTE]
> O executável **ainda não possui assinatura digital** (código aberto independente), portanto o Windows SmartScreen pode pedir confirmação na primeira execução. Veja os detalhes de validação e checksums em [docs/INSTALLATION.md](docs/INSTALLATION.md).

---

## `> 06 // usar no celular`

O celular acessa o Routine diretamente pelo navegador na mesma rede Wi-Fi, **sem instalar APK**:

1. Conecte o **PC e o celular na mesma rede Wi-Fi privada**.
2. No Routine do PC, abra a aba **Celular** e clique em **gerar código + qr de pareamento**.
3. No celular, escolha o caminho mais rápido:
   - **Por código (estilo TV/streaming):** abra o endereço curto exibido no PC (salve nos favoritos ou na tela inicial!) e digite o **código de 6 dígitos** da tela do computador.
   - **Por QR Code:** escaneie o QR exibido ao lado do código.
4. Confira o código de confirmação no PC e clique em **Autorizar**.

Para fechar a janela do computador e treinar apenas pelo telefone, clique em **Continuar somente no celular** — o serviço permanece discreto no ícone da bandeja perto do relógio do Windows.

> [!IMPORTANT]
> O tráfego local usa HTTP na sua rede doméstica (sem exposição à internet). Use sempre em redes privadas confiáveis e revogue qualquer aparelho quando quiser na aba **Celular**. Veja [SECURITY.md](SECURITY.md).

---

## `> 07 // seus registros ficam com você`

Todos os seus dados ficam em `%LOCALAPPDATA%\Routine`, totalmente separados da pasta do programa:

- **Backups automáticos e manuais:** acessíveis em **Ajustes → Importar / Restaurar**, sempre exibindo prévia antes de substituir qualquer dado e criando um backup de segurança automático antes da restauração.
- **Desinstalação segura:** remover o aplicativo **mantém seus registros intactos por padrão**. Apagar os dados exige marcação explícita e confirmação dupla.
- **Relatórios e IA (100% opcional):** o botão **Copiar markdown p/ IA** apenas copia o texto para sua área de transferência. O Routine **nunca envia seus dados automaticamente** para nenhum serviço externo.

> [!NOTE]
> O diário alimentar foi feito para anotações simples do dia a dia e **não substitui acompanhamento de nutricionistas ou profissionais de educação física**.

---

## `> 08 // desenvolvimento`

Requer **Windows x64**, **Node.js 22+** e **.NET 10 SDK**.

```sh
# 1. Instalar dependências e gerar assets compactados (Brotli/Gzip)
npm ci
npm run build

# 2. Rodar o app desktop nativo em desenvolvimento
npm run dev

# 3. Rodar todas as suítes de teste (117 testes backend/web + 20 testes do instalador)
npm test
npm run test:installer

# 4. Compilar o instalador autocontido em releases/
npm run installer:build
```

<details>
  <summary><strong>Estrutura do repositório</strong></summary>

| Pasta | Conteúdo |
| :--- | :--- |
| `desktop/` | Aplicativo Windows 100% nativo em C# / WPF (`.NET 10`, motor de temas, player e views) |
| `public/` | Pocket Terminal 16-bit (interface web/mobile + assets Brotli/Gzip + fontes `Jersey 15` e `JetBrains Mono`) |
| `lib/` | Persistência local, backups versionados, pareamento LAN e guarda de rede |
| `installer/` | Instalador e desinstalador nativo em WPF + suíte de testes isolados em fixtures |
| `assets/` | Ícones 16-bit (`routine.ico`, `routine-tray.ico`, `routine.png`) e fontes OFL |
| `scripts/` | Automação de build estático, geração de assets pixelados e empacotamento do instalador |
| `test/` | Suíte automatizada com dados descartáveis |
| `docs/` | Documentação técnica, arquitetura, segurança e assets visuais |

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
  Projeto pessoal de <a href="https://github.com/gusynth">gusynth</a> · Código sob <a href="LICENSE">licença MIT</a>.
</p>
