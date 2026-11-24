# Orçaí

**Crie. Envie. Aprove. Receba.** · JKLG Labs

SaaS de orçamentos para autônomos, prestadores de serviços e pequenas empresas.

## O que já funciona

- Cadastro, login e perfil da empresa com isolamento de dados.
- Clientes e catálogo de produtos/serviços.
- Orçamentos com itens, descontos, numeração, filtros, edição de rascunho e duplicação.
- Link público, aprovação/recusa, validade e compartilhamento por WhatsApp.
- PDF com identidade da empresa, valores e paginação.
- Cobrança de orçamento aprovado, vencimento e baixa manual.
- Dashboard com indicadores reais.
- CRM: funil de oportunidades movido pelos orçamentos, próximas ações, alertas e reativação.
- Agenda semanal com conflito de horário.
- Conversas: histórico por cliente e envio assistido pelo WhatsApp.
- Notificações no app: orçamento aberto/respondido, cobrança vencida, ação vencida e compromisso próximo.
- Interface responsiva e navegação móvel.

Stack: .NET 10, ASP.NET Core, EF Core, PostgreSQL, FluentValidation, JWT, xUnit, React, TypeScript, Vite, Material UI, Router, TanStack Query, Hook Form e Zod.

## Rodar localmente

Com Docker Desktop ativo, execute na raiz:

```powershell
./scripts/setup.ps1
docker compose up --build -d
```

O script gera senhas aleatórias em `.env`, ignorado pelo Git, sem sobrescrever valores existentes. A migração executa antes da API.

- Aplicação: http://localhost:8080
- API: http://localhost:5080
- OpenAPI: http://localhost:5080/openapi/v1.json
- Saúde do processo: http://localhost:5080/health/live
- Conexão com banco: http://localhost:5080/health/ready

Crie sua conta em **Comece agora**, com senha de pelo menos 12 caracteres.

Para experimentar:
1. Cadastre um cliente e um serviço.
2. Crie um orçamento; revise os itens e descontos.
3. Clique em **Enviar / compartilhar**.
4. Abra o link em outra aba ou janela anônima e aprove.
5. Volte ao orçamento; o estado atualiza automaticamente em até 15 segundos.
6. Gere a cobrança, escolha o vencimento e registre o recebimento.
7. Confira os indicadores.

O WhatsApp abre uma mensagem pronta; você confirma o envio. Pagamentos são registrados manualmente.

```powershell
docker compose logs --tail 100 api migrate
docker compose stop
```

O volume preserva os dados. As portas são locais (127.0.0.1). Um link localhost não abre este sistema no celular de outra pessoa.

## Desenvolvimento

Requisitos: .NET SDK 10, Node.js 20.19+ ou 22.12+ e PostgreSQL.

```powershell
./scripts/setup.ps1
docker compose up -d postgres
./scripts/run-api.ps1
```

Em outro terminal:

```powershell
cd frontend
npm ci
npm run dev
```

Abra http://localhost:5173. O Vite encaminha `/api` à porta 5080. Pare o container da API se for usar a API local na mesma porta.

## Testar

```powershell
dotnet test backend/Orcai.slnx
dotnet tool restore
dotnet ef migrations has-pending-model-changes --project backend/src/Orcai.Infrastructure --startup-project backend/src/Orcai.Api

cd frontend
npm ci
npm run build
npm run lint
npx playwright install chromium
npm run test:e2e
```

Testes HTTP usam SQLite em memória; a suíte padrão do navegador usa fixtures.

Para testar com PostgreSQL e containers reais:

```powershell
$env:ORCAI_LIVE_URL = 'http://localhost:8080'
npm run test:e2e
Remove-Item Env:ORCAI_LIVE_URL
```

A suíte real verifica cadastro, catálogo, edição do orçamento, PDF, aprovação pública, cobrança, baixa, dashboard e concorrência. Cria contas sintéticas em `orcai.test`.

## Decisões e limitações

Veja [o plano e estado da implementação](docs/IMPLEMENTATION_PLAN.md) e [a especificação original](docs/SPECIFICATION.md).

