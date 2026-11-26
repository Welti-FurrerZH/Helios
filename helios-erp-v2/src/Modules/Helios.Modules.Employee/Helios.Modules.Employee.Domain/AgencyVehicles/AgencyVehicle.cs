using Helios.Modules.Employee.Domain.AgencyResources;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using AgencyKey = Helios.Modules.Employee.Domain.Agencies.AgencyId;

namespace Helios.Modules.Employee.Domain.AgencyVehicles;

/// <summary>Typen der Typenverwaltung, aus denen die Maske «Agenturfahrzeug» wählt.</summary>
public static class AgencyVehicleTypeGroups
{
    /// <summary>Führerschein-Kategorien (Altsystem: <c>usp_COMM_GetTypeMaster</c> mit <c>@intParentID = 1031</c>).</summary>
    public const int DriverLicense = 1031;
}

/// <summary>Angaben eines Agenturfahrzeugs, wie die Maske «Agenturfahrzeug» sie erfasst.</summary>
/// <param name="Name">Bezeichnung des Fahrzeugs (Feld «Name»).</param>
/// <param name="AgencyId">Id der Agentur (Maske «Agentur Kontakt»); <c>null</c> ohne.</param>
/// <param name="AgencyName">Freier Agenturname aus der Zeit vor der Maske «Agentur Kontakt».</param>
/// <param name="FunctionId">Fahrzeugtyp: Id einer Funktion der Art «Fahrzeugtyp»; <c>null</c> ohne.</param>
/// <param name="LicenseType">Verlangter Führerschein: Nummer eines Werts des Typs 1031; <c>null</c> ohne.</param>
/// <param name="IsActive">Nur aktive Agenturfahrzeuge bietet die Einsatzplanung an.</param>
/// <param name="IsInternal">Kennzeichen «Agentur intern».</param>
/// <param name="DepartmentId">Id des Bereichs der Systemverwaltung, dem das Fahrzeug gehört.</param>
public sealed record AgencyVehicleDetails(
    string? Name,
    Guid? AgencyId,
    string? AgencyName,
    Guid? FunctionId,
    int? LicenseType,
    bool IsActive,
    bool IsInternal,
    Guid? DepartmentId);

/// <summary>
/// Agenturfahrzeug (Altsystem: <c>tblTempResource</c> mit <c>intResourceType = 2</c>, Maske
/// «Agenturfahrzeug», Context <c>TmpVehicle</c>): ein Fahrzeug, das eine Agentur zeitweise stellt.
/// </summary>
/// <remarks>
/// <para>
/// Das Altsystem führt Agenturmitarbeiter (<c>intResourceType = 1</c>) und Agenturfahrzeuge in
/// derselben Tabelle. Hier sind es zwei Tabellen; die Angaben, die nur Mitarbeiter haben
/// (Anschrift, Telefon, Bemerkungen), gehören nicht zum Fahrzeug.
/// </para>
/// <para>
/// Die Einsatzplanung bietet ein Agenturfahrzeug an einem Tag nur an, wenn es aktiv ist und ein
/// Zeitraum (<see cref="AgencyVehiclePeriod"/>) den Tag deckt (<c>usp_ORDE_Scheduling</c>). Die
/// Maske «Agentur Bestellung» stellt je Tag und Agentur (<see cref="AgencyId"/>) die eingeplanten
/// Fahrzeuge desselben Bereichs zusammen und druckt Nummer und Name
/// (<c>usp_ORDE_GetTempResourceForTempGroup</c>, <c>usp_ORDE_LL_InitTempResourceGroupPerDay</c>).
/// </para>
/// <para>
/// In den Aufträgen des Altsystems steht ein Agenturfahrzeug als
/// <c>tblOrderTaskResource.intResourceID = intTempResourceID + 100000</c> mit
/// <c>intResourceType = 2</c>; die Übernahme der Aufträge findet es über <see cref="LegacyId"/>.
/// </para>
/// </remarks>
public sealed class AgencyVehicle : AuditableEntity<AgencyVehicleId>
{
    public const int NameMaxLength = 200;
    public const int AgencyNameMaxLength = 200;

    /// <summary>
    /// Nummern beginnen über diesem Wert. Das Altsystem bildete die Nummer aus «8» und dem
    /// sechsstellig aufgefüllten Schlüssel (<c>utr_EMPL_InsTempResource</c>). Die Folge teilen
    /// sich Agenturfahrzeuge und Agenturmitarbeiter (<see cref="AgencyResourceNumbers"/>).
    /// </summary>
    public const int NumberBase = AgencyResourceNumbers.Base;

    private AgencyVehicle(AgencyVehicleId id)
        : base(id)
    {
    }

    private AgencyVehicle()
    {
    }

    /// <summary>
    /// Nummer des Agenturfahrzeugs (Altsystem <c>intTempResourceNo</c>). Sie wird beim Anlegen aus
    /// der gemeinsamen Folge der Agentur-Ressourcen vergeben und ändert sich nicht; kein
    /// Agenturmitarbeiter trägt dieselbe.
    /// </summary>
    public int Number { get; private set; }

