# Roadmap de grandes atualizações

Planejamento revisto em **28/11/2026**, a partir da versão pública **1.0.0**. As etapas serão trabalhadas aos poucos para uma única próxima entrega, a **v1.1**. A numeração abaixo indica ordem de trabalho, não versões separadas. Sem prazo prometido; publicação continua sendo uma decisão posterior.

**Exceção autorizada em 28/11/2026: gerar somente o instalador corretivo 1.0.1 para revisão local do usuário, sem publicar.** Para as demais etapas da v1.1, continua a restrição de não gerar instalador. Trabalhar somente nos fontes, recursos web, documentação e testes locais. Nenhum envio ao GitHub está autorizado nesta rodada. A autonomia mobile permanece pesquisa de viabilidade, sem promessa de entrega independente na v1.1.

O Routine continuará sendo um projeto pessoal para organizar treinos, especialmente calistenia, registrar refeições e acompanhar a própria evolução. Mobile, privacidade e qualidade visual fazem parte de cada etapa.

## Ponto de partida

A v1.0 já oferece treinos editáveis e dias da semana, ciclos, séries por tempo ou repetições, revisão de resultados, diário com rascunhos e reutilização, relatórios compactos com exportação completa, backups, instalador/desinstalador Windows e acesso pelo celular na rede local.

O celular ainda depende do PC para acessar o serviço. Recuperação local e alterações pendentes não equivalem a uma edição independente. Na release pública 1.0.1, o QR apenas abre o endereço. Nos fontes locais da v1.1, já há convite temporário, confirmação no PC e sessão autenticada. Atualizações são reconhecidas ao executar um novo instalador; o app ainda não procura versões sozinho.

## Sequência proposta

| Etapa                                 | Grande entrega                  | Partes menores, em ordem                                                            | Critério de conclusão                                                                    |
| ------------------------------------- | ------------------------------- | ----------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------- |
| **0 · v1.1 / base**                   | Base confiável                  | QA → métricas → correções → regressão de instalação e dados                         | Fluxos críticos reproduzíveis e nenhuma perda de dados nos testes                        |
| **1 · v1.1 / conexão**                | Mobile e conexão de confiança   | Pareamento → aparelhos autorizados → reconexão → ergonomia e áudio                  | Acesso não autorizado bloqueado, revogação efetiva e retomada sem sobrescrita silenciosa |
| **2 · v1.1 / treinos**                | Estúdio de treinos              | Biblioteca pessoal → editor de sequências → modelos → progressões                   | Criar A/B/C/D pelo celular e editar sem reescrever sessões antigas                       |
| **3 · v1.1 / evolução**               | Evolução que faz sentido        | Resumo semanal → gráficos → metas/ciclos → comparações                              | Unidades corretas, contexto e relatórios longos fáceis de navegar                        |
| **4 · v1.1 / diário**                 | Diário mais prático             | Reutilização clara → modelos de refeições → visão semanal → exportação              | Registrar e reutilizar em poucos passos, sem perder rascunhos                            |
| **5 · v1.1 / manutenção**             | Manutenção e dados sem atrito   | Migrações versionadas → restauração → aviso opcional de versão → atualização guiada | Atualizar, reparar e recuperar com registros preservados                                 |
| **6 · pesquisa, sem versão definida** | Routine independente no celular | Viabilidade → armazenamento offline → instalação web → sincronização opcional       | Funcionar sem PC, com recuperação verificada e arquitetura segura validada               |

As etapas 2–4 podem trocar de prioridade conforme o uso real. Segurança vem antes de ampliar acesso; migrações e recuperação vêm antes da autonomia mobile. As proteções de dados necessárias a cada etapa não devem esperar pela etapa 5.

## 0. Estabilizar e medir

- Manter instalação, atualização, reparo e remoção na matriz futura de distribuição. **Não gerar ou executar instaladores nesta rodada.** A instalação manual da v1.0 foi relatada como bem-sucedida; a matriz completa continua pendente, sem bloquear a revisão dos fontes.
- Testar abrir/fechar, uso somente no celular, interrupção do serviço, retomada e conflitos.
- Medir tempo até interação, resposta ao toque, fluidez, memória e recuperação gráfica em desktop e celulares físicos, registrando versão, aparelho e cenário.
- Otimizar DOM, carregamento e tarefas fora de tela. Preservar animações, cores, vidro e transições aprovadas; mudanças perceptíveis exigem revisão visual.
- Automatizar falhas reproduzíveis e habilitar CI quando houver autorização e credenciais adequadas.

### Andamento da etapa 0 — 28/11/2026

