using Google.Apis.Auth;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Orcai.Application;
using Orcai.Domain;
namespace Orcai.Infrastructure.Services;

public sealed class GoogleTokenValidator(IConfiguration configuration, ILogger<GoogleTokenValidator> logger) : IGoogleTokenValidator
{
    public async Task<GoogleIdentity?> Validate(string credential, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(credential)) return null;
        var clientId = configuration["Google:ClientId"];
        if (string.IsNullOrWhiteSpace(clientId))
        {
            logger.LogError("Google:ClientId não está configurado; o login com Google está indisponível.");
            throw new BusinessRuleException("Login com Google ainda não está configurado.");
        }
        try
        {
            var payload = await GoogleJsonWebSignature.ValidateAsync(credential, new GoogleJsonWebSignature.ValidationSettings { Audience = [clientId] });
            if (!payload.EmailVerified || string.IsNullOrWhiteSpace(payload.Email) || string.IsNullOrWhiteSpace(payload.Subject))
            {
                logger.LogWarning("Token Google recusado: a conta não tem e-mail verificado.");
                return null;
            }
            return new GoogleIdentity(payload.Subject, payload.Email.Trim().ToLowerInvariant(), payload.Name);
        }
        catch (InvalidJwtException exception)
        {
            // The message states the reason (audience, expiry, signature) and never contains the token.
            logger.LogWarning("Token Google inválido: {Reason}", exception.Message);
            return null;
        }
        catch (HttpRequestException exception)
        {
            logger.LogError(exception, "Não foi possível obter as chaves públicas do Google.");
            throw new BusinessRuleException("Não foi possível falar com o Google agora. Tente novamente em instantes.");
        }
    }
}
