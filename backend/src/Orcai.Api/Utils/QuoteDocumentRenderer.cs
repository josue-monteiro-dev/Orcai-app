using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Orcai.Application;
using Orcai.Domain;
using Orcai.Infrastructure;
namespace Orcai.Api.Utils;

public sealed class QuoteDocumentRenderer(HybridCache cache, CacheInvalidation invalidation, IApplicationDbContext db, IIntegrationSettings settings) : IQuoteDocumentRenderer
{
    public async Task<byte[]> Render(Quote quote, Business business, Customer customer, CancellationToken ct) =>
        QuotePdf.Render(quote, business, customer, business.LogoUploadedAt != null ? await Uploaded(business.Id, ct) : await Logo(business.LogoUrl, ct),
            // Every quote sent is an invitation: whoever signs up through it credits this business.
            settings.PublicBaseUrl + (business.ReferralCode is { } code ? "/?ref=" + code : "/"));

    private Task<byte[]?> Uploaded(Guid businessId, CancellationToken ct) =>
        db.BusinessLogos.IgnoreQueryFilters().AsNoTracking().Where(x => x.BusinessId == businessId).Select(x => x.Data).SingleOrDefaultAsync(ct);

    /// <summary>Each PDF would otherwise download the logo from the business's site again.</summary>
    private async Task<byte[]?> Logo(string? url, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var key = CacheEntries.Logo(url);
        var logo = await cache.GetOrCreateAsync(key, async token => await SafeLogo.Download(url, token), CacheEntries.Image, cancellationToken: ct);
        // A failed download may be temporary: the next PDF tries again.
        if (logo == null) await invalidation.Entry(key);
        return logo;
    }
}
