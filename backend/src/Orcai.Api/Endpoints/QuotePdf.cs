using Orcai.Application;
using System.Globalization;
using MigraDoc.DocumentObjectModel;
using MigraDoc.Rendering;
using PdfSharp.Fonts;
using Orcai.Domain;
using Orcai.Api.Utils;
namespace Orcai.Api;

public sealed class OrcaiFontResolver : IFontResolver
{
    public FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) => new(bold ? "NotoSans-Bold" : "NotoSans-Regular");
    public byte[] GetFont(string faceName) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fonts", faceName + ".ttf"));
}
public static class QuotePdf
{
    private static readonly CultureInfo Pt = CultureInfo.GetCultureInfo("pt-BR");
    private static readonly Dictionary<QuoteStatus, string> Labels = new() { { QuoteStatus.Draft, "Rascunho" }, { QuoteStatus.Sent, "Enviado" }, { QuoteStatus.Viewed, "Visualizado" }, { QuoteStatus.Approved, "Aprovado" }, { QuoteStatus.Rejected, "Recusado" }, { QuoteStatus.Expired, "Expirado" }, { QuoteStatus.Cancelled, "Cancelado" } };
    public static void MapQuotePdf(this WebApplication app)
    {
        app.MapGet("/api/quotes/{id:guid}/pdf", async (Guid id, IQuoteDocumentService service, INotificationContext notifications, CancellationToken ct) => (await service.Get(id, ct)).ToHttpResult(notifications)).RequireAuthorization();
    }
    public static byte[] Render(Quote quote, Business business, Customer customer, byte[]? logo = null, string? signupLink = null)
    {
        var doc = new Document(); doc.Info.Title = "Orçamento " + quote.Number; doc.Info.Author = business.Name;
        var normal = doc.Styles[StyleNames.Normal]!; normal.Font.Name = "Noto Sans"; normal.Font.Size = 9; normal.Font.Color = Color.FromRgb(30, 45, 35); normal.ParagraphFormat.SpaceAfter = Unit.FromPoint(5);
        var section = doc.AddSection(); section.PageSetup.PageFormat = PageFormat.A4; section.PageSetup.TopMargin = Unit.FromCentimeter(1.7); section.PageSetup.BottomMargin = Unit.FromCentimeter(1.8); section.PageSetup.LeftMargin = section.PageSetup.RightMargin = Unit.FromCentimeter(1.6);
        var footer = section.Footers.Primary.AddParagraph("Orçaí por JKLG Labs  |  " + quote.Number + "  |  Página "); footer.AddPageField(); footer.AddText(" de "); footer.AddNumPagesField(); footer.Format.Font.Size = 8; footer.Format.Font.Color = Colors.Gray; footer.Format.Alignment = ParagraphAlignment.Center; if (signupLink != null) { var invite = section.Footers.Primary.AddParagraph("Orçamento feito com Orçaí. Crie o seu grátis: "); invite.AddHyperlink(signupLink, HyperlinkType.Web).AddText(signupLink); invite.Format.Font.Size = 8; invite.Format.Font.Color = Colors.Gray; invite.Format.Alignment = ParagraphAlignment.Center; }
        if (logo != null) { var image = section.AddImage("base64:" + Convert.ToBase64String(logo)); using var decoded = PdfSharp.Drawing.XImage.FromStream(new MemoryStream(logo)); var ratio = (double)decoded.PixelWidth / decoded.PixelHeight; image.LockAspectRatio = true; if (ratio >= 1.5) image.Width = Unit.FromCentimeter(2.5); else image.Height = Unit.FromCentimeter(1.5); }
        var brand = section.AddParagraph(WrapLongWords(business.Name)); brand.Format.Font.Size = 24; brand.Format.Font.Bold = true; brand.Format.Font.Color = Color.FromRgb(0, 115, 65);
        foreach (var text in new[] { business.Document, business.Email, business.Phone, business.Address }) if (!string.IsNullOrWhiteSpace(text)) section.AddParagraph(WrapLongWords(text));
        var title = section.AddParagraph("ORÇAMENTO " + quote.Number); title.Format.SpaceBefore = Unit.FromCentimeter(.6); title.Format.Font.Size = 16; title.Format.Font.Bold = true;
        if (!string.IsNullOrWhiteSpace(quote.Title)) { var subject = section.AddParagraph(WrapLongWords(quote.Title)); subject.Format.Font.Size = 12; subject.Format.Font.Bold = true; }
        section.AddParagraph("Status: " + Labels[QuoteRules.Status(quote, BusinessDate.Today)] + "   |   Emissão: " + quote.IssueDate.ToString("dd/MM/yyyy") + "   |   Validade: " + quote.ExpirationDate.ToString("dd/MM/yyyy")
            + (quote.DeliveryDays is int days ? "   |   Prazo de entrega: " + (days == 0 ? "imediato" : days == 1 ? "1 dia útil" : days + " dias úteis") : ""));
        var client = section.AddParagraph("PREPARADO PARA"); client.Format.SpaceBefore = Unit.FromCentimeter(.4); client.Format.Font.Size = 8; client.Format.Font.Bold = true;
        section.AddParagraph(WrapLongWords(customer.Name));
        foreach (var text in new[] { customer.Document, customer.Email, customer.Phone, customer.Address }) if (!string.IsNullOrWhiteSpace(text)) section.AddParagraph(WrapLongWords(text));
        section.AddParagraph().Format.SpaceAfter = Unit.FromPoint(8);
        var table = section.AddTable(); table.Borders.Bottom.Width = .5; table.Borders.Bottom.Color = Color.FromRgb(220, 230, 224); table.Rows.LeftIndent = 0;
        // With prices hidden the customer sees what is being quoted and the total, not the value of each item.
        var priced = !quote.HideItemPrices;
        foreach (var width in priced ? new[] { 7.3, 1.5, 3.0, 2.6, 3.4 } : [15.3, 2.5]) table.AddColumn(Unit.FromCentimeter(width));
        table.TopPadding = table.BottomPadding = Unit.FromPoint(7);
        var header = table.AddRow(); header.HeadingFormat = true; header.Shading.Color = Color.FromRgb(8, 38, 24); header.Format.Font.Color = Colors.White; header.Format.Font.Bold = true;
        var labels = priced ? new[] { "Descrição", "Qtd.", "Unitário", "Desconto", "Total" } : ["Descrição", "Qtd."]; for (var i = 0; i < labels.Length; i++) header.Cells[i].AddParagraph(labels[i]);
        foreach (var item in quote.Items.OrderBy(x => x.Position))
        {
            // Split lengthy descriptions across rows, allowing pagination without a row taller than a page.
            var parts = SplitDescription(item.Description);
            for (var part = 0; part < parts.Length; part++)
            {
                var row = table.AddRow(); row.Cells[0].AddParagraph(WrapLongWords(parts[part]));
                if (part == 0) { row.Cells[1].AddParagraph(item.Quantity.ToString("0.####", Pt)); if (priced) { row.Cells[2].AddParagraph(Money(item.UnitPrice)); row.Cells[3].AddParagraph(Money(item.Discount)); row.Cells[4].AddParagraph(Money(item.Total)); } }
                for (var i = 1; i < labels.Length; i++) row.Cells[i].Format.Alignment = ParagraphAlignment.Right;
                if (priced && (item.Total >= 1000000000m || item.UnitPrice >= 100000000m)) row.Format.Font.Size = 7;
            }
        }
        var subtotal = section.AddParagraph("Subtotal: " + Money(quote.Subtotal)); subtotal.Format.SpaceBefore = Unit.FromCentimeter(.5); subtotal.Format.Alignment = ParagraphAlignment.Right; subtotal.Format.KeepWithNext = true;
        var discounts = section.AddParagraph("Descontos dos itens: " + Money(quote.Items.Sum(x => x.Discount)) + "   |   Desconto adicional: " + Money(quote.Discount)); discounts.Format.Alignment = ParagraphAlignment.Right; discounts.Format.KeepWithNext = true;
        if (quote.Shipping > 0) { var shipping = section.AddParagraph("Frete: " + Money(quote.Shipping)); shipping.Format.Alignment = ParagraphAlignment.Right; shipping.Format.KeepWithNext = true; }
        var total = section.AddParagraph("TOTAL  " + Money(quote.Total)); total.Format.Alignment = ParagraphAlignment.Right; total.Format.Font.Size = 20; total.Format.Font.Bold = true; total.Format.Font.Color = Color.FromRgb(0, 115, 65);
        if (!string.IsNullOrWhiteSpace(quote.Notes)) { var notes = section.AddParagraph("Observações"); notes.Format.SpaceBefore = Unit.FromCentimeter(.5); notes.Format.Font.Bold = true; notes.Format.KeepWithNext = true; section.AddParagraph(WrapLongWords(quote.Notes)); }
        if (!string.IsNullOrWhiteSpace(quote.Terms)) { var terms = section.AddParagraph("Condições gerais"); terms.Format.SpaceBefore = Unit.FromCentimeter(.5); terms.Format.Font.Bold = true; terms.Format.KeepWithNext = true; section.AddParagraph(WrapLongWords(quote.Terms)); }
        if (quote.RespondedAt.HasValue) section.AddParagraph("Resposta registrada em " + TimeZoneInfo.ConvertTimeBySystemTimeZoneId(quote.RespondedAt.Value, "America/Sao_Paulo").ToString("dd/MM/yyyy HH:mm", Pt) + " (Brasília).");
        var renderer = new PdfDocumentRenderer { Document = doc }; renderer.RenderDocument(); using var stream = new MemoryStream(); renderer.PdfDocument.Save(stream, false); return stream.ToArray();
    }
    private static string Money(decimal amount) => amount.ToString("C2", Pt);
    private static string[] SplitDescription(string value) => Enumerable.Range(0, (value.Length + 299) / 300).Select(i => value.Substring(i * 300, Math.Min(300, value.Length - i * 300))).ToArray();
    private static string WrapLongWords(string value) => System.Text.RegularExpressions.Regex.Replace(value, @"\S{25,}", m => string.Join("\u200b", Enumerable.Range(0, (m.Value.Length + 19) / 20).Select(i => m.Value.Substring(i * 20, Math.Min(20, m.Value.Length - i * 20)))));
}
