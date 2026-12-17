using System.Globalization;
using System.Text.Json.Nodes;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Infrastructure.Persistence;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Modules.Warehouse.Application.Wms.Portal.Orders;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.LegacyImport;

// Portaldaten übernommener Lageraufträge (Nachzug W6, Paket WUP; Abgleich N, Zeile K1): Ohne Zeile in
// warehouse.wms_order_portal_data sieht das Kundenportal einen übernommenen Auftrag nicht (Inner Join in
// WmsOrderPortalDataStore). «wms-orders» legt sie aus tblOrder, der Etappe 1 und tblOrderAddress des WMS an, so wie das
// Portal sie beim Anlegen schreibt (WmsPortalOrderMapping.Header; Adressen nach WR-P28 umgekehrt). Gelesen wird wie
// im Original usp_WEBAPI_ORDE_GetOrder.sql:215-237 (Kopf und Etappe), :305-307 (ohne CR) und :374-398 (Adressen).

/// <summary>Eine ERP-Etappe eines Lagerauftrags: Nummer und ob sie gelöscht ist.</summary>
internal sealed record WmsOrderPortalTask(int Number, bool IsDeleted);

/// <summary>
/// Teil «Portaldaten» von <c>wms-orders</c>: je übernommenem Lagerauftrag eine Zeile <see cref="WmsOrderPortalData"/>.
/// Wiederholbar: Eine vorhandene Zeile wird nachgeführt, solange sie die Änderungs-Angaben der Übernahme trägt
/// (<see cref="OrderImportRun.IsUntouchedSinceImport"/>: <c>modified_by</c> leer, «datenuebernahme» oder «altsystem:…»).
/// Jede Änderung im Portal oder in den Masken schreibt den Benutzer und lässt die Zeile unverändert. Die Etappe einer
/// vorhandenen Zeile bleibt; Kopf und Adressen kommen dann aus deren WMS-Etappe (Befund, wenn sie nicht mehr die erste ist).
/// </summary>
internal sealed class WmsOrderPortalStep
{
    public const string AddressFile = "WMS_tblOrderAddress.json";

    public const string CreatedCount = "Portaldaten angelegt";

    public const string UpdatedCount = "Portaldaten nachgeführt";

    public const string UnchangedCount = "Portaldaten unverändert";

    public const string ChangedInHelios = "Portaldaten seit der Übernahme im Portal oder in Helios geändert; nicht nachgeführt";

    public const string WithoutTask = "Lagerauftrag ohne übernommene Etappe; keine Portaldaten angelegt";

    public const string OrderNumberMissing = "ERP-Auftrag des Lagerauftrags nicht gefunden (Auftragsnummer); keine Portaldaten angelegt";

    public const string OrderDeletedCount = "Portaldaten: Lagerauftrag in Helios gelöscht; nichts angelegt oder nachgeführt";

    public const string OtherTasksCount = "Portaldaten: Aufträge mit Adressen an anderen Etappen (nur die Adressen der Etappe 1 übernommen)";

    public const string TaskDiffersCount = "Portaldaten an einer anderen Etappe als der ersten; Etappe bleibt, Kopf und Adressen aus deren WMS-Etappe";

    public const string StoredTaskMissing = "Portaldaten an einer Etappe ohne WMS-Etappe im Export; nicht nachgeführt";

    private readonly List<Entry> _entries = [];

    private ILookup<int, WmsOrderAddressRow> _addresses = Array.Empty<WmsOrderAddressRow>().ToLookup(row => row.OrderId);

    /// <summary><c>WMS_tblOrderAddress.json</c>.</summary>
    public required string AddressPath { get; init; }

    /// <summary>Übernommene Länder nach <c>intCountryID</c>.</summary>
    public required IReadOnlyDictionary<int, Guid> Countries { get; init; }

    /// <summary>Vorhandene Portaldaten nach Helios-Auftrag (verfolgt, auch gelöschte; je Block).</summary>
    public required Func<IReadOnlyCollection<Guid>, CancellationToken, Task<IReadOnlyDictionary<Guid, WmsOrderPortalData>>> ExistingAsync { get; init; }

    /// <summary>Auftragsnummern nach Helios-Auftrag (je Block).</summary>
    public required Func<IReadOnlyCollection<Guid>, CancellationToken, Task<IReadOnlyDictionary<Guid, int>>> OrderNumbersAsync { get; init; }

