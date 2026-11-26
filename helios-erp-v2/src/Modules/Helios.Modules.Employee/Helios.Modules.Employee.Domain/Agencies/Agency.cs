using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.Agencies;

/// <summary>Angaben einer Agentur, wie die Maske «Agentur Kontakt» sie erfasst.</summary>
/// <param name="Name">Name der Agentur (Feld «Agentur»).</param>
/// <param name="ContactName">Ansprechperson oder Namenszusatz (Feld «Name»).</param>
/// <param name="Street">Feld «Strasse».</param>
/// <param name="PostalCode">Feld «PLZ».</param>
/// <param name="City">Feld «Ort».</param>
/// <param name="CountryId">Id eines Landes des Moduls Adresse; <c>null</c> ohne Land.</param>
/// <param name="Phone">Feld «Telefon G».</param>
/// <param name="Fax">Feld «Telefax».</param>
/// <param name="Email">Empfänger der Bestellungen; mehrere Adressen durch Strichpunkt oder Komma getrennt.</param>
/// <param name="MailText">Text der Bestell-Mail (Feld «E-Mail Text»), reiner Text.</param>
/// <param name="SendTime">Feld «Versandzeit»; <c>null</c> ohne.</param>
/// <param name="IsActive">Nur aktive Agenturen werden für neue Zuordnungen angeboten.</param>
/// <param name="DepartmentId">Id des Bereichs der Systemverwaltung, dem die Agentur gehört.</param>
public sealed record AgencyDetails(
    string? Name,
    string? ContactName,
    string? Street,
    string? PostalCode,
    string? City,
    Guid? CountryId,
    string? Phone,
    string? Fax,
    string? Email,
    string? MailText,
    TimeOnly? SendTime,
    bool IsActive,
    Guid? DepartmentId);

/// <summary>
/// Agentur (Altsystem: <c>tblTempResourceGroup</c>, Maske «Agentur Kontakt», Context
/// <c>TmpResourceGroup</c>): ein Personal- oder Fahrzeugverleiher mit seiner Anschrift und dem
/// Kontakt, an den Bestellungen gehen.
/// </summary>
/// <remarks>
/// <para>
/// Eine Agentur stellt temporäre Mitarbeiter und Fahrzeuge (<c>tblTempResource</c>, Masken
/// «Agenturmitarbeiter» und «Agenturfahrzeug»); diese verweisen auf die Agentur. Die Maske
/// «Agentur Bestellung» stellt je Tag und Agentur die eingeplanten Ressourcen zusammen und sendet
/// die Bestellung an <see cref="Email"/> (<c>usp_ORDE_GetTempResourceGroupPerDay</c>,
/// <c>usp_ORDE_LL_InitTempResourceGroupPerDay</c>). Das Bestellpapier druckt Name, Ansprechperson,
/// Strasse, PLZ und Ort als Anschrift sowie Telefon, Telefax und E-Mail.
/// </para>
/// <para>
/// Die Agentur gehört einem Bereich: Das Altsystem zeigt und wählt Agenturen immer nur innerhalb
/// des Bereichs des Benutzers (<c>usp_EMPL_GetTempResourceGroup</c>, <c>@intCompDepID</c>).
/// Bereich und Land sind Verweise in andere Module und hier nur als Id geführt.
/// </para>
/// <para>
/// Zugangsdaten eines Mail-Kontos gehören nicht hierher: Die Agentur trägt nur den Empfänger und
/// den Text der Bestellung.
/// </para>
/// </remarks>
public sealed class Agency : AuditableEntity<AgencyId>
{
    public const int NameMaxLength = 200;
    public const int ContactNameMaxLength = 200;
    public const int StreetMaxLength = 200;
    public const int PostalCodeMaxLength = 20;
    public const int CityMaxLength = 100;
    public const int PhoneMaxLength = 50;
    public const int EmailMaxLength = 500;
    public const int MailTextMaxLength = 20000;

    /// <summary>Trennzeichen, mit dem mehrere Empfänger gespeichert werden.</summary>
    public const string EmailSeparator = "; ";

    private static readonly char[] EmailSeparators = [';', ','];

