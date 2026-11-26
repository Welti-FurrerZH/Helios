using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Address.Domain.FilterTerms;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Ergebnis der Übernahme der Filterbegriffe. Der Bericht nennt nur Schlüssel des Altsystems,
/// keine Texte.
/// </summary>
public sealed class FilterTermImportReport
{
    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Zeilen übernommen werden.</summary>
    public int LegacyCompanyId { get; init; }

    /// <summary>Zeilen in <c>tblTextFilterGroup.json</c>.</summary>
    public int SourceGroups { get; init; }

    /// <summary>Zeilen in <c>tblTextFilter.json</c>.</summary>
    public int SourceTerms { get; init; }

    public int GroupsImported { get; set; }

    public int GroupsImportedAsDeleted { get; set; }

    /// <summary>Gruppen, die es im neuen System schon gab (frühere Übernahme oder gleiche Nummer).</summary>
    public int GroupsSkipped { get; set; }

    /// <summary>Gruppen 1 oder 2, die in den Quelldaten fehlen und für ihre Begriffe angelegt wurden.</summary>
    public List<int> StandardGroupsCreated { get; } = [];

    public int TermsImported { get; set; }

    public int TermsImportedAsDeleted { get; set; }

    /// <summary>Begriffe, die bei einem früheren Lauf übernommen wurden.</summary>
    public int TermsSkipped { get; set; }

    /// <summary>Zeilen anderer Firmen des Altsystems (Gruppen und Begriffe); sie werden nicht übernommen.</summary>
    public int SkippedOtherCompany { get; set; }

    public int Failed { get; set; }

    /// <summary>Alte Ids der in diesem Lauf übernommenen Gruppen.</summary>
    public List<int> ImportedGroupLegacyIds { get; } = [];

    /// <summary>Alte Ids der in diesem Lauf übernommenen Begriffe.</summary>
    public List<int> ImportedTermLegacyIds { get; } = [];

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"tblTextFilterGroup: {SourceGroups} Quellzeilen, {GroupsImported} übernommen (davon {GroupsImportedAsDeleted} als gelöscht), " +
        $"{GroupsSkipped} bereits vorhanden; tblTextFilter: {SourceTerms} Quellzeilen, {TermsImported} übernommen " +
        $"(davon {TermsImportedAsDeleted} als gelöscht), {TermsSkipped} übersprungen (bereits vorhanden); " +
        $"{SkippedOtherCompany} Zeilen anderer Firmen ausgelassen (übernommen wird Firma {LegacyCompanyId}), " +
        $"{Failed} fehlgeschlagen{(DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty)}";
}

/// <summary>Zeile aus <c>tblTextFilterGroup.json</c> (Export: <c>exports/filter-terms.tblTextFilterGroup.sql</c>).</summary>
public sealed record LegacyFilterTermGroupRow(int Id, string? Text, int? CompanyId, bool IsDeleted, LegacyStamp Stamp)
{
    public static IReadOnlyList<LegacyFilterTermGroupRow> ReadFile(string path) =>
        LegacyFilterTermJson.ReadRows(path, row => new LegacyFilterTermGroupRow(
            LegacyFilterTermJson.ReadInt(row, "intTextFilterGroupID") ?? throw new FormatException("intTextFilterGroupID fehlt."),
            LegacyFilterTermJson.ReadText(row, "strText"),
            LegacyFilterTermJson.ReadInt(row, "intCompanyID"),
            LegacyFilterTermJson.ReadDeleted(row),
            LegacyFilterTermJson.ReadStamp(row)));
}

/// <summary>Zeile aus <c>tblTextFilter.json</c> (Export: <c>exports/filter-terms.tblTextFilter.sql</c>).</summary>
public sealed record LegacyFilterTermRow(int Id, int? GroupId, string? Text, int? CompanyId, bool IsDeleted, LegacyStamp Stamp)
{
    public static IReadOnlyList<LegacyFilterTermRow> ReadFile(string path) =>
        LegacyFilterTermJson.ReadRows(path, row => new LegacyFilterTermRow(
            LegacyFilterTermJson.ReadInt(row, "intTextFilterID") ?? throw new FormatException("intTextFilterID fehlt."),
            LegacyFilterTermJson.ReadInt(row, "intTextFilterGroupID"),
            LegacyFilterTermJson.ReadText(row, "strText"),
            LegacyFilterTermJson.ReadInt(row, "intCompanyID"),
            LegacyFilterTermJson.ReadDeleted(row),
            LegacyFilterTermJson.ReadStamp(row)));
}

