using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Api;

public sealed class QuoteDocumentRenderer : IQuoteDocumentRenderer
{
    public async Task<byte[]> Render(Quote quote, Business business, Customer customer, CancellationToken ct) =>
        QuotePdf.Render(quote, business, customer, await SafeLogo.Download(business.LogoUrl, ct));
}
