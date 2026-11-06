import { useDeferredValue, useState, type FormEvent } from "react";
import {
  Alert,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  MenuItem,
  Paper,
  Stack,
  Switch,
  Tab,
  Tabs,
  TextField,
} from "@mui/material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./api";
import { money } from "./format";
import { legalTitles, type LegalCode, type LegalDocument } from "./Legal";

type PlanRow = {
  code: string;
  name: string;
  description: string;
  badge: string | null;
  monthlyPrice: number;
  monthlyAiMessages: number;
  monthlyAgentConversations: number;
  monthlyWhatsAppMessages: number;
  includesAgent: boolean;
  isActive: boolean;
  sortOrder: number;
  messageModelId: string | null;
  agentModelId: string | null;
};
type ModelRow = {
  id: string;
  model: string;
  label: string;
  inputPricePerMillionUsd: number | null;
  cachedInputPricePerMillionUsd: number | null;
  outputPricePerMillionUsd: number | null;
  isActive: boolean;
  sortOrder: number;
};
type Platform = {
  quoteMessagePrompt: string;
  agentPrompt: string;
  handoffMessage: string;
  whatsAppGraphApiVersion: string;
  agentQuietSeconds: number;
  agentBurstWaitSeconds: number;
  agentHistorySize: number;
  agentCatalogSize: number;
  agentMaxAttempts: number;
  agentMaxQuotesPerDay: number;
  agentKnowledgeEntries: number;
  usdToBrl: number;
};
type Usage = {
  plans: {
    planCode: string;
    planName: string;
    businesses: number;
    aiMessages: number;
    agentConversations: number;
    estimatedCostUsd: number;
    estimatedCostBrl: number;
    averageCostUsd: number;
    listRevenueBrl: number;
  }[];
  businesses: {
    id: string;
    name: string;
    planCode: string;
    aiMessages: number;
    agentConversations: number;
    inputTokens: number;
    outputTokens: number;
    estimatedCostUsd: number;
  }[];
};
const usd = (value: number) =>
  new Intl.NumberFormat("pt-BR", {
    style: "currency",
    currency: "USD",
    maximumFractionDigits: 4,
  }).format(value);
const json = (value: unknown) => JSON.stringify(value);
type AdminUser = {
  id: string;
  name: string;
  email: string;
  isAdmin: boolean;
  blockedAt: string | null;
  createdAt: string;
  usesGoogle: boolean;
  lastAccessAt: string | null;
  businessId: string | null;
  businessName: string | null;
  planCode: string | null;
  customers: number;
  quotes: number;
};
type UsersPage = {
  total: number;
  blocked: number;
  page: number;
  pageSize: number;
  items: AdminUser[];
};
const date = (value: string | null) =>
  value ? new Date(value).toLocaleDateString("pt-BR") : "nunca";
const tabs = [
  ["users", "Usuários"],
  ["usage", "Uso e custo"],
  ["plans", "Planos"],
  ["models", "Modelos de IA"],
  ["platform", "Plataforma"],
  ["legal", "Termos e privacidade"],
] as const;
const usePlans = () =>
  useQuery({
    queryKey: ["admin", "plans"],
    queryFn: () => api<PlanRow[]>("/admin/plans"),
  });
const useModels = () =>
  useQuery({
    queryKey: ["admin", "models"],
    queryFn: () => api<ModelRow[]>("/admin/models"),
  });

export default function Admin() {
  const [tab, setTab] = useState("users");
  return (
    <Stack spacing={3}>
      <div className="page-title">
        <div>
          <h1>Administração</h1>
          <p>Usuários, planos, preços, modelos de IA e parâmetros da plataforma.</p>
        </div>
      </div>
      <Tabs
        value={tab}
        onChange={(_, value: string) => setTab(value)}
        variant="scrollable"
        allowScrollButtonsMobile
        aria-label="Seções da administração"
      >
        {tabs.map(([value, label]) => (
          <Tab key={value} value={value} label={label} />
        ))}
      </Tabs>
      {tab === "users" && <UsersTab />}
      {tab === "usage" && <UsageTab />}
      {tab === "plans" && <PlansTab />}
      {tab === "models" && <ModelsTab />}
      {tab === "platform" && <PlatformTab />}
      {tab === "legal" && <LegalTab />}
    </Stack>
  );
}

