# Changelog

Mudanças entregues a partir da primeira versão pública. Propostas e prioridades futuras estão no [roadmap](docs/ROADMAP.md).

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
