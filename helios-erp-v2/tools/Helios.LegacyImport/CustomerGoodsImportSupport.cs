using System.Globalization;
using System.Text;
using System.Text.Json;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Microsoft.EntityFrameworkCore;

namespace Helios.LegacyImport;

// Teile der Übernahme des Kundenlagers (Paket KV; Entwurf Kundenlager, Abschnitt 7 und 8.7): Zeilenklassen
// mit Spaltenprüfung, Aufbau von FineArtDetails, Plan der Belegung und der Ablauf ohne Datenbank. Der Befehl
// mit den Abfragen steht in CustomerGoodsImport.cs.

/// <summary>Eine Zeile aus <c>tblCustRentGoods</c>, wie sie <c>exports/customer-goods.tblCustRentGoods.sql</c> liefert.</summary>
public sealed class LegacyGoodRow : IOrderLegacyRow
{
    public const string IdColumn = "intCustGoodsID";

    public const string FileName = "tblCustRentGoods.json";

    /// <summary>Alle Spalten der Abfrage (Entwurf 7.2); fehlt eine, stammt die Datei nicht aus diesem Export.</summary>
    public static IReadOnlyList<string> Columns { get; } =
    [
        IdColumn, "intRentAccountDID", "intMappingID", "intStatus", "intCustomerID", "intCustomsID", "intUniqueNo", "intLabelNo",
        "strDescription", "strRemarks", "decQty", "decQtyReturned", "strOwner", "strArtist", "strObjectTitle", "intObjectType",
        "intFinishingType", "decValue", "decValueCustom", "intCurrencyID", "IsInsuranceInternal", "decHeight", "decWidth", "decDepth",
        "strCustomerRef", "strTransportRef", "strOldStockNo", "strOldLabelNo", "strPackageType", "strCreationYear", "strOldMeasure",
        "strFinishingType", "dtmDateEntered", "strCustomsNoIN", "strCustomsNoOUT", "decWeight", "intCountryIDIN", "intCountryIDOUT",
        "intOrderTaskID", "strCustomOfficeIN", "strCustomOfficeOUT", "dtmCustomsNoIN", "dtmCustomsNoOUT", "IsSwissExportGoods",
        "decWeightNet", "strReserve1", "strReserve2", "strReserve3", "strReserve4", "strReserve5", "intOZLorZFL", "dtmOZLZFLvalDate",
        "intCompanyID", "dbStatus", "intCreatedBy", "strCreatedByName", "dtmCreatedDate", "intUpdatedBy", "strUpdatedByName",
        "dtmUpdatedDate",
    ];

    /// <summary>
    /// Fine-Art- und Zollfelder (Entwurf 3.6: <c>strArtist</c> … <c>dtmOZLZFLvalDate</c>, <c>intStatus</c>,
    /// <c>intOrderTaskID</c>, <c>intCustomsID</c>, <c>strReserve1-5</c>) ohne die übernommenen
    /// <c>dtmDateEntered</c> und <c>decWeightNet</c>.
    /// </summary>
    public static IReadOnlyList<string> FineArtColumns { get; } =
    [
        "intStatus", "intCustomsID", "strArtist", "strObjectTitle", "intObjectType", "intFinishingType", "decValue", "decValueCustom",
        "intCurrencyID", "IsInsuranceInternal", "decHeight", "decWidth", "decDepth", "strCustomerRef", "strTransportRef", "strOldStockNo",
        "strOldLabelNo", "strPackageType", "strCreationYear", "strOldMeasure", "strFinishingType", "strCustomsNoIN", "strCustomsNoOUT",
        "decWeight", "intCountryIDIN", "intCountryIDOUT", "intOrderTaskID", "strCustomOfficeIN", "strCustomOfficeOUT", "dtmCustomsNoIN",
        "dtmCustomsNoOUT", "IsSwissExportGoods", "strReserve1", "strReserve2", "strReserve3", "strReserve4", "strReserve5", "intOZLorZFL",
        "dtmOZLZFLvalDate",
    ];

    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary><c>intRentAccountDID</c>; 0 = keine (auch bei NULL, dann <see cref="IsLineNull"/>).</summary>
    public int LineId { get; init; }

    public bool IsLineNull { get; init; }

    /// <summary><c>intMappingID</c>: Lagerort; 0 = nicht an Lager.</summary>
    public int MappingId { get; init; }

    /// <summary><c>intStatus</c>: für Firma 1 ohne Bedeutung, ausser 1/3 bei leerem Lagerort (F-KL-04).</summary>
    public int Status { get; init; }

    public int CustomerId { get; init; }

    /// <summary><c>intCustomsID</c>: Zollpapier; 0 = keines (auch bei NULL, dann <see cref="IsCustomsNull"/>).</summary>
    public int CustomsId { get; init; }

    public bool IsCustomsNull { get; init; }

    public int UniqueNumber { get; init; }

    public int? LabelNumber { get; init; }

    public int ObjectType { get; init; }

    public string? Description { get; init; }
    public string? Remarks { get; init; }
    public string? Owner { get; init; }

    public decimal? Quantity { get; init; }
    public decimal? ReturnedQuantity { get; init; }
    public decimal? NetWeight { get; init; }

    public DateTime? DateEntered { get; init; }

    /// <summary>Die nicht leeren Fine-Art- und Zollfelder als JSON-Objekt; <c>null</c> ohne Werte.</summary>
    public string? FineArtDetails { get; init; }

    /// <summary>Spalten mit Wert in <see cref="FineArtDetails"/> (für die Zählung im Bericht).</summary>
    public IReadOnlyList<string> FineArtFields { get; init; } = [];

    /// <summary>Saldo im Altsystem (Menge − Rücknahme).</summary>
    public decimal LegacyBalance => (Quantity ?? 0m) - (ReturnedQuantity ?? 0m);

