# Orçaí — plano e estado da implementação

Orçaí por JKLG Labs · Crie. Envie. Aprove. Receba.

## Estado em 19/09/2026

O fluxo funcional do MVP está implementado: **cliente → orçamento → compartilhamento → aprovação/recusa → cobrança → baixa manual → dashboard**.

A aplicação é local, executada com Docker Compose em http://localhost:8080. Não houve publicação em um serviço externo.

## Etapas implementadas

- [x] Fundação: .NET 10, React/TypeScript, PostgreSQL, migrações, Docker, JWT, cadastro e empresa.
- [x] Clientes e serviços: cadastro, edição, busca, exclusão protegida e desativação de serviço já utilizado.
- [x] Orçamentos: múltiplos itens, catálogo e item avulso, cliente criado dentro do fluxo, descontos, cálculo, visualização, edição de rascunho, duplicação, exclusão e filtros.
- [x] Experiência do cliente: token público aleatório, visualização, aprovação/recusa sem conta, validade, data da resposta e link para WhatsApp.
- [x] PDF: documento com dados da empresa/cliente, logo quando disponível, itens, descontos, totais, observações, status e paginação.
- [x] Cobranças: criação a partir de orçamento aprovado, vencimento escolhido, estados pendente/vencido/pago e registro manual do meio de pagamento.
- [x] Dashboard: valores orçados/aprovados/pendentes/recebidos, quantidade, aprovação, recentes e cobranças pendentes.
- [x] Interface: estados vazios/erro/carregamento, navegação móvel, leitura dos itens em cartões no celular e confirmação das ações irreversíveis.
- [x] Regressão, concorrência no PostgreSQL e PDF de múltiplas páginas verificados.

## Estrutura

- `backend/src/Orcai.Domain`: entidades, enums, cálculo e regras de estado.
- `backend/src/Orcai.Application`: contratos e FluentValidation.
- `backend/src/Orcai.Infrastructure`: DbContext, filtros por empresa, integridade e migrações.
- `backend/src/Orcai.Api/Endpoints`: endpoints HTTP separados por módulo; JWT, resolução de empresa, PDF e tratamento de erros ficam na API.
- `backend/tests/Orcai.Tests`: regras críticas e integração HTTP.
- `frontend/src`: React, Material UI, Router, Query, Hook Form, Zod e módulos de negócio; `frontend/public/brand` contém os assets oficiais da marca.
- `frontend/tests`: jornadas com fixtures e verificações reais contra o Compose.
- `scripts`: configuração e execução locais.
- `docs/SPECIFICATION.md`: especificação original recebida.

## Decisões e regras

### Empresa e autenticação

Uma empresa por proprietário. O subject do JWT identifica o usuário; a empresa é resolvida no banco a cada requisição. BusinessId enviado pelo navegador não autoriza acesso.

Consultas usam filtros globais. Escritas síncronas/assíncronas verificam a empresa, e chaves estrangeiras compostas impedem relações entre empresas diferentes.

Senha com PasswordHasher do ASP.NET Core; JWT assinado, expiração de 30 minutos, emissor e audiência validados. Token apenas em memória: recarregar exige login. Há limite de tentativas em autenticação e rotas públicas.

### Valores, histórico e concorrência

- Descontos são valores absolutos em reais. O desconto de um item incide sobre a linha inteira.
- Subtotal é a soma bruta das linhas. Total subtrai descontos dos itens e desconto adicional.
- Quantidade com até quatro casas decimais; valores monetários com duas.
- Cada linha arredonda para centavos, com ponto médio afastado de zero. A prévia no navegador usa inteiros para acompanhar o cálculo decimal do backend.
- Descrições/preços dos itens são snapshots: alterações posteriores no catálogo não modificam orçamentos.
- Apenas rascunhos podem ser editados/excluídos. Uma proposta enviada pode ser duplicada para receber alterações.
- Número sequencial por empresa, com contador concorrente e repetição limitada ao encontrar disputa de numeração. A tentativa sem sucesso retorna conflito, sem salvar parcialmente.
- Aprovação, recusa e pagamento usam versão de concorrência para impedir duas respostas/baixas simultâneas.
- Uma cobrança por orçamento aprovado; cobrança de saldo zero não é necessária.
- Datas comerciais consideram Brasília. Um orçamento vale até o final de sua data de validade; o estado expirado é calculado na consulta e na resposta.
- O dashboard considera orçamentos emitidos no mês; recebimentos usam a data da baixa. A taxa de aprovação usa todos os orçamentos do mês, inclusive rascunhos.

### Link público, WhatsApp e PDF

O token público tem 256 bits aleatórios. Rascunhos não são acessíveis por link. O retorno público não expõe IDs internos, dados privados de contato do cliente nem observações internas do cadastro.

Compartilhar marca a proposta como enviada e oferece link/cópia/deep link do WhatsApp. O usuário confirma o envio no WhatsApp; não há integração com a API do WhatsApp.