    private Agency(AgencyId id)
        : base(id)
    {
        Name = string.Empty;
        NameKey = string.Empty;
        ContactName = string.Empty;
        Street = string.Empty;
        PostalCode = string.Empty;
        City = string.Empty;
        Phone = string.Empty;
        Fax = string.Empty;
        Email = string.Empty;
        MailText = string.Empty;
    }

    private Agency()
    {
        Name = string.Empty;
        NameKey = string.Empty;
        ContactName = string.Empty;
        Street = string.Empty;
        PostalCode = string.Empty;
        City = string.Empty;
        Phone = string.Empty;
        Fax = string.Empty;
        Email = string.Empty;
        MailText = string.Empty;
    }

    /// <summary>Name der Agentur (Feld «Agentur»), einzeilig. Nur bei migrierten Altdaten leer.</summary>
    public string Name { get; private set; }

    /// <summary>
    /// Name in Grossbuchstaben. Über ihn ist der Name innerhalb eines Bereichs ohne Rücksicht auf
    /// Gross- und Kleinschreibung eindeutig (siehe <see cref="NormalizeNameKey"/>).
    /// </summary>
    public string NameKey { get; private set; }

    /// <summary>Ansprechperson oder Namenszusatz (Feld «Name»); zweite Zeile der Anschrift.</summary>
    public string ContactName { get; private set; }

    public string Street { get; private set; }

    public string PostalCode { get; private set; }

    public string City { get; private set; }

    /// <summary>Id eines Landes des Moduls Adresse; <c>null</c> ohne Land.</summary>
    public Guid? CountryId { get; private set; }

    /// <summary>Feld «Telefon G».</summary>
    public string Phone { get; private set; }

    /// <summary>Feld «Telefax».</summary>
    public string Fax { get; private set; }

    /// <summary>
    /// Empfänger der Bestellungen. Mehrere Adressen sind mit <see cref="EmailSeparator"/> getrennt;
    /// leer, wenn keine erfasst ist (dann kann keine Bestellung gesendet werden).
    /// </summary>
    public string Email { get; private set; }

    /// <summary>Text der Bestell-Mail (Feld «E-Mail Text»): reiner Text, Zeilenumbrüche als <c>\n</c>.</summary>
    public string MailText { get; private set; }

    /// <summary>Uhrzeit, zu der die Bestellung an die Agentur gehen soll (Feld «Versandzeit»), auf die Minute genau.</summary>
    public TimeOnly? SendTime { get; private set; }

    /// <summary>
    /// Nur aktive Agenturen werden für neue Zuordnungen angeboten. Bestehende Zuordnungen von
    /// Agenturmitarbeitern und Agenturfahrzeugen bleiben gültig.
    /// </summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Id des Bereichs der Systemverwaltung, dem die Agentur gehört. <c>null</c> gibt es nur bei
    /// migrierten Altdaten ohne Bereich.
    /// </summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblTempResourceGroup.intTempResourceGroupID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Die Agentur hat einen Empfänger für Bestellungen.</summary>
    public bool CanReceiveOrders => Email.Length > 0;

    public static Agency Create(AgencyId id, AgencyDetails details, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Agentur darf nicht leer sein.", nameof(id));
        }

