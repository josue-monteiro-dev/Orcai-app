import { useState } from "react";
import { Alert, Button, Paper, Stack, TextField } from "@mui/material";
import { ContentCopyOutlined, WhatsApp } from "@mui/icons-material";
import { useQuery } from "@tanstack/react-query";
import { api } from "./api";

type ReferralOverview = {
  code: string;
  referred: number;
  rewarded: number;
  bonusUntil: string | null;
  rewardMonths: number;
  withdrawalDays: number;
};

/** Refer and earn: the business's link, its results and the free months earned. */
export default function ReferralCard() {
  const referral = useQuery({ queryKey: ["referral"], queryFn: () => api<ReferralOverview>("/referral") });
  const [copied, setCopied] = useState(false);
  if (!referral.data) return null;
  const d = referral.data;
  const link = `${window.location.origin}/?ref=${d.code}`;
  const message = `Uso o Orçaí para mandar orçamentos pelo WhatsApp e recomendo. Teste grátis por 7 dias: ${link}`;
  const copy = async () => {
    try {
      await navigator.clipboard.writeText(link);
      setCopied(true);
    } catch {
      setCopied(false);
    }
  };
  return (
    <Paper variant="outlined" sx={{ p: 3 }}>
      <Stack spacing={2}>
        <div>
          <h2 style={{ margin: 0 }}>Indique e ganhe {d.rewardMonths} mês grátis</h2>
          <p className="plan-copy">
            Cada empresa que se cadastrar pelo seu link e assinar um plano vale {d.rewardMonths} mês grátis
            para você. O mês entra depois que a assinatura dela passa dos {d.withdrawalDays} dias.
          </p>
        </div>
        <Stack direction={{ xs: "column", sm: "row" }} spacing={1}>
          <TextField
            size="small"
            label="Seu link de indicação"
            value={link}
            slotProps={{ htmlInput: { readOnly: true } }}
            sx={{ flex: 1 }}
          />
          <Button variant="outlined" startIcon={<ContentCopyOutlined />} onClick={() => void copy()}>
            {copied ? "Copiado" : "Copiar"}
          </Button>
          <Button
            variant="contained"
            startIcon={<WhatsApp />}
            href={`https://wa.me/?text=${encodeURIComponent(message)}`}
            target="_blank"
            rel="noopener noreferrer"
          >
            Enviar no WhatsApp
          </Button>
        </Stack>
        <p className="metric-note" role="status">
          {d.referred} empresa(s) cadastrada(s) pela sua indicação · {d.rewarded} mês(es) grátis ganho(s)
        </p>
        {d.bonusUntil && new Date(d.bonusUntil) > new Date() && (
          <Alert severity="success">
            Você tem acesso grátis por indicação até {new Date(d.bonusUntil).toLocaleDateString("pt-BR")}.
          </Alert>
        )}
        <small className="metric-note">
          Todo orçamento que você envia também leva o seu link no rodapé.
        </small>
      </Stack>
    </Paper>
  );
}
