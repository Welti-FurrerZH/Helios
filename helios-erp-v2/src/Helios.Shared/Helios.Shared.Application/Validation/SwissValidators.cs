using FluentValidation;
using Helios.Shared.Application.Errors;

namespace Helios.Shared.Application.Validation;

/// <summary>
/// FluentValidation-Erweiterungen für schweizerische Geschäftsformate. Die
/// eigentlichen Prüfalgorithmen liegen in <see cref="SwissFormats"/>.
/// </summary>
public static class SwissValidators
{
    /// <summary>Validiert eine schweizerische Postleitzahl (1000–9999).</summary>
    /// <typeparam name="T">Der zu validierende Typ.</typeparam>
    /// <typeparam name="TProperty">Typ der Eigenschaft.</typeparam>
    /// <param name="ruleBuilder">Der Regel-Builder.</param>
    /// <returns>Der Regel-Builder zur Verkettung.</returns>
    public static IRuleBuilderOptions<T, TProperty> MustBeValidSwissPostalCode<T, TProperty>(
        this IRuleBuilder<T, TProperty> ruleBuilder)
    {
        ArgumentNullException.ThrowIfNull(ruleBuilder);

        return ruleBuilder
            .Must(value => SwissFormats.IsValidSwissPostalCode(value?.ToString()))
            .WithErrorCode(ErrorCodes.Validation.InvalidFormat)
            .WithMessage("'{PropertyName}' ist keine gültige schweizerische Postleitzahl (1000-9999).");
    }

    /// <summary>Validiert eine CH-/LI-IBAN inklusive Mod-97-Prüfsumme.</summary>
    /// <typeparam name="T">Der zu validierende Typ.</typeparam>
    /// <typeparam name="TProperty">Typ der Eigenschaft.</typeparam>
    /// <param name="ruleBuilder">Der Regel-Builder.</param>
    /// <returns>Der Regel-Builder zur Verkettung.</returns>
    public static IRuleBuilderOptions<T, TProperty> MustBeValidIban<T, TProperty>(
        this IRuleBuilder<T, TProperty> ruleBuilder)
    {
        ArgumentNullException.ThrowIfNull(ruleBuilder);

        return ruleBuilder
            .Must(value => SwissFormats.IsValidIban(value?.ToString()))
            .WithErrorCode(ErrorCodes.Validation.InvalidFormat)
            .WithMessage("'{PropertyName}' ist keine gültige schweizerische IBAN.");
    }

    /// <summary>Validiert eine Schweizer UID (<c>CHE-123.456.788</c>) inklusive Prüfziffer.</summary>
    /// <typeparam name="T">Der zu validierende Typ.</typeparam>
    /// <typeparam name="TProperty">Typ der Eigenschaft.</typeparam>
    /// <param name="ruleBuilder">Der Regel-Builder.</param>
    /// <returns>Der Regel-Builder zur Verkettung.</returns>
    public static IRuleBuilderOptions<T, TProperty> MustBeValidUid<T, TProperty>(
        this IRuleBuilder<T, TProperty> ruleBuilder)
    {
        ArgumentNullException.ThrowIfNull(ruleBuilder);

        return ruleBuilder
            .Must(value => SwissFormats.IsValidUid(value?.ToString()))
            .WithErrorCode(ErrorCodes.Validation.InvalidFormat)
            .WithMessage("'{PropertyName}' ist keine gültige Schweizer UID (Format CHE-123.456.789).");
    }

    /// <summary>Validiert eine ESR-/QR-Referenz (27 Stellen, Modulo 10 rekursiv).</summary>
    /// <typeparam name="T">Der zu validierende Typ.</typeparam>
    /// <typeparam name="TProperty">Typ der Eigenschaft.</typeparam>
    /// <param name="ruleBuilder">Der Regel-Builder.</param>
    /// <returns>Der Regel-Builder zur Verkettung.</returns>
    public static IRuleBuilderOptions<T, TProperty> MustBeValidEsrReference<T, TProperty>(
        this IRuleBuilder<T, TProperty> ruleBuilder)
    {
        ArgumentNullException.ThrowIfNull(ruleBuilder);

        return ruleBuilder
            .Must(value => SwissFormats.IsValidEsrReference(value?.ToString()))
            .WithErrorCode(ErrorCodes.Validation.InvalidFormat)
            .WithMessage("'{PropertyName}' ist keine gültige ESR-/QR-Referenz (27 Stellen mit Prüfziffer).");
    }

    /// <summary>Validiert eine AHV-Nummer (<c>756.xxxx.xxxx.xx</c>).</summary>
    /// <typeparam name="T">Der zu validierende Typ.</typeparam>
    /// <typeparam name="TProperty">Typ der Eigenschaft.</typeparam>
    /// <param name="ruleBuilder">Der Regel-Builder.</param>
    /// <returns>Der Regel-Builder zur Verkettung.</returns>
    public static IRuleBuilderOptions<T, TProperty> MustBeValidAhvNumber<T, TProperty>(
        this IRuleBuilder<T, TProperty> ruleBuilder)
    {
        ArgumentNullException.ThrowIfNull(ruleBuilder);

        return ruleBuilder
            .Must(value => SwissFormats.IsValidAhvNumber(value?.ToString()))
            .WithErrorCode(ErrorCodes.Validation.InvalidFormat)
            .WithMessage("'{PropertyName}' ist keine gültige AHV-Nummer (Format 756.xxxx.xxxx.xx).");
    }
}