O token JWT dura 30 minutos e fica em memória. A sessão é renovada automaticamente por até 30 dias usando um refresh token rotativo em cookie HttpOnly, sem expor esse token ao JavaScript; o logout o revoga. Recuperação de senha e verificação de e-mail ainda precisam ser implementadas antes da abertura a clientes.

Listas têm limite de 500 registros. Assinatura eletrônica de orçamentos e Pix nas cobranças dos clientes do usuário estão fora deste MVP.

## Teste grátis e assinatura (Asaas)

Toda conta nova ganha 7 dias de teste no plano Essencial. Quando o teste (ou o período pago, mais 3 dias de tolerância) acaba, a conta continua acessível para leitura, mas criar e enviar retorna HTTP 402 até o pagamento. Contas criadas antes do teste existir ficam sem prazo. No admin, em Usuários, dá para dar mais 7 dias de teste ou liberar uma conta sem prazo.

A assinatura usa o checkout hospedado do Asaas, na conta Asaas do próprio Orçaí: cartão com recorrência mensal ou Pix de um mês por vez. Os dados do cartão e do pagador são digitados no Asaas e nunca chegam ao Orçaí. Cada pagamento é relido na API do Asaas e conferido (valor, forma, pagador e recorrência) antes de liberar o acesso.

Configuração (seção `Asaas`, no Azure como `Asaas__*`):

- `Asaas:Enabled` e `Asaas:Environment` (`Sandbox` ou `Live`): parâmetros `asaasEnabled` e `asaasEnvironment` do Bicep (padrão: ligado, `Live`).
- `Asaas:ApiKey`: referência ao segredo `asaas-api-key` do Key Vault do Orçaí (`kv-orcai-dev-c691`, no grupo `rg-orcai-dev-c691`).
- `Asaas:WebhookToken`: referência ao segredo `asaas-webhook-token`, no mesmo Key Vault.
- `Asaas:CheckoutAmountOverride`: opcional, só no Sandbox, para testar com um valor baixo (ex.: `5.00`).
- `Asaas:PortalUrl`: opcional; por padrão o retorno do pagamento usa `Frontend:Origin`, que precisa ser HTTPS público.

Nenhum valor secreto passa pelo deploy: a API lê os dois segredos com a identidade gerenciada, e o módulo `infra/modules/key-vault.bicep` cria o cofre e dá a ela o papel *Key Vault Secrets User* nele (e *Key Vault Secrets Officer* ao `entraAdminObjectId`, para gravar os segredos). Os valores são gravados à parte, por exemplo `az keyvault secret set --vault-name kv-orcai-dev-c691 --name asaas-api-key --file <arquivo>`. Depois de trocar um segredo, reinicie a API para ela reler a referência.

No painel do Asaas, em Integrações > Webhooks, crie um webhook apontando para `https://<api-do-orcai>/api/webhooks/asaas`, com o valor do segredo `asaas-webhook-token` como token de autenticação e os eventos de cobrança (`PAYMENT_*`), checkout (`CHECKOUT_*`) e assinatura (`SUBSCRIPTION_*`).

## E-mail

No Azure, a API envia pelo Azure Communication Services (`acs-orcai-dev-c691`, módulo `infra/modules/communication.bicep`), entrando com a identidade gerenciada: não há senha nem chave guardada. O remetente é o domínio gerenciado pelo Azure (`DoNotReply@<id>.azurecomm.net`) e as respostas vão para `Email:ReplyTo` (`useapporcai@outlook.com`). Para remetente com domínio próprio, vincule um domínio personalizado ao serviço de e-mail e troque `Email:From`.

- `Email:AcsEndpoint`: quando preenchido, usa o ACS. Sem ele, usa SMTP (`Email:Host`, `Port`, `From`, `UserName`, `Password`, `EnableSsl`) e, em desenvolvimento sem `Email:Host`, só escreve o e-mail no log.
- Contas pessoais do Outlook.com recusam login SMTP com senha (`535 5.7.139 SmtpClientAuthentication is disabled`), por isso não servem como SMTP.

## Cobrança no link do orçamento (Asaas, subcontas)

O cliente final paga um orçamento aprovado no Pix ou no cartão pelo próprio link. Funciona assim:

