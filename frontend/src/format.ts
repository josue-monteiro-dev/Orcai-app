export const money = (value: number) =>
  new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" }).format(
    value,
  );
export const statusLabel: Record<string, string> = {
  Draft: "Rascunho",
  Sent: "Enviado",
  Viewed: "Visualizado",
  Approved: "Aprovado",
  Rejected: "Recusado",
  Expired: "Expirado",
  Pending: "Pendente",
  Paid: "Pago",
  Overdue: "Vencido",
  Cancelled: "Cancelado",
};
export const dateTimeLabel = (date: string) =>
  new Date(date).toLocaleString("pt-BR", {
    day: "2-digit",
    month: "2-digit",
    year: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
  });
/** ISO date to the local value a datetime-local input expects. */
export function toLocalInput(value?: string | null) {
  if (!value) return "";
  const date = new Date(value);
  if (Number.isNaN(date.getTime())) return "";
  return new Date(date.getTime() - date.getTimezoneOffset() * 60_000)
    .toISOString()
    .slice(0, 16);
}
export const fromLocalInput = (value: string) =>
  value ? new Date(value).toISOString() : null;
/** Adds the Brazilian country code to local numbers with area code. */
export function whatsAppUrl(number: string, text: string) {
  const digits = number.replace(/\D/g, "");
  const phone =
    digits.length === 10 || digits.length === 11 ? "55" + digits : digits;
  return "https://wa.me/" + phone + "?text=" + encodeURIComponent(text);
}
export const dateLabel = (date: string) =>
  new Date(date.slice(0, 10) + "T12:00:00").toLocaleDateString("pt-BR");

/** Match decimal backend rounding using integer quantities (1/10000) and cents. */
export function quotePreview(items: {quantity:number;unitPrice:number;discount:number}[], discount:number) {
 const scaled=(value:number,digits:number)=>Number.isFinite(value)&&Math.abs(value)<=1e12?BigInt(value.toFixed(digits).replace('.','')):0n
 const gross=items.reduce((sum,item)=>sum+(scaled(item.quantity,4)*scaled(item.unitPrice,2)+5000n)/10000n,0n)
 const discounts=items.reduce((sum,item)=>sum+scaled(item.discount,2),scaled(discount||0,2))
 return {subtotal:Number(gross)/100,discounts:Number(discounts)/100,total:Number(gross-discounts)/100}
}

