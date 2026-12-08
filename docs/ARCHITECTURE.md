# Arquitetura e limites

Referência: **fontes locais para v1.1**, revisada em 29/11/2026; release pública atual 1.0.1. Evoluções propostas estão no [roadmap](ROADMAP.md).

## Componentes

| Local                       | Responsabilidade                                                                                             |
| --------------------------- | ------------------------------------------------------------------------------------------------------------ |
| `public/`                   | Interface compartilhada: navegador, mobile e WebView2; treino, diário, relatórios, sincronização e movimento |
| `server.js` e `lib/`        | API Express, persistência, revisões, backups, recursos estáticos e proteções de rede                         |
| `public/scene/` e `assets/` | Cenas gráficas e recursos; editar fontes, não bundles gerados                                                |
| `desktop/`                  | Host Windows e controller do serviço, janela e recuperação                                                   |
| `installer/`                | Host nativo, interface HTML/WebView2, mecanismo de arquivos e integração Windows                             |
| `scripts/` e `test/`        | Compilação, empacotamento e testes com fixtures                                                              |

## Uso e dados

O executável instalado inicia o serviço local e abre a interface. O celular acessa esse serviço pelo endereço/QR Code na rede privada. O PC precisa estar ligado e acessível; não há necessidade de launcher separado no fluxo normal.

Banco, backups e runtime ficam em `%LOCALAPPDATA%\Routine`, separados do programa/repositório. `ROUTINE_DB` permite banco alternativo para testes. Recuperação e alterações pendentes no navegador não constituem uma edição autônoma completa.

Salvamentos usam revisões para detectar conflitos. Importação/restauração requer confirmação. Copiar relatório para IA usa a área de transferência, sem envio automático a provedor.

## Fronteiras de confiança

- Host/origem não autentica aparelhos. A v1.0 não deve ser exposta à internet ou tratada como serviço multiusuário.
- Nos fontes da v1.1, o QR temporário inicia um pedido que exige aprovação local. `lib/access.js` protege as APIs e mantém sessões por hash; `public/access.js` só carrega o app depois da autorização. A v1.0.1 distribuída ainda usa o fluxo anterior.
- A ponte do instalador recebe comandos restritos da interface local confiável. Conteúdo externo não pode ganhar acesso a operações nativas.
- Setup valida o payload e separa programa de registros. Atualização/reparo depende da execução do instalador; consulta automática ainda é proposta.

Leia [SECURITY.md](../SECURITY.md) antes de alterar rede, ponte nativa ou caminhos de arquivos.

## Contratos para evoluir

1. **Histórico:** editar o plano não reinterpreta sessões concluídas. Novos editores devem preservar os valores usados no treino.
2. **Formato:** mudanças estruturais exigem versão, migração testada, backup e tratamento de incompatibilidade. Rollback do executável não implica rollback do banco.
3. **Sincronização:** conflitos não podem virar sobrescrita silenciosa; estados pendentes continuam compreensíveis após reinício.
4. **Gráficos:** UI transitória não duplica iframe/canvas, reinicia engines sem necessidade ou vaza contextos.
5. **Distribuição:** recursos e licenças acompanham o pacote; registros e pesquisas privadas ficam fora dele.

## Decisões abertas

Pareamento com expiração, autenticação, limites e revogação está implementado localmente. O transporte continua HTTP sem criptografia; HTTPS e proteção contra redes hostis ainda exigem um desenho próprio. Autonomia mobile exige definir HTTPS, cache, armazenamento, migrações e sincronização entre origens. Exigem protótipos; Rust, Flutter e nuvem não são requisitos aprovados.

## Fluxo de autorização na v1.1

`localhost → convite5min → pedido no celular → comparação de código → decisão no PC → claim curto → cookie30dias`. Convites/claims ficam em RAM. Somente emissão e remoção alteram `.runtime/access.json`, com arquivo temporário/renomeação e fila própria; polling não grava. Sem cadastro válido, a inicialização falha fechada. O shell e recursos estáticos são públicos, mas o cliente não inicia a interface de registros sem autorização. Requisições de escrita enfileiradas verificam novamente a sessão antes de executar.

O painel nativo legado de celular mantém endereços úteis para aparelhos já autorizados, mas encaminha novos pareamentos à interface integrada. Não mantém um segundo fluxo de QR sem proteção.
