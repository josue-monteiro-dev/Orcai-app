using Orcai.Domain;
namespace Orcai.Application;

public interface ICatalogService
{
    Task<ServiceResult> ListCustomers(string? search, CancellationToken ct);
    Task<ServiceResult> GetCustomer(Guid id, CancellationToken ct);
    Task<ServiceResult> CreateCustomer(CustomerRequest r, CancellationToken ct);
    Task<ServiceResult> UpdateCustomer(Guid id, CustomerRequest r, CancellationToken ct);
    Task<ServiceResult> DeleteCustomer(Guid id, CancellationToken ct);
    Task<ServiceResult> ListProducts(string? search, CancellationToken ct);
    Task<ServiceResult> CreateProduct(ProductRequest r, CancellationToken ct);
    Task<ServiceResult> UpdateProduct(Guid id, ProductRequest r, CancellationToken ct);
    Task<ServiceResult> DeleteProduct(Guid id, CancellationToken ct);
}

public interface IQuoteService
{
    Task<ServiceResult> List(string? search, Guid? customerId, QuoteStatus? status, DateOnly? from, DateOnly? to, CancellationToken ct);
    Task<ServiceResult> Get(Guid id, CancellationToken ct);
    Task<ServiceResult> CreateQuote(QuoteRequest r, CancellationToken ct);
    Task<ServiceResult> Update(Guid id, QuoteRequest r, CancellationToken ct);
    Task<ServiceResult> Delete(Guid id, CancellationToken ct);
    Task<ServiceResult> Send(Guid id, CancellationToken ct);
    Task<ServiceResult> Duplicate(Guid id, CancellationToken ct);
}

public interface IPublicQuoteService
{
    Task<ServiceResult> Get(string token, CancellationToken ct);
    Task<ServiceResult> Approve(string token, CancellationToken ct);
    Task<ServiceResult> RejectQuote(string token, CancellationToken ct);
}

public interface IChargeService
{
    Task<ServiceResult> List(CancellationToken ct);
    Task<ServiceResult> Get(Guid id, CancellationToken ct);
    Task<ServiceResult> Create(ChargeRequest r, CancellationToken ct);
    Task<ServiceResult> MarkPaid(Guid id, PaymentRequest r, CancellationToken ct);
}

public interface IDashboardService
{
    Task<ServiceResult> Summary(CancellationToken ct);
}

public interface IAccountService
{
    Task<ServiceResult> Register(RegisterRequest request, CancellationToken ct);
    Task<ServiceResult> Login(LoginRequest request, CancellationToken ct);
    Task<ServiceResult> GetBusiness(CancellationToken ct);
    Task<ServiceResult> UpdateBusiness(UpdateBusinessRequest request, CancellationToken ct);
}

public interface ITokenIssuer { AuthResponse Issue(User user); }
public interface ITenantService { Task<Guid?> FindBusiness(Guid owner, CancellationToken ct); }
public interface IQuoteDocumentRenderer { Task<byte[]> Render(Quote quote, Business business, Customer customer, CancellationToken ct); }

public interface IQuoteDocumentService
{
    Task<ServiceResult> Get(Guid id, CancellationToken ct);
}
