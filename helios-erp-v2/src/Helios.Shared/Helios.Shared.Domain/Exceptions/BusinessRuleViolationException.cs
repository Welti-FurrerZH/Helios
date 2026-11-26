namespace Helios.Shared.Domain.Exceptions;

/// <summary>
/// Wird geworfen, wenn eine fachliche Invariante bzw. Geschäftsregel verletzt wird.
/// </summary>
public sealed class BusinessRuleViolationException : DomainException
{
    /// <summary>Fehlercode dieser Ausnahme.</summary>
    public const string ErrorCode = "helios.domain.business_rule_violation";

    /// <summary>Erzeugt die Ausnahme mit Regelbezeichnung und Beschreibung.</summary>
    /// <param name="rule">Bezeichnung der verletzten Regel.</param>
    /// <param name="message">Beschreibung der Verletzung.</param>
    public BusinessRuleViolationException(string rule, string message)
        : base(ErrorCode, message)
    {
        Rule = rule;
    }

    /// <summary>Erzeugt die Ausnahme ohne separate Regelbezeichnung.</summary>
    /// <param name="message">Beschreibung der Verletzung.</param>
    public BusinessRuleViolationException(string message)
        : base(ErrorCode, message)
    {
        Rule = string.Empty;
    }

    /// <summary>Bezeichnung der verletzten Geschäftsregel.</summary>
    public string Rule { get; }
}
