# Desenvolvimento

Referência atual: v1.0.0. Consulte [arquitetura](ARCHITECTURE.md), [design](../DESIGN.md), [qualidade](QUALITY.md) e [roadmap](ROADMAP.md) antes de iniciar uma nova etapa. Propostas não são funcionalidades já disponíveis.

## Requisitos

- Node.js 22 ou superior; `.nvmrc` define a versão de trabalho.
- Para o desktop: Windows, SDK .NET 10 e WebView2 Runtime.
- A compilação de desenvolvimento depende do .NET Desktop Runtime correspondente. O instalador de distribuição já inclui Node e .NET autocontido; WebView2 é verificado/preparado separadamente, com consentimento.

```sh
npm ci
npm start
```

O servidor fica em `http://localhost:3000`; Ctrl+C encerra a execução iniciada pelo terminal. Os dados continuam separados do repositório. Para testar com outro banco, defina `ROUTINE_DB` para um caminho descartável.

## Desktop

```sh
npm run desktop:prepare
```

Esse comando compila a janela em `desktop/app/` e a entrada de desenvolvimento em `desktop/dev/Routine.exe`. O controller interno fica em `desktop/controller/`; ele coordena o servidor, a janela e a bandeja. Sua janela de recuperação só é necessária quando a inicialização encontra uma falha.

Não há VBS de inicialização ou atualizador por cópia de pastas no fluxo ativo. Quem instala o produto usará o executável instalado.

## Validação

```sh
npm test
npm run test:launcher
python -B test/source-package.test.py
npm run build
```

Os testes devem usar dados descartáveis. Não execute testes de remoção/instalação contra os registros pessoais.

## Setup em desenvolvimento

**Restrição da rodada v1.1 (28/11/2026): não executar geração de instalador ou payload sem nova autorização. Exceção atual: candidato corretivo 1.0.1 para teste local, explicitamente solicitado pelo usuário; sem publicação.** Os comandos abaixo permanecem como referência de distribuição. `npm run build` gera apenas recursos web e pode ser usado para validar esta etapa.

`npm run installer:build` compila o desinstalador, prepara o payload interno e gera `releases/Routine-1.0.0-Setup.exe`, com SHA-256 e metadados. Requer Windows, Node, SDK .NET e acesso aos pacotes oficiais. O runtime autocontido é fixado em 10.0.15.

`npm run test:installer` testa o mecanismo com arquivos descartáveis. `npm run test:installer:ui` verifica a interface web. O projeto `installer/tests/smoke` usa o host nativo com HTML/WebView2 e ponte real, limitado ao usuário WDAGUtilityAccount com marcador explícito no Windows Sandbox. A execução no convidado foi bloqueada pelo Controle de Aplicativos; o build não deve ser anunciado como integralmente validado em Windows limpo.

`scripts/build-install-payload.ps1` é uma etapa interna que recebe o caminho do desinstalador já compilado. O conteúdo de `artifacts/installer-payload/` não é uma distribuição portable. O código do mecanismo e os recursos visuais estão em `installer/`.

Compilados, payloads, relatórios temporários e conteúdo de `.private/` ficam fora do Git e do pacote público de fontes. O pacote de fontes inclui os recursos e o código necessários para continuar o desenvolvimento do instalador.

## Mudanças incrementais

Escolha uma fatia do roadmap e defina critérios antes de editar. Preserve histórico, compatibilidade e estados pendentes. Mudanças no formato exigem migração e recuperação testadas com fixtures; reverter o programa não garante reverter o banco.

`installer/web/index.html` é a fonte da prévia aprovada usada pelo gerador de produção, não um compilado obsoleto. Gere `setup.html` pelo script correspondente. Edite fontes gráficas e da interface, não apenas bundles ou arquivos comprimidos.

A configuração de CI em `.github/workflows/` está apenas local nesta revisão: a publicação anterior foi impedida pela falta de escopo `workflow` no token. Presença em disco não significa pipeline ativo no GitHub.
