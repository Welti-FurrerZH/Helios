using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Helios.Modules.Warehouse.Domain.Rental.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.LegacyImport;

// Gemeinsame Hilfen der Übernahme aus dem alten WMS (Paket WU; Entwurf «WMS-Kern» 7 und 8.8): Prüfung der
// Herkunft der Exporte, deterministische Ids, Schalter, Namen der Altschlüssel und die reinen Regeln der
// Umsetzung. Ohne Datenzugriff.

/// <summary>
/// Schutz gegen die falsche Datenbank (Entwurf 7.2): Jede WMS-Abfrage liefert <c>strSourceDb</c> und filtert auf
/// ihre Datenbank. Eine leere Hauptdatei oder eine fremde Herkunft bricht den Befehl ab, bevor etwas gespeichert wird.
/// </summary>
public static class WmsImportSource
{
    public const string Column = "strSourceDb";

    public const string WmsDatabase = "XS_WMS_DATA_Welti";

    public const string ErpDatabase = "XS_ERP_V250_Welti";

    /// <summary>Name der Datenbank im Text der Meldung.</summary>
    public static string Label(string database) =>
        string.Equals(database, WmsDatabase, StringComparison.OrdinalIgnoreCase) ? "WMS-Datenbank" : "ERP-Datenbank";

    /// <summary>Meldung bei fremder Herkunft, z. B. «WMS_tblItem.json stammt nicht aus der WMS-Datenbank».</summary>
    public static string WrongSource(string path, string database) =>
        $"{Path.GetFileName(path)} stammt nicht aus der {Label(database)} ({database}); bitte mit der Abfrage unter exports/ und «--db {database} --only <befehl>» neu ziehen.";

    /// <summary>Prüft eine Zeile; wirft bei fremder Herkunft.</summary>
    /// <exception cref="InvalidDataException">Die Zeile stammt aus einer anderen Datenbank.</exception>
    public static void Check(WmsLegacyRow row, string path, string database)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!string.Equals(row.SourceDb.Trim(), database, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException(WrongSource(path, database));
        }
    }

    /// <summary>
    /// Prüft die erste Zeile einer Datei, ohne sie ganz zu lesen (die Bilder sind rund 2,5 GB). Ohne
    /// <paramref name="allowEmpty"/> bricht eine leere Datei ab: Gegen die falsche Datenbank liefert die Abfrage keine Zeile.
    /// </summary>
    /// <returns><c>true</c>, wenn die Datei Zeilen hat.</returns>
    public static async Task<bool> RequireAsync(string path, string database, bool allowEmpty, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.Asynchronous | FileOptions.SequentialScan);
        try
        {
            await foreach (var element in JsonSerializer.DeserializeAsyncEnumerable<JsonElement>(stream, cancellationToken: cancellationToken))
            {
                var source = element.ValueKind == JsonValueKind.Object ? OrderJson.Text(element, Column) : null;
                return string.Equals(source?.Trim(), database, StringComparison.OrdinalIgnoreCase)
                    ? true
                    : throw new InvalidDataException(WrongSource(path, database));
            }
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"'{path}' ist kein gültiges JSON: {exception.Message}", exception);
        }

        return allowEmpty
            ? false
            : throw new InvalidDataException(
                $"{Path.GetFileName(path)} ist leer. Die Abfrage liefert nur gegen die {Label(database)} Zeilen; bitte mit «--db {database} --only <befehl>» neu ziehen.");
    }

    /// <summary>Liest eine Datei ganz und prüft jede Zeile.</summary>
    public static async Task<List<TRow>> ReadAllAsync<TRow>(
        string path,
        Func<JsonElement, TRow> parse,
        string database,
        bool allowEmpty,
        CancellationToken cancellationToken)
        where TRow : WmsLegacyRow
    {
        await RequireAsync(path, database, allowEmpty, cancellationToken);
        var rows = await OrderRowReader.ReadAllAsync(path, parse, cancellationToken);
        rows.ForEach(row => Check(row, path, database));
        return rows;
    }

    /// <summary>Liest eine grosse Datei in Blöcken und prüft jede Zeile (die Herkunft der ersten vorab).</summary>
    public static async IAsyncEnumerable<List<TRow>> ReadBlocksAsync<TRow>(
        string path,
        Func<JsonElement, TRow> parse,
        string database,
        int blockSize,
        Func<TRow, int>? groupKey,
        [EnumeratorCancellation] CancellationToken cancellationToken)
        where TRow : WmsLegacyRow
    {
        await foreach (var block in OrderRowReader.ReadBlocksAsync(path, parse, blockSize, groupKey, cancellationToken))
        {
            block.ForEach(row => Check(row, path, database));
            yield return block;
        }
    }
}

