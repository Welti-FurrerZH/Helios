using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Inventory;

/// <summary>
/// Regelnamen der Inventur (Paket LN) zusätzlich zu den Regeln des Laufs
/// (<c>WarehouseRuleNames.Inventory*</c>, R-L40 bis R-L45).
/// </summary>
public static class InventoryRuleNames
{
    /// <summary>R-L46: Der Lauf gehört zu einem anderen Bereich.</summary>
    public const string NotVisible = "warehouse.inventory.not_visible";

    /// <summary>
    /// R-L41, R-L43: Gezählt und korrigiert wird an einem Fach, Container oder Liftvan in einem Lagerhaus des
    /// Bereichs des Laufs.
    /// </summary>
    public const string LocationInvalid = "warehouse.inventory.location_invalid";

    /// <summary>Mehr Korrekturen oder Zählungen in einem Aufruf als erlaubt.</summary>
    public const string TooManyRows = "warehouse.inventory.too_many_rows";

    /// <summary>Ort und Artikel kommen in den Korrekturen mehrfach vor.</summary>
    public const string CorrectionDuplicate = "warehouse.inventory.correction_duplicate";

    /// <summary>
    /// Ein Lauf aus dem Altsystem ist Historie (Reg. C-088): ansehen und Bezeichnung ändern, sonst nichts – keine
    /// Zählung, kein Löschen, kein Komprimieren, kein Verbuchen.
    /// </summary>
    public const string HistoryReadOnly = "warehouse.inventory.history_read_only";
}

/// <summary>Texte der Inventur (Listen 1376 und 1137 des Originals, Beschreibung der Korrekturbewegungen).</summary>
public static class InventoryTexts
{
    /// <summary>Beschreibung der Korrekturbewegung «einlagern» (R-L44, Wortlaut des Originals).</summary>
    public const string StoreCorrection = "Korrektur Einlagerung nach Inventur";

    /// <summary>Beschreibung der Korrekturbewegung «auslagern» (R-L44, Wortlaut des Originals).</summary>
    public const string RemoveCorrection = "Korrektur Auslagerung nach Inventur";

    /// <summary>Name eines Artikels, den der Artikelstamm nicht liefert.</summary>
    public const string UnknownItem = "(Artikel unbekannt)";

    /// <summary>«Lagerort» eines Orts, den es nicht mehr gibt (gelöscht) oder der in Altdaten fehlt.</summary>
    public const string MissingLocation = "(Ort nicht mehr vorhanden)";

    /// <summary>Status eines Laufs, einer Inventurzeile oder einer Zählung (Liste 1376).</summary>
    public static string Status(int status) => status switch
    {
        1 => "erfasst",
        2 => "komprimiert, vorbereitet für Verbuchung",
        3 => "verbucht",
        4 => "Abgeschlossen ohne Verbuchung",
        _ => string.Empty,
    };

    /// <summary>Art der Korrekturbewegung (Liste 1137); leer ohne.</summary>
    public static string MoveKind(StockMovementKind? kind) => kind switch
    {
        StockMovementKind.Inbound => "Einlagerung",
        StockMovementKind.Outbound => "Auslagerung",
        _ => string.Empty,
    };
}

/// <summary>Grenzen der Inventur.</summary>
public static class InventoryLimits
{
    /// <summary>Seitengrösse ohne Angabe.</summary>
    public const int DefaultPageSize = 50;

    /// <summary>Höchste Seitengrösse der Listen.</summary>
    public const int MaxPageSize = 200;

    /// <summary>Höchste Seitennummer (schützt die Rechnung des Versatzes).</summary>
    public const int MaxPage = 100_000;

    /// <summary>Höchstens so viele Korrekturen je Verbuchung (gebucht in Teilen zu 200 Zeilen).</summary>
    public const int MaxCorrections = 2_000;

    /// <summary>Höchstens so viele Zählungen je Aufruf von <see cref="IInventoryCountWriter"/>.</summary>
    public const int MaxCountsPerCall = 200;
}

/// <summary>Ein geladener Lauf mit dem Sichtbereich des Benutzers.</summary>
internal sealed record LoadedRun(InventoryRun Run, WarehouseScope Scope);

/// <summary>Zeile des Vergleichs mit dem, was die Anwendung dazu weiss.</summary>
/// <param name="Row">Die Zeile nach <see cref="InventoryComparison"/>.</param>
/// <param name="Line">Die Inventurzeile; leer bei «nicht gezählt».</param>
/// <param name="IsUsable">Der Ort ist ein Fach, Container oder Liftvan in einem Lagerhaus des Bereichs des Laufs.</param>
internal sealed record ComparisonEntry(ComparisonRow Row, InventoryLine? Line, bool IsUsable)
{
    /// <summary>Die Zeile ist verbucht.</summary>
    public bool IsBooked => Line is { IsBooked: true };
}

/// <summary>Gemeinsames der Inventur (Paket LN): Laden mit Recht und Bereich, Vergleich, begrenzte Lesezugriffe.</summary>
internal static class InventorySupport
{
    /// <summary>Sprache der Artikelbezeichnungen (wie die übrigen Masken des Lagers).</summary>
    public const string Language = "de";