    public static LegacyGoodRow Parse(JsonElement row)
    {
        CustomerGoodsColumns.Require(row, Columns, FileName);
        var (details, fields) = CustomerGoodsFineArt.Build(row, FineArtColumns);
        return new LegacyGoodRow
        {
            Id = LegacyJson.ReadRequiredInt(row, IdColumn),
            CompanyId = OrderJson.Key(row, "intCompanyID"),
            IsDeleted = OrderJson.IsDeleted(row),
            Stamp = OrderJson.Stamp(row),
            LineId = OrderJson.Key(row, "intRentAccountDID"),
            IsLineNull = RentJson.IsEmpty(row, "intRentAccountDID"),
            MappingId = OrderJson.Key(row, "intMappingID"),
            Status = OrderJson.Int(row, "intStatus"),
            CustomerId = OrderJson.Key(row, "intCustomerID"),
            CustomsId = OrderJson.Key(row, "intCustomsID"),
            IsCustomsNull = RentJson.IsEmpty(row, "intCustomsID"),
            UniqueNumber = OrderJson.Int(row, "intUniqueNo"),
            LabelNumber = OrderJson.NullableInt(row, "intLabelNo"),
            ObjectType = OrderJson.Int(row, "intObjectType"),
            Description = OrderJson.Text(row, "strDescription"),
            Remarks = OrderJson.Text(row, "strRemarks"),
            Owner = OrderJson.Text(row, "strOwner"),
            Quantity = RentJson.NullableDecimal(row, "decQty"),
            ReturnedQuantity = RentJson.NullableDecimal(row, "decQtyReturned"),
            NetWeight = RentJson.NullableDecimal(row, "decWeightNet"),
            DateEntered = OrderJson.Moment(row, "dtmDateEntered"),
            FineArtDetails = details,
            FineArtFields = fields,
        };
    }
}

/// <summary>Eine Zeile aus <c>tblCustRentGoodsJournal</c>, wie sie <c>exports/customer-goods.tblCustRentGoodsJournal.sql</c> liefert.</summary>
public sealed class LegacyGoodsJournalRow : IOrderLegacyRow
{
    public const string IdColumn = "intGoodsJournalID";

    public const string FileName = "tblCustRentGoodsJournal.json";

    /// <summary>Alle Spalten der Abfrage (Entwurf 7.2).</summary>
    public static IReadOnlyList<string> Columns { get; } =
    [
        IdColumn, "intCustGoodsID", "intOrderID", "intOrderTaskID", "intMoveType", "intStatus", "decQty", "strText", "dtmValDate",
        "dtmMoveDate", "dtmMoveTime", "intMappingIDFrom", "intMappingIDTo", "intUserID", "intCustomerID", "strCustomsNo",
        "decValueCustom", "strCustomRemark", "decWeight", "intCountryID", "strPackageType", "strCustomOffice", "dtmCustomsNo",
        "decWeightNet", "intOZLorZFLIN", "intOZLorZFLOUT", "intCompanyID", "dbStatus", "intCreatedBy", "strCreatedByName",
        "dtmCreatedDate", "intUpdatedBy", "strUpdatedByName", "dtmUpdatedDate",
    ];

    /// <summary>Fine-Art- und Zollfelder der Journalzeile (Entwurf 3.6).</summary>
    public static IReadOnlyList<string> FineArtColumns { get; } =
    [
        "strCustomsNo", "decValueCustom", "strCustomRemark", "decWeight", "intCountryID", "strPackageType", "strCustomOffice",
        "dtmCustomsNo", "decWeightNet", "intOZLorZFLIN", "intOZLorZFLOUT", "intStatus", "intOrderTaskID",
    ];

    public int Id { get; init; }
    public int CompanyId { get; init; }
    public bool IsDeleted { get; init; }
    public LegacyStamp Stamp { get; init; } = new(null, string.Empty, null, string.Empty);

    /// <summary><c>intCustGoodsID</c>: das Gut; der Export ist danach sortiert. 0 = keines.</summary>
    public int GoodId { get; init; }

    public int OrderId { get; init; }

    /// <summary><c>intMoveType</c>: 1 Einlagerung, 2 Auslagerung, 3 Umlagerung, 5 bis 7 unbekannt (unverändert).</summary>
    public int MoveType { get; init; }

    public decimal? Quantity { get; init; }
    public string? Text { get; init; }
    public DateTime? ValueDate { get; init; }
    public DateTime? MoveDate { get; init; }
    public DateTime? MoveTime { get; init; }
    public int MappingFrom { get; init; }
    public int MappingTo { get; init; }
    public int UserId { get; init; }
    public int CustomerId { get; init; }

    public string? FineArtDetails { get; init; }

    public IReadOnlyList<string> FineArtFields { get; init; } = [];

    public static LegacyGoodsJournalRow Parse(JsonElement row)
    {
        CustomerGoodsColumns.Require(row, Columns, FileName);
        var (details, fields) = CustomerGoodsFineArt.Build(row, FineArtColumns);
        return new LegacyGoodsJournalRow
        {
            Id = LegacyJson.ReadRequiredInt(row, IdColumn),
            CompanyId = OrderJson.Key(row, "intCompanyID"),
            IsDeleted = OrderJson.IsDeleted(row),
            Stamp = OrderJson.Stamp(row),
            GoodId = OrderJson.Key(row, "intCustGoodsID"),
            OrderId = OrderJson.Key(row, "intOrderID"),
            MoveType = OrderJson.Int(row, "intMoveType"),
            Quantity = RentJson.NullableDecimal(row, "decQty"),
            Text = OrderJson.Text(row, "strText"),
            ValueDate = OrderJson.Moment(row, "dtmValDate"),
            MoveDate = OrderJson.Moment(row, "dtmMoveDate"),
            MoveTime = OrderJson.Moment(row, "dtmMoveTime"),
            MappingFrom = OrderJson.Key(row, "intMappingIDFrom"),
            MappingTo = OrderJson.Key(row, "intMappingIDTo"),
            UserId = OrderJson.Key(row, "intUserID"),
            CustomerId = OrderJson.Key(row, "intCustomerID"),
            FineArtDetails = details,
            FineArtFields = fields,
        };
    }
}

/// <summary>Spaltenprüfung der Exporte (Entwurf 7.1): eine Datei aus einem anderen Export bricht den Lauf ab.</summary>
internal static class CustomerGoodsColumns
{
    public static void Require(JsonElement row, IReadOnlyList<string> columns, string fileName)
    {
        if (LegacyJson.HasAll(row, columns))
        {
            return;
        }

        var missing = columns.Where(column => !row.TryGetProperty(column, out _)).Take(5);
        throw new InvalidDataException(
            $"{fileName} stammt nicht aus dem Export {CustomerGoodsImport.Command} (es fehlen u. a. {string.Join(", ", missing)}).");
    }
}

