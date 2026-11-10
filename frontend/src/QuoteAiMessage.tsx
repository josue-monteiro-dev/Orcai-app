import { useState } from "react";
import { Alert, Button, MenuItem, Stack, TextField } from "@mui/material";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { api } from "./api";

const tones: Record<string, string> = {
  cordial: "Cordial",
  formal: "Formal",
  direto: "Direto",
};

/** Message the user reviews, copies and sends. Available on every plan. */
export default function QuoteAiMessage({
  quoteId,
  value,
  onChange,
}: {
  quoteId: string;
  value: string;
  onChange: (message: string) => void;
}) {
  const cache = useQueryClient();
  const [tone, setTone] = useState("cordial");
  const [copied, setCopied] = useState(false);
  const generate = useMutation({
    mutationFn: () =>
      api<{ message: string; remaining: number }>(
        `/quotes/${quoteId}/ai-message`,
        { method: "POST", body: JSON.stringify({ tone }) },
      ),
    onSuccess: (result) => {
      onChange(result.message);
      setCopied(false);
      void cache.invalidateQueries({ queryKey: ["plan"] });
    },
  });
  return (
    <Stack spacing={1.5} sx={{ mt: 2 }}>
      <TextField
        label="Mensagem para o cliente"
        multiline
        minRows={5}
        value={value}
        onChange={(e) => {
          onChange(e.target.value);
          setCopied(false);
        }}
      />
      <div className="ai-message-actions">
        <TextField
          select
          size="small"
          label="Tom"
          value={tone}
          onChange={(e) => setTone(e.target.value)}
          sx={{ maxWidth: 130 }}
        >
          {Object.entries(tones).map(([key, label]) => (
            <MenuItem key={key} value={key}>
              {label}
            </MenuItem>
          ))}
        </TextField>
        <Button
          variant="outlined"
          disabled={generate.isPending}
          onClick={() => generate.mutate()}
        >
          {generate.isPending ? "Escrevendo…" : "Melhorar com IA"}
        </Button>
        <Button
          onClick={() => {
            void navigator.clipboard.writeText(value).then(() => setCopied(true));
          }}
        >
          Copiar mensagem
        </Button>
      </div>
      {generate.isError && (
        <Alert severity="warning">{generate.error.message}</Alert>
      )}
      {generate.isSuccess && (
        <Alert severity="info">
          Revise antes de enviar. Restam {generate.data.remaining} mensagens com
          IA neste mês.
        </Alert>
      )}
      {copied && <Alert severity="success">Mensagem copiada.</Alert>}
    </Stack>
  );
}
