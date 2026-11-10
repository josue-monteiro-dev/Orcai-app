import { useEffect, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import {
  Alert,
  Button,
  Chip,
  IconButton,
  MenuItem,
  Paper,
  Stack,
  TextField,
  ToggleButton,
  ToggleButtonGroup,
} from "@mui/material";
import { DeleteOutlined } from "@mui/icons-material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./api";
import { dateTimeLabel, money, whatsAppUrl } from "./format";
import { usePlan } from "./planApi";

type Direction = "Outbound" | "Inbound" | "Note" | "Event";
type Channel = "WhatsApp" | "Phone" | "Email" | "InPerson" | "Other" | "System";
type Summary = {
  customerId: string;
  customerName: string;
  lastText: string;
  lastAt: string;
  needsReply: boolean;
  waitingCustomer: boolean;
};
type Message = {
  id: string;
  direction: Direction;
  channel: Channel;
  text: string;
  occurredAt: string;
  quoteId: string | null;
  isAgent: boolean;
};
type Thread = {
  customer: {
    id: string;
    name: string;
    phone: string | null;
    whatsApp: string | null;
    email: string | null;
  };
  whatsApp: {
    connected: boolean;
    agentEnabled: boolean;
    agentPaused: boolean;
    pauseReason: string | null;
    windowOpen: boolean;
    quotaReached: boolean;
  };
  messages: Message[];
};
const channels: Partial<Record<Channel, string>> = {
  WhatsApp: "WhatsApp",
  Phone: "Telefone",
  Email: "E-mail",
  InPerson: "Presencial",
  Other: "Outro",
};
const filters = [
  ["", "Todas"],
  ["reply", "Responder"],
  ["waiting", "Aguardando cliente"],
] as const;

export default function Conversations() {
  const [params, setParams] = useSearchParams();
  const selected = params.get("customer");
  const [search, setSearch] = useState("");
  const [filter, setFilter] = useState("");
  const list = useQuery({
    queryKey: ["conversations", search, filter],
    queryFn: () =>
      api<Summary[]>(
        "/conversations?search=" +
          encodeURIComponent(search) +
          "&filter=" +
          filter,
      ),
    refetchInterval: 15_000,
  });
  const customers = useQuery({
    queryKey: ["customers"],
    queryFn: () => api<{ id: string; name: string }[]>("/customers"),
  });
  const plan = usePlan();
  const includesAgent = !!plan.data?.includesAgent;
  const connected = includesAgent && !!plan.data?.connection;
  const select = (id: string) => setParams({ customer: id });
  return (
    <Stack spacing={3}>
      <div className="page-title">
        <div>
          <h1>Conversas</h1>
          <p>O histórico de contato de cada cliente em um só lugar.</p>
        </div>
      </div>
      {plan.data && !includesAgent ? (
        <Alert severity="info">
          Registre aqui as notas e os contatos de cada cliente.
          {plan.data.upgrade &&
            ` Com o plano ${plan.data.upgrade.name}, de ${money(plan.data.upgrade.monthlyPrice)} por mês, a IA responde seus clientes no WhatsApp automaticamente e envia orçamentos.`}{" "}
          Para mudar de plano, fale com a JKLG Labs.
        </Alert>
      ) : (
        <Alert severity="info">
          {connected
            ? "As mensagens do seu WhatsApp chegam aqui. Quando você responde, o agente para de atender aquele cliente até você devolver a conversa."
            : "Conecte o WhatsApp da empresa em Plano e IA para a IA responder seus clientes automaticamente. Até lá, as respostas não chegam sozinhas: registre-as aqui."}
        </Alert>
      )}
      <div className={"chat" + (selected ? " has-selection" : "")}>
        <section className="chat-list" aria-label="Lista de conversas">
          <TextField
            select
            size="small"
            label="Abrir conversa com"
            value=""
            onChange={(e) => select(e.target.value)}
          >
            {(customers.data ?? []).map((c) => (
              <MenuItem key={c.id} value={c.id}>
                {c.name}
              </MenuItem>
            ))}
          </TextField>
          <TextField
            size="small"
            label="Buscar"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
          />
          <ToggleButtonGroup
            exclusive
            size="small"
            value={filter}
            onChange={(_, value: string | null) =>
              value !== null && setFilter(value)
            }
            aria-label="Filtrar conversas"
          >
            {filters.map(([value, label]) => (
              <ToggleButton key={value} value={value}>
                {label}
              </ToggleButton>
            ))}
          </ToggleButtonGroup>
          {list.isError && <Alert severity="error">{list.error.message}</Alert>}
          {list.isPending && <p role="status">Carregando…</p>}
          {list.data?.length === 0 && (
            <p className="chat-empty">Nenhuma conversa encontrada.</p>
          )}
          {list.data?.map((x) => (
            <button
              type="button"
              key={x.customerId}
              className={
                "chat-item" + (x.customerId === selected ? " is-active" : "")
              }
              aria-current={x.customerId === selected}
              onClick={() => select(x.customerId)}
            >
              <span className="chat-item-top">
                <strong>{x.customerName}</strong>
                {x.needsReply && (
                  <Chip size="small" color="primary" label="Responder" />
                )}
              </span>
              <span className="chat-preview">{x.lastText}</span>
              <small>{dateTimeLabel(x.lastAt)}</small>
            </button>
          ))}
        </section>
        {selected ? (
          <ThreadView key={selected} customerId={selected} />
        ) : (
          <Paper className="chat-thread empty-state" variant="outlined">
            Selecione uma conversa ou abra uma com um cliente.
          </Paper>
        )}
      </div>
    </Stack>
  );
}

function ThreadView({ customerId }: { customerId: string }) {
  const cache = useQueryClient();
  const thread = useQuery({
    queryKey: ["conversation", customerId],
    queryFn: () => api<Thread>("/conversations/" + customerId),
    refetchInterval: 10_000,
  });
  const invalidate = () => {
    void cache.invalidateQueries({ queryKey: ["conversation", customerId] });
    void cache.invalidateQueries({ queryKey: ["conversations"] });
    void cache.invalidateQueries({ queryKey: ["crm", "customers"] });
  };
  const [mode, setMode] = useState<"Outbound" | "Inbound" | "Note">("Outbound");
  const [channel, setChannel] = useState<Channel | null>(null);
  const [text, setText] = useState("");
  const customer = thread.data?.customer;
  const effectiveChannel: Channel =
    channel ?? (customer?.whatsApp ? "WhatsApp" : "Phone");
  const whatsApp = thread.data?.whatsApp;
  const isWhatsAppSend = mode === "Outbound" && effectiveChannel === "WhatsApp";
  // Inside the 24-hour window the message goes through the API; outside it, only the app can start a conversation.
  const sendsByApi = isWhatsAppSend && !!whatsApp?.connected && whatsApp.windowOpen && !whatsApp.quotaReached;
  const opensWhatsApp = isWhatsAppSend && !sendsByApi;
  const missingNumber = opensWhatsApp && !customer?.whatsApp;
  const add = useMutation({
    mutationFn: () =>
      api<Message>(`/conversations/${customerId}/messages`, {
        method: "POST",
        body: JSON.stringify({
          direction: mode,
          channel: mode === "Note" ? "Other" : effectiveChannel,
          text,
          occurredAt: null,
        }),
      }),
    onSuccess: () => {
      setText("");
      invalidate();
    },
  });
  const remove = useMutation({
    mutationFn: (id: string) =>
      api<void>("/conversations/messages/" + id, { method: "DELETE" }),
    onSuccess: invalidate,
  });
  const send = useMutation({
    mutationFn: () =>
      api(`/whatsapp/${customerId}/send`, {
        method: "POST",
        body: JSON.stringify({ text }),
      }),
    onSuccess: () => {
      setText("");
      invalidate();
    },
  });
  const agent = useMutation({
    mutationFn: (action: "takeover" | "release") =>
      api(`/whatsapp/${customerId}/${action}`, { method: "POST" }),
    onSuccess: invalidate,
  });
  const end = useRef<HTMLDivElement>(null);
  const count = thread.data?.messages.length ?? 0;
  useEffect(() => {
    end.current?.scrollIntoView({ block: "nearest" });
  }, [count]);
  if (thread.isPending)
    return (
      <Paper className="chat-thread" variant="outlined">
        <p role="status">Carregando…</p>
      </Paper>
    );
  if (thread.isError)
    return <Alert severity="error">{thread.error.message}</Alert>;
  const submit = () => {
    if (!text.trim()) return;
    if (sendsByApi) {
      send.mutate();
      return;
    }
    // Opened inside the click so the browser does not treat it as a blocked popup.
    if (opensWhatsApp && customer?.whatsApp)
      window.open(
        whatsAppUrl(customer.whatsApp, text.trim()),
        "_blank",
        "noopener,noreferrer",
      );
    add.mutate();
  };
  return (
    <Paper className="chat-thread" variant="outlined">
      <header className="chat-header">
        <div>
          <h2>{customer!.name}</h2>
          <p>
            {[customer!.whatsApp || customer!.phone, customer!.email]
              .filter(Boolean)
              .join(" · ") || "Sem contato cadastrado"}
          </p>
        </div>
        <div className="lead-links">
          {whatsApp?.agentEnabled && (
            <>
              <Chip
                size="small"
                color={whatsApp.agentPaused ? "default" : "primary"}
                label={whatsApp.agentPaused ? "Com você" : "Agente atendendo"}
                title={whatsApp.pauseReason ?? undefined}
              />
              <Button
                size="small"
                disabled={agent.isPending}
                onClick={() =>
                  agent.mutate(whatsApp.agentPaused ? "release" : "takeover")
                }
              >
                {whatsApp.agentPaused ? "Devolver ao agente" : "Assumir"}
              </Button>
            </>
          )}
          <Button
            size="small"
            component={Link}
            to={"/app/quotes/new?customerId=" + customerId}
          >
            Orçar
          </Button>
          <Button
            size="small"
            component={Link}
            to={"/app/agenda?customer=" + customerId}
          >
            Agendar
          </Button>
        </div>
      </header>
      <div className="chat-messages" aria-live="polite">
        {thread.data.messages.length === 0 && (
          <p className="chat-empty">Nenhum registro com este cliente ainda.</p>
        )}
        {thread.data.messages.map((m) => (
          <div key={m.id} className={"bubble bubble-" + m.direction.toLowerCase()}>
            <p>
              {m.quoteId ? (
                <Link to={"/app/quotes/" + m.quoteId}>{m.text}</Link>
              ) : (
                m.text
              )}
            </p>
            <small>
              {m.direction === "Note"
                ? "Nota"
                : m.direction === "Event"
                  ? "Automático"
                  : m.isAgent
                    ? "Agente de IA"
                    : channels[m.channel]}{" "}
              · {dateTimeLabel(m.occurredAt)}
              {m.direction !== "Event" && (
                <IconButton
                  size="small"
                  aria-label="Remover registro"
                  disabled={remove.isPending}
                  onClick={() => remove.mutate(m.id)}
                >
                  <DeleteOutlined fontSize="inherit" />
                </IconButton>
              )}
            </small>
          </div>
        ))}
        <div ref={end} />
      </div>
      <form
        className="chat-composer"
        onSubmit={(e) => {
          e.preventDefault();
          submit();
        }}
      >
        <div className="chat-composer-options">
          <ToggleButtonGroup
            exclusive
            size="small"
            value={mode}
            onChange={(_, value: typeof mode | null) => value && setMode(value)}
            aria-label="Tipo de registro"
          >
            <ToggleButton value="Outbound">Enviar</ToggleButton>
            <ToggleButton value="Inbound">Resposta do cliente</ToggleButton>
            <ToggleButton value="Note">Nota</ToggleButton>
          </ToggleButtonGroup>
          {mode !== "Note" && (
            <TextField
              select
              size="small"
              label="Canal"
              sx={{ maxWidth: 170 }}
              value={effectiveChannel}
              onChange={(e) => setChannel(e.target.value as Channel)}
            >
              {Object.entries(channels).map(([value, label]) => (
                <MenuItem key={value} value={value}>
                  {label}
                </MenuItem>
              ))}
            </TextField>
          )}
        </div>
        <TextField
          multiline
          minRows={2}
          maxRows={6}
          label={
            mode === "Inbound"
              ? "O que o cliente respondeu?"
              : mode === "Note"
                ? "Anotação interna"
                : "Mensagem"
          }
          value={text}
          onChange={(e) => setText(e.target.value)}
          slotProps={{ htmlInput: { maxLength: 2000 } }}
        />
        {missingNumber && (
          <Alert severity="warning">
            Este cliente não tem WhatsApp cadastrado.{" "}
            <Link to="/app/customers">Atualize o cadastro</Link> ou escolha
            outro canal.
          </Alert>
        )}
        {whatsApp?.connected && whatsApp.quotaReached && (
          <Alert severity="warning">
            Limite gratuito deste mês atingido. Continue pelo seu WhatsApp e
            registre aqui.
          </Alert>
        )}
        {whatsApp?.pauseReason && whatsApp.agentEnabled && (
          <Alert severity="info">{whatsApp.pauseReason}</Alert>
        )}
        {add.isError && <Alert severity="error">{add.error.message}</Alert>}
        {send.isError && <Alert severity="error">{send.error.message}</Alert>}
        {agent.isError && <Alert severity="error">{agent.error.message}</Alert>}
        {remove.isError && (
          <Alert severity="error">{remove.error.message}</Alert>
        )}
        <Button
          type="submit"
          variant="contained"
          sx={{ alignSelf: "flex-end" }}
          disabled={add.isPending || send.isPending || !text.trim() || missingNumber}
        >
          {sendsByApi
            ? "Enviar pelo WhatsApp"
            : opensWhatsApp
              ? "Abrir WhatsApp e registrar"
              : mode === "Outbound"
                ? "Registrar envio"
                : "Registrar"}
        </Button>
      </form>
    </Paper>
  );
}
