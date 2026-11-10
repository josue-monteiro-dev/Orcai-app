using Orcai.Domain;
namespace Orcai.Application;

public interface ICatalogService
{
    Task<ServiceResult> ListCustomers(string? search, CancellationToken ct);
    Task<ServiceResult> PageCustomers(string? search, int page, int pageSize, CancellationToken ct);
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
    Task<ServiceResult> Renew(Guid id, QuoteRenewRequest r, CancellationToken ct);
    Task<ServiceResult> Cancel(Guid id, CancellationToken ct);
}

public interface IPublicQuoteService
{
    Task<ServiceResult> Get(string token, CancellationToken ct);
    Task<ServiceResult> Approve(string token, CancellationToken ct);
    Task<ServiceResult> RejectQuote(string token, CancellationToken ct);
    Task<ServiceResult> Document(string token, CancellationToken ct);
    /// <summary>Online payment of an approved quote through the Asaas checkout; returns its address.</summary>
    Task<ServiceResult> Pay(string token, CancellationToken ct);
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

public interface ICrmService
{
    Task<ServiceResult> ListLeads(string? search, LeadStage? stage, CancellationToken ct);
    Task<ServiceResult> Summary(CancellationToken ct);
    Task<ServiceResult> CreateLead(LeadRequest r, CancellationToken ct);
    Task<ServiceResult> UpdateLead(Guid id, LeadRequest r, CancellationToken ct);
    Task<ServiceResult> ChangeStage(Guid id, LeadStageRequest r, CancellationToken ct);
    Task<ServiceResult> UpdateTask(Guid id, LeadTaskRequest r, CancellationToken ct);
    Task<ServiceResult> TaskHistory(Guid id, CancellationToken ct);
    Task<ServiceResult> DeleteLead(Guid id, CancellationToken ct);
    Task<ServiceResult> Customers(string? search, CancellationToken ct);
    Task<ServiceResult> Reactivation(string? category, CancellationToken ct);
}

public interface IAgendaService
{
    Task<ServiceResult> List(DateTimeOffset? from, DateTimeOffset? to, Guid? customerId, CancellationToken ct);
    Task<ServiceResult> Create(AppointmentRequest r, CancellationToken ct);
    Task<ServiceResult> Update(Guid id, AppointmentRequest r, CancellationToken ct);
    Task<ServiceResult> SetStatus(Guid id, AppointmentStatusRequest r, CancellationToken ct);
    Task<ServiceResult> Delete(Guid id, CancellationToken ct);
}

public interface IConversationService
{
    Task<ServiceResult> List(string? search, string? filter, CancellationToken ct);
    Task<ServiceResult> Thread(Guid customerId, CancellationToken ct);
    Task<ServiceResult> AddMessage(Guid customerId, ConversationMessageRequest r, CancellationToken ct);
    Task<ServiceResult> DeleteMessage(Guid id, CancellationToken ct);
}

public interface IAppNotificationService
{
    Task<ServiceResult> List(bool unreadOnly, int page, int pageSize, CancellationToken ct);
    Task<ServiceResult> UnreadCount(CancellationToken ct);
    Task<ServiceResult> SetRead(Guid id, NotificationReadRequest r, CancellationToken ct);
    Task<ServiceResult> ReadAll(CancellationToken ct);
}

public interface IAccountService
{
    Task<ServiceResult> Register(RegisterRequest request, CancellationToken ct);
    Task<ServiceResult> Login(LoginRequest request, CancellationToken ct);
    Task<ServiceResult> GoogleSignIn(GoogleSignInRequest request, CancellationToken ct);
    Task<ServiceResult> GoogleSignUp(GoogleSignUpRequest request, CancellationToken ct);
    Task<ServiceResult> Refresh(string refreshToken, CancellationToken ct);
    Task<ServiceResult> Logout(string refreshToken, CancellationToken ct);
    Task<ServiceResult> GetBusiness(CancellationToken ct);
    Task<ServiceResult> UpdateBusiness(UpdateBusinessRequest request, CancellationToken ct);
    Task<ServiceResult> OnboardingGuide(CancellationToken ct);
    Task<ServiceResult> MarkOnboardingGuideSeen(CancellationToken ct);
    /// <summary>Data already checked by the caller: a PNG or JPEG of up to <see cref="BusinessLogo.MaxBytes"/>.</summary>
    Task<ServiceResult> SetLogo(byte[] data, string contentType, CancellationToken ct);
    Task<ServiceResult> RemoveLogo(CancellationToken ct);
}

public interface ITokenIssuer { AuthResponse Issue(User user); }
public interface ITenantService
{
    Task<UserAccess> Access(Guid user, CancellationToken ct);
}
public interface IQuoteDocumentRenderer { Task<byte[]> Render(Quote quote, Business business, Customer customer, CancellationToken ct); }

public interface IQuoteDocumentService
{
    Task<ServiceResult> Get(Guid id, CancellationToken ct);
}
