import { useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import {
  Alert,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  MenuItem,
  Paper,
  Stack,
  Tab,
  Tabs,
  TextField,
} from "@mui/material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./api";
import { dateTimeLabel, fromLocalInput, money, toLocalInput } from "./format";

export type LeadStage =
  | "New"
  | "Contacted"
  | "Qualified"
  | "Proposal"
  | "Won"
  | "Lost";
export type Lead = {
  id: string;
  customerId: string;
  customerName: string;
  phone: string | null;
  whatsApp: string | null;
  title: string;
  stage: LeadStage;
  estimatedValue: number | null;
  source: string | null;
  notes: string | null;
  lostReason: string | null;
  nextAction: string | null;
  nextActionDueAt: string | null;
  nextActionStatus: "None" | "Open" | "Completed";
  nextActionCompletedAt: string | null;
  quoteId: string | null;
  updatedAt: string;
  score: number;
  isHot: boolean;
  isStale: boolean;
  isOverdue: boolean;
};
type Summary = {
  stageCounts: Record<LeadStage, number>;
  total: number;
  openValue: number;
  wonValue: number;
  winRate: number;
  withoutNextAction: number;
  overdueActions: number;
  hotLeads: number;
};
type CustomerOption = { id: string; name: string };
type CrmCustomer = {
  id: string;
  name: string;
  phone: string | null;
  whatsApp: string | null;
  email: string | null;
  stage: LeadStage | null;
  score: number | null;
  isHot: boolean;
  quoteCount: number;
  approvedTotal: number;
  receivedTotal: number;
  lastQuoteAt: string | null;
  lastContactAt: string | null;
};
type Candidate = {
  customerId: string;
  customerName: string;
  category: "no_response" | "lost" | "return_due";
  quoteId: string;
  quoteNumber: string;
  total: number;
  lastActivityAt: string;
};
type HistoryEntry = {
  id: string;
  description: string;
  dueAt: string | null;
  outcome: "Completed" | "Cancelled" | "Replaced";
  occurredAt: string;
};

const stages: { value: LeadStage; label: string }[] = [
  { value: "New", label: "Novo" },
  { value: "Contacted", label: "Em contato" },
  { value: "Qualified", label: "Qualificado" },
  { value: "Proposal", label: "Proposta" },
  { value: "Won", label: "Ganho" },
  { value: "Lost", label: "Perdido" },
];
const stageLabel = (stage: LeadStage | null) =>
  stages.find((x) => x.value === stage)?.label ?? "Sem oportunidade";
const tabs = [
  ["pipeline", "Pipeline"],
  ["customers", "Clientes"],
  ["alerts", "Alertas"],
  ["reactivation", "Reativação"],
  ["tasks", "Tarefas"],
] as const;
const categories: Record<Candidate["category"], string> = {
  no_response: "Sem resposta",
  lost: "Recusado ou expirado",
  return_due: "Cliente para retorno",
};
const outcomes: Record<HistoryEntry["outcome"], string> = {
  Completed: "Concluída",
  Cancelled: "Cancelada",
  Replaced: "Substituída",
};
const json = (value: unknown) => JSON.stringify(value);

function useInvalidateCrm() {
  const cache = useQueryClient();
  return () => {
    void cache.invalidateQueries({ queryKey: ["crm"] });
    void cache.invalidateQueries({ queryKey: ["notifications"] });
  };
}

export default function Crm() {
  const [params, setParams] = useSearchParams();
  const tab = tabs.some(([value]) => value === params.get("tab"))
    ? params.get("tab")!
    : "pipeline";
  const summary = useQuery({
    queryKey: ["crm", "summary"],
    queryFn: () => api<Summary>("/crm/summary"),
  });
  const [editing, setEditing] = useState<Lead | "new" | null>(null);
  const [prefill, setPrefill] = useState<Partial<LeadInput>>({});
  const openNew = (values: Partial<LeadInput> = {}) => {
    setPrefill(values);
    setEditing("new");
  };
  const d = summary.data;
  return (
    <Stack spacing={3}>
      <div className="page-title">
        <div>
          <h1>CRM</h1>
          <p>Suas oportunidades, do primeiro contato ao orçamento aprovado.</p>
        </div>
        <Button variant="contained" onClick={() => openNew()}>
          + Nova oportunidade
        </Button>
      </div>
      {summary.isError && (
        <Alert severity="error">{summary.error.message}</Alert>
      )}
      <div className="metrics">
        {[
          ["Em aberto", d ? money(d.openValue) : "—"],
          ["Ganho", d ? money(d.wonValue) : "—"],
          ["Taxa de conversão", d ? d.winRate + "%" : "—"],
          ["Quentes", d?.hotLeads ?? "—"],
          ["Sem próxima ação", d?.withoutNextAction ?? "—"],
          ["Ações vencidas", d?.overdueActions ?? "—"],
        ].map(([label, value]) => (
          <Paper key={label} variant="outlined">
            <span>{label}</span>
            <strong>{value}</strong>
          </Paper>
        ))}
      </div>
      <Tabs
        value={tab}
        onChange={(_, value: string) => setParams({ tab: value })}
        variant="scrollable"
        allowScrollButtonsMobile
        aria-label="Seções do CRM"
      >
        {tabs.map(([value, label]) => (
          <Tab key={value} value={value} label={label} />
        ))}
      </Tabs>
      {tab === "pipeline" && (
        <Pipeline counts={d?.stageCounts} onEdit={setEditing} />
      )}
      {tab === "customers" && <Customers />}
      {tab === "alerts" && <Alerts onEdit={setEditing} />}
      {tab === "reactivation" && <Reactivation onCreate={openNew} />}
      {tab === "tasks" && <Tasks />}
      {editing && (
        <LeadDialog
          key={editing === "new" ? "new" : editing.id}
          lead={editing === "new" ? null : editing}
          prefill={prefill}
          close={() => setEditing(null)}
        />
      )}
    </Stack>
  );
}

function useLeads() {
  return useQuery({
    queryKey: ["crm", "leads"],
    queryFn: () => api<Lead[]>("/crm/leads"),
  });
}

function QueryState({
  query,
  empty,
  isEmpty,
}: {
  query: { isPending: boolean; isError: boolean; error: Error | null };
  empty: string;
  isEmpty: boolean;
}) {
  if (query.isPending) return <p role="status">Carregando…</p>;
  if (query.isError) return <Alert severity="error">{query.error?.message}</Alert>;
  return isEmpty ? <Paper className="empty-state">{empty}</Paper> : null;
}

function Pipeline({
  counts,
  onEdit,
}: {
  counts?: Record<LeadStage, number>;
  onEdit: (lead: Lead) => void;
}) {
  const leads = useLeads();
  const invalidate = useInvalidateCrm();
  const [search, setSearch] = useState("");
  const [dragged, setDragged] = useState<string | null>(null);
  const [losing, setLosing] = useState<Lead | null>(null);
  const [reason, setReason] = useState("");
  const move = useMutation({
    mutationFn: ({
      lead,
      stage,
      lostReason,
    }: {
      lead: Lead;
      stage: LeadStage;
      lostReason?: string;
    }) =>
      api<Lead>("/crm/leads/" + lead.id + "/stage", {
        method: "POST",
        body: json({ stage, lostReason: lostReason || null }),
      }),
    onSuccess: () => {
      setLosing(null);
      setReason("");
    },
    onSettled: invalidate,
  });
  const requestMove = (lead: Lead, stage: LeadStage) => {
    if (stage === lead.stage) return;
    if (stage === "Lost") setLosing(lead);
    else move.mutate({ lead, stage });
  };
  const term = search.trim().toLowerCase();
  const visible = (leads.data ?? []).filter(
    (x) =>
      !term ||
      x.customerName.toLowerCase().includes(term) ||
      x.title.toLowerCase().includes(term),
  );
  return (
    <Stack spacing={2}>
      <TextField
        label="Buscar por cliente ou oportunidade"
        value={search}
        onChange={(e) => setSearch(e.target.value)}
        size="small"
      />
      {move.isError && <Alert severity="error">{move.error.message}</Alert>}
      <QueryState
        query={leads}
        isEmpty={leads.data?.length === 0}
        empty="Nenhuma oportunidade ainda. Crie uma aqui ou envie um orçamento: ele entra no funil sozinho."
      />
      {!!leads.data?.length && (
        <div className="kanban">
          {stages.map((stage) => (
            <section
              key={stage.value}
              className="kanban-column"
              aria-label={stage.label}
              onDragOver={(e) => e.preventDefault()}
              onDrop={() => {
                const lead = leads.data.find((x) => x.id === dragged);
                setDragged(null);
                if (lead) requestMove(lead, stage.value);
              }}
            >
              <header>
                <h3>{stage.label}</h3>
                <small>{counts?.[stage.value] ?? "—"}</small>
              </header>
              {visible
                .filter((x) => x.stage === stage.value)
                .map((lead) => (
                  <Paper
                    key={lead.id}
                    className="lead-card"
                    variant="outlined"
                    draggable
                    onDragStart={() => setDragged(lead.id)}
                    onDragEnd={() => setDragged(null)}
                  >
                    <div className="lead-card-top">
                      <strong>{lead.customerName}</strong>
                      {lead.score > 0 && (
                        <Chip
                          size="small"
                          label={lead.score + (lead.isHot ? " · Quente" : "")}
                          color={lead.isHot ? "primary" : "default"}
                          title="Pontuação: etapa + valor + próxima ação + engajamento. Quente a partir de 70."
                        />
                      )}
                    </div>
                    <p>{lead.title}</p>
                    {lead.estimatedValue != null && (
                      <p className="lead-value">{money(lead.estimatedValue)}</p>
                    )}
                    {lead.nextActionStatus === "Open" && (
                      <p className={lead.isOverdue ? "lead-overdue" : undefined}>
                        → {lead.nextAction}
                        {lead.nextActionDueAt &&
                          " · " + dateTimeLabel(lead.nextActionDueAt)}
                      </p>
                    )}
                    {lead.lostReason && <p>{lead.lostReason}</p>}
                    <TextField
                      select
                      size="small"
                      label="Etapa"
                      value={lead.stage}
                      disabled={move.isPending}
                      onChange={(e) =>
                        requestMove(lead, e.target.value as LeadStage)
                      }
                      slotProps={{
                        htmlInput: {
                          "aria-label": "Etapa de " + lead.customerName,
                        },
                      }}
                    >
                      {stages.map((x) => (
                        <MenuItem key={x.value} value={x.value}>
                          {x.label}
                        </MenuItem>
                      ))}
                    </TextField>
                    <div className="lead-links">
                      <Button size="small" onClick={() => onEdit(lead)}>
                        Editar
                      </Button>
                      <Button
                        size="small"
                        component={Link}
                        to={"/app/conversations?customer=" + lead.customerId}
                      >
                        Conversa
                      </Button>
                      {lead.quoteId ? (
                        <Button
                          size="small"
                          component={Link}
                          to={"/app/quotes/" + lead.quoteId}
                        >
                          Orçamento
                        </Button>
                      ) : (
                        <Button
                          size="small"
                          component={Link}
                          to={"/app/quotes/new?customerId=" + lead.customerId}
                        >
                          Orçar
                        </Button>
                      )}
                      <Button
                        size="small"
                        component={Link}
                        to={"/app/agenda?customer=" + lead.customerId}
                      >
                        Agendar
                      </Button>
                    </div>
                  </Paper>
                ))}
            </section>
          ))}
        </div>
      )}
      <Dialog
        open={!!losing}
        onClose={move.isPending ? undefined : () => setLosing(null)}
        fullWidth
      >
        <DialogTitle>Marcar {losing?.customerName} como perdido?</DialogTitle>
        <DialogContent>
          <TextField
            sx={{ mt: 1 }}
            label="Motivo (opcional)"
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            slotProps={{ htmlInput: { maxLength: 240 } }}
          />
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setLosing(null)} disabled={move.isPending}>
            Cancelar
          </Button>
          <Button
            color="error"
            disabled={move.isPending}
            onClick={() =>
              move.mutate({ lead: losing!, stage: "Lost", lostReason: reason })
            }
          >
            Marcar como perdido
          </Button>
        </DialogActions>
      </Dialog>
    </Stack>
  );
}

