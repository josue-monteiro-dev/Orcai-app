import { useState, type FormEvent } from "react";
import { Alert, Button, Chip, Stack, TextField } from "@mui/material";
import { useMutation } from "@tanstack/react-query";
import { Link, useSearchParams } from "react-router-dom";
import { api } from "./api";
import AuthHeroLayout from "./AuthHeroLayout";

const BackToLogin = () => (
  <p className="auth-switch">
    <Link to="/login">Voltar para entrar</Link>
  </p>
);

export function ForgotPassword() {
  const [email, setEmail] = useState("");
  const [invalid, setInvalid] = useState(false);
  const request = useMutation({
    mutationFn: () =>
      api<void>("/auth/forgot-password", { method: "POST", body: JSON.stringify({ email: email.trim() }) }),
  });
  const submit = (event: FormEvent) => {
    event.preventDefault();
    const valid = /^\S+@\S+\.\S+$/.test(email.trim());
    setInvalid(!valid);
    if (valid) request.mutate();
  };
  return (
    <AuthHeroLayout>
      <div className="auth-card">
        <Chip label="SUA CONTA EM SEGURANÇA" size="small" color="primary" variant="outlined" />
        <h1>Redefinir senha</h1>
        <p>Informe o e-mail da sua conta.</p>
        {request.isSuccess ? (
          <Alert severity="success" role="status">
            Se a conta existir, você receberá um link para redefinir a senha. Ele vale por 1 hora.
          </Alert>
        ) : (
          <form onSubmit={submit} noValidate>
            <Stack spacing={2.5}>
              <TextField
                label="E-mail"
                type="email"
                autoComplete="email"
                value={email}
                onChange={(event) => setEmail(event.target.value)}
                error={invalid}
                helperText={invalid ? "Informe um e-mail válido." : undefined}
              />
              {request.isError && <Alert severity="error">{request.error.message}</Alert>}
              <Button type="submit" variant="contained" disabled={request.isPending}>
                {request.isPending ? "Enviando…" : "Enviar link"}
              </Button>
            </Stack>
          </form>
        )}
        <BackToLogin />
      </div>
    </AuthHeroLayout>
  );
}

export function ResetPassword() {
  const [params] = useSearchParams();
  const token = params.get("token") ?? "";
  const [password, setPassword] = useState("");
  const [confirmation, setConfirmation] = useState("");
  const [problem, setProblem] = useState<string | null>(null);
  const reset = useMutation({
    mutationFn: () =>
      api<void>("/auth/reset-password", {
        method: "POST",
        body: JSON.stringify({ token, newPassword: password }),
      }),
  });
  const submit = (event: FormEvent) => {
    event.preventDefault();
    const found =
      password.length < 12
        ? "Use pelo menos 12 caracteres."
        : password !== confirmation
          ? "As senhas não coincidem."
          : null;
    setProblem(found);
    if (!found) reset.mutate();
  };
  return (
    <AuthHeroLayout>
      <div className="auth-card">
        <Chip label="SUA CONTA EM SEGURANÇA" size="small" color="primary" variant="outlined" />
        <h1>Nova senha</h1>
        <p>Escolha uma senha com pelo menos 12 caracteres.</p>
        {!token ? (
          <Alert severity="error">
            O link está incompleto. <Link to="/forgot-password">Solicite um novo.</Link>
          </Alert>
        ) : reset.isSuccess ? (
          <Alert severity="success" role="status">
            Senha atualizada. Você já pode entrar na sua conta.
          </Alert>
        ) : (
          <form onSubmit={submit} noValidate>
            <Stack spacing={2.5}>
              <TextField
                label="Nova senha"
                type="password"
                autoComplete="new-password"
                value={password}
                onChange={(event) => setPassword(event.target.value)}
              />
              <TextField
                label="Confirmar nova senha"
                type="password"
                autoComplete="new-password"
                value={confirmation}
                onChange={(event) => setConfirmation(event.target.value)}
              />
              {problem && <Alert severity="error">{problem}</Alert>}
              {reset.isError && <Alert severity="error">{reset.error.message}</Alert>}
              <Button type="submit" variant="contained" disabled={reset.isPending}>
                {reset.isPending ? "Salvando…" : "Salvar nova senha"}
              </Button>
            </Stack>
          </form>
        )}
        <BackToLogin />
      </div>
    </AuthHeroLayout>
  );
}