/// <summary>
/// Deterministische Ids der Übernahme (Namens-UUID Version 5, <see cref="RentDeterministicIds.Create"/>): Ein
/// wiederholter Lauf ergibt dieselben Vorgänge und Anforderungen.
/// </summary>
public static class WmsImportIds
{
    /// <summary>Fester Namensraum der WMS-Übernahme (nie ändern).</summary>
    public static readonly Guid Namespace = new("c6a1f4d2-58e3-4b7a-9e0c-2d7b5f81a934");

    /// <summary>
    /// Vorgang einer Zeile des WMS-Lagerjournals (Entwurf 7.3): je <c>intQueueID</c> &gt; 0 einer («wms-queue»),
    /// bei 0 oder leer je Zeile.
    /// </summary>
    public static Guid QueueBooking(Guid tenantId, int queueId, int journalId) => queueId > 0
        ? RentDeterministicIds.Create(Namespace, string.Create(CultureInfo.InvariantCulture, $"wms-queue:{tenantId:D}:{queueId}"))
        : RentDeterministicIds.Create(Namespace, string.Create(CultureInfo.InvariantCulture, $"wms-journal:{tenantId:D}:{journalId}"));

    /// <summary>Vorgang einer Zeile des Seriennummer-Journals: der Scanner-Vorgang, sonst keiner.</summary>
    public static Guid? SerialBooking(Guid tenantId, DataOrigin origin, int queueId) => queueId <= 0
        ? null
        : origin == DataOrigin.Wms
            ? QueueBooking(tenantId, queueId, 0)
            : WarehouseLegacyValues.BookingId(tenantId, queueId, 0);

    /// <summary>Vorgangsschlüssel der Anlage eines fehlenden Auftrags (<c>--create-missing</c>, «wms-order»).</summary>
    public static Guid OrderRequest(Guid tenantId, int orderId) =>
        RentDeterministicIds.Create(Namespace, string.Create(CultureInfo.InvariantCulture, $"wms-order:{tenantId:D}:{orderId}"));
}

/// <summary>Schalter der WMS-Befehle (Entwurf 8.8).</summary>
/// <param name="DepartmentNumber">Bereich der Lagerkunden ohne Dossier und der WMS-Lagerhäuser (Vorgabe 301).</param>
/// <param name="BranchNumber">Sparte der Lagerkunden ohne Dossier (Vorgabe 3).</param>
/// <param name="FromYear">Stichjahr des ERP-Journals (Vorgabe 2020).</param>
/// <param name="CreateMissing">Fehlende ERP-Aufträge anlegen (<c>wms-orders</c>).</param>
/// <param name="WithLines">Detailzeilen der Historie übernehmen (<c>wms-history</c>).</param>
public sealed record WmsImportOptions(int DepartmentNumber, int BranchNumber, int FromYear, bool CreateMissing, bool WithLines)
{
    public const string DepartmentNumberOption = "--department-number";
    public const string BranchNumberOption = "--branch-number";
    public const string FromYearOption = "--from-year";
    public const string CreateMissingOption = "--create-missing";
    public const string WithLinesOption = "--with-lines";

    public const int DefaultDepartmentNumber = 301;
    public const int DefaultBranchNumber = 3;