function Customers() {
  const [search, setSearch] = useState("");
  const query = useQuery({
    queryKey: ["crm", "customers", search],
    queryFn: () =>
      api<CrmCustomer[]>("/crm/customers?search=" + encodeURIComponent(search)),
  });
  return (
    <Stack spacing={2}>
      <TextField
        label="Buscar cliente"
        size="small"
        value={search}
        onChange={(e) => setSearch(e.target.value)}
      />
      <QueryState
        query={query}
        isEmpty={query.data?.length === 0}
        empty="Nenhum cliente encontrado."
      />
      {query.data?.map((c) => (
        <Paper key={c.id} className="record-row crm-row" variant="outlined">
          <div>
            <h3>{c.name}</h3>
            <p>
              {[c.whatsApp || c.phone, c.email].filter(Boolean).join(" · ") ||
                "Sem contato cadastrado"}
            </p>
            <p>
              {c.quoteCount} orçamento(s) · Aprovado {money(c.approvedTotal)} ·
              Recebido {money(c.receivedTotal)}
            </p>
            <p>
              Último contato:{" "}
              {c.lastContactAt ? dateTimeLabel(c.lastContactAt) : "nenhum"}
            </p>
          </div>
          <Chip size="small" label={stageLabel(c.stage)} />
          {c.isHot && <Chip size="small" color="primary" label="Quente" />}
          <div className="record-actions">
            <Button
              size="small"
              component={Link}
              to={"/app/conversations?customer=" + c.id}
            >
              Conversa
            </Button>
            <Button
              size="small"
              component={Link}
              to={"/app/quotes/new?customerId=" + c.id}
            >
              Orçar
            </Button>
          </div>
        </Paper>
      ))}
    </Stack>
  );
}

