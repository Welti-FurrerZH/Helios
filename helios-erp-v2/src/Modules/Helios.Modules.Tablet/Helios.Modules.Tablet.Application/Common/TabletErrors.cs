using FluentResults;
using Helios.Modules.Tablet.Domain;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Tablet.Application.Common;

/// <summary>Fehler des Moduls mit Regelname im Metadatum <c>rule</c> (<see cref="TabletRules"/>).</summary>
public static class TabletErrors
{
    /// <summary>Verletzte Regel mit Meldung (ohne Inhalte der Dateien).</summary>
    public static BusinessRuleError Rule(string rule, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rule);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        var error = new BusinessRuleError(message);
        error.WithMetadata(BusinessRuleError.RuleMetadataKey, rule);
        return error;
    }

    /// <summary>Überführt die Ablehnung einer reinen Funktion in einen Fehler.</summary>
    public static Result<T> ToResult<T>(TabletResult<T> result) =>
        result.IsSuccess ? Result.Ok(result.Value) : Result.Fail<T>(Rule(result.Rule, result.Error));

    /// <summary>Erfolg, wenn der Benutzer die Berechtigung hat; sonst «verboten».</summary>
    public static Result EnsurePermission(ICurrentUser currentUser, string permission)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        return currentUser.HasPermission(permission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(permission));
    }
}
