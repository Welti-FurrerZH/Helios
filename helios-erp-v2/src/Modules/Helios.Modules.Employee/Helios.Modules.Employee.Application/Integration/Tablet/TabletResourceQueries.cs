using FluentResults;
using FluentValidation;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Domain.AgencyEmployees;
using Helios.Modules.Employee.Domain.AgencyVehicles;
using Helios.Modules.Employee.Domain.Employees;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Domain.Vehicles;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Employee.Application.Integration.Tablet;

// Zulieferungen des Moduls Mitarbeiter an die Schnittstelle zum Tablet «XOR Mobile» (Entwurf XOR 2.5,
// 6.2; Paket X2). Ohne Route, nur über ISender (Adapter im Host unter Integration/Tablet/):
//
//   var people   = await sender.Send(new ListTabletEmployees(), cancellationToken);
//   var vehicles = await sender.Send(new ListTabletVehicles(), cancellationToken);
//   var matches  = await sender.Send(new FindTabletResources(lookup), cancellationToken);
//   var names    = await sender.Send(new ListTabletFunctions(), cancellationToken);
//
// Personalnummern und Namen sind heikel: verlangt wird «tablet.transfer.send» (Benutzer) oder
// «tablet.transfer.run» (Dienste der Schnittstelle). Die Listen sind immer ganz (XR-42), auch die
// nicht aktiven Einträge kommen mit (Kennzeichen «aktiv»; das Original filtert nicht).

/// <summary>Rechte, Arten und Grenzen der Zulieferungen an die Schnittstelle zum Tablet.</summary>
public static class TabletResourceAccess
{
    /// <summary>Recht «Senden» der Schnittstelle (im Modul Tablet mit demselben Text definiert).</summary>
    public const string SendPermission = "tablet.transfer.send";

    /// <summary>Recht der Hintergrunddienste der Schnittstelle.</summary>
    public const string RunPermission = "tablet.transfer.run";

    /// <summary>Art: Mitarbeiter (wie im Auftrag).</summary>
    public const int Employee = 1;

    /// <summary>Art: Fahrzeug.</summary>
    public const int Vehicle = 2;

    /// <summary>Art: Agenturmitarbeiter.</summary>
    public const int AgencyEmployee = 3;

    /// <summary>Art: Agenturfahrzeug.</summary>
    public const int AgencyVehicle = 4;

    /// <summary>Höchstens so viele Schlüssel je Liste einer Suche (Vertrag K-6).</summary>
    public const int MaxKeys = 200;

    /// <summary>Nummer des Partnerfahrzeugs: Vertragsart «Partner» statt «Intern» (Original-Prozedur <c>:31</c>).</summary>
    public const int PartnerVehicleNumber = 99999;

    /// <summary>Vertragsart eines eigenen Fahrzeugs.</summary>
    public const string ContractInternal = "Intern";

    /// <summary>Vertragsart des Partnerfahrzeugs.</summary>
    public const string ContractPartner = "Partner";

    /// <summary>Vertragsart einer Agentur-Ressource.</summary>
    public const string ContractAgency = "Agentur";

    /// <summary>Vertragsart einer Agentur-Ressource mit «Agentur intern».</summary>
    public const string ContractAgencyInternal = "Agentur-intern";

    /// <summary>Angemeldet und eines der beiden Rechte der Schnittstelle.</summary>
    public static Result Ensure(ICurrentUser currentUser)
    {
        ArgumentNullException.ThrowIfNull(currentUser);
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail(new UnauthorizedError());
        }

        return currentUser.HasPermission(SendPermission) || currentUser.HasPermission(RunPermission)
            ? Result.Ok()
            : Result.Fail(ForbiddenError.MissingPermission(SendPermission));
    }

    /// <summary>Vertragsart einer Agentur-Ressource («Agentur» bzw. «Agentur-intern»).</summary>
    public static string AgencyContract(bool isInternal) => isInternal ? ContractAgencyInternal : ContractAgency;

    /// <summary>Vertragsart eines eigenen Fahrzeugs: «Partner» für die Nummer 99999, sonst «Intern».</summary>
    public static string VehicleContract(int vehicleNumber) => vehicleNumber == PartnerVehicleNumber ? ContractPartner : ContractInternal;
}

