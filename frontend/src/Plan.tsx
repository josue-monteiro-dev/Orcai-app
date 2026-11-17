import { useState } from "react";
import {
  Alert,
  Button,
  Chip,
  FormControlLabel,
  LinearProgress,
  Paper,
  Stack,
  Switch,
  TextField,
} from "@mui/material";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { api } from "./api";
import { money } from "./format";
import { usePlan, type PlanOverview } from "./planApi";
import { SubscriptionPanel } from "./Billing";
import ReferralCard from "./Referral";

function Usage({ label, used, limit }: { label: string; used: number; limit: number }) {
  return (
    <div>
      <div className="usage-row">
        <span>{label}</span>
        <strong>
          {used} de {limit}
        </strong>
      </div>
      <LinearProgress
        variant="determinate"
        value={limit ? Math.min(100, (used / limit) * 100) : 0}
        aria-label={label}
      />
    </div>
  );
}

export default function Plan() {
  const plan = usePlan();
  if (plan.isPending) return <p role="status">Carregando…</p>;
  if (plan.isError) return <Alert severity="error">{plan.error.message}</Alert>;
  const d = plan.data;
  return (
    <Stack spacing={3}>
      <div className="page-title">
        <div>
          <h1>Plano e IA</h1>
          <p>O que está incluído no seu plano e quanto já foi usado neste mês.</p>
        </div>
        <Chip
          color="primary"
          label={"Plano " + d.planName + " · " + money(d.monthlyPrice) + "/mês"}
        />
      </div>
      <SubscriptionPanel />
      <ReferralCard />
      {!d.aiAvailable && (
        <Alert severity="warning">
          A IA não está habilitada neste ambiente. A mensagem padrão continua
          disponível.
        </Alert>
      )}
      <Paper variant="outlined" sx={{ p: 3 }}>
        <Stack spacing={2.5}>
          {d.monthlyQuotes > 0 && (
            <Usage label="Orçamentos criados" used={d.quotesUsed} limit={d.monthlyQuotes} />
          )}
          <Usage
            label="Mensagens de orçamento com IA"
            used={d.aiMessagesUsed}
            limit={d.monthlyAiMessages}
          />
          {d.includesAgent && (
            <Usage
              label="Conversas atendidas pelo agente"
              used={d.agentConversationsUsed}
              limit={d.monthlyAgentConversations}
            />
          )}
          {d.includesAgent && (
            <Usage
              label="Mensagens enviadas pelo WhatsApp conectado"
              used={d.whatsAppMessagesUsed}
              limit={d.monthlyWhatsAppMessages}
            />
          )}
          <small className="metric-note">
            Cada cliente atendido pelo agente conta uma conversa por dia. Ao
            atingir o limite, novos clientes são passados para você. Sem cobrança
            da Meta: os envios param dentro da cota gratuita mensal, e você
            continua respondendo pelo seu WhatsApp.
          </small>
        </Stack>
      </Paper>
      {!d.includesAgent ? (
        <Paper variant="outlined" sx={{ p: 3 }}>
          <h2>Plano com agente</h2>
          <p className="plan-copy">
            Um agente de IA atende no WhatsApp da sua empresa, tira dúvidas e
            envia orçamentos com os preços do seu catálogo. No seu plano, a IA
            escreve a mensagem e você copia e envia.
            {d.upgrade &&
              ` O plano ${d.upgrade.name} custa ${money(d.upgrade.monthlyPrice)} por mês, sem cobrança da Meta.`}{" "}
            Para mudar de plano, assine o plano com agente acima.
          </p>
        </Paper>
      ) : d.whatsAppAvailable ? (
        <ConnectionForm key={d.connection?.phoneNumberId ?? "new"} plan={d} />
      ) : (
        <Alert severity="warning">
          A integração com o WhatsApp ainda não foi habilitada neste ambiente.
        </Alert>
      )}
    </Stack>
  );
}

function ConnectionForm({ plan }: { plan: PlanOverview }) {
  const cache = useQueryClient();
  const connection = plan.connection;
  const [phoneNumberId, setPhoneNumberId] = useState(connection?.phoneNumberId ?? "");
  const [accessToken, setAccessToken] = useState("");
  const [agentEnabled, setAgentEnabled] = useState(connection?.agentEnabled ?? false);
  const [instructions, setInstructions] = useState(connection?.agentInstructions ?? "");
  const refresh = () => {
    setAccessToken("");
    void cache.invalidateQueries({ queryKey: ["plan"] });
  };
  const save = useMutation({
    mutationFn: () =>
      api("/whatsapp/connection", {
        method: "PUT",
        body: JSON.stringify({
          phoneNumberId,
          accessToken: accessToken || null,
          agentEnabled,
          agentInstructions: instructions || null,
        }),
      }),
    onSuccess: refresh,
  });
  const remove = useMutation({
    mutationFn: () => api<void>("/whatsapp/connection", { method: "DELETE" }),
    onSuccess: refresh,
  });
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
        <h2>WhatsApp da empresa</h2>
        {connection && (
          <Alert severity="success">
            Conectado{connection.displayPhone ? ": " + connection.displayPhone : ""}.
          </Alert>
        )}
        <TextField
          required
          label="ID do número (Phone Number ID)"
          value={phoneNumberId}
          onChange={(e) => setPhoneNumberId(e.target.value)}
          slotProps={{ htmlInput: { maxLength: 64 } }}
        />
        <TextField
          required={!connection}
          type="password"
          autoComplete="off"
          label={connection ? "Novo token de acesso (opcional)" : "Token de acesso"}
          value={accessToken}
          onChange={(e) => setAccessToken(e.target.value)}
          slotProps={{ htmlInput: { maxLength: 1024 } }}
          helperText="Guardado criptografado e nunca exibido de novo."
        />
        <TextField
          label="URL do webhook na Meta"
          value={plan.webhookUrl}
          slotProps={{ input: { readOnly: true } }}
        />
        <FormControlLabel
          control={
            <Switch
              checked={agentEnabled}
              onChange={(e) => setAgentEnabled(e.target.checked)}
            />
          }
          label="Agente de IA responde os clientes"
        />
        <TextField
          label="O que o agente deve saber sobre a empresa"
          placeholder="Região de atendimento, horários, formas de pagamento…"
          multiline
          minRows={3}
          value={instructions}
          onChange={(e) => setInstructions(e.target.value)}
          slotProps={{ htmlInput: { maxLength: 2000 } }}
          helperText="O agente usa apenas o seu catálogo para preços e passa para você o que estiver fora dele."
        />
        {save.isError && <Alert severity="error">{save.error.message}</Alert>}
        {remove.isError && <Alert severity="error">{remove.error.message}</Alert>}
        {save.isSuccess && <Alert severity="success">Configurações salvas.</Alert>}
        <div className="lead-links">
          <Button type="submit" variant="contained" disabled={save.isPending}>
            {save.isPending ? "Validando…" : "Salvar"}
          </Button>
          {connection && (
            <Button
              color="error"
              disabled={remove.isPending}
              onClick={() => remove.mutate()}
            >
              Desconectar
            </Button>
          )}
        </div>
      </Stack>
    </Paper>
  );
}
