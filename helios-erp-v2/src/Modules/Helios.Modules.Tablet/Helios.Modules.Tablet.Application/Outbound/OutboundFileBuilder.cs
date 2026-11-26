using System.Globalization;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Keys;
using Helios.Modules.Tablet.Domain.Notes;
using Helios.Modules.Tablet.Domain.Returns;

namespace Helios.Modules.Tablet.Application.Outbound;

/// <summary>Eine Sache, deren Schlüssel aufgelöst werden muss (XR-15).</summary>
/// <param name="EntityId">Die Sache im anderen Modul.</param>
/// <param name="LegacyId">Alter Schlüssel; leer bei neuen.</param>
public readonly record struct OutboundKeyRequest(Guid EntityId, int? LegacyId);

/// <summary>Die Schlüssel, die eine Auftragsdatei braucht, je Art.</summary>
public sealed record OrderKeyRequests(
    IReadOnlyList<OutboundKeyRequest> Assignments,
    IReadOnlyList<OutboundKeyRequest> Vehicles,
    IReadOnlyList<OutboundKeyRequest> AgencyVehicles,
    IReadOnlyList<OutboundKeyRequest> Items);

/// <summary>Aufgelöste Schlüssel einer Auftragsdatei (Sache → Schlüssel in der Datei).</summary>
public sealed record OrderFileKeys(
    IReadOnlyDictionary<Guid, int> Assignments,
    IReadOnlyDictionary<Guid, int> Vehicles,
    IReadOnlyDictionary<Guid, int> AgencyVehicles,
    IReadOnlyDictionary<Guid, int> Items);

/// <summary>Inhalt einer Mitarbeiterliste.</summary>
/// <param name="Users">Die Einträge, nach Nummer.</param>
/// <param name="Numbers">Die geschriebenen Nummern (<c>tablet.known_employee_numbers</c>, XR-06).</param>
/// <param name="WithoutNumber">Personen ohne Nummer, nicht geschrieben (XF-07).</param>
/// <param name="Duplicates">Doppelte Nummern, nur die erste geschrieben.</param>
public sealed record UserListContent(IReadOnlyList<TabletUser> Users, IReadOnlyList<int> Numbers, int WithoutNumber, int Duplicates);

/// <summary>Inhalt einer Fahrzeugliste.</summary>
/// <param name="Vehicles">Die Einträge, Fahrzeuge vor Agenturfahrzeugen, nach Schlüssel.</param>
/// <param name="WithoutType">Fahrzeuge ohne Funktion; XOR übergeht sie (<c>XM:1412-1417</c>), geschrieben werden sie trotzdem.</param>
public sealed record VehicleListContent(IReadOnlyList<TabletVehicle> Vehicles, int WithoutType);

/// <summary>Inhalt einer Artikelliste.</summary>
/// <param name="Items">Die Einträge, nach Schlüssel.</param>
/// <param name="Duplicates">Doppelte Schlüssel, nur der erste geschrieben.</param>
public sealed record ItemListContent(IReadOnlyList<TabletItem> Items, int Duplicates);

/// <summary>
/// Feste Belegungen des Ausgangs, die nicht in den Feldtabellen von X1 stehen (XR-13): eine Zeile je
/// Wert, damit der Vergleich V1 sie berichtigen kann, ohne den Schreiber zu ändern. Annahmen sind als
/// solche bezeichnet (Erhebung: nur Wertform und Länge, keine Werte).
/// </summary>
public static class OutboundMapping
{
    /// <summary><c>UNIT</c> der Personen (Erhebung: Text bis 5; XOR macht aus «Stunden» «Std»). Annahme.</summary>
    public const string PersonUnit = "Std";

    /// <summary><c>UNIT</c> der Fahrzeuge (XOR liest sie nur beim Anlegen des Artikels <c>V.…</c>). Annahme.</summary>
    public const string VehicleUnit = "Std";

    /// <summary><c>QUANTITY</c> der Fahrzeuge (2018: 1).</summary>
    public const decimal VehicleQuantity = 1m;

