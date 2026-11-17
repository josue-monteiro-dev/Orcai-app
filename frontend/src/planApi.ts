import { useQuery } from "@tanstack/react-query";
import { api } from "./api";

export type PlanOverview = {
  planCode: string;
  planName: string;
  includesAgent: boolean;
  monthlyPrice: number;
  /** Quotes per month; 0 means no limit. */
  monthlyQuotes: number;
  quotesUsed: number;
  monthlyAiMessages: number;
  monthlyAgentConversations: number;
  monthlyWhatsAppMessages: number;
  upgrade: { name: string; monthlyPrice: number } | null;
  aiAvailable: boolean;
  aiMessagesUsed: number;
  agentConversationsUsed: number;
  whatsAppMessagesUsed: number;
  whatsAppAvailable: boolean;
  webhookUrl: string;
  connection: {
    phoneNumberId: string;
    displayPhone: string | null;
    agentEnabled: boolean;
    agentInstructions: string | null;
  } | null;
};
export const usePlan = () =>
  useQuery({
    queryKey: ["plan"],
    queryFn: () => api<PlanOverview>("/plan"),
  });

export type PublicPlan = {
  code: string;
  name: string;
  description: string;
  badge: string | null;
  monthlyPrice: number;
  monthlyAiMessages: number;
  monthlyAgentConversations: number;
  includesAgent: boolean;
  /** Quotes per month; 0 means no limit. */
  monthlyQuotes: number;
} & PeriodPrices;

export type BillingPeriod = "monthly" | "semiannual" | "annual";
/** What each period costs. The longer ones are null when the plan does not offer them. */
export type PeriodPrices = {
  monthlyPrice: number;
  semiannualPrice: number | null;
  semiannualDiscountPercent: number;
  annualPrice: number | null;
  annualDiscountPercent: number;
};
export const periodMonths: Record<BillingPeriod, number> = { monthly: 1, semiannual: 6, annual: 12 };
export const periodName: Record<BillingPeriod, string> = { monthly: "Mensal", semiannual: "Semestral", annual: "Anual" };
export const periodPrice = (plan: PeriodPrices, period: BillingPeriod) =>
  period === "monthly" ? plan.monthlyPrice : period === "semiannual" ? plan.semiannualPrice : plan.annualPrice;
const periodDiscount = (plan: PeriodPrices, period: BillingPeriod) =>
  period === "semiannual" ? plan.semiannualDiscountPercent : period === "annual" ? plan.annualDiscountPercent : 0;
/** Periods at least one plan offers, each with the largest discount among the plans, for the period toggle. */
export const offeredPeriods = (plans: PeriodPrices[]) =>
  (["monthly", "semiannual", "annual"] as BillingPeriod[])
    .map((period) => ({
      period,
      discount: Math.max(0, ...plans.filter((plan) => periodPrice(plan, period) != null).map((plan) => periodDiscount(plan, period))),
    }))
    .filter((x) => x.period === "monthly" || x.discount > 0);

export type BusinessSettings = {
  defaultQuoteValidityDays: number;
  defaultQuoteNotes: string | null;
  quoteMessageTemplate: string;
  agentName: string;
  agentTone: string;
  leadStaleHours: number;
  reactivationNoResponseDays: number;
  reactivationLostWindowDays: number;
  reactivationReturnDays: number;
  quoteExpiringDays: number;
  appointmentReminderHours: number;
};
export const useBusinessSettings = () =>
  useQuery({
    queryKey: ["business-settings"],
    queryFn: () => api<BusinessSettings>("/business/settings"),
  });
