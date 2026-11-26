using Helios.Modules.Address.Domain.Salutations;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Address.Domain.Addresses;

/// <summary>
/// Kontaktperson einer Adresse (Altsystem: eine Zeile in <c>tblAddressContact</c>).
/// </summary>
/// <remarks>
/// <para>
/// Gelöschte Kontaktpersonen bleiben erhalten (Altsystem: <c>dbStatus = 'D'</c>) und werden mit
/// ihrer Adresse geladen: Offerten und Rechnungen verweisen weiterhin auf sie.
/// </para>
/// <para>
/// Der Name ist hier nicht Pflicht, damit Altdaten unverändert übernommen werden können; die
/// Anwendungsfälle verlangen ihn.
/// </para>
/// </remarks>
public sealed class AddressContact : Entity<AddressContactId>, IAuditable, ITenantScoped, IAuditStamp, ITenantStamp
{
    public const int NameMaxLength = 100;
    public const int FirstNameMaxLength = 100;
    public const int TitleMaxLength = 50;
    public const int PhoneMaxLength = 50;
    public const int EmailMaxLength = 255;
    public const int DepartmentMaxLength = 100;
    public const int FunctionMaxLength = 500;

    internal AddressContact(AddressContactId id, int number, AddressContactData data, int? legacyId)
        : base(id)
    {
        Number = number;
        LegacyId = legacyId;
        Change(data);
    }

    private AddressContact()
    {
    }

    /// <summary>«Kontaktnr.»: laufende Nummer innerhalb der Adresse; ändert sich nie.</summary>
    public int Number { get; private set; }

    public SalutationId? SalutationId { get; private set; }

    public string Title { get; private set; } = string.Empty;

    public string Name { get; private set; } = string.Empty;

    public string FirstName { get; private set; } = string.Empty;

    /// <summary>«Telefon».</summary>
    public string Phone { get; private set; } = string.Empty;

    /// <summary>«Mobil».</summary>
    public string Mobile { get; private set; } = string.Empty;

    public string Fax { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    /// <summary>«Abteilung».</summary>
    public string Department { get; private set; } = string.Empty;

    /// <summary>«Funktion».</summary>
    public string Function { get; private set; } = string.Empty;

    /// <summary>Ids der Filterbegriffe der Gruppe «Kategorie».</summary>
    public Guid[] CategoryTermIds { get; private set; } = [];

    public bool IsActive { get; private set; }

    /// <summary>«Hauptperson».</summary>
    public bool IsMainContact { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public string? DeletedBy { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblAddressContact.intAddrDID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Mandant; derselbe wie der Mandant der Adresse.</summary>
    public Guid TenantId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public string CreatedBy { get; private set; } = string.Empty;

    public DateTimeOffset? ModifiedAt { get; private set; }

    public string? ModifiedBy { get; private set; }

    /// <summary>Name und Vorname in einer Zeile, z. B. «Muster Anna».</summary>
    public string DisplayName => FirstName.Length == 0 ? Name : Name.Length == 0 ? FirstName : $"{Name} {FirstName}";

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

    /// <summary>Der Inhalt stimmt mit den Angaben überein; dann braucht es keine Änderung.</summary>
    internal bool Matches(AddressContactData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        return SalutationId == data.SalutationId
            && Title == AddressText.Trim(data.Title)
            && Name == AddressText.Trim(data.Name)
            && FirstName == AddressText.Trim(data.FirstName)
            && Phone == AddressText.Trim(data.Phone)
            && Mobile == AddressText.Trim(data.Mobile)
            && Fax == AddressText.Trim(data.Fax)
            && Email == AddressText.Trim(data.Email)
            && Department == AddressText.Trim(data.Department)
            && Function == AddressText.Trim(data.Function)
            && IsActive == data.IsActive
            && IsMainContact == data.IsMainContact
            && CategoryTermIds.SequenceEqual(AddressText.TermIds(data.CategoryTermIds));
    }

    internal void Change(AddressContactData data)
    {
        ArgumentNullException.ThrowIfNull(data);

        // Zuerst alles prüfen, dann zuweisen: Eine abgelehnte Änderung lässt die Kontaktperson unberührt.
        var title = Limit(data.Title, TitleMaxLength, "title", "Der Titel");
        var name = Limit(data.Name, NameMaxLength, "name", "Der Name");
        var firstName = Limit(data.FirstName, FirstNameMaxLength, "first_name", "Der Vorname");
        var phone = Limit(data.Phone, PhoneMaxLength, "phone", "Die Telefonnummer");
        var mobile = Limit(data.Mobile, PhoneMaxLength, "mobile", "Die Mobilnummer");
        var fax = Limit(data.Fax, PhoneMaxLength, "fax", "Die Faxnummer");
        var email = Limit(data.Email, EmailMaxLength, "email", "Die E-Mail-Adresse");
        var department = Limit(data.Department, DepartmentMaxLength, "department", "Die Abteilung");
        var function = Limit(data.Function, FunctionMaxLength, "function", "Die Funktion");
        var categoryTermIds = AddressText.TermIds(data.CategoryTermIds);

        SalutationId = data.SalutationId;
        Title = title;
        Name = name;
        FirstName = firstName;
        Phone = phone;
        Mobile = mobile;
        Fax = fax;
        Email = email;
        Department = department;
        Function = function;
        CategoryTermIds = categoryTermIds;
        IsActive = data.IsActive;
        IsMainContact = data.IsMainContact;
    }

    internal void MarkDeleted(DateTimeOffset deletedAt, string deletedBy)
    {
        IsDeleted = true;
        DeletedAt = deletedAt;
        DeletedBy = deletedBy;
    }

    private static string Limit(string? value, int maxLength, string field, string what) =>
        AddressText.Limit(value, maxLength, $"address.address.contact_{field}_too_long", $"{what} der Kontaktperson");
}

/// <summary>Prüfung von Texteingaben und Begriffslisten der Adresse.</summary>
internal static class AddressText
{
    public static string Trim(string? value) => (value ?? string.Empty).Trim();

    /// <summary>Entfernt Leerraum am Rand und prüft die Höchstlänge.</summary>
    public static string Limit(string? value, int maxLength, string rule, string what)
    {
        var text = Trim(value);
        if (text.Length > maxLength)
        {
            throw new BusinessRuleViolationException(rule, $"{what} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return text;
    }

    /// <summary>Die Ids ohne Doppel und ohne leere Id, in der gegebenen Reihenfolge.</summary>
    public static Guid[] TermIds(IReadOnlyList<Guid>? ids) =>
        (ids ?? []).Where(id => id != Guid.Empty).Distinct().ToArray();
}
