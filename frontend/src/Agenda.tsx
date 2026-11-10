import { useMemo, useState } from "react";
import { useSearchParams } from "react-router-dom";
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
  TextField,
} from "@mui/material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./api";
import { fromLocalInput, toLocalInput } from "./format";

type Status = "Scheduled" | "Completed" | "Cancelled" | "NoShow";
type Appointment = {
  id: string;
  customerId: string | null;
  customerName: string | null;
  title: string;
  type: string;
  status: Status;
  startsAt: string;
  endsAt: string;
  location: string | null;
  notes: string | null;
};
const types: Record<string, string> = {
  Visit: "Visita",
  Service: "Execução do serviço",
  Meeting: "Reunião",
  Call: "Ligação",
  Other: "Outro",
};
const statuses: Record<Status, string> = {
  Scheduled: "Agendado",
  Completed: "Realizado",
  Cancelled: "Cancelado",
  NoShow: "Cliente faltou",
};
const DAY_MS = 86_400_000;
function weekStart(date: Date) {
  const start = new Date(date.getFullYear(), date.getMonth(), date.getDate());
  start.setDate(start.getDate() - start.getDay());
  return start;
}
function addDays(date: Date, days: number) {
  const next = new Date(date);
  next.setDate(next.getDate() + days);
  return next;
}
const time = (value: string) =>
  new Date(value).toLocaleTimeString("pt-BR", {
    hour: "2-digit",
    minute: "2-digit",
  });
function nextHour(day: Date) {
  const now = new Date();
  const start = new Date(day);
  if (day.toDateString() === now.toDateString())
    start.setHours(now.getHours() + 1, 0, 0, 0);
  else start.setHours(9, 0, 0, 0);
  return start;
}

export default function Agenda() {
  const [params, setParams] = useSearchParams();
  const [start, setStart] = useState(() => weekStart(new Date()));
  const initialCustomer = params.get("customer");
  const [editing, setEditing] = useState<Appointment | { day: Date } | null>(
    initialCustomer ? { day: new Date() } : null,
  );
  const end = useMemo(() => addDays(start, 7), [start]);
  const query = useQuery({
    queryKey: ["agenda", start.toISOString()],
    queryFn: () =>
      api<Appointment[]>(
        "/agenda?from=" +
          encodeURIComponent(start.toISOString()) +
          "&to=" +
          encodeURIComponent(end.toISOString()),
      ),
  });
  const days = Array.from({ length: 7 }, (_, i) => addDays(start, i));
  const today = new Date().toDateString();
  return (
    <Stack spacing={3}>
      <div className="page-title">
        <div>
          <h1>Agenda</h1>
          <p>Visitas, execuções e reuniões com seus clientes.</p>
        </div>
        <Button
          variant="contained"
          onClick={() => setEditing({ day: new Date() })}
        >
          + Novo compromisso
        </Button>
      </div>
      <div className="agenda-nav">
        <Button onClick={() => setStart(addDays(start, -7))} aria-label="Semana anterior">
          ‹
        </Button>
        <Button onClick={() => setStart(weekStart(new Date()))}>Hoje</Button>
        <Button onClick={() => setStart(addDays(start, 7))} aria-label="Próxima semana">
          ›
        </Button>
        <strong>
          {start.toLocaleDateString("pt-BR", { day: "2-digit", month: "short" })}{" "}
          –{" "}
          {new Date(end.getTime() - DAY_MS).toLocaleDateString("pt-BR", {
            day: "2-digit",
            month: "short",
            year: "numeric",
          })}
        </strong>
      </div>
      {query.isError && <Alert severity="error">{query.error.message}</Alert>}
      {query.isPending && <p role="status">Carregando…</p>}
      <div className="week-grid">
        {days.map((day) => {
          const items = (query.data ?? []).filter(
            (x) => new Date(x.startsAt).toDateString() === day.toDateString(),
          );
          return (
            <section
              key={day.toISOString()}
              className={
                "week-day" + (day.toDateString() === today ? " is-today" : "")
              }
              aria-label={day.toLocaleDateString("pt-BR", {
                weekday: "long",
                day: "numeric",
                month: "long",
              })}
            >
              <header>
                <span>
                  {day.toLocaleDateString("pt-BR", { weekday: "short" })}
                </span>
                <strong>{day.getDate()}</strong>
                <Button
                  size="small"
                  aria-label={"Novo compromisso em " + day.toLocaleDateString("pt-BR")}
                  onClick={() => setEditing({ day })}
                >
                  +
                </Button>
              </header>
              {items.map((x) => (
                <Paper
                  key={x.id}
                  component="button"
                  type="button"
                  variant="outlined"
                  className={"appointment status-" + x.status.toLowerCase()}
                  onClick={() => setEditing(x)}
                >
                  <small>
                    {time(x.startsAt)} – {time(x.endsAt)}
                  </small>
                  <strong>{x.title}</strong>
                  {x.customerName && <span>{x.customerName}</span>}
                  {x.status !== "Scheduled" && (
                    <Chip size="small" label={statuses[x.status]} />
                  )}
                </Paper>
              ))}
            </section>
          );
        })}
      </div>
      {editing && (
        <AppointmentDialog
          key={"id" in editing ? editing.id : editing.day.toISOString()}
          appointment={"id" in editing ? editing : null}
          day={"day" in editing ? editing.day : new Date()}
          customerId={"id" in editing ? null : initialCustomer}
          close={() => {
            setEditing(null);
            // The customer from the link applies to that one appointment only.
            if (initialCustomer) setParams({}, { replace: true });
          }}
        />
      )}
    </Stack>
  );
}

