using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Npgsql;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class AccountService(IApplicationDbContext db, INotificationContext notifications, IPasswordHasher<User> hasher, ITokenIssuer tokens, IValidator<RegisterRequest> registerValidator, IValidator<LoginRequest> loginValidator, IValidator<UpdateBusinessRequest> businessValidator) : ServiceBase(notifications), IAccountService
{
    private static readonly string DummyHash = new PasswordHasher<User>(Microsoft.Extensions.Options.Options.Create(new PasswordHasherOptions { IterationCount = 210_000 })).HashPassword(new User(), Guid.NewGuid().ToString());
    public Task<ServiceResult> Register(RegisterRequest request, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(registerValidator, request, ct)) return Invalid();
            var email = request.Email.Trim().ToLowerInvariant();
            if (await db.Users.AnyAsync(x => x.Email == email, ct)) return Reject("Não foi possível cadastrar este e-mail.", NotificationKind.Conflict);
            var user = new User { Name = request.Name.Trim(), Email = email };
            user.PasswordHash = hasher.HashPassword(user, request.Password);
            db.Users.Add(user);
            db.Businesses.Add(new Business { OwnerId = user.Id, Name = request.BusinessName.Trim(), Email = email });
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            { return Reject("Não foi possível cadastrar este e-mail.", NotificationKind.Conflict); }
            return Ok(tokens.Issue(user));
        });

    public Task<ServiceResult> Login(LoginRequest request, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(loginValidator, request, ct)) return Invalid();
            var email = request.Email.Trim().ToLowerInvariant();
            var user = await db.Users.SingleOrDefaultAsync(x => x.Email == email, ct);
            // Perform a hash verification even for unknown accounts to reduce timing differences.
            var candidate = user ?? new User();
            var hash = user?.PasswordHash ?? DummyHash;
            var result = hasher.VerifyHashedPassword(candidate, hash, request.Password);
            if (user == null || result == PasswordVerificationResult.Failed) return Unauthorized();
            if (result == PasswordVerificationResult.SuccessRehashNeeded)
            {
                user.PasswordHash = hasher.HashPassword(user, request.Password);
                await db.SaveChangesAsync(ct);
            }
            return Ok(tokens.Issue(user));
        });

    public Task<ServiceResult> GetBusiness(CancellationToken ct) => Execute(async () =>
        {
            var entity = await db.Businesses.AsNoTracking().SingleOrDefaultAsync(ct);

            return entity is null ? NotFound() : Ok(ToResponse(entity));
        });

    public Task<ServiceResult> UpdateBusiness(UpdateBusinessRequest request, CancellationToken ct) => Execute(async () =>
        {
            if (!await Validate(businessValidator, request, ct)) return Invalid();
            var entity = await db.Businesses.SingleOrDefaultAsync(ct);
            if (entity is null) return NotFound();
            entity.Name = request.Name.Trim(); entity.Document = request.Document; entity.Email = request.Email;
            entity.Phone = request.Phone; entity.WhatsApp = request.WhatsApp; entity.LogoUrl = request.LogoUrl; entity.Address = request.Address;
            await db.SaveChangesAsync(ct);
            return Ok(ToResponse(entity));
        });

    private static BusinessResponse ToResponse(Business b) => new(b.Id, b.Name, b.Document, b.Email, b.Phone, b.WhatsApp, b.LogoUrl, b.Address);
}
