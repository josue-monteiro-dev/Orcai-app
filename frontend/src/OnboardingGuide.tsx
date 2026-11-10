import { useEffect, useState, type ComponentType } from "react";
import { useNavigate } from "react-router-dom";
import { Button, Dialog, DialogContent, IconButton, LinearProgress, Stack, Tooltip, Typography } from "@mui/material";
import {
  ArrowBack,
  ArrowForward,
  BusinessOutlined,
  CalendarMonthOutlined,
  CloseOutlined,
  CreditCardOutlined,
  Inventory2Outlined,
  NotificationsActiveOutlined,
  OpenInFullOutlined,
  PeopleAltOutlined,
  RequestQuoteOutlined,
  SendOutlined,
  TuneOutlined,
  CloseFullscreenOutlined,
} from "@mui/icons-material";
import { api } from "./api";

type Step = {
  title: string;
  description: string;
  detail: string;
  menu: string;
  path: string;
  icon: ComponentType<{ fontSize?: "small" | "medium" | "large" }>;
};

const steps: Step[] = [
  {
    title: "Complete o perfil da empresa",
    description: "Nome, CPF/CNPJ, WhatsApp, endereço e logo aparecem em todos os orçamentos.",
    detail: "Envie o logo em PNG ou JPEG (até 1 MB). Ele sai no orçamento, no link enviado ao cliente e no PDF.",
    menu: "Menu do perfil (topo, à direita) > Configurações",
    path: "/app/settings",
    icon: BusinessOutlined,
  },
  {
    title: "Cadastre seus produtos e serviços",
    description: "Monte o catálogo com o que você vende e quanto cobra.",
    detail: "Informe nome, unidade e preço unitário. Na hora do orçamento, os itens já vêm com o preço preenchido.",
    menu: "Menu > Produtos/Serviços > + Novo produto/serviço",
    path: "/app/products",
    icon: Inventory2Outlined,
  },
  {
    title: "Cadastre seus clientes",
    description: "Guarde nome e contato de quem pede orçamento.",
    detail: "Você também pode criar o cliente na hora, dentro do orçamento, pelo botão Novo cliente.",
    menu: "Menu > Clientes > + Novo cliente",
    path: "/app/customers",
    icon: PeopleAltOutlined,
  },
  {
    title: "Monte o primeiro orçamento",
    description: "Escolha o cliente, adicione os itens e defina desconto e validade.",
    detail: "O total é calculado sozinho. Salve como rascunho para revisar ou já deixe pronto para enviar.",
    menu: "Orçamentos > + Novo orçamento",
    path: "/app/quotes/new",
    icon: RequestQuoteOutlined,
  },
  {
    title: "Envie para o cliente",
    description: "Mande o link pelo WhatsApp para o cliente ver e aprovar, ou baixe o PDF.",
    detail: "Abra o orçamento e use Enviar / compartilhar ou Baixar PDF. Você é avisado quando o cliente abre e quando aprova.",
    menu: "Orçamentos > abra o orçamento",
    path: "/app/quotes",
    icon: SendOutlined,
  },
  {
    title: "Agende o atendimento",
    description: "Marque visitas, execuções e reuniões com seus clientes.",
    detail: "Na Agenda, use + Novo compromisso. Você recebe um lembrete antes do horário.",
    menu: "Menu > Agenda > + Novo compromisso",
    path: "/app/agenda",
    icon: CalendarMonthOutlined,
  },
  {
    title: "Acompanhe as notificações",
    description: "Orçamento visto, aprovado ou vencendo, cobranças em atraso e compromissos próximos.",
    detail: "As mais recentes aparecem no sino no topo da tela; a lista completa fica em Notificações.",
    menu: "Sino no topo da tela",
    path: "/app/notifications",
    icon: NotificationsActiveOutlined,
  },
  {
    title: "Ajuste as preferências",
    description: "Defina a validade padrão, as observações e a mensagem que acompanham os orçamentos.",
    detail: "Assim cada orçamento novo já começa do jeito que você trabalha.",
    menu: "Menu > Preferências",
    path: "/app/preferences",
    icon: TuneOutlined,
  },
  {
    title: "Escolha seu plano",
    description: "Você tem 7 dias de teste grátis com tudo liberado.",
    detail: "Quando quiser, assine no cartão (renovação automática) ou pague um mês no Pix.",
    menu: "Menu > Plano e IA",
    path: "/app/plan",
    icon: CreditCardOutlined,
  },
];

