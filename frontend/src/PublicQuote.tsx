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
