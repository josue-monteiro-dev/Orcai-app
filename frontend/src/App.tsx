import { lazy, Suspense, useEffect, useState, type FormEvent } from "react";
import { Link, Navigate, Route, Routes, useLocation, useNavigate } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  MenuItem,
  Paper,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import {
  ArrowForward,
  CalendarMonthOutlined,
  CheckCircleOutlined,
  Instagram,
  MailOutlined,
  NotificationsActiveOutlined,
  PictureAsPdfOutlined,
  SpaceDashboardOutlined,
  WhatsApp,
} from "@mui/icons-material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { GoogleLogin } from "@react-oauth/google";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { api, ApiError, getSession, refreshSession, setSession } from "./api";
import type { Business, Session } from "./api";
import AuthHeroLayout from "./AuthHeroLayout";
import Brand from "./Brand";
import { LegalLinks, LegalPage } from "./Legal";
import { ForgotPassword, ResetPassword } from "./PasswordReset";
import { ThemeToggle } from "./theme";
import MobileNavigation from "./MobileNavigation";
import NotificationBell from "./NotificationBell";
import { AccessBanner, PeriodToggle } from "./Billing";
import BusinessLogo from "./BusinessLogo";
import OnboardingGuide from "./OnboardingGuide";
import ProfileMenu from "./ProfileMenu";
import PaymentAccount from "./PaymentAccount";
import { segments, storedReferral } from "./signup";
import { money } from "./format";
import { offeredPeriods, periodMonths, periodPrice, type BillingPeriod, type PublicPlan } from "./planApi";

const googleClientId = import.meta.env.VITE_GOOGLE_CLIENT_ID as string | undefined;
// Only used to show which account was connected; the API validates the token.
function googleEmail(credential: string): string | null {
  try {
    const encoded = credential.split(".")[1].replace(/-/g, "+").replace(/_/g, "/");
    const bytes = Uint8Array.from(atob(encoded), (c) => c.charCodeAt(0));
    return JSON.parse(new TextDecoder().decode(bytes)).email ?? null;
  } catch {
    return null;
  }
}

const Catalog = lazy(() => import("./Catalog"));
const Crm = lazy(() => import("./Crm"));
const Agenda = lazy(() => import("./Agenda"));
const Conversations = lazy(() => import("./Conversations"));
const Notifications = lazy(() => import("./Notifications"));
const Plan = lazy(() => import("./Plan"));
const Preferences = lazy(() => import("./Preferences"));
const Admin = lazy(() => import("./Admin"));
const PublicQuote = lazy(() => import("./PublicQuote"));
const Collections = lazy(() =>
  import("./Collections").then((module) => ({ default: module.Collections })),
);
const Dashboard = lazy(() =>
  import("./Collections").then((module) => ({ default: module.Dashboard })),
);
const QuoteList = lazy(() =>
  import("./Quotes").then((module) => ({ default: module.QuoteList })),
);
const QuoteEditor = lazy(() =>
  import("./Quotes").then((module) => ({ default: module.QuoteEditor })),
);
const QuoteDetail = lazy(() =>
  import("./Quotes").then((module) => ({ default: module.QuoteDetail })),
);