/// <summary>Liest die flachen JSON-Objekte der beiden Export-Dateien.</summary>
internal static class LegacyFilterTermJson
{
    private static readonly string[] DateFormats = ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss.FFFFFFF", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-ddTHH:mm:ss.FFFFFFF"];

    public static IReadOnlyList<TRow> ReadRows<TRow>(string path, Func<JsonElement, TRow> parse)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("Die Datei enthält keine Liste von Zeilen.");
        }

        return document.RootElement.EnumerateArray().Select(parse).ToList();
    }

    public static string? ReadText(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Zahlen kommen je nach Export als Zahl oder als Text.</summary>
    public static int? ReadInt(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetInt32(out var number) => number,
            JsonValueKind.Number => throw new FormatException($"{name} ist keine ganze Zahl."),
            JsonValueKind.String when string.IsNullOrWhiteSpace(value.GetString()) => null,
            JsonValueKind.String when int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed,
            JsonValueKind.String => throw new FormatException($"{name} ist keine ganze Zahl."),
            _ => null,
        };
    }

    public static bool ReadDeleted(JsonElement row) =>
        string.Equals(ReadText(row, "dbStatus")?.Trim(), "D", StringComparison.OrdinalIgnoreCase);

    public static LegacyStamp ReadStamp(JsonElement row) =>
        new(
            ReadDateTime(row, "dtmCreatedDate"),
            ReadText(row, "strCreatedByName") ?? $"altsystem:{ReadInt(row, "intCreatedBy")}",
            ReadDateTime(row, "dtmUpdatedDate"),
            ReadText(row, "strUpdatedByName") ?? $"altsystem:{ReadInt(row, "intUpdatedBy")}");

    private static DateTime? ReadDateTime(JsonElement row, string name)
    {
        if (ReadText(row, name) is not { Length: > 0 } text)
        {
            return null;
        }

        return DateTime.TryParseExact(text.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            ? value
            : throw new FormatException($"{name} ist kein Datum der Form yyyy-MM-dd HH:mm:ss[.fff].");
    }
}

/// <summary>
/// Übernimmt Gruppen und Filterbegriffe aus den exportierten Dateien <c>tblTextFilterGroup.json</c>
/// und <c>tblTextFilter.json</c> (samt gelöschter Zeilen). Liest keine Altdatenbank. Wiederholbar:
/// Bereits übernommene Zeilen werden an der alten Id erkannt und übersprungen.
/// </summary>
/// <remarks>
/// Die Nummer einer Gruppe ist ihre alte Id: Die Maske «Adresse» bezieht sich fest auf die
/// Gruppen 1 («Kategorie») und 2 («Branche»). Die alte Id eines Begriffs bleibt als
/// <c>LegacyId</c> erhalten; die Übernahme der Adressen löst darüber die Verweise in
/// <c>tblAddress.strCategory</c> und <c>strLineOfBusiness</c> (Form <c>;12;34;</c>) auf.
/// </remarks>
public static class FilterTermImport
{
    public const string Command = "filter-terms";

    /// <summary>Dateien im Export-Ordner, die verarbeitet werden.</summary>
    public const string GroupSourceFile = "tblTextFilterGroup.json";

    public const string TermSourceFile = "tblTextFilter.json";

    /// <summary>Firma des Altsystems, wenn an der Firma des Mandanten keine alte Id steht.</summary>
    public const int DefaultLegacyCompanyId = 1;

    private const int UserNameMaxLength = 100;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>
    /// Führt die Übernahme aus. Rückgabe: 0 = in Ordnung, 1 = Abbruch vor dem Speichern (Datei
    /// fehlt oder ist unlesbar), 2 = mindestens eine Zeile ist fehlgeschlagen.
    /// </summary>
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

        var directory = Path.GetFullPath(exportDirectory);
        var groupPath = Path.Combine(directory, GroupSourceFile);
        var termPath = Path.Combine(directory, TermSourceFile);
        foreach (var path in new[] { groupPath, termPath })
        {
            if (!File.Exists(path))
            {
                await Console.Error.WriteLineAsync($"Abbruch: {path} fehlt.");
                return 1;
            }
        }

