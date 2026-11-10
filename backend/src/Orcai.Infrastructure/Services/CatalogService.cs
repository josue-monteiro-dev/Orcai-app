using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class CatalogService(IApplicationDbContext db, ICurrentTenant tenant, INotificationContext notifications, IValidator<CustomerRequest> customerValidator, IValidator<ProductRequest> productValidator) : ServiceBase(notifications), ICatalogService
{
    public Task<ServiceResult> ListCustomers(string? search, CancellationToken ct) => Execute(async () =>
        {
            var query = db.Customers.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim().ToLower(); query = query.Where(x => x.Name.ToLower().Contains(term)); }
            return Ok(await query.OrderBy(x => x.Name).Take(500).ToListAsync(ct));
        });

    // Customers screen grid: searches name, contact and document, ordered by name, one page at a time.
    public Task<ServiceResult> PageCustomers(string? search, int page, int pageSize, CancellationToken ct) => Execute(async () =>
        {
            page = Math.Max(page, 1);
            pageSize = pageSize <= 0 ? 25 : Math.Clamp(pageSize, 10, 100);
            var query = db.Customers.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim().ToLower();
                query = query.Where(x => x.Name.ToLower().Contains(term)
                    || (x.Email != null && x.Email.ToLower().Contains(term))
                    || (x.Phone != null && x.Phone.Contains(term))
                    || (x.WhatsApp != null && x.WhatsApp.Contains(term))
                    || (x.Document != null && x.Document.Contains(term)));
            }
            var total = await query.CountAsync(ct);
            var items = await query.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(ct);
            return Ok(new { items, total, page, pageSize });
        });

    public Task<ServiceResult> GetCustomer(Guid id, CancellationToken ct) => Execute(async () =>
        { return await db.Customers.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct) is { } item ? Ok(item) : NotFound(); });

    public Task<ServiceResult> CreateCustomer(CustomerRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(customerValidator, r, ct)) return Invalid();
            if (tenant.BusinessId is not Guid businessId) return Forbid();
            var item = new Customer { BusinessId = businessId }; Copy(r, item);
            db.Customers.Add(item); await db.SaveChangesAsync(ct);
            return Created("/api/customers/" + item.Id, item);
        });

    public Task<ServiceResult> UpdateCustomer(Guid id, CustomerRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(customerValidator, r, ct)) return Invalid();
            var item = await db.Customers.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (item == null) return NotFound();
            Copy(r, item); await db.SaveChangesAsync(ct); return Ok(item);
        });

    public Task<ServiceResult> DeleteCustomer(Guid id, CancellationToken ct) => Execute(async () =>
        {
            var item = await db.Customers.SingleOrDefaultAsync(x => x.Id == id, ct);

            if (item == null) return NotFound();
            if (await db.Quotes.AnyAsync(x => x.CustomerId == id, ct) || await db.Charges.AnyAsync(x => x.CustomerId == id, ct))
                return Reject("Cliente possui orçamentos ou cobranças e não pode ser excluído.", NotificationKind.Conflict);
            db.Customers.Remove(item);
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateException) { return Reject("Cliente em uso. Atualize a lista.", NotificationKind.Conflict); }
            return NoContent();
        });

    public Task<ServiceResult> ListProducts(string? search, CancellationToken ct) => Execute(async () =>
        {
            var query = db.Products.AsNoTracking();

            if (!string.IsNullOrWhiteSpace(search)) { var term = search.Trim().ToLower(); query = query.Where(x => x.Name.ToLower().Contains(term)); }
            return Ok(await query.OrderBy(x => x.Name).Take(500).ToListAsync(ct));
        });

    public Task<ServiceResult> CreateProduct(ProductRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(productValidator, r, ct)) return Invalid();
            if (tenant.BusinessId is not Guid businessId) return Forbid();
            var item = new ProductService { BusinessId = businessId }; Copy(r, item);
            db.Products.Add(item); await db.SaveChangesAsync(ct); return Created("/api/products/" + item.Id, item);
        });

    public Task<ServiceResult> UpdateProduct(Guid id, ProductRequest r, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(productValidator, r, ct)) return Invalid();
            var item = await db.Products.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (item == null) return NotFound();
            Copy(r, item); await db.SaveChangesAsync(ct); return Ok(item);
        });

    public Task<ServiceResult> DeleteProduct(Guid id, CancellationToken ct) => Execute(async () =>
        {
            var item = await db.Products.SingleOrDefaultAsync(x => x.Id == id, ct);

            if (item == null) return NotFound();
            if (await db.QuoteItems.AnyAsync(x => x.ProductServiceId == id, ct)) { item.Active = false; await db.SaveChangesAsync(ct); return Ok(new { archived = true }); }
            db.Products.Remove(item);
            try { await db.SaveChangesAsync(ct); } catch (DbUpdateException) { return Reject("Serviço em uso. Desative-o para preservar os orçamentos.", NotificationKind.Conflict); }
            return NoContent();
        });

    private static void Copy(CustomerRequest r, Customer c)
    {
        c.Name = r.Name.Trim(); c.Document = r.Document; c.Email = r.Email; c.Phone = r.Phone;
        c.WhatsApp = r.WhatsApp; c.Address = r.Address; c.Notes = r.Notes;
    }
    private static void Copy(ProductRequest r, ProductService p)
    {
        p.Name = r.Name.Trim(); p.Description = r.Description; p.Unit = r.Unit.Trim(); p.UnitPrice = r.UnitPrice; p.Active = r.Active;
    }
}
