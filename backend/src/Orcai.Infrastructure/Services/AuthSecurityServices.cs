using System.Security.Cryptography;
using System.Text;
using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

/// <summary>RFC 6238 codes: 6 digits, 30 seconds, HMAC-SHA1, the format authenticator apps expect.</summary>
public static class Totp
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string NewSecret() => Base32(RandomNumberGenerator.GetBytes(20));

    public static long CurrentStep(DateTime utcNow) => new DateTimeOffset(utcNow, TimeSpan.Zero).ToUnixTimeSeconds() / 30;

    public static string Code(string secret, long step)
    {
        Span<byte> counter = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counter, step);
        var hash = HMACSHA1.HashData(FromBase32(secret), counter);
        var offset = hash[^1] & 0x0f;
        var value = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(offset, 4)) & 0x7fffffff;
        return (value % 1_000_000).ToString("D6");
    }

    /// <summary>Accepts one step of clock drift and returns the step used, so a code cannot be replayed.</summary>
    public static long? Match(string secret, string code, DateTime utcNow, long? lastStep)
    {
        var current = CurrentStep(utcNow);
        for (var step = current - 1; step <= current + 1; step++)
            if (step > (lastStep ?? long.MinValue) && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Code(secret, step)), Encoding.ASCII.GetBytes(code)))
                return step;
        return null;
    }

    public static string Base32(ReadOnlySpan<byte> data)
    {
        var result = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var value in data)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                result.Append(Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
            buffer &= (1 << bits) - 1;
        }
        if (bits > 0) result.Append(Alphabet[(buffer << (5 - bits)) & 31]);
        return result.ToString();
    }

    private static byte[] FromBase32(string text)
    {
        var result = new List<byte>(text.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (var letter in text)
        {
            buffer = (buffer << 5) | Alphabet.IndexOf(letter);
            bits += 5;
            if (bits < 8) continue;
            result.Add((byte)(buffer >> (bits - 8)));
            bits -= 8;
            buffer &= (1 << bits) - 1;
        }
        return [.. result];
    }
}

/// <summary>Second factor shared by the password login and the security settings. Callers save the changes.</summary>
public sealed class MfaVerifier(ITokenProtector protector)
{
    public bool Verify(User user, string? rawCode)
    {
        var code = (rawCode ?? "").Replace(" ", "").Replace("-", "").ToUpperInvariant();
        if (code.Length == 6 && user.TotpSecret is not null)
        {
            var step = Totp.Match(protector.Unprotect(user.TotpSecret), code, DateTime.UtcNow, user.TotpLastStep);
            if (step is null) return false;
            user.TotpLastStep = step;
            return true;
        }
        return code.Length == 10 && UseRecoveryCode(user, code);
    }

    private static bool UseRecoveryCode(User user, string code)
    {
        var remaining = (user.TotpRecoveryCodes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (!remaining.Remove(HashCode(code))) return false;
        user.TotpRecoveryCodes = string.Join(',', remaining);
        return true;
    }

    public static string[] IssueRecoveryCodes(User user)
    {
        var codes = Enumerable.Range(0, 8).Select(_ => Totp.Base32(RandomNumberGenerator.GetBytes(7))[..10]).ToArray();
        user.TotpRecoveryCodes = string.Join(',', codes.Select(HashCode));
        return [.. codes.Select(x => $"{x[..5]}-{x[5..]}")];
    }

    private static string HashCode(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code))).ToLowerInvariant();
}

public sealed class MfaService(IApplicationDbContext db, INotificationContext notifications, ITokenProtector protector, MfaVerifier verifier) : ServiceBase(notifications), IMfaService
{
    private const string InvalidCode = "Código de verificação inválido.";

