using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblCustomerGroup</c>, wie sie <c>exports/customer-groups.tblCustomerGroup.sql</c> liefert.</summary>
/// <param name="TypeNumber"><c>intType</c>, unverändert; leer gilt als 0 (kein Typ), wie in <c>usp_CUST_GetCustomerGroup</c>.</param>
/// <param name="DepartmentLegacyId"><c>intCompDepID</c>; leer oder 0 = kein Bereich.</param>
public sealed record LegacyCustomerGroupRow(
    int Id,
    int TypeNumber,
    string? TextDe,
    string? TextDefault,
    string? TextEn,
    string? TextFr,
    string? TextIt,
    string? Grade,
    int DepartmentLegacyId,
    int CompanyId,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static IReadOnlyList<LegacyCustomerGroupRow> ReadFile(string path)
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

    private static LegacyCustomerGroupRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intCustomerGroupID"),
            LegacyJson.ReadInt(row, "intType") ?? 0,
            LegacyJson.ReadText(row, "strTextDe"),
            LegacyJson.ReadText(row, "strTextDefault"),
            LegacyJson.ReadText(row, "strTextEn"),
            LegacyJson.ReadText(row, "strTextFr"),
            LegacyJson.ReadText(row, "strTextIt"),
            LegacyJson.ReadText(row, "strGroupGrade"),
            LegacyJson.ReadInt(row, "intCompDepID") ?? 0,
            LegacyJson.ReadInt(row, "intCompanyID") ?? 0,
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row));
}

/// <summary>Bereich des neuen Systems, auf den ein <c>intCompDepID</c> des Altsystems zeigt.</summary>
public sealed record CustomerGroupDepartmentTarget(Guid Id, bool IsDeleted);

/// <summary>
/// Übernimmt Kundengruppen aus <c>tblCustomerGroup</c> (Befehl <c>customer-groups</c>).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Gelesen wird <c>&lt;Export-Ordner&gt;/tblCustomerGroup.json</c>, nie eine Datenbank des Altsystems.</item>
/// <item>Wiederholbar: bereits übernommene Zeilen (erkannt an <c>intCustomerGroupID</c>) werden übersprungen.</item>
/// <item>
/// Enthält der Export Gruppen mehrerer Firmen, gilt die Firma, deren Schlüssel des Altsystems
/// an der Firma des Mandanten steht (Befehl «identity»), sonst Firma 1.
/// </item>
/// <item>
/// Bereich: <c>intCompDepID</c> wird über den Schlüssel des Altsystems am Bereich des neuen Systems
/// zugeordnet (vorher den Befehl «departments» ausführen). Eine aktive Gruppe, deren Bereich es im
/// neuen System nicht gibt, wird nicht übernommen und zählt als fehlgeschlagen; nach der Übernahme
/// der Bereiche holt ein weiterer Lauf sie nach. Eine gelöschte Gruppe wird in diesem Fall ohne
/// Bereich übernommen.
/// </item>
/// <item>
/// Typ: <c>intType</c> wird unverändert als Nummer übernommen (leer = 0 = kein Typ). Zu welchem Typ
/// der Maske «Typen» die Nummer gehört, ist offen; der Bericht nennt deshalb jede gespeicherte
/// Nummer mit der Anzahl Zeilen.
/// </item>
/// <item>
/// Name: der deutsche Text, sonst der Text in der Standardsprache der Firma (wie
/// <c>udf_SYST_GetOneText</c> mit Arbeitssprache Deutsch), auf eine Zeile gebracht und nötigenfalls
/// auf die Höchstlänge gekürzt. Texte in weiteren Sprachen werden nicht übernommen; der Bericht
/// nennt die betroffenen Zeilen.
/// </item>
/// <item>Gelöschte Zeilen (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen.</item>
/// <item>
/// Der Name ist neu unter den aktiven Gruppen eindeutig. Trägt eine weitere aktive Zeile
/// denselben Namen, erhält sie den Schlüssel des Altsystems angehängt.
/// </item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, ohne Inhalte.</item>
/// </list>
/// </remarks>
public static class CustomerGroupImport
{
    public const string Command = "customer-groups";

    /// <summary>Datei im Export-Ordner, die das Export-Script liefert.</summary>
    public const string SourceFileName = "tblCustomerGroup.json";

    /// <summary>Firma des Altsystems, die gilt, wenn der Mandant mit keiner verknüpft ist.</summary>
    public const int DefaultLegacyCompanyId = 1;

    private const string Table = "tblCustomerGroup";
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