/// <summary>
/// Baut <c>FineArtDetails</c> (Entwurf 3.6, 7.3): ein JSON-Objekt mit den alten Spaltennamen und nur den nicht
/// leeren Werten. Leer sind NULL, leerer Text, bei Zahlen und Schaltern 0, bei Datumsfeldern der 01.01.1900.
/// </summary>
internal static class CustomerGoodsFineArt
{
    public static (string? Json, IReadOnlyList<string> Fields) Build(JsonElement row, IReadOnlyList<string> columns)
    {
        var fields = new List<string>();
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            foreach (var column in columns)
            {
                if (!row.TryGetProperty(column, out var value) || IsEmpty(column, value))
                {
                    continue;
                }

                fields.Add(column);
                writer.WritePropertyName(column);
                if (value.ValueKind == JsonValueKind.String)
                {
                    // Ohne Nullzeichen: jsonb kann es nicht speichern.
                    writer.WriteStringValue((LegacyJson.ReadText(row, column) ?? string.Empty).Trim());
                }
                else
                {
                    value.WriteTo(writer);
                }
            }

            writer.WriteEndObject();
        }

        return fields.Count == 0 ? (null, fields) : (Encoding.UTF8.GetString(buffer.ToArray()), fields);
    }

    /// <summary>Der Wert gilt als leer und kommt nicht ins JSON.</summary>
    public static bool IsEmpty(string column, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Null or JsonValueKind.Undefined or JsonValueKind.False:
                return true;

            case JsonValueKind.Number:
                return value.TryGetDecimal(out var number) && number == 0m;

            case JsonValueKind.String:
                var text = (value.GetString() ?? string.Empty).Replace("\0", string.Empty, StringComparison.Ordinal).Trim();
                if (text.Length == 0)
                {
                    return true;
                }

                if (column.StartsWith("dtm", StringComparison.Ordinal))
                {
                    return DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                        && date.Year <= OrderLegacyValues.EmptyDateYear;
                }

                // Zahlen und Schalter, die als Text kommen; Textspalten (str…) zählen jeden Text.
                return !column.StartsWith("str", StringComparison.Ordinal)
                    && decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                    && parsed == 0m;

            default:
                return false;
        }
    }
}

/// <summary>Reine Umsetzungen der Altwerte des Kundenlagers (Entwurf 3.6, 7.3).</summary>
public static class CustomerGoodsLegacyValues
{
    /// <summary>Schlüssel des Zählers der Güter-Nr. in <c>xst_AutoId</c> (<c>usp_CUST_NewCustRentGoods.sql:125</c>).</summary>
    public const string UniqueCounterKey = "GOODS_UNo";

    /// <summary>Objektart «Kiste» (<c>intObjectType</c>).</summary>
    public const int CrateObjectType = 12;

    /// <summary>«Ist Kiste»: Objektart 12 oder Etiketten-Nr. ab 600'000 (<c>usp_CUST_NewCustRentGoods.sql:40-47</c>).</summary>
    public static bool IsCrate(int objectType, int? labelNumber) =>
        objectType == CrateObjectType || labelNumber >= LabelNumbers.CrateStart;

    /// <summary>F-KL-04: Status 1 bzw. 3 ohne Lagerort heisst «nicht an Lager», die Rücknahme wird 0.</summary>
    public static bool IsReturnedWithoutLocation(int status, int mappingId) => status is 1 or 3 && mappingId <= 0;

    /// <summary>Bewegungsarten, die das Original kennt (1 bis 3); 5 bis 7 bleiben unverändert (Entwurf 3.6).</summary>
    public static bool IsKnownMovement(int moveType) => moveType is (int)GoodsMovement.StoreIn or (int)GoodsMovement.Remove or (int)GoodsMovement.Relocate;

    /// <summary>F-KL-08: Einlagerung mit «von» (Doppel-Einlagerung beim Speichern).</summary>
    public static bool IsDoubleStoreIn(int moveType, int mappingFrom) => moveType == (int)GoodsMovement.StoreIn && mappingFrom > 0;

    /// <summary>
    /// Neuer Stand des Zählers «goods-unique»: das Grösste aus <c>GOODS_UNo</c>, der höchsten Nr. im neuen System
    /// und dem bisherigen Stand. Nie gesenkt.
    /// </summary>
    public static long CounterValue(long? legacyCounter, long highestNumber, long? current) =>
        Math.Max(Math.Max(Math.Max(legacyCounter ?? 0L, highestNumber), current ?? 0L), 0L);
}

/// <summary>Eine übernommene Mietkonto-Zeile mit der Art ihres Kontos (für Schritt 1 und 2).</summary>
/// <param name="Id">Die Zeile.</param>
/// <param name="LegacyId"><c>intRentAccountDID</c>.</param>
/// <param name="Kind">Art des Kontos.</param>
/// <param name="IsAccountDeleted">Das Konto ist gelöscht.</param>
/// <param name="PositionId">Auftragsposition der Zeile.</param>
/// <param name="OrderId">Auftrag der Zeile.</param>
/// <param name="IsDeleted">Die Zeile ist gelöscht.</param>
internal sealed record CustomerGoodsLine(
    RentAccountLineId Id,
    int LegacyId,
    RentAccountKind Kind,
    bool IsAccountDeleted,
    Guid? PositionId,
    Guid OrderId,
    bool IsDeleted);

/// <summary>Ein Gut im neuen System (auch gelöschte): Id, alter Schlüssel, Nr.</summary>
internal sealed record CustomerGoodsExistingGood(CustomerGoodId Id, int? LegacyId, int UniqueNumber);

/// <summary>Ein Gut an Lager im neuen System.</summary>
internal readonly record struct CustomerGoodsStored(int? LegacyId, StorageLocationId LocationId);

/// <summary>Eine gespeicherte Belegung.</summary>
internal readonly record struct CustomerGoodsOccupied(StorageLocationId LocationId, int? LegacyGoodsId);

/// <summary>Was Schritt 3 liest: Güter an Lager und die gespeicherten Belegungen.</summary>
internal sealed record CustomerGoodsOccupancySource(IReadOnlyList<CustomerGoodsStored> Stored, IReadOnlyList<CustomerGoodsOccupied> Occupied);

/// <summary>
/// Plan von Schritt 3: Die Orte mit Gütern an Lager und die Orte mit gespeicherter Belegung, in Gruppen, deren
/// Güter und Belegungen zusammen höchstens <see cref="MaxRowsPerBatch"/> ausmachen (die Abfragen der Belegung
/// lesen höchstens 20'000 Güter je 200 Orte). Ein Gut, dessen gespeicherte Belegung an einem anderen Ort steht als
/// das Gut, verbindet beide Orte: Sie kommen in dieselbe Gruppe, damit die alte Belegung in derselben Speicherung
/// fällt, in der die neue entsteht (eindeutiger alter Schlüssel der Belegung).
/// </summary>
internal static class CustomerGoodsOccupancyPlanner
{
    public const int MaxRowsPerBatch = 5_000;

