namespace Orcai.Domain;

/// <summary>
/// The platform owner's account, as in ClinicOS: always admin, never blocked, and its business is where every other
/// business of the platform shows up as a customer with an opportunity in the CRM.
/// </summary>
public static class PlatformAdmin
{
    public const string DefaultEmail = "eaglejosue@gmail.com";
    public const string LeadTitle = "Assinatura Orçaí";
    public const string LeadSource = "Cadastro no Orçaí";

    public static bool Is(string? email, string adminEmail = DefaultEmail) =>
        email != null && string.Equals(email.Trim(), adminEmail.Trim(), StringComparison.OrdinalIgnoreCase);
}
