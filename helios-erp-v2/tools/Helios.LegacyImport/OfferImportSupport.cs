using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Helios.LegacyImport;

// Gemeinsame Hilfen der drei Übernahmen der Offerte (Befehle «offers», «offer-positions»,
// «offer-calculations»; Entwurf Offerte, Abschnitt 7): Schalter, Lesen grosser Exporte in
// Blöcken, Audit-Angaben, Nachführen unberührter Zeilen und Bericht.

/// <summary>
/// Schalter der Übernahme der Offerten (Befehl «offers»): Stichjahr der Übernahme und Stichjahr der
/// Texte (Register C-044). Ohne Schalter werden alle Offerten mit allen Texten übernommen.
/// </summary>
/// <param name="FromYear">
/// <c>--from-year</c>: Offerten mit einem Offertdatum vor diesem Jahr werden weder übernommen noch
/// nachgeführt; <c>null</c> = alle.
/// </param>
/// <param name="TextsFromYear">
/// <c>--texts-from-year</c>: Offerten mit einem Offertdatum vor diesem Jahr werden ohne die sieben
/// Texte und ohne die «weiteren Angaben» der Etappen übernommen; <c>null</c> = alle mit Texten.
/// </param>
public sealed record OfferImportOptions(int? FromYear, int? TextsFromYear)
{
    public const string FromYearOption = "--from-year";

    public const string TextsFromYearOption = "--texts-from-year";

    /// <summary>Kleinstes und grösstes zulässiges Stichjahr.</summary>
    public const int MinimumYear = 1900;

    public const int MaximumYear = 9999;

    /// <summary>Alle Offerten mit allen Texten.</summary>
    public static OfferImportOptions All { get; } = new(null, null);

    /// <summary>Die Offerte liegt im Stichjahr oder danach.</summary>
    public bool Includes(DateOnly offerDate) => FromYear is not { } year || offerDate.Year >= year;

    /// <summary>Die Texte der Offerte werden übernommen.</summary>
    public bool TakesTexts(DateOnly offerDate) => TextsFromYear is not { } year || offerDate.Year >= year;

    /// <summary>
    /// Liest die Schalter aus der Befehlszeile. Andere Angaben werden übergangen.
    /// </summary>
    /// <exception cref="ArgumentException">Ein Schalter ohne gültiges Jahr.</exception>
    public static OfferImportOptions Parse(IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        return new OfferImportOptions(ReadYear(arguments, FromYearOption), ReadYear(arguments, TextsFromYearOption));
    }

    private static int? ReadYear(IReadOnlyList<string> arguments, string option)
    {
        var index = -1;
        for (var position = 0; position < arguments.Count; position++)
        {
            if (string.Equals(arguments[position], option, StringComparison.Ordinal))
            {
                index = position;
            }
        }

        if (index < 0)
        {
            return null;
        }

        if (index + 1 >= arguments.Count
            || !int.TryParse(arguments[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var year)
            || year is < MinimumYear or > MaximumYear)
        {
            throw new ArgumentException($"{option} erwartet ein vierstelliges Jahr, z. B. «{option} 2015».", nameof(arguments));
        }

        return year;
    }
}

/// <summary>
/// Liest einen Export (JSON-Liste flacher Objekte) Zeile für Zeile, ohne die Datei ganz in den
/// Speicher zu laden. Der Text-Export der Offerten kann sehr gross sein (<c>tblTextDetail</c> hat
/// im Altsystem 4.9 GB).
/// </summary>
public sealed class OfferJsonRows<TRow> : IAsyncDisposable
    where TRow : class
{
    private const int BufferSize = 1 << 16;

    private readonly FileStream _stream;
    private readonly IAsyncEnumerator<JsonElement> _rows;
    private readonly Func<JsonElement, TRow> _parse;

    private OfferJsonRows(FileStream stream, IAsyncEnumerator<JsonElement> rows, Func<JsonElement, TRow> parse, string fileName)
    {
        _stream = stream;
        _rows = rows;
        _parse = parse;
        FileName = fileName;
    }

    /// <summary>Name der Datei, für Meldungen.</summary>
    public string FileName { get; }

    /// <summary>Anzahl bisher gelesener Zeilen.</summary>
    public int RowNumber { get; private set; }

    /// <summary>Öffnet die Datei. Sie muss vorhanden sein.</summary>
    public static OfferJsonRows<TRow> Open(string path, Func<JsonElement, TRow> parse, CancellationToken cancellationToken)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var rows = JsonSerializer.DeserializeAsyncEnumerable<JsonElement>(stream, cancellationToken: cancellationToken).GetAsyncEnumerator(cancellationToken);
        return new OfferJsonRows<TRow>(stream, rows, parse, Path.GetFileName(path));
    }