PDFsharp/MigraDoc gera o PDF. Noto Sans acompanha o projeto com licença OFL. Logos externos aceitam PNG/JPEG HTTPS, tamanho limitado e dimensões verificadas antes da decodificação. Rede privada, redirecionamentos e endereços especiais são bloqueados; logo indisponível não impede a emissão.

### CRM, agenda, conversas e notificações

Tarefas e adaptação a partir do ClinicOS IA: `docs/CRM_TASKS.md`.

- Enviar um orçamento leva a oportunidade aberta do cliente para Proposta, ou cria uma; aprovação e recusa a fecham na mesma transação da resposta. Uma decisão manual já tomada não é sobrescrita.
- Notificações são apenas no app. Eventos do link público são gravados na hora; vencimentos são gerados ao consultar, sem worker, e cada alerta dispara uma vez.
- Conversas não têm integração com provedor: o WhatsApp abre por deep link e o envio é registrado ao clicar, mesmo que a pessoa desista no WhatsApp. Respostas são registradas à mão.
- Reativação apenas lista clientes para revisão; nada é enviado.
- Excluir um cliente sem orçamentos remove oportunidades, compromissos e conversas dele.

### Planos, IA e WhatsApp

Plano Essencial: a IA redige e a pessoa envia. Plano Agente: número próprio na Cloud API da Meta e agente de IA. Detalhes em `docs/CRM_TASKS.md`.

- O texto da IA nunca define preço: orçamentos usam o catálogo, e um valor em R$ desconhecido bloqueia a mensagem ou passa o atendimento para uma pessoa.
- Mensagens do cliente são tratadas como dados. O agente só tem duas ferramentas: criar orçamento do catálogo e chamar uma pessoa.
- O webhook responde rápido e só grava; o `AgentWorker` responde depois, com lease por conversa. Sem chave da OpenAI, os recursos de IA ficam desligados.
- Configuração: `OpenAI__ApiKey`, `WhatsApp__AppSecret`, `WhatsApp__WebhookVerifyToken` e `Security__TokenEncryptionKey` (32+ caracteres, não trocar depois de salvar tokens). Preços, limites, modelos, prompts e parâmetros ficam no banco.
- `scripts/run-api-azure.ps1` roda a API local no banco da Azure com o agente desligado; `-Migrate` aplica as migrações.

### Limites atuais

- Recuperação de senha e e-mail verificado ainda não implementados. O access token dura 30 minutos e fica em memória; um refresh token rotativo, armazenado apenas em cookie HttpOnly, renova a sessão por até 30 dias e é revogado no logout.
- Listas retornam até 500 registros; filtros ajudam a restringir resultados. Paginação completa é evolução posterior.
- Os indicadores ainda carregam os registros pertinentes em memória; otimizar agregações conforme o volume real.
- Bundle inicial do frontend ainda pode gerar aviso de tamanho no Vite; as telas de negócio já são carregadas sob demanda por rota.
- Compose é para desenvolvimento local. Produção exige hospedagem/domínio, TLS, segredos, backup e configuração de proxy/origens/limites.
- Links localhost funcionam nesta máquina; disponibilização para clientes externos depende de uma implantação.
- Testes criam contas identificadas de QA em `orcai.test`; são dados sintéticos.

## Fora do MVP

Pix real, gateway de pagamento, WhatsApp Business API, e-mail/push de notificações, assinatura eletrônica, NFS-e, planos de assinatura, equipe, múltiplas empresas por usuário, aplicativo nativo e IA.

## Próximos passos após a validação

1. Revisão do produto pelo usuário e ajustes de linguagem/identidade.
2. Decidir hospedagem e domínio quando houver intenção de publicação.
3. Antes da abertura a clientes: recuperação de senha e verificação de e-mail.

## Validação concluída em 19/09/2026

- **24 testes de backend aprovados**: autenticação, isolamento, cálculos/descontos, snapshots, edição/duplicação, estados, expiração, cobrança, baixa e proteção do carregamento de logos.
- **4 verificações de frontend aprovadas**: três jornadas com fixtures (incluindo mobile) e teste de arredondamento exato em centavos.
- **4 jornadas/integrações com PostgreSQL aprovadas**: cadastro/login/perfil; catálogo → orçamento → PDF → aprovação pública → cobrança → baixa → dashboard; concorrência; documento extenso.
- Concorrência real: numeração sem repetição, uma única resposta pública aceita, uma cobrança criada e uma baixa registrada.
- PDF simples e PDF de **9 páginas** renderizados e conferidos visualmente; todos os 24 itens do documento extenso presentes.
- Interface pública e dashboard conferidos em desktop e 390 px. No celular, todos os valores dos itens são legíveis sem rolagem lateral.
- Build .NET e produção frontend aprovados; lint sem avisos. O Vite mantém somente o aviso de tamanho do bundle descrito acima.
- Migrações aplicadas no PostgreSQL; EF Core sem alterações pendentes de modelo.

A aplicação fica rodando nos containers locais. O trabalho realizado não depende de uma execução em segundo plano após o encerramento desta sessão.