function ActionForm({ lead }: { lead: Lead }) {
  const invalidate = useInvalidateCrm();
  const [action, setAction] = useState(
    lead.nextActionStatus === "Open" ? (lead.nextAction ?? "") : "",
  );
  const [due, setDue] = useState(toLocalInput(lead.nextActionDueAt));
  const [showHistory, setShowHistory] = useState(false);
  const save = useMutation({
    mutationFn: (status: "Open" | "Completed" | "None") =>
      api<Lead>("/crm/leads/" + lead.id + "/task", {
        method: "POST",
        body: json({ nextAction: action, dueAt: fromLocalInput(due), status }),
      }),
    onSuccess: (updated) => {
      if (updated.nextActionStatus !== "Open") {
        setAction("");
        setDue("");
      }
      invalidate();
    },
  });
  const history = useQuery({
    queryKey: ["crm", "task-history", lead.id],
    queryFn: () => api<HistoryEntry[]>(`/crm/leads/${lead.id}/task-history`),
    enabled: showHistory,
  });
  const hasOpenAction = lead.nextActionStatus === "Open";
  return (
    <Stack spacing={1.5}>
      <div className="task-form">
        <TextField
          size="small"
          label="Próxima ação"
          value={action}
          onChange={(e) => setAction(e.target.value)}
          slotProps={{ htmlInput: { maxLength: 240 } }}
        />
        <TextField
          size="small"
          label="Prazo"
          type="datetime-local"
          value={due}
          onChange={(e) => setDue(e.target.value)}
          slotProps={{ inputLabel: { shrink: true } }}
        />
      </div>
      {save.isError && <Alert severity="error">{save.error.message}</Alert>}
      <div className="lead-links">
        <Button
          size="small"
          disabled={save.isPending || !action.trim()}
          onClick={() => save.mutate("Open")}
        >
          Salvar
        </Button>
        {hasOpenAction && (
          <>
            <Button
              size="small"
              variant="contained"
              disabled={save.isPending || !action.trim()}
              onClick={() => save.mutate("Completed")}
            >
              Concluir
            </Button>
            <Button
              size="small"
              disabled={save.isPending}
              onClick={() => save.mutate("None")}
            >
              Cancelar ação
            </Button>
          </>
        )}
        <Button
          size="small"
          aria-expanded={showHistory}
          onClick={() => setShowHistory((x) => !x)}
        >
          {showHistory ? "Fechar histórico" : "Histórico"}
        </Button>
      </div>
      {showHistory && (
        <div className="task-history">
          {history.isPending && <p>Carregando…</p>}
          {history.isError && (
            <Alert severity="error">{history.error.message}</Alert>
          )}
          {history.data?.length === 0 && <p>Nenhuma ação anterior.</p>}
          {history.data?.map((x) => (
            <p key={x.id}>
              {outcomes[x.outcome]} em {dateTimeLabel(x.occurredAt)}:{" "}
              {x.description}
            </p>
          ))}
        </div>
      )}
    </Stack>
  );
}

