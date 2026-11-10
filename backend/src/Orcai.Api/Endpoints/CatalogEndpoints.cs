using Orcai.Api.Utils;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Api;

public static class CatalogEndpoints
{
    public static void MapCatalog(this WebApplication app)
    {
        var customers = app.MapGroup("/api/customers").RequireAuthorization();
        customers.MapGet("", async (string? search, ICatalogService service, INotificationContext notifications, CancellationToken ct) => (await service.ListCustomers(search, ct)).ToHttpResult(notifications));
        customers.MapGet("/page", async (string? search, int? page, int? pageSize, ICatalogService service, INotificationContext notifications, CancellationToken ct) => (await service.PageCustomers(search, page ?? 1, pageSize ?? 25, ct)).ToHttpResult(notifications));
        customers.MapGet("/{id:guid}", async (Guid id, ICatalogService service, INotificationContext notifications, CancellationToken ct) => (await service.GetCustomer(id, ct)).ToHttpResult(notifications));
        customers.MapPost("", async (CustomerRequest r, ICatalogService service, INotificationContext notifications, CancellationToken ct) => (await service.CreateCustomer(r, ct)).ToHttpResult(notifications));
        customers.MapPut("/{id:guid}", async (Guid id, CustomerRequest r, ICatalogService service, INotificationContext notifications, CancellationToken ct) => (await service.UpdateCustomer(id, r, ct)).ToHttpResult(notifications));
        customers.MapDelete("/{id:guid}", async (Guid id, ICatalogService service, INotificationContext notifications, CancellationToken ct) => (await service.DeleteCustomer(id, ct)).ToHttpResult(notifications));
        var products = app.MapGroup("/api/products").RequireAuthorization();
        products.MapGet("", async (string? search, ICatalogService service, INotificationContext notifications, CancellationToken ct) => (await service.ListProducts(search, ct)).ToHttpResult(notifications));
        products.MapPost("", async (ProductRequest r, ICatalogService service, INotificationContext notifications, CancellationToken ct) => (await service.CreateProduct(r, ct)).ToHttpResult(notifications));
        products.MapPut("/{id:guid}", async (Guid id, ProductRequest r, ICatalogService service, INotificationContext notifications, CancellationToken ct) => (await service.UpdateProduct(id, r, ct)).ToHttpResult(notifications));
        products.MapDelete("/{id:guid}", async (Guid id, ICatalogService service, INotificationContext notifications, CancellationToken ct) => (await service.DeleteProduct(id, ct)).ToHttpResult(notifications));
    }
}