function UsersTab() {
  const cache = useQueryClient();
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [confirming, setConfirming] = useState<AdminUser | null>(null);
  const term = useDeferredValue(search.trim());
  const users = useQuery({
    queryKey: ["admin", "users", term, page],
    queryFn: () =>
      api<UsersPage>(`/admin/users?search=${encodeURIComponent(term)}&page=${page}`),
  });
  const plans = usePlans();
  const setPlan = useMutation({
    mutationFn: ({ id, planCode }: { id: string; planCode: string }) =>
      api(`/admin/businesses/${id}/plan`, {
        method: "PUT",
        body: json({ planCode }),
      }),
    onSuccess: () => void cache.invalidateQueries({ queryKey: ["admin"] }),
  });
  const setBlocked = useMutation({
    mutationFn: ({ id, blocked }: { id: string; blocked: boolean }) =>
      api(`/admin/users/${id}/block`, {
        method: "PUT",
        body: json({ blocked }),
      }),
    onSuccess: () => {
      setConfirming(null);
      void cache.invalidateQueries({ queryKey: ["admin", "users"] });
    },
  });
  const pages = users.data ? Math.ceil(users.data.total / users.data.pageSize) : 1;
  return (
    <Stack spacing={2}>
      <TextField
        size="small"
        label="Buscar por nome, e-mail ou empresa"
        value={search}
        onChange={(e) => {
          setSearch(e.target.value);
          setPage(1);
        }}
        sx={{ maxWidth: 420 }}
      />
      {users.isPending && <p role="status">Carregando…</p>}
      {users.isError && <Alert severity="error">{users.error.message}</Alert>}
      {setPlan.isError && <Alert severity="error">{setPlan.error.message}</Alert>}
      {users.data && (
        <p role="status">
          {users.data.total} usuário(s) encontrado(s) · {users.data.blocked} bloqueado(s) na plataforma
        </p>
      )}
      {users.data?.items.map((user) => (
        <Paper key={user.id} className="record-row crm-row" variant="outlined">
          <div>
            <h3>{user.name}</h3>
            <p>
              {user.email} · {user.businessName ?? "sem empresa"}
            </p>
            <p>
              Cadastro em {date(user.createdAt)} · último acesso: {date(user.lastAccessAt)} ·{" "}
              {user.customers} cliente(s) · {user.quotes} orçamento(s) ·{" "}
              {user.usesGoogle ? "usa Google" : "usa senha"}
            </p>
            <Stack direction="row" spacing={1} sx={{ mt: 1 }}>
              <Chip
                size="small"
                color={user.isAdmin ? "primary" : "default"}
                label={user.isAdmin ? "Admin geral" : "Usuário padrão"}
              />
              {user.blockedAt && (
                <Chip size="small" color="error" label={`Bloqueado em ${date(user.blockedAt)}`} />
              )}
            </Stack>
          </div>
          <Stack direction="row" spacing={1} sx={{ alignItems: "center", flexWrap: "wrap" }}>
            {user.businessId && (
              <TextField
                select
                size="small"
                label="Plano"
                value={plans.data && user.planCode ? user.planCode : ""}
                disabled={setPlan.isPending}
                onChange={(e) =>
                  setPlan.mutate({ id: user.businessId!, planCode: e.target.value })
                }
                sx={{ minWidth: 150 }}
                slotProps={{ htmlInput: { "aria-label": "Plano de " + user.name } }}
              >
                {(plans.data ?? []).map((plan) => (
                  <MenuItem key={plan.code} value={plan.code}>
                    {plan.name}
                  </MenuItem>
                ))}
              </TextField>
            )}
            {!user.isAdmin && (
              <Button
                color={user.blockedAt ? "primary" : "error"}
                onClick={() => {
                  setBlocked.reset();
                  setConfirming(user);
                }}
              >
                {user.blockedAt ? "Desbloquear" : "Bloquear"}
              </Button>
            )}
          </Stack>
        </Paper>
      ))}
      {pages > 1 && (
        <Stack direction="row" spacing={2} sx={{ alignItems: "center" }}>
          <Button disabled={page <= 1} onClick={() => setPage(page - 1)}>
            Anterior
          </Button>
          <span>
            Página {page} de {pages}
          </span>
          <Button disabled={page >= pages} onClick={() => setPage(page + 1)}>
            Próxima
          </Button>
        </Stack>
      )}
      <Dialog open={!!confirming} onClose={() => setConfirming(null)}>
        <DialogTitle>
          {confirming?.blockedAt ? "Desbloquear" : "Bloquear"} {confirming?.name}?
        </DialogTitle>
        <DialogContent>
          <Stack spacing={2}>
            {confirming?.blockedAt ? (
              <p>
                A pessoa volta a entrar normalmente. O agente de WhatsApp continua desligado até
                ela religar em Plano e IA.
              </p>
            ) : (
              <p>
                A pessoa perde o acesso na hora e o agente de WhatsApp da empresa é desligado. Os
                dados são mantidos, e os links de orçamento já enviados continuam abrindo.
              </p>
            )}
            {setBlocked.isError && <Alert severity="error">{setBlocked.error.message}</Alert>}
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirming(null)}>Cancelar</Button>
          <Button
            variant="contained"
            color={confirming?.blockedAt ? "primary" : "error"}
            disabled={setBlocked.isPending}
            onClick={() =>
              confirming &&
              setBlocked.mutate({ id: confirming.id, blocked: !confirming.blockedAt })
            }
          >
            Confirmar
          </Button>
        </DialogActions>
      </Dialog>
    </Stack>
  );
}