    /// <summary>Die nächste Zeile oder <c>null</c> am Ende der Datei.</summary>
    /// <exception cref="InvalidDataException">Die Datei ist kein JSON oder eine Zeile ist nicht lesbar.</exception>
    public async ValueTask<TRow?> NextAsync()
    {
        try
        {
            if (!await _rows.MoveNextAsync())
            {
                return null;
            }
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"{FileName} ist keine gültige JSON-Liste (nach Zeile {RowNumber}): {exception.Message}", exception);
        }

        RowNumber++;
        var element = _rows.Current;
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException($"{FileName}, Zeile {RowNumber}: kein flaches Objekt.");
        }

        try
        {
            return _parse(element);
        }
        catch (Exception exception) when (exception is FormatException or OverflowException or InvalidOperationException)
        {
            throw new InvalidDataException($"{FileName}, Zeile {RowNumber}: {exception.Message}", exception);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _rows.DisposeAsync();
        await _stream.DisposeAsync();
    }
}

/// <summary>
/// Liest einen nach einem Schlüssel aufsteigend sortierten Export gruppenweise mit: Zu jedem
/// angefragten Schlüssel (aufsteigend) liefert er die Zeilen mit diesem Schlüssel und übergeht
/// Zeilen kleinerer Schlüssel, die niemand anfragt (z. B. Texte nicht übernommener Offerten).
/// </summary>
/// <remarks>
/// So stehen von einer Datei nie mehr Zeilen im Speicher als die einer Offerte. Ist die Datei nicht
/// sortiert, bricht der Lauf ab; bereits gespeicherte Blöcke bleiben, ein neuer Lauf setzt fort.
/// </remarks>
public sealed class OfferSortedGroups<TRow>
    where TRow : class
{
    private readonly OfferJsonRows<TRow> _rows;
    private readonly Func<TRow, int> _key;
    private readonly string _keyName;
    private TRow? _pending;
    private int _lastKey = int.MinValue;
    private int _lastRequested = int.MinValue;
    private bool _done;

    public OfferSortedGroups(OfferJsonRows<TRow> rows, Func<TRow, int> key, string keyName)
    {
        _rows = rows;
        _key = key;
        _keyName = keyName;
    }

    /// <summary>Zeilen, deren Schlüssel nie angefragt wurde.</summary>
    public int SkippedRows { get; private set; }

    /// <summary>Gelesene Zeilen insgesamt.</summary>
    public int ReadRows => _rows.RowNumber;

    /// <summary>Die Zeilen mit diesem Schlüssel; Schlüssel werden aufsteigend angefragt.</summary>
    public async Task<List<TRow>> TakeAsync(int key)
    {
        if (key < _lastRequested)
        {
            throw new InvalidOperationException("Die Schlüssel müssen aufsteigend angefragt werden.");
        }

        _lastRequested = key;
        var group = new List<TRow>();
        while (await PeekAsync() is { } row)
        {
            var rowKey = _key(row);
            if (rowKey > key)
            {
                break;
            }

            if (rowKey < key)
            {
                SkippedRows++;
            }
            else
            {
                group.Add(row);
            }

            _pending = null;
        }

        return group;
    }

    /// <summary>Liest die Datei zu Ende; die restlichen Zeilen zählen als übergangen.</summary>
    public async Task DrainAsync()
    {
        while (await PeekAsync() is not null)
        {
            SkippedRows++;
            _pending = null;
        }
    }

    private async ValueTask<TRow?> PeekAsync()
    {
        if (_pending is not null || _done)
        {
            return _pending;
        }

        var next = await _rows.NextAsync();
        if (next is null)
        {
            _done = true;
            return null;
        }

        var key = _key(next);
        if (key < _lastKey)
        {
            throw new InvalidDataException(
                $"{_rows.FileName} ist nicht nach {_keyName} sortiert (Zeile {_rows.RowNumber}). " +
                "Den Export mit der Abfrage aus tools/Helios.LegacyImport/exports wiederholen; bereits gespeicherte Blöcke bleiben, ein neuer Lauf setzt fort.");
        }

        _lastKey = key;
        _pending = next;
        return next;
    }
}

