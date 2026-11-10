import { useState, type FormEvent } from "react";
import { Alert, Button, Chip, MenuItem, Paper, Stack, TextField, Typography } from "@mui/material";
import { OpenInNewOutlined } from "@mui/icons-material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api, type Business } from "./api";

type AccountView = {
  available: boolean;
  account: { status: "Pending" | "Approved" | "Rejected"; documentLinks: string[]; checkedAt: string | null } | null;
};

const companyTypes = [
  ["MEI", "MEI"],
  ["LIMITED", "Limitada (LTDA)"],
  ["INDIVIDUAL", "Empresário individual"],
  ["ASSOCIATION", "Associação"],
] as const;

const digits = (value: string) => value.replace(/\D/g, "");

/**
 * Receive quote payments through the link: opens the business's Asaas account. The customer pays by Pix or card on the
 * Asaas page and the money goes to that account, never through Orçaí.
 */
export default function PaymentAccount({ business }: { business: Business }) {
  const cache = useQueryClient();
  const view = useQuery({ queryKey: ["payment-account"], queryFn: () => api<AccountView>("/payments/account") });
  const [form, setForm] = useState({
    name: business.name,
    email: business.email ?? "",
    cpfCnpj: business.document ?? "",
    birthDate: "",
    companyType: "MEI",
    mobilePhone: business.whatsApp ?? business.phone ?? "",
    address: "",
    addressNumber: "",
    complement: "",
    province: "",
    postalCode: "",
    incomeValue: "",
  });
  const create = useMutation({
    mutationFn: () => {
      const company = digits(form.cpfCnpj).length === 14;
      return api<AccountView>("/payments/account", {
        method: "POST",
        body: JSON.stringify({
          ...form,
          birthDate: company ? null : form.birthDate,
          companyType: company ? form.companyType : null,
          complement: form.complement || null,
          incomeValue: Number(form.incomeValue.replace(/\./g, "").replace(",", ".")) || 0,
        }),
      });
    },
    onSuccess: (data) => cache.setQueryData(["payment-account"], data),
  });

  if (!view.data?.available) return null;
  const account = view.data.account;
  const company = digits(form.cpfCnpj).length === 14;
  const field = (key: keyof typeof form, label: string, extra?: { type?: string; helperText?: string }) => (
    <TextField
      label={label}
      value={form[key]}
      type={extra?.type}
      helperText={extra?.helperText}
      onChange={(e) => setForm({ ...form, [key]: e.target.value })}
      slotProps={extra?.type === "date" ? { inputLabel: { shrink: true } } : undefined}
    />
  );
  const submit = (event: FormEvent) => {
    event.preventDefault();
    create.mutate();
  };

  return (
    <Paper variant="outlined" sx={{ p: 3 }}>
      <Stack spacing={2}>
        <Stack direction="row" spacing={1} sx={{ alignItems: "center", justifyContent: "space-between" }}>
          <Typography variant="h6">Receber pagamentos pelo link</Typography>
          {account && (
            <Chip
              size="small"
              color={account.status === "Approved" ? "success" : account.status === "Rejected" ? "error" : "warning"}
              label={account.status === "Approved" ? "Ativo" : account.status === "Rejected" ? "Recusado pelo Asaas" : "Em análise"}
            />
          )}
        </Stack>
        <Typography variant="body2" color="text.secondary">
          Seu cliente aprova o orçamento e já paga no Pix ou no cartão pelo mesmo link. O dinheiro cai na sua
          conta Asaas, aberta em seu nome, e a cobrança fica marcada como paga sozinha.
        </Typography>
        {account ? (
          account.status === "Approved" ? (
            <Alert severity="success">
              Tudo pronto. Os orçamentos aprovados mostram o botão "Pagar agora" para o cliente.
            </Alert>
          ) : account.status === "Rejected" ? (
            <Alert severity="error">
              O Asaas não aprovou a conta. Fale com a gente pelo WhatsApp para ver o motivo.
            </Alert>
          ) : (
            <Stack spacing={1.5}>
              <Alert severity="info">
                Sua conta está em análise no Asaas. Envie os documentos pedidos para liberar o recebimento.
              </Alert>
              {account.documentLinks.map((link, i) => (
                <Button
                  key={link}
                  variant="outlined"
                  endIcon={<OpenInNewOutlined />}
                  href={link}
                  target="_blank"
                  rel="noopener noreferrer"
                  sx={{ alignSelf: "flex-start" }}
                >
                  Enviar documentos{account.documentLinks.length > 1 ? ` (${i + 1})` : ""}
                </Button>
              ))}
            </Stack>
          )
        ) : (
          <form onSubmit={submit}>
            <Stack spacing={2}>
              {field("name", "Nome ou razão social")}
              {field("cpfCnpj", "CPF ou CNPJ")}
              {company ? (
                <TextField
                  select
                  label="Tipo de empresa"
                  value={form.companyType}
                  onChange={(e) => setForm({ ...form, companyType: e.target.value })}
                >
                  {companyTypes.map(([value, label]) => (
                    <MenuItem key={value} value={value}>
                      {label}
                    </MenuItem>
                  ))}
                </TextField>
              ) : (
                field("birthDate", "Data de nascimento", { type: "date" })
              )}
              {field("email", "E-mail", { type: "email" })}
              {field("mobilePhone", "Celular com DDD")}
              {field("postalCode", "CEP")}
              {field("address", "Rua")}
              <Stack direction="row" spacing={2}>
                {field("addressNumber", "Número")}
                {field("complement", "Complemento")}
              </Stack>
              {field("province", "Bairro")}
              {field("incomeValue", company ? "Faturamento mensal (R$)" : "Renda mensal (R$)", {
                helperText: "Pedido pelo Asaas para abrir a conta.",
              })}
              {create.isError && <Alert severity="error">{create.error.message}</Alert>}
              <Button type="submit" variant="contained" disabled={create.isPending} sx={{ alignSelf: "flex-start" }}>
                {create.isPending ? "Criando conta…" : "Criar conta de recebimento"}
              </Button>
              <Typography variant="caption" color="text.secondary">
                As taxas do Asaas para Pix e cartão são descontadas de cada pagamento recebido.
              </Typography>
            </Stack>
          </form>
        )}
      </Stack>
    </Paper>
  );
}