    public static IReadOnlyList<IReadOnlyList<StorageLocationId>> Batches(CustomerGoodsOccupancySource source, int maxRowsPerBatch = MaxRowsPerBatch)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRowsPerBatch, 1);

        var order = new List<StorageLocationId>();
        var parent = new Dictionary<StorageLocationId, StorageLocationId>();
        var weight = new Dictionary<StorageLocationId, int>();

        void Add(StorageLocationId id)
        {
            if (parent.TryAdd(id, id))
            {
                order.Add(id);
                weight[id] = 0;
            }

            weight[id]++;
        }

        StorageLocationId Find(StorageLocationId id)
        {
            var root = id;
            while (parent[root] != root)
            {
                root = parent[root];
            }

            while (parent[id] != root)
            {
                var next = parent[id];
                parent[id] = root;
                id = next;
            }

            return root;
        }

        var storedByLegacyId = new Dictionary<int, StorageLocationId>();
        foreach (var good in source.Stored.Where(good => !good.LocationId.IsEmpty))
        {
            Add(good.LocationId);
            if (good.LegacyId is { } legacyId)
            {
                storedByLegacyId.TryAdd(legacyId, good.LocationId);
            }
        }

        foreach (var occupied in source.Occupied.Where(occupied => !occupied.LocationId.IsEmpty))
        {
            Add(occupied.LocationId);
        }

        foreach (var occupied in source.Occupied)
        {
            if (occupied.LegacyGoodsId is { } legacyId
                && !occupied.LocationId.IsEmpty
                && storedByLegacyId.TryGetValue(legacyId, out var now)
                && now != occupied.LocationId)
            {
                var (a, b) = (Find(occupied.LocationId), Find(now));
                if (a != b)
                {
                    parent[b] = a;
                }
            }
        }

        // Gruppen in der Reihenfolge ihres ersten Orts; ganze Gruppen in Abschnitte bis zur Grenze.
        var components = new Dictionary<StorageLocationId, List<StorageLocationId>>();
        var roots = new List<StorageLocationId>();
        foreach (var id in order)
        {
            var root = Find(id);
            if (!components.TryGetValue(root, out var members))
            {
                members = [];
                components[root] = members;
                roots.Add(root);
            }

            members.Add(id);
        }

        var batches = new List<IReadOnlyList<StorageLocationId>>();
        var current = new List<StorageLocationId>();
        var rows = 0;
        foreach (var members in roots.Select(root => components[root]))
        {
            var size = members.Sum(id => weight[id]);
            if (current.Count > 0 && rows + size > maxRowsPerBatch)
            {
                batches.Add(current);
                current = [];
                rows = 0;
            }

            current.AddRange(members);
            rows += size;
        }

        if (current.Count > 0)
        {
            batches.Add(current);
        }

        return batches;
    }
}

/// <summary>
/// Ablauf von <c>customer-goods</c> ohne Datenbank (Entwurf 7.1 bis 7.3): Schritt 1 Güter vor dem Journal
/// (Fremdschlüssel), Schritt 2 <c>customer_storage_positions</c>, Schritt 3 Belegung, dann der Zähler
/// «goods-unique». Laden, Anfügen, Speichern und Leeren kommen von aussen, damit sich Zuordnung, Zählung und
/// Wiederholbarkeit ohne Datenbank prüfen lassen.
/// </summary>
internal sealed class CustomerGoodsImportFlow
{
    public const int BlockSize = 5000;

    public const string GoodsTable = "tblCustRentGoods";

    public const string JournalTable = "tblCustRentGoodsJournal";

    public const string GoodNotImported = "Gut nicht übernommen";

    public const string StoredWithoutLocation = "Gut mit Saldo, Lagerort im neuen System unbekannt («an Lager ohne Lagerort»), übernommen ohne Lagerort";

    public const string LineOfRentAccount = "Mietkonto-Zeile eines Mietkontos (Art 1), übernommen ohne Zeile";

    public const string LineDeleted = "Mietkonto-Zeile oder ihr Konto im neuen System gelöscht, Verknüpfung übernommen";

    /// <summary>
    /// Gut an Lager mit Bestand, das im Kundenlager keine Zeile erreicht: Weder «Kundenlager» (nur Güter der Zeilen
    /// des Auftrags) noch «Güter» (Löschen und Transfer nur ohne Bestand) können es auslagern.
    /// </summary>
    public const string StoredWithoutLine =
        "Gut an Lager mit Bestand ohne gültige Lagermiete-Zeile (intRentAccountDID 0, NULL, unbekannt, Art 1 oder gelöscht), " +
        "im Kundenlager nicht auszulagern; vor der endgültigen Übernahme im Altsystem bereinigen";

    /// <summary>Gut an Lager ohne Bestand: belegt den Ort mit Menge 0, bis es ausgelagert, gelöscht oder übertragen wird.</summary>
    public const string StoredWithoutBalance =
        "Gut an Lager ohne Bestand (Menge − Rücknahme ≤ 0), übernommen wie gespeichert; belegt den Ort mit Menge 0";

    /// <summary>Die alte Nr. ist im neuen System von einer früheren Übernahme oder einem neuen Gut belegt.</summary>
    public const string NumberTakenInHelios =
        "intUniqueNo im neuen System schon von einer früheren Übernahme oder einem neuen Gut belegt, neue Nr. vergeben; " +
        "die endgültige Übernahme gehört in eine leere Datenbank";

    public const string LineWithoutPosition = "Zeilen der Art 2 ohne Auftragsposition, keine Kundenlager-Position";

    public const string LocationDeleted = "Lagerort im neuen System gelöscht, Ort übernommen";

    public const string LabelTwice = "Etiketten-Nr. je Kunde doppelt unter den nicht gelöschten Gütern (bleibt)";

    public const string CustomsDropped = "intCustomsID ≠ 0: Verweis auf das Zollpapier verworfen (Wert in FineArtDetails)";

    public const string ReturnedReset = "Status 1/3 ohne Lagerort (F-KL-04): nicht an Lager, Rücknahme 0";

    public const string SeveralLines = "Lagermiete-Position mit mehreren Zeilen der Art 2; verknüpft ist nur die mit dem höchsten Schlüssel";

    /// <summary>Hinweis zu neuen Nr.: Das Altsystem kann sie bis zur endgültigen Übernahme selbst vergeben.</summary>
    public const string RenumberedRerunNote =
        "Die neuen Nr. liegen über " + CustomerGoodsLegacyValues.UniqueCounterKey + "; vergibt das Altsystem bis zur endgültigen " +
        "Übernahme eine davon selbst, erhält jenes Gut bei einer Wiederholung in dieselbe Datenbank eine andere Nr. Die " +
        "endgültige Übernahme gehört deshalb in eine leere Datenbank.";