            IReadOnlyList<LegacyCustomerGroupRow> rows;
            try
            {
                rows = LegacyCustomerGroupRow.ReadFile(sourceFile);
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"'{sourceFile}' ist kein gültiges JSON: {exception.Message}", exception);
            }

            var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
            var legacyCompanyId = await FindLegacyCompanyIdAsync(systemAdmin, tenantId, cancellationToken);
            var departments = await FindDepartmentsAsync(systemAdmin, tenantId, cancellationToken);

            var context = services.GetRequiredService<CustomerDbContext>();
            report = await ImportAsync(context, rows, tenantId, legacyCompanyId, departments, dryRun, cancellationToken);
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
    /// <param name="context">Kontext des Moduls Kunden.</param>
    /// <param name="rows">Zeilen des Exports.</param>
    /// <param name="tenantId">Firma des neuen Systems, der die Gruppen zugeordnet werden.</param>
    /// <param name="legacyCompanyId">
    /// Firma des Altsystems, deren Gruppen übernommen werden, wenn der Export mehrere Firmen enthält.
    /// </param>
    /// <param name="departments">
    /// Bereiche des neuen Systems nach ihrem Schlüssel des Altsystems (<c>intCompDepID</c>).
    /// </param>
    /// <param name="dryRun">Probelauf: nichts speichern.</param>
    /// <param name="cancellationToken">Abbruch des Laufs.</param>
    public static async Task<ImportReport> ImportAsync(
        CustomerDbContext context,
        IReadOnlyList<LegacyCustomerGroupRow> rows,
        Guid tenantId,
        int legacyCompanyId,
        IReadOnlyDictionary<int, CustomerGroupDepartmentTarget> departments,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(departments);

        var duplicateIds = rows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicateIds.Count > 0)
        {
            throw new InvalidDataException(
                $"Der Export enthält intCustomerGroupID mehrfach: {JoinIds(duplicateIds)}.");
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

        // Gespeicherte Typnummern mit Anzahl Zeilen: Sie klären, welcher Typ der Maske «Typen» gemeint ist.
        foreach (var deleted in new[] { false, true })
        {
            var counts = rows
                .Where(row => row.IsDeleted == deleted)
                .GroupBy(row => row.TypeNumber)
                .OrderBy(group => group.Key)
                .Select(group => string.Create(CultureInfo.InvariantCulture, $"{group.Key} × {group.Count()}"))
                .ToList();
            if (counts.Count > 0)
            {
                report.Issues.Add(
                    $"Gespeicherte Typnummern (intType × Anzahl) der {(deleted ? "gelöschten" : "aktiven")} Gruppen: {string.Join(", ", counts)}. " +
                    "Die Nummern wurden unverändert übernommen; welcher Typ der Maske «Typen» gemeint ist, ist offen.");
            }
        }

        var groups = context.Set<CustomerGroup>();

        var alreadyImported = (await groups
                .IgnoreQueryFilters()
                .Where(group => group.TenantId == tenantId && group.LegacyId != null)
                .Select(group => group.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // Namen der aktiven Gruppen, die es im neuen System schon gibt.
        var activeNameKeys = (await groups
                .IgnoreQueryFilters()
                .Where(group => group.TenantId == tenantId && !group.IsDeleted && group.NameKey != "")
                .Select(group => group.NameKey)
                .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.Ordinal);

        var otherLanguages = new List<int>();
        var withoutDepartment = new List<int>();
        var deletedDepartment = new List<int>();
        var deletedWithUnknownDepartment = new List<int>();
        var unknownDepartments = new SortedDictionary<int, List<int>>();

        foreach (var row in rows.OrderBy(source => source.Id))
        {
            if (alreadyImported.Contains(row.Id))
            {
                report.Skipped++;
                continue;
            }

            Guid? departmentId = null;
            if (row.DepartmentLegacyId > 0)
            {
                if (departments.TryGetValue(row.DepartmentLegacyId, out var department))
                {
                    departmentId = department.Id;
                    if (department.IsDeleted && !row.IsDeleted)
                    {
                        deletedDepartment.Add(row.Id);
                    }
                }
                else if (row.IsDeleted)
                {
                    deletedWithUnknownDepartment.Add(row.Id);
                }
                else
                {
                    // Ohne Bereich übernommen ginge die Zuordnung endgültig verloren (ein weiterer
                    // Lauf überspringt die Zeile). Deshalb nicht übernehmen.
                    if (!unknownDepartments.TryGetValue(row.DepartmentLegacyId, out var ids))
                    {
                        ids = [];
                        unknownDepartments[row.DepartmentLegacyId] = ids;
                    }

                    ids.Add(row.Id);
                    report.Failed++;
                    continue;
                }
            }
            else if (!row.IsDeleted)
            {
                withoutDepartment.Add(row.Id);
            }

            var fullName = CustomerGroup.NormalizeName(FirstNonBlank(row.TextDe, row.TextDefault));
            var name = fullName;
            if (name.Length == 0)
            {
                report.Issues.Add(
                    $"Gruppe {row.Id}: kein Name auf Deutsch oder in der Standardsprache der Firma; ohne Namen übernommen.");
            }

            if (HasOtherLanguageText(row, fullName))
            {
                otherLanguages.Add(row.Id);
            }

            if (name.Length > CustomerGroup.NameMaxLength)
            {
                name = name[..CustomerGroup.NameMaxLength].TrimEnd();
                report.Issues.Add(
                    $"Gruppe {row.Id}: Der Name ist länger als {CustomerGroup.NameMaxLength} Zeichen und wurde gekürzt.");
            }

            if (!row.IsDeleted && name.Length > 0 && activeNameKeys.Contains(CustomerGroup.NormalizeNameKey(name)))
            {
                var suffix = string.Create(CultureInfo.InvariantCulture, $" ({row.Id})");
                var room = CustomerGroup.NameMaxLength - suffix.Length;
                name = (name.Length > room ? name[..room].TrimEnd() : name) + suffix;
                report.Issues.Add(
                    $"Gruppe {row.Id}: Den Namen trägt bereits eine andere aktive Gruppe; der Schlüssel des Altsystems wurde angehängt.");
            }

            CustomerGroup group;
            try
            {
                group = CustomerGroup.Create(CustomerGroupId.New(), name, row.TypeNumber, row.Grade, departmentId, row.Id);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Gruppe {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            if (!row.IsDeleted && group.NameKey.Length > 0 && !activeNameKeys.Add(group.NameKey))
            {
                // Auch mit angehängtem Schlüssel nicht eindeutig; kommt in echten Daten praktisch nicht vor.
                report.Failed++;
                report.Issues.Add($"Gruppe {row.Id}: Der Name ist auch mit angehängtem Schlüssel nicht eindeutig. Nicht übernommen.");
                continue;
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

        foreach (var (departmentLegacyId, ids) in unknownDepartments)
        {
            report.Issues.Add(
                $"Bereich {departmentLegacyId} (intCompDepID): Im neuen System gibt es keinen Bereich mit diesem Schlüssel des Altsystems " +
                $"(zuerst den Befehl «departments» ausführen). Nicht übernommen (intCustomerGroupID: {JoinIds(ids)}).");
        }

        if (deletedWithUnknownDepartment.Count > 0)
        {
            report.Issues.Add(
                $"{deletedWithUnknownDepartment.Count} gelöschte Gruppen verweisen auf einen Bereich, den es im neuen System nicht gibt; " +
                $"sie wurden ohne Bereich übernommen (intCustomerGroupID: {JoinIds(deletedWithUnknownDepartment)}).");
        }

        if (deletedDepartment.Count > 0)
        {
            report.Issues.Add(
                $"{deletedDepartment.Count} aktive Gruppen verweisen auf einen gelöschten Bereich; der Verweis wurde übernommen " +
                $"(intCustomerGroupID: {JoinIds(deletedDepartment)}).");
        }

        if (withoutDepartment.Count > 0)
        {
            report.Issues.Add(
                $"{withoutDepartment.Count} aktive Gruppen haben im Altsystem keinen Bereich (intCompDepID leer oder 0) und wurden ohne Bereich übernommen " +
                $"(intCustomerGroupID: {JoinIds(withoutDepartment)}).");
        }

        if (otherLanguages.Count > 0)
        {
            report.Issues.Add(
                $"{otherLanguages.Count} Gruppen tragen in Englisch, Französisch oder Italienisch einen Text, der vom übernommenen " +
                $"Namen abweicht; diese Texte wurden nicht übernommen (intCustomerGroupID: {JoinIds(otherLanguages)}).");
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

    /// <summary>Die Bereiche des Mandanten nach ihrem Schlüssel des Altsystems, auch gelöschte.</summary>
    private static async Task<IReadOnlyDictionary<int, CustomerGroupDepartmentTarget>> FindDepartmentsAsync(
        SystemAdminDbContext context,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var departments = await context.Set<Department>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(department => department.TenantId == tenantId && department.LegacyId != null)
            .Select(department => new { department.Id, LegacyId = department.LegacyId!.Value, department.IsDeleted })
            .ToListAsync(cancellationToken);

        return departments.ToDictionary(
            department => department.LegacyId,
            department => new CustomerGroupDepartmentTarget(department.Id.Value, department.IsDeleted));
    }

    private static string? FirstNonBlank(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    private static bool HasOtherLanguageText(LegacyCustomerGroupRow row, string name)
    {
        var key = CustomerGroup.NormalizeNameKey(name);
        return new[] { row.TextEn, row.TextFr, row.TextIt }
            .Select(CustomerGroup.NormalizeNameKey)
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
