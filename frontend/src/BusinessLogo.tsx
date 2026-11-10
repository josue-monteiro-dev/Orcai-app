import { useRef, useState } from "react";
import { Alert, Button, Stack, Typography } from "@mui/material";
import { DeleteOutlined, ImageOutlined, UploadFileOutlined } from "@mui/icons-material";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { api, type Business } from "./api";

const maxBytes = 1024 * 1024;
const accepted = ["image/png", "image/jpeg"];

/** Logo shown on quotes, the client's page and the PDF. The file is checked again by the API. */
export default function BusinessLogo({ business }: { business: Business }) {
  const cache = useQueryClient();
  const input = useRef<HTMLInputElement>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const saved = (value: Business) => {
    cache.setQueryData(["business"], value);
    void cache.invalidateQueries({ queryKey: ["quotes"] });
  };
  const upload = useMutation({
    mutationFn: (file: File) => {
      const form = new FormData();
      form.append("file", file);
      return api<Business>("/business/logo", { method: "PUT", body: form });
    },
    onSuccess: saved,
  });
  const remove = useMutation({
    mutationFn: () => api<Business>("/business/logo", { method: "DELETE" }),
    onSuccess: saved,
  });
  const busy = upload.isPending || remove.isPending;

  function choose(file: File | undefined) {
    if (input.current) input.current.value = "";
    if (!file) return;
    setProblem(null);
    upload.reset();
    if (!accepted.includes(file.type)) return setProblem("Use uma imagem PNG ou JPEG.");
    if (file.size > maxBytes) return setProblem("O logo deve ter no máximo 1 MB.");
    upload.mutate(file);
  }

  const error = problem ?? upload.error?.message ?? remove.error?.message;
  return (
    <Stack spacing={1.5}>
      <Typography variant="subtitle2">Logo da empresa</Typography>
      <div className="logo-upload">
        <div className="logo-preview">
          {business.logoUrl ? (
            <img src={business.logoUrl} alt={`Logo de ${business.name}`} />
          ) : (
            <ImageOutlined color="disabled" fontSize="large" />
          )}
        </div>
        <Stack spacing={1} sx={{ minWidth: 0 }}>
          <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: "wrap" }}>
            <Button
              variant="outlined"
              startIcon={<UploadFileOutlined />}
              disabled={busy}
              onClick={() => input.current?.click()}
            >
              {upload.isPending ? "Enviando…" : business.logoUrl ? "Trocar logo" : "Enviar logo"}
            </Button>
            {business.logoUrl && (
              <Button color="error" startIcon={<DeleteOutlined />} disabled={busy} onClick={() => remove.mutate()}>
                Remover
              </Button>
            )}
          </Stack>
          <Typography variant="caption" color="text.secondary">
            PNG ou JPEG, até 1 MB. Aparece no orçamento, no link enviado ao cliente e no PDF.
          </Typography>
        </Stack>
        <input
          ref={input}
          type="file"
          accept="image/png,image/jpeg"
          hidden
          onChange={(event) => choose(event.target.files?.[0])}
        />
      </div>
      {error && <Alert severity="error">{error}</Alert>}
      {upload.isSuccess && <Alert severity="success">Logo atualizado.</Alert>}
    </Stack>
  );
}