    /// <summary>ERP-Etappen nach Id (je Block).</summary>
    public required Func<IReadOnlyCollection<Guid>, CancellationToken, Task<IReadOnlyDictionary<Guid, WmsOrderPortalTask>>> TasksAsync { get; init; }

    /// <summary>Liest die Adressen vorab (bricht bei fremder Herkunft ab, bevor etwas entsteht); gelöschte nicht.</summary>
    public async Task LoadAsync(OrderImportRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        var rows = await WmsImportSource.ReadAllAsync(AddressPath, WmsOrderAddressRow.Parse, WmsImportSource.WmsDatabase, true, cancellationToken);
        _addresses = rows.Where(row => !row.IsDeleted && run.BelongsToCompany(row)).ToLookup(row => row.OrderId);
    }

    /// <summary>Merkt einen übernommenen oder nachgeführten Lagerauftrag vor.</summary>
    /// <param name="provisional">Probelauf mit <c>--create-missing</c>: der ERP-Auftrag besteht noch nicht.</param>
    public void Note(WmsOrderRow row, WmsOrder order, IReadOnlyList<WmsTaskRow> tasks, bool provisional = false) =>
        _entries.Add(new Entry(row, order, tasks, provisional));

    /// <summary>Legt fehlende Portaldaten an (in <paramref name="added"/>, ohne Probelauf) und führt unberührte nach.</summary>
    public async Task RunAsync(OrderImportRun run, List<object> added, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(added);
        var live = _entries.Where(entry => !entry.Order.IsDeleted).ToList();
        var orderIds = live.Select(entry => entry.Order.OrderId).Distinct().ToList();
        var taskIds = live.SelectMany(entry => entry.Order.Tasks).Select(task => task.TaskId).Distinct().ToList();
        var existing = orderIds.Count == 0 ? new Dictionary<Guid, WmsOrderPortalData>() : await ExistingAsync(orderIds, cancellationToken);
        var numbers = orderIds.Count == 0 ? new Dictionary<Guid, int>() : await OrderNumbersAsync(orderIds, cancellationToken);
        var tasks = taskIds.Count == 0 ? new Dictionary<Guid, WmsOrderPortalTask>() : await TasksAsync(taskIds, cancellationToken);
        foreach (var entry in _entries)
        {
            Sync(run, entry, existing, numbers, tasks, added);
        }

        _entries.Clear();
    }

    private void Sync(
        OrderImportRun run,
        Entry entry,
        IReadOnlyDictionary<Guid, WmsOrderPortalData> existing,
        IReadOnlyDictionary<Guid, int> numbers,
        IReadOnlyDictionary<Guid, WmsOrderPortalTask> tasks,
        List<object> added)
    {
        var (row, order, taskRows, provisional) = entry;
        if (order.IsDeleted)
        {
            run.Report.Count(OrderDeletedCount);
            return;
        }

        if (WmsOrderPortalValues.FirstTask(order, taskRows, tasks) is not { } first)
        {
            run.Findings.Add(WithoutTask, WmsOrderRow.IdColumn, row.Id);
            return;
        }

        existing.TryGetValue(order.OrderId, out var data);
        if (data is not null && (data.IsDeleted || !OrderImportRun.IsUntouchedSinceImport(data, row.Stamp)))
        {
            run.Findings.Add(ChangedInHelios, WmsOrderRow.IdColumn, row.Id);
            run.Report.Count(ChangedInHelios);
            return;
        }

        // Die Etappe vorhandener Portaldaten ändert nie (das Portal zeigt Zeilen und Status über sie). Ist sie heute nicht
        // mehr die erste, kommen Kopf und Adressen aus ihrer WMS-Etappe, nicht aus der neuen ersten (sonst gemischte Angaben).
        var source = first.Row;
        if (data is not null && data.TaskId != first.TaskId)
        {
            if (WmsOrderPortalValues.TaskRow(order, taskRows, data.TaskId) is not { } stored)
            {
                run.Findings.Add(StoredTaskMissing, WmsOrderRow.IdColumn, row.Id);
                run.Report.Count(StoredTaskMissing);
                return;
            }

            run.Findings.Add(TaskDiffersCount, WmsOrderRow.IdColumn, row.Id);
            run.Report.Count(TaskDiffersCount);
            source = stored;
        }

        var own = new List<WmsOrderAddressRow>();
        var others = false;
        foreach (var address in _addresses[row.Id])
        {
            if (source is not null && address.TaskId == source.Id)
            {
                own.Add(address);
            }
            else
            {
                others = true;
            }
        }

        var notes = new List<string>();
        var header = WmsOrderPortalValues.Header(row, source, own, Countries, notes);
        if (data is not null)
        {
            if (WmsOrderPortalValues.Matches(data, header))
            {
                run.Report.Count(UnchangedCount);
                return;
            }

            if (!run.DryRun)
            {
                data.Apply(header);
            }

            Counted(run, UpdatedCount, notes, others);
            return;
        }

        int number;
        if (numbers.TryGetValue(order.OrderId, out var known))
        {
            number = known;
        }
        else if (provisional)
        {
            number = 0;
        }
        else
        {
            run.Findings.Add(OrderNumberMissing, WmsOrderRow.IdColumn, row.Id);
            return;
        }

        var created = WmsOrderPortalData.Create(Guid.CreateVersion7(), order.OrderId, first.TaskId, order.ClientId, number, first.Number, header);
        run.Stamp(created, row.Stamp);
        if (!run.DryRun)
        {
            added.Add(created);
        }

        Counted(run, CreatedCount, notes, others);
    }