    /// <summary>
    /// Vorsatz von <c>ITEM_ID</c> der Fahrzeuge vor dem Schlüssel der Zuteilung. Erhebung: Text bis 20
    /// Zeichen (nicht rein numerisch); der Rückweg liest nur die Ziffern nach dem Bindestrich (XR-19).
    /// Die genaue Form klärt V1. Annahme; ohne Punkt, weil XOR Kennungen am Punkt trennt.
    /// </summary>
    public const string VehicleItemIdPrefix = "V-";

    /// <summary>Land der Ladeadresse, wenn die Adresse keines nennt (2018 fest «CH»).</summary>
    public const string DefaultCountry = "CH";

    /// <summary>Art «Laden» einer Adresse der Etappe.</summary>
    public const int LoadAddressKind = 1;

    /// <summary><c>ITEM_ID</c> eines Fahrzeugs.</summary>
    public static string VehicleItemId(int assignmentKey) => VehicleItemIdPrefix + TabletText.Integer(assignmentKey);

    /// <summary>
    /// <c>QUANTITY</c> einer Person: ganze Stunden zwischen Depot-Zeit von und bis wie
    /// <c>DATEDIFF(HH, …)</c> in <c>usp_ORDE_LL_InitOrderTaskAll</c> (Erhebung: ganze Zahlen); über
    /// Mitternacht plus 24; ohne Zeiten 0. XOR liest den Wert nicht (Soll-Stunden aus <c>FREE1</c>/<c>FREE2</c>).
    /// </summary>
    public static decimal PlannedHours(TimeOnly? from, TimeOnly? to)
    {
        if (from is not { } start || to is not { } end)
        {
            return 0m;
        }

        var hours = end.Hour - start.Hour;
        if (end < start)
        {
            hours += 24;
        }

        return hours;
    }

    /// <summary><c>DESCRIPTION1</c> eines Fahrzeugs: Fahrzeugnummer, beim Partnerfahrzeug (99999) die Bezeichnung, bei Agenturen der Name.</summary>
    public static string VehicleDescription(TabletTaskAssignmentSource assignment)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        if (assignment.ResourceKind == TabletResourceKinds.AgencyVehicle)
        {
            return assignment.ResourceName ?? string.Empty;
        }

        return assignment.ResourceNumber == VehicleFileMapping.PartnerVehicleNumber
            ? assignment.VehicleDescription ?? string.Empty
            : TabletText.Integer(assignment.ResourceNumber);
    }

    /// <summary><c>DESCRIPTION1</c> einer Person: Funktion, Leerzeichen, «Name, Vorname» (bzw. Name des Agenturmitarbeiters).</summary>
    public static string PersonDescription(TabletTaskAssignmentSource assignment)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        return string.Join(' ', new[] { assignment.FunctionName, assignment.ResourceName }.Where(part => !string.IsNullOrWhiteSpace(part)).Select(part => part.Trim()));
    }
}

/// <summary>
/// Bildet die fertigen Datensätze der Hindateien aus den Daten der Ports (Entwurf 2.4, 2.5, 4.4):
/// rein, ohne Datenbank und ohne Ordner. Die Schlüssel löst der Aufrufer vorher auf
/// (<see cref="KeyRequests"/>), die Bytes schreibt <see cref="ImportXmlWriter"/>.
/// </summary>
public static class OutboundFileBuilder
{
    /// <summary>Die Schlüssel, die <see cref="BuildOrderFile"/> für die Etappe braucht.</summary>
    public static OrderKeyRequests KeyRequests(TabletTaskSource task)
    {
        ArgumentNullException.ThrowIfNull(task);
        var vehicles = OutboundSelection.Vehicles(task);
        var persons = OutboundSelection.Persons(task);
        return new OrderKeyRequests(
            vehicles.Concat(persons).Select(assignment => new OutboundKeyRequest(assignment.AssignmentId, assignment.LegacyId)).Distinct().ToList(),
            vehicles.Where(assignment => assignment.ResourceKind == TabletResourceKinds.Vehicle)
                .Select(assignment => new OutboundKeyRequest(assignment.ResourceId, assignment.ResourceLegacyId)).Distinct().ToList(),
            vehicles.Where(assignment => assignment.ResourceKind == TabletResourceKinds.AgencyVehicle)
                .Select(assignment => new OutboundKeyRequest(assignment.ResourceId, assignment.ResourceLegacyId)).Distinct().ToList(),
            OutboundSelection.Items(task).Select(position => new OutboundKeyRequest(position.ItemId, position.ItemLegacyId)).Distinct().ToList());
    }