function LeadTaskRow({ lead }: { lead: Lead }) {
  return (
    <Paper className="task-row" variant="outlined">
      <div>
        <h3>{lead.customerName}</h3>
        <p>
          {lead.title} · {stageLabel(lead.stage)}
        </p>
        {lead.isOverdue && (
          <Chip size="small" color="error" label="Ação vencida" />
        )}
      </div>
      {/* Remount after a save so the fields always show what the server has. */}
      <ActionForm
        key={lead.id + lead.nextActionStatus + lead.nextAction}
        lead={lead}
      />
    </Paper>
  );
}

function Alerts({ onEdit }: { onEdit: (lead: Lead) => void }) {
  const leads = useLeads();
  const overdue = leads.data?.filter((x) => x.isOverdue) ?? [];
  const stale = leads.data?.filter((x) => x.isStale) ?? [];
  return (
    <Stack spacing={3}>
      <QueryState
        query={leads}
        isEmpty={!!leads.data && !overdue.length && !stale.length}
        empty="Nada pendente: todas as oportunidades abertas têm uma próxima ação em dia."
      />
      {overdue.length > 0 && <h2>Ações vencidas</h2>}
      {overdue.map((lead) => (
        <LeadTaskRow key={lead.id} lead={lead} />
      ))}
      {stale.length > 0 && (
        <div className="page-title">
          <div>
            <h2>Sem próxima ação</h2>
            <p>Oportunidades abertas sem movimento há mais de 24 horas.</p>
          </div>
        </div>
      )}
      {stale.map((lead) => (
        <Paper key={lead.id} className="task-row" variant="outlined">
          <div>
            <h3>{lead.customerName}</h3>
            <p>
              {lead.title} · {stageLabel(lead.stage)} · atualizado em{" "}
              {dateTimeLabel(lead.updatedAt)}
            </p>
            <Button size="small" onClick={() => onEdit(lead)}>
              Editar oportunidade
            </Button>
          </div>
          <ActionForm key={lead.id} lead={lead} />
        </Paper>
      ))}
    </Stack>
  );
}