    public static WmsImportOptions Default { get; } = new(DefaultDepartmentNumber, DefaultBranchNumber, WarehouseLegacyValues.DefaultFromYear, false, false);

    /// <summary>Liest die Schalter; andere Angaben werden übergangen.</summary>
    /// <exception cref="ArgumentException">Ein Zahlenschalter ohne gültige Zahl.</exception>
    public static WmsImportOptions Parse(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return new WmsImportOptions(
            Number(arguments, DepartmentNumberOption, DefaultDepartmentNumber, 1, 99_999),
            Number(arguments, BranchNumberOption, DefaultBranchNumber, 0, 99_999),
            Number(arguments, FromYearOption, WarehouseLegacyValues.DefaultFromYear, WarehouseMovementOptions.MinimumYear, WarehouseMovementOptions.MaximumYear),
            arguments.Contains(CreateMissingOption, StringComparer.Ordinal),
            arguments.Contains(WithLinesOption, StringComparer.Ordinal));
    }

    private static int Number(IReadOnlyList<string> arguments, string option, int fallback, int minimum, int maximum)
    {
        var result = fallback;
        for (var position = 0; position < arguments.Count; position++)
        {
            if (!string.Equals(arguments[position], option, StringComparison.Ordinal))
            {
                continue;
            }

            var text = position + 1 < arguments.Count ? arguments[position + 1] : null;
            if (text is null
                || !int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out result)
                || result < minimum
                || result > maximum)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"{option} erwartet eine Zahl von {minimum} bis {maximum}."),
                    nameof(arguments));
            }
        }

        return result;
    }
}

/// <summary>Ursache, aus der eine Seriennummer an Lager kein Fach hat (Entwurf 7.3, WR-83: das Original zählt sie verschieden).</summary>
public enum WmsSerialBinCause
{
    /// <summary>Fach gefunden.</summary>
    Resolved,

    /// <summary>Fachbezug leer (<c>intMappingID</c> NULL).</summary>
    Empty,

    /// <summary>Fachbezug 0.</summary>
    Zero,

    /// <summary>Bestandszeile nicht vorhanden oder ohne Fach (Zuordnung fehlt, gelöscht, nicht Art 7 oder Fach nicht übernommen).</summary>
    NoStockLine,
}

/// <summary>Neue Art und Text einer Zeile des WMS-Lagerjournals (A-WK-05).</summary>
public readonly record struct WmsJournalMovement(StockMovementKind Kind, string Text);

/// <summary>Die reinen Umsetzungen der Altwerte des WMS (Entwurf 7.3).</summary>
public static class WmsLegacyValues
{
    /// <summary>Art der Artikelgruppe eines Kundenartikels (Liste 1078).</summary>
    public const int ClientItemGroupType = 1;

    /// <summary>Art der Zuordnung einer Bestandszeile.</summary>
    public const int StockLineMappingType = 7;

    /// <summary>Vorsatz der Schlüssel der Etikettenzähler in <c>xst_AutoId</c>.</summary>
    public const string LegacyLabelCounterPrefix = "ITEMSERIAL_";

    /// <summary>Vorsatz der Zähler der Etikettennummern in <c>warehouse_counters</c> (Entwurf 3.12).</summary>
    public const string LabelCounterPrefix = "wms-serial-label:";

    /// <summary>Text einer Umlagerungszeile, die nur den Ausgang kennt (A-WK-05).</summary>
    public const string RelocationOutText = "Umlagerung Ausgang";

    /// <summary>Text einer Umlagerungszeile, die nur den Eingang kennt (A-WK-05).</summary>
    public const string RelocationInText = "Umlagerung Eingang";

    private const int LabelPartLength = 8;

    /// <summary>Stand einer Kundenartikel-Zeile (Entwurf 7.3): Status ≥ 25 → 25, 21 → 21, sonst 15.</summary>
    public static WmsProcessingState ProcessingState(int status) => status switch
    {
        >= 25 => WmsProcessingState.Completed,
        21 => WmsProcessingState.InProgress,
        _ => WmsProcessingState.Open,
    };

