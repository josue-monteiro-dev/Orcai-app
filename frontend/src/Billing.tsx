import { useEffect, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { Alert, Button, Chip, Paper, Stack, ToggleButton, ToggleButtonGroup } from "@mui/material";
import { CreditCard, Pix, WhatsApp } from "@mui/icons-material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./api";
import { money } from "./format";

export type BillingOverview = {
  checkoutAvailable: boolean;
  planCode: string;
  trialEndsAt: string | null;
  paidThrough: string | null;
  /** Free access earned by referrals. */
  bonusUntil: string | null;
  accessUntil: string | null;
  unlimited: boolean;
  expired: boolean;
  onTrial: boolean;
  recurringPlanCode: string | null;
  /** 1 (monthly) or 12 (annual) for the active card subscription. */
  recurringMonths: number | null;
  canRenewPix: boolean;
  pending: { planCode: string; method: "Card" | "Pix"; months: number; checkoutUrl: string } | null;
  /** Right of withdrawal: the latest purchase can be undone, with a full refund, until this moment. */
  withdrawal: { until: string; amount: number; planCode: string; months: number } | null;
  plans: {
    code: string;
    name: string;
    monthlyPrice: number;
    includesAgent: boolean;
    /** Twelve months with the discount; null when the plan has no annual option. */
    annualPrice: number | null;
    annualDiscountPercent: number;
  }[];
};

type Period = "monthly" | "annual";

export const supportWhatsApp = "https://wa.me/5517991055302";
const day = 24 * 60 * 60 * 1000;
const date = (value: string) => new Date(value).toLocaleDateString("pt-BR");

export const useBilling = () =>
  useQuery({
    queryKey: ["billing"],
    queryFn: () => api<BillingOverview>("/billing"),
  });

/** Trial countdown and the expired notice, above every page of the workspace. */
export function AccessBanner() {
  const billing = useBilling();
  const d = billing.data;
  if (!d || d.unlimited) return null;
  if (d.expired)
    return (
      <Alert
        severity="warning"
        sx={{ mb: 3 }}
        action={
          <Button component={Link} to="/app/plan" color="inherit" size="small">
            Assinar
          </Button>
        }
      >
        Seu período de acesso terminou. Seus dados continuam salvos; assine um
        plano para voltar a criar e enviar orçamentos.
      </Alert>
    );
  if (!d.onTrial || !d.trialEndsAt) return null;
  const left = Math.max(1, Math.ceil((new Date(d.trialEndsAt).getTime() - Date.now()) / day));
  return (
    <Alert
      severity="info"
      sx={{ mb: 3 }}
      action={
        <Button component={Link} to="/app/plan" color="inherit" size="small">
          Ver planos
        </Button>
      }
    >
      Teste grátis: {left === 1 ? "falta 1 dia" : `faltam ${left} dias`} (até{" "}
      {date(d.trialEndsAt)}).
    </Alert>
  );
}

/** Plan purchase through the Asaas hosted page. Card and payer data are typed there, never here. */
export function SubscriptionPanel() {
  const cache = useQueryClient();
  const billing = useBilling();
  const refresh = () => {
    void cache.invalidateQueries({ queryKey: ["billing"] });
    void cache.invalidateQueries({ queryKey: ["plan"] });
  };
  const [period, setPeriod] = useState<Period>("monthly");
  const start = useMutation({
    mutationFn: (v: { planCode: string; method: "card" | "pix"; period: Period }) =>
      api<{ url: string }>("/billing/checkout", { method: "POST", body: JSON.stringify(v) }),
    onSuccess: (result) => window.location.assign(result.url),
  });
  const sync = useMutation({
    mutationFn: () => api<void>("/billing/sync", { method: "POST" }),
    onSettled: refresh,
  });
  const cancel = useMutation({
    mutationFn: () => api<void>("/billing/cancel", { method: "POST" }),
    onSuccess: refresh,
  });
  const withdraw = useMutation({
    mutationFn: () => api<void>("/billing/withdraw", { method: "POST" }),
    onSettled: refresh,
  });

  // Back from Asaas: confirm right away instead of waiting for the webhook.
  const returned = useRef(false);
  useEffect(() => {
    if (returned.current || !window.location.hash.startsWith("#payment=")) return;
    returned.current = true;
    if (window.location.hash === "#payment=return") sync.mutate();
    window.history.replaceState(null, "", window.location.pathname);
  }, [sync]);

  if (billing.isPending) return null;
  if (billing.isError) return <Alert severity="error">{billing.error.message}</Alert>;
  const d = billing.data;
  const now = Date.now();
  const paid = d.paidThrough && new Date(d.paidThrough).getTime() > now;
  const busy = start.isPending || sync.isPending || cancel.isPending || withdraw.isPending;
  // The deadline is the start of the day after the last one; show the last day itself.
  const withdrawalLastDay = d.withdrawal ? new Date(new Date(d.withdrawal.until).getTime() - 1).toLocaleDateString("pt-BR") : "";
  const annualDiscount = Math.max(0, ...d.plans.map((plan) => (plan.annualPrice ? plan.annualDiscountPercent : 0)));
  const annual = period === "annual" && annualDiscount > 0;
  const shownPlans = annual ? d.plans.filter((plan) => plan.annualPrice) : d.plans;

  return (
    <Paper variant="outlined" sx={{ p: 3 }}>
      <Stack spacing={2}>
        <div className="subscription-head">
          <h2>Assinatura</h2>
          {d.unlimited ? (
            <Chip size="small" label="Acesso liberado" color="success" />
          ) : d.expired ? (
            <Chip size="small" label="Acesso vencido" color="warning" />
          ) : d.recurringPlanCode ? (
            <Chip
              size="small"
              label={d.recurringMonths === 12 ? "Cartão anual ativo" : "Cartão recorrente ativo"}
              color="success"
            />
          ) : paid ? (
            <Chip size="small" label="Pago" color="success" />
          ) : (
            d.onTrial && <Chip size="small" label="Teste grátis" color="primary" />
          )}
        </div>
        <p className="plan-copy">
          {d.unlimited
            ? "Sua conta está liberada sem prazo."
            : d.expired
              ? "Seus dados continuam salvos. Assine para voltar a criar e enviar orçamentos."
              : paid
                ? `Pago até ${date(d.paidThrough!)}.${d.recurringPlanCode ? ` A renovação é automática no cartão, ${d.recurringMonths === 12 ? "uma vez por ano" : "todo mês"}.` : " Renove com Pix nos 7 dias antes do vencimento."}`
                : d.onTrial && d.trialEndsAt
                  ? `Seu teste grátis vai até ${date(d.trialEndsAt)}. Assine quando quiser; o pagamento começa a contar a partir de hoje.`
                  : ""}
        </p>
        {d.bonusUntil && new Date(d.bonusUntil).getTime() > now && (
          <Alert severity="success">
            Você ganhou acesso grátis por indicação até {date(d.bonusUntil)}.
          </Alert>
        )}
        {sync.isPending && <Alert severity="info">Confirmando seu pagamento…</Alert>}
        {sync.isSuccess && paid && <Alert severity="success">Pagamento confirmado. Obrigado!</Alert>}
        {d.pending && (
          <Alert
            severity="info"
            action={
              <Button color="inherit" size="small" href={d.pending.checkoutUrl}>
                Continuar
              </Button>
            }
          >
            Há um pagamento em aberto. Se você já pagou, a confirmação chega em
            alguns minutos.
          </Alert>
        )}
        {d.withdrawal && (
          <Alert
            severity="info"
            action={
              <Button
                color="inherit"
                size="small"
                disabled={busy}
                onClick={() => {
                  if (
                    window.confirm(
                      `Desistir da compra e receber ${money(d.withdrawal!.amount)} de volta? O acesso pago termina agora${d.recurringPlanCode ? " e a renovação automática é cancelada" : ""}.`,
                    )
                  )
                    withdraw.mutate();
                }}
              >
                Desistir da compra
              </Button>
            }
          >
            Direito de arrependimento: até {withdrawalLastDay} você pode desistir desta compra e
            receber de volta {money(d.withdrawal.amount)}, sem precisar justificar.
          </Alert>
        )}
        {withdraw.isSuccess && (
          <Alert severity="success">
            Compra cancelada e reembolso solicitado. O valor volta pelo mesmo meio de pagamento:
            no Pix, em instantes; no cartão, pode levar até duas faturas para aparecer.
          </Alert>
        )}
        {[start.error, sync.error, cancel.error, withdraw.error].map(
          (error, i) => error && <Alert key={i} severity="error">{error.message}</Alert>,
        )}
        {!d.checkoutAvailable ? (
          <Alert
            severity="info"
            action={
              <Button color="inherit" size="small" href={supportWhatsApp} target="_blank" rel="noopener noreferrer" startIcon={<WhatsApp />}>
                Falar conosco
              </Button>
            }
          >
            O pagamento online ainda não está disponível. Fale com a gente para
            assinar.
          </Alert>
        ) : d.recurringPlanCode ? (
          <div>
            <Button
              color="error"
              disabled={busy}
              onClick={() => {
                if (window.confirm("Cancelar a renovação automática? Você continua com acesso até o fim do período pago."))
                  cancel.mutate();
              }}
            >
              Cancelar renovação automática
            </Button>
          </div>
        ) : (
          <Stack spacing={2}>
            {annualDiscount > 0 && (
              <ToggleButtonGroup
                exclusive
                size="small"
                value={period}
                onChange={(_, value: Period | null) => value && setPeriod(value)}
                aria-label="Período de pagamento"
                sx={{ alignSelf: "flex-start" }}
              >
                <ToggleButton value="monthly">Mensal</ToggleButton>
                <ToggleButton value="annual">Anual · {annualDiscount}% off</ToggleButton>
              </ToggleButtonGroup>
            )}
            <div className="subscription-plans">
              {shownPlans.map((plan) => (
                <Paper key={plan.code} variant="outlined" className="subscription-plan">
                  <strong>{plan.name}</strong>
                  {annual && plan.annualPrice ? (
                    <>
                      <span className="subscription-price">
                        {money(plan.annualPrice)}
                        <small>/ano</small>
                      </span>
                      <span className="subscription-saving">
                        Equivale a {money(plan.annualPrice / 12)}/mês · economia de{" "}
                        {money(plan.monthlyPrice * 12 - plan.annualPrice)} por ano
                      </span>
                    </>
                  ) : (
                    <span className="subscription-price">
                      {money(plan.monthlyPrice)}
                      <small>/mês</small>
                    </span>
                  )}
                  {plan.code === d.planCode && paid && <Chip size="small" label="Plano atual" />}
                  <Button
                    variant="contained"
                    startIcon={<CreditCard />}
                    disabled={busy}
                    onClick={() => start.mutate({ planCode: plan.code, method: "card", period: annual ? "annual" : "monthly" })}
                  >
                    {annual ? "Assinar anual no cartão" : "Assinar no cartão"}
                  </Button>
                  <Button
                    variant="outlined"
                    startIcon={<Pix />}
                    disabled={busy || !d.canRenewPix}
                    onClick={() => start.mutate({ planCode: plan.code, method: "pix", period: annual ? "annual" : "monthly" })}
                  >
                    {annual ? "Pagar 1 ano no Pix" : "Pagar 1 mês no Pix"}
                  </Button>
                </Paper>
              ))}
            </div>
          </Stack>
        )}
        <small className="metric-note">
          Pagamento processado pelo Asaas. No cartão, a cobrança é automática a
          cada mês ou, no plano anual, uma vez por ano; no Pix, você paga um
          período por vez. Em até 7 dias depois de cada compra você pode desistir
          e receber o valor de volta.
        </small>
      </Stack>
    </Paper>
  );
}
