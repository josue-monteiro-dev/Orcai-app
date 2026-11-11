import { useState } from "react";
import { Link } from "react-router-dom";
import {
  Alert,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  MenuItem,
  Paper,
  Stack,
  TextField,
} from "@mui/material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./api";
import { money } from "./format";
import { dateLabel, statusLabel } from "./format";
type Charge = {
  id: string;
  quoteId: string;
  quoteNumber: string;
  customerName: string;
  amount: number;
  dueDate: string;
  status: string;
  paymentMethod?: string;
  paidAt?: string;
};
const methods: Record<string, string> = {
  Pix: "Pix",
  Cash: "Dinheiro",
  BankTransfer: "Transferência",
  CreditCard: "Cartão de crédito",
  Other: "Outro",
};
export function Collections() {
  const q = useQuery({
      queryKey: ["charges"],
      queryFn: () => api<Charge[]>("/charges"),
    }),
    cache = useQueryClient();
  const [charge, setCharge] = useState<Charge | null>(null),
    [method, setMethod] = useState("Pix"),
    [filter, setFilter] = useState("");
  const paid = useMutation({
    mutationFn: () =>
      api("/charges/" + charge!.id + "/mark-paid", {
        method: "POST",
        body: JSON.stringify({ paymentMethod: method }),
      }),
    onSuccess: () => {
      void cache.invalidateQueries({ queryKey: ["charges"] });
      void cache.invalidateQueries({ queryKey: ["dashboard"] });
      setCharge(null);
    },
  });
  return (
    <Stack spacing={3}>
      <div className="page-title">
        <div>
          <h1>Cobranças</h1>
          <p>Controle os recebimentos dos orçamentos aprovados.</p>
        </div>
      </div>
      <Alert severity="info">
        A baixa é manual. Confirme o recebimento antes de marcar uma cobrança
        como paga.
      </Alert>
      <TextField
        select
        label="Filtrar status"
        value={filter}
        onChange={(e) => setFilter(e.target.value)}
      >
        <MenuItem value="">Todos</MenuItem>
        {["Pending", "Paid", "Overdue", "Cancelled"].map((x) => (
          <MenuItem value={x} key={x}>
            {statusLabel[x]}
          </MenuItem>
        ))}
      </TextField>
      {q.isPending && <p>Carregando…</p>}
      {q.isError && <Alert severity="error">{q.error.message}</Alert>}
      {q.data?.filter((c) => !filter || c.status === filter).length === 0 && (
        <Paper className="empty-state">
          Nenhuma cobrança encontrada. Gere uma cobrança a partir de um
          orçamento aprovado.
        </Paper>
      )}
      {q.data
        ?.filter((c) => !filter || c.status === filter)
        .map((c) => (
          <Paper key={c.id} className="record-row" variant="outlined">
            <div>
              <h3>
                {c.customerName} · {money(c.amount)}
              </h3>
              <p>
                <Link to={"/app/quotes/" + c.quoteId}>{c.quoteNumber}</Link> ·
                Vencimento {dateLabel(c.dueDate)}
              </p>
              {c.paidAt && (
                <p>
                  Recebido em {dateLabel(c.paidAt)} ·{" "}
                  {methods[c.paymentMethod ?? ""]}
                </p>
              )}
            </div>
            <Chip
              label={statusLabel[c.status]}
              color={
                c.status === "Paid"
                  ? "primary"
                  : c.status === "Overdue"
                    ? "error"
                    : "default"
              }
              size="small"
            />
            {["Pending", "Overdue"].includes(c.status) && (
              <Button
                sx={{ ml: "auto" }}
                onClick={() => {
                  paid.reset();
                  setCharge(c);
                }}
              >
                Marcar como paga
              </Button>
            )}
          </Paper>
        ))}
      <Dialog
        open={!!charge}
        onClose={paid.isPending ? undefined : () => setCharge(null)}
        fullWidth
      >
        <DialogTitle>
          Registrar recebimento de {money(charge?.amount ?? 0)}
        </DialogTitle>
        <DialogContent>
          <p>Confirme que este valor já foi recebido.</p>
          <TextField
            select
            label="Forma de pagamento"
            value={method}
            onChange={(e) => setMethod(e.target.value)}
          >
            {Object.entries(methods).map(([v, label]) => (
              <MenuItem key={v} value={v}>
                {label}
              </MenuItem>
            ))}
          </TextField>
          {paid.isError && <Alert severity="error">{paid.error.message}</Alert>}
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setCharge(null)} disabled={paid.isPending}>
            Cancelar
          </Button>
          <Button
            variant="contained"
            onClick={() => paid.mutate()}
            disabled={paid.isPending}
          >
            Confirmar recebimento
          </Button>
        </DialogActions>
      </Dialog>
    </Stack>
  );
}
type Summary = {
  month: string;
  totalQuoted: number;
  approvedAmount: number;
  pendingAmount: number;
  receivedAmount: number;
  numberOfQuotes: number;
  approvalRate: number;
  customers: number;
  newCustomers: number;
  recentQuotes: {
    id: string;
    number: string;
    customerName: string;
    total: number;
    status: string;
  }[];
  pendingCharges: Charge[];
};
export function Dashboard() {
  const q = useQuery({
    queryKey: ["dashboard"],
    queryFn: () => api<Summary>("/dashboard/summary"),
  });
  if (q.isPending) return <p>Carregando indicadores…</p>;
  if (q.isError) return <Alert severity="error">{q.error.message}</Alert>;
  const d = q.data;
  return (
    <Stack spacing={3}>
      <div className="page-title">
        <div>
          <h1>Visão geral</h1>
          <p>
            Seu negócio em{" "}
            {new Date(d.month + "T12:00:00").toLocaleDateString("pt-BR", {
              month: "long",
              year: "numeric",
            })}
            .
          </p>
        </div>
        <Button component={Link} to="/app/quotes/new" variant="contained">
          + Novo orçamento
        </Button>
      </div>
      <div className="metrics">
        {[
          ["Orçado no mês", money(d.totalQuoted)],
          ["Aprovado", money(d.approvedAmount)],
          ["Aguardando resposta", money(d.pendingAmount)],
          ["Recebido no mês", money(d.receivedAmount)],
          ["Orçamentos no mês", d.numberOfQuotes],
          ["Taxa de aprovação", d.approvalRate + "%"],
          ["Clientes cadastrados", d.customers],
          ["Novos clientes no mês", d.newCustomers],
        ].map(([label, value]) => (
          <Paper key={label} variant="outlined">
            <span>{label}</span>
            <strong>{value}</strong>
          </Paper>
        ))}
      </div>
      <div className="page-title">
        <h2>Orçamentos recentes</h2>
        <Button component={Link} to="/app/quotes">
          Ver todos
        </Button>
      </div>
      {d.recentQuotes.length === 0 && (
        <Paper className="empty-state">
          Tudo pronto para seu primeiro orçamento. Cadastre um cliente e
          apresente seu trabalho.
        </Paper>
      )}
      {d.recentQuotes.map((x) => (
        <Paper key={x.id} className="record-row" variant="outlined">
          <div>
            <h3>
              <Link to={"/app/quotes/" + x.id}>
                {x.number} · {x.customerName}
              </Link>
            </h3>
            <p>{money(x.total)}</p>
          </div>
          <Chip label={statusLabel[x.status]} size="small" />
        </Paper>
      ))}
      <div className="page-title">
        <h2>Cobranças pendentes</h2>
        <Button component={Link} to="/app/charges">
          Ver cobranças
        </Button>
      </div>
      {d.pendingCharges.length === 0 ? (
        <Paper className="empty-state">Nenhuma cobrança pendente.</Paper>
      ) : (
        d.pendingCharges.map((c) => (
          <Paper key={c.id} className="record-row">
            <div>
              <h3>{money(c.amount)}</h3>
              <p>Vencimento {dateLabel(c.dueDate)}</p>
            </div>
            <Chip label={statusLabel[c.status]} size="small" />
            <Button component={Link} to="/app/charges">
              Abrir
            </Button>
          </Paper>
        ))
      )}
      <Button component={Link} to="/app/settings">
        Configurar empresa
      </Button>
      <small className="metric-note">
        Valores de orçamentos consideram a emissão neste mês. Recebimentos
        consideram a data da baixa. A taxa inclui todos os orçamentos emitidos,
        inclusive rascunhos.
      </small>
    </Stack>
  );
}
