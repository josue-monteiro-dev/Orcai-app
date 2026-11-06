import { useState } from "react";
import {
  Alert,
  Button,
  IconButton,
  Paper,
  Stack,
  TextField,
} from "@mui/material";
import { DeleteOutlined } from "@mui/icons-material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./api";
import { useBusinessSettings, type BusinessSettings } from "./planApi";
import SecuritySection from "./SecuritySection";

type Knowledge = { id: string; title: string; content: string };

/** What each business tunes for itself. Platform-wide values live in Administração. */
export default function Preferences() {
  const settings = useBusinessSettings();
  return (
    <Stack spacing={3}>
      <div className="page-title">
        <div>
          <h1>Preferências</h1>
          <p>Como o Orçaí trabalha para a sua empresa.</p>
        </div>
      </div>
      {settings.isPending && <p role="status">Carregando…</p>}
      {settings.isError && <Alert severity="error">{settings.error.message}</Alert>}
      {settings.data && <SettingsForm initial={settings.data} />}
      <KnowledgeSection />
      <SecuritySection />
    </Stack>
  );
}

function SettingsForm({ initial }: { initial: BusinessSettings }) {
  const cache = useQueryClient();
  const [form, setForm] = useState(initial);
  const save = useMutation({
    mutationFn: () =>
      api<BusinessSettings>("/business/settings", {
        method: "PUT",
        body: JSON.stringify(form),
      }),
    onSuccess: () => {
      void cache.invalidateQueries({ queryKey: ["business-settings"] });
      void cache.invalidateQueries({ queryKey: ["crm"] });
      void cache.invalidateQueries({ queryKey: ["notifications"] });
    },
  });
  const number = (key: keyof BusinessSettings, label: string) => (
    <TextField
      label={label}
      type="number"
      value={form[key] ?? ""}
      onChange={(e) => setForm((x) => ({ ...x, [key]: Number(e.target.value) }))}
    />
  );
  const text = (key: keyof BusinessSettings, label: string, helperText?: string, rows = 1) => (
    <TextField
      label={label}
      multiline={rows > 1}
      minRows={rows > 1 ? rows : undefined}
      helperText={helperText}
      value={form[key] ?? ""}
      onChange={(e) => setForm((x) => ({ ...x, [key]: e.target.value }))}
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
        <h2>Orçamentos</h2>
        {number("defaultQuoteValidityDays", "Validade padrão (dias)")}
        {text("defaultQuoteNotes", "Observações padrão para o cliente", undefined, 2)}
        {text(
          "quoteMessageTemplate",
          "Mensagem padrão de envio",
          "Variáveis: {cliente}, {valor}, {link}, {empresa}, {numero}. O {link} é obrigatório.",
          5,
        )}
        <h2>Agente de IA</h2>
        {text("agentName", "Como o agente se apresenta")}
        {text("agentTone", "Tom do agente", "Exemplo: cordial, formal, descontraído.")}
        <h2>CRM e avisos</h2>
        <div className="config-grid">
          {number("leadStaleHours", "Oportunidade parada após (horas)")}
          {number("reactivationNoResponseDays", "Sem resposta após (dias)")}
          {number("reactivationLostWindowDays", "Retomar recusados de até (dias)")}
          {number("reactivationReturnDays", "Sugerir retorno após (dias)")}
          {number("quoteExpiringDays", "Avisar validade com antecedência (dias)")}
          {number("appointmentReminderHours", "Lembrete de compromisso (horas antes)")}
        </div>
        {save.isError && <Alert severity="error">{save.error.message}</Alert>}
        {save.isSuccess && <Alert severity="success">Preferências salvas.</Alert>}
        <div>
          <Button type="submit" variant="contained" disabled={save.isPending}>
            {save.isPending ? "Salvando…" : "Salvar preferências"}
          </Button>
        </div>
      </Stack>
    </Paper>
  );
}

function KnowledgeSection() {
  const cache = useQueryClient();
  const entries = useQuery({
    queryKey: ["knowledge"],
    queryFn: () => api<Knowledge[]>("/knowledge"),
  });
  const [title, setTitle] = useState("");
  const [content, setContent] = useState("");
  const refresh = () => void cache.invalidateQueries({ queryKey: ["knowledge"] });
  const add = useMutation({
    mutationFn: () =>
      api("/knowledge", {
        method: "POST",
        body: JSON.stringify({ title, content }),
      }),
    onSuccess: () => {
      setTitle("");
      setContent("");
      refresh();
    },
  });
  const remove = useMutation({
    mutationFn: (id: string) => api<void>("/knowledge/" + id, { method: "DELETE" }),
    onSuccess: refresh,
  });
  return (
    <Paper variant="outlined" sx={{ p: 3 }}>
      <Stack spacing={2}>
        <div>
          <h2>Base de conhecimento do agente</h2>
          <p className="plan-copy">
            Horários, região atendida, formas de pagamento, garantias. O agente
            usa estas informações para responder. Preços vêm sempre do catálogo.
          </p>
        </div>
        {entries.isError && <Alert severity="error">{entries.error.message}</Alert>}
        {entries.data?.map((x) => (
          <Paper key={x.id} variant="outlined" className="record-row crm-row">
            <div>
              <h3>{x.title}</h3>
              <p>{x.content}</p>
            </div>
            <IconButton
              aria-label={"Excluir " + x.title}
              disabled={remove.isPending}
              onClick={() => remove.mutate(x.id)}
            >
              <DeleteOutlined />
            </IconButton>
          </Paper>
        ))}
        <Stack
          component="form"
          spacing={2}
          onSubmit={(e) => {
            e.preventDefault();
            add.mutate();
          }}
        >
          <TextField
            required
            label="Título"
            value={title}
            onChange={(e) => setTitle(e.target.value)}
            slotProps={{ htmlInput: { maxLength: 120 } }}
          />
          <TextField
            required
            multiline
            minRows={2}
            label="Conteúdo"
            value={content}
            onChange={(e) => setContent(e.target.value)}
            slotProps={{ htmlInput: { maxLength: 2000 } }}
          />
          {add.isError && <Alert severity="error">{add.error.message}</Alert>}
          <div>
            <Button type="submit" disabled={add.isPending}>
              Adicionar informação
            </Button>
          </div>
        </Stack>
      </Stack>
    </Paper>
  );
}
