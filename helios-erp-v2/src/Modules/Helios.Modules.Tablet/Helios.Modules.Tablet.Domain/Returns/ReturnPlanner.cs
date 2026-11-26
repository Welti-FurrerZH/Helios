using System.Globalization;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Keys;

namespace Helios.Modules.Tablet.Domain.Returns;

/// <summary>Eine Ist-Zeile, die gebucht werden soll (XR-22 bis XR-24).</summary>
/// <param name="Sequence">Position in der Rückdatei (ab 1).</param>
/// <param name="AssignmentId">Zuteilung; leer ohne (Ressource aus <c>DESCRIPTION2</c>).</param>
/// <param name="ResourceKind">Art der Ressource.</param>
/// <param name="ResourceId">Die Ressource.</param>
/// <param name="FunctionId">Funktion aus der Zuteilung; leer ohne.</param>
/// <param name="DateFrom">Datum von (Zuteilung, sonst Etappe).</param>
/// <param name="DateTo">Datum bis (Zuteilung, sonst Etappe).</param>
/// <param name="TimeFrom">Zeit von (<c>FREE1</c>); nur bei Personen.</param>
/// <param name="TimeTo">Zeit bis (<c>FREE2</c>); nur bei Personen.</param>
/// <param name="Hours">Stunden auf 2 Stellen; nur bei Personen (XF-16).</param>
/// <param name="Kilometres">Kilometer; nur bei Fahrzeugen (XF-16).</param>
/// <param name="BreakHours">Pause auf 2 Stellen; nur bei Personen, leer ohne.</param>
public sealed record TabletPlannedResource(
    int Sequence,
    Guid? AssignmentId,
    int ResourceKind,
    Guid ResourceId,
    Guid? FunctionId,
    DateOnly DateFrom,
    DateOnly DateTo,
    TimeOnly? TimeFrom,
    TimeOnly? TimeTo,
    decimal? Hours,
    decimal? Kilometres,
    decimal? BreakHours);

/// <summary>Liefermenge eines Artikels (XR-28): Summe aller Materialzeilen des Artikels.</summary>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="Quantity">Summe der Liefermengen.</param>
/// <param name="PositionId">Erste Position der Etappe mit dem Artikel; leer, wenn eine neue entsteht.</param>
public sealed record TabletPlannedMaterial(Guid ItemId, decimal Quantity, Guid? PositionId);

/// <summary>Ergebnis einer Position der Rückdatei.</summary>
/// <param name="Sequence">Position in der Datei (ab 1).</param>
/// <param name="State"><see cref="TabletInboundPositionStates.Booked"/> oder <see cref="TabletInboundPositionStates.Skipped"/>.</param>
/// <param name="Rule">Regelname des Grunds bzw. der ersten Warnung; leer ohne.</param>
public sealed record TabletPlannedPosition(int Sequence, int State, string? Rule);

/// <summary>Ein Anhang, der abzulegen ist (XR-29, XR-30).</summary>
/// <param name="Kind">Art (<see cref="TabletAttachmentKinds"/>).</param>
/// <param name="FileName">Sicherer Dateiname ohne Pfad.</param>
/// <param name="MediaType">Medientyp nach dem Inhalt.</param>
/// <param name="Content">Die Bytes.</param>
/// <param name="InfoSequence">Info der Rückdatei (ab 1), zu der der Anhang gehört; leer bei Unterschriften.</param>
public sealed record TabletPlannedAttachment(int Kind, string FileName, string MediaType, byte[] Content, int? InfoSequence);

/// <summary>Die Buchung einer Rückdatei, ohne Datenbank gerechnet (Entwurf 4.8).</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="Resources">Ist-Zeilen für Personen und Fahrzeuge.</param>
/// <param name="Materials">Liefermengen je Artikel.</param>
/// <param name="Positions">Ergebnis je Position der Datei.</param>
/// <param name="Attachments">Unterschriften und Dokumente.</param>
/// <param name="SignerName">Unterzeichner; leer ohne.</param>
/// <param name="Signer2Name">Zweiter Unterzeichner; leer ohne.</param>
/// <param name="WorkStart">Arbeitsbeginn.</param>
/// <param name="WorkEnd">Arbeitsende.</param>
/// <param name="RiskAnalysis">Risikoanalyse.</param>
/// <param name="Warnings">Alle Warnungen (Regelnamen, ohne Wiederholung).</param>
public sealed record TabletReturnPlan(
    Guid TaskId,
    IReadOnlyList<TabletPlannedResource> Resources,
    IReadOnlyList<TabletPlannedMaterial> Materials,
    IReadOnlyList<TabletPlannedPosition> Positions,
    IReadOnlyList<TabletPlannedAttachment> Attachments,
    string? SignerName,
    string? Signer2Name,
    TimeOnly? WorkStart,
    TimeOnly? WorkEnd,
    bool? RiskAnalysis,
    IReadOnlyList<string> Warnings)
{
    /// <summary><c>true</c>, wenn Warnungen vorliegen (Zustand 3, Ereignis 6).</summary>
    public bool HasWarnings => Warnings.Count > 0;
}