    /// <summary>Zustand einer Seriennummer bzw. Journalzeile aus <c>intStatus</c>; <c>null</c> ausserhalb 0 bis 7.</summary>
    public static SerialState? State(int status) => status is >= 0 and <= 7 ? (SerialState)status : null;

    /// <summary>Bewegung einer Journalzeile aus <c>intMoveType</c>; <c>null</c> ausserhalb 0 bis 3.</summary>
    public static SerialMove? Move(int moveType) => moveType is >= 0 and <= 3 ? (SerialMove)moveType : null;

    /// <summary>Art der Seriennummer: Artikelcode, wenn der Artikel keine Seriennummern führt (Entwurf 3.6).</summary>
    public static SerialKind Kind(bool itemHasSerialNumbers) => itemHasSerialNumbers ? SerialKind.Serial : SerialKind.ItemCode;

    /// <summary>Seriennummer ohne Leerzeichen (Entwurf 3.6 «strSerialNo (ohne Leerzeichen)»).</summary>
    public static string SerialNumberText(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (!char.IsWhiteSpace(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Fach einer WMS-Seriennummer (Entwurf 7.3): die übergeordnete Zuordnung ihrer Bestandszeile (Art 7). Leer
    /// (NULL), 0, eine fehlende, gelöschte oder andere Zuordnung und ein nicht übernommenes Fach ergeben kein Fach;
    /// die Ursache trennt der Bericht (WR-83).
    /// </summary>
    public static (TLocation? Location, WmsSerialBinCause Cause) WmsBin<TLocation>(
        int? mappingId,
        int? mappingType,
        int? mappingParentId,
        bool mappingDeleted,
        Func<int, TLocation?> binOfMapping)
        where TLocation : struct
    {
        ArgumentNullException.ThrowIfNull(binOfMapping);
        if (mappingId is null)
        {
            return (null, WmsSerialBinCause.Empty);
        }

        if (mappingId.Value == 0)
        {
            return (null, WmsSerialBinCause.Zero);
        }

        if (mappingType != StockLineMappingType || mappingDeleted || mappingParentId is not > 0)
        {
            return (null, WmsSerialBinCause.NoStockLine);
        }

        var bin = binOfMapping(mappingParentId.Value);
        return bin is null ? (null, WmsSerialBinCause.NoStockLine) : (bin, WmsSerialBinCause.Resolved);
    }

    /// <summary>Text der Ursache im Bericht.</summary>
    public static string CauseText(WmsSerialBinCause cause) => cause switch
    {
        WmsSerialBinCause.Empty => "Fachbezug leer",
        WmsSerialBinCause.Zero => "Fachbezug 0",
        WmsSerialBinCause.NoStockLine => "Bestandszeile nicht vorhanden oder ohne Fach",
        _ => "Fach gefunden",
    };

    /// <summary>
    /// Art und Text einer Zeile des WMS-Lagerjournals (A-WK-05): Eine Umlagerung mit nur einer Seite wird Ausgang
    /// bzw. Eingang mit dem Text «Umlagerung Ausgang/Eingang» (das Original schreibt je Seite eine Zeile); ohne Ort
    /// oder mit unbekannter Art <c>null</c>.
    /// </summary>
    public static WmsJournalMovement? JournalMovement(int moveType, bool hasSource, bool hasTarget, string? text)
    {
        var own = (text ?? string.Empty).Trim();
        return moveType switch
        {
            1 when hasTarget => new WmsJournalMovement(StockMovementKind.Inbound, own),
            2 when hasSource => new WmsJournalMovement(StockMovementKind.Outbound, own),
            3 when hasSource && hasTarget => new WmsJournalMovement(StockMovementKind.Transfer, own),
            3 when hasSource => new WmsJournalMovement(StockMovementKind.Outbound, Join(RelocationOutText, own)),
            3 when hasTarget => new WmsJournalMovement(StockMovementKind.Inbound, Join(RelocationInText, own)),
            _ => null,
        };
    }

    /// <summary>Schlüssel des Etikettenzählers eines Lagerkunden in <c>warehouse_counters</c>.</summary>
    public static string LabelCounterKey(int clientNumber) =>
        string.Create(CultureInfo.InvariantCulture, $"{LabelCounterPrefix}{clientNumber}");

    /// <summary>Nummer des Lagerkunden aus dem Schlüssel <c>ITEMSERIAL_&lt;Nummer&gt;</c>; <c>null</c> bei anderen.</summary>
    public static int? ClientNumberOfLegacyCounter(string? tableName)
    {
        var text = (tableName ?? string.Empty).Trim();
        return text.StartsWith(LegacyLabelCounterPrefix, StringComparison.OrdinalIgnoreCase)
            && int.TryParse(text[LegacyLabelCounterPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    /// <summary>
    /// Zählerstand einer Etikettennummer des Lagerkunden (<c>usp_ITEM_MakeItemSerialNo</c>: acht Ziffern Nummer
    /// des Lagerkunden, acht Ziffern Zähler; auch mit Bindestrich dazwischen); <c>null</c> bei anderen Nummern.
    /// </summary>
    public static long? LabelCounter(string? serialNumber, int clientNumber)
    {
        var digits = SerialNumberText(serialNumber).Replace("-", string.Empty, StringComparison.Ordinal);
        if (digits.Length != 2 * LabelPartLength || clientNumber < 0 || !digits.All(char.IsAsciiDigit))
        {
            return null;
        }

        var client = clientNumber.ToString("D8", CultureInfo.InvariantCulture);
        return string.Equals(digits[..LabelPartLength], client, StringComparison.Ordinal)
            ? long.Parse(digits[LabelPartLength..], NumberStyles.None, CultureInfo.InvariantCulture)
            : null;
    }

    /// <summary>
    /// Doppelte Seriennummern (Entwurf 7.3): Unter den nicht gelöschten Seriennummern (Art 1) derselben Herkunft
    /// behält die erste (kleinster alter Schlüssel) die Nummer; die weiteren werden gelöscht übernommen. Liefert die
    /// alten Schlüssel der weiteren mit dem Schlüssel der ersten.
    /// </summary>
    public static IReadOnlyDictionary<int, int> Duplicates(IEnumerable<(int Id, string Number, bool IsDeleted, SerialKind Kind)> serials)
    {
        ArgumentNullException.ThrowIfNull(serials);
        var first = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var duplicates = new Dictionary<int, int>();
        foreach (var serial in serials.Where(serial => !serial.IsDeleted && serial.Kind == SerialKind.Serial && serial.Number.Length > 0).OrderBy(serial => serial.Id))
        {
            if (!first.TryAdd(serial.Number, serial.Id))
            {
                duplicates[serial.Id] = first[serial.Number];
            }
        }

        return duplicates;
    }

    /// <summary>
    /// Eine Bestandszeile mit mehreren Zuordnungen der Art 7 steht im Export mehrfach (Verbund über
    /// <c>intElementID</c>). Je Bestandszeile gilt eine: mit Zuordnung, nicht gelöscht, kleinster Schlüssel der
    /// Zuordnung (wie <c>LE</c>, <c>WarehouseStockImport</c>). <paramref name="multiple"/> erhält die gewählte Zeile und
    /// die Zahl ihrer Exportzeilen. Die Reihenfolge des ersten Auftretens bleibt.
    /// </summary>
    public static List<TRow> OneMappingPerDetail<TRow>(
        IEnumerable<TRow> rows,
        Func<TRow, int> detailId,
        Func<TRow, int?> mappingId,
        Func<TRow, bool> mappingDeleted,
        Action<TRow, int>? multiple = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(detailId);
        ArgumentNullException.ThrowIfNull(mappingId);
        ArgumentNullException.ThrowIfNull(mappingDeleted);
        var result = new List<TRow>();
        foreach (var group in rows.GroupBy(detailId))
        {
            var chosen = group
                .OrderBy(row => mappingId(row) is null)
                .ThenBy(mappingDeleted)
                .ThenBy(row => mappingId(row) ?? int.MaxValue)
                .First();
            var count = group.Count();
            if (count > 1)
            {
                multiple?.Invoke(chosen, count);
            }

            result.Add(chosen);
        }

        return result;
    }

    /// <summary>
    /// Auswahl des ERP-Journals einer Seriennummer (Entwurf 7.5, Q-WK-3): Zeilen ab dem Stichjahr, Zeilen offener
    /// Mietzeilen und die letzte Zeile der Seriennummer. <paramref name="rows"/> sind die Zeilen einer Seriennummer
    /// in der Reihenfolge des Exports.
    /// </summary>
    public static IEnumerable<WmsSerialJournalRow> SelectErpJournal(IReadOnlyList<WmsSerialJournalRow> rows, int fromYear, IReadOnlySet<int> openRentLines)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(openRentLines);
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (index == rows.Count - 1
                || (row.CreatedAt is { } created && created.Year >= fromYear)
                || (row.RentAccountLineId > 0 && openRentLines.Contains(row.RentAccountLineId)))
            {
                yield return row;
            }
        }
    }

    /// <summary>
    /// Wählt die Texte (Entwurf 3.4 wie <c>exports/items.tblItem.sql</c>): Deutsch, ohne Deutsch die erste vorhandene
    /// Sprache (en, fr, it); Übersetzungen nur, wo sie vom deutschen Text abweichen.
    /// </summary>
    public static (string Main, IReadOnlyDictionary<string, string> Translations, bool UsedFallback) Texts(WmsLegacyTexts texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        var de = Clean(texts.De);
        var main = de.Length > 0 ? de : new[] { Clean(texts.En), Clean(texts.Fr), Clean(texts.It) }.FirstOrDefault(text => text.Length > 0) ?? string.Empty;
        var translations = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (language, text) in new[] { ("fr", Clean(texts.Fr)), ("it", Clean(texts.It)), ("en", Clean(texts.En)) })
        {
            if (text.Length > 0 && !string.Equals(text, main, StringComparison.Ordinal))
            {
                translations[language] = text;
            }
        }

        return (main, translations, de.Length == 0 && main.Length > 0);
    }

    /// <summary>Hex-Text des Exportskripts als Bytes (auch mit «0x»); leer ohne Inhalt.</summary>
    /// <exception cref="FormatException">Kein gültiger Hex-Text.</exception>
    public static byte[] FromHex(string? hex)
    {
        var text = (hex ?? string.Empty).Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }

        return text.Length == 0 ? [] : Convert.FromHexString(text);
    }

    /// <summary>Dezimalzahl, leer (fehlend oder NULL) ergibt <c>null</c>.</summary>
    public static decimal? NullableDecimal(JsonElement row, string name) =>
        !row.TryGetProperty(name, out var value) || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
            ? null
            : value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString())
                ? null
                : OrderJson.Decimal(row, name);

    /// <summary>Datum im Tag des Altsystems (Ortszeit ohne Zone).</summary>
    public static DateOnly? Day(DateTime? value) => OrderLegacyValues.Date(value);

    private static string Clean(string? value) => (value ?? string.Empty).Trim();

    private static string Join(string prefix, string text) => text.Length == 0 ? prefix : prefix + ": " + text;
}

/// <summary>
/// Zuordnung der WMS-Benutzer zu Helios-Benutzern (Entwurf 7.3): über die Personal-Nr. (<c>intAbacusID</c> =
/// <c>AbacusNumber</c>), sonst über den Benutzernamen (ohne Gross/klein). Keine automatische Anlage (Q-WK-6).
/// </summary>
public sealed class WmsUserMatcher
{
    private readonly Dictionary<int, Guid> _byAbacus;
    private readonly Dictionary<string, Guid> _byName;

