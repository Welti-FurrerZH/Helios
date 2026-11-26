using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblEmpVehFunction</c>, wie sie <c>exports/resource-functions.tblEmpVehFunction.sql</c> liefert.</summary>
/// <param name="SubstituteId"><c>intAltFunctionID</c>: Ersatzfunktion; <c>null</c> ohne (im Altsystem auch 0).</param>
/// <param name="Kind"><c>intType</c>: 1 Funktion, 2 Fähigkeit, 3 Beurteilung, 4 Fahrzeugtyp.</param>
public sealed record LegacyResourceFunctionRow(
    int Id,
    int? SubstituteId,
    string? TextDe,
    string? TextDefault,
    string? TextEn,
    string? TextFr,
    string? TextIt,
    string? Description,
    int? Kind,
    int? Specification,
    int? SortOrder,
    bool IsActive,
    int? CompanyId,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static IReadOnlyList<LegacyResourceFunctionRow> ReadFile(string path)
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

    private static LegacyResourceFunctionRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intFunctionID"),
            ReadSubstitute(row),
            LegacyJson.ReadText(row, "strTextDe"),
            LegacyJson.ReadText(row, "strTextDefault"),
            LegacyJson.ReadText(row, "strTextEn"),
            LegacyJson.ReadText(row, "strTextFr"),
            LegacyJson.ReadText(row, "strTextIt"),
            LegacyJson.ReadText(row, "strGradeDescription"),
            LegacyJson.ReadInt(row, "intType"),
            LegacyJson.ReadInt(row, "intSpecification"),
            LegacyJson.ReadInt(row, "intSort"),
            LegacyJson.ReadFlag(row, "IsActive"),
            LegacyJson.ReadInt(row, "intCompanyID"),
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row));

    /// <summary>Das Altsystem schreibt 0, wo es keine Ersatzfunktion gibt.</summary>
    private static int? ReadSubstitute(JsonElement row)
    {
        var value = LegacyJson.ReadInt(row, "intAltFunctionID");
        return value > 0 ? value : null;
    }
}

/// <summary>Ergebnis eines Übernahmelaufs der Funktionen. Zeilen werden nur mit ihrem alten Schlüssel genannt.</summary>
public sealed class ResourceFunctionImportReport
{
    public string Table { get; init; } = string.Empty;

    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Funktionen übernommen werden; <c>null</c>, wenn der Export nur eine Firma enthält.</summary>
    public int? LegacyCompanyId { get; set; }

    public int SourceRows { get; set; }

    public int Imported { get; set; }

    public int ImportedAsDeleted { get; set; }

    public int ImportedInactive { get; set; }

    /// <summary>Übernommene Funktionen mit Ersatzfunktion.</summary>
    public int Substitutes { get; set; }

    public int Skipped { get; set; }

    public int SkippedOtherCompany { get; set; }

    public int Failed { get; set; }

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"{Table}: {SourceRows} Quellzeilen, {Imported} übernommen (davon {ImportedAsDeleted} als gelöscht, " +
        $"{ImportedInactive} nicht aktiv, {Substitutes} mit Ersatzfunktion), {Skipped} übersprungen (bereits vorhanden), " +
        $"{SkippedOtherCompany} übersprungen (andere Firma), {Failed} fehlgeschlagen" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>
/// Übernimmt die Funktionen der Ressourcen aus <c>tblEmpVehFunction</c> (Befehl <c>resource-functions</c>).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Gelesen wird <c>&lt;Export-Ordner&gt;/tblEmpVehFunction.json</c>, nie eine Datenbank.</item>
/// <item>Wiederholbar: bereits übernommene Zeilen (erkannt an <c>intFunctionID</c>) werden übersprungen.</item>
/// <item>
/// Enthält der Export mehrere Firmen, gilt die Firma des Altsystems, mit der die Firma des
/// Mandanten verknüpft ist (<c>Company.LegacyId</c>, gesetzt vom Befehl <c>identity</c>), sonst Firma 1.
/// </item>
/// <item>
/// Name: der deutsche Text, sonst der Text in der Standardsprache der Firma, sonst die
/// Beschreibung (wie <c>usp_EMPL_GetEmpVehFunction</c> mit Arbeitssprache Deutsch). Texte in
/// weiteren Sprachen werden nicht übernommen; der Bericht nennt die betroffenen Zeilen.
/// </item>
/// <item>Art und Spezifikation werden als Nummer übernommen (Typen 1051 und 1056); 0 bei der Spezifikation heisst «keine».</item>
/// <item>Gelöschte Zeilen (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen.</item>
/// <item>
/// Der Name ist neu unter den nicht gelöschten Funktionen einer Art eindeutig. Trägt eine weitere
/// Zeile derselben Art denselben Namen, erhält sie den Schlüssel des Altsystems angehängt.
/// </item>
/// <item>
/// Die Ersatzfunktion (<c>intAltFunctionID</c>) wird gesetzt, nachdem alle Zeilen angelegt sind.
/// Verweist sie auf eine Zeile, die es nicht gibt, oder auf die Zeile selbst, bleibt sie leer.
/// </item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, ohne Inhalte.</item>
/// </list>
/// </remarks>
public static class ResourceFunctionImport
{
    public const string Command = "resource-functions";

