import { useEffect, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { Alert, Button, Chip, Paper, Stack, ToggleButton, ToggleButtonGroup } from "@mui/material";
import { CreditCard, Pix, WhatsApp } from "@mui/icons-material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./api";
import { money } from "./format";
import { offeredPeriods, periodMonths, periodName, periodPrice, type BillingPeriod, type PeriodPrices } from "./planApi";

export type BillingOverview = {
  checkoutAvailable: boolean;
  /** Platform admin account: never pays, so no trial, expiry or plan offer. */
  exempt: boolean;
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
  /** 1 (monthly), 6 (semiannual) or 12 (annual) for the active card subscription. */
  recurringMonths: number | null;
  canRenewPix: boolean;
  pending: { planCode: string; method: "Card" | "Pix"; months: number; checkoutUrl: string } | null;
  /** Right of withdrawal: the latest purchase can be undone, with a full refund, until this moment. */
  withdrawal: { until: string; amount: number; planCode: string; months: number } | null;
  plans: ({
    code: string;
    name: string;
    includesAgent: boolean;
    /** Quotes per month; 0 means no limit. */
    monthlyQuotes: number;
  } & PeriodPrices)[];
};

const cardChip: Record<number, string> = { 6: "Cartão semestral ativo", 12: "Cartão anual ativo" };
const cardRenewal: Record<number, string> = { 6: "a cada 6 meses", 12: "uma vez por ano" };
const pixLabel: Record<BillingPeriod, string> = { monthly: "Pagar 1 mês no Pix", semiannual: "Pagar 6 meses no Pix", annual: "Pagar 1 ano no Pix" };
const cardLabel: Record<BillingPeriod, string> = { monthly: "Assinar no cartão", semiannual: "Assinar semestral no cartão", annual: "Assinar anual no cartão" };
const priceUnit: Record<BillingPeriod, string> = { monthly: "/mês", semiannual: "/6 meses", annual: "/ano" };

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
  const [chosen, setPeriod] = useState<BillingPeriod>("monthly");
  const start = useMutation({
    mutationFn: (v: { planCode: string; method: "card" | "pix"; period: BillingPeriod }) =>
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
  const periods = offeredPeriods(d.plans);
  const period = periods.some((x) => x.period === chosen) ? chosen : "monthly";
  const months = periodMonths[period];
  const shownPlans = d.plans.filter((plan) => periodPrice(plan, period) != null);

  return (
    <Paper variant="outlined" sx={{ p: 3 }}>
      <Stack spacing={2}>
        <div className="subscription-head">
          <h2>Assinatura</h2>
          {d.recurringPlanCode ? (
            <Chip
              size="small"
              label={cardChip[d.recurringMonths ?? 1] ?? "Cartão recorrente ativo"}
              color="success"
            />
          ) : d.unlimited ? (
            <Chip size="small" label={d.exempt ? "Conta de administrador" : "Acesso liberado"} color="success" />
          ) : d.expired ? (
            <Chip size="small" label="Acesso vencido" color="warning" />
          ) : paid ? (
            <Chip size="small" label="Pago" color="success" />
          ) : (
            d.onTrial && <Chip size="small" label="Teste grátis" color="primary" />
          )}
        </div>
        <p className="plan-copy">
          {d.unlimited
            ? d.exempt
              ? "Conta de administrador: sem cobrança de assinatura."
              : "Sua conta está liberada sem prazo."
            : d.expired
              ? "Seus dados continuam salvos. Assine para voltar a criar e enviar orçamentos."
              : paid
                ? `Pago até ${date(d.paidThrough!)}.${d.recurringPlanCode ? ` A renovação é automática no cartão, ${cardRenewal[d.recurringMonths ?? 1] ?? "todo mês"}.` : " Renove com Pix nos 7 dias antes do vencimento."}`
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
        {cancel.isSuccess && !d.recurringPlanCode && (
          <Alert severity="success">
            Assinatura cancelada. Não haverá novas cobranças no cartão
            {paid ? ` e você continua com acesso até ${date(d.paidThrough!)}` : ""}.
          </Alert>
        )}
        {[start.error, sync.error, cancel.error, withdraw.error].map(
          (error, i) => error && <Alert key={i} severity="error">{error.message}</Alert>,
        )}
        {d.recurringPlanCode ? (
          <div>
            <Button
              color="error"
              variant="outlined"
              disabled={busy}
              onClick={() => {
                if (
                  window.confirm(
                    `Cancelar a assinatura? Não haverá novas cobranças no cartão${paid ? ` e você continua com acesso até ${date(d.paidThrough!)}` : ""}.`,
                  )
                )
                  cancel.mutate();
              }}
            >
              Cancelar assinatura
            </Button>
          </div>
        ) : d.exempt ? null : !d.checkoutAvailable ? (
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
        ) : (
          <Stack spacing={2}>
            {periods.length > 1 && <PeriodToggle periods={periods} value={period} onChange={setPeriod} />}
            <div className="subscription-plans">
              {shownPlans.map((plan) => (
                <Paper key={plan.code} variant="outlined" className="subscription-plan">
                  <strong>{plan.name}</strong>
                  <span className="subscription-price">
                    {money(periodPrice(plan, period)!)}
                    <small>{priceUnit[period]}</small>
                  </span>
                  {months > 1 && (
                    <span className="subscription-saving">
                      Equivale a {money(periodPrice(plan, period)! / months)}/mês · economia de{" "}
                      {money(plan.monthlyPrice * months - periodPrice(plan, period)!)} {months === 12 ? "por ano" : "por semestre"}
                    </span>
                  )}
                  <span className="subscription-saving">
                    {plan.monthlyQuotes > 0 ? `Até ${plan.monthlyQuotes} orçamentos por mês` : "Orçamentos ilimitados"}
                  </span>
                  {plan.code === d.planCode && paid && <Chip size="small" label="Plano atual" />}
                  <Button
                    variant="contained"
                    startIcon={<CreditCard />}
                    disabled={busy}
                    onClick={() => start.mutate({ planCode: plan.code, method: "card", period })}
                  >
                    {cardLabel[period]}
                  </Button>
                  <Button
                    variant="outlined"
                    startIcon={<Pix />}
                    disabled={busy || !d.canRenewPix}
                    onClick={() => start.mutate({ planCode: plan.code, method: "pix", period })}
                  >
                    {pixLabel[period]}
                  </Button>
                </Paper>
              ))}
            </div>
          </Stack>
        )}
        {!d.exempt && <small className="metric-note">
          Pagamento processado pelo Asaas. No cartão, a cobrança é automática a
          cada mês, a cada 6 meses ou uma vez por ano, conforme o período; no Pix, você paga um
          período por vez. Em até 7 dias depois de cada compra você pode desistir
          e receber o valor de volta. Você pode cancelar a assinatura a qualquer
          momento aqui mesmo, sem multa; o acesso continua até o fim do período pago.
        </small>}
      </Stack>
    </Paper>
  );
}

/** Monthly, semiannual and annual, each with its discount. Shared by the subscription panel and the public pricing. */
export function PeriodToggle({ periods, value, onChange }: {
  periods: { period: BillingPeriod; discount: number }[];
  value: BillingPeriod;
  onChange: (period: BillingPeriod) => void;
}) {
  return (
    <ToggleButtonGroup
      exclusive
      size="small"
      value={value}
      onChange={(_, next: BillingPeriod | null) => next && onChange(next)}
      aria-label="Período de pagamento"
      sx={{ alignSelf: "flex-start" }}
    >
      {periods.map((x) => (
        <ToggleButton key={x.period} value={x.period}>
          {periodName[x.period]}
          {x.discount > 0 && ` · ${x.discount}% off`}
        </ToggleButton>
      ))}
    </ToggleButtonGroup>
  );
}