function Reactivation({
  onCreate,
}: {
  onCreate: (values: Partial<LeadInput>) => void;
}) {
  const [category, setCategory] = useState("");
  const query = useQuery({
    queryKey: ["crm", "reactivation", category],
    queryFn: () =>
      api<Candidate[]>("/crm/reactivation?category=" + category),
  });
  return (
    <Stack spacing={2}>
      <Alert severity="info">
        Sugestões para você revisar, a partir do último orçamento de cada
        cliente. Nada é enviado automaticamente. Clientes com próxima ação ou
        compromisso marcado ficam de fora.
      </Alert>
      <TextField
        select
        size="small"
        label="Segmento"
        value={category}
        onChange={(e) => setCategory(e.target.value)}
      >
        <MenuItem value="">Todos</MenuItem>
        {Object.entries(categories).map(([value, label]) => (
          <MenuItem key={value} value={value}>
            {label}
          </MenuItem>
        ))}
      </TextField>
      <QueryState
        query={query}
        isEmpty={query.data?.length === 0}
        empty="Nenhuma oportunidade de retomada no momento."
      />
      {query.data?.map((x) => (
        <Paper
          key={x.customerId}
          className="record-row crm-row"
          variant="outlined"
        >
          <div>
            <h3>{x.customerName}</h3>
            <p>
              <Link to={"/app/quotes/" + x.quoteId}>{x.quoteNumber}</Link> ·{" "}
              {money(x.total)} · {dateTimeLabel(x.lastActivityAt)}
            </p>
          </div>
          <Chip size="small" label={categories[x.category]} />
          <div className="record-actions">
            <Button
              size="small"
              component={Link}
              to={"/app/conversations?customer=" + x.customerId}
            >
              Conversa
            </Button>
            <Button
              size="small"
              onClick={() =>
                onCreate({
                  customerId: x.customerId,
                  title: "Retomada " + x.quoteNumber,
                  estimatedValue: String(x.total),
                  source: "Reativação",
                })
              }
            >
              Criar oportunidade
            </Button>
          </div>
        </Paper>
      ))}
    </Stack>
  );
}