const openEvent = "orcai:onboarding-guide";
/** Opens the guide again from the menu. */
export const openOnboardingGuide = () => window.dispatchEvent(new Event(openEvent));

/** First-steps guide: opens by itself on the account's first sign-in, on any device, and again from the menu. */
export default function OnboardingGuide() {
  const navigate = useNavigate();
  const [open, setOpen] = useState(false);
  const [minimized, setMinimized] = useState(false);
  const [index, setIndex] = useState(0);

  useEffect(() => {
    let active = true;
    void api<{ hasSeen: boolean }>("/business/onboarding-guide")
      .then(async ({ hasSeen }) => {
        if (hasSeen || !active) return;
        // Marked right away, so it does not come back on another device or after a reload.
        await api<void>("/business/onboarding-guide", { method: "PUT" }).catch(() => undefined);
        if (active) setOpen(true);
      })
      .catch(() => undefined);
    const reopen = () => {
      setIndex(0);
      setMinimized(false);
      setOpen(true);
    };
    window.addEventListener(openEvent, reopen);
    return () => {
      active = false;
      window.removeEventListener(openEvent, reopen);
    };
  }, []);

  if (!open) return null;
  const step = steps[index];
  const Icon = step.icon;
  const go = (next: number) => {
    setIndex(next);
    navigate(steps[next].path);
  };
  const close = () => {
    setOpen(false);
    setMinimized(false);
  };

  if (minimized)
    return (
      <Button
        className="onboarding-resume"
        variant="contained"
        startIcon={<OpenInFullOutlined />}
        onClick={() => setMinimized(false)}
        aria-label={`Retomar primeiros passos, etapa ${index + 1} de ${steps.length}`}
      >
        Primeiros passos · {index + 1}/{steps.length}
      </Button>
    );

  return (
    <Dialog open onClose={close} fullWidth maxWidth="sm" aria-labelledby="onboarding-title">
      <DialogContent sx={{ p: { xs: 2.5, sm: 4 } }}>
        <Stack spacing={2.5}>
          <Stack direction="row" spacing={1} sx={{ alignItems: "flex-start", justifyContent: "space-between" }}>
            <div>
              <Typography variant="overline" color="primary">
                Primeiros passos · {index + 1} de {steps.length}
              </Typography>
              <Typography id="onboarding-title" variant="h5">
                Prepare seu Orçaí
              </Typography>
            </div>
            <Stack direction="row">
              <Tooltip title="Minimizar e ver a tela">
                <IconButton
                  aria-label="Minimizar primeiros passos"
                  onClick={() => {
                    setMinimized(true);
                    navigate(step.path);
                  }}
                >
                  <CloseFullscreenOutlined fontSize="small" />
                </IconButton>
              </Tooltip>
              <Tooltip title="Fechar">
                <IconButton aria-label="Fechar primeiros passos" onClick={close}>
                  <CloseOutlined fontSize="small" />
                </IconButton>
              </Tooltip>
            </Stack>
          </Stack>
          <LinearProgress variant="determinate" value={((index + 1) / steps.length) * 100} aria-hidden />
          <Stack direction="row" spacing={2}>
            <span className="feature-icon onboarding-icon">
              <Icon />
            </span>
            <Stack spacing={1}>
              <Typography variant="h6">{step.title}</Typography>
              <Typography>{step.description}</Typography>
              <Typography color="text.secondary" variant="body2">
                {step.detail}
              </Typography>
              <Typography variant="body2" className="onboarding-menu">
                Acesse em: {step.menu}
              </Typography>
            </Stack>
          </Stack>
          <Stack direction="row" spacing={1} sx={{ justifyContent: "space-between" }}>
            <Button startIcon={<ArrowBack />} disabled={index === 0} onClick={() => go(index - 1)}>
              Anterior
            </Button>
            <Stack direction="row" spacing={1}>
              <Button
                variant="outlined"
                onClick={() => {
                  setMinimized(true);
                  navigate(step.path);
                }}
              >
                Ir para a tela
              </Button>
              {index < steps.length - 1 ? (
                <Button variant="contained" endIcon={<ArrowForward />} onClick={() => go(index + 1)}>
                  Próximo
                </Button>
              ) : (
                <Button variant="contained" onClick={close}>
                  Concluir
                </Button>
              )}
            </Stack>
          </Stack>
        </Stack>
      </DialogContent>
    </Dialog>
  );
}
