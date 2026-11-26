using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Address.Domain.FilterTerms;

/// <summary>
/// Filterbegriff einer Gruppe, z. B. «Architekt» in der Gruppe «Branche». Adressen tragen
/// beliebig viele Begriffe; die Adresssuche und Selektionen (z. B. für Versände) filtern danach.
/// </summary>
/// <remarks>
/// <para>
/// Entspricht im Altsystem einer Zeile in <c>tblTextFilter</c>. Die Adresse speichert dort die
/// Ids ihrer Begriffe als Text (<c>tblAddress.strCategory</c>, <c>strLineOfBusiness</c> in der
/// Form <c>;12;34;</c>). Die Id eines Begriffs steht deshalb fest.
/// </para>
/// <para>
/// Gelöschte Begriffe bleiben erhalten (Altsystem: <c>dbStatus = 'D'</c>) und werden mit ihrer
/// Gruppe geladen: Eine Adresse zeigt einen Begriff weiterhin an, auch wenn er nicht mehr zur
/// Auswahl steht (<c>usp_ADDR_GetAddress</c> liest <c>tblTextFilter</c> ohne Rücksicht auf
/// <c>dbStatus</c>).
/// </para>
/// <para>
/// Der Text ist einsprachig: <c>tblTextFilter.strText</c> ist ein einfaches Textfeld ohne
/// Textschlüssel, und kein Dokument druckt die Begriffe in der Sprache eines Empfängers.
/// </para>
/// </remarks>
public sealed class FilterTerm : Entity<FilterTermId>, IAuditable, ITenantScoped, IAuditStamp, ITenantStamp
{
    /// <summary>Höchstlänge des Begriffs. Das Altsystem begrenzte ihn nicht (<c>nvarchar(max)</c>).</summary>
    public const int NameMaxLength = 200;

    internal FilterTerm(FilterTermId id, string? name, int? legacyId)
        : base(id)
    {
        LegacyId = legacyId;
        Name = string.Empty;
        Rename(name);
    }

    private FilterTerm()
    {
        Name = string.Empty;
    }

    /// <summary>Der Begriff, wie er in der Adresse zur Auswahl steht (Feld «Beschreibung»).</summary>
    public string Name { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblTextFilter.intTextFilterID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Versionsmarke der Zeile für die Erkennung gleichzeitiger Änderungen (PostgreSQL <c>xmin</c>).</summary>
    public uint Version { get; private set; }

    /// <summary>Mandant; derselbe wie der Mandant der Gruppe.</summary>
    public Guid TenantId { get; private set; }

    // Jeder Begriff trägt wie im Altsystem eigene Audit-Angaben.
    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public DateTimeOffset? ModifiedAt { get; private set; }

    public string? ModifiedBy { get; private set; }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetCreated(DateTimeOffset createdAt, string createdBy)
    {
        CreatedAt = createdAt;
        CreatedBy = createdBy;
    }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetModified(DateTimeOffset modifiedAt, string modifiedBy)
    {
        ModifiedAt = modifiedAt;
        ModifiedBy = modifiedBy;
    }

    /// <summary>Nur für die Infrastruktur (Speicher-Interceptor, Datenübernahme).</summary>
    public void SetTenant(Guid tenantId)
    {
        TenantId = tenantId;
    }

    internal void Rename(string? name)
    {
        Name = FilterTermText.Required(name, NameMaxLength, FilterTermGroup.TermNameInvalidRule, "Der Filterbegriff");
    }

    internal void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }
}

/// <summary>Prüfung von Texteingaben der Filterbegriffe.</summary>
internal static class FilterTermText
{
    /// <summary>Entfernt Leerraum am Rand, verlangt einen Inhalt und prüft die Höchstlänge.</summary>
    public static string Required(string? value, int maxLength, string rule, string what)
    {
        var text = (value ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            throw new BusinessRuleViolationException(rule, $"{what} ist erforderlich.");
        }

        if (text.Length > maxLength)
        {
            throw new BusinessRuleViolationException(rule, $"{what} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return text;
    }
}