function UsageTab() {
  const cache = useQueryClient();
  const [month, setMonth] = useState(() => new Date().toISOString().slice(0, 7));
  const usage = useQuery({
    queryKey: ["admin", "usage", month],
    queryFn: () => api<Usage>(`/admin/usage?month=${month}-01`),
  });
  const plans = usePlans();
  const setPlan = useMutation({
    mutationFn: ({ id, planCode }: { id: string; planCode: string }) =>
      api(`/admin/businesses/${id}/plan`, {
        method: "PUT",
        body: json({ planCode }),
      }),
    onSuccess: () => void cache.invalidateQueries({ queryKey: ["admin"] }),
  });
  return (
    <Stack spacing={2}>
      <TextField
        type="month"
        size="small"
        label="Mês"
        value={month}
        onChange={(e) => setMonth(e.target.value)}
        sx={{ maxWidth: 180 }}
        slotProps={{ inputLabel: { shrink: true } }}
      />
      <Alert severity="info">
        Custo estimado da OpenAI. A receita é o preço de tabela vezes as empresas
        no plano; sem checkout, nada disso foi recebido. Mudar o plano libera o
        recurso, mas não gera cobrança.
      </Alert>
      {usage.isPending && <p role="status">Carregando…</p>}
      {usage.isError && <Alert severity="error">{usage.error.message}</Alert>}
      {setPlan.isError && <Alert severity="error">{setPlan.error.message}</Alert>}
      <div className="metrics">
        {usage.data?.plans.map((x) => (
          <Paper key={x.planCode} variant="outlined">
            <span>
              {x.planName} · {x.businesses} empresa(s)
            </span>
            <strong>{money(x.estimatedCostBrl)}</strong>
            <small>
              {usd(x.estimatedCostUsd)} · média {usd(x.averageCostUsd)} · tabela{" "}
              {money(x.listRevenueBrl)}
            </small>
            <small>
              {x.aiMessages} mensagens · {x.agentConversations} conversas
            </small>
          </Paper>
        ))}
      </div>
      {usage.data?.businesses.map((x) => (
        <Paper key={x.id} className="record-row crm-row" variant="outlined">
          <div>
            <h3>{x.name}</h3>
            <p>
              {x.aiMessages} mensagens · {x.agentConversations} conversas ·{" "}
              {x.inputTokens + x.outputTokens} tokens · {usd(x.estimatedCostUsd)}
            </p>
          </div>
          <TextField
            select
            size="small"
            label="Plano"
            value={plans.data ? x.planCode : ""}
            disabled={setPlan.isPending}
            onChange={(e) => setPlan.mutate({ id: x.id, planCode: e.target.value })}
            sx={{ minWidth: 150, maxWidth: 170 }}
            slotProps={{ htmlInput: { "aria-label": "Plano de " + x.name } }}
          >
            {(plans.data ?? []).map((plan) => (
              <MenuItem key={plan.code} value={plan.code}>
                {plan.name}
              </MenuItem>
            ))}
          </TextField>
        </Paper>
      ))}
    </Stack>
  );
}