/// <summary>
/// Mitarbeiter oder Agenturmitarbeiter für die Mitarbeiterliste (<c>USER</c>; Entwurf XOR 2.5;
/// Original <c>usp_EMPL_GetEmployeeAndTempresourceList</c>).
/// </summary>
/// <param name="Id">Der Mitarbeiter bzw. Agenturmitarbeiter.</param>
/// <param name="Kind"><see cref="TabletResourceAccess.Employee"/> oder <see cref="TabletResourceAccess.AgencyEmployee"/>.</param>
/// <param name="Number">Personalnummer bzw. Nummer des Agenturmitarbeiters; 0 ohne (wird nicht übertragen, XF-07).</param>
/// <param name="FirstName">Vorname; beim Agenturmitarbeiter der Name der Agentur.</param>
/// <param name="LastName">Nachname bzw. Name.</param>
/// <param name="DepartmentId">Bereich (Nummer über die Systemverwaltung).</param>
/// <param name="EmployeeType">Art des Mitarbeiters (Nummer im Typ 1012); beim Agenturmitarbeiter leer.</param>
/// <param name="Contract">Beim Agenturmitarbeiter «Agentur» bzw. «Agentur-intern»; beim Mitarbeiter leer (Text des Typs 1012).</param>
/// <param name="IsActive">Aktiv (<c>ENABLED</c>).</param>
public sealed record TabletEmployeeDto(
    Guid Id,
    int Kind,
    int Number,
    string FirstName,
    string LastName,
    Guid? DepartmentId,
    int? EmployeeType,
    string Contract,
    bool IsActive);

/// <summary>
/// Fahrzeug oder Agenturfahrzeug für die Fahrzeugliste (<c>VEHICLE</c>; Entwurf XOR 2.5; Original
/// <c>usp_VEHI_GetVehicleAndTempresourceList</c>).
/// </summary>
/// <param name="Id">Das Fahrzeug bzw. Agenturfahrzeug.</param>
/// <param name="Kind"><see cref="TabletResourceAccess.Vehicle"/> oder <see cref="TabletResourceAccess.AgencyVehicle"/>.</param>
/// <param name="LegacyId">Alter Schlüssel (<c>intVehicleID</c> bzw. <c>intTempResourceID</c>), Grundlage des Schlüssels in XOR (XR-15).</param>
/// <param name="Number">Fahrzeugnummer bzw. Nummer des Agenturfahrzeugs.</param>
/// <param name="Description">Bezeichnung bzw. Name.</param>
/// <param name="LicensePlate">Kontrollschild; beim Agenturfahrzeug leer.</param>
/// <param name="DepartmentId">Bereich.</param>
/// <param name="FunctionId">Fahrzeugtyp (Funktion).</param>
/// <param name="FunctionName">Name des Fahrzeugtyps (Deutsch; <c>VEHICLETYPE_ID</c>); leer ohne.</param>
/// <param name="Contract">«Intern», «Partner», «Agentur» oder «Agentur-intern» (<c>NOTE</c>).</param>
/// <param name="IsActive">Aktiv.</param>
public sealed record TabletVehicleDto(
    Guid Id,
    int Kind,
    int? LegacyId,
    int Number,
    string Description,
    string LicensePlate,
    Guid? DepartmentId,
    Guid? FunctionId,
    string FunctionName,
    string Contract,
    bool IsActive);

/// <summary>Was die Rückdatei über eine Ressource sagt (XR-23): Nummern und alte Schlüssel.</summary>
/// <param name="PersonnelNumbers">Personalnummern von Mitarbeitern.</param>
/// <param name="AgencyEmployeeNumbers">Nummern von Agenturmitarbeitern.</param>
/// <param name="VehicleLegacyIds">Alte Schlüssel von Fahrzeugen (<c>intVehicleID</c>).</param>
/// <param name="AgencyVehicleLegacyIds">Alte Schlüssel von Agenturfahrzeugen (<c>intTempResourceID</c>, ohne 100'000).</param>
public sealed record TabletResourceLookup(
    IReadOnlyList<int> PersonnelNumbers,
    IReadOnlyList<int> AgencyEmployeeNumbers,
    IReadOnlyList<int> VehicleLegacyIds,
    IReadOnlyList<int> AgencyVehicleLegacyIds);

/// <summary>Ein Treffer der Suche: Art, gesuchter Schlüssel und die Ressource.</summary>
/// <param name="Kind">Art der Ressource (1 bis 4).</param>
/// <param name="Key">Der gesuchte Schlüssel (Nummer bzw. alter Schlüssel).</param>
/// <param name="Id">Die Ressource.</param>
/// <param name="IsActive">Aktiv.</param>
public sealed record TabletResourceMatchDto(int Kind, int Key, Guid Id, bool IsActive);

