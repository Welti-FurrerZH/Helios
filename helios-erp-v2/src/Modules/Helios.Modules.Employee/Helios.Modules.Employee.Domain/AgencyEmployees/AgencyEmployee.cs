using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyResources;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Employee.Domain.AgencyEmployees;

/// <summary>Angaben eines Agenturmitarbeiters, wie die Maske «Agenturmitarbeiter» sie erfasst.</summary>
/// <param name="AgencyId">Id der Agentur (Maske «Agentur Kontakt»); <c>null</c> ohne.</param>
/// <param name="AgencyName">Freier Text zur Agentur (zweites Feld unter «Agentur»).</param>
/// <param name="Name">Name des Mitarbeiters (Feld «Name»).</param>
/// <param name="Street">Feld «Strasse1».</param>
/// <param name="PostalCode">Feld «PLZ».</param>
/// <param name="City">Feld «Ort».</param>
/// <param name="CountryId">Id eines Landes des Moduls Adresse; <c>null</c> ohne Land.</param>
/// <param name="PhonePrivate">Feld «Telefon P».</param>
/// <param name="PhoneBusiness">Feld «Telefon G».</param>
/// <param name="Remarks">Feld «Bemerkung», reiner Text.</param>
/// <param name="FunctionId">Id einer Funktion der Maske «Funktion» (Feld «Fähigkeit»); <c>null</c> ohne.</param>
/// <param name="LicenseType">Feld «Führerschein»: Nummer eines Werts des Typs 1031; <c>null</c> ohne.</param>
/// <param name="IsActive">Nur aktive Agenturmitarbeiter bietet die Einsatzplanung an.</param>
/// <param name="IsInternal">Feld «Agentur Intern».</param>
/// <param name="DepartmentId">Id des Bereichs der Systemverwaltung, dem der Mitarbeiter zugeordnet ist.</param>
public sealed record AgencyEmployeeDetails(
    Guid? AgencyId,
    string? AgencyName,
    string? Name,
    string? Street,
    string? PostalCode,
    string? City,
    Guid? CountryId,
    string? PhonePrivate,
    string? PhoneBusiness,
    string? Remarks,
    Guid? FunctionId,
    int? LicenseType,
    bool IsActive,
    bool IsInternal,
    Guid? DepartmentId);

/// <summary>
/// Agenturmitarbeiter (Altsystem: <c>tblTempResource</c> mit <c>intResourceType = 1</c>, Maske
/// «Agenturmitarbeiter», Context <c>TmpEmployee</c>): eine temporäre Arbeitskraft einer Agentur.
/// Die Zeiträume, in denen sie zur Verfügung steht (<c>tblTempResourceDetail</c>), sind eigene
/// Zeilen mit eigener Versionsmarke (<see cref="AgencyEmployeePeriod"/>), wie beim Agenturfahrzeug.
/// </summary>
/// <remarks>
/// <para>
/// Das Altsystem führt Agenturmitarbeiter und Agenturfahrzeuge in derselben Tabelle und
/// unterscheidet sie über <c>intResourceType</c> (1 = Mitarbeiter, 2 = Fahrzeug). Hier haben beide
/// eine eigene Tabelle; die Agenturfahrzeuge gehören zur Maske «Agenturfahrzeug». Die Nummern
/// stammen weiterhin aus einer gemeinsamen Folge (<see cref="AgencyResourceNumbers"/>).
/// </para>
/// <para>
/// Wer die Angaben sonst liest: Die Einsatzplanung bietet aktive Agenturmitarbeiter eines Bereichs
/// an den Tagen ihrer Zeiträume an, mit Name, Fähigkeit und Führerschein
/// (<c>usp_ORDE_Scheduling</c>). Die Maske «Agentur Bestellung» stellt je Tag und Agentur die
/// eingeplanten Mitarbeiter mit Mitarbeiter-Nummer und Name zusammen; sie findet die Agentur über
/// <c>AgencyId</c> und verlangt, dass der Bereich des Mitarbeiters der disponierende Bereich
/// des Auftrags ist (<c>usp_ORDE_GetTempResourceForTempGroup</c>,
/// <c>usp_ORDE_GetTempResourceGroupPerDay</c>). Die Nachkalkulation zeigt Name, Agentur,
/// Mitarbeiter-Nummer und «Agentur» bzw. «Agentur-intern» (<c>usp_EMPL_GetEmployeeAndTempresourceList</c>).
/// Die mobile Rückmeldung erkennt den Mitarbeiter an der Mitarbeiter-Nummer
/// (<c>xsp_AuthenticateEmployee</c>, <c>xsp_MOBJ_SetPostOrder</c>).
/// </para>
/// <para>
/// Im Altsystem tragen eingeplante Ressourcen den Schlüssel des Agenturmitarbeiters plus 100000
/// (<c>tblOrderTaskResource.intResourceID - 100000 = intTempResourceID</c>). Die Übernahme der
/// Einsatzplanung löst das über <see cref="LegacyId"/> auf.
/// </para>
/// </remarks>
public sealed class AgencyEmployee : AuditableEntity<AgencyEmployeeId>
{
    public const int NameMaxLength = 200;
    public const int AgencyNameMaxLength = 200;
    public const int StreetMaxLength = 200;
    public const int PostalCodeMaxLength = 20;
    public const int CityMaxLength = 100;
    public const int PhoneMaxLength = 50;
    public const int RemarksMaxLength = 20000;

