using FluentResults;
using FluentValidation;
using Helios.Modules.Finance.Domain.Vat;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Finance.Application.Vat;

/// <summary>Gemeinsame Validierungsregeln der MwSt.-Anwendungsfälle.</summary>
public static class VatRules
{
    public const string ValidityMessage = "Das Bis-Datum darf nicht vor dem Von-Datum liegen.";

    public const string PercentageMessage = "Der Steuersatz muss zwischen 0 und 100 Prozent liegen.";

    /// <summary>Steuersatz im zulässigen Bereich (Altsystem: Validator <c>Percent.Default</c>).</summary>
    public static IRuleBuilderOptions<T, decimal> ValidPercentage<T>(this IRuleBuilder<T, decimal> rule) =>
        rule.InclusiveBetween(VatRate.MinimumPercentage, VatRate.MaximumPercentage)
            .WithMessage(PercentageMessage);
}

internal static class VatSupport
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

    public static NotFoundError VatCodeNotFound(Guid id) => new("MwSt.-Code", id);

    public static NotFoundError VatRateNotFound(Guid id) => new("MwSt.-Satz", id);
}
