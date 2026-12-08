using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.Printing;

/// <summary>Die Quellen der Listen (Ports des Moduls und der anderen Module), einmal je Anfrage.</summary>
internal sealed record WarehouseListSources(
    IWarehouseTreeReader Trees,
    IStockRepository Stock,
    IStockJournalReader Journal,
    IWarehouseNames Names,
    IWarehouseItemCatalog Items,
    IWarehouseOrderGateway Orders,
    IWarehouseDemandSource Demand,
    WarehouseSettings Settings);

/// <summary>Eine Anfrage nach dem Prüfen von Recht und Bereich.</summary>
/// <param name="Filter">Die Angaben des Dialogs.</param>
/// <param name="Scope">Sichtbereich des Benutzers (R-L05).</param>
/// <param name="DepartmentId">Der wirksame Bereich; leer = alle.</param>
/// <param name="DepartmentName">Name des Bereichs für die Kopfzeile.</param>
/// <param name="Printed">Druckzeit als Text.</param>
/// <param name="Zone">Zeitzone der Uhrzeiten.</param>
internal sealed record WarehouseListRequest(
    WarehouseListFilter Filter,
    WarehouseScope Scope,
    Guid? DepartmentId,
    string DepartmentName,
    string Printed,
    TimeZoneInfo Zone);

/// <summary>Auftrags- und Etappennummern zu den Bewegungen (über die Positionen, P-L1).</summary>
internal sealed class OrderLabels
{
    private readonly Dictionary<Guid, int> _orders = [];
    private readonly Dictionary<Guid, (int Order, int Task)> _tasks = [];

    /// <summary>Hält Auftrag und Etappe fest.</summary>
    public void Add(Guid orderId, int orderNumber, Guid taskId, int taskNumber)
    {
        if (orderId != Guid.Empty && orderNumber > 0)
        {
            _orders[orderId] = orderNumber;
        }

        if (taskId != Guid.Empty && orderNumber > 0)
        {
            _tasks[taskId] = (orderNumber, taskNumber);
        }
    }

    /// <summary>«300-00001-M2», ohne bekannte Etappe «300-00001», sonst leer.</summary>
    public string Of(Guid? orderId, Guid? taskId)
    {
        if (taskId is { } task && _tasks.TryGetValue(task, out var known))
        {
            return WarehouseListFormat.TaskLabel(known.Order, known.Task);
        }

        return orderId is { } order && _orders.TryGetValue(order, out var number) ? WarehouseListFormat.OrderNumber(number) : string.Empty;
    }
}

/// <summary>Namen und Nummern aus den Ports, je Aufruf in Teilen.</summary>
internal static class WarehouseListLookups
{
    /// <summary>Teilgrösse der Ids für Artikel und Kunden.</summary>
    public const int ChunkSize = 500;

    /// <summary>Teilgrösse der Positionen (Angebot des Auftrags: höchstens 200).</summary>
    public const int PositionChunkSize = 200;

    /// <summary>Die Artikel; ohne Artikelstamm leer.</summary>
    public static async Task<IReadOnlyDictionary<Guid, WarehouseItem>> ItemsAsync(IWarehouseItemCatalog items, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var result = new Dictionary<Guid, WarehouseItem>();
        var wanted = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0 || !items.IsAvailable)
        {
            return result;
        }

        foreach (var chunk in wanted.Chunk(ChunkSize))
        {
            foreach (var item in await items.GetManyAsync(chunk, WarehouseListRules.Language, ct).ConfigureAwait(false))
            {
                result.TryAdd(item.Id, item);
            }
        }

