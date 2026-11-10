# Orçaí — task list do CRM

Objetivo: trazer para o Orçaí a ideia de **CRM, Notificações, Agenda e Conversas** do ClinicOS IA, adaptada a autônomos e pequenas empresas que vendem por orçamento.

## Como cada módulo foi adaptado

| ClinicOS IA | Orçaí | Diferença |
|---|---|---|
| Lead de paciente: novo → contato → qualificado → agendado → perdido | Oportunidade de cliente: novo → contato → qualificado → proposta → ganho/perdido | O funil termina no orçamento, e o orçamento movimenta o funil sozinho |
| Tarefa do lead com responsável | Próxima ação com prazo e histórico | Sem responsável: o Orçaí tem um usuário por empresa |
| Score por etapa, procedimento, ação e consulta | Score por etapa, valor, ação e engajamento | Quente a partir de 70, como no ClinicOS |
| Reativação: faltou, retorno vencido, conversa parada | Reativação: sem resposta, recusado/expirado, retorno | Só lista para revisão humana; não envia nada |
| Notificações por jobs em segundo plano | Eventos na hora + varredura ao consultar | Sem worker: notificação é só no app, então gerar ao consultar é equivalente |
| Agenda com profissionais, depósito e lembretes por e-mail | Agenda com semana, conflito de horário e lembrete no app | Sem múltiplos profissionais, depósito ou e-mail |
| Inbox WhatsApp via API da Meta com agente de IA | Histórico por cliente + envio assistido por `wa.me` | **Sem API da Meta: respostas do cliente são registradas à mão** |

## Tarefas

### 0. Base
- [x] Analisar Orçaí e módulos de referência do ClinicOS
- [x] Corrigir testes de integração quebrados pela construção antecipada do `NpgsqlDataSource`

### 1. Backend
- [x] Domínio: `Lead`, `LeadTaskHistory`, `Appointment`, `ConversationMessage`, `AppNotification`
- [x] Persistência: filtros por empresa, chaves compostas, concorrência e migração
- [x] CRM: pipeline, tarefas, resumo, clientes com indicadores e reativação
- [x] Automação: orçamento enviado → proposta; aprovado → ganho; recusado → perdido
- [x] Notificações: eventos do link público e varredura de vencimentos
- [x] Agenda: CRUD, status e conflito de horário
- [x] Conversas: caixa por cliente, thread, registro e eventos automáticos
- [x] Exclusão de cliente remove o histórico de CRM vinculado

### 2. Frontend
- [x] CRM: abas Pipeline (kanban), Clientes, Alertas, Reativação e Tarefas
- [x] Agenda semanal
- [x] Conversas com envio assistido por WhatsApp
- [x] Notificações com sino e contador no cabeçalho
- [x] Navegação desktop e móvel; atalhos entre módulos

### 3. Verificação
- [x] Testes de integração: isolamento entre empresas, automação, conflito, notificações, conversas
- [x] Build e lint do frontend
- [x] Migração aplicada em PostgreSQL 17 descartável
- [x] Jornada no navegador contra API e banco reais (`frontend/tests/live.spec.ts`), inclusive largura de celular
- [ ] Jornada contra a imagem do Compose (rodou com API e Vite locais)

## Planos, IA e WhatsApp

| | Essencial | Agente |
|---|---|---|
| Mensagem de orçamento com IA, para copiar e enviar | Sim | Sim |
| WhatsApp da empresa na API da Meta | Não | Sim |
| Agente responde e envia orçamentos do catálogo | Não | Sim |
| Preço sugerido | R$ 24,90/mês | R$ 79,90/mês |
| Cobrança da Meta | Não usa a API | Nenhuma: até 950 envios por mês, dentro das 1.000 mensagens de serviço grátis por número |
| Custo de IA | Tokens das mensagens | Tokens das mensagens e do agente |

Preços e limites na tabela `Plans`, editáveis em Administração; o checkout ainda não existe. O plano é definido em Administração e libera o recurso, sem gerar cobrança.