    /// <summary>
    /// Die Auftragsdatei einer Etappe (eine Datei je Etappe, XR-07): <c>ORDER</c> nach 2.4, keine
    /// <c>ORDER_SUPPLEMENT</c> (XR-09: ohne Dokumentablage keine Adresse), Positionen Fahrzeuge,
    /// Personen, Material mit <c>POS_ID</c> ab 1.
    /// </summary>
    /// <exception cref="InvalidOperationException">Die Etappe hat keinen Teamleiter (vorher <see cref="OutboundSelection.Check"/>).</exception>
    public static TabletOrderFile BuildOrderFile(TabletTaskSource task, OrderFileKeys keys)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(keys);

        var orderId = ExternalOrderId.Format(task.OrderNumber, task.TaskNumber);
        var leader = OutboundSelection.FindLeader(task)
            ?? throw new InvalidOperationException("Die Etappe hat keinen Teamleiter mit Personalnummer.");
        var customer = task.Customer ?? TabletCustomerSource.None;
        var principal = OrderFileMapping.PrincipalName1(customer.Name, customer.FirstName, customer.CustomerNumber, task.IsOpportunitySlip);
        var addresses = (task.Addresses ?? []).OrderBy(address => address.SortOrder).ToList();
        var load = addresses.FirstOrDefault(address => address.Kind == OutboundMapping.LoadAddressKind);
        var items = OutboundSelection.Items(task);

        var notes = OrderNotesComposer.Compose(new TabletOrderNotesInput(
            Text(task.DossierNumber),
            orderId,
            Text(task.VehicleDemand),
            Text(task.StaffDemand),
            Person(task.CaseWorker),
            Person(task.Advisor),
            principal,
            Person(task.Contact),
            Text(task.Reference),
            Text(task.Volume),
            task.DateFrom,
            task.DepotTimeFrom,
            task.DepotTimeTo,
            task.CustomerTimeFrom,
            task.BreakHours,
            addresses.Select(address => new TabletNotesAddress(
                address.Kind,
                Text(address.Zip),
                Text(address.City),
                Text(address.Street),
                Text(address.AddressLine2),
                Text(address.Name),
                Text(address.FirstName),
                Text(address.Company),
                Text(address.Floor),
                Text(address.Distance),
                Text(address.Remarks),
                Text(address.Phone))).ToList(),
            Text(task.AuxiliaryMaterial),
            Text(task.Instructions),
            Text(task.HeavyItems),
            Text(task.Assembly),
            Text(task.Packing),
            items.Select(position => new TabletNotesItem(Text(position.Text), position.Quantity)).ToList()));

        var order = new TabletOrder(
            orderId,
            task.DateFrom,
            principal,
            OrderFileMapping.PrincipalName2(Text(task.DossierNumber), task.CustomerTimeFrom),
            load is null
                ? null
                : new TabletPrincipalAddress(Text(load.Street), Text(load.Zip), Text(load.City), string.IsNullOrWhiteSpace(load.CountryCode) ? OutboundMapping.DefaultCountry : load.CountryCode.Trim()),
            TabletText.Integer(leader.ResourceNumber),
            notes,
            task.DepartmentNumber is { } department ? TabletText.Integer(department) : string.Empty,
            Text((task.CaseWorker ?? TabletPersonSource.None).Name),
            Text(task.ContactMail),
            Text(task.DispoRemarks));

        var positions = new List<TabletPosition>();
        var posId = 1;
        foreach (var vehicle in OutboundSelection.Vehicles(task))
        {
            var isAgency = vehicle.ResourceKind == TabletResourceKinds.AgencyVehicle;
            var vehicleKey = Key(isAgency ? keys.AgencyVehicles : keys.Vehicles, vehicle.ResourceId);
            positions.Add(new TabletPosition(
                orderId,
                posId++,
                TabletPositionTypes.Vehicle,
                OutboundMapping.VehicleItemId(Key(keys.Assignments, vehicle.AssignmentId)),
                OutboundMapping.VehicleDescription(vehicle),
                TabletText.Integer(ExternalKeyRules.OrderVehicleKey(isAgency, vehicleKey)),
                OutboundMapping.VehicleUnit,
                OutboundMapping.VehicleQuantity,
                isAgency ? string.Empty : Text(vehicle.VehicleDescription),
                Text(vehicle.VehiclePlate),
                VehicleFileMapping.ContractKind(isAgency, vehicle.IsInternalAgency, vehicle.ResourceNumber)));
        }