    /// <summary>
    /// Die Mitarbeiter-Nummern beginnen über diesem Wert. Das Altsystem bildete die Nummer aus
    /// einer 8 und dem sechsstelligen Schlüssel der Zeile (<c>utr_EMPL_InsTempResource</c>), also
    /// 8000000 + Schlüssel. Die Folge teilen sich Agenturmitarbeiter und Agenturfahrzeuge.
    /// </summary>
    public const int NumberBase = AgencyResourceNumbers.Base;

    /// <summary>Typ der Typenverwaltung, aus dem die Maske den Führerschein wählt (Altsystem: <c>@intParentID = 1031</c>).</summary>
    public const int DriverLicenseTypeGroupKey = 1031;

    private AgencyEmployee(AgencyEmployeeId id)
        : base(id)
    {
        AgencyName = string.Empty;
        Name = string.Empty;
        Street = string.Empty;
        PostalCode = string.Empty;
        City = string.Empty;
        PhonePrivate = string.Empty;
        PhoneBusiness = string.Empty;
        Remarks = string.Empty;
    }

    private AgencyEmployee()
    {
        AgencyName = string.Empty;
        Name = string.Empty;
        Street = string.Empty;
        PostalCode = string.Empty;
        City = string.Empty;
        PhonePrivate = string.Empty;
        PhoneBusiness = string.Empty;
        Remarks = string.Empty;
    }

    /// <summary>
    /// Mitarbeiter-Nummer (Feld «Mitarbeiter Nr.», nur lesbar). Sie wird beim Anlegen aus der
    /// gemeinsamen Folge der Agentur-Ressourcen vergeben und ändert sich nie; kein Agenturfahrzeug
    /// trägt dieselbe. 0 gibt es nur bei migrierten Altdaten ohne Nummer.
    /// </summary>
    public int EmployeeNumber { get; private set; }

    /// <summary>Die Agentur, die den Mitarbeiter stellt; <c>null</c> ohne (dann erscheint er in keiner Bestellung).</summary>
    public AgencyId? AgencyId { get; private set; }

    /// <summary>
    /// Freier Text zur Agentur. Im Altsystem stand hier der Name der Agentur, bevor es die Maske
    /// «Agentur Kontakt» gab; ältere Zeilen tragen nur diesen Text.
    /// </summary>
    public string AgencyName { get; private set; }

    /// <summary>Name des Mitarbeiters, einzeilig. Nur bei migrierten Altdaten leer.</summary>
    public string Name { get; private set; }

    public string Street { get; private set; }

    public string PostalCode { get; private set; }

    public string City { get; private set; }

    /// <summary>Id eines Landes des Moduls Adresse; <c>null</c> ohne Land.</summary>
    public Guid? CountryId { get; private set; }

    /// <summary>Feld «Telefon P».</summary>
    public string PhonePrivate { get; private set; }

    /// <summary>Feld «Telefon G».</summary>
    public string PhoneBusiness { get; private set; }

    /// <summary>Feld «Bemerkung»: reiner Text, Zeilenumbrüche als <c>\n</c>.</summary>
    public string Remarks { get; private set; }

    /// <summary>Fähigkeit: eine Funktion der Maske «Funktion»; <c>null</c> ohne.</summary>
    public ResourceFunctionId? FunctionId { get; private set; }

    /// <summary>
    /// Führerschein: Nummer eines Werts des Typs <see cref="DriverLicenseTypeGroupKey"/>;
    /// <c>null</c> ohne. Die Einsatzplanung vergleicht ihn mit dem, was ein Fahrzeug verlangt.
    /// </summary>
    public int? LicenseType { get; private set; }

    /// <summary>Nur aktive Agenturmitarbeiter bietet die Einsatzplanung an.</summary>
    public bool IsActive { get; private set; }

    /// <summary>Feld «Agentur Intern»: Die Nachkalkulation führt den Mitarbeiter als «Agentur-intern» statt «Agentur».</summary>
    public bool IsInternal { get; private set; }

    /// <summary>
    /// Id des Bereichs der Systemverwaltung. Die Einsatzplanung zeigt den Mitarbeiter nur in diesem
    /// Bereich. <c>null</c> gibt es nur bei migrierten Altdaten ohne Bereich.
    /// </summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblTempResource.intTempResourceID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <param name="employeeNumber">Mitarbeiter-Nummer; sie bleibt für immer.</param>
    public static AgencyEmployee Create(
        AgencyEmployeeId id,
        int employeeNumber,
        AgencyEmployeeDetails details,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Agenturmitarbeiters darf nicht leer sein.", nameof(id));
        }

