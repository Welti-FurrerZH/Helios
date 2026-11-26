using System.Globalization;
using FluentResults;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Application.Printing.Ports;
using Helios.Modules.Disposition.Domain.Rules;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Disposition.Application.Printing;

/// <summary>
/// Liest über die Ports des Fundaments (Entwurf Disposition 8.2), was eine Druckliste zeigt, und
/// setzt die Namen ein: Etappen mit Zuteilungen (<see cref="IDispositionOrderGateway"/>), Kunden,
/// Empfänger, Dossiers und Bereich (<see cref="IDispositionNames"/>), Ressourcen, Funktionen und
/// Ausfälle (<see cref="IDispositionResourceDirectory"/>), Bedarf aus Positionen
/// (<see cref="IDispositionItemFunctions"/>, <see cref="DemandCalculator"/>) und die Bezeichnungen
/// der Typen und Standorte (<see cref="IDispositionPrintLookups"/>). Jede Liste holt nur, was sie
/// zeigt. Prüft keine Rechte und ändert nichts.
/// </summary>
public sealed class DispositionListLoader(
    IDispositionOrderGateway orders,
    IDispositionResourceDirectory resources,
    IDispositionNames names,
    IDispositionItemFunctions itemFunctions,
    IDispositionPrintLookups lookups,
    DispositionOptions options,
    IDateTimeProvider clock)
{
    private static readonly IReadOnlyDictionary<int, string> _noTypes = new Dictionary<int, string>();

    /// <summary>Liest die Daten der Liste.</summary>
    /// <param name="query">Liste, Tag bzw. Zeitraum, Bereich, Mitarbeiter.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    public async Task<Result<DispositionListData>> LoadAsync(BuildDispositionList query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var kind = query.Kind;
        var from = query.Date;
        var to = DispositionLists.UsesDateRange(kind) ? query.DateTo ?? query.Date : query.Date;
        var notes = new List<string>();
        if (!orders.IsAvailable)
        {
            notes.Add("Der Auftrag ist nicht angeschlossen; die Liste zeigt keine Etappen.");
        }

        if (!names.IsAvailable)
        {
            notes.Add("Kunden, Adressen und Dossiers sind nicht angeschlossen; Namen und Dossier-Nr. fehlen.");
        }

        // Etappen des Tages bzw. des Zeitraums und, für den Vorschlag, die Liste ohne Zeit.
        var listed = await orders.ListTasksAsync(from, to, query.DepartmentId, cancellationToken).ConfigureAwait(false);
        if (listed.IsFailed)
        {
            return Result.Fail<DispositionListData>(listed.Errors);
        }

        var tasks = listed.Value.ToList();
        var untimed = new List<DispoTask>();
        if (DispositionLists.UsesUntimedBacklog(kind))
        {
            var limit = Math.Clamp(options.UntimedLimit, 1, DispositionOptions.UntimedLimitMax);
            var backlog = await orders.ListUntimedTasksAsync(from, query.DepartmentId, limit, cancellationToken).ConfigureAwait(false);
            if (backlog.IsFailed)
            {
                return Result.Fail<DispositionListData>(backlog.Errors);
            }

            untimed = backlog.Value.Take(limit).ToList();
            if (backlog.Value.Count > limit)
            {
                notes.Add(string.Create(CultureInfo.InvariantCulture, $"Die Liste ohne Zeit zeigt die ältesten {limit} Etappen; es gibt weitere."));
            }
        }

        var all = tasks.Concat(untimed).GroupBy(task => task.TaskId).Select(group => group.First()).ToList();

        // Dossiers: Nummern und – für den Vorschlag wie in der Tafel (R-01) – der Filter «Dossier aktiv».
        var dossierIds = Ids(all.Select(task => task.DossierId));
        var dossiers = ById(
            dossierIds.Count == 0 ? [] : await names.GetDossiersAsync(dossierIds, cancellationToken).ConfigureAwait(false),
            dossier => dossier.Id);
        if (DispositionLists.UsesAbsences(kind))
        {
            bool IsActive(DispoTask task) => task.DossierId is not { } id || !dossiers.TryGetValue(id, out var dossier) || dossier.IsActive;
            tasks = tasks.Where(IsActive).ToList();
            untimed = untimed.Where(IsActive).ToList();
            all = all.Where(IsActive).ToList();
        }

        // Angaben der Etappe (Adressen, Texte, Positionen) nur für Listen, die sie zeigen.
        var details = new Dictionary<Guid, DispoTaskDetail>();
        if (NeedsDetails(kind) && all.Count > 0)
        {
            var found = await orders.GetTaskDetailsAsync(all.Select(task => task.TaskId).ToList(), cancellationToken).ConfigureAwait(false);
            if (found.IsFailed)
            {
                return Result.Fail<DispositionListData>(found.Errors);
            }

            details = ById(found.Value, detail => detail.TaskId);
        }

        var customerIds = Ids(all.Select(task => task.CustomerId));
        var customers = ById(
            customerIds.Count == 0 ? [] : await names.GetCustomersAsync(customerIds, cancellationToken).ConfigureAwait(false),
            customer => customer.Id);
        var addressIds = Ids(details.Values.Select(detail => detail.OrderAddressId));
        var addresses = ById(
            addressIds.Count == 0 ? [] : await names.GetAddressesAsync(addressIds, cancellationToken).ConfigureAwait(false),
            address => address.Id);
        var sourceDossierIds = Ids(details.Values.Select(detail => detail.SourceDossierId)).Where(id => !dossiers.ContainsKey(id)).ToList();
        if (sourceDossierIds.Count > 0)
        {
            foreach (var dossier in await names.GetDossiersAsync(sourceDossierIds, cancellationToken).ConfigureAwait(false))
            {
                dossiers.TryAdd(dossier.Id, dossier);
            }
        }

        var departments = await names.GetDepartmentsAsync(cancellationToken).ConfigureAwait(false);
        var department = departments.FirstOrDefault(entry => entry.Id == query.DepartmentId);

        // Ressourcen und Funktionen für Listen mit Zuteilungen; Mitarbeiter und Fahrzeuge aller
        // Bereiche, weil auch Ressourcen fremder Bereiche zugeteilt sein können.
        var functions = new Dictionary<Guid, DispoFunction>();
        var staff = new Dictionary<Guid, DispoStaff>();
        var vehicles = new Dictionary<Guid, DispoVehicle>();
        var agencyResources = new Dictionary<(int Kind, Guid Id), DispoAgencyResource>();
        if (NeedsResources(kind) || NeedsDemand(kind))
        {
            functions = ById(await resources.ListFunctionsAsync(cancellationToken).ConfigureAwait(false), function => function.Id);
        }

        if (NeedsResources(kind))
        {
            if (!resources.IsAvailable)
            {
                notes.Add("Mitarbeiter und Fahrzeuge sind nicht angeschlossen; die Namen der Ressourcen fehlen.");
            }

            staff = ById(await resources.ListStaffAsync([], cancellationToken).ConfigureAwait(false), member => member.Id);
            vehicles = ById(await resources.ListVehiclesAsync([], cancellationToken).ConfigureAwait(false), vehicle => vehicle.Id);
            foreach (var resource in await resources.ListAgencyResourcesAsync(query.DepartmentId, from, to, cancellationToken).ConfigureAwait(false))
            {
                agencyResources.TryAdd((resource.ResourceKind, resource.Id), resource);
            }
        }

        // Bedarf aus Dienstleistungs-Positionen (R-08) und die Bezeichnungen der Bewilligungen.
        IReadOnlyList<DemandItemFunctions> demandFunctions = [];
        var licenseNames = _noTypes;
        if (NeedsDemand(kind))
        {
            var itemIds = details.Values.SelectMany(detail => detail.ServicePositions).Select(position => position.ItemId).Distinct().ToList();
            if (itemIds.Count > 0)
            {
                demandFunctions = (await itemFunctions.GetAsync(itemIds, cancellationToken).ConfigureAwait(false))
                    .Select(entry => new DemandItemFunctions(entry.ItemId, entry.EmployeeFunctionId, entry.VehicleFunctionId))
                    .ToList();
            }

            if (all.Any(task => task.Requirements.Any(requirement => requirement.LicenseTypeNumber > 0)))
            {
                licenseNames = await lookups.GetTypeNamesAsync(DispositionPrintTypeGroups.License, cancellationToken).ConfigureAwait(false);
            }
        }

        IReadOnlyDictionary<Guid, string> locations = new Dictionary<Guid, string>();
        if (NeedsDetails(kind) && all.Any(task => task.DispoLocationId is not null))
        {
            locations = await lookups.GetLocationNamesAsync(cancellationToken).ConfigureAwait(false);
        }

        var vehicleFunctionIds = functions.Values.Where(function => function.IsForVehicles).Select(function => function.Id).ToHashSet();

        ListTask Map(DispoTask task)
        {
            details.TryGetValue(task.TaskId, out var detail);
            var customer = task.CustomerId is { } customerId && customers.TryGetValue(customerId, out var foundCustomer) ? foundCustomer : null;
            var recipient = detail?.OrderAddressId is { } addressId && addressId != customer?.AddressId && addresses.TryGetValue(addressId, out var address)
                ? address.Name
                : string.Empty;
            List<ListDemand> demand = NeedsDemand(kind)
                ? DemandCalculator.Build(
                        task.Requirements.Select(requirement => new DemandRequirement(requirement.FunctionId, requirement.LicenseTypeNumber, requirement.Quantity)),
                        (detail?.ServicePositions ?? []).Select(position => new DemandServicePosition(position.ItemId, position.Quantity)),
                        demandFunctions,
                        vehicleFunctionIds)
                    .Select(line => new ListDemand(
                        line.FunctionId is { } functionId && functions.TryGetValue(functionId, out var function) ? function.Name : string.Empty,
                        LicenseName(line.LicenseTypeNumber, licenseNames),
                        line.Quantity))
                    .ToList()
                : [];
            return new ListTask
            {
                TaskId = task.TaskId,
                OrderNumber = task.OrderNumber,
                TaskNumber = task.TaskNumber,
                TaskName = task.Name,
                CustomerName = customer?.Name ?? string.Empty,
                CustomerPriority = customer?.Priority ?? 0,
                RecipientName = recipient,
                DossierNumber = task.DossierId is { } dossierId && dossiers.TryGetValue(dossierId, out var dossier) ? dossier.Number : null,
                CustomerReference = detail?.CustomerReference ?? string.Empty,
                CopiedFrom = CopiedFrom(detail, dossiers),
                Status = task.Status,
                IsLocked = task.IsLocked,
                IsTemporarilyScheduled = task.IsTemporarilyScheduled,
                DateFrom = task.DateFrom,
                DateTo = task.DateTo,
                DepotTimeFrom = task.DepotTimeFrom,
                DepotTimeTo = task.DepotTimeTo,
                CustomerTimeFrom = task.CustomerTimeFrom,
                CustomerTimeTo = task.CustomerTimeTo,
                DateTimeText = detail?.DateTimeText ?? string.Empty,
                LocationName = task.DispoLocationId is { } locationId && locations.TryGetValue(locationId, out var location) ? location : string.Empty,
                DispoRemarks = task.DispoRemarks,
                Volume = detail?.Volume ?? string.Empty,
                HeavyItems = detail?.HeavyItems ?? string.Empty,
                AuxiliaryMaterial = detail?.AuxiliaryMaterial ?? string.Empty,
                Assembly = detail?.Assembly ?? string.Empty,
                Packing = detail?.Packing ?? string.Empty,
                Instructions = detail?.Instructions ?? string.Empty,
                Addresses = (detail?.Addresses ?? [])
                    .OrderBy(entry => entry.SortOrder)
                    .Select(entry => new ListAddress(
                        entry.Kind,
                        entry.Company,
                        string.Join(' ', new[] { entry.FirstName, entry.Name }.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part.Trim())),
                        entry.Street,
                        entry.Zip,
                        entry.City))
                    .ToList(),
                Demand = demand,
                Assignments = task.Assignments.Select(assignment => MapAssignment(assignment, functions, staff, vehicles, agencyResources)).ToList(),
            };
        }

        var data = new DispositionListData
        {
            Kind = kind,
            DepartmentName = department is null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"{department.Number} {department.Name}").Trim(),
            DateFrom = from,
            DateTo = DispositionLists.UsesDateRange(kind) ? to : null,
            PrintedAt = clock.NowInSwitzerland.DateTime,
            Sort = query.Sort,
            Tasks = tasks.Select(Map).ToList(),
            UntimedTasks = untimed.Select(Map).ToList(),
            Staff = kind == DispositionListKind.DefinitiveByEmployee ? StaffToPrint(query.StaffMemberId, tasks, staff) : [],
            OutsideJobs = kind == DispositionListKind.DefinitiveByResourceDay
                ? await OutsideJobsAsync(from, query.DepartmentId, tasks, staff, cancellationToken).ConfigureAwait(false)
                : [],
            Absences = DispositionLists.UsesAbsences(kind)
                ? await AbsencesAsync(from, query.DepartmentId, staff, vehicles, cancellationToken).ConfigureAwait(false)
                : [],
            Notes = notes,
        };
        return Result.Ok(data);
    }

    /// <summary>Listen, die Adressen, Texte, Referenz oder Positionen der Etappe zeigen.</summary>
    internal static bool NeedsDetails(DispositionListKind kind) =>
        kind is DispositionListKind.ProposalAll or DispositionListKind.ProposalTimed or DispositionListKind.ProposalUntimed
            or DispositionListKind.DefinitiveDay or DispositionListKind.OrderList or DispositionListKind.LoadUnload;

    /// <summary>Listen mit Bedarf.</summary>
    internal static bool NeedsDemand(DispositionListKind kind) =>
        NeedsDetails(kind) && kind is not DispositionListKind.LoadUnload;

    /// <summary>Listen mit Zuteilungen, Ausfällen oder Mitarbeitern.</summary>
    internal static bool NeedsResources(DispositionListKind kind) =>
        kind is not (DispositionListKind.OrderList or DispositionListKind.LoadUnload);

    private static ListAssignment MapAssignment(
        DispoAssignment assignment,
        Dictionary<Guid, DispoFunction> functions,
        Dictionary<Guid, DispoStaff> staff,
        Dictionary<Guid, DispoVehicle> vehicles,
        Dictionary<(int Kind, Guid Id), DispoAgencyResource> agencyResources)
    {
        var function = assignment.FunctionId is { } functionId && functions.TryGetValue(functionId, out var found) ? found : null;
        var name = assignment.ResourceKind switch
        {
            DispoResourceKinds.Employee => staff.TryGetValue(assignment.ResourceId, out var member) ? member.DisplayName : string.Empty,
            DispoResourceKinds.Vehicle => vehicles.TryGetValue(assignment.ResourceId, out var vehicle) ? vehicle.DisplayName : string.Empty,
            _ => agencyResources.TryGetValue((assignment.ResourceKind, assignment.ResourceId), out var resource) ? resource.Name : string.Empty,
        };
        return new ListAssignment
        {
            ResourceKind = assignment.ResourceKind,
            ResourceId = assignment.ResourceId,
            ResourceName = name,
            FunctionName = function?.Name ?? string.Empty,
            FunctionSort = function?.SortOrder ?? int.MaxValue,
            DateFrom = assignment.DateFrom,
            DateTo = assignment.DateTo,
            TimeFrom = assignment.DepotTimeFrom ?? assignment.CustomerTimeFrom,
            TimeTo = assignment.DepotTimeTo ?? assignment.CustomerTimeTo,
            IsLeader = assignment.IsLeader,
            IsWish = assignment.IsWish,
            IsScheduled = assignment.IsScheduled,
            Mobile = assignment.Mobile,
        };
    }

    /// <summary>Der gewählte Mitarbeiter oder alle Mitarbeiter mit Zuteilungen im Zeitraum, nach Name.</summary>
    private static List<ListStaffMember> StaffToPrint(Guid? staffMemberId, List<DispoTask> tasks, Dictionary<Guid, DispoStaff> staff)
    {
        if (staffMemberId is { } selected)
        {
            return [new ListStaffMember(selected, staff.TryGetValue(selected, out var member) ? member.DisplayName : "(unbekannter Mitarbeiter)")];
        }

        return tasks.SelectMany(task => task.Assignments)
            .Where(assignment => assignment.ResourceKind == DispoResourceKinds.Employee)
            .Select(assignment => assignment.ResourceId)
            .Distinct()
            .Select(id => new ListStaffMember(id, staff.TryGetValue(id, out var member) ? member.DisplayName : "(unbekannter Mitarbeiter)"))
            .OrderBy(member => member.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Mitarbeiter des Bereichs, die am Tag auf einer Etappe disponiert sind, die nicht zu den
    /// Etappen dieses Bereichs gehört (<c>usp_ORDE_LL_InitOrderTaskResourceList.sql:327-339</c>).
    /// </summary>
    private async Task<IReadOnlyList<ListOutsideJob>> OutsideJobsAsync(
        DateOnly day,
        Guid departmentId,
        List<DispoTask> tasks,
        Dictionary<Guid, DispoStaff> staff,
        CancellationToken cancellationToken)
    {
        var busy = await orders.ListBusyAsync(day, day, cancellationToken).ConfigureAwait(false);
        if (busy.IsFailed)
        {
            return [];
        }

        var own = tasks.Select(task => task.TaskId).ToHashSet();
        return busy.Value
            .Where(entry => entry.ResourceKind == DispoResourceKinds.Employee
                && entry.IsScheduled
                && !own.Contains(entry.OrderTaskId)
                && staff.TryGetValue(entry.ResourceId, out var member)
                && member.DepartmentId == departmentId)
            .Select(entry => new ListOutsideJob(staff[entry.ResourceId].DisplayName, entry.TimeFrom, entry.TimeTo))
            .ToList();
    }

    /// <summary>
    /// Ausfälle der aktiven Mitarbeiter und Fahrzeuge des Bereichs am Tag, mit der Art als Bezeichnung
    /// (Entscheid zu C-053). Der Port liefert die Art nur, wenn der Benutzer sie sehen darf; freie
    /// Bemerkungen liefert er nicht.
    /// </summary>
    private async Task<IReadOnlyList<ListAbsence>> AbsencesAsync(
        DateOnly day,
        Guid departmentId,
        Dictionary<Guid, DispoStaff> staff,
        Dictionary<Guid, DispoVehicle> vehicles,
        CancellationToken cancellationToken)
    {
        var absences = (await resources.ListAbsencesAsync(day, day, cancellationToken).ConfigureAwait(false))
            .Where(absence => absence.Date == day)
            .ToList();
        if (absences.Count == 0)
        {
            return [];
        }

        var staffLeaves = absences.Any(absence => absence.ResourceKind == DispoResourceKinds.Employee && absence.LeaveType is not null)
            ? await lookups.GetTypeNamesAsync(DispositionPrintTypeGroups.StaffLeave, cancellationToken).ConfigureAwait(false)
            : _noTypes;
        var vehicleLeaves = absences.Any(absence => absence.ResourceKind == DispoResourceKinds.Vehicle && absence.LeaveType is not null)
            ? await lookups.GetTypeNamesAsync(DispositionPrintTypeGroups.VehicleLeave, cancellationToken).ConfigureAwait(false)
            : _noTypes;

        var result = new List<ListAbsence>();
        foreach (var absence in absences)
        {
            if (absence.ResourceKind == DispoResourceKinds.Employee)
            {
                if (staff.TryGetValue(absence.ResourceId, out var member) && member.IsActive && member.DepartmentId == departmentId)
                {
                    result.Add(new ListAbsence(false, member.DisplayName, absence.TimeFrom, absence.TimeTo, TypeName(absence.LeaveType, staffLeaves)));
                }
            }
            else if (absence.ResourceKind == DispoResourceKinds.Vehicle
                && vehicles.TryGetValue(absence.ResourceId, out var vehicle)
                && vehicle.IsActive
                && vehicle.DepartmentId == departmentId)
            {
                result.Add(new ListAbsence(true, vehicle.DisplayName, absence.TimeFrom, absence.TimeTo, TypeName(absence.LeaveType, vehicleLeaves)));
            }
        }

        return result;
    }

    private static string TypeName(int? number, IReadOnlyDictionary<int, string> typeNames) =>
        number is { } value && typeNames.TryGetValue(value, out var name) ? name : string.Empty;

    private static string LicenseName(int number, IReadOnlyDictionary<int, string> licenseNames)
    {
        if (number <= 0)
        {
            return string.Empty;
        }

        return licenseNames.TryGetValue(number, out var name) && !string.IsNullOrWhiteSpace(name)
            ? name
            : string.Create(CultureInfo.InvariantCulture, $"Bewilligung {number}");
    }

    /// <summary>«Kopie von»: Dossier-Nr./Auftrags-Nr. des Referenzauftrags (<c>usp_ORDE_LL_SchedulingDone.sql:179-187</c>).</summary>
    private static string CopiedFrom(DispoTaskDetail? detail, Dictionary<Guid, DispoDossier> dossiers)
    {
        if (detail?.SourceOrderNumber is not { } number || number <= 0)
        {
            return string.Empty;
        }

        var order = DispositionListFormat.OrderNumber(number);
        var dossier = detail.SourceDossierId is { } id && dossiers.TryGetValue(id, out var found) ? DispositionListFormat.DossierNumber(found.Number) : string.Empty;
        return dossier.Length > 0 ? $"{dossier}/{order}" : order;
    }

    private static List<Guid> Ids(IEnumerable<Guid?> ids) => ids.OfType<Guid>().Distinct().ToList();

    private static Dictionary<TKey, T> ById<TKey, T>(IEnumerable<T> items, Func<T, TKey> key)
        where TKey : notnull
    {
        var result = new Dictionary<TKey, T>();
        foreach (var item in items)
        {
            result.TryAdd(key(item), item);
        }

        return result;
    }
}
