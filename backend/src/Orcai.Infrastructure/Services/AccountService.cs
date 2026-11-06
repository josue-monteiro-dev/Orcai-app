using FluentValidation;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Npgsql;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class AccountService(IApplicationDbContext db, INotificationContext notifications, IPasswordHasher<User> hasher, ITokenIssuer tokens, IValidator<RegisterRequest> registerValidator, IValidator<LoginRequest> loginValidator, IValidator<UpdateBusinessRequest> businessValidator, IGoogleTokenValidator googleTokens, MfaVerifier mfa) : ServiceBase(notifications), IAccountService
{
    private const string BlockedMessage = "Esta conta está bloqueada. Fale com o suporte do Orçaí.";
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
            return Ok(await CreateSession(user, ct));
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
            if (user.BlockedAt is not null) return Reject(BlockedMessage, NotificationKind.Conflict);
            if (user.TotpEnabledAt is not null)
            {
                if (string.IsNullOrWhiteSpace(request.TotpCode)) return Reject("Informe o código de verificação.", key: "totpCode");
                if (!mfa.Verify(user, request.TotpCode)) return Reject("Código de verificação inválido.", key: "totpCode");
            }
            if (result == PasswordVerificationResult.SuccessRehashNeeded)
            {
                user.PasswordHash = hasher.HashPassword(user, request.Password);
                await db.SaveChangesAsync(ct);
            }
            return Ok(await CreateSession(user, ct));
        });

    public Task<ServiceResult> GoogleSignIn(GoogleSignInRequest request, CancellationToken ct) => Execute(async () =>
    {
        var identity = await googleTokens.Validate(request.Credential, ct);
        if (identity is null) return Unauthorized();
        var user = await FindGoogleUser(identity, ct);
        // Signing in never creates an account: a new business has to go through sign-up.
        if (user is null) return NotFound();
        return await FinishGoogleLogin(user, identity, ct);
    });

    public Task<ServiceResult> GoogleSignUp(GoogleSignUpRequest request, CancellationToken ct) => Execute(async () =>
    {
        var identity = await googleTokens.Validate(request.Credential, ct);
        if (identity is null) return Unauthorized();
        var user = await FindGoogleUser(identity, ct);
        if (user is not null) return await FinishGoogleLogin(user, identity, ct);

        var businessName = request.BusinessName?.Trim();
        if (string.IsNullOrWhiteSpace(businessName) || businessName.Length > 160) return Reject("Informe o nome da empresa.", key: "businessName");
        user = new User
        {
            Name = string.IsNullOrWhiteSpace(identity.Name) ? identity.Email : identity.Name.Trim(),
            Email = identity.Email,
            PasswordHash = hasher.HashPassword(new User(), Guid.NewGuid().ToString())
        };
        db.Users.Add(user);
        db.Businesses.Add(new Business { OwnerId = user.Id, Name = businessName, Email = identity.Email });
        return await FinishGoogleLogin(user, identity, ct);
    });

    private async Task<User?> FindGoogleUser(GoogleIdentity identity, CancellationToken ct) =>
        await db.Users.SingleOrDefaultAsync(x => x.GoogleSubject == identity.Subject, ct)
        ?? await db.Users.SingleOrDefaultAsync(x => x.Email == identity.Email, ct);

    private async Task<ServiceResult> FinishGoogleLogin(User user, GoogleIdentity identity, CancellationToken ct)
    {
        if (user.BlockedAt is not null) return Reject(BlockedMessage, NotificationKind.Conflict);
        if (user.GoogleSubject is not null && user.GoogleSubject != identity.Subject)
            return Reject("Este e-mail já está vinculado a outra conta Google.", NotificationKind.Conflict);
        user.GoogleSubject = identity.Subject;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        { return Reject("Não foi possível vincular esta conta Google.", NotificationKind.Conflict); }
        return Ok(await CreateSession(user, ct));
    }

    public Task<ServiceResult> Refresh(string refreshToken, CancellationToken ct) => Execute(async () =>
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return Unauthorized();
        var hash = Hash(refreshToken);
        var current = await db.RefreshTokens.Include(x => x.User).SingleOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (current is null) return Unauthorized();
        if (current.RevokedAt is not null)
        {
            await db.RefreshTokens
                .Where(x => x.UserId == current.UserId && x.RevokedAt == null)
                .ExecuteUpdateAsync(update => update.SetProperty(x => x.RevokedAt, DateTime.UtcNow), ct);
            return Unauthorized();
        }
        if (current.ExpiresAt <= DateTime.UtcNow || current.User.BlockedAt is not null) return Unauthorized();
        current.RevokedAt = DateTime.UtcNow;
        var session = await CreateSession(current.User, ct);
        current.ReplacedByHash = Hash(session.RefreshToken);
        await db.SaveChangesAsync(ct);
        return Ok(session);
    });

    public Task<ServiceResult> Logout(string refreshToken, CancellationToken ct) => Execute(async () =>
    {
        if (!string.IsNullOrWhiteSpace(refreshToken))
        {
            var token = await db.RefreshTokens.SingleOrDefaultAsync(x => x.TokenHash == Hash(refreshToken), ct);
            if (token is not null && token.RevokedAt is null)
            {
                token.RevokedAt = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
            }
        }
        return NoContent();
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

    private async Task<AuthSession> CreateSession(User user, CancellationToken ct)
    {
        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));
        db.RefreshTokens.Add(new RefreshToken
        {
            UserId = user.Id,
            TokenHash = Hash(raw),
            ExpiresAt = DateTime.UtcNow.AddDays(30)
        });
        await db.SaveChangesAsync(ct);
        return new AuthSession(tokens.Issue(user), raw);
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}