    public required OrderImportRun Run { get; init; }

    public required IReadOnlyDictionary<int, Guid> Customers { get; init; }

    public required IReadOnlyDictionary<int, Guid> Users { get; init; }

    public required WarehouseLocationIndex Locations { get; init; }

    /// <summary>Übernommene Mietkonto-Zeilen nach altem Schlüssel, mit der Art ihres Kontos.</summary>
    public required IReadOnlyDictionary<int, CustomerGoodsLine> Lines { get; init; }

    /// <summary><c>GOODS_UNo</c> aus <c>xst_AutoId.json</c>; <c>null</c>, wenn er fehlt.</summary>
    public long? LegacyCounter { get; init; }

    /// <summary>Alle Güter des Mandanten (auch gelöschte): Id, alter Schlüssel, Nr.</summary>
    public required Func<CancellationToken, Task<IReadOnlyList<CustomerGoodsExistingGood>>> LoadGoods { get; init; }

    /// <summary>Die alten Schlüssel dieser Journalzeilen, die schon übernommen sind.</summary>
    public required Func<IReadOnlyCollection<int>, CancellationToken, Task<IReadOnlySet<int>>> LoadJournalIds { get; init; }

    /// <summary>Aufträge nach altem Schlüssel (auch gelöschte).</summary>
    public required Func<IReadOnlyCollection<int>, CancellationToken, Task<IReadOnlyDictionary<int, OrderTarget>>> LoadOrders { get; init; }

    /// <summary>Auftragspositionen, die schon eine nicht gelöschte Kundenlager-Position haben.</summary>
    public required Func<CancellationToken, Task<IReadOnlySet<Guid>>> LoadLinkedPositions { get; init; }

    public required Func<CancellationToken, Task<CustomerGoodsOccupancySource>> LoadOccupancy { get; init; }

    /// <summary>Stand des Zählers «goods-unique»; <c>null</c>, wenn es ihn noch nicht gibt.</summary>
    public required Func<CancellationToken, Task<long?>> LoadCounter { get; init; }

    public required Action<CustomerGood> AddGood { get; init; }

    public required Action<GoodsJournalEntry> AddJournalEntry { get; init; }

    public required Action<CustomerStoragePosition> AddPosition { get; init; }

    /// <summary>Ersetzt die Belegung dieser Orte (<c>IOccupancyWriter</c>, speichert nicht).</summary>
    public required Func<IReadOnlyCollection<StorageLocationId>, CancellationToken, Task> ReplaceOccupancy { get; init; }

    /// <summary>Hebt den Zähler «goods-unique» (nie senken).</summary>
    public required Func<long, CancellationToken, Task> RaiseCounter { get; init; }

    /// <summary>Speichert (nicht im Probelauf).</summary>
    public required Func<CancellationToken, Task> Save { get; init; }

    /// <summary>Leert die Verfolgung nach jedem Block (auch im Probelauf).</summary>
    public required Action Clear { get; init; }

    /// <summary>Höchstens so viele Güter und Belegungen je Gruppe der Belegung (Schritt 3).</summary>
    public int OccupancyRowsPerBatch { get; init; } = CustomerGoodsOccupancyPlanner.MaxRowsPerBatch;

    private readonly Dictionary<int, CustomerGoodId> _goods = [];
    private readonly HashSet<int> _numbers = [];

    /// <summary><c>intUniqueNo</c> je <c>intCustGoodsID</c> des Exports (nur die Firma des Mandanten).</summary>
    private readonly Dictionary<int, int> _exportNumbers = [];

    /// <summary>Nr. im neuen System, die nicht die alte Nr. desselben Guts sind (frühere Übernahme, neues Gut).</summary>
    private readonly HashSet<int> _heliosNumbers = [];
    private readonly Dictionary<(Guid CustomerId, int Label), int> _labels = [];
    private readonly List<(int LegacyId, int Old, int New)> _renumbered = [];
    private int _highestInExport;
    private int _highestExisting;
    private int _next;

    private OrderImportReport Report => Run.Report;

    public async Task RunAsync(string goodsPath, string journalPath, CancellationToken cancellationToken)
    {
        // Erster Durchgang beider Dateien: Spalten, Format, doppelte Schlüssel und Sortierung, bevor etwas gespeichert wird.
        var goodsScan = await OrderRowReader.ScanAsync(
            goodsPath,
            LegacyGoodRow.Parse,
            LegacyGoodRow.IdColumn,
            Run.BelongsToCompany,
            null,
            row =>
            {
                _highestInExport = Math.Max(_highestInExport, row.UniqueNumber);
                _exportNumbers[row.Id] = row.UniqueNumber;
            },
            cancellationToken);
        var journalScan = await OrderRowReader.ScanAsync(
            journalPath,
            LegacyGoodsJournalRow.Parse,
            LegacyGoodsJournalRow.IdColumn,
            Run.BelongsToCompany,
            row => row.GoodId,
            null,
            cancellationToken);
        Report.SourceRows += goodsScan.Rows + journalScan.Rows;
        Report.Count(GoodsTable + ": Quellzeilen", goodsScan.Rows);
        Report.Count(JournalTable + ": Quellzeilen", journalScan.Rows);

        foreach (var good in await LoadGoods(cancellationToken))
        {
            _numbers.Add(good.UniqueNumber);
            _highestExisting = Math.Max(_highestExisting, good.UniqueNumber);
            if (good.LegacyId is { } legacyId)
            {
                _goods.TryAdd(legacyId, good.Id);
            }

            // Eine Nr., die das Altsystem für dieses Gut nicht führt, hat Helios vergeben (frühere Übernahme mit neuer
            // Nr. oder neues Gut). Vergibt das Altsystem sie später selbst, kollidiert sie bei einer Wiederholung.
            if (good.LegacyId is not { } ownId
                || (_exportNumbers.TryGetValue(ownId, out var legacyNumber) && legacyNumber != good.UniqueNumber))
            {
                _heliosNumbers.Add(good.UniqueNumber);
            }
        }

        // Schritt 1: Güter, dann Journal.
        await foreach (var block in OrderRowReader.ReadBlocksAsync(goodsPath, LegacyGoodRow.Parse, BlockSize, null, cancellationToken))
        {
            await ProcessGoodsAsync(block, cancellationToken);
        }

        await foreach (var block in OrderRowReader.ReadBlocksAsync(journalPath, LegacyGoodsJournalRow.Parse, BlockSize, row => row.GoodId, cancellationToken))
        {
            await ProcessJournalAsync(block, cancellationToken);
        }

        await LinkPositionsAsync(cancellationToken);
        await ReplaceOccupancyAsync(cancellationToken);
        await RaiseCounterAsync(cancellationToken);
        ReportRenumbered();
        Run.Finish();
    }