    public WmsUserMatcher(IEnumerable<(Guid Id, int? AbacusNumber, string UserName)> users)
    {
        _byAbacus = Index(users, out var byName);
        _byName = byName;
    }

    /// <summary>Die Helios-Id und der Weg der Zuordnung («Personal-Nr.», «Benutzername»); ohne Treffer <c>null</c>.</summary>
    public (Guid Id, string Way)? Match(int abacusNumber, string? userName)
    {
        if (abacusNumber > 0 && _byAbacus.TryGetValue(abacusNumber, out var byAbacus))
        {
            return (byAbacus, "Personal-Nr.");
        }

        var name = (userName ?? string.Empty).Trim();
        return name.Length > 0 && _byName.TryGetValue(name, out var byName) ? (byName, "Benutzername") : null;
    }

    private static Dictionary<int, Guid> Index(IEnumerable<(Guid Id, int? AbacusNumber, string UserName)> users, out Dictionary<string, Guid> byName)
    {
        ArgumentNullException.ThrowIfNull(users);
        var byAbacus = new Dictionary<int, Guid>();
        byName = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
        var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, abacus, userName) in users)
        {
            if (abacus is > 0)
            {
                byAbacus.TryAdd(abacus.Value, id);
            }

            var name = (userName ?? string.Empty).Trim();
            if (name.Length > 0 && !byName.TryAdd(name, id) && byName[name] != id)
            {
                ambiguous.Add(name);
            }
        }

