using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Domain.Types;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblItemGroup</c>, wie sie <c>exports/item-groups.tblItemGroup.sql</c> liefert.</summary>
/// <param name="TypeNumber"><c>intType</c>: Nummer des Werts im Typ 1078; leer gilt als 0 (kein Typ), wie in <c>usp_ITEM_GetItemGroup</c>.</param>
public sealed record LegacyItemGroupRow(
    int Id,
    int TypeNumber,
    string? Number,
    string? TextDe,
    string? TextDefault,
    string? TextEn,
    string? TextFr,
    string? TextIt,
    bool IsOrderable,
    bool IsAccessories,
    bool IsWarehouseRent,
    int SortOrder,
    int CompanyId,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static IReadOnlyList<LegacyItemGroupRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"'{path}' enthält keine Liste von Zeilen.");
        }

        try
        {
            return document.RootElement.EnumerateArray().Select(Parse).ToList();
        }
        catch (Exception exception) when (exception is FormatException or OverflowException or InvalidOperationException)
        {
            throw new InvalidDataException($"'{path}' ist nicht lesbar: {exception.Message}", exception);
        }
    }

    private static LegacyItemGroupRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intItemGrpID"),
            LegacyJson.ReadInt(row, "intType") ?? 0,
            LegacyJson.ReadText(row, "strNo"),
            LegacyJson.ReadText(row, "strTextDe"),
            LegacyJson.ReadText(row, "strTextDefault"),
            LegacyJson.ReadText(row, "strTextEn"),
            LegacyJson.ReadText(row, "strTextFr"),
            LegacyJson.ReadText(row, "strTextIt"),
            LegacyJson.ReadFlag(row, "IsOrderable"),
            LegacyJson.ReadFlag(row, "IsAccessories"),
            LegacyJson.ReadFlag(row, "IsWarehouseRent"),
            LegacyJson.ReadInt(row, "intSort") ?? 0,
            LegacyJson.ReadInt(row, "intCompanyID") ?? 0,
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row));
}

/// <summary>
/// Übernimmt Artikelgruppen aus <c>tblItemGroup</c> (Befehl <c>item-groups</c>).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Gelesen wird <c>&lt;Export-Ordner&gt;/tblItemGroup.json</c>, nie eine Datenbank des Altsystems.</item>
/// <item>Wiederholbar: bereits übernommene Zeilen (erkannt an <c>intItemGrpID</c>) werden übersprungen.</item>
/// <item>
/// Enthält der Export Gruppen mehrerer Firmen, gilt die Firma, deren Schlüssel des Altsystems
/// an der Firma des Mandanten steht (Befehl «identity»), sonst Firma 1.
/// </item>
/// <item>
/// Typ: <c>intType</c> wird unverändert als Nummer übernommen (leer = 0 = kein Typ). Nummern, zu
/// denen der Typ «Artikelgruppentyp» (Schlüssel 1078) im neuen System keinen aktiven Wert hat,
/// nennt der Bericht; dazu vorher den Befehl «types» ausführen.
/// </item>
/// <item>
/// Beschreibung: der deutsche Text, sonst der Text in der Standardsprache der Firma (wie
/// <c>udf_SYST_GetOneText</c> mit Arbeitssprache Deutsch), auf eine Zeile gebracht und nötigenfalls
/// auf die Höchstlänge gekürzt. Texte in weiteren Sprachen werden nicht übernommen; der Bericht
/// nennt die betroffenen Zeilen.
/// </item>
/// <item>Gelöschte Zeilen (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen.</item>
/// <item>
/// Die Beschreibung ist neu unter den aktiven Gruppen eines Typs eindeutig. Trägt eine weitere
/// aktive Zeile desselben Typs dieselbe Beschreibung, erhält sie den Schlüssel des Altsystems angehängt.
/// </item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, ohne Inhalte.</item>
/// </list>
/// </remarks>
public static class ItemGroupImport
{
    public const string Command = "item-groups";

    /// <summary>Datei im Export-Ordner, die das Export-Script liefert.</summary>
    public const string SourceFileName = "tblItemGroup.json";

    /// <summary>Gruppenschlüssel des Typs «Artikelgruppentyp» in der Maske «Typen».</summary>
    public const int ItemGroupTypeKey = 1078;

    /// <summary>Firma des Altsystems, die gilt, wenn der Mandant mit keiner verknüpft ist.</summary>
    public const int DefaultLegacyCompanyId = 1;