/** Prices come from the database. Without them the section stays out rather than showing a stale value. */
function PublicPlans() {
  const plans = useQuery({
    queryKey: ["public-plans"],
    queryFn: () => api<PublicPlan[]>("/public/plans"),
  });
  const [chosen, setPeriod] = useState<BillingPeriod>("monthly");
  if (!plans.data?.length) return null;
  const periods = offeredPeriods(plans.data);
  const period = periods.some((x) => x.period === chosen) ? chosen : "monthly";
  const months = periodMonths[period];
  return (
    <>
      {periods.length > 1 && (
        <div className="pricing-periods">
          <PeriodToggle periods={periods} value={period} onChange={setPeriod} />
        </div>
      )}
      <section className="pricing" aria-label="Planos">
      {plans.data.map((plan) => {
        const total = periodPrice(plan, period);
        return (
        <Paper key={plan.code} className="pricing-card" variant="outlined">
          {plan.badge && <Chip size="small" color="primary" label={plan.badge} />}
          <h3>{plan.name}</h3>
          <strong>
            {money(total != null && months > 1 ? Math.round((total / months) * 100) / 100 : plan.monthlyPrice)}
            <small>/mês</small>
          </strong>
          {total != null && months > 1 ? (
            <span className="pricing-annual">
              cobrado {money(total)} a cada {months === 12 ? "ano" : "6 meses"}
            </span>
          ) : (
            months > 1 && <span className="pricing-annual">só no plano mensal</span>
          )}
          <p>{plan.description}</p>
          <ul>
            <li>{plan.monthlyQuotes > 0 ? `Até ${plan.monthlyQuotes} orçamentos por mês` : "Orçamentos ilimitados"}</li>
            <li>{plan.monthlyAiMessages} mensagens com IA por mês</li>
            {plan.includesAgent && (
              <li>{plan.monthlyAgentConversations} conversas do agente por mês</li>
            )}
            {plan.includesAgent && <li>Sem cobrança da Meta</li>}
          </ul>
        </Paper>
        );
      })}
      </section>
    </>
  );
}
function Landing() {
  return (
    <div className="landing">
      <header>
        <Brand />
        <div className="landing-actions">
          <ThemeToggle />
          <Button component={Link} to="/login" color="inherit">
            Entrar <ArrowForward sx={{ ml: 1, fontSize: 18 }} />
          </Button>
        </div>
      </header>
      <main>
        <section className="hero">
          <div>
            <Chip
              label="MENOS BUROCRACIA. MAIS NEGÓCIO."
              variant="outlined"
              color="primary"
              sx={{ mb: 4, letterSpacing: 1, fontSize: 11 }}
            />
            <h1>
              Ainda faz orçamento
              <br />
              no Word ou Excel?
              <br />
              <span className="green">Faz no Orçaí.</span>
            </h1>
            <p className="lead">
              Crie orçamentos profissionais em minutos, envie pelo WhatsApp ou
              em PDF, receba a aprovação do cliente, organize sua agenda de
              atendimentos e suas cobranças.
            </p>
            <Button
              component={Link}
              to="/register"
              variant="contained"
              size="large"
              endIcon={<ArrowForward />}
            >
              Teste grátis por 7 dias
            </Button>
            <p className="fine">
              Sem cartão para começar.
              <br />
              Simples para quem trabalha por conta própria.
              <br />
              Profissional para quem recebe.
            </p>
          </div>
          <div className="preview-wrap">
            <div className="glow" />
            <Paper className="quote-preview" elevation={0}>
              <div className="preview-top">
                <span className="mini-brand">
                  Orçaí<span> / orçamento</span>
                </span>
                <Chip label="Exemplo ilustrativo" size="small" />
              </div>
              <div className="preview-body">
                <div className="eyebrow">DO SEU TALENTO AO PRÓXIMO SIM.</div>
                <h2>
                  Uma boa proposta
                  <br />
                  abre portas.
                </h2>
                <div className="quote-meta">
                  <span>ORC-000001</span>
                  <span>Serviços criativos</span>
                </div>
                <div className="quote-line">
                  <span>
                    Identidade visual<small>Projeto completo · 1 un.</small>
                  </span>
                  <strong>R$ 1.800,00</strong>
                </div>
                <div className="quote-line">
                  <span>
                    Materiais digitais<small>Kit de peças · 1 un.</small>
                  </span>
                  <strong>R$ 450,00</strong>
                </div>
                <div className="quote-total">
                  <span>Total do orçamento</span>
                  <strong>R$ 2.250,00</strong>
                </div>
                <div className="approval">
                  <CheckCircleOutlined /> Pronto para conquistar seu cliente
                </div>
              </div>
            </Paper>
            <div className="floating-note">
              <span className="status-dot" /> Sua próxima oportunidade começa
              aqui.
            </div>
          </div>
        </section>
        <section className="features" aria-label="Recursos">
          {[
            {
              icon: <PictureAsPdfOutlined />,
              title: "Orçamento em PDF",
              text: "Gere um PDF com a sua marca e envie para o cliente pelo WhatsApp, e-mail ou como preferir. O cliente também pode baixar pelo link.",
            },
            {
              icon: <CalendarMonthOutlined />,
              title: "Agenda de atendimentos",
              text: "Marque visitas, serviços, reuniões e ligações vinculados ao cliente, com horário e local, tudo em um só lugar.",
            },
            {
              icon: <NotificationsActiveOutlined />,
              title: "Notificações",
              text: "Seja avisado antes de cada atendimento, quando o cliente abrir ou aprovar o orçamento e quando uma cobrança vencer.",
            },
          ].map((f) => (
            <Paper key={f.title} className="feature-card" variant="outlined">
              <span className="feature-icon">{f.icon}</span>
              <h3>{f.title}</h3>
              <p>{f.text}</p>
            </Paper>
          ))}
        </section>
        <PublicPlans />
        <section className="steps" aria-label="Como funciona">
          {[
            ["01", "Crie.", "Seu serviço, com apresentação profissional."],
            ["02", "Envie.", "Um link para compartilhar com seu cliente."],
            ["03", "Aprove.", "Uma decisão simples, sem criar outra conta."],
            ["04", "Receba.", "Suas cobranças organizadas em um só lugar."],
          ].map(([n, t, d]) => (
            <div key={n}>
              <span className="step-number">{n}</span>
              <h3>{t}</h3>
              <p>{d}</p>
            </div>
          ))}
        </section>
      </main>
      <footer>
        <Brand />
        <span>Crie. Envie. Aprove. Receba.</span>
        <div className="footer-contacts">
          <a
            className="footer-social"
            href="https://www.instagram.com/orcai.aplicativo/"
            target="_blank"
            rel="noopener noreferrer"
          >
            <Instagram fontSize="small" />
            @orcai.aplicativo
          </a>
          <a
            className="footer-social"
            href="https://wa.me/5517991055302"
            target="_blank"
            rel="noopener noreferrer"
          >
            <WhatsApp fontSize="small" />
            (17) 99105-5302
          </a>
          <a className="footer-social" href="mailto:contato@jklglabs.com">
            <MailOutlined fontSize="small" />
            contato@jklglabs.com
          </a>
        </div>
        <LegalLinks />
        <small>
          Orçaí · By{" "}
          <a
            className="footer-social"
            href="https://jklglabs.com/"
            target="_blank"
            rel="noopener noreferrer"
          >
            JKLG Labs
          </a>
        </small>
      </footer>
    </div>
  );
}
const authSchema = z.object({
  name: z.string(),
  businessName: z.string(),
  email: z.email("Informe um e-mail válido."),
  password: z.string().min(1, "Informe sua senha.").max(128),
  totpCode: z.string().max(16).optional(),
});
type AuthForm = z.infer<typeof authSchema>;
function AuthPage({
  registerMode = false,
  onSession,
}: {
  registerMode?: boolean;
  onSession: (session: Session) => void;
}) {
  const navigate = useNavigate();
  const location = useLocation();
  const {
    register,
    handleSubmit,
    setError,
    clearErrors,
    getValues,
    formState: { errors },
  } = useForm<AuthForm>({
    resolver: zodResolver(authSchema),
    defaultValues: { name: "", businessName: "", email: "", password: "", totpCode: "" },
  });
  const [codeRequired, setCodeRequired] = useState(false);
  const [segment, setSegment] = useState("");
  // Only sent when there is something to send, so a plain sign-up keeps its old body.
  const signUpExtras = () => ({ segment: segment || undefined, referralCode: storedReferral() });
  const mutation = useMutation({
    mutationFn: (data: AuthForm) =>
      api<Session>(registerMode ? "/auth/register" : "/auth/login", {
        method: "POST",
        body: JSON.stringify(registerMode ? { ...data, ...signUpExtras() } : data),
      }),
    onSuccess: (session) => {
      onSession(session);
      navigate("/app");
    },
    onError: (error) => {
      if (error instanceof ApiError && error.fields.includes("totpCode")) setCodeRequired(true);
    },
  });
  // Sign-in hands an unregistered Google account over to sign-up, so nobody picks it twice.
  const handedOverCredential = (location.state as { googleCredential?: string } | null)?.googleCredential ?? null;
  const [googleCredential, setGoogleCredential] = useState<string | null>(handedOverCredential);
  const [googleUnavailable, setGoogleUnavailable] = useState(false);
  useEffect(() => {
    // The token must not stay in the browser history.
    if (handedOverCredential) navigate(location.pathname, { replace: true, state: null });
  }, [handedOverCredential, location.pathname, navigate]);
  const googleMutation = useMutation({
    mutationFn: ({ credential, businessName }: { credential: string; businessName?: string }) =>
      api<Session>(registerMode ? "/auth/google/signup" : "/auth/google/signin", {
        method: "POST",
        body: JSON.stringify(registerMode ? { credential, businessName, ...signUpExtras() } : { credential, businessName }),
      }),
    onSuccess: (session) => {
      onSession(session);
      navigate("/app");
    },
    onError: (error) => {
      // An expired Google token cannot be retried; ask for the account again.
      if (error instanceof ApiError && error.status === 401) setGoogleCredential(null);
    },
  });
  const accountNotFound =
    !registerMode && googleMutation.error instanceof ApiError && googleMutation.error.status === 404;
  const googleError = googleUnavailable
    ? "Não foi possível autenticar com o Google. Tente novamente."
    : accountNotFound
      ? "Esta conta Google ainda não tem cadastro. Crie sua conta para continuar."
      : googleMutation.error instanceof ApiError && googleMutation.error.status === 401
        ? "Não foi possível autenticar com o Google. Tente novamente."
        : googleMutation.error?.message;
  const receiveGoogleCredential = (credential?: string) => {
    if (!credential) {
      setGoogleUnavailable(true);
      return;
    }
    setGoogleUnavailable(false);
    if (registerMode) setGoogleCredential(credential);
    else googleMutation.mutate({ credential });
  };
  const submitGoogle = (event: FormEvent) => {
    event.preventDefault();
    const businessName = getValues("businessName").trim();
    if (!businessName) {
      setError("businessName", { message: "Informe o nome da empresa." });
      return;
    }
    clearErrors("businessName");
    googleMutation.mutate({ credential: googleCredential!, businessName });
  };
  const submit = (data: AuthForm) => {
    if (registerMode) {
      if (!data.name.trim()) {
        setError("name", { message: "Informe seu nome." });
        return;
      }
      if (!data.businessName.trim()) {
        setError("businessName", { message: "Informe o nome da empresa." });
        return;
      }
      if (data.password.length < 12) {
        setError("password", { message: "Use pelo menos 12 caracteres." });
        return;
      }
    }
    mutation.mutate(data);
  };
  return (
    <AuthHeroLayout>
      <div className="auth-card">
        <Chip
          label="SEU NEGÓCIO, MAIS PROFISSIONAL"
          size="small"
          color="primary"
          variant="outlined"
        />
        <h1>{registerMode ? "Vamos começar?" : "Bom ter você de volta."}</h1>
        <p>
          {registerMode
            ? "Crie sua conta e dê o primeiro passo."
            : "Entre para cuidar do seu negócio."}
        </p>
        <form onSubmit={googleCredential ? submitGoogle : handleSubmit(submit)} noValidate>
          <Stack spacing={2.5}>
            {googleCredential && (
              <Alert severity="success">
                Conta Google conectada{googleEmail(googleCredential) ? `: ${googleEmail(googleCredential)}` : ""}. Informe o nome da empresa para concluir.
              </Alert>
            )}
            {registerMode && (
              <>
                {!googleCredential && (
                  <TextField
                    label="Seu nome"
                    autoComplete="name"
                    {...register("name")}
                    error={!!errors.name}
                    helperText={errors.name?.message}
                  />
                )}
                <TextField
                  label="Nome da empresa"
                  autoComplete="organization"
                  {...register("businessName")}
                  error={!!errors.businessName}
                  helperText={errors.businessName?.message}
                />
                <TextField
                  select
                  label="Área de atuação"
                  value={segment}
                  onChange={(e) => setSegment(e.target.value)}
                  helperText={segment ? "Sua conta já começa com os serviços mais comuns da área, com preços para você ajustar." : "Opcional."}
                >
                  {segments.map(([value, label]) => (
                    <MenuItem key={value} value={value}>
                      {label}
                    </MenuItem>
                  ))}
                </TextField>
              </>
            )}
            {!googleCredential && (
              <>
                <TextField
                  label="E-mail"
                  type="email"
                  autoComplete="email"
                  {...register("email")}
                  error={!!errors.email}
                  helperText={errors.email?.message}
                />
                <TextField
                  label="Senha"
                  type="password"
                  autoComplete={registerMode ? "new-password" : "current-password"}
                  {...register("password")}
                  error={!!errors.password}
                  helperText={
                    errors.password?.message ||
                    (registerMode ? "Pelo menos 12 caracteres." : undefined)
                  }
                />
                {!registerMode && (
                  <p className="auth-forgot">
                    <Link to="/forgot-password">Esqueci minha senha</Link>
                  </p>
                )}
                {codeRequired && (
                  <TextField
                    label="Código de verificação"
                    autoComplete="one-time-code"
                    autoFocus
                    helperText="Do seu aplicativo autenticador, ou um código de recuperação."
                    {...register("totpCode")}
                  />
                )}
              </>
            )}
            {mutation.isError && (
              <Alert severity="error">{mutation.error.message}</Alert>
            )}
            {googleError && <Alert severity="error">{googleError}</Alert>}
            {accountNotFound && (
              <Button
                component={Link}
                to="/register"
                state={{ googleCredential: googleMutation.variables?.credential }}
                variant="outlined"
              >
                Criar conta com este Google
              </Button>
            )}
            <Button
              type="submit"
              variant="contained"
              disabled={mutation.isPending || googleMutation.isPending}
            >
              {mutation.isPending || googleMutation.isPending
                ? "Aguarde…"
                : registerMode
                  ? "Criar minha conta"
                  : "Entrar"}
            </Button>
            {googleCredential ? (
              <Button type="button" onClick={() => setGoogleCredential(null)}>
                Usar e-mail e senha
              </Button>
            ) : (
              googleClientId && (
                <>
                  <div className="auth-divider">ou continue com</div>
                  <div
                    className="google-login-button"
                    aria-label={registerMode ? "Cadastrar com Google" : "Entrar com Google"}
                  >
                    <GoogleLogin
                      onSuccess={({ credential }) => receiveGoogleCredential(credential)}
                      onError={() => setGoogleUnavailable(true)}
                      theme="outline"
                      size="large"
                      width={320}
                      text={registerMode ? "signup_with" : "signin_with"}
                    />
                  </div>
                </>
              )
            )}
          </Stack>
        </form>
        <p className="auth-switch">
          {registerMode ? "Já tem uma conta? " : "Ainda não tem conta? "}
          <Link to={registerMode ? "/login" : "/register"}>
            {registerMode ? "Entrar" : "Comece agora"}
          </Link>
        </p>
      </div>
    </AuthHeroLayout>
  );
}
const businessSchema = z.object({
  name: z.string().trim().min(1, "Informe o nome.").max(160),
  document: z.string().max(30),
  email: z.union([z.literal(""), z.email("Informe um e-mail válido.")]),
  phone: z.string().max(30),
  whatsApp: z.string().max(30),
  address: z.string().max(500),
});
type BusinessForm = z.infer<typeof businessSchema>;
function SettingsForm({ business }: { business: Business }) {
  const client = useQueryClient();
  const {
    register,
    handleSubmit,
    formState: { errors, isDirty },
    reset,
  } = useForm<BusinessForm>({
    resolver: zodResolver(businessSchema),
    defaultValues: {
      name: business.name,
      document: business.document ?? "",
      email: business.email ?? "",
      phone: business.phone ?? "",
      whatsApp: business.whatsApp ?? "",
      address: business.address ?? "",
    },
  });
  const mutation = useMutation({
    mutationFn: (data: BusinessForm) =>
      api<Business>("/business", { method: "PUT", body: JSON.stringify(data) }),
    onSuccess: (_, data) => {
      reset(data);
      void client.invalidateQueries({ queryKey: ["business"] });
    },
  });
  const fields: [keyof BusinessForm, string][] = [
    ["name", "Nome da empresa"],
    ["document", "CPF / CNPJ"],
    ["email", "E-mail comercial"],
    ["phone", "Telefone"],
    ["whatsApp", "WhatsApp"],
    ["address", "Endereço"],
  ];
  return (
    <Paper variant="outlined" sx={{ p: { xs: 2, md: 4 }, maxWidth: 780 }}>
      <Typography variant="h5" sx={{ mb: 1 }}>
        Perfil da empresa
      </Typography>
      <Typography color="text.secondary" sx={{ mb: 4 }}>
        As informações que vão acompanhar seus orçamentos.
      </Typography>
      <form onSubmit={handleSubmit((data) => mutation.mutate(data))}>
        <Stack spacing={2.5}>
          <BusinessLogo business={business} />
          {fields.map(([field, label]) => (
            <TextField
              key={field}
              label={label}
              {...register(field)}
              error={!!errors[field]}
              helperText={errors[field]?.message}
            />
          ))}
          {mutation.isError && (
            <Alert severity="error">{mutation.error.message}</Alert>
          )}
          {mutation.isSuccess && !isDirty && (
            <Alert severity="success">Perfil atualizado.</Alert>
          )}
          <Button
            type="submit"
            variant="contained"
            disabled={mutation.isPending || !isDirty}
          >
            {mutation.isPending ? "Salvando…" : "Salvar alterações"}
          </Button>
        </Stack>
      </form>
    </Paper>
  );
}
function Workspace({ logout }: { logout: () => void }) {
  const business = useQuery({
    queryKey: ["business"],
    queryFn: () => api<Business>("/business"),
  });
  return (
    <div className="workspace">
      <aside>
        <Brand />
        <div className="nav-caption">SEU ESPAÇO DE TRABALHO</div>
        <Button
          component={Link}
          to="/app"
          startIcon={<SpaceDashboardOutlined />}
        >
          Início
        </Button>
        <Button component={Link} to="/app/quotes">
          Orçamentos
        </Button>
        <Button component={Link} to="/app/crm">
          CRM
        </Button>
        <Button component={Link} to="/app/conversations">
          Conversas
        </Button>
        <Button component={Link} to="/app/agenda">
          Agenda
        </Button>
        <Button component={Link} to="/app/customers">
          Clientes
        </Button>
        <Button component={Link} to="/app/charges">
          Cobranças
        </Button>
        <Button component={Link} to="/app/products">
          Produtos/Serviços
        </Button>
        <Button component={Link} to="/app/plan">
          Plano e IA
        </Button>
        <Button component={Link} to="/app/preferences">
          Preferências
        </Button>
        {getSession()?.isAdmin && (
          <Button component={Link} to="/app/admin">
            Administração
          </Button>
        )}
      </aside>
      <main className="workspace-main">
        <div className="workspace-header">
          <span>{business.data?.name ?? "Seu negócio"}</span>
          <div className="workspace-header-actions">
            <ThemeToggle />
            <NotificationBell />
            <ProfileMenu business={business.data} logout={logout} />
          </div>
        </div>
        <AccessBanner />
        {business.isPending ? (
          <Box role="status" aria-label="Carregando empresa" sx={{ p: 5 }}>
            <CircularProgress />
          </Box>
        ) : business.isError ? (
          <Alert
            severity="error"
            action={
              <Button color="inherit" onClick={() => void business.refetch()}>
                Tentar novamente
              </Button>
            }
          >
            {business.error.message}
          </Alert>
        ) : (
          <Routes>
            <Route path="quotes" element={<QuoteList />} />
            <Route path="quotes/new" element={<QuoteEditor key="new" />} />
            <Route path="quotes/:id/edit" element={<QuoteEditor />} />
            <Route path="quotes/:id" element={<QuoteDetail />} />
            <Route
              path="customers"
              element={<Catalog key="customers" kind="customers" />}
            />
            <Route
              path="products"
              element={<Catalog key="products" kind="products" />}
            />
            <Route
              path="settings"
              element={
                <Stack spacing={3}>
                  <SettingsForm business={business.data} />
                  <PaymentAccount business={business.data} />
                </Stack>
              }
            />
            <Route path="/" element={<Dashboard />} />
            <Route path="charges" element={<Collections />} />
            <Route path="crm" element={<Crm />} />
            <Route path="agenda" element={<Agenda />} />
            <Route path="conversations" element={<Conversations />} />
            <Route path="notifications" element={<Notifications />} />
            <Route path="plan" element={<Plan />} />
            <Route path="preferences" element={<Preferences />} />
            {getSession()?.isAdmin && (
              <Route path="admin" element={<Admin />} />
            )}
            <Route path="*" element={<Navigate to="/app" replace />} />
          </Routes>
        )}
      </main>
      <MobileNavigation logout={logout} />
      <OnboardingGuide />
    </div>
  );
}
export default function App() {
  const [session, updateSession] = useState<Session | null>(getSession());
  const [authReady, setAuthReady] = useState(false);
  const location = useLocation();
  const client = useQueryClient();
  function logout() {
    void api<void>("/auth/logout", { method: "POST" });
    setSession(null);
    updateSession(null);
    client.clear();
  }
  useEffect(() => {
    let active = true;
    void refreshSession().then((refreshed) => {
      if (!active) return;
      if (refreshed) updateSession(refreshed);
      setAuthReady(true);
    });
    return () => {
      active = false;
    };
  }, []);
  useEffect(() => {
    const expire = () => {
      setSession(null);
      updateSession(null);
      client.clear();
    };
    window.addEventListener("session-expired", expire);
    const timer = session
      ? window.setTimeout(async () => {
          const refreshed = await refreshSession();
          if (refreshed) updateSession(refreshed);
          else expire();
        }, Math.max(0, Date.parse(session.expiresAt) - Date.now() - 60_000))
      : undefined;
    return () => {
      window.removeEventListener("session-expired", expire);
      window.clearTimeout(timer);
    };
  }, [session, client]);
  const signIn = (value: Session) => {
    client.clear();
    setSession(value);
    updateSession(value);
  };
  return (
    <Suspense
      fallback={
        <Box role="status" aria-label="Carregando página" sx={{ p: 5 }}>
          <CircularProgress />
        </Box>
      }
    >
      {!authReady && location.pathname.startsWith("/app") ? (
        <Box role="status" aria-label="Verificando sessão" sx={{ p: 5 }}>
          <CircularProgress />
        </Box>
      ) : (
        <Routes>
      <Route path="/" element={<Landing />} />
      <Route path="/inicio" element={<Landing />} />
      <Route path="/q/:token" element={<PublicQuote />} />
      <Route path="/privacidade" element={<LegalPage code="privacy" />} />
      <Route path="/termos" element={<LegalPage code="terms" />} />
      <Route path="/forgot-password" element={<ForgotPassword />} />
      <Route path="/reset-password" element={<ResetPassword />} />
      <Route
        path="/login"
        element={
          session ? (
            <Navigate to="/app" replace />
          ) : (
            <AuthPage key="login" onSession={signIn} />
          )
        }
      />
      <Route
        path="/register"
        element={
          session ? (
            <Navigate to="/app" replace />
          ) : (
            <AuthPage key="register" registerMode onSession={signIn} />
          )
        }
      />
      <Route
        path="/app/*"
        element={
          session ? (
            <Workspace logout={logout} />
          ) : (
            <Navigate to="/login" replace />
          )
        }
      />
      <Route path="*" element={<Navigate to="/" replace />} />
        </Routes>
      )}
    </Suspense>
  );
}