        IReadOnlyList<LegacyFilterTermGroupRow> groups;
        IReadOnlyList<LegacyFilterTermRow> terms;
        var reading = groupPath;
        try
        {
            groups = LegacyFilterTermGroupRow.ReadFile(groupPath);
            reading = termPath;
            terms = LegacyFilterTermRow.ReadFile(termPath);
        }
        catch (Exception exception) when (exception is JsonException or FormatException or InvalidOperationException)
        {
            await Console.Error.WriteLineAsync($"Abbruch: {reading} ist nicht lesbar ({exception.Message}).");
            return 1;
        }

        // Enthält der Export mehrere Firmen, gilt die Firma des Altsystems, die an der Firma des
        // Mandanten steht (seit dem Befehl «identity»), sonst Firma 1.
        var companyKey = Helios.Shared.Domain.Primitives.TenantId.From(tenantId);
        var company = await services.GetRequiredService<SystemAdminDbContext>().Companies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Id == companyKey, cancellationToken);
        var legacyCompanyId = company?.LegacyId ?? DefaultLegacyCompanyId;

        var context = services.GetRequiredService<AddressDbContext>();
        var report = await ImportAsync(context, groups, terms, tenantId, legacyCompanyId, dryRun, cancellationToken);
        if (company?.LegacyId is null)
        {
            report.Issues.Insert(0, $"An der Firma des Mandanten steht keine Firma des Altsystems; übernommen wurde Firma {DefaultLegacyCompanyId}.");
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
    public static async Task<FilterTermImportReport> ImportAsync(
        AddressDbContext context,
        IReadOnlyList<LegacyFilterTermGroupRow> groupRows,
        IReadOnlyList<LegacyFilterTermRow> termRows,
        Guid tenantId,
        int legacyCompanyId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(groupRows);
        ArgumentNullException.ThrowIfNull(termRows);

        var report = new FilterTermImportReport
        {
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
            SourceGroups = groupRows.Count,
            SourceTerms = termRows.Count,
        };

        // Alle Gruppen des Mandanten mit ihren Begriffen, auch gelöschte: Nummern und alte Ids
        // bleiben belegt.
        var existing = await context.Set<FilterTermGroup>()
            .IgnoreQueryFilters()
            .Where(group => group.TenantId == tenantId)
            .ToListAsync(cancellationToken);

        // Gruppe je alter Gruppen-Id. Die Nummer einer Gruppe ist ihre alte Id; eine im neuen
        // System angelegte Gruppe mit derselben Nummer ist dieselbe Gruppe.
        var groupByLegacyId = new Dictionary<int, FilterTermGroup>();
        foreach (var group in existing)
        {
            groupByLegacyId.TryAdd(group.LegacyId ?? group.Number, group);
            groupByLegacyId.TryAdd(group.Number, group);
        }

        var newGroups = new List<FilterTermGroup>();
        var importedTermIds = existing
            .SelectMany(group => group.Terms)
            .Where(term => term.LegacyId is not null)
            .Select(term => term.LegacyId!.Value)
            .ToHashSet();

        // ---- Gruppen -------------------------------------------------------------------
        var seenGroups = new HashSet<int>();
        foreach (var row in groupRows.OrderBy(row => row.Id))
        {
            if (!seenGroups.Add(row.Id))
            {
                report.Failed++;
                report.Issues.Add($"Gruppe {row.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde verarbeitet.");
                continue;
            }

            if (row.CompanyId != legacyCompanyId)
            {
                report.SkippedOtherCompany++;
                continue;
            }

            if (groupByLegacyId.ContainsKey(row.Id))
            {
                report.GroupsSkipped++;
                continue;
            }

            FilterTermGroup created;
            try
            {
                var name = string.IsNullOrWhiteSpace(row.Text)
                    ? FilterTermGroup.StandardNameOf(row.Id) ?? $"Gruppe {row.Id.ToString(CultureInfo.InvariantCulture)}"
                    : row.Text;
                created = FilterTermGroup.Create(FilterTermGroupId.New(), row.Id, name, row.Id);
            }
            catch (BusinessRuleViolationException exception)
            {
                report.Failed++;
                report.Issues.Add($"Gruppe {row.Id}: nicht übernommen ({Describe(exception)}).");
                continue;
            }

            if (string.IsNullOrWhiteSpace(row.Text))
            {
                report.Issues.Add($"Gruppe {row.Id}: hat im Altsystem keinen Namen; mit einem Ersatznamen übernommen, in der Maske bitte prüfen.");
            }

            created.SetTenant(tenantId);
            created.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                created.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                created.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.GroupsImportedAsDeleted++;
            }

            report.GroupsImported++;
            report.ImportedGroupLegacyIds.Add(row.Id);
            groupByLegacyId[row.Id] = created;
            newGroups.Add(created);
        }

        // ---- Begriffe ------------------------------------------------------------------
        var seenTerms = new HashSet<int>();
        foreach (var row in termRows.OrderBy(row => row.Id))
        {
            if (!seenTerms.Add(row.Id))
            {
                report.Failed++;
                report.Issues.Add($"Begriff {row.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde verarbeitet.");
                continue;
            }

            if (row.CompanyId != legacyCompanyId)
            {
                report.SkippedOtherCompany++;
                continue;
            }

            if (importedTermIds.Contains(row.Id))
            {
                report.TermsSkipped++;
                continue;
            }

            if (row.GroupId is not { } groupId || groupId <= 0)
            {
                report.Failed++;
                report.Issues.Add($"Begriff {row.Id}: gehört im Altsystem zu keiner Gruppe; nicht übernommen.");
                continue;
            }

            if (!groupByLegacyId.TryGetValue(groupId, out var group))
            {
                // Das Altsystem bietet die Gruppen 1 und 2 in der Adresse fest an, auch ohne
                // Zeile in tblTextFilterGroup (usp_SYST_GetTextFilterList).
                if (FilterTermGroup.StandardNameOf(groupId) is not { } standardName)
                {
                    report.Failed++;
                    report.Issues.Add($"Begriff {row.Id}: Gruppe {groupId} fehlt in den Quelldaten der Firma {legacyCompanyId}; nicht übernommen.");
                    continue;
                }

                group = FilterTermGroup.Create(FilterTermGroupId.New(), groupId, standardName);
                group.SetTenant(tenantId);
                groupByLegacyId[groupId] = group;
                newGroups.Add(group);
                report.StandardGroupsCreated.Add(groupId);
                report.Issues.Add($"Gruppe {groupId}: fehlt in den Quelldaten und wurde für ihre Begriffe mit dem Standardnamen angelegt.");
            }

            FilterTerm term;
            try
            {
                term = row.IsDeleted
                    ? group.AddRemovedTerm(
                        FilterTermId.New(),
                        row.Text,
                        row.Id,
                        ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt),
                        Limit(row.Stamp.UpdatedBy))
                    : group.AddTerm(FilterTermId.New(), row.Text, row.Id);
            }
            catch (BusinessRuleViolationException exception)
            {
                report.Failed++;
                var twin = exception.Rule == FilterTermGroup.TermNameTakenRule ? group.FindActiveTermByName(row.Text)?.LegacyId : null;
                report.Issues.Add(
                    $"Begriff {row.Id} der Gruppe {groupId}: nicht übernommen ({Describe(exception)}" +
                    $"{(twin is null ? string.Empty : $"; gleicher Text wie Begriff {twin}")}).");
                continue;
            }

            term.SetTenant(tenantId);
            term.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                term.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (!newGroups.Contains(group))
            {
                // Die Gruppe ist bereits gespeichert und wird verfolgt: Der neue Begriff wird
                // ausdrücklich als neu angemeldet.
                context.Set<FilterTerm>().Add(term);
            }

            if (row.IsDeleted)
            {
                report.TermsImportedAsDeleted++;
            }

            report.TermsImported++;
            report.ImportedTermLegacyIds.Add(row.Id);
            importedTermIds.Add(row.Id);
        }

        if (!dryRun)
        {
            // Neue Gruppen werden mit allen ihren Begriffen angemeldet.
            foreach (var group in newGroups)
            {
                await context.Set<FilterTermGroup>().AddAsync(group, cancellationToken);
            }

            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    /// <summary>Grund einer Ablehnung ohne Texte aus den Daten: Der Bericht nennt nur alte Nummern.</summary>
    private static string Describe(BusinessRuleViolationException exception) => exception.Rule switch
    {
        FilterTermGroup.TermNameTakenRule => "derselbe Text steht in der Gruppe bereits an einem anderen Begriff",
        FilterTermGroup.TermNameInvalidRule => $"der Text ist leer oder länger als {FilterTerm.NameMaxLength} Zeichen",
        FilterTermGroup.GroupNameInvalidRule => $"der Name ist länger als {FilterTermGroup.NameMaxLength} Zeichen",
        FilterTermGroup.GroupNumberInvalidRule => "die Id ist nicht grösser als 0",
        _ => $"Regel {exception.Rule}",
    };

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