    public Task<ServiceResult> Status(CancellationToken ct) => Execute(async () =>
    {
        var user = await CurrentUser(ct);
        if (user is null) return NotFound();
        var left = (user.TotpRecoveryCodes ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Length;
        return Ok(new MfaStatusResponse(user.TotpEnabledAt is not null, protector.IsConfigured, left));
    });

    public Task<ServiceResult> Setup(CancellationToken ct) => Execute(async () =>
    {
        if (!protector.IsConfigured) return Reject("A verificação em duas etapas ainda não está disponível neste ambiente.", NotificationKind.Conflict);
        var user = await CurrentUser(ct);
        if (user is null) return NotFound();
        if (user.TotpEnabledAt is not null) return Reject("A verificação em duas etapas já está ativa.", NotificationKind.Conflict);
        var secret = Totp.NewSecret();
        user.TotpSecret = protector.Protect(secret);
        user.TotpLastStep = null;
        await db.SaveChangesAsync(ct);
        var issuer = Uri.EscapeDataString("Orçaí");
        return Ok(new MfaSetupResponse(secret, $"otpauth://totp/{issuer}:{Uri.EscapeDataString(user.Email)}?secret={secret}&issuer={issuer}&digits=6&period=30"));
    });

    public Task<ServiceResult> Enable(MfaCodeRequest request, CancellationToken ct) => Execute(async () =>
    {
        var user = await CurrentUser(ct);
        if (user is null) return NotFound();
        if (user.TotpEnabledAt is not null) return Reject("A verificação em duas etapas já está ativa.", NotificationKind.Conflict);
        // Recovery codes do not exist yet, so only a code from the app can pass here.
        if (user.TotpSecret is null || !verifier.Verify(user, request.Code)) return Reject(InvalidCode, key: "code");
        user.TotpEnabledAt = DateTime.UtcNow;
        var codes = MfaVerifier.IssueRecoveryCodes(user);
        await db.SaveChangesAsync(ct);
        return Ok(new MfaRecoveryCodesResponse(codes));
    });

    public Task<ServiceResult> Disable(MfaCodeRequest request, CancellationToken ct) => Execute(async () =>
    {
        var user = await CurrentUser(ct);
        if (user is null) return NotFound();
        if (user.TotpEnabledAt is null) return NoContent();
        if (!verifier.Verify(user, request.Code)) return Reject(InvalidCode, key: "code");
        user.TotpEnabledAt = null;
        user.TotpSecret = null;
        user.TotpLastStep = null;
        user.TotpRecoveryCodes = null;
        await db.SaveChangesAsync(ct);
        return NoContent();
    });

    private async Task<User?> CurrentUser(CancellationToken ct)
    {
        // The business query is scoped to the signed-in tenant, and each business has a single owner.
        var ownerId = await db.Businesses.AsNoTracking().Select(x => (Guid?)x.OwnerId).SingleOrDefaultAsync(ct);
        return ownerId is null ? null : await db.Users.SingleOrDefaultAsync(x => x.Id == ownerId, ct);
    }
}

public sealed class PasswordResetService(IApplicationDbContext db, INotificationContext notifications, IPasswordHasher<User> hasher, IEmailSender email, IIntegrationSettings settings, IValidator<ForgotPasswordRequest> forgotValidator, IValidator<ResetPasswordRequest> resetValidator, ILogger<PasswordResetService> logger) : ServiceBase(notifications), IPasswordResetService
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    public Task<ServiceResult> Forgot(ForgotPasswordRequest request, CancellationToken ct) => Execute(async () =>
    {
        if (!await Validate(forgotValidator, request, ct)) return Invalid();
        var address = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.SingleOrDefaultAsync(x => x.Email == address, ct);
        // The answer is the same with or without an account, so the form does not reveal who is registered.
        if (user is null || user.BlockedAt is not null) return NoContent();
        var now = DateTime.UtcNow;
        await db.PasswordResetTokens
            .Where(x => x.UserId == user.Id && x.UsedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.UsedAt, now), ct);
        var raw = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        db.PasswordResetTokens.Add(new PasswordResetToken { UserId = user.Id, TokenHash = Hash(raw), ExpiresAt = now.Add(Lifetime) });
        await db.SaveChangesAsync(ct);
        var link = $"{settings.PublicBaseUrl}/reset-password?token={raw}";
        // Sent outside the request, otherwise the response time would also reveal who is registered.
        _ = Task.Run(() => Send(address, link), CancellationToken.None);
        return NoContent();
    });

    public Task<ServiceResult> Reset(ResetPasswordRequest request, CancellationToken ct) => Execute(async () =>
    {
        if (!await Validate(resetValidator, request, ct)) return Invalid();
        var hash = Hash(request.Token);
        var now = DateTime.UtcNow;
        var token = await db.PasswordResetTokens.Include(x => x.User).SingleOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (token is null || token.UsedAt is not null || token.ExpiresAt <= now || token.User.BlockedAt is not null)
            return Reject("Este link é inválido ou expirou. Solicite um novo.", key: "token");
        token.UsedAt = now;
        token.User.PasswordHash = hasher.HashPassword(token.User, request.NewPassword);
        await db.SaveChangesAsync(ct);
        // Whoever knew the old password loses their open sessions.
        await db.RefreshTokens
            .Where(x => x.UserId == token.UserId && x.RevokedAt == null)
            .ExecuteUpdateAsync(update => update.SetProperty(x => x.RevokedAt, now), ct);
        return NoContent();
    });

    private async Task Send(string recipient, string link)
    {
        try
        {
            await email.Send(recipient, "Redefinição de senha | Orçaí", $"Recebemos um pedido para redefinir sua senha no Orçaí.\n\nUse este link em até 1 hora:\n\n{link}\n\nSe não foi você, ignore este e-mail. Sua senha continua a mesma.", CancellationToken.None);
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Não foi possível enviar o e-mail de redefinição de senha.");
        }
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
}

public sealed class LegalService(IApplicationDbContext db, INotificationContext notifications) : ServiceBase(notifications), ILegalService
{
    private const int MaxLength = 200_000;

    public Task<ServiceResult> Get(string code, CancellationToken ct) => Execute(async () =>
    {
        if (!LegalDocument.Codes.Contains(code)) return NotFound();
        var document = await db.LegalDocuments.AsNoTracking().SingleOrDefaultAsync(x => x.Code == code, ct);
        return Ok(new LegalDocumentResponse(document?.Text ?? "", document?.Version ?? 0, document?.PublishedAt));
    });

    public Task<ServiceResult> Publish(string code, LegalDocumentRequest request, CancellationToken ct) => Execute(async () =>
    {
        if (!LegalDocument.Codes.Contains(code)) return NotFound();
        if (request.Text.Length > MaxLength) return Reject("O texto é longo demais.", key: "text");
        var document = await db.LegalDocuments.SingleOrDefaultAsync(x => x.Code == code, ct);
        if (document is null) db.LegalDocuments.Add(document = new LegalDocument { Code = code });
        document.Text = request.Text;
        document.Version++;
        document.PublishedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Ok(new LegalDocumentResponse(document.Text, document.Version, document.PublishedAt));
    });
}
