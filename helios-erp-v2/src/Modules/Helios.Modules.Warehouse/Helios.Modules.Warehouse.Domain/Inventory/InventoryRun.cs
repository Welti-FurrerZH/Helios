using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Warehouse.Domain.Inventory;

/// <summary>
/// Inventurlauf (Tabelle <c>warehouse.inventory_runs</c> mit Zählungen und Inventurzeilen; Altsystem
/// <c>tblWarehouseInventory</c>; Entwurf «Lager» 3.4, R-L40 bis R-L45).
/// </summary>
/// <remarks>
/// Status 1 → 2 (Komprimieren) → 3 (Verbuchen); 2 → 2 (erneut komprimieren, F-L23); 4 nur aus Altdaten.
/// Ab 3 unveränderlich ausser der Bezeichnung (3.6). Ein neuer Lauf beginnt im Status 1 mit dem
/// Datum der Anlage (im Original Status 0 und 1.1.1900, F-L20). Verbucht wird in einem Schritt
/// (F-L24).
/// </remarks>
public sealed class InventoryRun : AuditableEntity<InventoryRunId>
{
    private readonly List<InventoryCount> _counts = [];
    private readonly List<InventoryLine> _lines = [];

    private InventoryRun(InventoryRunId id, int number, string name, DateOnly date, InventoryStatus status, Guid? departmentId, Guid? userId, int? legacyId)
        : base(id)
    {
        Number = number;
        Name = name;
        InventoryDate = date;
        Status = status;
        DepartmentId = departmentId;
        CreatedByUserId = userId;
        LegacyId = legacyId;
    }

    private InventoryRun()
    {
    }

    /// <summary>«Inventar ID», eindeutig je Mandant.</summary>
    public int Number { get; private set; }

    /// <summary>Bezeichnung.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Datum der Inventur (Valuta der Korrekturen, R-L44).</summary>
    public DateOnly InventoryDate { get; private set; }

    public InventoryStatus Status { get; private set; }

    /// <summary>Bereich des Laufs (R-L40, R-L43).</summary>
    public Guid? DepartmentId { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    /// <summary>Altsystem <c>intWarehouseInventoryID</c>; nur übernommene Läufe.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Die Zählungen.</summary>
    public IReadOnlyList<InventoryCount> Counts => _counts;

    /// <summary>Die Inventurzeilen.</summary>
    public IReadOnlyList<InventoryLine> Lines => _lines;

    /// <summary>Verbucht oder abgeschlossen: nur die Bezeichnung lässt sich ändern.</summary>
    public bool IsClosed => Status is InventoryStatus.Booked or InventoryStatus.ClosedWithoutBooking;

    /// <summary>Neuer Lauf (R-L40): Status 1, Bereich und Datum vom Aufrufer (Bereich des Benutzers, heute).</summary>
    public static InventoryRun Create(InventoryRunId id, int number, string name, DateOnly date, Guid? departmentId, Guid? userId)
    {
        RequireId(id);
        RequireNumber(number);
        return new InventoryRun(id, number, RequireName(name), date, InventoryStatus.Captured, NonEmpty(departmentId), NonEmpty(userId), null);
    }

    /// <summary>Übernimmt einen Lauf aus dem Altsystem (Entwurf «Lager» 7).</summary>
    public static InventoryRun Import(InventoryRunId id, int number, string name, DateOnly date, InventoryStatus status, Guid? departmentId, Guid? userId, int legacyId)
    {
        RequireId(id);
        RequireNumber(number);
        if (!Enum.IsDefined(status))
        {
            throw new ArgumentOutOfRangeException(nameof(status), status, "Unbekannter Status der Inventur.");
        }

        return new InventoryRun(
            id,
            number,
            WarehouseValues.Truncate(name, WarehouseValues.InventoryNameMaxLength),
            date,
            status,
            NonEmpty(departmentId),
            NonEmpty(userId),
            legacyId);
    }

    /// <summary>«Bezeichnung ändern», jederzeit (R-L45).</summary>
    public void Rename(string name) => Name = RequireName(name);

    /// <summary>
    /// Neue Zählung (R-L41): Ort, Artikel und Menge ab 0 Pflicht, solange der Lauf nicht verbucht ist;
    /// eine Seriennummer zählt je Lauf einmal. Aus der Übernahme ohne diese Prüfungen (nur die
    /// Seriennummer bleibt eindeutig, die Datenbank verlangt es).
    /// </summary>
    public InventoryCount AddCount(
        StorageLocationId? locationId,
        Guid? itemId,
        decimal quantity,
        string serialNumber,
        Guid? userId,
        InventoryCountOrigin origin,
        DateTimeOffset at,
        int? legacyId = null,
        string countedByName = "",
        int status = 1)
    {
        if (!Enum.IsDefined(origin))
        {
            throw new ArgumentOutOfRangeException(nameof(origin), origin, "Unbekannte Herkunft der Zählung.");
        }

        var imported = origin == InventoryCountOrigin.Migration;
        var location = locationId is { IsEmpty: false } id ? id : (StorageLocationId?)null;
        var item = NonEmpty(itemId);
        if (imported)
        {
            if (status is < 1 or > 3)
            {
                throw new ArgumentOutOfRangeException(nameof(status), status, "Status einer Zählung ist 1, 2 oder 3.");
            }
        }
        else
        {
            if (status != 1)
            {
                throw new ArgumentOutOfRangeException(nameof(status), status, "Neue Zählungen beginnen im Status 1.");
            }

            RequireOpen();
            if (location is null || item is null || quantity < 0m || quantity > WarehouseValues.MaxQuantity || !WarehouseValues.HasValidScale(quantity))
            {
                throw new BusinessRuleViolationException(
                    WarehouseRuleNames.InventoryCountInvalid,
                    "Eine Zählung braucht Ort, Artikel und eine Menge ab 0 mit höchstens zwei Nachkommastellen.");
            }
        }

        var serial = WarehouseValues.Truncate(serialNumber, WarehouseValues.SerialNumberMaxLength);
        if (serial.Length > 0 && _counts.Exists(count => string.Equals(count.SerialNumber, serial, StringComparison.OrdinalIgnoreCase)))
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.InventorySerialDuplicate,
                $"Die Seriennummer «{serial}» ist in dieser Inventur schon gezählt.");
        }