    /// <summary>Bezeichnung (Feld «Name»), einzeilig. Nur bei migrierten Altdaten leer.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Agentur, die das Fahrzeug stellt; <c>null</c> ohne (dann erscheint es in keiner Bestellung).</summary>
    public AgencyKey? AgencyId { get; private set; }

    /// <summary>
    /// Freier Agenturname (Altsystem <c>strAgencyName</c>). Er stammt aus der Zeit vor der Maske
    /// «Agentur Kontakt» und beschriftet Fahrzeuge ohne <see cref="AgencyId"/>.
    /// </summary>
    public string AgencyName { get; private set; } = string.Empty;

    /// <summary>Fahrzeugtyp: Funktion der Art «Fahrzeugtyp» (Altsystem <c>intFunctionID</c>).</summary>
    public ResourceFunctionId? FunctionId { get; private set; }

    /// <summary>
    /// Verlangter Führerschein: Nummer eines Werts des Typs
    /// <see cref="AgencyVehicleTypeGroups.DriverLicense"/>; <c>null</c> ohne.
    /// </summary>
    public int? LicenseType { get; private set; }

    /// <summary>Nur aktive Agenturfahrzeuge bietet die Einsatzplanung an.</summary>
    public bool IsActive { get; private set; }

    /// <summary>
    /// Kennzeichen «Agentur intern» (Altsystem <c>IsIntern</c>): Die Ressourcenliste zeigt das
    /// Fahrzeug als «Agentur-intern» statt «Agentur» (<c>usp_VEHI_GetVehicleAndTempresourceList</c>).
    /// </summary>
    public bool IsInternal { get; private set; }

    /// <summary>
    /// Id des Bereichs der Systemverwaltung, dem das Fahrzeug gehört. <c>null</c> gibt es nur bei
    /// migrierten Altdaten ohne Bereich.
    /// </summary>
    public Guid? DepartmentId { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblTempResource.intTempResourceID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>
    /// Anzeige in Auswahllisten: Nummer und Name, wie <c>strVehicleName</c> in
    /// <c>usp_VEHI_GetVehicleAndTempresourceList</c>.
    /// </summary>
    public string DisplayName => $"{Number} {Name}".TrimEnd();

    /// <param name="number">Nummer des Fahrzeugs; grösser als 0.</param>
    public static AgencyVehicle Create(AgencyVehicleId id, int number, AgencyVehicleDetails details, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Agenturfahrzeugs darf nicht leer sein.", nameof(id));
        }

        if (number <= 0)
        {
            throw new BusinessRuleViolationException(
                "employee.agency_vehicle.number_invalid", "Die Nummer des Agenturfahrzeugs muss grösser als 0 sein.");
        }

        var vehicle = new AgencyVehicle(id) { Number = number, LegacyId = legacyId };
        vehicle.Change(details);
        return vehicle;
    }

    /// <summary>Ändert alle Angaben des Agenturfahrzeugs. Die Nummer bleibt.</summary>
    public void Change(AgencyVehicleDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        // Erst alle Werte prüfen, dann zuweisen: Bei einem Fehler bleibt das Fahrzeug unverändert.
        var name = Limit(NormalizeLine(details.Name), NameMaxLength, "employee.agency_vehicle.name_too_long", "Der Name");
        var agencyName = Limit(
            NormalizeLine(details.AgencyName),
            AgencyNameMaxLength,
            "employee.agency_vehicle.agency_name_too_long",
            "Der Agenturname");

        if (details.LicenseType is < 0)
        {
            throw new BusinessRuleViolationException(
                "employee.agency_vehicle.license_type_invalid", "Der Führerschein ist ungültig.");
        }

        Name = name;
        AgencyId = details.AgencyId is { } agency && agency != Guid.Empty ? AgencyKey.From(agency) : null;
        AgencyName = agencyName;
        FunctionId = details.FunctionId is { } function && function != Guid.Empty ? ResourceFunctionId.From(function) : null;

        // 0 heisst im Altsystem «kein Führerschein».
        LicenseType = details.LicenseType is > 0 ? details.LicenseType : null;
        IsActive = details.IsActive;
        IsInternal = details.IsInternal;
        DepartmentId = details.DepartmentId is { } department && department != Guid.Empty ? department : null;
    }

    /// <summary>Die Angaben des Fahrzeugs in der Form, in der <see cref="Change"/> sie entgegennimmt.</summary>
    public AgencyVehicleDetails ToDetails() =>
        new(Name, AgencyId?.Value, AgencyName, FunctionId?.Value, LicenseType, IsActive, IsInternal, DepartmentId);

    /// <summary>
    /// Bringt einen einzeiligen Text in die gespeicherte Form: ohne Leerraum am Rand, Zeilenumbrüche
    /// und mehrfacher Leerraum werden zu einem Leerzeichen.
    /// </summary>
    public static string NormalizeLine(string? value) =>
        string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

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
