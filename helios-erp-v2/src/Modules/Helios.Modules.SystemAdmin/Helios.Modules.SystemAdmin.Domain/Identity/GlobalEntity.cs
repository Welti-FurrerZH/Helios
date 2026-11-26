using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Domain.Identity;

/// <summary>
/// Basisklasse für Stammdaten, die über allen Firmen stehen (Firma, Benutzer): auditierbar
/// und mit Soft Delete, aber ohne Mandantenbindung. Die Setter-Methoden sind ausschliesslich
/// für die Infrastruktur (Speicher-Interceptor, Datenübernahme) gedacht.
/// </summary>
public abstract class GlobalEntity<TId> : AggregateRoot<TId>, IAuditable, ISoftDeletable, IAuditStamp, ISoftDeleteStamp
    where TId : notnull
{
    protected GlobalEntity(TId id)
        : base(id)
    {
        CreatedBy = string.Empty;
    }

    /// <summary>Geschützter Konstruktor für EF Core.</summary>
    protected GlobalEntity()
    {
        CreatedBy = string.Empty;
    }

    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; }

    public DateTimeOffset? ModifiedAt { get; private set; }

    public string? ModifiedBy { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>NUR FÜR DIE INFRASTRUKTUR: setzt die Erstellungs-Angaben.</summary>
    public void SetCreated(DateTimeOffset createdAt, string createdBy)
    {
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    /// <summary>NUR FÜR DIE INFRASTRUKTUR: setzt die Änderungs-Angaben.</summary>
    public void SetModified(DateTimeOffset modifiedAt, string modifiedBy)
    {
        ModifiedAt = modifiedAt;
        ModifiedBy = modifiedBy;
    }

    /// <summary>NUR FÜR DIE INFRASTRUKTUR: markiert den Datensatz als logisch gelöscht.</summary>
    public void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }
}

/// <summary>Gemeinsame Prüfungen der Stammdaten dieses Moduls.</summary>
internal static class Text
{
    /// <summary>Entfernt Leerraum am Rand und prüft die Höchstlänge.</summary>
    public static string Limit(string? value, int maxLength, string rule, string what)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length > maxLength)
        {
            throw new BusinessRuleViolationException(rule, $"{what} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return text;
    }

    /// <summary>Wie <see cref="Limit"/>, zusätzlich darf der Wert nicht leer sein.</summary>
    public static string Required(string? value, int maxLength, string rule, string what)
    {
        var text = Limit(value, maxLength, rule, what);
        if (text.Length == 0)
        {
            throw new BusinessRuleViolationException(rule, $"{what} ist erforderlich.");
        }

        return text;
    }
}
