using Helios.Modules.Employee.Domain.Agencies;

namespace Helios.Modules.Employee.Application.Agencies;

/// <summary>Agentur, wie die Maske «Agentur Kontakt» sie zeigt.</summary>
/// <param name="Name">Name der Agentur (Feld «Agentur»).</param>
/// <param name="ContactName">Ansprechperson oder Namenszusatz (Feld «Name»).</param>
/// <param name="CountryId">Id eines Landes des Moduls Adresse; <c>null</c> ohne Land.</param>
/// <param name="Phone">Feld «Telefon G».</param>
/// <param name="Fax">Feld «Telefax».</param>
/// <param name="Email">Empfänger der Bestellungen; mehrere Adressen mit «; » getrennt, leer ohne.</param>
/// <param name="MailText">Text der Bestell-Mail, reiner Text mit Zeilenumbrüchen <c>\n</c>.</param>
/// <param name="SendTime">Versandzeit als <c>HH:mm</c>; <c>null</c> ohne.</param>
/// <param name="IsActive">Nur aktive Agenturen werden für neue Zuordnungen angeboten.</param>
/// <param name="DepartmentId">Id des Bereichs der Systemverwaltung; <c>null</c> nur bei Altdaten ohne Bereich.</param>
/// <param name="Version">Versionsmarke für die Erkennung gleichzeitiger Änderungen.</param>
public sealed record AgencyDto(
    Guid Id,
    string Name,
    string ContactName,
    string Street,
    string PostalCode,
    string City,
    Guid? CountryId,
    string Phone,
    string Fax,
    string Email,
    string MailText,
    string? SendTime,
    bool IsActive,
    Guid? DepartmentId,
    uint Version);

/// <summary>
/// Eintrag der Auswahlliste «Agentur» für andere Masken (Agenturmitarbeiter, Agenturfahrzeug,
/// Agentur Bestellung, Einsatzplanung).
/// </summary>
/// <param name="DepartmentId">Bereich, dem die Agentur gehört.</param>
/// <param name="IsActive">Nicht aktive Agenturen erscheinen nur, wenn sie verlangt sind.</param>
/// <param name="SendTime">Versandzeit als <c>HH:mm</c>; <c>null</c> ohne.</param>
/// <param name="CanReceiveOrders">Die Agentur hat einen Empfänger für Bestellungen.</param>
/// <param name="LegacyId">Schlüssel im Altsystem, für die Datenübernahme der verweisenden Masken.</param>
public sealed record AgencyOptionDto(
    Guid Id,
    string Name,
    Guid? DepartmentId,
    bool IsActive,
    string? SendTime,
    bool CanReceiveOrders,
    int? LegacyId);

/// <summary>
/// Kontakt einer Agentur für die Maske «Agentur Bestellung»: Anschrift und Erreichbarkeit für das
/// Bestellpapier, Empfänger und Text für die Mail (Altsystem:
/// <c>usp_ORDE_LL_InitTempResourceGroupPerDay</c>, Felder <c>strTGAddressBlock</c>,
/// <c>strTGPhone1</c>, <c>strTGPhone2</c>, <c>strTGEMail</c>).
/// </summary>
/// <param name="AddressLines">
/// Anschrift, eine Zeile je Eintrag, ohne leere Zeilen: Agentur, Name, Strasse, «PLZ Ort».
/// Das Land gehört wie im Altsystem nicht dazu; es steht als Id in <paramref name="CountryId"/>.
/// </param>
/// <param name="Recipients">Empfänger der Bestellung, eine Adresse je Eintrag; leer ohne Empfänger.</param>
public sealed record AgencyContactDto(
    Guid Id,
    string Name,
    string ContactName,
    IReadOnlyList<string> AddressLines,
    Guid? CountryId,
    string Phone,
    string Fax,
    IReadOnlyList<string> Recipients,
    string MailText,
    string? SendTime,
    bool IsActive,
    Guid? DepartmentId);

internal static class AgencyMapping
{
    /// <summary>Format der Versandzeit in der API.</summary>
    public const string SendTimeFormat = "HH\\:mm";

    public static string? ToText(this TimeOnly? time) =>
        time?.ToString(SendTimeFormat, System.Globalization.CultureInfo.InvariantCulture);

    public static AgencyDto ToDto(this Agency agency) =>
        new(
            agency.Id.Value,
            agency.Name,
            agency.ContactName,
            agency.Street,
            agency.PostalCode,
            agency.City,
            agency.CountryId,
            agency.Phone,
            agency.Fax,
            agency.Email,
            agency.MailText,
            agency.SendTime.ToText(),
            agency.IsActive,
            agency.DepartmentId,
            agency.Version);

    public static AgencyOptionDto ToOption(this Agency agency) =>
        new(
            agency.Id.Value,
            agency.Name,
            agency.DepartmentId,
            agency.IsActive,
            agency.SendTime.ToText(),
            agency.CanReceiveOrders,
            agency.LegacyId);

    public static AgencyContactDto ToContact(this Agency agency)
    {
        var postalCodeAndCity = string.Join(' ', new[] { agency.PostalCode, agency.City }.Where(part => part.Length > 0));

        return new AgencyContactDto(
            agency.Id.Value,
            agency.Name,
            agency.ContactName,
            new[] { agency.Name, agency.ContactName, agency.Street, postalCodeAndCity }.Where(line => line.Length > 0).ToList(),
            agency.CountryId,
            agency.Phone,
            agency.Fax,
            agency.Email.Split(Agency.EmailSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            agency.MailText,
            agency.SendTime.ToText(),
            agency.IsActive,
            agency.DepartmentId);
    }

    /// <summary>Reihenfolge der Liste: nach Name, ohne Rücksicht auf Gross- und Kleinschreibung.</summary>
    public static IEnumerable<Agency> InDisplayOrder(this IEnumerable<Agency> agencies) =>
        agencies
            .OrderBy(agency => agency.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(agency => agency.Id.Value);
}