        return result;
    }

    /// <summary>Die Kunden; ohne Port leer.</summary>
    public static async Task<IReadOnlyDictionary<Guid, WarehouseCustomer>> CustomersAsync(IWarehouseNames names, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var result = new Dictionary<Guid, WarehouseCustomer>();
        var wanted = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0 || !names.IsAvailable)
        {
            return result;
        }

        foreach (var chunk in wanted.Chunk(ChunkSize))
        {
            foreach (var customer in await names.GetCustomersAsync(chunk, ct).ConfigureAwait(false))
            {
                result.TryAdd(customer.Id, customer);
            }
        }

        return result;
    }

    /// <summary>Die Benutzer; ohne Port leer.</summary>
    public static async Task<IReadOnlyDictionary<Guid, WarehouseUserName>> UsersAsync(IWarehouseNames names, IEnumerable<Guid> ids, CancellationToken ct)
    {
        var result = new Dictionary<Guid, WarehouseUserName>();
        var wanted = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0 || !names.IsAvailable)
        {
            return result;
        }

        foreach (var user in await names.GetUsersAsync(wanted, ct).ConfigureAwait(false))
        {
            result.TryAdd(user.Id, user);
        }

        return result;
    }

    /// <summary>Auftrags- und Etappennummern der Bewegungen über ihre Positionen; ohne Port leer.</summary>
    public static async Task<OrderLabels> OrdersAsync(IWarehouseOrderGateway orders, IEnumerable<StockMovement> movements, CancellationToken ct)
    {
        var labels = new OrderLabels();
        var positionIds = movements.Select(movement => movement.PositionId).OfType<Guid>().Where(id => id != Guid.Empty).Distinct().ToList();
        if (positionIds.Count == 0 || !orders.IsAvailable)
        {
            return labels;
        }

        foreach (var chunk in positionIds.Chunk(PositionChunkSize))
        {
            foreach (var position in await orders.GetPositionsAsync(chunk, ct).ConfigureAwait(false))
            {
                labels.Add(position.OrderId, position.OrderNumber, position.TaskId, position.TaskNumber);
            }
        }

        return labels;
    }

    /// <summary>Name des Bereichs; leer = «alle Bereiche»; unbekannt «–».</summary>
    public static async Task<string> DepartmentNameAsync(IWarehouseNames names, Guid? departmentId, CancellationToken ct)
    {
        if (departmentId is not { } id)
        {
            return "alle Bereiche";
        }

        if (!names.IsAvailable)
        {
            return "–";
        }

        var departments = await names.GetDepartmentsAsync(ct).ConfigureAwait(false);
        var name = departments.FirstOrDefault(department => department.Id == id)?.Name;
        return string.IsNullOrWhiteSpace(name) ? "–" : name.Trim();
    }

    /// <summary>Kundenname, ersatzweise die Nummer; leer ohne Kunde.</summary>
    public static string Customer(IReadOnlyDictionary<Guid, WarehouseCustomer> customers, Guid? customerId)
    {
        if (customerId is not { } id || !customers.TryGetValue(id, out var customer))
        {
            return string.Empty;
        }

        return string.IsNullOrWhiteSpace(customer.Name) ? customer.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) : customer.Name.Trim();
    }
}

/// <summary>Bereich, Drucklayout und Ausgabe.</summary>
internal static class WarehouseListAccess
{
    /// <summary>
    /// Der wirksame Bereich (R-L05): wer alles sieht, wählt frei (leer = alle); sonst gilt der eigene,
    /// ein anderer wird abgelehnt.
    /// </summary>
    public static Result<Guid?> Department(WarehouseScope scope, Guid? requested)
    {
        ArgumentNullException.ThrowIfNull(scope);
        Guid? wanted = requested is { } id && id != Guid.Empty ? id : null;
        if (scope.SeesAll)
        {
            return Result.Ok(wanted);
        }

        if (wanted is not null && wanted != scope.DepartmentId)
        {
            return Result.Fail<Guid?>(WarehouseErrors.Rule(
                WarehouseListRules.DepartmentNotAllowed,
                "Ohne Administratorrecht lassen sich nur Listen des eigenen Bereichs drucken."));
        }

        return Result.Ok(scope.DepartmentId);
    }

    /// <summary>Bereich des Benutzers (für das Drucklayout); leer ohne.</summary>
    public static async Task<Guid?> UserDepartmentAsync(ICurrentUser user, IWarehouseNames names, CancellationToken ct)
    {
        if (!names.IsAvailable || user.Id is not { } userId || userId.Value == Guid.Empty)
        {
            return null;
        }

        var department = await names.GetUserDepartmentIdAsync(userId.Value, ct).ConfigureAwait(false);
        return department is { } value && value != Guid.Empty ? value : null;
    }

    /// <summary>Das Drucklayout des Bereichs; scheitert das Lesen, erscheint die Liste ohne Briefkopf.</summary>
    public static async Task<WarehousePrintLayout?> LayoutAsync(IWarehousePrintLayoutSource layouts, Guid? departmentId, ILogger logger, CancellationToken ct)
    {
        var layout = await layouts.GetAsync(departmentId, ct).ConfigureAwait(false);
        if (layout.IsSuccess)
        {
            return layout.Value;
        }

        logger.LogWarning(
            "Lager drucken: Das Drucklayout des Bereichs {DepartmentId} liess sich nicht lesen ({Reason}); die Liste erscheint ohne Briefkopf.",
            departmentId,
            string.Join("; ", layout.Errors.Select(error => error.Message)));
        return null;
    }