        var countEntry = new InventoryCount(
            Id,
            location,
            item,
            serial,
            quantity,
            status,
            NonEmpty(userId),
            WarehouseValues.Truncate(countedByName, WarehouseValues.UserNameMaxLength),
            at,
            origin,
            legacyId);
        _counts.Add(countEntry);
        return countEntry;
    }

    /// <summary>Löscht eine Zählung im Status 1 (R-L41).</summary>
    public void RemoveCount(Guid countId)
    {
        var count = _counts.Find(entry => entry.Id == countId)
            ?? throw new BusinessRuleViolationException(WarehouseRuleNames.InventoryCountNotFound, "Die Zählung gehört nicht zu dieser Inventur.");
        if (count.Status != 1 || IsClosed)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.InventoryCountNotRemovable, "Nur erfasste, noch nicht komprimierte Zählungen lassen sich löschen.");
        }

        _counts.Remove(count);
    }

    /// <summary>
    /// Komprimieren (R-L42): Zählungen im Status 1 mit Ort und Artikel je Ort und Artikel summiert in
    /// eine Inventurzeile; eine bestehende Zeile desselben Orts und Artikels wird erhöht. Wiederholbar,
    /// solange der Lauf nicht verbucht ist (F-L23).
    /// </summary>
    /// <returns>Die neuen oder erhöhten Zeilen.</returns>
    public IReadOnlyList<InventoryLine> Compress()
    {
        RequireOpen();
        var pending = _counts.Where(count => count.IsCompressible).ToList();
        if (pending.Count == 0)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.InventoryNothingToCompress, "Es gibt keine erfassten Zählungen zum Komprimieren.");
        }

        var touched = new List<InventoryLine>();
        foreach (var group in pending.GroupBy(count => (Location: count.LocationId!.Value, Item: count.ItemId!.Value)))
        {
            var total = group.Sum(count => count.Quantity);
            var line = FindLine(group.Key.Location, group.Key.Item);
            if (line is null)
            {
                line = new InventoryLine(Id, group.Key.Location, group.Key.Item, total);
                _lines.Add(line);
            }
            else
            {
                line.Increase(total);
            }

            foreach (var count in group)
            {
                count.CompressInto(line.Id);
            }

            touched.Add(line);
        }

        Status = InventoryStatus.Compressed;
        return touched;
    }

    /// <summary>
    /// Zeile für einen Bestand ohne Zählung (R-L43 «nicht gezählt», gezählt 0), damit eine Korrektur
    /// verbucht werden kann. Nur im Status 2.
    /// </summary>
    public InventoryLine AddUncountedLine(StorageLocationId locationId, Guid itemId)
    {
        RequireOpen();
        if (Status != InventoryStatus.Compressed)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.InventoryNotCompressed, "Die Inventur ist noch nicht komprimiert.");
        }

        if (locationId.IsEmpty || itemId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.InventoryCountInvalid, "Eine Inventurzeile braucht Ort und Artikel.");
        }

        if (FindLine(locationId, itemId) is not null)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.InventoryLineExists, "Für diesen Ort und Artikel besteht schon eine Inventurzeile.");
        }

        var line = new InventoryLine(Id, locationId, itemId, 0m);
        _lines.Add(line);
        return line;
    }

    /// <summary>Übernimmt eine Inventurzeile aus dem Altsystem (Entwurf «Lager» 7).</summary>
    public InventoryLine ImportLine(
        StorageLocationId locationId,
        Guid itemId,
        decimal countedQuantity,
        int status,
        StockMovementKind? moveKind,
        decimal? systemQuantity,
        decimal? correctedQuantity,
        StockMovementId? movementId,
        int legacyId)
    {
        if (locationId.IsEmpty || itemId == Guid.Empty)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.InventoryCountInvalid, "Eine Inventurzeile braucht Ort und Artikel.");
        }

        if (status is not (2 or 3))
        {
            throw new ArgumentOutOfRangeException(nameof(status), status, "Status einer Inventurzeile ist 2 oder 3.");
        }

        if (FindLine(locationId, itemId) is not null)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.InventoryLineExists, "Für diesen Ort und Artikel besteht schon eine Inventurzeile.");
        }

        var line = new InventoryLine(Id, locationId, itemId, countedQuantity, legacyId);
        line.Restore(status, moveKind, systemQuantity, correctedQuantity, movementId);
        _lines.Add(line);
        return line;
    }

    /// <summary>
    /// Verbuchen (R-L44) in einem Schritt (F-L24): nur im Status 2 und ohne noch nicht komprimierte
    /// Zählungen; jede Zeile mit gesetzter Korrektur → 3 mit festgehaltenen Werten, ihre Zählungen → 3,
    /// der Lauf → 3. Die Bewegungen bucht der Aufrufer über <c>IStockBookingService</c>.
    /// </summary>
    public void MarkBooked(IReadOnlyList<InventoryLineBooking> bookings)
    {
        ArgumentNullException.ThrowIfNull(bookings);
        if (IsClosed)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.InventoryClosed, "Die Inventur ist schon verbucht.");
        }

        if (Status != InventoryStatus.Compressed)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.InventoryNotCompressed, "Die Inventur ist noch nicht komprimiert.");
        }

        if (_counts.Exists(count => count.IsCompressible))
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.InventoryUncompressedCounts, "Es bestehen noch nicht komprimierte Zählungen; bitte zuerst komprimieren.");
        }

        if (bookings.Count == 0)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.InventoryNothingToBook, "Ohne gesetzte Korrektur gibt es nichts zu verbuchen.");
        }

        var targets = new List<(InventoryLine Line, InventoryLineBooking Booking)>(bookings.Count);
        var seen = new HashSet<Guid>();
        foreach (var booking in bookings)
        {
            ArgumentNullException.ThrowIfNull(booking);
            if (!seen.Add(booking.LineId))
            {
                throw new ArgumentException("Eine Inventurzeile kommt mehrfach vor.", nameof(bookings));
            }

            var line = _lines.Find(entry => entry.Id == booking.LineId)
                ?? throw new BusinessRuleViolationException(WarehouseRuleNames.InventoryLineNotFound, "Die Inventurzeile gehört nicht zu dieser Inventur.");
            if (booking.CorrectedQuantity < 0m)
            {
                throw new BusinessRuleViolationException(WarehouseRuleNames.InventoryCorrectionNegative, "Die effektive Lagermenge darf nicht negativ sein.");
            }

            targets.Add((line, booking));
        }

        foreach (var (line, booking) in targets)
        {
            line.Book(booking);
            foreach (var count in _counts.Where(count => count.LineId == line.Id))
            {
                count.MarkBooked();
            }
        }

        Status = InventoryStatus.Booked;
    }

    private InventoryLine? FindLine(StorageLocationId locationId, Guid itemId) =>
        _lines.Find(line => line.LocationId == locationId && line.ItemId == itemId);

    private void RequireOpen()
    {
        if (IsClosed)
        {
            throw new BusinessRuleViolationException(WarehouseRuleNames.InventoryClosed, "Die Inventur ist verbucht; nur die Bezeichnung lässt sich ändern.");
        }
    }

    private static string RequireName(string? name)
    {
        var clean = WarehouseValues.Clean(name);
        if (clean.Length == 0 || clean.Length > WarehouseValues.InventoryNameMaxLength)
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.InventoryNameRequired,
                $"Die Bezeichnung ist Pflicht und hat höchstens {WarehouseValues.InventoryNameMaxLength} Zeichen.");
        }

        return clean;
    }

    private static void RequireId(InventoryRunId id)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Ein Inventurlauf braucht eine Id.", nameof(id));
        }
    }

    private static void RequireNumber(int number)
    {
        if (number < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(number), number, "Die Nummer einer Inventur ist grösser als 0.");
        }
    }

    private static Guid? NonEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;
}
