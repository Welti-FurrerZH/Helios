namespace Helios.Shared.Domain.Primitives;

/// <summary>
/// Kennzeichnet eine Entität mit Audit-Feldern. Die Werte werden vom
/// EF-Core-Interceptor der Infrastruktur-Schicht gesetzt.
/// </summary>
public interface IAuditable
{
    /// <summary>Zeitpunkt der Erstellung.</summary>
    DateTimeOffset CreatedAt { get; }

    /// <summary>Benutzer, der den Datensatz erstellt hat.</summary>
    string CreatedBy { get; }

    /// <summary>Zeitpunkt der letzten Änderung, sofern vorhanden.</summary>
    DateTimeOffset? ModifiedAt { get; }

    /// <summary>Benutzer der letzten Änderung, sofern vorhanden.</summary>
    string? ModifiedBy { get; }
}

/// <summary>
/// Kennzeichnet eine Entität, die logisch gelöscht wird (Soft Delete).
/// Ein globaler Query-Filter blendet gelöschte Datensätze automatisch aus.
/// </summary>
public interface ISoftDeletable
{
    /// <summary>Gibt an, ob der Datensatz logisch gelöscht ist.</summary>
    bool IsDeleted { get; }

    /// <summary>Zeitpunkt der logischen Löschung.</summary>
    DateTimeOffset? DeletedAt { get; }

    /// <summary>Benutzer, der die logische Löschung ausgelöst hat.</summary>
    string? DeletedBy { get; }
}
