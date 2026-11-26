using Helios.Shared.Domain.Exceptions;

namespace Helios.Shared.Application.Errors;

/// <summary>
/// Eine fachliche Geschäftsregel wurde verletzt (HTTP 422).
/// </summary>
public sealed class BusinessRuleError : Error
{
    /// <summary>Erzeugt den Fehler mit dem Standardcode.</summary>
    /// <param name="message">Beschreibung der Regelverletzung.</param>
    /// <summary>Metadaten-Schlüssel für den Namen der verletzten Regel.</summary>
    public const string RuleMetadataKey = "rule";

    public BusinessRuleError(string message)
        : base(ErrorCodes.BusinessRule.Violated, message)
    {
    }

    /// <summary>Erzeugt den Fehler mit spezifischem Code.</summary>
    /// <param name="code">Spezifischer Fehlercode.</param>
    /// <param name="message">Beschreibung der Regelverletzung.</param>
    public BusinessRuleError(string code, string message)
        : base(code, message)
    {
    }

    /// <summary>Überführt eine Domänen-Ausnahme in einen Anwendungsfehler.</summary>
    /// <param name="exception">Die Domänen-Ausnahme.</param>
    /// <returns>Der Fehler.</returns>
    public static BusinessRuleError FromException(DomainException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var error = new BusinessRuleError(exception.Code, exception.Message);

        // Der Regelname erlaubt es dem Aufrufer, den Fehler einem Feld oder einer Aktion zuzuordnen.
        if (exception is BusinessRuleViolationException { Rule.Length: > 0 } violation)
        {
            error.WithMetadata(RuleMetadataKey, violation.Rule);
        }

        return error;
    }

    /// <summary>Erzeugt einen Fehler für einen unzulässigen Statusübergang.</summary>
    /// <param name="from">Ausgangsstatus.</param>
    /// <param name="to">Zielstatus.</param>
    /// <returns>Der Fehler.</returns>
    public static BusinessRuleError InvalidStateTransition(string from, string to) =>
        new(
            ErrorCodes.BusinessRule.InvalidStateTransition,
            $"Der Übergang von '{from}' nach '{to}' ist nicht zulässig.");
}