- Em Configurações, a empresa abre uma subconta Asaas em seu nome, sob a conta da plataforma, e envia os documentos pelo link que o Asaas devolve.
- O pagamento usa o checkout hospedado do Asaas, com *split*: o valor líquido, depois da taxa do Asaas, vai para a carteira da empresa.
- A plataforma fica com `PaymentFeePercent` (Administração > Plataforma, de 0 a 20%, padrão 0).
- O webhook marca a cobrança do orçamento como paga. Um estorno ou contestação reabre a cobrança.

Fica desligado até `Asaas:QuotePaymentsEnabled=true` (`Asaas__QuotePaymentsEnabled` no Azure). Teste antes no Sandbox: no `Live`, cada cadastro cria uma subconta real. A chave da subconta é guardada criptografada com `Security:TokenEncryptionKey`.

## Publicar (Azure)

**Normalmente, pelo GitHub Actions** ([.github/workflows/ci-cd.yml](.github/workflows/ci-cd.yml)):

- Todo push e pull request roda os testes: backend; lint, build e testes de navegador do frontend.
- Só um push na `main`, com os testes passando, publica. Ele usa [scripts/ci-deploy.sh](scripts/ci-deploy.sh), com os mesmos passos e a mesma volta automática do script local.
- O job usa o ambiente `production` do GitHub, liberado só para a `main`.
- Ele entra no Azure sem senha, por credencial federada (OIDC), com a identidade `github-orcai-deploy`. Essa identidade é *Contributor* em `rg-orcai-dev-c691` e membro do papel `orcai_owner` no PostgreSQL.
- Enquanto migra, o runner libera o próprio IP no firewall e remove em seguida.
- As variáveis do ambiente são `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`, `PG_DEPLOY_USER` e `GOOGLE_CLIENT_ID`. São só identificadores, sem segredos.

As tabelas pertencem ao papel de grupo `orcai_owner`. As migrações rodam como ele (`Options=-c role=orcai_owner`), e as permissões padrão dele dão à API leitura e escrita nas tabelas novas.

**Manualmente**, se o GitHub estiver indisponível, use `scripts/deploy.ps1`, com `az login` feito e o seu IP liberado no firewall do PostgreSQL:

```powershell
./scripts/deploy.ps1                         # gera as imagens, migra, troca a API e o site
./scripts/deploy.ps1 -Tag 20261110-1 -Only api
./scripts/deploy.ps1 -Tag 20261110-1 -SkipBuild   # retoma com imagens já geradas
```

O script:

1. gera as imagens com a versão no `/health/live` da API e no `/version.txt` do site;
2. aplica as migrações com o seu login Entra;
3. troca cada aplicação e espera a versão nova responder.

Se a versão nova não responder em 10 minutos, ele volta para a imagem anterior.

No Azure a API não migra ao subir (`Database__MigrateOnStartup=false`), porque o usuário de banco dela não é dono das tabelas. Por isso, toda migração precisa ser compatível com a versão que ainda está rodando: adicione, não renomeie nem apague.

## E-mail

Lembretes do teste grátis, aviso de cartão recusado, prêmio de indicação e recuperação de senha saem por SMTP: `Email:Host`, `Email:Port` (587), `Email:UserName`, `Email:Password` e `Email:From`. Sem SMTP nada é enviado nem marcado como enviado, e os lembretes saem quando ele for configurado. Contas pessoais do Outlook.com/Hotmail não aceitam mais SMTP com senha.

O Compose é local, não uma implantação de produção.

A organização principal do código está separada por responsabilidade: endpoints HTTP em `backend/src/Orcai.Api/Endpoints`, serviços em `backend/src/Orcai.Infrastructure/Services`, entidades em arquivos individuais dentro de `backend/src/Orcai.Domain` e assets da marca em `frontend/public/brand`.

Fontes do PDF: Noto Sans, licença em `backend/src/Orcai.Api/Fonts/LICENSE.txt`.

Referências técnicas: [JWT no ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-jwt-bearer-authentication?view=aspnetcore-10.0), [Npgsql EF Core](https://www.npgsql.org/efcore/release-notes/10.0.html) e [PDFsharp/MigraDoc](https://docs.pdfsharp.net/).
