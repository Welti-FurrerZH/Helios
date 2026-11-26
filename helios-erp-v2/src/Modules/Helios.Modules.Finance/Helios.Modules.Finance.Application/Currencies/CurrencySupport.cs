using FluentResults;
using FluentValidation;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Application.Currencies;

/// <summary>Gemeinsame Validierungsregeln der Währungs-Anwendungsfälle.</summary>
public static class CurrencyRules
{
    public const string ValidityMessage = "Das Bis-Datum darf nicht vor dem Von-Datum liegen.";

    /// <summary>Kurs im zulässigen Bereich (Altsystem: Validator <c>Currency.Rate</c>).</summary>
    public static IRuleBuilderOptions<T, decimal> ValidRate<T>(this IRuleBuilder<T, decimal> rule) =>
        rule.InclusiveBetween(ExchangeRate.MinimumRate, ExchangeRate.MaximumRate)
            .WithMessage($"Der Kurs muss zwischen {ExchangeRate.MinimumRate} und {ExchangeRate.MaximumRate} liegen.");
}

internal static class CurrencySupport
{
    /// <summary>Name für Audit-Einträge, wenn kein Benutzer angemeldet ist (z. B. Hintergrundjob).</summary>
    public const string SystemUser = "system";

    public static Result EnsurePermission(ICurrentUser currentUser, string permission) =>
        currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));

    public static string ActorName(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserName) ? SystemUser : currentUser.UserName;

    public static ConflictError ChangedByAnotherUser(string what) =>
        new($"{what} wurde inzwischen von jemand anderem geändert. Bitte neu laden und die Änderung wiederholen.");

    public static NotFoundError CurrencyNotFound(Guid id) => new("Währung", id);

    /// <summary>
    /// Bezeichnung einer Kursperiode: die Eingabe, sonst der ISO-Code der Währung,
    /// sonst deren Bezeichnung (im Altsystem tippten die Anwender hier den Code ein).
    /// </summary>
    public static string LabelOrDefault(string? label, CurrencyDefinition currency)
    {
        if (!string.IsNullOrWhiteSpace(label))
        {
            return label;
        }

        return currency.IsoCode.Length > 0 ? currency.IsoCode : currency.Name;
    }

    /// <summary>
    /// Es gibt je Mandant genau eine Hauswährung (Entscheid C-005): Erhält <paramref name="newBase"/>
    /// das Kennzeichen, gibt die bisherige Hauswährung es ab. Beide Änderungen werden im selben
    /// Speichervorgang und damit in derselben Transaktion geschrieben.
    /// </summary>
    /// <remarks>
    /// Die Datenbank sichert die Regel mit der Sperre <c>ex_currencies_one_base_currency</c>
    /// (höchstens eine nicht gelöschte Zeile mit Kennzeichen je Mandant). Sie wird erst am Ende
    /// der Transaktion geprüft, weil die Reihenfolge, in der die beiden Zeilen geschrieben
    /// werden, nicht feststeht.
    /// </remarks>
    public static async Task ReleaseOtherBaseCurrenciesAsync(
        ICurrencyDefinitionRepository repository,
        CurrencyDefinition newBase,
        CancellationToken cancellationToken)
    {
        if (!newBase.IsBaseCurrency)
        {
            return;
        }

        var currencies = await repository.ListAsync(cancellationToken);
        foreach (var other in currencies.Where(currency => currency.IsBaseCurrency && currency.Id != newBase.Id))
        {
            other.ReleaseBaseCurrency();
            repository.Update(other);
        }
    }

    /// <summary>
    /// Verhindert zwei aktive Währungen mit demselben ISO-Code. Das Altsystem prüfte das
    /// nicht; ein doppelter Code macht aber jede Zuordnung über den Code mehrdeutig.
    /// </summary>
    public static async Task<ConflictError?> FindIsoCodeConflictAsync(
        ICurrencyDefinitionRepository repository,
        string? isoCode,
        CurrencyDefinitionId? except,
        CancellationToken cancellationToken)
    {
        var normalized = (isoCode ?? string.Empty).Trim().ToUpperInvariant();
        if (normalized.Length == 0)
        {
            return null;
        }

        var currencies = await repository.ListAsync(cancellationToken);
        var exists = currencies.Any(currency =>
            currency.IsoCode == normalized && (except is null || currency.Id != except.Value));

        return exists ? ConflictError.AlreadyExists("Währung mit ISO-Code", normalized) : null;
    }
}
