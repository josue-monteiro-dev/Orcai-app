import { useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import {
  Alert,
  Button,
  Checkbox,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  MenuItem,
  Paper,
  Stack,
  TextField,
} from "@mui/material";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useFieldArray, useForm, useWatch } from "react-hook-form";
import { api, getSession } from "./api";
import { money, dateLabel, statusLabel, quotePreview, whatsAppUrl } from "./format";
import type { Customer, Product } from "./Catalog";
import QuoteAiMessage from "./QuoteAiMessage";
import { useBusinessSettings } from "./planApi";

export type QuoteLine = {
  productServiceId: string | null;
  description: string;
  quantity: number;
  unitPrice: number;
  discount: number;
  total?: number;
  /** Editor only: keeps an item typed by hand in the catalog. */
  saveToCatalog?: boolean;
};
export type Quote = {
  id: string;
  number: string;
  customerId: string;
  customerName: string;
  customer: Customer;
  business: {
    name: string;
    document?: string;
    email?: string;
    phone?: string;
    whatsApp?: string;
    address?: string;
    logoUrl?: string;
    /** Public page only: the sender's referral code, for the "made with Orçaí" invitation. */
    referralCode?: string | null;
  };
  /** Public page only: online payment through the link. */
  canPay?: boolean;
  paid?: boolean;
  status: string;
  issueDate: string;
  expirationDate: string;
  subtotal: number;
  discount: number;
  total: number;
  notes: string;
  title: string | null;
  deliveryDays: number | null;
  shipping: number;
  terms: string | null;
  /** Never sent to the public page. */
  internalNotes?: string | null;
  hideItemPrices: boolean;
  publicToken: string;
  respondedAt?: string;
  items: QuoteLine[];
};
type QuoteInput = {
  customerId: string;
  expirationDate: string;
  discount: number;
  notes: string;
  title: string;
  deliveryDays: number | null;
  shipping: number;
  terms: string;
  internalNotes: string;
  hideItemPrices: boolean;
  items: QuoteLine[];
};
function deliveryLabel(days: number) {
  return days === 0 ? "Imediato" : days === 1 ? "1 dia útil" : days + " dias úteis";
}
function futureDate(days = 7) {
  const d = new Date();
  d.setDate(d.getDate() + days);
  return new Intl.DateTimeFormat("en-CA", {
    timeZone: "America/Sao_Paulo",
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
  }).format(d);
}
export function QuoteList() {
  const [search, setSearch] = useState(""),
    [status, setStatus] = useState(""),
    [customerId, setCustomer] = useState(""),
    [from, setFrom] = useState(""),
    [to, setTo] = useState("");
  const query = useQuery({
    queryKey: ["quotes", search, status, customerId, from, to],
    queryFn: () =>
      api<Quote[]>(
        "/quotes?" +
          new URLSearchParams(
            Object.fromEntries(
              Object.entries({ search, status, customerId, from, to }).filter(
                ([, v]) => v,
              ),
            ),
          ),
      ),
  });
  const customers = useQuery({
    queryKey: ["customers"],
    queryFn: () => api<Customer[]>("/customers"),
  });
  return (
    <Stack spacing={3}>
      <div className="page-title">
        <div>
          <h1>Orçamentos</h1>
          <p>Da primeira proposta ao próximo negócio.</p>
        </div>
        <Button component={Link} to="/app/quotes/new" variant="contained">
          + Novo orçamento
        </Button>
      </div>
      <div className="filters">
        <TextField
          label="Buscar número, título ou cliente"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
        />
        <TextField
          select
          label="Status"
          value={status}
          onChange={(e) => setStatus(e.target.value)}
        >
          <MenuItem value="">Todos</MenuItem>
          {["Draft", "Sent", "Viewed", "Approved", "Rejected", "Expired", "Cancelled"].map(
            (x) => (
              <MenuItem key={x} value={x}>
                {statusLabel[x]}
              </MenuItem>
            ),
          )}
        </TextField>
        <TextField
          select
          label="Cliente"
          value={customerId}
          onChange={(e) => setCustomer(e.target.value)}
        >
          <MenuItem value="">Todos</MenuItem>
          {customers.data?.map((c) => (
            <MenuItem key={c.id} value={c.id}>
              {c.name}
            </MenuItem>
          ))}
        </TextField>
        <TextField
          label="De"
          type="date"
          slotProps={{ inputLabel: { shrink: true } }}
          value={from}
          onChange={(e) => setFrom(e.target.value)}
        />
        <TextField
          label="Até"
          type="date"
          slotProps={{ inputLabel: { shrink: true } }}
          value={to}
          onChange={(e) => setTo(e.target.value)}
        />
      </div>
      {query.isPending && <p role="status">Carregando…</p>}
      {query.isError && <Alert severity="error">{query.error.message}</Alert>}
      {query.data?.length === 0 && (
        <Paper className="empty-state">
          Seu próximo negócio começa com um orçamento. Crie o primeiro.
        </Paper>
      )}
      {query.data?.map((q) => (
        <Paper className="record-row" variant="outlined" key={q.id}>
          <div>
            <h3>
              <Link to={"/app/quotes/" + q.id}>
                {q.number} · {q.customerName}
              </Link>
            </h3>
            <p>
              {q.title ? q.title + " · " : ""}
              {dateLabel(q.issueDate)} · {money(q.total)}
            </p>
          </div>
          <Chip
            label={statusLabel[q.status]}
            color={q.status === "Approved" ? "primary" : "default"}
            size="small"
          />
          <Button
            component={Link}
            to={"/app/quotes/" + q.id}
            sx={{ ml: "auto" }}
          >
            Ver orçamento
          </Button>
        </Paper>
      ))}
      {query.data?.length === 500 && (
        <Alert severity="info">
          Exibindo os 500 primeiros resultados. Refine os filtros.
        </Alert>
      )}
    </Stack>
  );
}
function Editor({ quote }: { quote?: Quote }) {
  const navigate = useNavigate(),
    cache = useQueryClient(),
    [searchParams] = useSearchParams(),
    settings = useBusinessSettings();
  const customers = useQuery({
    queryKey: ["customers"],
    queryFn: () => api<Customer[]>("/customers"),
  });
  const products = useQuery({
    queryKey: ["products"],
    queryFn: () => api<Product[]>("/products"),
  });
  const form = useForm<QuoteInput>({
    defaultValues: quote
      ? {
          customerId: quote.customerId,
          expirationDate: quote.expirationDate,
          discount: quote.discount,
          notes: quote.notes ?? "",
          title: quote.title ?? "",
          deliveryDays: quote.deliveryDays,
          shipping: quote.shipping,
          terms: quote.terms ?? "",
          internalNotes: quote.internalNotes ?? "",
          hideItemPrices: quote.hideItemPrices,
          items: quote.items,
        }
      : {
          customerId: searchParams.get("customerId") ?? "",
          expirationDate: futureDate(),
          discount: 0,
          notes: "",
          title: "",
          deliveryDays: null,
          shipping: 0,
          terms: "",
          internalNotes: "",
          hideItemPrices: false,
          items: [
            {
              productServiceId: null,
              description: "",
              quantity: 1,
              unitPrice: 0,
              discount: 0,
            },
          ],
        },
  });
  const { fields, append, remove } = useFieldArray({
    control: form.control,
    name: "items",
  });
  // New quotes start from the business's preferences, unless the user already typed something.
  const { data: defaults } = settings;
  useEffect(() => {
    if (quote || !defaults) return;
    if (!form.getFieldState("expirationDate").isDirty)
      form.setValue("expirationDate", futureDate(defaults.defaultQuoteValidityDays));
    if (!form.getFieldState("notes").isDirty)
      form.setValue("notes", defaults.defaultQuoteNotes ?? "");
  }, [quote, defaults, form]);
  const values = useWatch({ control: form.control }) as QuoteInput;
  const [quickName, setQuickName] = useState(""),
    [quickOpen, setQuickOpen] = useState(false);
  const quick = useMutation({
    mutationFn: () =>
      api<Customer>("/customers", {
        method: "POST",
        body: JSON.stringify({ name: quickName }),
      }),
    onSuccess: (c) => {
      void cache.invalidateQueries({ queryKey: ["customers"] });
      form.setValue("customerId", c.id);
      setQuickOpen(false);
      setQuickName("");
    },
  });
  const save = useMutation({
    mutationFn: (data: QuoteInput) =>
      api<Quote>("/quotes" + (quote ? "/" + quote.id : ""), {
        method: quote ? "PUT" : "POST",
        body: JSON.stringify(data),
      }),
    onSuccess: (q) => {
      void cache.invalidateQueries({ queryKey: ["quotes"] });
      void cache.invalidateQueries({ queryKey: ["quote", q.id] });
      void cache.invalidateQueries({ queryKey: ["dashboard"] });
      navigate("/app/quotes/" + q.id);
    },
  });
  const preview = quotePreview(values.items, values.discount);
  const shipping = Number.isFinite(values.shipping) ? values.shipping : 0;
  if (quote && quote.status !== "Draft")
    return (
      <Alert severity="info">
        Este orçamento não é um rascunho. Duplique-o para criar outra proposta.
      </Alert>
    );
  return (
    <Stack spacing={3}>
      <div className="page-title">
        <h1>{quote ? "Editar " + quote.number : "Novo orçamento"}</h1>
        <Button component={Link} to="/app/quotes">
          Voltar
        </Button>
      </div>
      {(customers.isError || products.isError) && (
        <Alert severity="error">
          Não foi possível carregar clientes ou serviços. Atualize a página.
        </Alert>
      )}
      <form onSubmit={form.handleSubmit((data) => save.mutate(data))}>
        <Stack spacing={3}>
          <Paper variant="outlined" sx={{ p: 3 }}>
            <div className="filters">
              <TextField
                select
                label="Cliente"
                value={values.customerId}
                {...form.register("customerId", {
                  required: "Selecione um cliente.",
                })}
                error={!!form.formState.errors.customerId}
                helperText={form.formState.errors.customerId?.message}
              >
                <MenuItem value="">Selecione</MenuItem>
                {customers.data?.map((c) => (
                  <MenuItem key={c.id} value={c.id}>
                    {c.name}
                  </MenuItem>
                ))}
              </TextField>
              <Button
                onClick={() => {
                  quick.reset();
                  setQuickOpen(true);
                }}
              >
                + Criar cliente
              </Button>
              <TextField
                label="Validade"
                type="date"
                slotProps={{ inputLabel: { shrink: true } }}
                {...form.register("expirationDate", { required: true })}
              />
            </div>
            <div className="filters" style={{ marginTop: 24 }}>
              <TextField
                label="Título do orçamento (opcional)"
                placeholder="Ex.: Reforma do banheiro"
                slotProps={{ inputLabel: { shrink: true } }}
                {...form.register("title", { maxLength: 160 })}
              />
              <TextField
                label="Prazo de entrega (dias úteis)"
                type="number"
                slotProps={{ inputLabel: { shrink: true }, htmlInput: { min: 0, max: 3650, step: 1 } }}
                {...form.register("deliveryDays", {
                  setValueAs: (v) => (v === "" || v == null ? null : Number(v)),
                  min: 0,
                  max: 3650,
                })}
              />
            </div>
          </Paper>
          <h2>Itens do orçamento</h2>
          {fields.map((field, index) => (
            <Paper
              variant="outlined"
              className="quote-item-editor"
              key={field.id}
            >
              <TextField
                select
                label="Adicionar do catálogo (opcional)"
                value={values.items[index].productServiceId ?? ""}
                onChange={(e) => {
                  const p = products.data?.find((x) => x.id === e.target.value);
                  form.setValue(
                    `items.${index}.productServiceId`,
                    p?.id ?? null,
                  );
                  if (p) {
                    form.setValue(
                      `items.${index}.description`,
                      p.name + (p.description ? " — " + p.description : ""),
                    );
                    form.setValue(`items.${index}.unitPrice`, p.unitPrice);
                  }
                }}
              >
                <MenuItem value="">Item personalizado</MenuItem>
                {products.data
                  ?.filter((p) => p.active)
                  .map((p) => (
                    <MenuItem key={p.id} value={p.id}>
                      {p.name} · {money(p.unitPrice)}
                    </MenuItem>
                  ))}
              </TextField>
              <TextField
                label="Descrição do item"
                {...form.register(`items.${index}.description`, {
                  required: true,
                  maxLength: 1000,
                })}
                required
              />
              <div className="filters">
                <TextField
                  label="Quantidade"
                  type="number"
                  slotProps={{ htmlInput: { min: 0.0001, step: 0.0001 } }}
                  {...form.register(`items.${index}.quantity`, {
                    valueAsNumber: true,
                    required: true,
                    min: 0.0001,
                  })}
                  required
                />
                <TextField
                  label="Preço unitário"
                  type="number"
                  slotProps={{ htmlInput: { min: 0, step: 0.01 } }}
                  {...form.register(`items.${index}.unitPrice`, {
                    valueAsNumber: true,
                    required: true,
                    min: 0,
                  })}
                  required
                />
                <TextField
                  label="Desconto do item (R$)"
                  type="number"
                  slotProps={{ htmlInput: { min: 0, step: 0.01 } }}
                  {...form.register(`items.${index}.discount`, {
                    valueAsNumber: true,
                    min: 0,
                  })}
                />
                <Button
                  color="error"
                  onClick={() => remove(index)}
                  disabled={fields.length === 1}
                >
                  Remover item
                </Button>
              </div>
              {!values.items[index].productServiceId && (
                <FormControlLabel
                  control={
                    <Checkbox
                      checked={!!values.items[index].saveToCatalog}
                      onChange={(e) =>
                        form.setValue(`items.${index}.saveToCatalog`, e.target.checked)
                      }
                    />
                  }
                  label="Salvar também no catálogo, para os próximos orçamentos"
                />
              )}
            </Paper>
          ))}
          <Button
            onClick={() =>
              append({
                productServiceId: null,
                description: "",
                quantity: 1,
                unitPrice: 0,
                discount: 0,
              })
            }
            disabled={fields.length >= 100}
          >
            + Adicionar item
          </Button>
          <Paper variant="outlined" sx={{ p: 3 }}>
            <Stack spacing={3}>
              <TextField
                label="Desconto adicional (R$)"
                type="number"
                slotProps={{ htmlInput: { min: 0, step: 0.01 } }}
                {...form.register("discount", { valueAsNumber: true, min: 0 })}
              />
              <TextField
                label="Frete (R$)"
                type="number"
                slotProps={{ htmlInput: { min: 0, step: 0.01 } }}
                {...form.register("shipping", {
                  setValueAs: (v) => (v === "" || v == null ? 0 : Number(v)),
                  min: 0,
                })}
              />
              <FormControlLabel
                control={
                  <Checkbox
                    checked={values.hideItemPrices}
                    onChange={(e) => form.setValue("hideItemPrices", e.target.checked)}
                  />
                }
                label="Ocultar o valor de cada item: o cliente vê só descrição, quantidade e total"
              />
              <TextField
                label="Observações para o cliente"
                multiline
                minRows={3}
                {...form.register("notes", { maxLength: 2000 })}
              />
              <TextField
                label="Condições gerais"
                placeholder="Ex.: pagamento, garantia, o que não está incluso"
                slotProps={{ inputLabel: { shrink: true } }}
                multiline
                minRows={3}
                {...form.register("terms", { maxLength: 2000 })}
              />
              <TextField
                label="Observações internas"
                helperText="Só você vê. Não aparecem no link nem no PDF."
                multiline
                minRows={2}
                {...form.register("internalNotes", { maxLength: 2000 })}
              />
              <div className="totals">
                <span>Subtotal: {money(preview.subtotal)}</span>
                <span>
                  Descontos:{" "}
                  {money(preview.discounts)}
                </span>
                {shipping > 0 && <span>Frete: {money(shipping)}</span>}
                <strong>
                  Total:{" "}
                  {money(preview.total + shipping)}
                </strong>
              </div>
            </Stack>
          </Paper>
          {save.isError && <Alert severity="error">{save.error.message}</Alert>}
          <Button
            type="submit"
            variant="contained"
            disabled={save.isPending || customers.isPending}
          >
            {save.isPending ? "Salvando…" : "Salvar e visualizar orçamento"}
          </Button>
        </Stack>
      </form>
      <Dialog
        open={quickOpen}
        onClose={quick.isPending ? undefined : () => setQuickOpen(false)}
        fullWidth
      >
        <DialogTitle>Novo cliente</DialogTitle>
        <DialogContent>
          <TextField
            label="Nome do cliente"
            value={quickName}
            onChange={(e) => setQuickName(e.target.value)}
            sx={{ mt: 1 }}
          />
          {quick.isError && (
            <Alert severity="error">{quick.error.message}</Alert>
          )}
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setQuickOpen(false)}>Cancelar</Button>
          <Button
            onClick={() => quick.mutate()}
            disabled={!quickName.trim() || quick.isPending}
          >
            Criar cliente
          </Button>
        </DialogActions>
      </Dialog>
    </Stack>
  );
}
export function QuoteEditor() {
  const { id } = useParams();
  const q = useQuery({
    queryKey: ["quote", id],
    queryFn: () => api<Quote>("/quotes/" + id),
    enabled: !!id,
  });
  return !id ? (
    <Editor />
  ) : q.isPending ? (
    <p>Carregando…</p>
  ) : q.isError ? (
    <Alert severity="error">{q.error.message}</Alert>
  ) : (
    <Editor quote={q.data} />
  );
}
export function QuoteDocument({ quote: q }: { quote: Quote }) {
  return (
    <Paper className="quote-document" variant="outlined">
      <div className="document-heading">
        <div>
          {q.business.logoUrl && (
            <img
              src={q.business.logoUrl}
              alt={"Logo de " + q.business.name}
              className="business-logo"
              referrerPolicy="no-referrer"
            />
          )}
          <h2>{q.business.name}</h2>
          <p>{q.business.document}</p>
          <p>
            {[q.business.email, q.business.phone].filter(Boolean).join(" · ")}
          </p>
          <p>{q.business.address}</p>
        </div>
        <div>
          <span className="eyebrow">ORÇAMENTO</span>
          <h2>{q.number}</h2>
          {q.title && <p>{q.title}</p>}
          <Chip label={statusLabel[q.status]} />
        </div>
      </div>
      <div className="document-meta">
        <div>
          <small>PREPARADO PARA</small>
          <h3>{q.customerName}</h3>
        </div>
        <div>
          <small>EMISSÃO</small>
          <p>{dateLabel(q.issueDate)}</p>
        </div>
        <div>
          <small>VÁLIDO ATÉ</small>
          <p>{dateLabel(q.expirationDate)}</p>
        </div>
        {q.deliveryDays != null && (
          <div>
            <small>PRAZO DE ENTREGA</small>
            <p>{deliveryLabel(q.deliveryDays)}</p>
          </div>
        )}
      </div>
      <div className="table-scroll">
        <table>
          <thead>
            <tr>
              <th>Descrição</th>
              <th>Qtd.</th>
              {!q.hideItemPrices && (
                <>
                  <th>Unitário</th>
                  <th>Desconto</th>
                  <th>Total</th>
                </>
              )}
            </tr>
          </thead>
          <tbody>
            {q.items.map((i, n) => (
              <tr key={n}>
                <td data-label="Descrição">{i.description}</td>
                <td data-label="Quantidade">{i.quantity}</td>
                {!q.hideItemPrices && (
                  <>
                    <td data-label="Preço unitário">{money(i.unitPrice)}</td>
                    <td data-label="Desconto">{money(i.discount)}</td>
                    <td data-label="Total">
                      {money(i.total ?? i.quantity * i.unitPrice - i.discount)}
                    </td>
                  </>
                )}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      <div className="totals">
        {!q.hideItemPrices && (
          <>
            <span>Subtotal: {money(q.subtotal)}</span>
            <span>
              Descontos dos itens:{" "}
              {money(q.items.reduce((s, i) => s + i.discount, 0))}
            </span>
            <span>Desconto adicional: {money(q.discount)}</span>
          </>
        )}
        {q.shipping > 0 && <span>Frete: {money(q.shipping)}</span>}
        <strong>Total: {money(q.total)}</strong>
      </div>
      {q.notes && (
        <div className="document-notes">
          <h3>Observações</h3>
          <p>{q.notes}</p>
        </div>
      )}
      {q.terms && (
        <div className="document-notes">
          <h3>Condições gerais</h3>
          <p>{q.terms}</p>
        </div>
      )}
      {q.respondedAt && (
        <p className="document-audit">
          Resposta registrada em{" "}
          {new Date(q.respondedAt).toLocaleString("pt-BR", {
            timeZone: "America/Sao_Paulo",
          })}{" "}
          (Brasília).
        </p>
      )}
      <div className="document-footer">
        Orçaí por JKLG Labs · Crie. Envie. Aprove. Receba.
      </div>
    </Paper>
  );
}
export function QuoteDetail() {
  const { id } = useParams(),
    cache = useQueryClient(),
    navigate = useNavigate();
  const q = useQuery({
    queryKey: ["quote", id],
    queryFn: () => api<Quote>("/quotes/" + id),
    refetchOnWindowFocus: true,
    refetchInterval: 15000,
  });
  const settings = useBusinessSettings();
  const [draftMessage, setDraftMessage] = useState<string | null>(null);
  const [share, setShare] = useState(false),
    [confirmDelete, setConfirmDelete] = useState(false),
    [copied, setCopied] = useState(false),
    [pdfError, setPdfError] = useState(""),
    [chargeOpen, setChargeOpen] = useState(false),
    [dueDate, setDueDate] = useState(futureDate()),
    [renewOpen, setRenewOpen] = useState(false),
    [renewDate, setRenewDate] = useState(futureDate()),
    [confirmCancel, setConfirmCancel] = useState(false);
  const action = useMutation({
    mutationFn: (name: string) =>
      api<Quote & { publicToken: string }>(
        "/quotes/" + id + (name === "delete" ? "" : "/" + name),
        { method: name === "delete" ? "DELETE" : "POST" },
      ),
    onSuccess: (data, name) => {
      void cache.invalidateQueries({ queryKey: ["quotes"] });
      void cache.invalidateQueries({ queryKey: ["quote", id] });
      void cache.invalidateQueries({ queryKey: ["dashboard"] });
      if (name === "duplicate") navigate("/app/quotes/" + data.id + "/edit");
      if (name === "send") setShare(true);
      if (name === "delete") navigate("/app/quotes");
      if (name === "cancel") setConfirmCancel(false);
    },
  });
  const renew = useMutation({
    mutationFn: () =>
      api<Quote>("/quotes/" + id + "/renew", {
        method: "POST",
        body: JSON.stringify({ expirationDate: renewDate }),
      }),
    onSuccess: () => {
      setRenewOpen(false);
      void cache.invalidateQueries({ queryKey: ["quotes"] });
      void cache.invalidateQueries({ queryKey: ["quote", id] });
      void cache.invalidateQueries({ queryKey: ["dashboard"] });
    },
  });
  const charge = useMutation({
    mutationFn: () =>
      api("/charges", {
        method: "POST",
        body: JSON.stringify({ quoteId: id, dueDate }),
      }),
    onSuccess: () => {
      void cache.invalidateQueries({ queryKey: ["charges"] });
      navigate("/app/charges");
    },
  });
  async function download() {
    try {
      setPdfError("");
      const response = await fetch("/api/quotes/" + id + "/pdf", {
        headers: { Authorization: "Bearer " + getSession()?.accessToken },
      });
      if (!response.ok) throw new Error("Não foi possível gerar o PDF.");
      const url = URL.createObjectURL(await response.blob());
      const a = document.createElement("a");
      a.href = url;
      a.download = q.data?.number + ".pdf";
      a.click();
      setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch (e) {
      setPdfError((e as Error).message);
    }
  }
  if (q.isPending) return <p>Carregando…</p>;
  if (q.isError) return <Alert severity="error">{q.error.message}</Alert>;
  const quote = q.data,
    url = window.location.origin + "/q/" + quote.publicToken;
  const message = (
    settings.data?.quoteMessageTemplate ??
    "Olá, {cliente}!\n\nPreparei seu orçamento no valor de {valor}.\n\nVocê pode visualizar e aprovar aqui:\n{link}\n\n{empresa}"
  )
    .replaceAll("{cliente}", quote.customerName)
    .replaceAll("{valor}", money(quote.total))
    .replaceAll("{link}", url)
    .replaceAll("{numero}", quote.number)
    .replaceAll("{empresa}", quote.business?.name ?? "");
  const phone = quote.customer.whatsApp?.replace(/\D/g, "") ?? "";
  return (
    <Stack spacing={3}>
      <div className="page-title">
        <h1>{quote.number}</h1>
        <Button component={Link} to="/app/quotes">
          Voltar
        </Button>
      </div>
      <div className="action-bar">
        {quote.status === "Draft" && (
          <Button component={Link} to={"/app/quotes/" + id + "/edit"}>
            Editar
          </Button>
        )}
        <Button
          onClick={() => action.mutate("duplicate")}
          disabled={action.isPending}
        >
          Duplicar
        </Button>
        {["Draft", "Sent", "Viewed"].includes(quote.status) && (
          <Button
            variant="contained"
            onClick={() => action.mutate("send")}
            disabled={action.isPending}
          >
            Enviar / compartilhar
          </Button>
        )}
        <Button onClick={() => void download()}>Baixar PDF</Button>
        {["Sent", "Viewed", "Expired"].includes(quote.status) && (
          <Button onClick={() => setRenewOpen(true)}>Renovar validade</Button>
        )}
        {["Sent", "Viewed", "Expired"].includes(quote.status) && (
          <Button color="error" onClick={() => setConfirmCancel(true)}>
            Cancelar orçamento
          </Button>
        )}
        {quote.status === "Approved" && (
          <Button
            variant="contained"
            onClick={() => setChargeOpen(true)}
            disabled={charge.isPending}
          >
            Gerar cobrança
          </Button>
        )}
        {quote.status === "Draft" && (
          <Button color="error" onClick={() => setConfirmDelete(true)}>
            Excluir rascunho
          </Button>
        )}
      </div>
      {action.isError && <Alert severity="error">{action.error.message}</Alert>}
      {charge.isError && <Alert severity="error">{charge.error.message}</Alert>}
      {pdfError && <Alert severity="error">{pdfError}</Alert>}
      <QuoteDocument quote={quote} />
      <Dialog open={chargeOpen} onClose={() => setChargeOpen(false)} fullWidth>
        <DialogTitle>Gerar cobrança</DialogTitle>
        <DialogContent>
          <p>Valor: {money(quote.total)}</p>
          <TextField
            label="Vencimento"
            type="date"
            value={dueDate}
            onChange={(e) => setDueDate(e.target.value)}
            slotProps={{ inputLabel: { shrink: true } }}
          />
          {charge.isError && (
            <Alert severity="error">{charge.error.message}</Alert>
          )}
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setChargeOpen(false)}>Cancelar</Button>
          <Button
            variant="contained"
            onClick={() => charge.mutate()}
            disabled={charge.isPending}
          >
            Confirmar cobrança
          </Button>
        </DialogActions>
      </Dialog>
      <Dialog open={share} onClose={() => setShare(false)} fullWidth>
        <DialogTitle>Seu orçamento está pronto para enviar</DialogTitle>
        <DialogContent>
          <TextField
            label="Link do orçamento"
            value={url}
            slotProps={{ input: { readOnly: true } }}
            sx={{ mt: 1 }}
          />
          {copied && <Alert severity="success">Link copiado.</Alert>}
          <QuoteAiMessage
            quoteId={quote.id}
            value={draftMessage ?? message}
            onChange={setDraftMessage}
          />
        </DialogContent>
        <DialogActions>
          <Button
            onClick={() => {
              void navigator.clipboard
                .writeText(url)
                .then(() => setCopied(true))
                .catch(() => setPdfError("Copie o link manualmente."));
            }}
          >
            Copiar link
          </Button>
          <Button
            component="a"
            href={whatsAppUrl(phone, draftMessage ?? message)}
            target="_blank"
            rel="noopener noreferrer"
            variant="contained"
          >
            Abrir WhatsApp
          </Button>
        </DialogActions>
      </Dialog>
      <Dialog open={renewOpen} onClose={() => setRenewOpen(false)} fullWidth>
        <DialogTitle>Renovar validade</DialogTitle>
        <DialogContent>
          <p>O link continua o mesmo e o cliente poderá responder até a nova data.</p>
          <TextField
            label="Nova validade"
            type="date"
            value={renewDate}
            onChange={(e) => setRenewDate(e.target.value)}
            slotProps={{ inputLabel: { shrink: true } }}
          />
          {renew.isError && <Alert severity="error">{renew.error.message}</Alert>}
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setRenewOpen(false)}>Voltar</Button>
          <Button
            variant="contained"
            onClick={() => renew.mutate()}
            disabled={renew.isPending}
          >
            Confirmar renovação
          </Button>
        </DialogActions>
      </Dialog>
      <Dialog open={confirmCancel} onClose={() => setConfirmCancel(false)}>
        <DialogTitle>Cancelar este orçamento?</DialogTitle>
        <DialogContent>
          O cliente não poderá mais aprovar pelo link, e esta ação não pode ser
          desfeita. Para enviar outra proposta, duplique o orçamento.
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirmCancel(false)}>Voltar</Button>
          <Button
            color="error"
            onClick={() => action.mutate("cancel")}
            disabled={action.isPending}
          >
            Confirmar cancelamento
          </Button>
        </DialogActions>
      </Dialog>
      <Dialog open={confirmDelete} onClose={() => setConfirmDelete(false)}>
        <DialogTitle>Excluir este rascunho?</DialogTitle>
        <DialogActions>
          <Button onClick={() => setConfirmDelete(false)}>Cancelar</Button>
          <Button
            color="error"
            onClick={() => action.mutate("delete")}
            disabled={action.isPending}
          >
            Confirmar exclusão
          </Button>
        </DialogActions>
      </Dialog>
    </Stack>
  );
}