function Tasks() {
  const leads = useLeads();
  const open = leads.data?.filter((x) => x.nextActionStatus === "Open") ?? [];
  const sorted = [...open].sort(
    (a, b) =>
      (a.nextActionDueAt ? Date.parse(a.nextActionDueAt) : Infinity) -
      (b.nextActionDueAt ? Date.parse(b.nextActionDueAt) : Infinity),
  );
  const done =
    leads.data?.filter((x) => x.nextActionStatus === "Completed") ?? [];
  return (
    <Stack spacing={2}>
      <QueryState
        query={leads}
        isEmpty={!!leads.data && !open.length && !done.length}
        empty="Nenhuma tarefa. Defina uma próxima ação em uma oportunidade."
      />
      {sorted.map((lead) => (
        <LeadTaskRow key={lead.id} lead={lead} />
      ))}
      {done.length > 0 && <h2>Concluídas</h2>}
      {done.map((lead) => (
        <Paper key={lead.id} className="record-row crm-row" variant="outlined">
          <div>
            <h3>{lead.nextAction}</h3>
            <p>
              {lead.customerName} · concluída em{" "}
              {lead.nextActionCompletedAt &&
                dateTimeLabel(lead.nextActionCompletedAt)}
            </p>
          </div>
        </Paper>
      ))}
    </Stack>
  );
}

type LeadInput = {
  customerId: string;
  title: string;
  stage: LeadStage;
  estimatedValue: string;
  source: string;
  notes: string;
  nextAction: string;
  nextActionDueAt: string;
};

