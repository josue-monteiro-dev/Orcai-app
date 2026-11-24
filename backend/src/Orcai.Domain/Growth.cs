using System.Security.Cryptography;
namespace Orcai.Domain;

/// <summary>A lifecycle e-mail already sent to a business, so each one goes out once (trial reminders, payment problems).</summary>
public sealed class BusinessEmail : Entity
{
    public Guid BusinessId { get; set; }
    public string Kind { get; set; } = "";
}

public static class LifecycleEmails
{
    public const string Welcome = "trial-welcome";
    public const string TrialEnding = "trial-ending";
    public const string TrialEnded = "trial-ended";
    public static string Overdue(string paymentId) => "overdue:" + paymentId;
    public const string ReferralReward = "referral-reward";
    /// <summary>Sent to the platform admin, not to the business: a new account signed up.</summary>
    public const string AdminSignup = "admin-signup";
}

/// <summary>Refer a business: when it pays and keeps the plan past the withdrawal period, the referrer gets a free month.</summary>
public static class Referrals
{
    public const int RewardMonths = 1;
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>Eight characters without look-alikes (0/O, 1/I), easy to read aloud and type.</summary>
    public static string NewCode() => string.Create(8, 0, (span, _) =>
    {
        for (var i = 0; i < span.Length; i++) span[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
    });

    public static string? Normalize(string? code) =>
        string.IsNullOrWhiteSpace(code) ? null : new string(code.Trim().ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray()) is { Length: >= 4 and <= 12 } clean ? clean : null;

    /// <summary>The free month starts where the access already granted ends (trial, paid period or an earlier bonus).</summary>
    public static DateTime ExtendBonus(Business referrer, DateTime now)
    {
        var start = new[] { now, referrer.TrialEndsAt ?? now, referrer.PaidThrough ?? now, referrer.BonusUntil ?? now }.Max();
        return start.AddMonths(RewardMonths);
    }
}

/// <summary>Starter catalog by trade, so the first quote takes minutes. Prices are references for the owner to adjust.</summary>
public static class BusinessSegments
{
    public sealed record Item(string Name, string Unit, decimal UnitPrice);

    public static readonly IReadOnlyDictionary<string, (string Label, Item[] Items)> All = new Dictionary<string, (string, Item[])>
    {
        ["refrigeracao"] = ("Ar-condicionado e refrigeração",
        [
            new("Visita técnica / diagnóstico", "un", 80m),
            new("Instalação de ar-condicionado split até 12.000 BTUs", "un", 450m),
            new("Instalação de ar-condicionado split 18.000 a 24.000 BTUs", "un", 650m),
            new("Limpeza e higienização de split", "un", 180m),
            new("Manutenção preventiva", "un", 150m),
            new("Carga de gás", "un", 350m),
            new("Tubulação de cobre com isolamento", "m", 120m),
        ]),
        ["eletrica"] = ("Elétrica",
        [
            new("Visita técnica / diagnóstico", "un", 80m),
            new("Ponto elétrico novo", "un", 120m),
            new("Instalação de tomada ou interruptor", "un", 60m),
            new("Instalação de chuveiro", "un", 90m),
            new("Instalação de luminária ou lustre", "un", 80m),
            new("Troca de disjuntor", "un", 90m),
            new("Montagem de quadro de distribuição", "un", 600m),
        ]),
        ["hidraulica"] = ("Hidráulica",
        [
            new("Visita técnica / diagnóstico", "un", 80m),
            new("Desentupimento", "un", 200m),
            new("Conserto de vazamento", "un", 150m),
            new("Troca de torneira ou registro", "un", 80m),
            new("Instalação de vaso sanitário", "un", 180m),
            new("Instalação de caixa d'água", "un", 350m),
        ]),
    };

    public static string? Normalize(string? segment) => segment != null && All.ContainsKey(segment) ? segment : null;
}