    /// <summary>Setzt das Layout ein und erzeugt das PDF; ein nicht darstellbares Dokument wird zur Regel.</summary>
    public static async Task<Result<WarehouseListPdf>> RenderAsync(IPdfRenderer renderer, WarehouseListDocument list, WarehousePrintLayout? layout, CancellationToken ct)
    {
        try
        {
            var pdf = await renderer.RenderAsync(WarehouseListLayout.WithLayout(list.Document, layout), ct).ConfigureAwait(false);
            return Result.Ok(new WarehouseListPdf(pdf.Content, list.FileName, pdf.PageCount));
        }
        catch (PrintDocumentException exception)
        {
            return Result.Fail<WarehouseListPdf>(WarehouseErrors.Rule(
                WarehouseListRules.NotPrintable,
                $"Das PDF lässt sich nicht erstellen: {exception.Message} Bitte Zeitraum oder Filter einschränken."));
        }
    }
}

/// <summary>
/// Die Orte eines Bereichs für Lagerjournal und Pfade (R-L05). Eine Seite einer Bewegung gehört zum
/// Bereich, wenn ihr Ort heute unter einem seiner Lagerhäuser liegt. Liegt der Ort unter keinem
/// Lagerhaus (Container oder Liftvan ausserhalb des Lagers), fehlt er im Baum (gelöscht) oder hat die
/// Seite keinen Ort (Übernahme an einem nicht übernommenen Fach), entscheidet der gespeicherte Pfad: Er
/// beginnt mit dem Namen des Lagerhauses zur Zeit der Buchung.
/// </summary>
internal sealed class DepartmentLocations
{
    private readonly LocationTree _tree;
    private readonly HashSet<StorageLocationId> _inside = [];
    private readonly List<string> _warehouseNames;

    /// <summary>Teilt den Baum für den Bereich auf.</summary>
    public DepartmentLocations(LocationTree tree, Guid departmentId)
    {
        ArgumentNullException.ThrowIfNull(tree);
        _tree = tree;
        var outside = new List<StorageLocationId>();
        foreach (var node in tree.Nodes)
        {
            var warehouse = tree.WarehouseOf(node.Id);
            if (warehouse is null)
            {
                outside.Add(node.Id);
            }
            else if (warehouse.DepartmentId == departmentId)
            {
                _inside.Add(node.Id);
            }
        }

        _warehouseNames = tree.ChildrenOf(null)
            .Where(warehouse => warehouse.DepartmentId == departmentId)
            .Select(warehouse => LocationRules.PathElement(warehouse.Kind, warehouse.Name, warehouse.Number))
            .Where(name => name.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        ToRead = [.. _inside, .. outside];
    }

    /// <summary>
    /// Die Orte, deren Bewegungen der Leser liefern muss: unter den Lagerhäusern des Bereichs und ohne
    /// Lagerhaus (deren Zugehörigkeit klärt erst der Pfad).
    /// </summary>
    public IReadOnlyList<StorageLocationId> ToRead { get; }

    /// <summary>Die Namen der Lagerhäuser des Bereichs (erster Teil eines Pfads).</summary>
    public IReadOnlyList<string> WarehouseNames => _warehouseNames;

    /// <summary>Die Seite (Ort und gespeicherter Pfad) gehört zum Bereich.</summary>
    public bool Contains(StorageLocationId? locationId, string? path)
    {
        if (locationId is { } id && _tree.WarehouseOf(id) is not null)
        {
            return _inside.Contains(id);
        }

        var text = path?.Trim() ?? string.Empty;
        return text.Length > 0 && _warehouseNames.Exists(name =>
            string.Equals(text, name, StringComparison.Ordinal) || text.StartsWith(name + "/", StringComparison.Ordinal));
    }

    /// <summary>Quelle oder Ziel der Bewegung gehört zum Bereich.</summary>
    public bool Touches(StockMovement movement)
    {
        ArgumentNullException.ThrowIfNull(movement);
        return Contains(movement.FromLocationId, movement.FromPath) || Contains(movement.ToLocationId, movement.ToPath);
    }
}

/// <summary>Liest Bewegungen des Journals geblättert und begrenzt (je Teil der Orte höchstens 500).</summary>
internal static class WarehouseJournalLoader
{
    /// <summary>Grösste Seite des Lesers.</summary>
    public const int PageSize = 5_000;

    /// <summary>Teilgrösse der Orte je Abfrage.</summary>
    public const int LocationChunkSize = 500;