    private async Task ProcessGoodsAsync(List<LegacyGoodRow> rows, CancellationToken cancellationToken)
    {
        var added = 0;
        foreach (var row in rows)
        {
            if (!Run.BelongsToCompany(row))
            {
                Report.OtherCompany++;
                continue;
            }

            var customerId = Run.Reference(
                Customers,
                row.CustomerId,
                "intCustomerID",
                "Kunde",
                LegacyGoodRow.IdColumn,
                row.Id,
                record: !_goods.ContainsKey(row.Id),
                OrderImportRun.NotTaken);
            // Eindeutig sein muss die Etiketten-Nr. nur unter den nicht gelöschten Gütern des Kunden (Entwurf 3.7).
            if (customerId is { } customer && !row.IsDeleted && row.LabelNumber is { } label && label > 0 && !_labels.TryAdd((customer, label), row.Id))
            {
                Run.Findings.Add(LabelTwice, LegacyGoodRow.IdColumn, row.Id);
            }

            if (_goods.ContainsKey(row.Id))
            {
                Report.Unchanged++;
                continue;
            }

            if (customerId is null)
            {
                Report.NotImported++;
                Report.Count("nicht übernommen: " + (row.CustomerId > 0 ? "Kunde im neuen System unbekannt" : "ohne Kunde"));
                continue;
            }

            var good = Import(row, customerId.Value);
            Run.Stamp(good, row.Stamp);
            if (row.IsDeleted)
            {
                good.MarkDeleted(DeletedAt(row.Stamp), OrderImportRun.LegacyModifiedBy(row.Stamp.UpdatedBy));
                Report.Count(GoodsTable + ": gelöscht übernommen");
            }

            AddGood(good);
            _goods[row.Id] = good.Id;
            Report.Imported++;
            Report.Count(GoodsTable + ": übernommen");
            added++;
        }

        if (!Run.DryRun && added > 0)
        {
            await Save(cancellationToken);
            Report.Batches++;
        }

        Clear();
    }

    private CustomerGood Import(LegacyGoodRow row, Guid customerId)
    {
        var number = row.UniqueNumber;
        if (number <= 0 || _numbers.Contains(number))
        {
            if (number > 0 && _heliosNumbers.Contains(number))
            {
                Run.Findings.Add(NumberTakenInHelios, LegacyGoodRow.IdColumn, row.Id);
            }

            number = NextNumber();
            _renumbered.Add((row.Id, row.UniqueNumber, number));
        }

        _numbers.Add(number);

        StorageLocationId? locationId = null;
        if (row.MappingId > 0)
        {
            var location = Locations.ByMapping(row.MappingId);
            if (location is null)
            {
                Run.Findings.Missing("intMappingID", "Lagerort", OrderImportRun.TakenWithout, row.MappingId, LegacyGoodRow.IdColumn, row.Id);
                if (row.LegacyBalance > 0m && !row.IsDeleted)
                {
                    Run.Findings.Add(StoredWithoutLocation, LegacyGoodRow.IdColumn, row.Id);
                }
            }
            else
            {
                locationId = location.Id;
                if (location.IsDeleted || Locations.IsUnderDeletedLocation(location.Id))
                {
                    Run.Findings.Add(LocationDeleted, LegacyGoodRow.IdColumn, row.Id);
                }
            }
        }

        var returned = row.ReturnedQuantity;
        if (CustomerGoodsLegacyValues.IsReturnedWithoutLocation(row.Status, row.MappingId))
        {
            returned = 0m;
            Report.Count(ReturnedReset);
        }

        var line = Line(row);
        if (row.CustomsId > 0)
        {
            Report.Count(CustomsDropped);
        }
        else if (row.IsCustomsNull)
        {
            Report.Count("intCustomsID NULL (F-KL-22), übernommen");
        }

        var storedSince = OrderLegacyValues.Date(row.DateEntered);
        if (storedSince is null)
        {
            Report.Count("Ersteinlagerung leer (NULL oder 01.01.1900)");
        }

        foreach (var field in row.FineArtFields)
        {
            Report.Count("FineArtDetails Gut: " + field);
        }

        var good = CustomerGood.Import(new CustomerGoodImportData
        {
            LegacyId = row.Id,
            CustomerId = customerId,
            UniqueNumber = number,
            LabelNumber = row.LabelNumber,
            IsCrate = CustomerGoodsLegacyValues.IsCrate(row.ObjectType, row.LabelNumber),
            Description = row.Description,
            Remarks = row.Remarks,
            Owner = row.Owner,
            Quantity = row.Quantity,
            ReturnedQuantity = returned,
            NetWeight = row.NetWeight,
            StoredSince = storedSince,
            LocationId = locationId,
            RentAccountLineId = line?.Id,
            FineArtDetails = row.FineArtDetails,
        });
        ReportStored(row, good, line);
        return good;
    }

    /// <summary>
    /// Güter an Lager, die im neuen System hängen bleiben könnten, mit altem Schlüssel: mit Bestand ohne gültige
    /// Lagermiete-Zeile (keine Maske lagert sie aus) und ohne Bestand (belegt den Ort mit Menge 0). Gelöschte Güter
    /// belegen keinen Ort und zählen nicht.
    /// </summary>
    private void ReportStored(LegacyGoodRow row, CustomerGood good, CustomerGoodsLine? line)
    {
        if (row.IsDeleted || !good.IsStored)
        {
            return;
        }

        if (good.Balance <= 0m)
        {
            Run.Findings.Add(StoredWithoutBalance, LegacyGoodRow.IdColumn, row.Id);
        }
        else if (line is null || line.IsDeleted || line.IsAccountDeleted)
        {
            Run.Findings.Add(StoredWithoutLine, LegacyGoodRow.IdColumn, row.Id);
        }
    }

