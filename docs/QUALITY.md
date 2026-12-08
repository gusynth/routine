# Qualidade e critérios de entrega

Plano atualizado em 17/11/2026. Descreve verificações das próximas entregas, não uma declaração de que todos os ambientes já passaram.

Atualização de escopo em **28/11/2026**: concentrar as entregas do roadmap na futura **v1.1**, começando por estabilidade e mobile. **Não gerar instalador em nenhuma etapa.** A matriz de distribuição abaixo fica registrada para depois; esta rodada valida fontes e recursos web, sem instalar/desinstalar o produto.

## Matriz mínima

| Área          | Cenários                                                                                                                    |
| ------------- | --------------------------------------------------------------------------------------------------------------------------- |
| Desktop       | Janela normal/maximizada, menu, navegação, fechamento e retomada do serviço                                                 |
| Mobile físico | Android/iOS quando disponíveis; toque, teclado, orientação, voltar à aba, Wi-Fi interrompido e PC desligado                 |
| Treino        | Repetições manuais, tempo/descanso, pausa, reinício confirmado, pular, desfazer, encerrar e revisão                         |
| Diário        | Salvar/finalizar sem flicker, recuperação, favoritos/reutilização, datas e feedback                                         |
| Relatórios    | Dia/semana/mês, vazio/período longo, paginação, expansão, troca suave e cópia integral                                      |
| Dados         | Conflito, importação inválida, restauração confirmada, backup e falha de escrita                                            |
| Visual        | Transições ida/volta, foco, movimento reduzido, texto ampliado, cenas após resize/retomada e overflow                       |
| Instalador    | Instalar, atualizar, reparar, versão inferior, cancelar, bloqueio de arquivos, WebView2 ausente e remoção com/sem registros |

Emulação não substitui GPU, áudio, Bluetooth e energia em aparelhos físicos. Testar som com/sem música e registrar limitações; não prometer execução com tela bloqueada sem evidência.

## Desempenho sem regressão estética

Registrar versão, aparelho, escala/resolução, cenário, ferramenta, repetições, tempo até interação, resposta das ações, frame time e memória. Comparar antes/depois no mesmo cenário, incluindo aquecimento e retorno à aba.

Metas iniciais de projeto, **não resultados medidos**: UI próxima de 60 fps quando o aparelho permitir, feedback imediato e cenas mobile com cadência estável no perfil leve. Definir limites por aparelho na etapa 0. Médias de FPS não devem esconder travamentos; percentuais exigem evidência.

Priorizar DOM, carregamento sob demanda, cache e limpeza de listeners/contextos. Não remover animações aprovadas, aumentar ruído, estourar cores ou baixar resolução perceptivelmente para melhorar números. Mudanças visuais passam por revisão própria.

O diagnóstico local agora informa `performance.readyMs` (tempo desde a navegação até a interface com dados ficar preparada), `performance.paints` (contagem/última/máxima duração da construção síncrona por tela) e `performance.longTasks` (tarefas longas da página principal, quando o navegador suporta). Construção síncrona não mede paint visual, GPU ou INP. Tarefas longas seguem o escopo exposto pelo navegador e não isolam custo de GPU ou de cada iframe; compare também as métricas gráficas existentes. Se a API não existir, `supported: false` significa indisponibilidade, não ausência comprovada de travamentos. Tudo fica em memória; copiar diagnóstico continua sendo escolha explícita.

## Pareamento — verificação local em 29/11/2026

117 testes Node aprovados, suíte PowerShell do controller aprovada e empacotamento dos fontes reproduzível verificado. Cenários novos incluem convite expirado/reutilizado, aprovação, cookie, reinício, revogação de eventos e escritas enfileiradas, limites, origem/Host, cadastro inválido e preservação de rascunho ao perder acesso. A interface de solicitação, aprovação e revogação foi conferida em navegador isolado, incluindo viewport de 390 × 844, sem acessar o Edge pessoal.

HTTP permanece sem criptografia. Áudio/Bluetooth, energia, teclado e retomada em celulares físicos continuam pendentes. Não houve geração de instalador nem publicação desta etapa.

## Dados e ambientes

Somente fixtures, banco descartável (`ROUTINE_DB`) e `PORT` alternativo quando necessário. Instalação/remoção em ambiente descartável autorizado; não desligar políticas para forçar execução.

Migrações: banco anterior, atual, inválido e versão futura; backup, interrupção e recuperação. Exclusão de registros permanece separada da remoção do programa, com confirmação explícita.

## Critérios de saída

- Executar verificações relevantes de [DEVELOPMENT.md](DEVELOPMENT.md).
- Registrar ambiente, passos, esperado/observado, erro e resultado da correção, com capturas fictícias.
- Não liberar com perda de dados, acesso indevido conhecido, fluxo principal bloqueado ou regressão visual reproduzível sem resolução.
- Declarar testes não executados. O bloqueio por App Control no Sandbox continua lacuna, não aprovação.
- Atualizar docs. Somente entregas reais entram no [changelog](../CHANGELOG.md); propostas ficam no [roadmap](ROADMAP.md).

Commit, publicação e envio ao GitHub são ações separadas do trabalho local, dependentes da autorização da sessão.
