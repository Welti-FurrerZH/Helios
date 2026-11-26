using FluentResults;

namespace Helios.Shared.Application.Errors;

/// <summary>
/// Basisklasse aller Anwendungsfehler. Implementiert <see cref="IError"/> aus
/// FluentResults und ergänzt einen stabilen, maschinenlesbaren Code.
/// </summary>
public class Error : IError
{
    /// <summary>Metadatenschlüssel für den Fehlercode.</summary>
    public const string CodeMetadataKey = "code";

    private readonly Dictionary<string, object> _metadata = [];

    /// <summary>Erzeugt einen Anwendungsfehler.</summary>
    /// <param name="code">Stabiler Fehlercode aus <see cref="ErrorCodes"/>.</param>
    /// <param name="message">Menschenlesbare Beschreibung.</param>
    public Error(string code, string message)
    {
        Code = code;
        Message = message;
        _metadata[CodeMetadataKey] = code;
    }

    /// <summary>Stabiler, maschinenlesbarer Fehlercode.</summary>
    public string Code { get; }

    /// <inheritdoc />
    public string Message { get; }

    /// <inheritdoc />
    public Dictionary<string, object> Metadata => _metadata;

    /// <inheritdoc />
    public List<IError> Reasons { get; } = [];

    /// <summary>Ergänzt ein Metadatum und gibt den Fehler zur Verkettung zurück.</summary>
    /// <param name="key">Schlüssel.</param>
    /// <param name="value">Wert.</param>
    /// <returns>Der angereicherte Fehler.</returns>
    public Error WithMetadata(string key, object value)
    {
        _metadata[key] = value;
        return this;
    }

    /// <inheritdoc />
    public override string ToString() => $"[{Code}] {Message}";
}