    /// <summary>Höchstens so viele Orte bzw. Artikel je Aufruf eines Repositorys oder Ports.</summary>
    public const int ChunkSize = 500;

    /// <summary>Gleichzeitige Änderung (Versionsmarke).</summary>
    public static ConflictError Changed() =>
        new("Die Inventur wurde inzwischen von jemand anderem geändert. Bitte neu laden.");

    /// <summary>Der Bestand hat sich seit der Anzeige des Vergleichs geändert.</summary>
    /// <param name="row">Bezeichnung der Zeile (<see cref="RowLabel"/>).</param>
    public static ConflictError StockChanged(string row) =>
        new($"{row}: Die «Menge an Lager» hat sich seit der Anzeige geändert. Bitte aktualisieren und die Korrektur prüfen.");

    /// <summary>
    /// Die gezählte Menge hat sich seit der Anzeige des Vergleichs geändert: Jemand hat Zählungen erfasst und erneut
    /// komprimiert. Die Versionsmarke des Laufs merkt das nicht (siehe <see cref="MarkChanged"/>).
    /// </summary>
    /// <param name="row">Bezeichnung der Zeile (<see cref="RowLabel"/>).</param>
    public static ConflictError CountChanged(string row) =>
        new($"{row}: Die «Menge Inventar» hat sich seit der Anzeige geändert (neue Zählungen wurden komprimiert). Bitte aktualisieren und die Korrektur prüfen.");

    /// <summary>
    /// Bezeichnung einer Zeile des Vergleichs in einer Meldung: Stelle in der Anfrage (ab 1), Artikel und Lagerort.
    /// Die Tabelle der Maske hat keine Zeilennummern; Artikel und Ort machen die Zeile dort auffindbar.
    /// </summary>
    public static string RowLabel(int number, string itemName, string locationPath) =>
        $"Zeile {number} («{itemName}», {locationPath})";

    /// <summary>Fehler aus einer Regel der Domäne (mit Regelname), der die Zeile des Vergleichs nennt.</summary>
    public static BusinessRuleError FromException(DomainException exception, string row)
    {
        var error = new BusinessRuleError(exception.Code, $"{row}: {exception.Message}");
        if (exception is BusinessRuleViolationException { Rule.Length: > 0 } violation)
        {
            error.WithMetadata(BusinessRuleError.RuleMetadataKey, violation.Rule);
        }

        return error;
    }

    /// <summary>
    /// Ein Lauf aus dem Altsystem ist Historie (Reg. C-088). Alle sechs übernommenen Läufe (2012 bis 2019) stehen im
    /// Status 1 «erfasst»; ohne diese Sperre liesse sich dort zählen, komprimieren und mit der Valuta des alten
    /// Inventurdatums verbuchen – vor dem Beginn des übernommenen Lagerjournals (2020).
    /// </summary>
    public static bool IsHistory(InventoryRun run) => run.LegacyId is not null;

    /// <summary>Ablehnung jeder Änderung eines Laufs aus dem Altsystem ausser der Bezeichnung.</summary>
    public static BusinessRuleError History() =>
        WarehouseErrors.Rule(
            InventoryRuleNames.HistoryReadOnly,
            "Diese Inventur stammt aus dem Altsystem und lässt sich nur ansehen; nur die Bezeichnung lässt sich ändern.");

    /// <summary>R-L46: Nicht-Administratoren mit Bereich sehen nur die Läufe ihres Bereichs.</summary>
    public static bool CanSee(WarehouseScope scope, InventoryRun run) =>
        scope.SeesAll || run.DepartmentId == scope.DepartmentId;