- [x] Remover gravações redundantes preservando salvamentos reais e backups.
- [x] Corrigir retomada das cenas após retorno pelo cache do navegador.
- [x] Evitar redimensionamento gráfico fora da tela e varreduras globais de controles em mudanças locais.
- [x] Preservar salvamento com resposta truncada e reagendar falhas transitórias de reconexão.
- [x] Incluir medição local de tarefas longas e construção síncrona das telas, sem gravação periódica.
- [ ] Validar fluidez, áudio e retomada em celulares físicos disponíveis; os testes simulados não substituem essa conferência.
- [ ] Reavaliar gargalos a partir das métricas no aparelho real.

## 1. Mobile e conexão

Andamento em **29/11/2026**: pareamento, sessões, revogação, limites e proteção de APIs implementados e testados localmente. Fluxo visual conferido em navegador isolado. HTTP local continua sem criptografia; não considerar HTTPS concluído. Sem instalador ou publicação desta etapa.

- Projetar pareamento temporário com confirmação no PC, expiração, sessões autenticadas e revogação por aparelho. Proteger API e recursos sensíveis; esconder telas não basta.
- Mostrar conectado, guardado neste aparelho, aguardando envio e conflito. Explicar o que acontece se o PC desligar.
- Revisar seletores próprios, teclado virtual, safe areas, toque, voltar e confirmação de reinício/encerramento.
- Validar som com música, Bluetooth e retorno à aba em aparelhos reais. Não prometer áudio ou temporização confiável com tela bloqueada sem evidência.

## 2. Estúdio de treinos

- Biblioteca pessoal com unidade, instruções, equipamento e alternativas editáveis.
- Editor de ordem, séries, intervalos, blocos e circuitos; reordenação também por botões e teclado.
- Duplicação e modelos, calendário semanal e aviso de sobreposição de dias.
- Organização de progressões/regressões da calistenia e anotações, sem prescrição automática.
- Preservar nomes e valores usados em cada sessão ao editar o plano. Repetições continuam manuais; avanço por tempo somente para exercícios cuja unidade é segundos.

## 3. Evolução e relatórios

- Resumo de constância, sessões e volume, com filtros explícitos e estados vazios úteis.
- Histórico por exercício, separando repetições, segundos e outras unidades futuras.
- Metas pessoais e comparação entre períodos, indicando mudanças de exercício, ciclo ou definição da meta.
- Gráficos leves com alternativa textual. Manter paginação, expansão sob demanda e cópia integral.
- Relatórios opcionais para levar a profissionais ou copiar para IA, sem envio automático ou interpretação clínica.

## 4. Diário alimentar

- Simplificar a diferença entre favoritar refeição, reutilizar e copiar um dia.
- Modelos opcionais e visão semanal, preservando escrita livre, rascunho e confirmação de salvamento.
- Exportação por período sem confundir ausência de registro com ausência de alimentação.
- Fotos ficam como estudo posterior: decidir limites, armazenamento, remoção de metadados e custo dos backups antes de implementar. Dietas e calorias automáticas não integram esta entrega.

## 5. Manutenção e continuidade

- Consolidar versionamento do formato, migrações testadas e backup antes de mudanças estruturais.
- Prévia de importação, compatibilidade e recuperação orientada; nunca restaurar ou apagar silenciosamente.
- Consulta opcional de versões, explicando a conexão com GitHub e sem baixar/executar pacotes automaticamente.
- Atualização guiada com integridade, cancelamento e recuperação em falhas. Preservar o desinstalador próprio e a retenção padrão dos registros.
- Assinatura digital permanece possibilidade futura, não condição imposta para continuar o projeto.

## 6. Autonomia mobile: decidir antes de prometer

A primeira entrega será uma prova pequena: abrir sem PC, salvar offline, fechar/reabrir e recuperar os dados. Só depois decidir a distribuição.

Uma PWA envolve contexto seguro, instalação, cache e atualização de recursos. O HTTP atual da rede local não resolve isso sozinho. Validar também a comunicação entre uma origem HTTPS e o serviço local, sem contornar proteções do navegador. Se a sincronização segura não for viável, a primeira edição autônoma poderá usar importação/exportação explícita.

Contas, nuvem, rede social, APK e reescritas em Rust/Flutter não são requisitos. Uma mudança de tecnologia precisa demonstrar vantagem, manutenção viável e migração dos dados em protótipo.

## Como executar aos poucos

1. Escolher uma única parte e definir cenário, resultado esperado e riscos.
2. Apresentar proposta visual quando a mudança for perceptível, com dados fictícios.
3. Implementar uma fatia completa: vazio, erro, sucesso, ida/volta das animações e movimento reduzido.
4. Validar desktop/mobile, persistência e migrações relevantes; registrar evidências.
5. Atualizar documentação e registrar apenas entregas reais no changelog. Publicação é uma decisão separada.

Referências: [design](../DESIGN.md), [arquitetura](ARCHITECTURE.md), [qualidade](QUALITY.md), [desenvolvimento](DEVELOPMENT.md), [segurança](../SECURITY.md) e [histórico publicado](../CHANGELOG.md).