/// <summary>Werte aus den Exporten, die <see cref="LegacyJson"/> nicht liest.</summary>
internal static class OfferLegacyJson
{
    /// <summary>Dezimalzahl als Zahl oder als Text mit Punkt; leer = 0.</summary>
    public static decimal ReadDecimal(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return 0m;
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                return value.GetDecimal();

            case JsonValueKind.String:
                var text = (value.GetString() ?? string.Empty).Trim();
                if (text.Length == 0)
                {
                    return 0m;
                }

                return decimal.TryParse(text, NumberStyles.Number | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : throw new FormatException($"{name} ist keine Zahl.");

            default:
                return 0m;
        }
    }

    /// <summary>Ganze Zahl; leer = 0.</summary>
    public static int ReadInt(JsonElement row, string name) => LegacyJson.ReadInt(row, name) ?? 0;
}

/// <summary>Audit-Angaben der übernommenen Zeilen und die Prüfung «seit der Übernahme unberührt».</summary>
internal static class OfferImportStamps
{
    public const int UserNameMaxLength = 100;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>Ortszeit des Altsystems als Zeitpunkt (UTC).</summary>
    public static DateTimeOffset ToOffset(DateTime local)
    {
        var value = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    /// <summary>
    /// Name in den Änderungs-Angaben einer übernommenen Zeile: immer mit «altsystem:» davor, damit
    /// ein späterer Lauf die Zeile als unberührt erkennt, auch wenn der Benutzer des Altsystems im
    /// neuen System denselben Namen trägt. Eine Änderung in der Maske schreibt den Namen ohne Vorsatz.
    /// </summary>
    public static string ModifiedBy(LegacyStamp stamp) =>
        Limit(stamp.UpdatedBy.StartsWith(LegacyJson.LegacyUserPrefix, StringComparison.Ordinal)
            ? stamp.UpdatedBy
            : LegacyJson.LegacyUserPrefix + stamp.UpdatedBy);

    /// <summary>Setzt Erstell- und Änderungs-Angaben aus dem Altsystem; fehlt das Erstelldatum, setzt sie der Speicher-Interceptor.</summary>
    public static void Apply(IAuditStamp entity, LegacyStamp stamp)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(stamp);
        if (stamp.CreatedAt is { } createdAt)
        {
            entity.SetCreated(ToOffset(createdAt), Limit(stamp.CreatedBy));
        }

        if (stamp.UpdatedAt is { } updatedAt)
        {
            entity.SetModified(ToOffset(updatedAt), ModifiedBy(stamp));
        }
    }

    /// <summary>
    /// Die Zeile trägt noch die Änderungs-Angaben der Übernahme: keine, die des Altsystems
    /// («altsystem:…») oder die eines Laufs dieses Werkzeugs. Jeder andere Name heisst: im neuen
    /// System geändert; solche Zeilen führt die Übernahme nie nach.
    /// </summary>
    public static bool IsUntouchedSinceImport(string? modifiedBy) => LegacyPriceLists.IsImportStamp(modifiedBy);

    /// <summary>Name für die Audit-Felder, gekürzt auf die Spaltenlänge.</summary>
    public static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}

/// <summary>
/// Nachführen einer bereits übernommenen, seit der Übernahme unberührten Zeile: Die Werte einer aus
/// den heutigen Altdaten neu gebildeten Entität (über die Fabriken <c>…FromLegacy</c> der Domäne
/// geprüft) werden in die gespeicherte Zeile übernommen.
/// </summary>
/// <remarks>
/// Übernommen werden nur gespeicherte Eigenschaften der Entität selbst. Schlüssel, Fremdschlüssel,
/// Versionsmarken, Mandant, Audit- und Löschangaben sowie der Schlüssel des Altsystems bleiben
/// immer unverändert; weitere schliesst der Aufrufer aus (z. B. Nummern, die eindeutig sein müssen).
/// Die Domäne kennt dafür keine eigene Methode; das Werkzeug geht über EF Core, damit für die
/// Altdaten dieselben Regeln gelten wie bei der ersten Übernahme.
/// </remarks>
internal static class OfferEntitySync
{
    private static readonly HashSet<string> ProtectedProperties = new(StringComparer.Ordinal)
    {
        "Id", "TenantId", "LegacyId", "CreatedAt", "CreatedBy", "ModifiedAt", "ModifiedBy", "IsDeleted", "DeletedAt",
        "DeletedBy", "Version",
    };