    /// <summary>Datei im Export-Ordner, die das Export-Script liefert.</summary>
    public const string SourceFileName = "tblEmpVehFunction.json";

    /// <summary>Firma des Altsystems, wenn die Firma des Mandanten mit keiner verknüpft ist.</summary>
    public const int DefaultLegacyCompanyId = 1;

    private const string Table = "tblEmpVehFunction";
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

        ResourceFunctionImportReport report;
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

            IReadOnlyList<LegacyResourceFunctionRow> rows;
            try
            {
                rows = LegacyResourceFunctionRow.ReadFile(sourceFile);
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"'{sourceFile}' ist kein gültiges JSON: {exception.Message}", exception);
            }

            // Die Firma wird nur gebraucht, wenn der Export mehrere enthält.
            int? legacyCompanyId = null;
            if (rows.Select(row => row.CompanyId ?? 0).Distinct().Count() > 1)
            {
                legacyCompanyId = await FindLegacyCompanyIdAsync(
                    services.GetRequiredService<SystemAdminDbContext>(), tenantId, cancellationToken);
            }

            var context = services.GetRequiredService<EmployeeDbContext>();
            report = await ImportAsync(context, rows, tenantId, legacyCompanyId, dryRun, cancellationToken);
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

    /// <summary>
    /// Firma des Altsystems, mit der die Firma des Mandanten verknüpft ist; ohne Verknüpfung
    /// <see cref="DefaultLegacyCompanyId"/>.
    /// </summary>
    public static async Task<int> FindLegacyCompanyIdAsync(
        SystemAdminDbContext context,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var companyKey = Helios.Shared.Domain.Primitives.TenantId.From(tenantId);
        var company = await context.Companies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Id == companyKey, cancellationToken);

