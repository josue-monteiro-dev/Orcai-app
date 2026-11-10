import { useState } from "react";
import {
  Alert,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  Paper,
  Stack,
  Switch,
  TextField,
} from "@mui/material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { z } from "zod";
import { api } from "./api";
import { money } from "./format";
export type Customer = {
  id: string;
  name: string;
  document: string | null;
  email: string | null;
  phone: string | null;
  whatsApp: string | null;
  address: string | null;
  notes: string | null;
};
export type Product = {
  id: string;
  name: string;
  description: string | null;
  unit: string;
  unitPrice: number;
  active: boolean;
};

const customerSchema = z.object({
  name: z.string().trim().min(1, "Informe o nome.").max(160),
  document: z.string().max(30),
  email: z.union([z.literal(""), z.email()]),
  phone: z.string().max(30),
  whatsApp: z.string().max(30),
  address: z.string().max(500),
  notes: z.string().max(2000),
});
const productSchema = z.object({
  name: z.string().trim().min(1, "Informe o nome.").max(160),
  description: z.string().max(2000),
  unit: z.string().trim().min(1).max(20),
  unitPrice: z
    .number()
    .min(0)
    .max(999999999)
    .refine(
      (x) => Math.abs(x * 100 - Math.round(x * 100)) < 0.00001,
      "Use até duas casas decimais.",
    ),
  active: z.boolean(),
});
type CustomerInput = z.infer<typeof customerSchema>;
type ProductInput = z.infer<typeof productSchema>;
function CustomerEditor({
  item,
  close,
}: {
  item: Partial<Customer>;
  close: () => void;
}) {
  const cache = useQueryClient();
  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useForm<CustomerInput>({
    resolver: zodResolver(customerSchema),
    defaultValues: {
      name: item.name ?? "",
      document: item.document ?? "",
      email: item.email ?? "",
      phone: item.phone ?? "",
      whatsApp: item.whatsApp ?? "",
      address: item.address ?? "",
      notes: item.notes ?? "",
    },
  });
  const save = useMutation({
    mutationFn: (data: CustomerInput) =>
      api("/customers" + (item.id ? "/" + item.id : ""), {
        method: item.id ? "PUT" : "POST",
        body: JSON.stringify(data),
      }),
    onSuccess: () => {
      void cache.invalidateQueries({ queryKey: ["customers"] });
      close();
    },
  });
  const fields: [keyof CustomerInput, string][] = [
    ["name", "Nome do cliente"],
    ["document", "CPF / CNPJ"],
    ["email", "E-mail"],
    ["phone", "Telefone"],
    ["whatsApp", "WhatsApp"],
    ["address", "Endereço"],
    ["notes", "Observações internas"],
  ];
  return (
    <Dialog open onClose={save.isPending ? undefined : close} fullWidth>
      <form onSubmit={handleSubmit((data) => save.mutate(data))}>
        <DialogTitle>{item.id ? "Editar cliente" : "Novo cliente"}</DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ pt: 1 }}>
            {fields.map(([key, label]) => (
              <TextField
                key={key}
                label={label}
                {...register(key)}
                error={!!errors[key]}
                helperText={errors[key]?.message}
              />
            ))}
            {save.isError && (
              <Alert severity="error">{save.error.message}</Alert>
            )}
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={close} disabled={save.isPending}>
            Cancelar
          </Button>
          <Button type="submit" variant="contained" disabled={save.isPending}>
            Salvar cliente
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
function ProductEditor({
  item,
  close,
}: {
  item: Partial<Product>;
  close: () => void;
}) {
  const cache = useQueryClient();
  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useForm<ProductInput>({
    resolver: zodResolver(productSchema),
    defaultValues: {
      name: item.name ?? "",
      description: item.description ?? "",
      unit: item.unit ?? "un",
      unitPrice: item.unitPrice ?? 0,
      active: item.active ?? true,
    },
  });
  const save = useMutation({
    mutationFn: (data: ProductInput) =>
      api("/products" + (item.id ? "/" + item.id : ""), {
        method: item.id ? "PUT" : "POST",
        body: JSON.stringify(data),
      }),
    onSuccess: () => {
      void cache.invalidateQueries({ queryKey: ["products"] });
      close();
    },
  });
  return (
    <Dialog open onClose={save.isPending ? undefined : close} fullWidth>
      <form onSubmit={handleSubmit((data) => save.mutate(data))}>
        <DialogTitle>
          {item.id ? "Editar produto/serviço" : "Novo produto/serviço"}
        </DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ pt: 1 }}>
            <TextField
              label="Nome do produto/serviço"
              {...register("name")}
              error={!!errors.name}
              helperText={errors.name?.message}
            />
            <TextField
              label="Descrição"
              {...register("description")}
              error={!!errors.description}
              helperText={errors.description?.message}
            />
            <TextField
              label="Unidade"
              {...register("unit")}
              error={!!errors.unit}
              helperText={errors.unit?.message}
            />
            <TextField
              label="Preço unitário"
              type="number"
              slotProps={{ htmlInput: { step: "0.01", min: "0" } }}
              {...register("unitPrice", { valueAsNumber: true })}
              error={!!errors.unitPrice}
              helperText={errors.unitPrice?.message}
            />
            <FormControlLabel
              control={
                <Switch
                  defaultChecked={item.active ?? true}
                  {...register("active")}
                />
              }
              label="Ativo"
            />
            {save.isError && (
              <Alert severity="error">{save.error.message}</Alert>
            )}
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={close} disabled={save.isPending}>
            Cancelar
          </Button>
          <Button type="submit" variant="contained" disabled={save.isPending}>
            Salvar produto/serviço
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
export default function Catalog({ kind }: { kind: "customers" | "products" }) {
  const [search, setSearch] = useState(""),
    [editor, setEditor] = useState<Partial<Customer & Product> | null>(null),
    [deleting, setDeleting] = useState<{ id: string; name: string } | null>(
      null,
    );
  const cache = useQueryClient();
  const customers = kind === "customers";
  const query = useQuery({
    queryKey: [kind, search],
    queryFn: () =>
      api<(Customer & Product)[]>(
        "/" + kind + "?search=" + encodeURIComponent(search),
      ),
  });
  const remove = useMutation({
    mutationFn: () =>
      api("/" + kind + "/" + deleting!.id, { method: "DELETE" }),
    onSuccess: () => {
      void cache.invalidateQueries({ queryKey: [kind] });
      setDeleting(null);
    },
  });
  return (
    <Stack spacing={3}>
      <div className="page-title">
        <div>
          <h1>{customers ? "Clientes" : "Produtos e serviços"}</h1>
          <p>
            {customers
              ? "Seus contatos, sempre à mão."
              : "Um catálogo para agilizar cada orçamento."}
          </p>
        </div>
        <Button variant="contained" onClick={() => setEditor({})}>
          {customers ? "+ Novo cliente" : "+ Novo produto/serviço"}
        </Button>
      </div>
      <TextField
        label="Buscar por nome"
        value={search}
        onChange={(e) => setSearch(e.target.value)}
      />
      {query.isPending && <p role="status">Carregando…</p>}
      {query.isError && <Alert severity="error">{query.error.message}</Alert>}
      {query.data?.length === 0 && (
        <Paper className="empty-state" variant="outlined">
          Nenhum registro encontrado. Cadastre o primeiro para começar.
        </Paper>
      )}
      {query.data?.map((item) => (
        <Paper key={item.id} variant="outlined" className="record-row">
          <div>
            <h3>{item.name}</h3>
            <p>
              {customers
                ? item.email ||
                  item.whatsApp ||
                  item.phone ||
                  "Sem contato informado"
                : money(item.unitPrice) + " / " + item.unit}
            </p>
          </div>
          {!customers && !item.active && <Chip label="Inativo" size="small" />}
          <div className="record-actions">
            <Button onClick={() => setEditor(item)}>Editar</Button>
            <Button
              color="error"
              onClick={() => {
                remove.reset();
                setDeleting(item);
              }}
            >
              Excluir
            </Button>
          </div>
        </Paper>
      ))}
      {query.data?.length === 500 && (
        <Alert severity="info">
          Exibindo os primeiros 500 registros. Refine a busca.
        </Alert>
      )}
      {editor &&
        (customers ? (
          <CustomerEditor item={editor} close={() => setEditor(null)} />
        ) : (
          <ProductEditor item={editor} close={() => setEditor(null)} />
        ))}
      <Dialog
        open={!!deleting}
        onClose={remove.isPending ? undefined : () => setDeleting(null)}
      >
        <DialogTitle>Excluir {deleting?.name}?</DialogTitle>
        <DialogContent>
          {customers
            ? "Clientes vinculados a orçamentos não podem ser excluídos. Oportunidades, compromissos e conversas deste cliente serão excluídos junto."
            : "Itens usados em orçamentos serão desativados para preservar o histórico."}
          {remove.isError && (
            <Alert severity="error">{remove.error.message}</Alert>
          )}
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setDeleting(null)} disabled={remove.isPending}>
            Cancelar
          </Button>
          <Button
            color="error"
            onClick={() => remove.mutate()}
            disabled={remove.isPending}
          >
            Confirmar exclusão
          </Button>
        </DialogActions>
      </Dialog>
    </Stack>
  );
}