    /// <summary>Übernimmt die Werte von <paramref name="source"/> in die verfolgte Zeile.</summary>
    /// <param name="target">Die gespeicherte, verfolgte Zeile.</param>
    /// <param name="source">Die aus den heutigen Altdaten gebildete, nicht verfolgte Entität.</param>
    /// <param name="excluded">Weitere Eigenschaften, die unverändert bleiben.</param>
    /// <param name="apply"><c>false</c>: nur zählen, was sich unterscheidet, nichts ändern.</param>
    /// <returns>Anzahl geänderter (bzw. abweichender) Eigenschaften.</returns>
    public static int CopyValues(EntityEntry target, object source, IReadOnlyCollection<string>? excluded = null, bool apply = true)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(source);

        var changed = 0;
        foreach (var property in target.Metadata.GetProperties())
        {
            if (property.IsPrimaryKey()
                || property.IsForeignKey()
                || property.IsConcurrencyToken
                || property.IsShadowProperty()
                || ProtectedProperties.Contains(property.Name)
                || (excluded?.Contains(property.Name) ?? false))
            {
                continue;
            }

            object? value;
            if (property.PropertyInfo is { } propertyInfo)
            {
                value = propertyInfo.GetValue(source);
            }
            else if (property.FieldInfo is { } fieldInfo)
            {
                value = fieldInfo.GetValue(source);
            }
            else
            {
                continue;
            }

            var entry = target.Property(property.Name);
            if (property.GetValueComparer().Equals(entry.CurrentValue, value))
            {
                continue;
            }

            if (apply)
            {
                entry.CurrentValue = value;
            }

            changed++;
        }

        return changed;
    }

    /// <summary>
    /// Kennzeichnet eine Zeile als gelöscht, die keine öffentliche Löschmethode hat (Etappe,
    /// Etappenadresse, Zeile der Kalkulation). Sie bleibt als Historie erhalten.
    /// </summary>
    public static void MarkDeleted(EntityEntry entry, DateTimeOffset deletedAt, string deletedBy)
    {
        ArgumentNullException.ThrowIfNull(entry);
        entry.Property("IsDeleted").CurrentValue = true;
        entry.Property("DeletedAt").CurrentValue = deletedAt;
        entry.Property("DeletedBy").CurrentValue = OfferImportStamps.Limit(deletedBy);
    }
}

/// <summary>Eine Feststellung des Berichts: Text, Anzahl und die Schlüssel des Altsystems.</summary>
/// <param name="Text">Was festgestellt wurde, ohne Inhalte.</param>
/// <param name="Key">Spalte des Altsystems, deren Schlüssel <paramref name="LegacyIds"/> nennt.</param>
/// <param name="Count">Anzahl der betroffenen Zeilen.</param>
/// <param name="LegacyIds">Die betroffenen Zeilen (Schlüssel des Altsystems), aufsteigend.</param>
/// <param name="MissingKeys">Bei fehlenden Verweisen: die alten Schlüssel, die es im neuen System nicht gibt.</param>
public sealed record OfferImportFinding(string Text, string Key, int Count, IReadOnlyList<int> LegacyIds, IReadOnlyList<int> MissingKeys);

/// <summary>Verlorene Formatierung eines Textes bei der Umwandlung aus RTF; ohne Inhalt.</summary>
/// <param name="OfferLegacyId"><c>intQuotationID</c>.</param>
/// <param name="StageLegacyId"><c>intQuotationTaskID</c> bei den «weiteren Angaben» einer Etappe.</param>
/// <param name="Field">Feld des neuen Systems, z. B. <c>IntroText</c>.</param>
/// <param name="Language">Sprache des übernommenen Textes.</param>
/// <param name="Lost">Arten der verlorenen Formatierung, z. B. «Schriftart», «Bild».</param>
public sealed record OfferFormattingLoss(int OfferLegacyId, int? StageLegacyId, string Field, string Language, IReadOnlyList<string> Lost);

