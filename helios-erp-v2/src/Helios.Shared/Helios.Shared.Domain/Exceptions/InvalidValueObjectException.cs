namespace Helios.Shared.Domain.Exceptions;

/// <summary>
/// Wird geworfen, wenn ein Value Object mit ungültigen Eingabewerten
/// erzeugt werden soll.
/// </summary>
public sealed class InvalidValueObjectException : DomainException
{
    /// <summary>Fehlercode dieser Ausnahme.</summary>
    public const string ErrorCode = "helios.domain.invalid_value_object";

    /// <summary>Erzeugt die Ausnahme.</summary>
    /// <param name="valueObjectName">Name des betroffenen Value Objects bzw. Parameters.</param>
    /// <param name="message">Beschreibung des Validierungsfehlers.</param>
    public InvalidValueObjectException(string valueObjectName, string message)
        : base(ErrorCode, $"{valueObjectName}: {message}")
    {
        ValueObjectName = valueObjectName;
        Reason = message;
    }

    /// <summary>Name des betroffenen Value Objects bzw. Parameters.</summary>
    public string ValueObjectName { get; }

    /// <summary>Reine Fehlerbeschreibung ohne Präfix.</summary>
    public string Reason { get; }
}