function LeadDialog({
  lead,
  prefill,
  close,
}: {
  lead: Lead | null;
  prefill: Partial<LeadInput>;
  close: () => void;
}) {
  const invalidate = useInvalidateCrm();
  const customers = useQuery({
    queryKey: ["customers"],
    queryFn: () => api<CustomerOption[]>("/customers"),
  });
  const [form, setForm] = useState<LeadInput>({
    customerId: lead?.customerId ?? "",
    title: lead?.title ?? "",
    stage: lead?.stage ?? "New",
    estimatedValue: lead?.estimatedValue?.toString() ?? "",
    source: lead?.source ?? "",
    notes: lead?.notes ?? "",
    nextAction: "",
    nextActionDueAt: "",
    ...(lead ? {} : prefill),
  });
  const set = (field: keyof LeadInput) => (e: { target: { value: string } }) =>
    setForm((x) => ({ ...x, [field]: e.target.value }));
  const save = useMutation({
    mutationFn: () =>
      api<Lead>("/crm/leads" + (lead ? "/" + lead.id : ""), {
        method: lead ? "PUT" : "POST",
        body: json({
          customerId: form.customerId,
          title: form.title,
          stage: form.stage,
          estimatedValue:
            form.estimatedValue === "" ? null : Number(form.estimatedValue),
          source: form.source || null,
          notes: form.notes || null,
          nextAction: form.nextAction || null,
          nextActionDueAt: fromLocalInput(form.nextActionDueAt),
        }),
      }),
    onSuccess: () => {
      invalidate();
      close();
    },
  });
  const remove = useMutation({
    mutationFn: () => api<void>("/crm/leads/" + lead!.id, { method: "DELETE" }),
    onSuccess: () => {
      invalidate();
      close();
    },
  });
  const busy = save.isPending || remove.isPending;
  const [confirmDelete, setConfirmDelete] = useState(false);
  return (
    <Dialog open onClose={busy ? undefined : close} fullWidth>
      <DialogTitle>{lead ? "Editar oportunidade" : "Nova oportunidade"}</DialogTitle>
      <DialogContent>
        <Stack
          component="form"
          id="lead-form"
          spacing={2}
          sx={{ mt: 1 }}
          onSubmit={(e) => {
            e.preventDefault();
            save.mutate();
          }}
        >
          <TextField
            select
            required
            label="Cliente"
            value={form.customerId}
            onChange={set("customerId")}
            disabled={!!lead?.quoteId}
            helperText={
              customers.data?.length === 0
                ? "Cadastre um cliente antes de criar a oportunidade."
                : undefined
            }
          >
            {(customers.data ?? []).map((c) => (
              <MenuItem key={c.id} value={c.id}>
                {c.name}
              </MenuItem>
            ))}
          </TextField>
          <TextField
            required
            label="O que o cliente procura?"
            value={form.title}
            onChange={set("title")}
            slotProps={{ htmlInput: { maxLength: 160 } }}
          />
          <TextField select label="Etapa" value={form.stage} onChange={set("stage")}>
            {stages.map((x) => (
              <MenuItem key={x.value} value={x.value}>
                {x.label}
              </MenuItem>
            ))}
          </TextField>
          <TextField
            label="Valor estimado (R$)"
            type="number"
            value={form.estimatedValue}
            onChange={set("estimatedValue")}
            slotProps={{ htmlInput: { min: 0, step: "0.01" } }}
          />
          <TextField
            label="Origem"
            placeholder="Indicação, Instagram…"
            value={form.source}
            onChange={set("source")}
            slotProps={{ htmlInput: { maxLength: 80 } }}
          />
          {!lead && (
            <>
              <TextField
                label="Próxima ação"
                value={form.nextAction}
                onChange={set("nextAction")}
                slotProps={{ htmlInput: { maxLength: 240 } }}
              />
              <TextField
                label="Prazo da próxima ação"
                type="datetime-local"
                value={form.nextActionDueAt}
                onChange={set("nextActionDueAt")}
                disabled={!form.nextAction.trim()}
                slotProps={{ inputLabel: { shrink: true } }}
              />
            </>
          )}
          <TextField
            label="Observações"
            multiline
            minRows={2}
            value={form.notes}
            onChange={set("notes")}
            slotProps={{ htmlInput: { maxLength: 2000 } }}
          />
          {save.isError && <Alert severity="error">{save.error.message}</Alert>}
          {remove.isError && (
            <Alert severity="error">{remove.error.message}</Alert>
          )}
          {confirmDelete && (
            <Alert
              severity="warning"
              action={
                <Button
                  color="error"
                  size="small"
                  disabled={busy}
                  onClick={() => remove.mutate()}
                >
                  Confirmar
                </Button>
              }
            >
              Excluir esta oportunidade e o histórico de tarefas?
            </Alert>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        {lead && !confirmDelete && (
          <Button
            color="error"
            sx={{ mr: "auto" }}
            disabled={busy}
            onClick={() => setConfirmDelete(true)}
          >
            Excluir
          </Button>
        )}
        <Button onClick={close} disabled={busy}>
          Cancelar
        </Button>
        <Button type="submit" form="lead-form" variant="contained" disabled={busy}>
          {save.isPending ? "Salvando…" : "Salvar"}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