        if (employeeNumber < 0)
        {
            throw new BusinessRuleViolationException(
                "employee.agency_employee.number_invalid", "Die Mitarbeiter-Nummer ist ungültig.");
        }

        var employee = new AgencyEmployee(id) { EmployeeNumber = employeeNumber, LegacyId = legacyId };
        employee.Apply(Normalize(details));
        return employee;
    }

    /// <summary>Ändert alle Angaben ausser der Mitarbeiter-Nummer.</summary>
    public void Change(AgencyEmployeeDetails details)
    {
        // Erst alle Werte prüfen, dann zuweisen: Bei einem Fehler bleibt der Mitarbeiter unverändert.
        Apply(Normalize(details));
    }

    /// <summary>Prüft die Angaben und liefert sie in der gespeicherten Form (wie <see cref="ToDetails"/>).</summary>
    private static AgencyEmployeeDetails Normalize(AgencyEmployeeDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        var agencyName = Limit(
            NormalizeLine(details.AgencyName), AgencyNameMaxLength, "employee.agency_employee.agency_name_too_long", "Der Text zur Agentur");
        var name = Limit(NormalizeLine(details.Name), NameMaxLength, "employee.agency_employee.name_too_long", "Der Name");
        var street = Limit(NormalizeLine(details.Street), StreetMaxLength, "employee.agency_employee.street_too_long", "Die Strasse");
        var postalCode = Limit(
            NormalizeLine(details.PostalCode), PostalCodeMaxLength, "employee.agency_employee.postal_code_too_long", "Die PLZ");
        var city = Limit(NormalizeLine(details.City), CityMaxLength, "employee.agency_employee.city_too_long", "Der Ort");
        var phonePrivate = Limit(
            NormalizeLine(details.PhonePrivate), PhoneMaxLength, "employee.agency_employee.phone_private_too_long", "Die Telefonnummer P");
        var phoneBusiness = Limit(
            NormalizeLine(details.PhoneBusiness), PhoneMaxLength, "employee.agency_employee.phone_business_too_long", "Die Telefonnummer G");
        var remarks = Limit(
            NormalizeText(details.Remarks), RemarksMaxLength, "employee.agency_employee.remarks_too_long", "Die Bemerkung");

        if (details.LicenseType is < 0)
        {
            throw new BusinessRuleViolationException(
                "employee.agency_employee.license_type_invalid", "Der Führerschein ist ungültig.");
        }

        return new AgencyEmployeeDetails(
            NoEmpty(details.AgencyId),
            agencyName,
            name,
            street,
            postalCode,
            city,
            NoEmpty(details.CountryId),
            phonePrivate,
            phoneBusiness,
            remarks,
            NoEmpty(details.FunctionId),

            // 0 heisst im Altsystem «kein Führerschein».
            details.LicenseType is > 0 ? details.LicenseType : null,
            details.IsActive,
            details.IsInternal,
            NoEmpty(details.DepartmentId));
    }

    /// <summary>Weist geprüfte Angaben zu.</summary>
    private void Apply(AgencyEmployeeDetails clean)
    {
        AgencyId = clean.AgencyId is { } agency ? new AgencyId(agency) : null;
        AgencyName = clean.AgencyName!;
        Name = clean.Name!;
        Street = clean.Street!;
        PostalCode = clean.PostalCode!;
        City = clean.City!;
        CountryId = clean.CountryId;
        PhonePrivate = clean.PhonePrivate!;
        PhoneBusiness = clean.PhoneBusiness!;
        Remarks = clean.Remarks!;
        FunctionId = clean.FunctionId is { } function ? new ResourceFunctionId(function) : null;
        LicenseType = clean.LicenseType;
        IsActive = clean.IsActive;
        IsInternal = clean.IsInternal;
        DepartmentId = clean.DepartmentId;
    }

    private static Guid? NoEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    /// <summary>Die Angaben in der Form, in der <see cref="Change(AgencyEmployeeDetails)"/> sie entgegennimmt.</summary>
    public AgencyEmployeeDetails ToDetails() =>
        new(
            AgencyId?.Value,
            AgencyName,
            Name,
            Street,
            PostalCode,
            City,
            CountryId,
            PhonePrivate,
            PhoneBusiness,
            Remarks,
            FunctionId?.Value,
            LicenseType,
            IsActive,
            IsInternal,
            DepartmentId);

    /// <summary>
    /// Bringt einen einzeiligen Text in die gespeicherte Form: ohne Leerraum am Rand, Zeilenumbrüche
    /// und mehrfacher Leerraum werden zu einem Leerzeichen.
    /// </summary>
    public static string NormalizeLine(string? value) =>
        string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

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