    /// <summary>
    /// Die Mietkonto-Zeile des Guts (Entwurf 7.3): nur eine Zeile der Art 2 (Kundenlager); 0, NULL, unbekannt und
    /// Art 1 → ohne. Eine gelöschte Zeile (oder eine Zeile eines gelöschten Kontos) bleibt verknüpft wie im Original.
    /// </summary>
    private CustomerGoodsLine? Line(LegacyGoodRow row)
    {
        if (row.LineId <= 0)
        {
            Report.Count(row.IsLineNull ? "intRentAccountDID NULL (F-KL-22), übernommen ohne Zeile" : "intRentAccountDID 0, ohne Zeile");
            return null;
        }

        if (!Lines.TryGetValue(row.LineId, out var line))
        {
            Run.Findings.Missing("intRentAccountDID", "Mietkonto-Zeile", OrderImportRun.TakenWithout, row.LineId, LegacyGoodRow.IdColumn, row.Id);
            return null;
        }

        if (line.Kind != RentAccountKind.CustomerStorage)
        {
            Run.Findings.Add(LineOfRentAccount, LegacyGoodRow.IdColumn, row.Id);
            return null;
        }

        if (line.IsDeleted || line.IsAccountDeleted)
        {
            Run.Findings.Add(LineDeleted, LegacyGoodRow.IdColumn, row.Id);
        }

        return line;
    }

    /// <summary>Neue Nr. für ein Gut mit doppelter oder ungültiger Nr.: über allem, was der Export und das neue System kennen.</summary>
    private int NextNumber()
    {
        if (_next == 0)
        {
            var floor = CustomerGoodsLegacyValues.CounterValue(LegacyCounter, Math.Max(_highestInExport, _highestExisting), null);
            _next = (int)Math.Min(floor, int.MaxValue - 1L);
        }

        do
        {
            _next = checked(_next + 1);
        }
        while (_numbers.Contains(_next));

        return _next;
    }

    private async Task ProcessJournalAsync(List<LegacyGoodsJournalRow> block, CancellationToken cancellationToken)
    {
        var rows = new List<LegacyGoodsJournalRow>(block.Count);
        foreach (var row in block)
        {
            if (Run.BelongsToCompany(row))
            {
                rows.Add(row);
            }
            else
            {
                Report.OtherCompany++;
            }
        }

        if (rows.Count == 0)
        {
            return;
        }

        var existing = await LoadJournalIds(RentImportLookups.Keys(rows.Select(row => row.Id)), cancellationToken);
        var orders = await LoadOrders(RentImportLookups.Keys(rows.Select(row => row.OrderId)), cancellationToken);
        var added = 0;
        foreach (var row in rows)
        {
            if (!_goods.TryGetValue(row.GoodId, out var goodId))
            {
                Report.NotImported++;
                Report.Count("nicht übernommen: " + GoodNotImported);
                if (row.GoodId > 0)
                {
                    Run.Findings.Missing("intCustGoodsID", "Gut", OrderImportRun.NotTaken, row.GoodId, LegacyGoodsJournalRow.IdColumn, row.Id);
                }
                else
                {
                    Run.Findings.Add("Journalzeile ohne Gut", LegacyGoodsJournalRow.IdColumn, row.Id);
                }

                continue;
            }

            if (existing.Contains(row.Id))
            {
                Report.Unchanged++;
                continue;
            }

            var entry = Import(goodId, row, orders);
            Run.Stamp(entry, row.Stamp);
            if (row.IsDeleted)
            {
                entry.MarkDeleted(DeletedAt(row.Stamp), OrderImportRun.LegacyModifiedBy(row.Stamp.UpdatedBy));
                Report.Count(JournalTable + ": gelöscht übernommen");
            }

            AddJournalEntry(entry);
            Report.Imported++;
            Report.Count(JournalTable + ": übernommen");
            added++;
        }

        if (!Run.DryRun && added > 0)
        {
            await Save(cancellationToken);
            Report.Batches++;
        }

        Clear();
    }

    private GoodsJournalEntry Import(CustomerGoodId goodId, LegacyGoodsJournalRow row, IReadOnlyDictionary<int, OrderTarget> orders)
    {
        if (!CustomerGoodsLegacyValues.IsKnownMovement(row.MoveType))
        {
            Report.Count(string.Create(CultureInfo.InvariantCulture, $"Bewegungsart {row.MoveType} übernommen wie gespeichert"));
        }

        if (CustomerGoodsLegacyValues.IsDoubleStoreIn(row.MoveType, row.MappingFrom))
        {
            Report.Count("Einlagerung mit «von» (Doppel-Einlagerung, F-KL-08) übernommen wie gespeichert");
        }

        Guid? orderId = null;
        if (row.OrderId > 0)
        {
            if (orders.TryGetValue(row.OrderId, out var order) && !order.IsDeleted)
            {
                orderId = order.Id;
            }
            else
            {
                Report.Count("Auftrag fehlt oder gelöscht, übernommen ohne Auftrag");
            }
        }

        var movedAt = RentLegacyValues.MovedAt(row.MoveDate, row.MoveTime, row.Stamp.CreatedAt, Run.Now);
        if (OrderLegacyValues.Date(row.ValueDate) is null)
        {
            Report.Count("Valuta leer; Datum der Bewegung übernommen");
        }

        foreach (var field in row.FineArtFields)
        {
            Report.Count("FineArtDetails Journal: " + field);
        }

        return GoodsJournalEntry.Import(goodId, new GoodsJournalImportData
        {
            LegacyId = row.Id,
            OrderId = orderId,
            CustomerId = Run.Reference(Customers, row.CustomerId, "intCustomerID", "Kunde", LegacyGoodsJournalRow.IdColumn, row.Id, record: true),
            UserId = Run.Reference(Users, row.UserId, "intUserID", "Benutzer", LegacyGoodsJournalRow.IdColumn, row.Id, record: true),
            Movement = row.MoveType,
            Quantity = row.Quantity,
            Text = row.Text,
            ValueDate = RentLegacyValues.ValueDate(row.ValueDate, movedAt),
            MovedAt = movedAt,
            FromLocationId = Location(row.MappingFrom, "intMappingIDFrom", row.Id),
            ToLocationId = Location(row.MappingTo, "intMappingIDTo", row.Id),
            FineArtDetails = row.FineArtDetails,
        });
    }

    private StorageLocationId? Location(int mappingId, string column, int rowId)
    {
        if (mappingId <= 0)
        {
            return null;
        }

        if (Locations.ByMapping(mappingId) is { } location)
        {
            return location.Id;
        }

        Run.Findings.Missing(column, "Lagerort", OrderImportRun.TakenWithout, mappingId, LegacyGoodsJournalRow.IdColumn, rowId);
        return null;
    }

