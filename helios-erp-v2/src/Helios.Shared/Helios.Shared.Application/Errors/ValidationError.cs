namespace Helios.Shared.Application.Errors;

/// <summary>
/// Feldbezogener Validierungsfehler. Wird vom <c>ValidationBehavior</c> aus den
/// FluentValidation-Ergebnissen erzeugt.
/// </summary>
public sealed class ValidationError : Error
{
    /// <summary>Metadatenschlüssel des Eigenschaftsnamens.</summary>
    public const string PropertyNameMetadataKey = "propertyName";

    /// <summary>Metadatenschlüssel des abgelehnten Werts.</summary>
    public const string AttemptedValueMetadataKey = "attemptedValue";

    /// <summary>Erzeugt einen Validierungsfehler.</summary>
    /// <param name="propertyName">Name der betroffenen Eigenschaft.</param>
    /// <param name="message">Beschreibung des Fehlers.</param>
    /// <param name="attemptedValue">Der abgelehnte Wert.</param>
    /// <param name="code">Optionaler spezifischer Fehlercode.</param>
    public ValidationError(
        string propertyName,
        string message,
        object? attemptedValue = null,
        string? code = null)
        : base(code ?? ErrorCodes.Validation.Failed, message)
    {
        PropertyName = propertyName;
        AttemptedValue = attemptedValue;

        WithMetadata(PropertyNameMetadataKey, propertyName);

        if (attemptedValue is not null)
        {
            WithMetadata(AttemptedValueMetadataKey, attemptedValue);
        }
    }

    /// <summary>Name der betroffenen Eigenschaft.</summary>
    public string PropertyName { get; }

    /// <summary>Der abgelehnte Wert, sofern verfügbar.</summary>
    public object? AttemptedValue { get; }

    /// <inheritdoc />
    public override string ToString() => $"[{Code}] {PropertyName}: {Message}";
}