    private const string Table = "tblItemGroup";
    private const int UserNameMaxLength = 100;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>Führt die Übernahme aus und gibt den Exit-Code zurück (0 = in Ordnung, 1 = Abbruch, 2 = Zeilen fehlgeschlagen).</summary>
    public static async Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);

        ImportReport report;
        try
        {
            if (tenantId == Guid.Empty)
            {
                throw new InvalidDataException("Die Id der Firma im neuen System (--tenant) fehlt.");
            }

            var sourceFile = Path.Combine(exportDirectory, SourceFileName);
            if (!File.Exists(sourceFile))
            {
                throw new InvalidDataException($"Die Datei '{sourceFile}' fehlt.");
            }

            IReadOnlyList<LegacyItemGroupRow> rows;
            try
            {
                rows = LegacyItemGroupRow.ReadFile(sourceFile);
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"'{sourceFile}' ist kein gültiges JSON: {exception.Message}", exception);
            }

            var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
            var legacyCompanyId = await FindLegacyCompanyIdAsync(systemAdmin, tenantId, cancellationToken);
            var typeNumbers = await FindTypeNumbersAsync(systemAdmin, tenantId, cancellationToken);

            var context = services.GetRequiredService<ItemDbContext>();
            report = await ImportAsync(context, rows, tenantId, legacyCompanyId, typeNumbers, dryRun, cancellationToken);
        }
        catch (InvalidDataException exception)
        {
            // Abbruch, bevor etwas gespeichert wurde.
            Console.Error.WriteLine("Abbruch: " + exception.Message);
            return 1;
        }

        Console.WriteLine(report.Summary());
        foreach (var issue in report.Issues)
        {
            Console.WriteLine("  ! " + issue);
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
            await File.WriteAllTextAsync(fullPath, JsonSerializer.Serialize(report, jsonOptions), cancellationToken);
            Console.WriteLine($"Bericht: {fullPath}");
        }

        return report.Failed > 0 ? 2 : 0;
    }

    /// <summary>Übernimmt die Zeilen in den Kontext und speichert, ausser im Probelauf.</summary>
    /// <param name="legacyCompanyId">
    /// Firma des Altsystems, deren Gruppen übernommen werden, wenn der Export mehrere Firmen enthält.
    /// </param>
    /// <param name="knownTypeNumbers">
    /// Nummern der aktiven Werte des Typs «Artikelgruppentyp» im neuen System; <c>null</c>, wenn es
    /// den Typ dort (noch) nicht gibt.
    /// </param>
    public static async Task<ImportReport> ImportAsync(
        ItemDbContext context,
        IReadOnlyList<LegacyItemGroupRow> rows,
        Guid tenantId,
        int legacyCompanyId,
        IReadOnlySet<int>? knownTypeNumbers,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);

        var duplicateIds = rows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicateIds.Count > 0)
        {
            throw new InvalidDataException(
                $"Der Export enthält intItemGrpID mehrfach: {JoinIds(duplicateIds)}.");
        }

        var report = new ImportReport { Table = Table, DryRun = dryRun, SourceRows = rows.Count };

        // Die Übernahme ordnet alle Zeilen einer Firma des neuen Systems zu. Enthält der Export
        // mehrere Firmen des Altsystems, zählt nur die Firma des Mandanten.
        var companies = rows.Select(row => row.CompanyId).Distinct().Order().ToList();
        if (companies.Count > 1)
        {
            var otherCompanies = rows.Count(row => row.CompanyId != legacyCompanyId);
            rows = rows.Where(row => row.CompanyId == legacyCompanyId).ToList();
            report.Issues.Add(
                $"Der Export enthält Gruppen mehrerer Firmen des Altsystems (intCompanyID: {JoinIds(companies)}). " +
                $"Übernommen wird nur intCompanyID {legacyCompanyId}; {otherCompanies} Zeilen anderer Firmen wurden nicht berücksichtigt.");
        }

        var groups = context.Set<ItemGroup>();

        var alreadyImported = (await groups
                .IgnoreQueryFilters()
                .Where(group => group.TenantId == tenantId && group.LegacyId != null)
                .Select(group => group.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // Typ und Beschreibung der aktiven Gruppen, die es im neuen System schon gibt.
        var activeNames = (await groups
                .IgnoreQueryFilters()
                .Where(group => group.TenantId == tenantId && !group.IsDeleted && group.NameKey != "")
                .Select(group => new { group.TypeNumber, group.NameKey })
                .ToListAsync(cancellationToken))
            .Select(entry => (entry.TypeNumber, entry.NameKey))
            .ToHashSet();

        var otherLanguages = new List<int>();
        var withoutType = new List<int>();
        var unknownTypes = new SortedDictionary<int, List<int>>();

        foreach (var row in rows.OrderBy(source => source.Id))
        {
            if (alreadyImported.Contains(row.Id))
            {
                report.Skipped++;
                continue;
            }

            var fullName = ItemGroup.NormalizeName(FirstNonBlank(row.TextDe, row.TextDefault));
            var name = fullName;
            if (name.Length == 0)
            {
                report.Issues.Add(
                    $"Gruppe {row.Id}: keine Beschreibung auf Deutsch oder in der Standardsprache der Firma; ohne Beschreibung übernommen.");
            }

            if (HasOtherLanguageText(row, fullName))
            {
                otherLanguages.Add(row.Id);
            }

            if (name.Length > ItemGroup.NameMaxLength)
            {
                name = name[..ItemGroup.NameMaxLength].TrimEnd();
                report.Issues.Add(
                    $"Gruppe {row.Id}: Die Beschreibung ist länger als {ItemGroup.NameMaxLength} Zeichen und wurde gekürzt.");
            }

            if (!row.IsDeleted && name.Length > 0 && activeNames.Contains((row.TypeNumber, ItemGroup.NormalizeNameKey(name))))
            {
                var suffix = string.Create(CultureInfo.InvariantCulture, $" ({row.Id})");
                var room = ItemGroup.NameMaxLength - suffix.Length;
                name = (name.Length > room ? name[..room].TrimEnd() : name) + suffix;
                report.Issues.Add(
                    $"Gruppe {row.Id}: Die Beschreibung trägt bereits eine andere aktive Gruppe desselben Typs; der Schlüssel des Altsystems wurde angehängt.");
            }

            ItemGroup group;
            try
            {
                group = ItemGroup.Create(
                    ItemGroupId.New(),
                    row.TypeNumber,
                    row.Number,
                    name,
                    row.SortOrder,
                    row.IsOrderable,
                    row.IsAccessories,
                    row.IsWarehouseRent,
                    row.Id);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Gruppe {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            if (!row.IsDeleted && group.NameKey.Length > 0 && !activeNames.Add((group.TypeNumber, group.NameKey)))
            {
                // Auch mit angehängtem Schlüssel nicht eindeutig; kommt in echten Daten praktisch nicht vor.
                report.Failed++;
                report.Issues.Add($"Gruppe {row.Id}: Die Beschreibung ist auch mit angehängtem Schlüssel nicht eindeutig. Nicht übernommen.");
                continue;
            }

            if (!row.IsDeleted)
            {
                if (row.TypeNumber == ItemGroup.NoType)
                {
                    withoutType.Add(row.Id);
                }
                else if (knownTypeNumbers is null || !knownTypeNumbers.Contains(row.TypeNumber))
                {
                    if (!unknownTypes.TryGetValue(row.TypeNumber, out var ids))
                    {
                        ids = [];
                        unknownTypes[row.TypeNumber] = ids;
                    }

                    ids.Add(row.Id);
                }
            }

            group.SetTenant(tenantId);
            group.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                group.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                group.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.ImportedAsDeleted++;
            }

            report.Imported++;
            await groups.AddAsync(group, cancellationToken);
        }

        if (withoutType.Count > 0)
        {
            report.Issues.Add(
                $"{withoutType.Count} aktive Gruppen haben im Altsystem keinen Typ (intType leer oder 0) und wurden ohne Typ übernommen " +
                $"(intItemGrpID: {JoinIds(withoutType)}).");
        }

        foreach (var (typeNumber, ids) in unknownTypes)
        {
            report.Issues.Add(
                $"Typ {typeNumber}: Der Typ «Artikelgruppentyp» (Schlüssel {ItemGroupTypeKey}) hat im neuen System keinen aktiven Wert mit dieser Nummer" +
                $"{(knownTypeNumbers is null ? " (den Typ gibt es dort noch nicht; zuerst den Befehl «types» ausführen)" : string.Empty)}. " +
                $"Die Nummer wurde unverändert übernommen (intItemGrpID: {JoinIds(ids)}).");
        }

        if (otherLanguages.Count > 0)
        {
            report.Issues.Add(
                $"{otherLanguages.Count} Gruppen tragen in Englisch, Französisch oder Italienisch einen Text, der von der übernommenen " +
                $"Beschreibung abweicht; diese Texte wurden nicht übernommen (intItemGrpID: {JoinIds(otherLanguages)}).");
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    /// <summary>
    /// Die Firma des Altsystems, zu der der Mandant gehört (steht seit dem Befehl «identity» an
    /// der Firma); ohne Verknüpfung Firma 1.
    /// </summary>
    private static async Task<int> FindLegacyCompanyIdAsync(SystemAdminDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var companyKey = Helios.Shared.Domain.Primitives.TenantId.From(tenantId);
        var company = await context.Companies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Id == companyKey, cancellationToken);

        return company?.LegacyId ?? DefaultLegacyCompanyId;
    }

    /// <summary>Nummern der aktiven Werte des Typs «Artikelgruppentyp»; <c>null</c>, wenn es den Typ nicht gibt.</summary>
    private static async Task<IReadOnlySet<int>?> FindTypeNumbersAsync(SystemAdminDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var typeGroup = await context.Set<TypeGroup>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(group => group.Values)
            .FirstOrDefaultAsync(
                group => group.TenantId == tenantId && group.Key == ItemGroupTypeKey && !group.IsDeleted,
                cancellationToken);

        return typeGroup?.Values.Where(value => !value.IsDeleted).Select(value => value.Number).ToHashSet();
    }

    private static string? FirstNonBlank(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static bool HasOtherLanguageText(LegacyItemGroupRow row, string name)
    {
        var key = ItemGroup.NormalizeNameKey(name);
        return new[] { row.TextEn, row.TextFr, row.TextIt }
            .Select(ItemGroup.NormalizeNameKey)
            .Any(other => other.Length > 0 && other != key);
    }

    private static string JoinIds(IEnumerable<int> ids) =>
        string.Join(", ", ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