    private static void Counted(OrderImportRun run, string outcome, List<string> notes, bool others)
    {
        run.Report.Count(outcome);
        notes.ForEach(note => run.Report.Count(note));
        if (others)
        {
            run.Report.Count(OtherTasksCount);
        }
    }

    private sealed record Entry(WmsOrderRow Row, WmsOrder Order, IReadOnlyList<WmsTaskRow> Tasks, bool Provisional);
}

/// <summary>Etappe 1 eines Lagerauftrags für die Portaldaten: Helios-Etappe, Nummer und die WMS-Zeile.</summary>
internal sealed record WmsOrderPortalFirstTask(Guid TaskId, int Number, bool IsDeleted, WmsTaskRow? Row);

/// <summary>Die reinen Umsetzungen der Portaldaten aus dem alten WMS (ohne Datenzugriff).</summary>
internal static class WmsOrderPortalValues
{
    /// <summary>Länge «Vorname», «Gebäudecode», «Ort» wie die Prüfung des Portals (<c>WmsPortalOrderInputValidator</c>).</summary>
    public const int PortalFieldMaxLength = 100;

    public const string TruncatedCount = "Portaldaten: Adressen mit Feldern über der Länge des Portals (gekürzt)";

    public const string CountryMissingCount = "Portaldaten: Adressen mit nicht übernommenem Land (ohne Land)";

    public const string CompanyTextCount = "Portaldaten: Adressen mit Text in «Firma» statt Gebäude-Nr. (im Portal nicht sichtbar, wie im Original)";

    public const string TooManyAddressesCount = "Portaldaten: mehr Adressen als das Portal annimmt (gekürzt)";

    /// <summary>
    /// Etappe 1 wie <c>WmsOrderService.FirstTaskAsync</c>: die nicht gelöschte Etappe des Lagerauftrags mit der kleinsten
    /// ERP-Nummer, sonst die kleinste; ohne ERP-Angabe gilt die WMS-Zeile (<c>intTaskNumber</c>, <c>dbStatus</c>).
    /// </summary>
    public static WmsOrderPortalFirstTask? FirstTask(WmsOrder order, IReadOnlyList<WmsTaskRow> rows, IReadOnlyDictionary<Guid, WmsOrderPortalTask> tasks)
    {
        ArgumentNullException.ThrowIfNull(order);
        var byId = new Dictionary<int, WmsTaskRow>();
        foreach (var row in rows)
        {
            byId.TryAdd(row.Id, row);
        }

        return order.Tasks
            .Where(task => !task.IsDeleted)
            .Select(task =>
            {
                var row = task.LegacyId is { } legacyId ? byId.GetValueOrDefault(legacyId) : null;
                var info = tasks.GetValueOrDefault(task.TaskId);
                return new WmsOrderPortalFirstTask(task.TaskId, info?.Number ?? row?.TaskNumber ?? 1, info?.IsDeleted ?? row?.IsDeleted ?? false, row);
            })
            .OrderBy(task => task.IsDeleted)
            .ThenBy(task => task.Number)
            .ThenBy(task => task.Row?.Id ?? int.MaxValue)
            .FirstOrDefault();
    }