/// <summary>Bericht eines Laufs der Übernahme der Offerte. Nennt Zeilen nur mit ihrem Schlüssel des Altsystems.</summary>
public sealed class OfferImportReport
{
    public string Command { get; init; } = string.Empty;

    public string Tables { get; init; } = string.Empty;

    public bool DryRun { get; init; }

    public int? FromYear { get; init; }

    public int? TextsFromYear { get; init; }

    /// <summary>Zeilen der führenden Datei (Offerten bzw. übernommene Offerten).</summary>
    public int SourceRows { get; set; }

    /// <summary>Neu übernommene Zeilen der führenden Tabelle.</summary>
    public int Imported { get; set; }

    /// <summary>Bereits übernommene, unberührte Zeilen, die nachgeführt wurden.</summary>
    public int Refreshed { get; set; }

    /// <summary>Bereits übernommene Zeilen ohne Unterschied zu den Altdaten.</summary>
    public int Unchanged { get; set; }

    /// <summary>Im Altsystem gelöschte, unberührte Zeilen, die als gelöscht gekennzeichnet wurden.</summary>
    public int MarkedDeleted { get; set; }

    /// <summary>Übergangene Zeilen (gelöscht, andere Firma, ausserhalb des Stichjahrs, ohne Nummer usw.).</summary>
    public int Skipped { get; set; }

    public int Failed { get; set; }

    /// <summary>Zählerstände je Sachverhalt, z. B. übernommene Etappen.</summary>
    public SortedDictionary<string, int> Counts { get; } = new(StringComparer.Ordinal);

    public List<OfferImportFinding> Findings { get; } = [];

    public List<OfferFormattingLoss> FormattingLost { get; } = [];

    /// <summary>Weitere Hinweise ohne Inhalte.</summary>
    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"{Command} ({Tables}): {SourceRows} Quellzeilen, {Imported} übernommen, {Refreshed} nachgeführt, {Unchanged} unverändert, " +
        $"{MarkedDeleted} als gelöscht gekennzeichnet, {Skipped} übergangen, {Failed} fehlgeschlagen" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>
/// Sammelt die Feststellungen eines Laufs oder einer einzelnen Offerte. Die Feststellungen einer
/// Offerte zählen erst, wenn sie gespeichert ist (<see cref="Merge"/>).
/// </summary>
internal sealed class OfferImportNotes
{
    private readonly SortedDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public SortedDictionary<string, int> Counts { get; } = new(StringComparer.Ordinal);

    public List<OfferFormattingLoss> FormattingLost { get; } = [];

    /// <summary>Hält eine Feststellung zu einer Zeile fest.</summary>
    /// <param name="text">Was festgestellt wurde, ohne Inhalte.</param>
    /// <param name="key">Spalte des Schlüssels, z. B. <c>intQuotationID</c>.</param>
    /// <param name="legacyId">Die betroffene Zeile.</param>
    /// <param name="missingKey">Bei einem fehlenden Verweis: der alte Schlüssel des Verweises.</param>
    public void Add(string text, string key, int legacyId, int? missingKey = null)
    {
        var name = key + ": " + text;
        if (!_entries.TryGetValue(name, out var entry))
        {
            entry = new Entry(text, key);
            _entries[name] = entry;
        }

        entry.Ids.Add(legacyId);
        if (missingKey is { } missing)
        {
            entry.MissingKeys.Add(missing);
        }
    }

    public void Count(string name, int delta = 1)
    {
        Counts.TryGetValue(name, out var count);
        Counts[name] = count + delta;
    }

    public void Merge(OfferImportNotes other)
    {
        ArgumentNullException.ThrowIfNull(other);
        foreach (var (name, entry) in other._entries)
        {
            if (!_entries.TryGetValue(name, out var target))
            {
                target = new Entry(entry.Text, entry.Key);
                _entries[name] = target;
            }

            target.Ids.UnionWith(entry.Ids);
            target.MissingKeys.UnionWith(entry.MissingKeys);
        }

        foreach (var (name, count) in other.Counts)
        {
            Count(name, count);
        }

        FormattingLost.AddRange(other.FormattingLost);
    }

