# Design do Routine

Especificação própria revisada em **17/11/2026**. Descreve a base aprovada da v1.0 e regras para evoluí-la. Funcionalidades futuras estão no [roadmap](docs/ROADMAP.md).

## Identidade

Um espaço pessoal de treino: escuro, preciso, tátil e confortável no celular. A referência Raycast orienta profundidade, contraste e acabamento; a identidade é do Routine. Não reproduzir marcas ou textos de terceiros como recursos do produto.

Usar o símbolo e a wordmark oficiais, preservando desenho, proporção e espaçamento. Slogan: **Seu ritmo. Sua evolução.** O glitch RGB aprovado é um acento breve, sem comprometer a leitura. Preservar o banner aprovado do README e os recursos compartilhados entre prévia e instalador real.

## Tokens atuais

Valores de `public/routine.css`; o código é a referência exata em execução. Atualizar este documento quando mudar a base visual.

| Papel                        | Valor                                         |
| ---------------------------- | --------------------------------------------- |
| Fundo / superfície / elevado | `#090a0c` / `#111214` / `#18191c`             |
| Hover                        | `#202125`                                     |
| Texto / secundário           | `#f4f4f6` / `#a1a1aa`                         |
| Acento                       | `#a6afff`                                     |
| Atenção / sucesso / erro     | `#e9c48d` / `#a4d6bb` / `#f2a4aa`             |
| Borda / borda forte          | `#ffffff12` / `#ffffff26`                     |
| Raio painel / controle       | `16px` / `10px`                               |
| Intervalo ações / seções     | `12px` / `24px`                               |
| Fonte                        | Inter local; fallback `system-ui, sans-serif` |

Ação principal clara, secundária discreta e destruição identificada por texto e cor. Cor nunca é o único sinal. Não esticar fontes nem converter texto de interface em imagem para esconder problemas de renderização.

## Layout e componentes

- Ocupar a largura útil com respiros consistentes, sem coluna vazia sem função. Cards de alturas diferentes não devem afastar conteúdos relacionados.
- Barra lateral com ícones estáveis ao recolher/expandir. Preservar estado e cenas ao alterar layout.
- Mobile em uma coluna, com safe areas e teclado previstos. Meta de projeto: área acionável mínima de 44 × 44 CSS px, mesmo para ícone pequeno.
- Seletores, calendários, confirmações, botões e scroll formam um sistema. Controles próprios mantêm semântica, rótulos, teclado e foco visível.
- Não esmagar rótulos para caber: reorganizar o grupo. Um CTA principal por contexto; ações raras em menu compreensível.
- Modais cabem em telas pequenas, mantêm ações acessíveis, gerenciam foco e o devolvem ao fechar. Scroll interno apenas quando necessário.

## Movimento

CSS atual: página **560 ms**, painel **420 ms**, controle **180 ms**, curva `cubic-bezier(0.16,1,0.3,1)`. O helper `public/motion.js` usa por padrão **420 ms** e `cubic-bezier(.22,1,.36,1)`. Evitar animações duplicadas sobre o mesmo elemento.

- Abertura e fechamento recebem acabamento equivalente. Interromper/inverter não pode causar salto, flash ou camada fantasma.
- Trocas de aba, relatório e estado mantêm uma base estável. Salvar não remonta toda a página. Cronômetros não recebem transições por segundo.
- Feedback começa no toque; a duração visual não deve bloquear a ação.
- Respeitar a preferência do app e `prefers-reduced-motion`, preservando informações e funções.

## Cenas, vidro e blur

Manter barras diagonais metálicas, transição lenta de luz, logo com vidro/profundidade, ruído controlado e interação localizada. Não adicionar bola de luz no cursor, mover a marca inteira ou recolorir toda a cena em cada movimento.

Banners de treino compartilham linguagem e animação com paletas distintas. A cena de constância mantém sua composição. Resize, menu e retomada não devem revelar placeholders; recuperação/fallback precisam ser intencionais e diagnosticáveis.

A passagem para títulos e contagem de treinos usa blur que aumenta e dissolve suavemente, preservando luminosidade e opacidade naturais. Não substituir por degradê preto. Texto, controles e foco permanecem nítidos sobre a composição.

No mobile, medir e otimizar sem descaracterizar. Evitar filtros de tela inteira, backdrop sobreposto e cenas simultâneas desnecessárias. Pausar fora de tela não pode impedir retomada ao voltar.

## Conteúdo e confiança

Tom direto e acolhedor, sem prometer resultados físicos. Explicar armazenamento local, sincronização, backups e celular para leigos. Erros trazem próximo passo e código quando aplicável.

Reiniciar, encerrar, excluir e restaurar deixam consequências claras. Repetições são manuais; segundos podem avançar automaticamente. Relatórios apresentam resumo antes dos detalhes. IA é cópia opcional de anotações, sem substituir profissionais de saúde.

## Revisão de cada entrega

Comparar desktop/mobile com fixtures: início, vazio, carregamento, sucesso, erro, teclado, toque, movimento reduzido, abrir/fechar e voltar. Verificar foco, contraste, texto ampliado, overflow e continuidade das cenas. Instalador: escalas 100/125/150/200% e baixa altura de janela. Interface HTML/WebView2 compartilhada; não redesenhar a mesma tela em WPF.

Critérios de desempenho e evidência: [QUALITY.md](docs/QUALITY.md).

## Pareamento — preparação da v1.1

Entrada isolada em card central com marca oficial; nome do aparelho, seis dígitos legíveis e estado de espera com anúncio acessível. O PC gera convite e confirma explicitamente; recusar/remover preserva os registros e explica a consequência. Lista de aparelhos só repinta quando o conteúdo visível muda, sem animar cada heartbeat. A tela bloqueada oculta shell, modal, toast e camadas de saída antigas. Não sugerir criptografia, nuvem ou cadastro de conta quando o fluxo usa apenas HTTP na rede local.