        var agency = new Agency(id) { LegacyId = legacyId };
        agency.Change(details);
        return agency;
    }

    /// <summary>Ändert alle Angaben der Agentur.</summary>
    public void Change(AgencyDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        // Erst alle Werte prüfen, dann zuweisen: Bei einem Fehler bleibt die Agentur unverändert.
        var name = Limit(NormalizeLine(details.Name), NameMaxLength, "employee.agency.name_too_long", "Der Name der Agentur");
        var contactName = Limit(
            NormalizeLine(details.ContactName), ContactNameMaxLength, "employee.agency.contact_name_too_long", "Der Name");
        var street = Limit(NormalizeLine(details.Street), StreetMaxLength, "employee.agency.street_too_long", "Die Strasse");
        var postalCode = Limit(
            NormalizeLine(details.PostalCode), PostalCodeMaxLength, "employee.agency.postal_code_too_long", "Die PLZ");
        var city = Limit(NormalizeLine(details.City), CityMaxLength, "employee.agency.city_too_long", "Der Ort");
        var phone = Limit(NormalizeLine(details.Phone), PhoneMaxLength, "employee.agency.phone_too_long", "Die Telefonnummer");
        var fax = Limit(NormalizeLine(details.Fax), PhoneMaxLength, "employee.agency.fax_too_long", "Die Telefaxnummer");

        if (!TryNormalizeEmail(details.Email, out var email))
        {
            throw new BusinessRuleViolationException(
                "employee.agency.email_invalid",
                "Die E-Mail-Adresse ist ungültig. Mehrere Adressen werden mit Strichpunkt getrennt.");
        }

        email = Limit(email, EmailMaxLength, "employee.agency.email_too_long", "Die E-Mail-Adresse");
        var mailText = Limit(
            NormalizeText(details.MailText), MailTextMaxLength, "employee.agency.mail_text_too_long", "Der E-Mail-Text");

        Name = name;
        NameKey = NormalizeNameKey(name);
        ContactName = contactName;
        Street = street;
        PostalCode = postalCode;
        City = city;
        CountryId = details.CountryId is { } country && country != Guid.Empty ? country : null;
        Phone = phone;
        Fax = fax;
        Email = email;
        MailText = mailText;

        // Sekunden haben keine Bedeutung: Die Maske wählt die Zeit in Schritten von einer Viertelstunde.
        SendTime = details.SendTime is { } time ? new TimeOnly(time.Hour, time.Minute) : null;
        IsActive = details.IsActive;
        DepartmentId = details.DepartmentId is { } department && department != Guid.Empty ? department : null;
    }

    /// <summary>Die Angaben der Agentur in der Form, in der <see cref="Change"/> sie entgegennimmt.</summary>
    public AgencyDetails ToDetails() =>
        new(Name, ContactName, Street, PostalCode, City, CountryId, Phone, Fax, Email, MailText, SendTime, IsActive, DepartmentId);

    /// <summary>
    /// Bringt einen einzeiligen Text in die gespeicherte Form: ohne Leerraum am Rand, Zeilenumbrüche
    /// und mehrfacher Leerraum werden zu einem Leerzeichen.
    /// </summary>
    public static string NormalizeLine(string? value) =>
        string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Vergleichsschlüssel eines Namens: normalisiert und in Grossbuchstaben.</summary>
    public static string NormalizeNameKey(string? name) => NormalizeLine(name).ToUpperInvariant();

    /// <summary>
    /// Bringt einen mehrzeiligen Text in die gespeicherte Form: Zeilenumbrüche als <c>\n</c>, kein
    /// Leerraum am Zeilenende und keine leeren Zeilen am Anfang und am Ende.
    /// </summary>
    public static string NormalizeText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var lines = value
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .Select(line => line.TrimEnd());

        return string.Join('\n', lines).Trim('\n');
    }

    /// <summary>
    /// Prüft die Empfänger und bringt sie in die gespeicherte Form (getrennt mit
    /// <see cref="EmailSeparator"/>). Ein leerer Text ist gültig und heisst «kein Empfänger».
    /// </summary>
    /// <remarks>
    /// Geprüft wird nur die Form (<c>name@domäne</c>, ohne Leerraum und ohne Namenszusatz in
    /// spitzen Klammern): Das Altsystem prüfte nichts und scheiterte erst beim Senden.
    /// </remarks>
    public static bool TryNormalizeEmail(string? value, out string normalized)
    {
        var addresses = (value ?? string.Empty)
            .Split(EmailSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (!addresses.All(IsEmailAddress))
        {
            normalized = string.Empty;
            return false;
        }

        normalized = string.Join(EmailSeparator, addresses.Distinct(StringComparer.OrdinalIgnoreCase));
        return true;
    }

    private static bool IsEmailAddress(string address)
    {
        var at = address.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0 || at != address.LastIndexOf('@') || at == address.Length - 1)
        {
            return false;
        }

        var domain = address[(at + 1)..];
        if (domain.StartsWith('.') || domain.EndsWith('.') || !domain.Contains('.', StringComparison.Ordinal))
        {
            return false;
        }

        return !address.Any(character =>
            char.IsWhiteSpace(character) || char.IsControl(character) || character is '<' or '>' or '(' or ')' or '"' or ':');
    }

    private static string Limit(string value, int maxLength, string rule, string fieldName)
    {
        if (value.Length > maxLength)
        {
            throw new BusinessRuleViolationException(
                rule,
                $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
        }

        return value;
    }
}
