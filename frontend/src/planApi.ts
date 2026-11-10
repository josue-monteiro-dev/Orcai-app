import { useQuery } from "@tanstack/react-query";
import { api } from "./api";

export type PlanOverview = {
  planCode: string;
  planName: string;
  includesAgent: boolean;
  monthlyPrice: number;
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
  annualPrice: number | null;
  annualDiscountPercent: number;
};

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