        return company?.LegacyId ?? DefaultLegacyCompanyId;
    }

    /// <summary>Übernimmt die Zeilen in den Kontext und speichert, ausser im Probelauf.</summary>
    /// <param name="legacyCompanyId">
    /// Nur Zeilen dieser Firma des Altsystems übernehmen; <c>null</c> übernimmt alle (der Export
    /// enthält dann nur eine Firma).
    /// </param>
    public static async Task<ResourceFunctionImportReport> ImportAsync(
        EmployeeDbContext context,
        IReadOnlyList<LegacyResourceFunctionRow> rows,
        Guid tenantId,
        int? legacyCompanyId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);

        if (legacyCompanyId is null && rows.Select(row => row.CompanyId ?? 0).Distinct().Count() > 1)
        {
            throw new InvalidDataException(
                "Der Export enthält Funktionen mehrerer Firmen des Altsystems; die zu übernehmende Firma ist nicht angegeben.");
        }

        var duplicateIds = rows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicateIds.Count > 0)
        {
            throw new InvalidDataException(
                $"Der Export enthält intFunctionID mehrfach: {string.Join(", ", duplicateIds)}.");
        }

        var report = new ResourceFunctionImportReport
        {
            Table = Table,
            DryRun = dryRun,
            SourceRows = rows.Count,
            LegacyCompanyId = legacyCompanyId,
        };
        var functions = context.Set<ResourceFunction>();

        // Bereits übernommene Zeilen (auch gelöschte): alter Schlüssel -> neue Id.
        var imported = (await functions
                .IgnoreQueryFilters()
                .Where(function => function.TenantId == tenantId && function.LegacyId != null)
                .Select(function => new { LegacyId = function.LegacyId!.Value, function.Id })
                .ToListAsync(cancellationToken))
            .ToDictionary(entry => entry.LegacyId, entry => entry.Id);

        // Namen der nicht gelöschten Funktionen je Art, die es im neuen System schon gibt.
        var activeNameKeys = (await functions
                .IgnoreQueryFilters()
                .Where(function => function.TenantId == tenantId && !function.IsDeleted && function.NameKey != "")
                .Select(function => new { function.Kind, function.NameKey })
                .ToListAsync(cancellationToken))
            .Select(entry => (entry.Kind, entry.NameKey))
            .ToHashSet();

        var otherLanguages = new List<int>();
        var withoutKind = new List<int>();
        var created = new List<(LegacyResourceFunctionRow Row, ResourceFunction Function)>();

        foreach (var row in rows.OrderBy(source => source.Id))
        {
            if (legacyCompanyId is not null && (row.CompanyId ?? 0) != legacyCompanyId)
            {
                report.SkippedOtherCompany++;
                continue;
            }

            if (imported.ContainsKey(row.Id))
            {
                report.Skipped++;
                continue;
            }

            var name = ResourceFunction.NormalizeName(FirstNonBlank(row.TextDe, row.TextDefault, row.Description));
            if (name.Length == 0)
            {
                report.Issues.Add($"Funktion {row.Id}: kein Name auf Deutsch, in der Standardsprache der Firma oder als Beschreibung; ohne Namen übernommen.");
            }

            if (HasOtherLanguageText(row, name))
            {
                otherLanguages.Add(row.Id);
            }

            var kind = row.Kind ?? 0;
            if (kind == 0)
            {
                withoutKind.Add(row.Id);
            }

            if (!row.IsDeleted && name.Length > 0 && activeNameKeys.Contains((kind, ResourceFunction.NormalizeNameKey(name))))
            {
                name = $"{name} ({row.Id})";
                report.Issues.Add(
                    $"Funktion {row.Id}: Den Namen trägt bereits eine andere Funktion derselben Art; der Schlüssel des Altsystems wurde angehängt.");
            }

            ResourceFunction function;
            try
            {
                function = ResourceFunction.Create(
                    ResourceFunctionId.New(),
                    name,
                    row.Description,
                    kind,
                    row.Specification,
                    row.SortOrder ?? 0,
                    row.IsActive,
                    substituteFunctionId: null,
                    legacyId: row.Id);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Funktion {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            if (!row.IsDeleted && function.NameKey.Length > 0 && !activeNameKeys.Add((function.Kind, function.NameKey)))
            {
                // Auch mit angehängtem Schlüssel nicht eindeutig; kommt in echten Daten praktisch nicht vor.
                report.Failed++;
                report.Issues.Add($"Funktion {row.Id}: Der Name ist auch mit angehängtem Schlüssel nicht eindeutig. Nicht übernommen.");
                continue;
            }

            function.SetTenant(tenantId);
            function.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                function.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                function.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.ImportedAsDeleted++;
            }

            if (!row.IsActive)
            {
                report.ImportedInactive++;
            }

            report.Imported++;
            imported[row.Id] = function.Id;
            created.Add((row, function));
            await functions.AddAsync(function, cancellationToken);
        }

        // Ersatzfunktionen: erst jetzt sind alle Ziele bekannt.
        var kindOf = created.ToDictionary(entry => entry.Row.Id, entry => entry.Function.Kind);
        foreach (var (row, function) in created)
        {
            if (row.SubstituteId is not { } substituteLegacyId)
            {
                continue;
            }

            if (substituteLegacyId == row.Id)
            {
                report.Issues.Add($"Funktion {row.Id}: verweist als Ersatzfunktion auf sich selbst; ohne Ersatzfunktion übernommen.");
                continue;
            }

            if (!imported.TryGetValue(substituteLegacyId, out var substituteId))
            {
                report.Issues.Add(
                    $"Funktion {row.Id}: Die Ersatzfunktion {substituteLegacyId} gibt es im Export nicht (oder sie wurde nicht übernommen); ohne Ersatzfunktion übernommen.");
                continue;
            }

            function.ChangeSubstitute(substituteId);
            report.Substitutes++;

            if (kindOf.TryGetValue(substituteLegacyId, out var substituteKind) && substituteKind != ResourceFunctionKinds.Function)
            {
                report.Issues.Add(
                    $"Funktion {row.Id}: Die Ersatzfunktion {substituteLegacyId} ist keine Funktion (Art {substituteKind.ToString(CultureInfo.InvariantCulture)}); " +
                    "unverändert übernommen, in der Maske lässt sie sich so nicht mehr speichern.");
            }
        }

        if (withoutKind.Count > 0)
        {
            report.Issues.Add(
                $"{withoutKind.Count} Funktionen haben im Altsystem keine Art (intType leer oder 0); sie wurden ohne Art übernommen und " +
                $"erscheinen in keiner Auswahlliste nach Art (intFunctionID: {string.Join(", ", withoutKind)}).");
        }

        if (otherLanguages.Count > 0)
        {
            report.Issues.Add(
                $"{otherLanguages.Count} Funktionen tragen in Englisch, Französisch oder Italienisch einen Text, der vom übernommenen " +
                $"Namen abweicht; diese Texte wurden nicht übernommen (intFunctionID: {string.Join(", ", otherLanguages)}).");
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    private static string? FirstNonBlank(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static bool HasOtherLanguageText(LegacyResourceFunctionRow row, string name)
    {
        var key = ResourceFunction.NormalizeNameKey(name);
        return new[] { row.TextEn, row.TextFr, row.TextIt }
            .Select(ResourceFunction.NormalizeNameKey)
            .Any(other => other.Length > 0 && other != key);
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