    /// <summary>Lädt den Lauf (verfolgt, mit Zählungen und Zeilen) nach Recht und Bereich.</summary>
    public static async Task<Result<LoadedRun>> LoadAsync(
        IInventoryRunRepository runs,
        IWarehouseNames names,
        ICurrentUser currentUser,
        string permission,
        Guid id,
        CancellationToken cancellationToken)
    {
        var allowed = WarehousePermissions.EnsurePermission(currentUser, permission);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var run = await runs.GetAsync(InventoryRunId.From(id), cancellationToken).ConfigureAwait(false);
        if (run is null)
        {
            return Result.Fail(WarehouseErrors.InventoryRunNotFound(id));
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        if (!CanSee(scope, run))
        {
            return Result.Fail(WarehouseErrors.Rule(InventoryRuleNames.NotVisible, "Diese Inventur gehört zu einem anderen Bereich."));
        }

        return Result.Ok(new LoadedRun(run, scope));
    }

    /// <summary>
    /// Meldet dem Repository den geänderten Lauf über <c>Touch</c>: Zählungen und Zeilen ändern die Zeile des Laufs
    /// nicht, die Versionsmarke wechselt trotzdem. Das Verbuchen sichert jede Korrektur zusätzlich über die
    /// angezeigte «Menge Inventar» (<see cref="CountChanged"/>).
    /// </summary>
    public static void MarkChanged(IInventoryRunRepository runs, InventoryRun run) => runs.Touch(run);

    /// <summary>
    /// R-L41, R-L43: Ort der Inventur ist ein Fach, Container oder Liftvan in einem Lagerhaus des Bereichs des Laufs
    /// (ein Lauf ohne Bereich: jedes Lagerhaus). Das Original nahm nur Fächer und den Bereich der ersten Zeile (F-L18).
    /// </summary>
    public static bool IsUsable(LocationTree tree, InventoryRun run, StorageLocationId locationId)
    {
        var node = tree.Find(locationId);
        if (node is null || !node.IsStockLocation)
        {
            return false;
        }

        var warehouse = tree.WarehouseOf(locationId);
        return warehouse is not null && (run.DepartmentId is null || warehouse.DepartmentId == run.DepartmentId);
    }

    /// <summary>Pfad des Orts (R-L10); ein Ort, den es nicht mehr gibt, heisst so.</summary>
    public static string PathOf(LocationTree tree, StorageLocationId? locationId)
    {
        if (locationId is not { IsEmpty: false } id || tree.Find(id) is null)
        {
            return InventoryTexts.MissingLocation;
        }

        var path = tree.PathOf(id);
        return path.Length > 0 ? path : InventoryTexts.MissingLocation;
    }

    /// <summary>Die Artikel nach Id, in Teilen zu <see cref="ChunkSize"/>; leer ohne Artikelstamm.</summary>
    public static async Task<IReadOnlyDictionary<Guid, WarehouseItem>> ItemsAsync(
        IWarehouseItemCatalog items,
        IEnumerable<Guid> itemIds,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, WarehouseItem>();
        if (!items.IsAvailable)
        {
            return result;
        }

        foreach (var chunk in itemIds.Where(id => id != Guid.Empty).Distinct().Chunk(ChunkSize))
        {
            foreach (var item in await items.GetManyAsync(chunk, Language, cancellationToken).ConfigureAwait(false))
            {
                result.TryAdd(item.Id, item);
            }
        }

        return result;
    }

    /// <summary>Bezeichnung des Artikels; unbekannt heisst so, ohne Artikel (Altdaten) leer.</summary>
    public static string ItemName(IReadOnlyDictionary<Guid, WarehouseItem> items, Guid? itemId)
    {
        if (itemId is not { } id || id == Guid.Empty)
        {
            return string.Empty;
        }

        return items.TryGetValue(id, out var item) && !string.IsNullOrWhiteSpace(item.Name)
            ? item.Name.Trim()
            : InventoryTexts.UnknownItem;
    }

    /// <summary>Name des Bereichs; leer ohne Bereich oder unbekannt.</summary>
    public static async Task<IReadOnlyDictionary<Guid, string>> DepartmentNamesAsync(IWarehouseNames names, CancellationToken cancellationToken)
    {
        if (!names.IsAvailable)
        {
            return new Dictionary<Guid, string>();
        }

        var departments = await names.GetDepartmentsAsync(cancellationToken).ConfigureAwait(false);
        return departments
            .GroupBy(department => department.Id)
            .ToDictionary(group => group.Key, group => group.First().Name.Trim());
    }

    /// <summary>
    /// R-L43: je Inventurzeile gezählte und heutige Menge, im Status 2 dazu jeder Bestand an einem gezählten Ort ohne
    /// Zählung («nicht gezählt»). Ein abgeschlossener Lauf und ein Lauf aus dem Altsystem zeigen nur, was beim
    /// Verbuchen festgehalten wurde; der heutige Bestand wird dann nicht gelesen. Bestände an den Orten in Teilen
    /// zu <see cref="ChunkSize"/>.
    /// </summary>
    public static async Task<IReadOnlyList<ComparisonEntry>> CompareAsync(
        InventoryRun run,
        LocationTree tree,
        IStockRepository stock,
        CancellationToken cancellationToken)
    {
        var balances = new List<StockBalance>();
        var frozen = run.IsClosed || IsHistory(run);
        if (!frozen)
        {
            var locationIds = run.Lines
                .Select(line => line.LocationId)
                .Distinct()
                .Where(id => tree.Find(id) is not null)
                .ToList();
            foreach (var chunk in locationIds.Chunk(ChunkSize))
            {
                balances.AddRange(await stock.ListAtAsync(chunk, cancellationToken).ConfigureAwait(false));
            }
        }

        var lines = run.Lines.ToDictionary(line => line.Id);
        var withUncounted = run.Status == InventoryStatus.Compressed && !frozen;
        var entries = new List<ComparisonEntry>();
        foreach (var row in InventoryComparison.Build(run.Lines, balances))
        {
            var usable = IsUsable(tree, run, row.LocationId);
            if (row.IsUncounted && !(withUncounted && usable))
            {
                continue;
            }

            entries.Add(new ComparisonEntry(row, row.LineId is { } lineId ? lines.GetValueOrDefault(lineId) : null, usable));
        }

        return entries;
    }

    /// <summary>Versatz einer Seite.</summary>
    public static int Skip(int page, int pageSize) => (page - 1) * pageSize;
}