/// <summary>Regelnamen der Buchung, die <see cref="TabletRules"/> nicht kennt (Warnungen, keine Inhalte).</summary>
public static class TabletReturnRules
{
    /// <summary>
    /// Warnung (RF-36, wie <c>order.tablet.resource_merged</c>): Dieselbe Ressource kam am selben Tag in
    /// mehreren Positionen; Stunden, Kilometer und Pause wurden zusammengezählt, Beginn und Ende umfassen alle.
    /// Ersetzt <see cref="TabletRules.ReturnDuplicateResource"/> («nur die erste gilt»), das nicht mehr gesetzt wird.
    /// </summary>
    public const string ResourceMerged = "tablet.return.resource_merged";
}

/// <summary>
/// Rechnet aus einer Rückdatei und dem Stand der Etappe die Buchung (XR-22 bis XR-31) ohne Datenbank:
/// welche Ist-Zeilen mit welchen Stunden, Kilometern und Pausen, welche Liefermengen, welche Anhänge,
/// welche Warnungen. Nichts geht still verloren: Jede übersprungene Position trägt einen Regelnamen.
/// </summary>
public static class ReturnPlanner
{
    /// <summary>Die Schlüssel, die vor <see cref="Plan"/> aufzulösen sind (ohne Wiederholung).</summary>
    public static TabletReturnKeys CollectKeys(TabletReturn message)
    {
        ArgumentNullException.ThrowIfNull(message);

        var assignments = new SortedSet<int>();
        var persons = new SortedSet<int>();
        var vehicles = new SortedSet<int>();
        var agencyVehicles = new SortedSet<int>();
        var itemKeys = new SortedSet<int>();
        var itemNumbers = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var position in message.Positions)
        {
            switch (position.PositionType)
            {
                case TabletPositionTypes.Person:
                    AddAssignment(position.ItemId, assignments);
                    if (TryNumber(position.Description2, out var person))
                    {
                        persons.Add(person);
                    }

                    break;
                case TabletPositionTypes.Vehicle:
                    AddAssignment(position.ItemId, assignments);
                    if (TryNumber(position.Description2, out var vehicle))
                    {
                        var (kind, key) = ExternalKeyRules.FromReturnVehicleKey(vehicle);
                        (kind == ExternalKeyKinds.AgencyVehicle ? agencyVehicles : vehicles).Add(key);
                    }

                    break;
                case TabletPositionTypes.Item:
                    if (string.IsNullOrWhiteSpace(position.ItemId))
                    {
                        break;
                    }

                    itemNumbers.Add(position.ItemId.Trim());
                    if (TryNumber(position.ItemId, out var item))
                    {
                        itemKeys.Add(item);
                    }

                    break;
            }
        }