        foreach (var person in OutboundSelection.Persons(task))
        {
            positions.Add(new TabletPosition(
                orderId,
                posId++,
                TabletPositionTypes.Person,
                TabletText.Integer(Key(keys.Assignments, person.AssignmentId)),
                OutboundMapping.PersonDescription(person),
                person.ResourceNumber > 0 ? TabletText.Integer(person.ResourceNumber) : string.Empty,
                OutboundMapping.PersonUnit,
                OutboundMapping.PlannedHours(person.DepotTimeFrom, person.DepotTimeTo),
                TabletText.Time(person.DepotTimeFrom),
                TabletText.Time(person.DepotTimeTo),
                string.Empty));
        }

        foreach (var item in items)
        {
            positions.Add(new TabletPosition(
                orderId,
                posId++,
                TabletPositionTypes.Item,
                TabletText.Integer(Key(keys.Items, item.ItemId)),
                Text(item.Text),
                string.Empty,
                Text(item.Unit),
                item.Quantity,
                string.Empty,
                string.Empty,
                string.Empty));
        }

        return new TabletOrderFile(order, [], positions);
    }

    /// <summary>
    /// Mitarbeiterliste (2.5): je Nummer ein <c>USER</c>; Personen ohne Nummer werden nicht geschrieben
    /// (XF-07), doppelte Nummern nur einmal. Agenturmitarbeiter mit «Agentur» bzw. «Agentur-intern».
    /// </summary>
    public static UserListContent BuildUsers(IReadOnlyList<TabletEmployeeSource> employees)
    {
        ArgumentNullException.ThrowIfNull(employees);
        var users = new List<TabletUser>();
        var numbers = new List<int>();
        var seen = new HashSet<int>();
        var withoutNumber = 0;
        var duplicates = 0;
        foreach (var employee in employees.OrderBy(employee => employee.Number).ThenBy(employee => employee.ResourceKind))
        {
            if (employee.Number <= 0)
            {
                withoutNumber++;
                continue;
            }

            if (!seen.Add(employee.Number))
            {
                duplicates++;
                continue;
            }

            var isAgency = employee.ResourceKind == TabletResourceKinds.AgencyEmployee;
            users.Add(new TabletUser(
                TabletText.Integer(employee.Number),
                Text(employee.FirstName),
                Text(employee.LastName),
                employee.DepartmentNumber is { } department ? TabletText.Integer(department) : string.Empty,
                UserFileMapping.CommissionBase(isAgency, employee.IsInternalAgency, Text(employee.EmployeeTypeText)),
                employee.IsActive));
            numbers.Add(employee.Number);
        }

        return new UserListContent(users, numbers, withoutNumber, duplicates);
    }

    /// <summary>Die Schlüssel der Fahrzeugliste: Fahrzeuge (Art 1) und Agenturfahrzeuge (Art 2).</summary>
    public static (IReadOnlyList<OutboundKeyRequest> Vehicles, IReadOnlyList<OutboundKeyRequest> AgencyVehicles) VehicleKeyRequests(IReadOnlyList<TabletVehicleSource> vehicles)
    {
        ArgumentNullException.ThrowIfNull(vehicles);
        return (
            vehicles.Where(vehicle => vehicle.ResourceKind == TabletResourceKinds.Vehicle).Select(vehicle => new OutboundKeyRequest(vehicle.Id, vehicle.LegacyId)).Distinct().ToList(),
            vehicles.Where(vehicle => vehicle.ResourceKind == TabletResourceKinds.AgencyVehicle).Select(vehicle => new OutboundKeyRequest(vehicle.Id, vehicle.LegacyId)).Distinct().ToList());
    }

    /// <summary>
    /// Fahrzeugliste (2.5): je Fahrzeug ein <c>VEHICLE</c>, ohne Filter auf «aktiv»; Agenturfahrzeuge
    /// mit ihrem Schlüssel ohne 100000 und der Vertragsart als <c>NOTE</c>.
    /// </summary>
    public static VehicleListContent BuildVehicles(
        IReadOnlyList<TabletVehicleSource> vehicles,
        IReadOnlyDictionary<Guid, int> vehicleKeys,
        IReadOnlyDictionary<Guid, int> agencyVehicleKeys)
    {
        ArgumentNullException.ThrowIfNull(vehicles);
        ArgumentNullException.ThrowIfNull(vehicleKeys);
        ArgumentNullException.ThrowIfNull(agencyVehicleKeys);

        var rows = new List<(int Kind, int Key, TabletVehicle Vehicle)>();
        var seen = new HashSet<(int, Guid)>();
        var withoutType = 0;
        foreach (var vehicle in vehicles)
        {
            if (!TabletResourceKinds.IsVehicle(vehicle.ResourceKind) || !seen.Add((vehicle.ResourceKind, vehicle.Id)))
            {
                continue;
            }

            var isAgency = vehicle.ResourceKind == TabletResourceKinds.AgencyVehicle;
            var key = Key(isAgency ? agencyVehicleKeys : vehicleKeys, vehicle.Id);
            if (string.IsNullOrWhiteSpace(vehicle.FunctionName))
            {
                withoutType++;
            }

            rows.Add((vehicle.ResourceKind, key, new TabletVehicle(
                TabletText.Integer(key),
                VehicleFileMapping.Name(vehicle.Number, Text(vehicle.Description)),
                Text(vehicle.Plate),
                Text(vehicle.FunctionName),
                vehicle.DepartmentNumber is { } department ? TabletText.Integer(department) : string.Empty,
                VehicleFileMapping.ContractKind(isAgency, vehicle.IsInternalAgency, vehicle.Number))));
        }

        return new VehicleListContent(rows.OrderBy(row => row.Kind).ThenBy(row => row.Key).Select(row => row.Vehicle).ToList(), withoutType);
    }

    /// <summary>Die Schlüssel der Artikelliste (Art 3).</summary>
    public static IReadOnlyList<OutboundKeyRequest> ItemKeyRequests(IReadOnlyList<TabletItemSource> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        return items.Select(item => new OutboundKeyRequest(item.Id, item.LegacyId)).Distinct().ToList();
    }

    /// <summary>
    /// Artikelliste (2.5): je Artikel ein <c>Artikelstamm</c>; die Auswahl (aktiv, Gruppentyp 1 oder 3,
    /// ohne Lagermiete) trifft die Zulieferung. Bezeichnung mit « (V)» bzw. « (M)».
    /// </summary>
    public static ItemListContent BuildItems(IReadOnlyList<TabletItemSource> items, IReadOnlyDictionary<Guid, int> itemKeys)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(itemKeys);

        var rows = new SortedDictionary<int, TabletItem>();
        var duplicates = 0;
        foreach (var item in items)
        {
            var key = Key(itemKeys, item.Id);
            if (rows.ContainsKey(key))
            {
                duplicates++;
                continue;
            }

            rows[key] = new TabletItem(
                TabletText.Integer(key),
                Text(item.Number),
                ItemFileMapping.Description(Text(item.Text), item.GroupTypeNumber),
                Text(item.Unit),
                Text(item.GroupName));
        }

        return new ItemListContent(rows.Values.ToList(), duplicates);
    }

    private static int Key(IReadOnlyDictionary<Guid, int> keys, Guid entityId) =>
        keys.TryGetValue(entityId, out var key) ? key : 0;

    private static string Text(string? value) => value ?? string.Empty;

    private static TabletNotesPerson Person(TabletPersonSource? person) =>
        person is null ? TabletNotesPerson.None : new TabletNotesPerson(Text(person.Name), Text(person.Phone));
}

/// <summary>Formatierung von Zahlen in Texten des Ausgangs (Remarks, Ereignisse).</summary>
internal static class OutboundText
{
    public static string Count(int value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Date(DateOnly value) => value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    /// <summary>Bezeichnung einer Liste für Meldungen.</summary>
    public static string ListName(int fileKind) => fileKind switch
    {
        TabletFileKinds.Users => "Mitarbeiterliste",
        TabletFileKinds.Vehicles => "Fahrzeugliste",
        TabletFileKinds.Items => "Artikelliste",
        _ => "Auftragsdatei",
    };
}