    /// <summary>Überträgt alles in den Bericht.</summary>
    public void WriteTo(OfferImportReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        foreach (var entry in _entries.Values)
        {
            report.Findings.Add(new OfferImportFinding(entry.Text, entry.Key, entry.Ids.Count, entry.Ids.ToList(), entry.MissingKeys.ToList()));
        }

        foreach (var (name, count) in Counts)
        {
            report.Counts[name] = count;
        }

        report.FormattingLost.AddRange(FormattingLost
            .OrderBy(loss => loss.OfferLegacyId)
            .ThenBy(loss => loss.StageLegacyId ?? 0)
            .ThenBy(loss => loss.Field, StringComparer.Ordinal));
    }

    private sealed class Entry(string text, string key)
    {
        public string Text { get; } = text;

        public string Key { get; } = key;

        public SortedSet<int> Ids { get; } = [];

        public SortedSet<int> MissingKeys { get; } = [];
    }
}

/// <summary>Gemeinsame Abläufe: Firma des Mandanten, Ausgabe von Zusammenfassung und Bericht.</summary>
internal static class OfferImportRun
{
    /// <summary>Firma des Altsystems, die gilt, wenn der Mandant mit keiner verknüpft ist.</summary>
    public const int DefaultLegacyCompanyId = 1;

    /// <summary>So viele Schlüssel nennt die Konsole je Feststellung; der Bericht nennt alle.</summary>
    private const int ConsoleIdLimit = 20;

    /// <summary>
    /// Die Firma des Altsystems, zu der der Mandant gehört (steht seit dem Befehl «identity» an der
    /// Firma); ohne Verknüpfung Firma 1.
    /// </summary>
    public static async Task<int> FindLegacyCompanyIdAsync(SystemAdminDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var companyKey = Helios.Shared.Domain.Primitives.TenantId.From(tenantId);
        var company = await context.Companies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Id == companyKey, cancellationToken);

        return company?.LegacyId ?? DefaultLegacyCompanyId;
    }

    /// <summary>Gibt Zusammenfassung und Feststellungen aus, schreibt den Bericht und liefert den Exit-Code.</summary>
    public static async Task<int> FinishAsync(OfferImportReport report, string? reportPath, CancellationToken cancellationToken)
    {
        Console.WriteLine(report.Summary());
        foreach (var (name, count) in report.Counts)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  {name}: {count}"));
        }

        foreach (var finding in report.Findings)
        {
            var shown = string.Join(", ", finding.LegacyIds.Take(ConsoleIdLimit).Select(id => id.ToString(CultureInfo.InvariantCulture)));
            var more = finding.Count > ConsoleIdLimit
                ? string.Create(CultureInfo.InvariantCulture, $" und {finding.Count - ConsoleIdLimit} weitere")
                : string.Empty;
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"  ! {finding.Text}: {finding.Count} ({finding.Key}: {shown}{more})."));
        }

        foreach (var issue in report.Issues)
        {
            Console.WriteLine("  ! " + issue);
        }

        if (report.FormattingLost.Count > 0)
        {
            var kinds = report.FormattingLost
                .SelectMany(loss => loss.Lost)
                .GroupBy(kind => kind, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group => string.Create(CultureInfo.InvariantCulture, $"{group.Key} {group.Count()}"));
            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"  ! Texte mit verlorener Formatierung: {report.FormattingLost.Count} ({string.Join(", ", kinds)}); Einzelheiten im Bericht."));
        }

        if (reportPath is not null)
        {
            var jsonOptions = new JsonSerializerOptions
            {
                WriteIndented = true,

                // Umlaute lesbar statt als Escape-Folge; der Bericht wird von Menschen geprüft.
                Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            };

            var fullPath = Path.GetFullPath(reportPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            await using (var stream = File.Create(fullPath))
            {
                await JsonSerializer.SerializeAsync(stream, report, jsonOptions, cancellationToken);
            }

            Console.WriteLine($"Bericht: {fullPath}");
        }

        return report.Failed > 0 ? 2 : 0;
    }

    /// <summary>Kurzer Grund eines gescheiterten Speicherns, ohne Werte der Zeile (die Fehlermeldung der Datenbank enthält sie).</summary>
    public static string SaveFailureReason(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is Npgsql.PostgresException postgres)
            {
                return string.IsNullOrEmpty(postgres.ConstraintName)
                    ? $"Datenbank {postgres.SqlState}"
                    : $"Datenbank {postgres.SqlState} ({postgres.ConstraintName})";
            }
        }

        return exception.GetType().Name;
    }
}
