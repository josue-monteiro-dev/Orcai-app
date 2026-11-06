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

Listas têm limite de 500 registros. Pix real, gateway de pagamento, assinatura eletrônica, WhatsApp API e planos de assinatura estão fora deste MVP.

O Compose é local, não uma implantação de produção. Publicar requer domínio/TLS, segredos, backup e configuração da topologia.

A organização principal do código está separada por responsabilidade: endpoints HTTP em `backend/src/Orcai.Api/Endpoints`, serviços em `backend/src/Orcai.Infrastructure/Services`, entidades em arquivos individuais dentro de `backend/src/Orcai.Domain` e assets da marca em `frontend/public/brand`.

Fontes do PDF: Noto Sans, licença em `backend/src/Orcai.Api/Fonts/LICENSE.txt`.

Referências técnicas: [JWT no ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-jwt-bearer-authentication?view=aspnetcore-10.0), [Npgsql EF Core](https://www.npgsql.org/efcore/release-notes/10.0.html) e [PDFsharp/MigraDoc](https://docs.pdfsharp.net/).