function AppointmentDialog({
  appointment,
  day,
  customerId,
  close,
}: {
  appointment: Appointment | null;
  day: Date;
  customerId: string | null;
  close: () => void;
}) {
  const cache = useQueryClient();
  const customers = useQuery({
    queryKey: ["customers"],
    queryFn: () => api<{ id: string; name: string }[]>("/customers"),
  });
  const initial = nextHour(day);
  const [form, setForm] = useState({
    customerId: appointment?.customerId ?? customerId ?? "",
    title: appointment?.title ?? "",
    type: appointment?.type ?? "Visit",
    startsAt: toLocalInput(appointment?.startsAt ?? initial.toISOString()),
    endsAt: toLocalInput(
      appointment?.endsAt ??
        new Date(initial.getTime() + 3_600_000).toISOString(),
    ),
    location: appointment?.location ?? "",
    notes: appointment?.notes ?? "",
  });
  const set = (field: keyof typeof form) => (e: { target: { value: string } }) =>
    setForm((x) => ({ ...x, [field]: e.target.value }));
  const done = () => {
    void cache.invalidateQueries({ queryKey: ["agenda"] });
    void cache.invalidateQueries({ queryKey: ["crm"] });
    void cache.invalidateQueries({ queryKey: ["notifications"] });
    close();
  };
  const save = useMutation({
    mutationFn: () =>
      api<Appointment>("/agenda" + (appointment ? "/" + appointment.id : ""), {
        method: appointment ? "PUT" : "POST",
        body: JSON.stringify({
          customerId: form.customerId || null,
          title: form.title,
          type: form.type,
          startsAt: fromLocalInput(form.startsAt),
          endsAt: fromLocalInput(form.endsAt),
          location: form.location || null,
          notes: form.notes || null,
        }),
      }),
    onSuccess: done,
  });
  const status = useMutation({
    mutationFn: (next: Status) =>
      api<Appointment>(`/agenda/${appointment!.id}/status`, {
        method: "POST",
        body: JSON.stringify({ status: next }),
      }),
    onSuccess: done,
  });
  const busy = save.isPending || status.isPending;
  const error = save.error ?? status.error;
  return (
    <Dialog open onClose={busy ? undefined : close} fullWidth>
      <DialogTitle>
        {appointment ? "Compromisso" : "Novo compromisso"}
      </DialogTitle>
      <DialogContent>
        <Stack
          component="form"
          id="appointment-form"
          spacing={2}
          sx={{ mt: 1 }}
          onSubmit={(e) => {
            e.preventDefault();
            save.mutate();
          }}
        >
          <TextField
            required
            label="Título"
            value={form.title}
            onChange={set("title")}
            slotProps={{ htmlInput: { maxLength: 160 } }}
          />
          <TextField
            select
            label="Cliente"
            value={form.customerId}
            onChange={set("customerId")}
          >
            <MenuItem value="">Sem cliente</MenuItem>
            {customers.data?.map((c) => (
              <MenuItem key={c.id} value={c.id}>
                {c.name}
              </MenuItem>
            ))}
          </TextField>
          <TextField select label="Tipo" value={form.type} onChange={set("type")}>
            {Object.entries(types).map(([value, label]) => (
              <MenuItem key={value} value={value}>
                {label}
              </MenuItem>
            ))}
          </TextField>
          <TextField
            required
            label="Início"
            type="datetime-local"
            value={form.startsAt}
            onChange={set("startsAt")}
            slotProps={{ inputLabel: { shrink: true } }}
          />
          <TextField
            required
            label="Término"
            type="datetime-local"
            value={form.endsAt}
            onChange={set("endsAt")}
            slotProps={{ inputLabel: { shrink: true } }}
          />
          <TextField
            label="Local"
            value={form.location}
            onChange={set("location")}
            slotProps={{ htmlInput: { maxLength: 240 } }}
          />
          <TextField
            label="Observações"
            multiline
            minRows={2}
            value={form.notes}
            onChange={set("notes")}
            slotProps={{ htmlInput: { maxLength: 2000 } }}
          />
          {error && <Alert severity="error">{error.message}</Alert>}
          {appointment && (
            <div className="lead-links">
              <span>Situação: {statuses[appointment.status]}</span>
              {(Object.keys(statuses) as Status[])
                .filter((x) => x !== appointment.status)
                .map((x) => (
                  <Button
                    key={x}
                    size="small"
                    disabled={busy}
                    onClick={() => status.mutate(x)}
                  >
                    {x === "Scheduled" ? "Reabrir" : statuses[x]}
                  </Button>
                ))}
            </div>
          )}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={close} disabled={busy}>
          Fechar
        </Button>
        <Button
          type="submit"
          form="appointment-form"
          variant="contained"
          disabled={busy}
        >
          {save.isPending ? "Salvando…" : "Salvar"}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