- [x] Plano por empresa, cotas e custo estimado por chamada; relatório de custo por plano para administradores
- [x] Essencial: mensagem com IA, sem enviar documento, contato ou observações do cliente, e com o link colocado pelo servidor
- [x] Agente: webhook assinado, token criptografado, número validado na Meta, atendimento com passagem para humano
- [x] Agente: preços só do catálogo; a IA escolhe itens e quantidades, e valor fora do catálogo não chega ao cliente
- [x] Reenvio sem duplicar orçamento; limite de 5 orçamentos por cliente em 24 horas
- [x] Testes com provedores simulados, em SQLite e PostgreSQL; telas com fixtures
- [ ] Teste real com chave da OpenAI e número da Meta
- [ ] Migrações `CrmModules` e `AiPlansWhatsApp` no banco da Azure
- [ ] Cadastro guiado do número (Embedded Signup do ClinicOS): hoje ID e token são colados à mão
- [x] Trava de envios dentro da cota gratuita da Meta; acima dela, o cliente é atendido pelo WhatsApp da própria empresa
- [ ] Checkout e cobrança dos planos
- [ ] Revisão LGPD: mensagens de clientes passam a ir para a OpenAI e a Meta

## Configuração no banco

| Onde | O que | Quem edita |
|---|---|---|
| `Plans` | Preços, limites, recursos e modelo de IA de cada plano | Administração |
| `AiModels` | Modelos e custo por token | Administração |
| `PlatformSettings` | Prompts, parâmetros do agente, versão da Meta e câmbio | Administração |
| `BusinessSettings` | Validade e mensagem padrão, tom do agente, prazos de CRM e avisos | Preferências, por empresa |
| `KnowledgeEntries` | O que o agente sabe sobre a empresa | Preferências, por empresa |

Cache e proxy: `Redis__Endpoint` (Azure Managed Redis, com a identidade do app) ou `Redis__ConnectionString` (local); sem nenhum dos dois, o cache fica só em memória. `Proxy__SharedSecret` na API e `API_PROXY_SECRET` no front precisam ter o mesmo valor; sem isso, a API não reconhece o IP real de quem acessa.

Ficam fora do banco, de propósito: segredos (`Jwt__Key`, `OpenAI__ApiKey`, `WhatsApp__AppSecret`, `WhatsApp__WebhookVerifyToken`, `Security__TokenEncryptionKey`), o que varia por ambiente (`ConnectionStrings__Database`, `Frontend__Origin`, `WhatsApp__WorkerEnabled`) e o que protege o sistema (a trava de valores e o teto de 1.000 envios).

## O que o ClinicOS ainda tem a mais

Em ordem sugerida: checkout e assinaturas; cadastro guiado do WhatsApp (Embedded Signup) e coexistência; recuperação de senha e verificação de e-mail; auditoria; onboarding guiado; termos de consentimento (LGPD); indicadores; equipe e permissões; campanhas e automações.

## Pendências encontradas na verificação (anteriores ao CRM)

- `/api/auth/refresh` compartilha o limite de 10 requisições por minuto por IP, e o front trata 429 como sessão encerrada: recarregar a página várias vezes, ou várias pessoas atrás do mesmo IP, leva ao login.
- `tests/live.spec.ts`, teste "real PostgreSQL registration": ainda espera ir para o login depois de um reload, o que não vale mais desde o refresh por cookie.
- Pelo mesmo limite, a suíte live só passa inteira com intervalo entre os testes.

## Administração da plataforma

- Dois perfis: **admin geral** (`Users.IsAdmin`, somente `eaglejosue@gmail.com`, garantido pela migração `AdminManagement`) e **usuário padrão** (todos os demais). Não há tela para promover alguém.
- Aba **Administração → Usuários**: busca, perfil, empresa, plano, último acesso, contadores e bloqueio.
- Bloquear (`Users.BlockedAt`) vale na requisição seguinte, revoga as sessões e desliga o agente de WhatsApp. O admin geral não pode ser bloqueado. Desbloquear não religa o agente.

## Próximos passos (fora desta entrega)

1. **Mensagens ativas no WhatsApp:** fora da janela de 24 horas é preciso template aprovado pela Meta e base legal; hoje o envio cai no `wa.me`.
2. **E-mail/push:** hoje a notificação só aparece com o app aberto.
3. **Agenda:** visões de dia e mês.
4. **Campanhas de reativação:** exigem opt-in e opt-out por cliente, que o cadastro ainda não tem.
5. **Equipe:** responsável por tarefa depende de múltiplos usuários por empresa.
6. **Retenção:** política de limpeza de notificações antigas e do histórico de conversas (LGPD).