        // Ein Name, der mehreren Benutzern gehört, ordnet nicht zu.
        foreach (var name in ambiguous)
        {
            byName.Remove(name);
        }

        return byAbacus;
    }
}

/// <summary>
/// Altschlüssel einer Entität (<c>wms_legacy_keys</c>): die vorhandenen und die in diesem Lauf gesetzten. Gespeichert
/// werden nur die Änderungen (<see cref="Changes"/>), damit ein wiederholter Lauf nichts doppelt anlegt.
/// </summary>
internal sealed class WmsKeyBook(string entity, IReadOnlyDictionary<int, Guid> existing)
{
    private readonly Dictionary<int, Guid> _current = new(existing);
    private readonly Dictionary<int, Guid> _changes = [];

    public string Entity { get; } = entity;

    public IReadOnlyDictionary<int, Guid> Current => _current;

    public IReadOnlyDictionary<int, Guid> Changes => _changes;

    public bool TryGet(int legacyId, out Guid targetId) => _current.TryGetValue(legacyId, out targetId);

    /// <summary>Setzt die Zuordnung; nur eine neue oder geänderte zählt als Änderung.</summary>
    public void Set(int legacyId, Guid targetId)
    {
        if (_current.TryGetValue(legacyId, out var known) && known == targetId)
        {
            return;
        }

        _current[legacyId] = targetId;
        _changes[legacyId] = targetId;
    }

    /// <summary>Nach dem Speichern: die Änderungen sind übernommen.</summary>
    public void Saved() => _changes.Clear();
}

/// <summary>Übersetzungen im Format von <c>translations jsonb</c> (Sprachkürzel → Felder; Entwurf 3.4).</summary>
public static class WmsImportJson
{
    /// <summary>
    /// Baut das Objekt aus den abweichenden Übersetzungen je Feld (z. B. <c>Name</c>, <c>Description</c>);
    /// ohne Übersetzung <c>null</c>.
    /// </summary>
    public static string? Translations(params (string Field, IReadOnlyDictionary<string, string> ByLanguage)[] fields)
    {
        var result = new SortedDictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal);
        foreach (var (field, byLanguage) in fields)
        {
            foreach (var (language, text) in byLanguage)
            {
                if (!result.TryGetValue(language, out var texts))
                {
                    texts = new SortedDictionary<string, string>(StringComparer.Ordinal);
                    result[language] = texts;
                }

                texts[field] = text;
            }
        }

        return result.Count == 0 ? null : JsonSerializer.Serialize(result);
    }
}