const emptyPlan: PlanRow = {
  code: "",
  name: "",
  description: "",
  badge: null,
  monthlyPrice: 0,
  monthlyAiMessages: 0,
  monthlyAgentConversations: 0,
  monthlyWhatsAppMessages: 0,
  includesAgent: false,
  isActive: true,
  sortOrder: 10,
  messageModelId: null,
  agentModelId: null,
};

function PlansTab() {
  const plans = usePlans();
  const [editing, setEditing] = useState<{ plan: PlanRow; isNew: boolean } | null>(null);
  return (
    <Stack spacing={2}>
      <div>
        <Button
          variant="contained"
          onClick={() => setEditing({ plan: emptyPlan, isNew: true })}
        >
          + Novo plano
        </Button>
      </div>
      {plans.isPending && <p role="status">Carregando…</p>}
      {plans.isError && <Alert severity="error">{plans.error.message}</Alert>}
      {plans.data?.map((x) => (
        <Paper key={x.code} className="record-row crm-row" variant="outlined">
          <div>
            <h3>
              {x.name} · {money(x.monthlyPrice)}/mês
            </h3>
            <p>
              {x.monthlyAiMessages} mensagens com IA
              {x.includesAgent &&
                ` · ${x.monthlyAgentConversations} conversas · ${x.monthlyWhatsAppMessages} envios`}
            </p>
          </div>
          {x.includesAgent && <Chip size="small" color="primary" label="Com agente" />}
          {!x.isActive && <Chip size="small" label="Inativo" />}
          <Button
            size="small"
            aria-label={"Editar plano " + x.name}
            onClick={() => setEditing({ plan: x, isNew: false })}
          >
            Editar
          </Button>
        </Paper>
      ))}
      {editing && (
        <PlanDialog
          key={editing.plan.code}
          plan={editing.plan}
          isNew={editing.isNew}
          close={() => setEditing(null)}
        />
      )}
    </Stack>
  );
}

