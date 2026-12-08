# Segurança

Referência dos **fontes locais em preparação para a v1.1**, atualizada em 29/11/2026. O instalador público 1.0.1 ainda não inclui o pareamento descrito aqui. Não é um serviço multiusuário ou pronto para exposição à internet.

## Acesso pelo celular

O PC aberto por `localhost`, `127.0.0.1` ou `::1`, com conexão realmente vinda de loopback, administra o acesso. Host/origem e IP encaminhado não substituem essa verificação; `X-Forwarded-For` não concede privilégio.

1. O PC gera convite aleatório com 256 bits, válido por 5 minutos e um pedido. Novo convite invalida o anterior.
2. O celular recebe o segredo no fragmento `#pair=...`; a entrada remove esse fragmento antes de fazer requisições. O segredo é enviado no corpo da solicitação, nunca em query string.
3. A pessoa compara o código de seis dígitos nas duas telas e autoriza no PC. O código é confirmação visual, não uma senha que permita entrar sozinho.
4. O servidor persiste a autorização antes de emitir cookie `HttpOnly`, `SameSite=Strict`, com prazo absoluto de até 30 dias. O arquivo guarda o hash do token, não o token reutilizável.

Dados, backups, presença e eventos exigem autorização. Gestão de aparelhos e geração de QR ficam restritas ao PC local. Sem autorização, a página não inicia o app nem lê o cache de registros. A saúde pública informa apenas nome/versão; os detalhes do controller ficam locais.

Há limites de tentativas e de aparelhos/pedidos. Consultas e presença ficam em memória, sem regravar o cadastro a cada polling. Convites e claims são temporários; reiniciar o servidor exige gerar outro convite para pedidos ainda não concluídos. Autorizações concluídas sobrevivem ao reinício até expirar ou ser removidas.

## Revogação e dados locais

Remover um aparelho encerra seu canal de eventos e bloqueia novas requisições, inclusive escritas ainda enfileiradas. Uma gravação já em execução pode terminar; revogação não desfaz commits concluídos.

A interface oculta o app, preserva rascunhos/outbox e pausa a sessão de treino ao receber perda de acesso. Reautorizar permite recuperar/revisar esse preenchimento. **Revogação não apaga dados já guardados no navegador do aparelho** nem impede que seu proprietário inspecione arquivos locais. Não compartilhe aparelhos desbloqueados com pessoas em quem não confia.

## Transporte e rede

O servidor atual usa **HTTP na rede local, sem criptografia de transporte**. Pareamento reduz acesso indevido direto; não protege contra interceptação ou alteração de tráfego por alguém que controle a rede. Cookie `Secure` só é emitido quando a conexão recebida pelo servidor é TLS; `HttpOnly` e `SameSite` não substituem HTTPS.

Use rede privada confiável. Não encaminhe portas, não exponha túneis e não coloque um proxy público que reescreva Host para localhost: isso pode destruir a fronteira de confiança do acesso local. `ROUTINE_ALLOWED_HOSTS` permite um hostname, não autentica usuários e não habilita HTTPS. A aplicação não confia em headers de proxy para conceder acesso.

HTTPS com configuração/certificados adequados permanece uma etapa de transporte futura. Não há instrução para ignorar avisos de certificado ou desativar proteções do navegador. Consulte [arquitetura](docs/ARCHITECTURE.md).

## Armazenamento e recuperação

Não publique `database.json`, `backups/`, `.runtime/`, `.env`, perfis, convites ou diagnósticos pessoais. `.runtime/access.json` contém hashes e nomes dos aparelhos, separados dos registros; não faz parte do backup exportado do banco. Tokens temporários não entram em logs ou diagnósticos do Routine.

Se o cadastro de autorizações estiver corrompido ou ilegível, o servidor recusa a inicialização com `R-AUTH-006` e preserva o arquivo. Recuperação manual: com o Routine encerrado, um administrador local pode guardar uma cópia e renomear **somente** `.runtime/access.json`. A próxima inicialização começa sem aparelhos autorizados e exige novo pareamento. Não apague o banco, backups ou todo o perfil para resolver esse erro. Essa ação não é feita automaticamente.

Backups no mesmo PC não substituem uma cópia em outro local. Salvamentos usam revisões; restaurações exigem prévia e confirmação.

## Reportar um problema

Use o canal privado de segurança do GitHub, se habilitado. Caso contrário, abra uma issue solicitando um canal privado, sem detalhes de exploração ou dados pessoais. Informe versão, plataforma e código do erro, sem cookies, convites, claims ou banco completo.

## Referências de implementação

[OWASP: gerenciamento de sessões](https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html) e [proteção contra CSRF](https://cheatsheetseries.owasp.org/cheatsheets/Cross-Site_Request_Forgery_Prevention_Cheat_Sheet.html). São referências para os mecanismos adotados, não uma certificação ou auditoria externa do Routine.
