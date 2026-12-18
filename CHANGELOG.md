# Changelog

Mudanças entregues a partir da primeira versão pública. Propostas e prioridades futuras estão no [roadmap](docs/ROADMAP.md).

## 1.2.0 - 2026-12-18

- Cria aba própria para **Relatórios** no Desktop (`~/relatorios`, `Ctrl+5`) e no menu Web/Celular com novo ícone pixelado 12×12 de gráfico de barras crescente, deixando **Perfil** focado em `resumo & selos` e `evolução`.
- Unifica App + Instalador + Desinstalador em um único runtime `.NET 10` (`Routine.exe` com overlay `RTNPAYL1` e verificação SHA-256 completa), remove idiomas extras do WPF e limpa arquivos mortos do pacote: instalador cai de **212,2 MiB para 93,7 MiB (-55,9%)** e app instalado de **220,1 MiB para 151,2 MiB (-31,3%)**, sem remover nenhuma função nem arte.
- Adiciona **Picture-in-Picture (PiP) 16-bit nativo** e **Modo Mini-HUD** (automático em janela pequena e com botão 1-toque `tela mini` para a mini-janela flutuante da Xiaomi), além de pulso por segundo, alertas em `5s`/`3s`, vibração, stepper `-1`/`+1` nas repetições e `+30s` no descanso.
- Redesenhada a sub-aba **Evolução** com ritmo do ciclo, gráfico de peso 16-bit, cards clicáveis de PR filtrados por treino e histórico em acordeão paginado.
- Corrige a dock inferior no Mobile para manter exatamente 4 abas alinhadas em 1 linha.
- Atualiza o Diário Alimentar com 4 refeições essenciais, `Lanches/Doces extras` opcional, revelação progressiva de `finalizar diário` e `copiar dia p/ ia`, lembrete inline de metas e checklist rápido ao finalizar.
- Adiciona rastreador animado 16-bit de **Hidratação** (endpoint atômico `/api/hydration`, meta diária, recipiente padrão em 1 clique, desfazer, inclusão nos relatórios `.md`/`.txt` e 4 novos selos aquáticos).
- Substitui os ícones antigos dos selos por 16 monstrinhos pixel art 32-bit únicos com silhueta misteriosa quando bloqueados.
- Substitui o menu padrão do Windows na bandeja por um mini-painel interativo 16-bit no tema do aplicativo (água em 1 clique, resumo do dia e atalhos rápidos).
- Converte o calendário de constância para Dom-Sáb, adiciona Escudo de Constância automático, PWA instalável no celular, splash terminal suave e melhorias de performance e motion (`Terminal Reveal` + varredura na troca de tema).

## 1.1.1 — 2026-12-08

- Corrige bug crítico no Diário Alimentar do Desktop onde o autosave recriava a tela, saltando de volta para o dia de hoje e removendo o foco de digitação.
- Preserva foco de texto e modais abertos durante atualizações de estado em segundo plano, além de salvar rascunhos pendentes ao trocar de dia ou aba.

## 1.1.0 — 2026-12-07

- Aplicativo Windows 100% nativo em WPF (.NET 10) com estética terminal 16-bit (`phosphor`) e 7 temas da suíte.
- Interface mobile redesenhada (Pocket Terminal 16-bit) com Hero animado, média real de duração por treino, Diário Tático e motion consistente.
- Pareamento dinâmico por código de 6 dígitos ou QR Code, lista de aparelhos autorizados e modo "Continuar somente no celular" na bandeja.
- Proteção extrema contra perda de dados (PC fechando, servidor encerrando, queda de rede e suspensão de aba no celular) com mini-notificações 16-bit animadas.
- Novo instalador nativo 16-bit com detecção automática de instalação, atualização, reparo e downgrade, atalho na área de trabalho com ícone oficial emoldurado, navegador de pastas próprio e desinstalação mantendo dados ou completa.

## 1.0.1 — 2026-11-28

- Evita gravações repetidas de dados e preferências.
- Corrige a retomada das animações e a sincronização após falhas de conexão.
- Reduz processamento da interface e de cenas fora da tela, com métricas locais de diagnóstico.
- Ajusta o alinhamento dos botões de acesso pelo celular.

## 1.0.0 — 2026-11-17

Primeira versão pública do Routine.

- Treinos personalizáveis de calistenia, com séries, repetições, cronômetros e descansos.
- Diário alimentar com rascunhos e reutilização de refeições.
- Histórico, ciclos, evolução e relatórios por período.
- Acesso pelo navegador do celular via QR Code na rede local.
- Backups, restauração e instalador próprio para Windows x64.

As próximas versões registrarão aqui as mudanças feitas a partir da 1.0.0.