    /// <summary>WMS-Zeile einer Etappe des Lagerauftrags (über deren alten Schlüssel); <c>null</c>, wenn sie fehlt.</summary>
    public static WmsTaskRow? TaskRow(WmsOrder order, IReadOnlyList<WmsTaskRow> rows, Guid taskId)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(rows);
        return order.Tasks.FirstOrDefault(task => task.TaskId == taskId)?.LegacyId is { } legacyId
            ? rows.FirstOrDefault(row => row.Id == legacyId)
            : null;
    }

    /// <summary>
    /// Kopf, Etappe 1 und Adressen wie <c>usp_WEBAPI_ORDE_GetOrder.sql:215-237</c>: Kostenstelle = <c>strContactFax</c>,
    /// Kontakt aus <c>strContacPerson1</c>, <c>strContacTel1</c>, <c>strContactMobile</c>, <c>strContactEMail</c>;
    /// Ausführung = «Datum von» und «Zeit von», Beschreibung = Instruktion, Bemerkungen = Umfang ohne Titel; ohne CR.
    /// </summary>
    public static WmsPortalOrderHeader Header(
        WmsOrderRow order,
        WmsTaskRow? task,
        IEnumerable<WmsOrderAddressRow> addresses,
        IReadOnlyDictionary<int, Guid> countries,
        ICollection<string> notes)
    {
        ArgumentNullException.ThrowIfNull(order);
        return new WmsPortalOrderHeader(
            order.Title ?? string.Empty,
            OrderLegacyValues.Date(order.OrderDate),
            order.CustomerOrderNumber ?? string.Empty,
            order.CostCenter ?? string.Empty,
            order.ContactPerson ?? string.Empty,
            order.ContactPhone ?? string.Empty,
            order.ContactMobile ?? string.Empty,
            order.ContactEmail ?? string.Empty,
            OrderLegacyValues.Date(task?.DateFrom),
            OrderLegacyValues.Time(task?.TimeFrom),
            WithoutCarriageReturn(task?.Instructions),
            Remarks(task?.Volume, order.Title),
            RequestedStatus(task?.Status),
            Addresses(addresses, countries, notes));
    }

    /// <summary>14 (Reservation), wenn die Etappe 14 hat; sonst 15 (WR-P40).</summary>
    public static int RequestedStatus(int? taskStatus) =>
        taskStatus == WmsPortalOrderStatuses.Reservation ? WmsPortalOrderStatuses.Reservation : WmsPortalOrderStatuses.Entered;

    /// <summary>Text ohne CR wie <c>usp_WEBAPI_ORDE_GetOrder.sql:305-307</c> (Zeilenumbruch bleibt als LF).</summary>
    public static string WithoutCarriageReturn(string? text) => (text ?? string.Empty).Replace("\r", string.Empty, StringComparison.Ordinal);

    /// <summary>
    /// «Bemerkungen» aus dem Umfang der Etappe: Das Portal schrieb Titel + LF + CR + Bemerkungen
    /// (<c>usp_WEBAPI_ORDE_SaveOrder.sql:463</c>, <c>:775</c>), das Original las den ganzen Umfang zurück (WF-P07); jedes
    /// Ändern im Portal stellte den Titel darum erneut voran («Titel LF CR Titel LF CR Bemerkung»). Ohne CR werden alle
    /// führenden «Titel + Zeilenumbruch» entfernt; bleibt nur der Titel, sind die Bemerkungen leer; ein anderer Umfang (in
    /// den Masken erfasst) bleibt ganz.
    /// </summary>
    public static string Remarks(string? volume, string? title)
    {
        var text = WithoutCarriageReturn(volume);
        var head = WithoutCarriageReturn(title);
        var prefix = head + "\n";
        while (text.StartsWith(prefix, StringComparison.Ordinal))
        {
            text = text[prefix.Length..];
        }

        return string.Equals(text.Trim(), head.Trim(), StringComparison.Ordinal) ? string.Empty : text;
    }

    /// <summary>
    /// Adressen der Etappe 1 wie erfasst (WR-P28 umgekehrt): «Firma» → Gebäude-Nr., «Stockwerk» → Adresszeile 3, «Distanz»
    /// → Gebäudecode; nach Art, Folge und Schlüssel; Felder auf die Länge des Portals gekürzt, damit der Auftrag im Portal
    /// speicherbar bleibt.
    /// </summary>
    public static IReadOnlyList<WmsPortalOrderAddress> Addresses(IEnumerable<WmsOrderAddressRow> rows, IReadOnlyDictionary<int, Guid> countries, ICollection<string> notes)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(countries);
        ArgumentNullException.ThrowIfNull(notes);
        var list = rows.Where(row => !row.IsDeleted).OrderBy(row => row.Type).ThenBy(row => row.Sort).ThenBy(row => row.Id).ToList();
        if (list.Count > PortalOrderLimits.MaxAddresses)
        {
            notes.Add(TooManyAddressesCount);
            list = list.Take(PortalOrderLimits.MaxAddresses).ToList();
        }

        return list.Select(row => Address(row, countries, notes)).ToList();
    }

    /// <summary>Gebäude-Nr. aus «Firma»: eine Zahl grösser 0, sonst leer (das Portal schrieb 0 für «keine»).</summary>
    public static int? BuildingNumber(string? company, ICollection<string> notes)
    {
        ArgumentNullException.ThrowIfNull(notes);
        var text = WmsValues.Clean(company);
        if (text.Length == 0)
        {
            return null;
        }

        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
        {
            return number > 0 ? number : null;
        }

        notes.Add(CompanyTextCount);
        return null;
    }

    /// <summary>Stimmen die Portaldaten schon mit dem Kopf überein (alles, was <see cref="WmsOrderPortalData.Apply"/> setzt)?</summary>
    public static bool Matches(WmsOrderPortalData data, WmsPortalOrderHeader header)
    {
        ArgumentNullException.ThrowIfNull(data);
        var fresh = WmsOrderPortalData.Create(data.Id, data.OrderId, data.TaskId, data.ClientId, data.OrderNumber, data.TaskNumber, header);
        return string.Equals(data.Title, fresh.Title, StringComparison.Ordinal)
            && data.OrderDate == fresh.OrderDate
            && string.Equals(data.CustomerReference, fresh.CustomerReference, StringComparison.Ordinal)
            && string.Equals(data.CostCenter, fresh.CostCenter, StringComparison.Ordinal)
            && string.Equals(data.ContactPerson, fresh.ContactPerson, StringComparison.Ordinal)
            && string.Equals(data.ContactPhone, fresh.ContactPhone, StringComparison.Ordinal)
            && string.Equals(data.ContactMobile, fresh.ContactMobile, StringComparison.Ordinal)
            && string.Equals(data.ContactEmail, fresh.ContactEmail, StringComparison.Ordinal)
            && data.ExecutionDate == fresh.ExecutionDate
            && data.ExecutionTime == fresh.ExecutionTime
            && string.Equals(data.Description, fresh.Description, StringComparison.Ordinal)
            && string.Equals(data.Remarks, fresh.Remarks, StringComparison.Ordinal)
            && data.RequestedStatus == fresh.RequestedStatus
            && string.Equals(data.Names1, fresh.Names1, StringComparison.Ordinal)
            && string.Equals(data.Names2, fresh.Names2, StringComparison.Ordinal)
            && SameJson(data.AddressesJson, fresh.AddressesJson);
    }

    /// <summary>
    /// Gleicher Inhalt zweier JSON-Texte. <c>jsonb</c> speichert die Adressen in eigener Schreibweise (Reihenfolge der
    /// Schlüssel, Leerraum); ein Textvergleich hielte sonst jede gelesene Zeile für geändert und führte sie bei jedem Lauf nach.
    /// </summary>
    public static bool SameJson(string? stored, string? fresh) =>
        string.IsNullOrEmpty(stored) || string.IsNullOrEmpty(fresh)
            ? string.IsNullOrEmpty(stored) == string.IsNullOrEmpty(fresh)
            : JsonNode.DeepEquals(JsonNode.Parse(stored), JsonNode.Parse(fresh));

    private static WmsPortalOrderAddress Address(WmsOrderAddressRow row, IReadOnlyDictionary<int, Guid> countries, ICollection<string> notes)
    {
        var truncated = false;
        string Fit(string? value, int maxLength)
        {
            var clean = WmsValues.Clean(value);
            if (clean.Length <= maxLength)
            {
                return clean;
            }

            truncated = true;
            return clean[..maxLength];
        }

        Guid? country = null;
        if (row.CountryId > 0)
        {
            if (countries.TryGetValue(row.CountryId, out var id))
            {
                country = id;
            }
            else
            {
                notes.Add(CountryMissingCount);
            }
        }

        var remarks = WithoutCarriageReturn(row.Remarks);
        if (remarks.Length > PortalOrderLimits.LongTextMaxLength)
        {
            truncated = true;
            remarks = remarks[..PortalOrderLimits.LongTextMaxLength];
        }

        var address = new WmsPortalOrderAddress(
            row.Type,
            row.Sort,
            null,
            BuildingNumber(row.CompanyName, notes),
            Fit(row.Name, WmsValues.NameMaxLength),
            Fit(row.FirstName, PortalFieldMaxLength),
            Fit(row.Address1, WmsValues.AddressLineMaxLength),
            Fit(row.Address2, WmsValues.AddressLineMaxLength),
            Fit(row.Floor, WmsValues.AddressLineMaxLength),
            Fit(row.Distance, PortalFieldMaxLength),
            Fit(row.Zip, WmsValues.PostalCodeMaxLength),
            Fit(row.City, PortalFieldMaxLength),
            country,
            Fit(row.Phone, WmsPortalOrderLimits.PhoneMaxLength),
            Fit(row.Mobile, WmsPortalOrderLimits.PhoneMaxLength),
            remarks);
        if (truncated)
        {
            notes.Add(TruncatedCount);
        }

        return address;
    }
}