        return new TabletReturnKeys([.. assignments], [.. persons], [.. vehicles], [.. agencyVehicles], [.. itemKeys], [.. itemNumbers]);
    }

    /// <summary>Rechnet die Buchung.</summary>
    /// <param name="message">Die gelesene Rückdatei.</param>
    /// <param name="task">Stand der Etappe; muss zur Kennung der Datei passen.</param>
    /// <param name="lookups">Aufgelöste Schlüssel (<see cref="CollectKeys"/>).</param>
    /// <exception cref="ArgumentException">Etappe und Datei passen nicht zusammen.</exception>
    public static TabletReturnPlan Plan(TabletReturn message, TabletTaskState task, TabletReturnLookups lookups)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(lookups);
        if (!ExternalOrderId.TryParse(message.OrderId, out var orderNumber, out var taskNumber)
            || orderNumber != task.OrderNumber
            || taskNumber != task.TaskNumber)
        {
            throw new ArgumentException("Die Rückdatei gehört nicht zu dieser Etappe.", nameof(task));
        }

        var warnings = new List<string>(message.Warnings);
        var resources = new List<TabletPlannedResource>();
        var outcomes = new List<TabletPlannedPosition>();
        var materials = new List<(Guid ItemId, decimal Quantity)>();
        var rowsByDay = new Dictionary<(int Kind, Guid ResourceId, DateOnly DateFrom), int>();
        var dateTo = task.DateTo ?? task.DateFrom;

        for (var index = 0; index < message.Positions.Count; index++)
        {
            var position = message.Positions[index];
            var sequence = index + 1;
            warnings.AddRange(position.Warnings);
            switch (position.PositionType)
            {
                case TabletPositionTypes.Person:
                case TabletPositionTypes.Vehicle:
                {
                    var isPerson = position.PositionType == TabletPositionTypes.Person;
                    var (assignment, keyWithoutAssignment) = FindAssignment(position.ItemId, task, lookups, isPerson);
                    int kind;
                    Guid resourceId;
                    if (assignment is not null)
                    {
                        kind = assignment.ResourceKind;
                        resourceId = assignment.ResourceId;
                    }
                    else
                    {
                        var resource = isPerson ? FindPerson(position.Description2, lookups) : FindVehicle(position.Description2, lookups);
                        if (resource is null)
                        {
                            Skip(outcomes, warnings, sequence, TabletRules.ReturnUnknownResource);
                            continue;
                        }

                        if (keyWithoutAssignment)
                        {
                            warnings.Add(TabletRules.ReturnAssignmentMissing);
                        }

                        (kind, resourceId) = resource.Value;
                        assignment = task.Assignments.FirstOrDefault(candidate => candidate.ResourceKind == kind && candidate.ResourceId == resourceId);
                    }

                    if (IsLocked(task, assignment?.AssignmentId, kind, resourceId))
                    {
                        Skip(outcomes, warnings, sequence, TabletRules.ReturnRowLocked);
                        continue;
                    }

                    var planned = new TabletPlannedResource(
                        sequence,
                        assignment?.AssignmentId,
                        kind,
                        resourceId,
                        assignment?.FunctionId,
                        assignment?.DateFrom ?? task.DateFrom,
                        assignment?.DateTo ?? dateTo,
                        isPerson ? position.TimeFrom : null,
                        isPerson ? position.TimeTo : null,
                        isPerson ? TabletNumbers.RoundHours(position.Quantity) : null,
                        isPerson ? null : TabletNumbers.RoundHours(position.Quantity),
                        isPerson && position.BreakHours is { } pause ? TabletNumbers.RoundHours(pause) : null);

                    // RF-36 wie der Auftrag (ApplyTabletReturn): dieselbe Ressource am selben Tag ist eine
                    // Ist-Zeile; die Mengen zählen zusammen. Der Tag kommt aus der Zuteilung, sonst aus der
                    // Etappe, darum bleiben die Tage einer mehrtägigen Etappe getrennt.
                    var day = (kind, resourceId, planned.DateFrom);
                    if (rowsByDay.TryGetValue(day, out var at))
                    {
                        resources[at] = Merge(resources[at], planned);
                        warnings.Add(TabletReturnRules.ResourceMerged);
                        outcomes.Add(new TabletPlannedPosition(sequence, TabletInboundPositionStates.Booked, TabletReturnRules.ResourceMerged));
                        break;
                    }

                    rowsByDay[day] = resources.Count;
                    resources.Add(planned);
                    outcomes.Add(new TabletPlannedPosition(sequence, TabletInboundPositionStates.Booked, position.Warnings.FirstOrDefault()));
                    break;
                }

                case TabletPositionTypes.Item:
                {
                    var itemId = FindItem(position.ItemId, lookups);
                    if (itemId is null)
                    {
                        Skip(outcomes, warnings, sequence, TabletRules.ReturnUnknownItem);
                        continue;
                    }

                    materials.Add((itemId.Value, position.Quantity));
                    outcomes.Add(new TabletPlannedPosition(sequence, TabletInboundPositionStates.Booked, position.Warnings.FirstOrDefault()));
                    break;
                }

                default:
                    Skip(outcomes, warnings, sequence, TabletRules.ReturnPositionTypeUnknown);
                    break;
            }
        }

        var plannedMaterials = materials
            .GroupBy(material => material.ItemId)
            .Select(group => new TabletPlannedMaterial(
                group.Key,
                group.Sum(material => material.Quantity),
                task.Positions.FirstOrDefault(candidate => candidate.ItemId == group.Key)?.PositionId))
            .ToList();

        var attachments = PlanAttachments(message, task, warnings);

        return new TabletReturnPlan(
            task.TaskId,
            resources,
            plannedMaterials,
            outcomes,
            attachments,
            string.IsNullOrWhiteSpace(message.Signer) ? null : message.Signer.Trim(),
            string.IsNullOrWhiteSpace(message.Signer2) ? null : message.Signer2.Trim(),
            message.WorkStart,
            message.WorkEnd,
            message.RiskAnalysis,
            warnings.Distinct(StringComparer.Ordinal).ToList());
    }

    private static List<TabletPlannedAttachment> PlanAttachments(TabletReturn message, TabletTaskState task, List<string> warnings)
    {
        var attachments = new List<TabletPlannedAttachment>();
        var seen = new HashSet<(int Kind, string Hash)>();

        void Add(int kind, Func<string, string> name, byte[] content, int? infoSequence)
        {
            var hash = Outbound.TabletOutboundFile.Sha256(content);
            if (!seen.Add((kind, hash)))
            {
                return;
            }

            var (extension, mediaType) = AttachmentSniffer.Detect(content);
            if (extension == AttachmentSniffer.UnknownExtension)
            {
                warnings.Add(TabletRules.ReturnAttachmentUnknownType);
            }

            attachments.Add(new TabletPlannedAttachment(kind, name(extension), mediaType, content, infoSequence));
        }

        if (message.Signature is { Length: > 0 } signature)
        {
            Add(TabletAttachmentKinds.Signature, extension => TabletFileNames.SafeAttachmentName(null, message.OrderId + "-Unterschrift", extension), signature, null);
        }

        if (message.Signature2 is { Length: > 0 } signature2)
        {
            Add(TabletAttachmentKinds.Signature2, extension => TabletFileNames.SafeAttachmentName(null, message.OrderId + "-Unterschrift2", extension), signature2, null);
        }

        for (var index = 0; index < message.Infos.Count; index++)
        {
            var info = message.Infos[index];
            if (info.File is not { Length: > 0 } file)
            {
                continue;
            }

            Add(TabletAttachmentKinds.Document, extension => DocumentFileName(task, message.OrderId, info.Description1, extension), file, index + 1);
        }

        return attachments;
    }

    /// <summary>
    /// XR-30: Dateiname eines gelieferten Dokuments (Anhang der Art 3): <c>DESCRIPTION1</c>, wenn er eine
    /// Endung hat, sonst «&lt;Kunde&gt;_&lt;Datum der Etappe&gt;_&lt;ORDER_ID&gt;-Anhang» mit der Endung nach dem
    /// Inhalt (XF-18); nie mit Pfadteilen (<see cref="TabletFileNames.SafeAttachmentName"/>). Das Einlesen kennt
    /// die Etappe noch nicht; die Verbuchung trägt diesen Namen nach.
    /// </summary>
    /// <param name="task">Stand der Etappe (Kunde, «Datum von»).</param>
    /// <param name="orderId">Kennung <c>ORDER_ID</c>.</param>
    /// <param name="description1"><c>DESCRIPTION1</c> der Info; leer ohne.</param>
    /// <param name="extension">Endung nach dem Inhalt (<see cref="AttachmentSniffer.Detect"/>).</param>
    public static string DocumentFileName(TabletTaskState task, string orderId, string? description1, string extension)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(orderId);
        ArgumentNullException.ThrowIfNull(extension);

        var fallback = string.Concat(
            task.CustomerName?.Trim() ?? string.Empty,
            "_",
            task.DateFrom.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
            "_",
            orderId,
            "-Anhang");
        var givenName = Path.HasExtension(description1) ? description1 : null;
        return TabletFileNames.SafeAttachmentName(givenName, fallback, extension);
    }

    /// <summary>RF-36: zwei Positionen derselben Ressource am selben Tag als eine Ist-Zeile (wie der Auftrag).</summary>
    private static TabletPlannedResource Merge(TabletPlannedResource first, TabletPlannedResource next)
    {
        var adopt = first.AssignmentId is null && next.AssignmentId is not null;
        return first with
        {
            AssignmentId = adopt ? next.AssignmentId : first.AssignmentId,
            FunctionId = adopt ? next.FunctionId : first.FunctionId,
            DateTo = adopt ? next.DateTo : first.DateTo,
            TimeFrom = Earlier(first.TimeFrom, next.TimeFrom),
            TimeTo = Later(first.TimeTo, next.TimeTo),
            Hours = Sum(first.Hours, next.Hours),
            Kilometres = Sum(first.Kilometres, next.Kilometres),
            BreakHours = Sum(first.BreakHours, next.BreakHours),
        };
    }

    private static decimal? Sum(decimal? first, decimal? next) =>
        first is null && next is null ? null : (first ?? 0m) + (next ?? 0m);

    private static TimeOnly? Earlier(TimeOnly? first, TimeOnly? next) =>
        first is { } a && next is { } b ? (a <= b ? a : b) : first ?? next;

    private static TimeOnly? Later(TimeOnly? first, TimeOnly? next) =>
        first is { } a && next is { } b ? (a >= b ? a : b) : first ?? next;

    private static (TabletStateAssignment? Assignment, bool KeyWithoutAssignment) FindAssignment(string itemId, TabletTaskState task, TabletReturnLookups lookups, bool isPerson)
    {
        if (!ExternalKeyRules.TryParseAssignmentKey(itemId, out var key))
        {
            return (null, false);
        }

        TabletStateAssignment? assignment = null;
        if (lookups.AssignmentsByKey.TryGetValue(key, out var assignmentId))
        {
            assignment = task.Assignments.FirstOrDefault(candidate => candidate.AssignmentId == assignmentId);
        }

        assignment ??= task.Assignments.FirstOrDefault(candidate => candidate.LegacyId == key);
        if (assignment is not null && (isPerson ? TabletResourceKinds.IsPerson(assignment.ResourceKind) : TabletResourceKinds.IsVehicle(assignment.ResourceKind)))
        {
            return (assignment, false);
        }

        return (null, true);
    }

    private static (int Kind, Guid Id)? FindPerson(string description2, TabletReturnLookups lookups)
    {
        if (!TryNumber(description2, out var number))
        {
            return null;
        }

        if (lookups.EmployeesByNumber.TryGetValue(number, out var employee))
        {
            return (TabletResourceKinds.Employee, employee);
        }

        return lookups.AgencyEmployeesByNumber.TryGetValue(number, out var agency) ? (TabletResourceKinds.AgencyEmployee, agency) : null;
    }

    private static (int Kind, Guid Id)? FindVehicle(string description2, TabletReturnLookups lookups)
    {
        if (!TryNumber(description2, out var value))
        {
            return null;
        }

        var (kind, key) = ExternalKeyRules.FromReturnVehicleKey(value);
        if (kind == ExternalKeyKinds.AgencyVehicle)
        {
            return lookups.AgencyVehiclesByKey.TryGetValue(key, out var agency) ? (TabletResourceKinds.AgencyVehicle, agency) : null;
        }

        return lookups.VehiclesByKey.TryGetValue(key, out var vehicle) ? (TabletResourceKinds.Vehicle, vehicle) : null;
    }

    private static Guid? FindItem(string itemId, TabletReturnLookups lookups)
    {
        if (string.IsNullOrWhiteSpace(itemId))
        {
            return null;
        }

        if (TryNumber(itemId, out var key) && lookups.ItemsByKey.TryGetValue(key, out var byKey))
        {
            return byKey;
        }

        return lookups.ItemsByNumber.TryGetValue(itemId.Trim(), out var byNumber) ? byNumber : null;
    }

    private static bool IsLocked(TabletTaskState task, Guid? assignmentId, int kind, Guid resourceId) =>
        task.ReportRows.Any(row => row.IsLocked
            && (assignmentId is { } id
                ? row.AssignmentId == id
                : row.AssignmentId is null && row.ResourceKind == kind && row.ResourceId == resourceId));

    private static void Skip(List<TabletPlannedPosition> outcomes, List<string> warnings, int sequence, string rule)
    {
        warnings.Add(rule);
        outcomes.Add(new TabletPlannedPosition(sequence, TabletInboundPositionStates.Skipped, rule));
    }

    private static void AddAssignment(string itemId, SortedSet<int> keys)
    {
        if (ExternalKeyRules.TryParseAssignmentKey(itemId, out var key))
        {
            keys.Add(key);
        }
    }

    private static bool TryNumber(string? text, out int value) =>
        int.TryParse(text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;
}
