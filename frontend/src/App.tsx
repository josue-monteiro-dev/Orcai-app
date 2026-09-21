import { useEffect, useState } from "react";
import { Link, Navigate, Route, Routes, useNavigate } from "react-router-dom";
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  Paper,
  Stack,
  TextField,
  Typography,
} from "@mui/material";
import {
  ArrowForward,
  CheckCircleOutlined,
  Logout,
  SettingsOutlined,
  SpaceDashboardOutlined,
} from "@mui/icons-material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { api, getSession, setSession } from "./api";
import type { Business, Session } from "./api";
import Catalog from "./Catalog";
import MobileNavigation from "./MobileNavigation";
import PublicQuote from "./PublicQuote";
import { Collections, Dashboard } from "./Collections";
import { QuoteList, QuoteEditor, QuoteDetail } from "./Quotes";

function Brand() {
  return (
    <Link to="/" className="brand">
      <img src="/brand/logo.png" alt="" />
      <span>
        Orça<span className="green">í</span>
        <small>by JKLG Labs</small>
      </span>
    </Link>
  );
}
function Landing() {
  return (
    <div className="landing">
      <header>
        <Brand />
        <Button component={Link} to="/login" color="inherit">
          Entrar <ArrowForward sx={{ ml: 1, fontSize: 18 }} />
        </Button>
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
              Crie orçamentos profissionais em minutos, envie pelo WhatsApp,
              receba a aprovação do cliente e organize suas cobranças.
            </p>
            <Button
              component={Link}
              to="/register"
              variant="contained"
              size="large"
              endIcon={<ArrowForward />}
            >
              Comece agora
            </Button>
            <p className="fine">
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
        <small>Orçaí · JKLG Labs</small>
      </footer>
    </div>
  );
}
const authSchema = z.object({
  name: z.string(),
  businessName: z.string(),
  email: z.email("Informe um e-mail válido."),
  password: z.string().min(1, "Informe sua senha.").max(128),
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
  const {
    register,
    handleSubmit,
    setError,
    formState: { errors },
  } = useForm<AuthForm>({
    resolver: zodResolver(authSchema),
    defaultValues: { name: "", businessName: "", email: "", password: "" },
  });
  const mutation = useMutation({
    mutationFn: (data: AuthForm) =>
      api<Session>(registerMode ? "/auth/register" : "/auth/login", {
        method: "POST",
        body: JSON.stringify(data),
      }),
    onSuccess: (session) => {
      onSession(session);
      navigate("/app");
    },
  });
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
    <div className="auth-page">
      <Brand />
      <Paper className="auth-card" variant="outlined">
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
        <form onSubmit={handleSubmit(submit)} noValidate>
          <Stack spacing={2.5}>
            {registerMode && (
              <>
                <TextField
                  label="Seu nome"
                  autoComplete="name"
                  {...register("name")}
                  error={!!errors.name}
                  helperText={errors.name?.message}
                />
                <TextField
                  label="Nome da empresa"
                  autoComplete="organization"
                  {...register("businessName")}
                  error={!!errors.businessName}
                  helperText={errors.businessName?.message}
                />
              </>
            )}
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
            {mutation.isError && (
              <Alert severity="error">{mutation.error.message}</Alert>
            )}
            <Button
              type="submit"
              variant="contained"
              disabled={mutation.isPending}
            >
              {mutation.isPending
                ? "Aguarde…"
                : registerMode
                  ? "Criar minha conta"
                  : "Entrar"}
            </Button>
          </Stack>
        </form>
        <p className="auth-switch">
          {registerMode ? "Já tem uma conta? " : "Ainda não tem conta? "}
          <Link to={registerMode ? "/login" : "/register"}>
            {registerMode ? "Entrar" : "Comece agora"}
          </Link>
        </p>
      </Paper>
      <small>Crie. Envie. Aprove. Receba.</small>
    </div>
  );
}
const businessSchema = z.object({
  name: z.string().trim().min(1, "Informe o nome.").max(160),
  document: z.string().max(30),
  email: z.union([z.literal(""), z.email("Informe um e-mail válido.")]),
  phone: z.string().max(30),
  whatsApp: z.string().max(30),
  logoUrl: z
    .string()
    .refine(
      (value) => !value || (/^https:\/\//.test(value) && URL.canParse(value)),
      "Use uma URL HTTPS válida.",
    ),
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
      logoUrl: business.logoUrl ?? "",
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
    ["logoUrl", "URL do logo (HTTPS)"],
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
        <Button component={Link} to="/app/customers">
          Clientes
        </Button>
        <Button component={Link} to="/app/charges">
          Cobranças
        </Button>
        <Button component={Link} to="/app/products">
          Produtos/Serviços
        </Button>
        <Button
          component={Link}
          to="/app/settings"
          startIcon={<SettingsOutlined />}
        >
          Configurações
        </Button>
        <Button
          className="logout"
          onClick={logout}
          startIcon={<Logout />}
          color="inherit"
        >
          Sair
        </Button>
      </aside>
      <main className="workspace-main">
        <div className="workspace-header">
          <span>{business.data?.name ?? "Seu negócio"}</span>
          <Chip label="Sua empresa" size="small" variant="outlined" />
        </div>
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
              element={<SettingsForm business={business.data} />}
            />
            <Route path="/" element={<Dashboard />} />
            <Route path="charges" element={<Collections />} />
            <Route path="*" element={<Navigate to="/app" replace />} />
          </Routes>
        )}
      </main>
      <MobileNavigation logout={logout} />
    </div>
  );
}
export default function App() {
  const [session, updateSession] = useState<Session | null>(getSession());
  const client = useQueryClient();
  function logout() {
    setSession(null);
    updateSession(null);
    client.clear();
  }
  useEffect(() => {
    const expire = () => {
      setSession(null);
      updateSession(null);
      client.clear();
    };
    window.addEventListener("session-expired", expire);
    const timer = session
      ? window.setTimeout(
          expire,
          Math.max(0, Date.parse(session.expiresAt) - Date.now()),
        )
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
    <Routes>
      <Route path="/" element={<Landing />} />
      <Route path="/q/:token" element={<PublicQuote />} />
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
  );
}