// ---------------------------------------------------------------------------
// Mitarbeiterliste
// ---------------------------------------------------------------------------

/// <summary>
/// Alle nicht gelöschten Mitarbeiter und Agenturmitarbeiter (auch nicht aktive), zuerst die
/// Mitarbeiter nach Name, dann die Agenturmitarbeiter nach Name, wie das Original.
/// </summary>
public sealed record ListTabletEmployees : IQuery<IReadOnlyList<TabletEmployeeDto>>;

public sealed class ListTabletEmployeesHandler(
    IStaffMemberRepository members,
    IAgencyEmployeeRepository agencyEmployees,
    IAgencyRepository agencies,
    ICurrentUser currentUser)
    : IQueryHandler<ListTabletEmployees, IReadOnlyList<TabletEmployeeDto>>
{
    public async Task<Result<IReadOnlyList<TabletEmployeeDto>>> Handle(ListTabletEmployees query, CancellationToken cancellationToken)
    {
        var access = TabletResourceAccess.Ensure(currentUser);
        if (access.IsFailed)
        {
            return access;
        }

        var result = new List<TabletEmployeeDto>();
        result.AddRange((await members.ListAsync(cancellationToken))
            .Where(member => !member.IsDeleted)
            .OrderBy(member => member.LastName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(member => member.FirstName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(member => member.Id.Value)
            .Select(member => new TabletEmployeeDto(
                member.Id.Value,
                TabletResourceAccess.Employee,
                member.PersonnelNumber,
                member.FirstName,
                member.LastName,
                member.DepartmentId,
                member.EmployeeType,
                string.Empty,
                member.IsActive)));

        var agencyNames = (await agencies.ListAsync(cancellationToken)).ToDictionary(agency => agency.Id, agency => agency.Name);
        result.AddRange((await agencyEmployees.ListAsync(cancellationToken))
            .Where(employee => !employee.IsDeleted)
            .OrderBy(employee => employee.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(employee => employee.Id.Value)
            .Select(employee => new TabletEmployeeDto(
                employee.Id.Value,
                TabletResourceAccess.AgencyEmployee,
                employee.EmployeeNumber,
                AgencyNameOf(employee.AgencyName, employee.AgencyId, agencyNames),
                employee.Name,
                employee.DepartmentId,
                null,
                TabletResourceAccess.AgencyContract(employee.IsInternal),
                employee.IsActive)));

        return Result.Ok<IReadOnlyList<TabletEmployeeDto>>(result);
    }

    /// <summary>Der freie Agenturname des Originals, sonst der Name der verknüpften Agentur.</summary>
    internal static string AgencyNameOf(string? freeText, AgencyId? agencyId, IReadOnlyDictionary<AgencyId, string> names) =>
        !string.IsNullOrWhiteSpace(freeText)
            ? freeText.Trim()
            : agencyId is { } id && names.TryGetValue(id, out var name) ? name : string.Empty;
}

// ---------------------------------------------------------------------------
// Fahrzeugliste
// ---------------------------------------------------------------------------

/// <summary>
/// Alle nicht gelöschten Fahrzeuge und Agenturfahrzeuge (auch nicht aktive; im Original ist der
/// Filter auf «aktiv» auskommentiert), zuerst die Fahrzeuge nach Nummer, dann die Agenturfahrzeuge nach
/// Name.
/// </summary>
public sealed record ListTabletVehicles : IQuery<IReadOnlyList<TabletVehicleDto>>;

public sealed class ListTabletVehiclesHandler(
    IVehicleRepository vehicles,
    IAgencyVehicleRepository agencyVehicles,
    IResourceFunctionRepository functions,
    ICurrentUser currentUser)
    : IQueryHandler<ListTabletVehicles, IReadOnlyList<TabletVehicleDto>>
{
    public async Task<Result<IReadOnlyList<TabletVehicleDto>>> Handle(ListTabletVehicles query, CancellationToken cancellationToken)
    {
        var access = TabletResourceAccess.Ensure(currentUser);
        if (access.IsFailed)
        {
            return access;
        }

        var functionNames = (await functions.ListAsync(cancellationToken)).ToDictionary(function => function.Id, function => function.Name);
        var result = new List<TabletVehicleDto>();
        result.AddRange((await vehicles.ListAsync(cancellationToken))
            .Where(vehicle => !vehicle.IsDeleted)
            .OrderBy(vehicle => vehicle.VehicleNumber)
            .ThenBy(vehicle => vehicle.Description, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(vehicle => vehicle.Id.Value)
            .Select(vehicle => new TabletVehicleDto(
                vehicle.Id.Value,
                TabletResourceAccess.Vehicle,
                vehicle.LegacyId,
                vehicle.VehicleNumber,
                vehicle.Description,
                vehicle.LicensePlate,
                vehicle.DepartmentId,
                vehicle.FunctionId?.Value,
                NameOf(vehicle.FunctionId, functionNames),
                TabletResourceAccess.VehicleContract(vehicle.VehicleNumber),
                vehicle.IsActive)));

        result.AddRange((await agencyVehicles.ListAsync(cancellationToken))
            .Where(vehicle => !vehicle.IsDeleted)
            .OrderBy(vehicle => vehicle.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(vehicle => vehicle.Id.Value)
            .Select(vehicle => new TabletVehicleDto(
                vehicle.Id.Value,
                TabletResourceAccess.AgencyVehicle,
                vehicle.LegacyId,
                vehicle.Number,
                vehicle.Name,
                string.Empty,
                vehicle.DepartmentId,
                vehicle.FunctionId?.Value,
                NameOf(vehicle.FunctionId, functionNames),
                TabletResourceAccess.AgencyContract(vehicle.IsInternal),
                vehicle.IsActive)));

        return Result.Ok<IReadOnlyList<TabletVehicleDto>>(result);
    }

    private static string NameOf(ResourceFunctionId? functionId, IReadOnlyDictionary<ResourceFunctionId, string> names) =>
        functionId is { } id && names.TryGetValue(id, out var name) ? name : string.Empty;
}

// ---------------------------------------------------------------------------
// Ressourcen zu Nummern und alten Schlüsseln (Rückweg, XR-17, XR-23)
// ---------------------------------------------------------------------------

/// <summary>
/// Die nicht gelöschten Ressourcen zu Personalnummern, Nummern von Agenturmitarbeitern und alten
/// Schlüsseln von Fahrzeugen und Agenturfahrzeugen (auch nicht aktive; Kennzeichen im Treffer). Eine
/// Nummer kann mehrere Treffer haben; der Aufrufer verlangt genau einen. Nummer 0 trifft nie.
/// </summary>
/// <param name="Lookup">Je Liste höchstens 200 Schlüssel.</param>
public sealed record FindTabletResources(TabletResourceLookup Lookup) : IQuery<IReadOnlyList<TabletResourceMatchDto>>;

public sealed class FindTabletResourcesValidator : AbstractValidator<FindTabletResources>
{
    public FindTabletResourcesValidator()
    {
        RuleFor(query => query.Lookup)
            .Must(lookup => lookup is not null
                && IsList(lookup.PersonnelNumbers)
                && IsList(lookup.AgencyEmployeeNumbers)
                && IsList(lookup.VehicleLegacyIds)
                && IsList(lookup.AgencyVehicleLegacyIds))
            .WithMessage("Es sind höchstens 200 Schlüssel je Liste erlaubt.");
    }

    private static bool IsList(IReadOnlyList<int>? keys) => keys is null || keys.Count <= TabletResourceAccess.MaxKeys;
}

public sealed class FindTabletResourcesHandler(
    IStaffMemberRepository members,
    IAgencyEmployeeRepository agencyEmployees,
    IVehicleRepository vehicles,
    IAgencyVehicleRepository agencyVehicles,
    ICurrentUser currentUser)
    : IQueryHandler<FindTabletResources, IReadOnlyList<TabletResourceMatchDto>>
{
    public async Task<Result<IReadOnlyList<TabletResourceMatchDto>>> Handle(FindTabletResources query, CancellationToken cancellationToken)
    {
        var access = TabletResourceAccess.Ensure(currentUser);
        if (access.IsFailed)
        {
            return access;
        }

        var lookup = query.Lookup;
        var personnel = Keys(lookup.PersonnelNumbers);
        var agencyNumbers = Keys(lookup.AgencyEmployeeNumbers);
        var vehicleKeys = Keys(lookup.VehicleLegacyIds);
        var agencyVehicleKeys = Keys(lookup.AgencyVehicleLegacyIds);

        // Die Listen sind klein (rund 1'600 Personen, 400 Fahrzeuge); gelesen wird nur, was gesucht ist.
        var result = new List<TabletResourceMatchDto>();
        if (personnel.Count > 0)
        {
            result.AddRange((await members.ListAsync(cancellationToken))
                .Where(member => !member.IsDeleted && personnel.Contains(member.PersonnelNumber))
                .OrderBy(member => member.PersonnelNumber)
                .ThenBy(member => member.Id.Value)
                .Select(member => new TabletResourceMatchDto(TabletResourceAccess.Employee, member.PersonnelNumber, member.Id.Value, member.IsActive)));
        }

        if (agencyNumbers.Count > 0)
        {
            result.AddRange((await agencyEmployees.ListAsync(cancellationToken))
                .Where(employee => !employee.IsDeleted && agencyNumbers.Contains(employee.EmployeeNumber))
                .OrderBy(employee => employee.EmployeeNumber)
                .ThenBy(employee => employee.Id.Value)
                .Select(employee => new TabletResourceMatchDto(TabletResourceAccess.AgencyEmployee, employee.EmployeeNumber, employee.Id.Value, employee.IsActive)));
        }

        if (vehicleKeys.Count > 0)
        {
            result.AddRange((await vehicles.ListAsync(cancellationToken))
                .Where(vehicle => !vehicle.IsDeleted && vehicle.LegacyId is { } key && vehicleKeys.Contains(key))
                .OrderBy(vehicle => vehicle.LegacyId)
                .ThenBy(vehicle => vehicle.Id.Value)
                .Select(vehicle => new TabletResourceMatchDto(TabletResourceAccess.Vehicle, vehicle.LegacyId!.Value, vehicle.Id.Value, vehicle.IsActive)));
        }

        if (agencyVehicleKeys.Count > 0)
        {
            result.AddRange((await agencyVehicles.ListAsync(cancellationToken))
                .Where(vehicle => !vehicle.IsDeleted && vehicle.LegacyId is { } key && agencyVehicleKeys.Contains(key))
                .OrderBy(vehicle => vehicle.LegacyId)
                .ThenBy(vehicle => vehicle.Id.Value)
                .Select(vehicle => new TabletResourceMatchDto(TabletResourceAccess.AgencyVehicle, vehicle.LegacyId!.Value, vehicle.Id.Value, vehicle.IsActive)));
        }

        return Result.Ok<IReadOnlyList<TabletResourceMatchDto>>(result);
    }

    private static HashSet<int> Keys(IReadOnlyList<int>? keys) => (keys ?? []).Where(key => key > 0).ToHashSet();
}

// ---------------------------------------------------------------------------
// Funktionen (Namen für Zuteilungen und Bedarf im Auftragstext)
// ---------------------------------------------------------------------------

/// <summary>Eine Funktion bzw. ein Fahrzeugtyp (Maske «Funktion»).</summary>
/// <param name="Id">Die Funktion.</param>
/// <param name="Name">Name (Deutsch).</param>
/// <param name="Kind">Art (1 Funktion, 2 Fähigkeit, 3 Beurteilung, 4 Fahrzeugtyp).</param>
/// <param name="SortOrder">Reihenfolge der Maske «Funktion».</param>
/// <param name="IsActive">Aktiv.</param>
public sealed record TabletFunctionDto(Guid Id, string Name, int Kind, int SortOrder, bool IsActive);

/// <summary>
/// Alle nicht gelöschten Funktionen (auch nicht aktive, damit bestehende Zuteilungen beschriftet
/// bleiben), nach Reihenfolge und Name: Namen der Funktionen in den Positionen der Hindatei und im
/// Bedarf «Mitarbeiter: …» des Auftragstexts (Entwurf XOR 4.5).
/// </summary>
public sealed record ListTabletFunctions : IQuery<IReadOnlyList<TabletFunctionDto>>;

public sealed class ListTabletFunctionsHandler(IResourceFunctionRepository functions, ICurrentUser currentUser)
    : IQueryHandler<ListTabletFunctions, IReadOnlyList<TabletFunctionDto>>
{
    public async Task<Result<IReadOnlyList<TabletFunctionDto>>> Handle(ListTabletFunctions query, CancellationToken cancellationToken)
    {
        var access = TabletResourceAccess.Ensure(currentUser);
        if (access.IsFailed)
        {
            return access;
        }

        IReadOnlyList<TabletFunctionDto> result = (await functions.ListAsync(cancellationToken))
            .Where(function => !function.IsDeleted)
            .OrderBy(function => function.SortOrder)
            .ThenBy(function => function.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(function => function.Id.Value)
            .Select(function => new TabletFunctionDto(function.Id.Value, function.Name, function.Kind, function.SortOrder, function.IsActive))
            .ToList();
        return Result.Ok(result);
    }
}