function PlanDialog({
  plan,
  isNew,
  close,
}: {
  plan: PlanRow;
  isNew: boolean;
  close: () => void;
}) {
  const cache = useQueryClient();
  const models = useModels();
  const [form, setForm] = useState(plan);
  const set = <K extends keyof PlanRow>(key: K, value: PlanRow[K]) =>
    setForm((x) => ({ ...x, [key]: value }));
  const refresh = () => {
    void cache.invalidateQueries({ queryKey: ["admin"] });
    void cache.invalidateQueries({ queryKey: ["public-plans"] });
    void cache.invalidateQueries({ queryKey: ["plan"] });
    close();
  };
  const save = useMutation({
    mutationFn: () =>
      api("/admin/plans" + (isNew ? "" : "/" + plan.code), {
        method: isNew ? "POST" : "PUT",
        body: json(form),
      }),
    onSuccess: refresh,
  });
  const remove = useMutation({
    mutationFn: () => api<void>("/admin/plans/" + plan.code, { method: "DELETE" }),
    onSuccess: refresh,
  });
  const error = save.error ?? remove.error;
  const number = (key: keyof PlanRow, label: string, helperText?: string) => (
    <TextField
      label={label}
      type="number"
      value={form[key] as number}
      helperText={helperText}
      slotProps={{ htmlInput: { min: 0, step: "any" } }}
      onChange={(e) => set(key, Number(e.target.value) as never)}
    />
  );
  const modelSelect = (key: "messageModelId" | "agentModelId", label: string) => (
    <TextField
      select
      label={label}
      value={models.data ? (form[key] ?? "") : ""}
      onChange={(e) => set(key, e.target.value || null)}
    >
      <MenuItem value="">Sem IA</MenuItem>
      {(models.data ?? []).map((x) => (
        <MenuItem key={x.id} value={x.id}>
          {x.label}
        </MenuItem>
      ))}
    </TextField>
  );
  const submit = (e: FormEvent) => {
    e.preventDefault();
    save.mutate();
  };
  return (
    <Dialog open onClose={save.isPending ? undefined : close} fullWidth>
      <DialogTitle>{isNew ? "Novo plano" : "Editar " + plan.name}</DialogTitle>
      <DialogContent>
        <Stack component="form" id="plan-form" spacing={2} sx={{ mt: 1 }} onSubmit={submit}>
          {isNew && (
            <TextField
              required
              label="Código"
              value={form.code}
              helperText="Letras minúsculas, sem espaços. Não muda depois."
              onChange={(e) => set("code", e.target.value)}
            />
          )}
          <TextField
            required
            label="Nome"
            value={form.name}
            onChange={(e) => set("name", e.target.value)}
          />
          <TextField
            label="Descrição"
            multiline
            minRows={2}
            value={form.description}
            onChange={(e) => set("description", e.target.value)}
          />
          <TextField
            label="Selo"
            value={form.badge ?? ""}
            onChange={(e) => set("badge", e.target.value || null)}
          />
          {number("monthlyPrice", "Preço mensal (R$)")}
          {number("monthlyAiMessages", "Mensagens com IA por mês")}
          {modelSelect("messageModelId", "Modelo das mensagens")}
          <FormControlLabel
            control={
              <Switch
                checked={form.includesAgent}
                onChange={(e) => set("includesAgent", e.target.checked)}
              />
            }
            label="Inclui WhatsApp e agente de IA"
          />
          {form.includesAgent && (
            <>
              {number("monthlyAgentConversations", "Conversas do agente por mês")}
              {number(
                "monthlyWhatsAppMessages",
                "Envios pelo WhatsApp por mês",
                "Até 1.000: acima disso a Meta cobra. Recomendado: 950.",
              )}
              {modelSelect("agentModelId", "Modelo do agente")}
            </>
          )}
          {number("sortOrder", "Ordem de exibição")}
          <FormControlLabel
            control={
              <Switch
                checked={form.isActive}
                onChange={(e) => set("isActive", e.target.checked)}
              />
            }
            label="Ativo (aparece na página de preços)"
          />
          {error && <Alert severity="error">{error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        {!isNew && (
          <Button
            color="error"
            sx={{ mr: "auto" }}
            disabled={remove.isPending}
            onClick={() => remove.mutate()}
          >
            Excluir
          </Button>
        )}
        <Button onClick={close} disabled={save.isPending}>
          Cancelar
        </Button>
        <Button type="submit" form="plan-form" variant="contained" disabled={save.isPending}>
          {save.isPending ? "Salvando…" : "Salvar"}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

const emptyModel: Omit<ModelRow, "id"> = {
  model: "",
  label: "",
  inputPricePerMillionUsd: null,
  cachedInputPricePerMillionUsd: null,
  outputPricePerMillionUsd: null,
  isActive: true,
  sortOrder: 10,
};

function ModelsTab() {
  const models = useModels();
  const [editing, setEditing] = useState<Partial<ModelRow> | null>(null);
  return (
    <Stack spacing={2}>
      <Alert severity="info">
        Confira nome e preço na sua conta da OpenAI. O preço vale para chamadas
        futuras; o custo já registrado não muda.
      </Alert>
      <div>
        <Button variant="contained" onClick={() => setEditing(emptyModel)}>
          + Novo modelo
        </Button>
      </div>
      {models.isError && <Alert severity="error">{models.error.message}</Alert>}
      {models.data?.map((x) => (
        <Paper key={x.id} className="record-row crm-row" variant="outlined">
          <div>
            <h3>{x.label}</h3>
            <p>
              {x.model} · entrada {x.inputPricePerMillionUsd ?? "—"} · cache{" "}
              {x.cachedInputPricePerMillionUsd ?? "—"} · saída{" "}
              {x.outputPricePerMillionUsd ?? "—"} (US$ por milhão de tokens)
            </p>
          </div>
          {!x.isActive && <Chip size="small" label="Inativo" />}
          <Button
            size="small"
            aria-label={"Editar modelo " + x.label}
            onClick={() => setEditing(x)}
          >
            Editar
          </Button>
        </Paper>
      ))}
      {editing && (
        <ModelDialog
          key={editing.id ?? "new"}
          model={editing}
          close={() => setEditing(null)}
        />
      )}
    </Stack>
  );
}

function ModelDialog({
  model,
  close,
}: {
  model: Partial<ModelRow>;
  close: () => void;
}) {
  const cache = useQueryClient();
  const [form, setForm] = useState(model);
  const refresh = () => {
    void cache.invalidateQueries({ queryKey: ["admin"] });
    close();
  };
  const save = useMutation({
    mutationFn: () =>
      api("/admin/models" + (model.id ? "/" + model.id : ""), {
        method: model.id ? "PUT" : "POST",
        body: json(form),
      }),
    onSuccess: refresh,
  });
  const remove = useMutation({
    mutationFn: () => api<void>("/admin/models/" + model.id, { method: "DELETE" }),
    onSuccess: refresh,
  });
  const error = save.error ?? remove.error;
  const price = (
    key:
      | "inputPricePerMillionUsd"
      | "cachedInputPricePerMillionUsd"
      | "outputPricePerMillionUsd",
    label: string,
  ) => (
    <TextField
      label={label}
      type="number"
      slotProps={{ htmlInput: { min: 0, step: "any" } }}
      value={form[key] ?? ""}
      onChange={(e) =>
        setForm((x) => ({
          ...x,
          [key]: e.target.value === "" ? null : Number(e.target.value),
        }))
      }
    />
  );
  return (
    <Dialog open onClose={save.isPending ? undefined : close} fullWidth>
      <DialogTitle>{model.id ? "Editar modelo" : "Novo modelo"}</DialogTitle>
      <DialogContent>
        <Stack
          component="form"
          id="model-form"
          spacing={2}
          sx={{ mt: 1 }}
          onSubmit={(e) => {
            e.preventDefault();
            save.mutate();
          }}
        >
          <TextField
            required
            label="ID do modelo na OpenAI"
            value={form.model ?? ""}
            onChange={(e) => setForm((x) => ({ ...x, model: e.target.value }))}
          />
          <TextField
            required
            label="Nome de exibição"
            value={form.label ?? ""}
            onChange={(e) => setForm((x) => ({ ...x, label: e.target.value }))}
          />
          {price("inputPricePerMillionUsd", "Entrada (US$/milhão)")}
          {price("cachedInputPricePerMillionUsd", "Entrada em cache (US$/milhão)")}
          {price("outputPricePerMillionUsd", "Saída (US$/milhão)")}
          <FormControlLabel
            control={
              <Switch
                checked={form.isActive ?? true}
                onChange={(e) => setForm((x) => ({ ...x, isActive: e.target.checked }))}
              />
            }
            label="Ativo"
          />
          {error && <Alert severity="error">{error.message}</Alert>}
        </Stack>
      </DialogContent>
      <DialogActions>
        {model.id && (
          <Button
            color="error"
            sx={{ mr: "auto" }}
            disabled={remove.isPending}
            onClick={() => remove.mutate()}
          >
            Excluir
          </Button>
        )}
        <Button onClick={close} disabled={save.isPending}>
          Cancelar
        </Button>
        <Button type="submit" form="model-form" variant="contained" disabled={save.isPending}>
          {save.isPending ? "Salvando…" : "Salvar"}
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function PlatformTab() {
  const query = useQuery({
    queryKey: ["admin", "settings"],
    queryFn: () => api<Platform>("/admin/settings"),
  });
  if (query.isPending) return <p role="status">Carregando…</p>;
  if (query.isError) return <Alert severity="error">{query.error.message}</Alert>;
  return <PlatformForm initial={query.data} />;
}

function PlatformForm({ initial }: { initial: Platform }) {
  const cache = useQueryClient();
  const [form, setForm] = useState(initial);
  const save = useMutation({
    mutationFn: () =>
      api("/admin/settings", { method: "PUT", body: json(form) }),
    onSuccess: () => void cache.invalidateQueries({ queryKey: ["admin", "settings"] }),
  });
  const text = (key: keyof Platform, label: string, helperText?: string, rows = 8) => (
    <TextField
      label={label}
      multiline={rows > 1}
      minRows={rows > 1 ? rows : undefined}
      value={form[key]}
      helperText={helperText}
      onChange={(e) => setForm((x) => ({ ...x, [key]: e.target.value }))}
    />
  );
  const number = (key: keyof Platform, label: string, helperText?: string) => (
    <TextField
      label={label}
      type="number"
      value={form[key]}
      helperText={helperText}
      slotProps={{ htmlInput: { step: "any" } }}
      onChange={(e) => setForm((x) => ({ ...x, [key]: Number(e.target.value) }))}
    />
  );
  return (
    <Paper variant="outlined" sx={{ p: 3 }}>
      <Stack
        component="form"
        spacing={2}
        onSubmit={(e) => {
          e.preventDefault();
          save.mutate();
        }}
      >
        <Alert severity="warning">
          Vale para todas as empresas a partir da próxima mensagem. As travas de
          preço, de limite e de envio ficam no sistema e não dependem destes
          textos.
        </Alert>
        <h2>Agente de IA</h2>
        {text("agentPrompt", "Instruções do agente", "Variáveis: {empresa}, {agente}, {tom}. O catálogo e as informações da empresa são sempre acrescentados.")}
        {text("handoffMessage", "Mensagem ao chamar uma pessoa", "Variável: {empresa}.", 2)}
        <div className="config-grid">
          {number("agentQuietSeconds", "Espera após a última mensagem (s)")}
          {number("agentBurstWaitSeconds", "Espera máxima por mensagens em sequência (s)")}
          {number("agentHistorySize", "Mensagens de histórico enviadas à IA")}
          {number("agentCatalogSize", "Itens do catálogo enviados à IA")}
          {number("agentKnowledgeEntries", "Informações da empresa enviadas à IA")}
          {number("agentMaxQuotesPerDay", "Orçamentos por cliente em 24 horas")}
          {number("agentMaxAttempts", "Tentativas antes de avisar o dono")}
        </div>
        <h2>Mensagem de orçamento</h2>
        {text("quoteMessagePrompt", "Instruções para a mensagem com IA", "Variável: {tom}. Mantenha {{link}}, que o sistema troca pelo link real.")}
        <h2>Integrações e custo</h2>
        <div className="config-grid">
          {text("whatsAppGraphApiVersion", "Versão da API da Meta", "Exemplo: v00.0. Vazio bloqueia a conexão.", 1)}
          {number("usdToBrl", "Dólar para real", "Usado só nos relatórios de custo.")}
        </div>
        <Alert severity="info">
          Chaves e segredos não ficam aqui: continuam em variáveis de ambiente do
          servidor.
        </Alert>
        {save.isError && <Alert severity="error">{save.error.message}</Alert>}
        {save.isSuccess && <Alert severity="success">Configurações salvas.</Alert>}
        <div>
          <Button type="submit" variant="contained" disabled={save.isPending}>
            {save.isPending ? "Salvando…" : "Salvar"}
          </Button>
        </div>
      </Stack>
    </Paper>
  );
}

function LegalTab() {
  return (
    <Stack spacing={3}>
      {(Object.keys(legalTitles) as LegalCode[]).map((code) => (
        <LegalEditor key={code} code={code} />
      ))}
    </Stack>
  );
}

function LegalEditor({ code }: { code: LegalCode }) {
  const document = useQuery({
    queryKey: ["public-legal", code],
    queryFn: () => api<LegalDocument>(`/public/legal/${code}`),
  });
  if (document.isPending) return <p role="status">Carregando…</p>;
  if (document.isError) return <Alert severity="error">{document.error.message}</Alert>;
  return <LegalForm code={code} initial={document.data} />;
}

function LegalForm({ code, initial }: { code: LegalCode; initial: LegalDocument }) {
  const cache = useQueryClient();
  const [text, setText] = useState(initial.text);
  const publish = useMutation({
    mutationFn: () => api<LegalDocument>(`/admin/legal/${code}`, { method: "PUT", body: json({ text }) }),
    onSuccess: () => void cache.invalidateQueries({ queryKey: ["public-legal", code] }),
  });
  return (
    <Paper variant="outlined" sx={{ p: 3 }}>
      <Stack spacing={2}>
        <TextField
          label={legalTitles[code]}
          multiline
          minRows={10}
          value={text}
          onChange={(event) => setText(event.target.value)}
          helperText={`Use "## " para títulos e "- " para listas. Versão publicada: ${initial.version}.`}
        />
        {publish.isError && <Alert severity="error">{publish.error.message}</Alert>}
        {publish.isSuccess && <Alert severity="success">Documento publicado.</Alert>}
        <Button variant="contained" disabled={publish.isPending || text === initial.text} onClick={() => publish.mutate()}>
          Publicar
        </Button>
      </Stack>
    </Paper>
  );
}