/// <summary>
/// Lesezugriffe der Portaldaten: je 2'000 Schlüssel eine Abfrage über einen Index (Portaldaten (tenant_id, order_id)
/// eindeutig; Aufträge und Etappen über den Primärschlüssel).
/// </summary>
internal static class WmsOrderPortalStore
{
    /// <summary>Vorhandene Portaldaten der Aufträge (verfolgt, auch gelöschte).</summary>
    public static async Task<IReadOnlyDictionary<Guid, WmsOrderPortalData>> ExistingAsync(
        WarehouseDbContext warehouse,
        Guid tenantId,
        IReadOnlyCollection<Guid> orderIds,
        CancellationToken cancellationToken)
    {
        var map = new Dictionary<Guid, WmsOrderPortalData>();
        foreach (var block in orderIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsImportLookups.KeyBlock))
        {
            var rows = await warehouse.Set<WmsOrderPortalData>()
                .IgnoreQueryFilters()
                .Where(data => data.TenantId == tenantId && block.Contains(data.OrderId))
                .OrderBy(data => data.OrderId)
                .Take(block.Length)
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                map.TryAdd(row.OrderId, row);
            }
        }

        return map;
    }

    /// <summary>Auftragsnummern der Helios-Aufträge (auch gelöschte).</summary>
    public static async Task<IReadOnlyDictionary<Guid, int>> OrderNumbersAsync(
        OrderDbContext context,
        Guid tenantId,
        IReadOnlyCollection<Guid> orderIds,
        CancellationToken cancellationToken)
    {
        var map = new Dictionary<Guid, int>();
        foreach (var block in orderIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsImportLookups.KeyBlock))
        {
            var ids = block.Select(OrderEntryId.From).ToList();
            var rows = await context.Set<OrderEntry>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(order => order.TenantId == tenantId && ids.Contains(order.Id))
                .Take(block.Length)
                .Select(order => new { order.Id, order.Number })
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                map.TryAdd(row.Id.Value, row.Number);
            }
        }

        return map;
    }

    /// <summary>Nummer und Löschung der ERP-Etappen.</summary>
    public static async Task<IReadOnlyDictionary<Guid, WmsOrderPortalTask>> TasksAsync(
        OrderDbContext context,
        Guid tenantId,
        IReadOnlyCollection<Guid> taskIds,
        CancellationToken cancellationToken)
    {
        var map = new Dictionary<Guid, WmsOrderPortalTask>();
        foreach (var block in taskIds.Where(id => id != Guid.Empty).Distinct().Chunk(WmsImportLookups.KeyBlock))
        {
            var ids = block.Select(OrderTaskId.From).ToList();
            var rows = await context.Set<OrderTask>()
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(task => task.TenantId == tenantId && ids.Contains(task.Id))
                .Take(block.Length)
                .Select(task => new { task.Id, task.Number, task.IsDeleted })
                .ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                map.TryAdd(row.Id.Value, new WmsOrderPortalTask(row.Number, row.IsDeleted));
            }
        }

        return map;
    }
}