    /// <summary>
    /// Die Bewegungen zum Filter, ohne Doppel, nach Valuta, Buchungszeit und Zeile. Mit Orten (Bereich)
    /// je Teil zu 500 eine Suche. Die Namen der Lagerhäuser des Bereichs (<paramref name="warehouseNames"/>)
    /// gehen mit der ersten Suche mit (ODER zum Ort: gespeicherter Pfad im Lagerhaus), weitere Namen über
    /// <see cref="StockMovementFilter.MaxWarehouseNames"/> hinaus in eigenen Suchen; ist die Liste der
    /// Orte leer, wird einmal nur mit den Namen gesucht. Orte leer und keine Namen = keine Bewegung.
    /// Mehr als <paramref name="cap"/> Bewegungen → Regel <c>warehouse.list.too_many_rows</c>; liest die
    /// Liste mehr Bewegungen, als sie Zeilen hat (<paramref name="maxListRows"/>, z. B. Artikelgruppe oder
    /// Bereich danach), nennt die Meldung beide Grenzen.
    /// </summary>
    public static async Task<Result<List<StockMovement>>> LoadAsync(
        IStockJournalReader journal,
        StockMovementFilter filter,
        IReadOnlyList<StorageLocationId>? locations,
        IReadOnlyList<string>? warehouseNames,
        int cap,
        int maxListRows,
        CancellationToken ct)
    {
        var found = new Dictionary<StockMovementId, StockMovement>();
        var tooMany = cap == maxListRows
            ? WarehouseErrors.ListTooManyRows(maxListRows)
            : WarehouseErrors.Rule(
                WarehouseRuleNames.ListTooManyRows,
                $"Im Zeitraum liegen mehr als {cap} Bewegungen; die Liste hat höchstens {maxListRows} Zeilen. Bitte Zeitraum oder Filter einschränken.");
        if (locations is null)
        {
            var loaded = await PagesAsync(journal, filter, cap, found, tooMany, ct).ConfigureAwait(false);
            if (loaded.IsFailed)
            {
                return loaded;
            }
        }
        else
        {
            foreach (var search in Searches(filter, locations, warehouseNames))
            {
                var loaded = await PagesAsync(journal, search, cap, found, tooMany, ct).ConfigureAwait(false);
                if (loaded.IsFailed)
                {
                    return loaded;
                }
            }
        }

        return Result.Ok(found.Values
            .OrderBy(movement => movement.ValueDate)
            .ThenBy(movement => movement.BookedAt)
            .ThenBy(movement => movement.LineNumber)
            .ThenBy(movement => movement.Id.Value)
            .ToList());
    }

    /// <summary>
    /// Die Suchen eines Bereichs: je Teil der Orte eine; die Namen der Lagerhäuser (je Teil höchstens
    /// <see cref="StockMovementFilter.MaxWarehouseNames"/>) hängen an den ersten Suchen oder stehen allein.
    /// </summary>
    internal static IReadOnlyList<StockMovementFilter> Searches(
        StockMovementFilter filter,
        IReadOnlyList<StorageLocationId> locations,
        IReadOnlyList<string>? warehouseNames)
    {
        var locationChunks = locations.Distinct().Chunk(LocationChunkSize).ToList();
        var nameChunks = (warehouseNames ?? [])
            .Where(name => !string.IsNullOrEmpty(name))
            .Distinct(StringComparer.Ordinal)
            .Chunk(StockMovementFilter.MaxWarehouseNames)
            .ToList();
        var searches = new List<StockMovementFilter>();
        for (var index = 0; index < Math.Max(locationChunks.Count, nameChunks.Count); index++)
        {
            searches.Add(filter with
            {
                LocationIds = index < locationChunks.Count ? locationChunks[index] : [],
                WarehouseNames = index < nameChunks.Count ? nameChunks[index] : null,
            });
        }

        return searches;
    }

    private static async Task<Result> PagesAsync(
        IStockJournalReader journal,
        StockMovementFilter filter,
        int cap,
        Dictionary<StockMovementId, StockMovement> found,
        IError tooMany,
        CancellationToken ct)
    {
        var skip = 0;
        while (true)
        {
            var (items, total) = await journal.SearchAsync(filter, skip, Math.Min(PageSize, Math.Max(1, cap)), ct).ConfigureAwait(false);
            if (total > cap)
            {
                return Result.Fail(tooMany);
            }

            foreach (var movement in items)
            {
                found.TryAdd(movement.Id, movement);
            }

            if (found.Count > cap)
            {
                return Result.Fail(tooMany);
            }

            skip += items.Count;
            if (items.Count == 0 || skip >= total)
            {
                return Result.Ok();
            }
        }
    }
}
