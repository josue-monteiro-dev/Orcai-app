import { useState } from "react";
import { useParams } from "react-router-dom";
import {
  Alert,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Stack,
} from "@mui/material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./api";
import { QuoteDocument } from "./Quotes";
import type { Quote } from "./Quotes";
export default function PublicQuote() {
  const { token } = useParams(),
    cache = useQueryClient(),
    [decision, setDecision] = useState<"approve" | "reject" | null>(null);
  const q = useQuery({
    queryKey: ["public-quote", token],
    queryFn: () => api<Quote>("/public/quotes/" + token),
    refetchOnWindowFocus: true,
  });
  const pay = useMutation({
    mutationFn: () => api<{ url: string }>("/public/quotes/" + token + "/pay", { method: "POST" }),
    onSuccess: (result) => window.location.assign(result.url),
  });
  // Back from the Asaas page after paying: the confirmation arrives by webhook in a few moments.
  const [returnedPaid] = useState(() => window.location.hash === "#pagamento=ok");
  const respond = useMutation({
    mutationFn: (value: "approve" | "reject") =>
      api<Quote>("/public/quotes/" + token + "/" + value, { method: "POST" }),
    onSuccess: (data) => {
      cache.setQueryData(["public-quote", token], data);
      setDecision(null);
    },
    onError: () => {
      void cache.invalidateQueries({ queryKey: ["public-quote", token] });
    },
  });
  return (
    <main className="public-quote">
      <div className="public-brand">
        Orça<span className="green">í</span>
        <small> por JKLG Labs</small>
      </div>
      {q.isPending ? (
        <p role="status">Carregando orçamento…</p>
      ) : q.isError ? (
        <Alert severity="error">
          Não foi possível abrir este orçamento. Confira o link com a empresa.
        </Alert>
      ) : (
        <Stack spacing={3}>
          <QuoteDocument quote={q.data} />
          {["Sent", "Viewed"].includes(q.data.status) ? (
            <div className="public-actions">
              <Button
                variant="contained"
                size="large"
                onClick={() => setDecision("approve")}
              >
                Aprovar orçamento
              </Button>
              <Button color="inherit" onClick={() => setDecision("reject")}>
                Recusar orçamento
              </Button>
            </div>
          ) : q.data.paid ? (
            <Alert severity="success">Orçamento aprovado e pago. Obrigado!</Alert>
          ) : q.data.canPay ? (
            <Stack spacing={1.5}>
              <Alert severity={returnedPaid ? "info" : "success"}>
                {returnedPaid
                  ? "Recebemos seu pagamento e estamos confirmando. Atualize a página em alguns instantes."
                  : "Orçamento aprovado. Você já pode pagar pelo Pix ou no cartão."}
              </Alert>
              <div className="public-actions">
                <Button variant="contained" size="large" disabled={pay.isPending} onClick={() => pay.mutate()}>
                  {pay.isPending ? "Abrindo pagamento…" : "Pagar agora"}
                </Button>
              </div>
              {pay.isError && <Alert severity="error">{pay.error.message}</Alert>}
              <small className="public-help">
                Pagamento processado pelo Asaas. O valor vai direto para {q.data.business.name}.
              </small>
            </Stack>
          ) : (
            <Alert severity={q.data.status === "Approved" ? "success" : "info"}>
              {q.data.status === "Approved"
                ? "Orçamento aprovado. A empresa recebeu sua resposta."
                : q.data.status === "Rejected"
                  ? "Orçamento recusado. A empresa recebeu sua resposta."
                  : q.data.status === "Cancelled"
                    ? "Este orçamento foi cancelado pela empresa e não pode mais ser aprovado."
                    : "Este orçamento expirou. Peça uma nova proposta à empresa."}
            </Alert>
          )}
          <div className="public-actions">
            <Button
              component="a"
              href={"/api/public/quotes/" + token + "/pdf"}
              download
            >
              Baixar PDF
            </Button>
          </div>
          <p className="public-help">
            Você não precisa criar uma conta. Sua resposta será registrada neste
            orçamento.
          </p>
          <p className="public-invite">
            Orçamento feito com Orçaí.{" "}
            <a href={"/?ref=" + (q.data.business.referralCode ?? "")}>
              Crie os seus orçamentos grátis
            </a>
          </p>
        </Stack>
      )}
      <Dialog
        open={!!decision}
        onClose={respond.isPending ? undefined : () => setDecision(null)}
      >
        <DialogTitle>
          {decision === "approve"
            ? "Confirmar aprovação?"
            : "Confirmar recusa?"}
        </DialogTitle>
        <DialogContent>
          Confira os itens e valores antes de confirmar. A resposta ficará
          registrada e não poderá ser alterada por este link.
          {respond.isError && (
            <Alert severity="error">{respond.error.message}</Alert>
          )}
        </DialogContent>
        <DialogActions>
          <Button
            onClick={() => setDecision(null)}
            disabled={respond.isPending}
          >
            Voltar
          </Button>
          <Button
            variant="contained"
            onClick={() => decision && respond.mutate(decision)}
            disabled={respond.isPending}
          >
            {decision === "approve"
              ? "Confirmar aprovação"
              : "Confirmar recusa"}
          </Button>
        </DialogActions>
      </Dialog>
    </main>
  );
}