    /// <summary>
    /// Schritt 2 (Entwurf 7.3): je Auftragsposition mit Zeilen der Art 2 eine <see cref="CustomerStoragePosition"/>
    /// zur Zeile mit dem höchsten alten Schlüssel; schon verknüpfte Positionen bleiben. Gespeichert je
    /// <see cref="BlockSize"/> Positionen.
    /// </summary>
    private async Task LinkPositionsAsync(CancellationToken cancellationToken)
    {
        var linked = await LoadLinkedPositions(cancellationToken);
        var open = Lines.Values
            .Where(line => line is { Kind: RentAccountKind.CustomerStorage, IsDeleted: false, IsAccountDeleted: false })
            .ToList();
        var withoutPosition = open.Count(line => line.PositionId is null);
        if (withoutPosition > 0)
        {
            Report.Count(LineWithoutPosition, withoutPosition);
        }

        var candidates = open
            .Where(line => line.PositionId is not null)
            .GroupBy(line => line.PositionId!.Value)
            .OrderBy(group => group.Max(line => line.LegacyId));
        var stamp = new LegacyStamp(null, ImportUser.Name, null, string.Empty);
        var added = 0;
        foreach (var group in candidates)
        {
            var ordered = group.OrderByDescending(line => line.LegacyId).ToList();
            foreach (var other in ordered.Skip(1))
            {
                Run.Findings.Add(SeveralLines, "intRentAccountDID", other.LegacyId);
            }

            var chosen = ordered[0];
            if (linked.Contains(group.Key))
            {
                Report.Count("Kundenlager-Positionen schon verknüpft");
                continue;
            }

            if (chosen.OrderId == Guid.Empty)
            {
                Run.Findings.Add("Zeile der Art 2 ohne Auftrag, Position nicht verknüpft", "intRentAccountDID", chosen.LegacyId);
                continue;
            }

            var position = CustomerStoragePosition.Link(group.Key, chosen.OrderId, chosen.Id);
            Run.Stamp(position, stamp);
            AddPosition(position);
            Report.Count("Kundenlager-Positionen verknüpft");
            added++;
            if (added == BlockSize)
            {
                await SavePositionsAsync(added, cancellationToken);
                added = 0;
            }
        }

        await SavePositionsAsync(added, cancellationToken);
    }

    private async Task SavePositionsAsync(int added, CancellationToken cancellationToken)
    {
        if (!Run.DryRun && added > 0)
        {
            await Save(cancellationToken);
            Report.Batches++;
        }

        Clear();
    }

    /// <summary>
    /// Schritt 3 (R-KL-19, G-W04): Belegung der Orte aus den Gütern an Lager, je Gruppe gespeichert. Scheitert das
    /// Ersetzen oder das Speichern einer Gruppe, bleibt ihre Belegung, wie sie war; der Lauf zählt «fehlgeschlagen»
    /// und geht mit der nächsten Gruppe weiter.
    /// </summary>
    private async Task ReplaceOccupancyAsync(CancellationToken cancellationToken)
    {
        var source = await LoadOccupancy(cancellationToken);
        Report.Count("Belegung: Güter an Lager", source.Stored.Count);
        foreach (var batch in CustomerGoodsOccupancyPlanner.Batches(source, OccupancyRowsPerBatch))
        {
            try
            {
                await ReplaceOccupancy(batch, cancellationToken);
            }
            catch (InvalidOperationException exception)
            {
                // Zu viele Güter an einem Ort o. ä.
                FailOccupancy(batch, "nicht ersetzt", exception.Message);
                continue;
            }

            if (!Run.DryRun)
            {
                try
                {
                    await Save(cancellationToken);
                }
                catch (DbUpdateException exception)
                {
                    // Die Speicherung der Gruppe ist zurückgerollt; die Verfolgung wird geleert.
                    FailOccupancy(batch, "nicht gespeichert", exception.GetBaseException().Message);
                    continue;
                }

                Report.Batches++;
            }

            Report.Count("Belegung: Orte ersetzt", batch.Count);
            Clear();
        }
    }

    private void FailOccupancy(IReadOnlyList<StorageLocationId> batch, string what, string message)
    {
        Report.Failed++;
        Report.Issues.Add(string.Create(CultureInfo.InvariantCulture, $"Belegung von {batch.Count} Orten {what}: {message}"));
        Clear();
    }

    /// <summary>Zähler «goods-unique» (Gesamtplan 3.3, G-W23): auf das Grösste aus GOODS_UNo, höchster Nr. und Stand.</summary>
    private async Task RaiseCounterAsync(CancellationToken cancellationToken)
    {
        var current = await LoadCounter(cancellationToken);
        var highest = _numbers.Count == 0 ? 0 : _numbers.Max();
        var target = CustomerGoodsLegacyValues.CounterValue(LegacyCounter, highest, current);
        if (LegacyCounter is null)
        {
            Report.Issues.Add($"{CustomerGoodsLegacyValues.UniqueCounterKey} fehlt in xst_AutoId.json; der Zähler folgt der höchsten Nr.");
        }

        var legacy = LegacyCounter?.ToString(CultureInfo.InvariantCulture) ?? "–";
        var before = current?.ToString(CultureInfo.InvariantCulture) ?? "–";
        var suffix = Run.DryRun ? " (Probelauf, nicht gesetzt)." : ".";
        Report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Zähler goods-unique: {CustomerGoodsLegacyValues.UniqueCounterKey} {legacy}, höchste Nr. {highest}, bisher {before}, neu {target}{suffix}"));
        if (!Run.DryRun && target > (current ?? 0L))
        {
            await RaiseCounter(target, cancellationToken);
        }
    }

    /// <summary>Güter mit doppelter oder ungültiger Nr.: alter Schlüssel, alte und neue Nr. (höchstens 200 genannt).</summary>
    private void ReportRenumbered()
    {
        if (_renumbered.Count == 0)
        {
            return;
        }

        var named = string.Join(", ", _renumbered
            .Take(OrderFindings.MaxIdsPerIssue)
            .Select(entry => string.Create(CultureInfo.InvariantCulture, $"{entry.LegacyId}: {entry.Old} → {entry.New}")));
        var rest = _renumbered.Count > OrderFindings.MaxIdsPerIssue
            ? string.Create(CultureInfo.InvariantCulture, $" und {_renumbered.Count - OrderFindings.MaxIdsPerIssue} weitere")
            : string.Empty;
        Report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"{_renumbered.Count} × intUniqueNo doppelt oder ungültig, neue Nr. vergeben (intCustGoodsID: alt → neu): {named}{rest}. ")
            + RenumberedRerunNote);
    }

    private DateTimeOffset DeletedAt(LegacyStamp stamp) =>
        stamp.UpdatedAt is { } updated ? OrderImportRun.ToOffset(updated)
        : stamp.CreatedAt is { } created ? OrderImportRun.ToOffset(created)
        : Run.Now;
}
