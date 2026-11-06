import { useState, type FormEvent } from "react";
import { Alert, Button, Paper, Stack, TextField } from "@mui/material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { QRCodeSVG } from "qrcode.react";
import { api } from "./api";

type MfaStatus = { enabled: boolean; available: boolean; recoveryCodesLeft: number };
type MfaSetup = { secret: string; uri: string };

const post = <T,>(path: string, body?: object) =>
  api<T>(path, { method: "POST", body: body ? JSON.stringify(body) : undefined });

/** Second factor for the password login, using any authenticator app. */
export default function SecuritySection() {
  const cache = useQueryClient();
  const status = useQuery({ queryKey: ["mfa"], queryFn: () => api<MfaStatus>("/auth/mfa") });
  const [code, setCode] = useState("");
  const [recoveryCodes, setRecoveryCodes] = useState<string[] | null>(null);
  const refresh = () => void cache.invalidateQueries({ queryKey: ["mfa"] });
  const setup = useMutation({ mutationFn: () => post<MfaSetup>("/auth/mfa/setup") });
  const enable = useMutation({
    mutationFn: () => post<{ codes: string[] }>("/auth/mfa/enable", { code }),
    onSuccess: ({ codes }) => {
      setRecoveryCodes(codes);
      setCode("");
      setup.reset();
      refresh();
    },
  });
  const disable = useMutation({
    mutationFn: () => post<void>("/auth/mfa/disable", { code }),
    onSuccess: () => {
      setCode("");
      refresh();
    },
  });
  const submit = (action: { mutate: () => void }) => (event: FormEvent) => {
    event.preventDefault();
    action.mutate();
  };
  const codeField = (label: string) => (
    <TextField
      label={label}
      autoComplete="one-time-code"
      value={code}
      onChange={(event) => setCode(event.target.value)}
    />
  );
  return (
    <Paper variant="outlined" sx={{ p: 3 }}>
      <h2 className="section-title">Verificação em duas etapas</h2>
      <p className="section-hint">
        Além da senha, o login pede um código do seu aplicativo autenticador. O login com Google usa
        a verificação da própria conta Google.
      </p>
      <Stack spacing={2.5}>
        {status.isPending && <p role="status">Carregando…</p>}
        {status.isError && <Alert severity="error">{status.error.message}</Alert>}
        {recoveryCodes && (
          <Alert severity="warning" onClose={() => setRecoveryCodes(null)}>
            Guarde estes códigos de recuperação em local seguro. Cada um funciona uma vez, caso você
            perca o aplicativo, e eles não serão mostrados de novo.
            <ul className="recovery-codes">
              {recoveryCodes.map((item) => (
                <li key={item}>{item}</li>
              ))}
            </ul>
          </Alert>
        )}
        {status.data && !status.data.available && !status.data.enabled && (
          <Alert severity="info">Ainda não disponível neste ambiente.</Alert>
        )}
        {status.data?.available && !status.data.enabled && !setup.data && (
          <div>
            {setup.isError && <Alert severity="error" sx={{ mb: 2 }}>{setup.error.message}</Alert>}
            <Button variant="outlined" disabled={setup.isPending} onClick={() => setup.mutate()}>
              Ativar verificação em duas etapas
            </Button>
          </div>
        )}
        {setup.data && !status.data?.enabled && (
          <form onSubmit={submit(enable)} noValidate>
            <Stack spacing={2.5}>
              <p className="section-hint">
                Leia o QR code no aplicativo autenticador ou digite a chave. Depois, informe o código
                gerado.
              </p>
              <div className="mfa-qr">
                <QRCodeSVG value={setup.data.uri} size={176} marginSize={2} title="QR code do autenticador" />
              </div>
              <code className="mfa-secret">{setup.data.secret}</code>
              {codeField("Código de 6 dígitos")}
              {enable.isError && <Alert severity="error">{enable.error.message}</Alert>}
              <Button type="submit" variant="contained" disabled={enable.isPending}>
                {enable.isPending ? "Confirmando…" : "Confirmar e ativar"}
              </Button>
            </Stack>
          </form>
        )}
        {status.data?.enabled && (
          <form onSubmit={submit(disable)} noValidate>
            <Stack spacing={2.5}>
              <Alert severity="success">
                Ativa. Códigos de recuperação restantes: {status.data.recoveryCodesLeft}.
              </Alert>
              {codeField("Código atual para desativar")}
              {disable.isError && <Alert severity="error">{disable.error.message}</Alert>}
              <Button type="submit" variant="outlined" color="error" disabled={disable.isPending}>
                Desativar
              </Button>
            </Stack>
          </form>
        )}
      </Stack>
    </Paper>
  );
}
