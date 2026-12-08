# Routine sem WebView2 — plano de migração

## Objetivo e escopo

Entregar o Routine com interface desktop nativa e **zero dependência de WebView2** no aplicativo, launcher, instalador, desinstalador e ferramentas de prévia distribuídas. O celular continua acessando pelo próprio navegador, via QR e aprovação no PC. A migração preserva os dados e oferece uma base visual comum com o Krono, sem exigir que os dois aplicativos usem a mesma tecnologia.

A remoção se aplica ao Routine. O instalador deve deixar o runtime compartilhado do Windows intacto, pois outros programas podem usá-lo.

## Arquitetura recomendada

- **Desktop Windows — C# com WPF e XAML.** Reaproveitar a integração Windows e avaliar o XAML existente do instalador. Usar componentes próprios, temas e animação nativa. Não embutir HTML via WebView2, Chromium ou outro navegador.
- **Serviço local — manter Node/Express durante a migração.** Ele continua como único dono dos dados, revisões, backups e pareamento. Usar um cliente HTTP tipado no desktop e manter os contratos atuais. Avaliar uma futura migração para .NET ou Go somente com evidência de benefício operacional.
- **Celular — manter a interface web atual.** A janela nativa abre o painel de conexão, gera o QR, aprova e revoga aparelhos. O telefone usa o próprio navegador, sem instalar um app, e depende de o serviço no PC estar acessível.
- **Identidade da suíte — compartilhar especificações.** Definir cores, tipografia, espaçamento, ícones, estados e durações em tokens exportáveis para XAML e CSS. A identidade Nocturne do Krono pode coexistir com o tema do Routine. Depois da migração, prototipar uma visão Hoje com próximos treinos e blocos de foco via integração explícita, mantendo os bancos separados.

## Plano de execução

1. **Congelar contratos e medir a versão atual.** Mapear o fluxo desktop, painel de celular, dados, atualizações e desinstalação. Criar bancos fictícios de versões anteriores para regressão. Medir memória do conjunto de processos atribuídos ao app, CPU em repouso, tempo até interação e fluidez, com o mesmo PC, banco e cenários. Registrar partidas frias e quentes.
2. **Prototipar um fluxo nativo completo.** Implementar Visão geral → iniciar treino → séries/descanso → revisão. Exercícios por repetição exigem confirmação manual. Cronômetros usam uma referência monotônica e recalculam o tempo ao retomar. Testar escala de tela, teclado, foco e movimento reduzido. Decidir como portar o visual dos banners só depois de comparar custo e qualidade com a linha de base.
3. **Portar as demais telas e a janela.** Implementar calendário/ciclos, editor de treinos, diário, evolução, relatórios, dados, configurações e celular. Preservar rascunhos e alterações pendentes durante falhas. Ligar o ciclo de vida da janela ao serviço, com inicialização sem duplicatas, tratamento de conflito de porta, parada limpa e continuidade no modo somente celular. Consolidar ou aposentar os caminhos do launcher antigo conforme sua função esteja coberta.
4. **Manter a conexão móvel.** Validar QR temporário, aprovação, sessões, revogação e reconexão, inclusive com dois aparelhos e alterações simultâneas. Verificar que só a interface local pode administrar o pareamento. O transporte atual é HTTP na rede local. HTTPS e a confiança nos certificados são uma decisão separada e precisam de validação própria.
5. **Migrar instalador e desinstalador.** Usar interface nativa com o tema da suíte e reaproveitar o mecanismo de instalação onde for seguro. Cobrir atualização sobre a versão instalada, instalação limpa, cancelamento, reparo, desinstalação com retenção padrão de dados e falhas durante a troca de arquivos. Preservar os caminhos de dados e backups. Qualquer mudança de formato exige migração testada e estratégia de recuperação.
6. **Remover a dependência e validar o pacote.** Depois da substituição dos fluxos, retirar referências NuGet, código, prévias, downloads, verificações de pré-requisito e arquivos de empacotamento exclusivos do motor antigo. Revisar documentação, CI e testes. Inspecionar o instalador, o conteúdo instalado e os processos em execução.

## Inventário inicial para o agente

- Desktop: `desktop/App.cs`, `desktop/RoutineDesktop.csproj` e `desktop/controller/launcher.ps1`.
- Instalador: `installer/Routine.Setup.csproj`, `installer/WebSetupWindow.cs`, `installer/WebSetupOperations.cs`, `installer/SetupWindow.xaml.cs`, `installer/WindowsIntegration.cs` e `installer/preview/`.
- Distribuição e testes: `scripts/build-install-payload.ps1`, `scripts/build-installer-preview.ps1`, `scripts/measure-runtime.js`, `installer/tests/` e os fluxos em `.github/`. Confirmar as referências com uma busca no repositório antes de excluir.
- Mobile e dados: `public/`, `server.js` e `lib/` continuam sendo a base de compatibilidade. Preservar o conteúdo web necessário ao celular mesmo após retirar a interface web do desktop e do instalador.

## Critérios de entrega

- Instalar, abrir, usar, atualizar e desinstalar em Windows descartável sem WebView2 disponível, sem baixar o runtime e sem iniciar processos de navegador pelo desktop do Routine.
- Confirmar que não há dependência direta ou transitiva de WebView2 no pacote nem no código distribuído. Menções históricas na documentação podem permanecer.
- Validar importação e recuperação de registros antigos, backups, concorrência desktop/celular, timer, revisão de séries e revogação. Usar dados fictícios em testes automatizados e testar o fluxo de QR em celulares físicos.
- Comparar consumo e responsividade antes/depois com método reproduzível. Confirmar que a migração reduz o custo observado no PC antes de substituir a build estável.
- Conferir layout e animações em diferentes escalas do Windows e validar o redesenho com uma prévia funcional.

Começar pela linha de base e pelo protótipo nativo de treino. O primeiro ponto de decisão é a comparação de desempenho, fidelidade visual e custo de portar as telas restantes.
