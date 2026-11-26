using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Finance.Domain.LedgerAccounts;
using Helios.Modules.Finance.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Types;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblLedgerAccount</c>, wie sie <c>exports/ledger-accounts.tblLedgerAccount.sql</c> liefert.</summary>
/// <param name="TypeNumber"><c>intType</c>: Nummer des Werts im Typ 1152; leer gilt als 0 (kein Typ), wie in <c>usp_COMM_GetLedgerAccount</c>.</param>
/// <param name="DepartmentId"><c>intCompDepID</c>; leer oder 0 bedeutet «kein Bereich».</param>
public sealed record LegacyLedgerAccountRow(
    int Id,
    string? AccountNumber,
    string? Description,
    int TypeNumber,
    int? DepartmentId,
    int CompanyId,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static IReadOnlyList<LegacyLedgerAccountRow> ReadFile(string path)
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

    private static LegacyLedgerAccountRow Parse(JsonElement row)
    {
        var departmentId = LegacyJson.ReadInt(row, "intCompDepID");
        return new(
            LegacyJson.ReadRequiredInt(row, "intLedgerID"),
            LegacyJson.ReadText(row, "strAccountNo"),
            LegacyJson.ReadText(row, "strDescription"),
            LegacyJson.ReadInt(row, "intType") ?? 0,
            departmentId is null or <= 0 ? null : departmentId,
            LegacyJson.ReadInt(row, "intCompanyID") ?? 0,
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row));
    }
}

/// <summary>
/// Übernimmt Buchungskonten aus <c>tblLedgerAccount</c> (Befehl <c>ledger-accounts</c>).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Gelesen wird <c>&lt;Export-Ordner&gt;/tblLedgerAccount.json</c>, nie eine Datenbank des Altsystems.</item>
/// <item>Wiederholbar: bereits übernommene Zeilen (erkannt an <c>intLedgerID</c>) werden übersprungen.</item>
/// <item>
/// Enthält der Export Konten mehrerer Firmen, gilt die Firma, deren Schlüssel des Altsystems
/// an der Firma des Mandanten steht (Befehl «identity»), sonst Firma 1.
/// </item>
/// <item>
/// Typ: <c>intType</c> wird unverändert als Nummer übernommen (leer = 0 = kein Typ). Nummern, zu
/// denen der Typ «Kontoart» (Schlüssel 1152) im neuen System keinen aktiven Wert hat, nennt der
/// Bericht; dazu vorher den Befehl «types» ausführen.
/// </item>
/// <item>
/// Bereich: <c>intCompDepID</c> wird über den Schlüssel des Altsystems dem übernommenen Bereich
/// zugeordnet (vorher den Befehl «departments» ausführen). Ein Bereich, den es im neuen System
/// nicht gibt, wird nicht geraten: Das Konto wird ohne Bereich übernommen und im Bericht genannt.
/// </item>
/// <item>Gelöschte Zeilen (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen.</item>
/// <item>
/// Die Kontonummer ist neu unter den aktiven Konten eines Bereichs und Typs eindeutig. Eine
/// Kontonummer wird nie verändert (sie geht an die Buchhaltung); trägt eine weitere aktive Zeile
/// dieselbe Kontonummer im selben Bereich und Typ, wird sie nicht übernommen und im Bericht genannt.
/// </item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, ohne Inhalte.</item>
/// </list>
/// </remarks>
public static class LedgerAccountImport
{
    public const string Command = "ledger-accounts";

    /// <summary>Datei im Export-Ordner, die das Export-Script liefert.</summary>
    public const string SourceFileName = "tblLedgerAccount.json";

    /// <summary>Gruppenschlüssel des Typs «Kontoart» in der Maske «Typen».</summary>
    public const int LedgerAccountTypeKey = 1152;

    /// <summary>Firma des Altsystems, die gilt, wenn der Mandant mit keiner verknüpft ist.</summary>
    public const int DefaultLegacyCompanyId = 1;

    private const string Table = "tblLedgerAccount";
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

            IReadOnlyList<LegacyLedgerAccountRow> rows;
            try
            {
                rows = LegacyLedgerAccountRow.ReadFile(sourceFile);
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"'{sourceFile}' ist kein gültiges JSON: {exception.Message}", exception);
            }

            var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
            var legacyCompanyId = await FindLegacyCompanyIdAsync(systemAdmin, tenantId, cancellationToken);
            var typeNumbers = await FindTypeNumbersAsync(systemAdmin, tenantId, cancellationToken);
            var departments = await FindDepartmentsAsync(systemAdmin, tenantId, cancellationToken);

            var context = services.GetRequiredService<FinanceDbContext>();
            report = await ImportAsync(context, rows, tenantId, legacyCompanyId, typeNumbers, departments, dryRun, cancellationToken);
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
    /// Firma des Altsystems, deren Konten übernommen werden, wenn der Export mehrere Firmen enthält.
    /// </param>
    /// <param name="knownTypeNumbers">
    /// Nummern der aktiven Werte des Typs «Kontoart» im neuen System; <c>null</c>, wenn es den Typ
    /// dort (noch) nicht gibt.
    /// </param>
    /// <param name="departmentIds">
    /// Id des Bereichs im neuen System je Schlüssel des Altsystems (<c>intCompDepID</c>).
    /// </param>
    public static async Task<ImportReport> ImportAsync(
        FinanceDbContext context,
        IReadOnlyList<LegacyLedgerAccountRow> rows,
        Guid tenantId,
        int legacyCompanyId,
        IReadOnlySet<int>? knownTypeNumbers,
        IReadOnlyDictionary<int, Guid> departmentIds,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(departmentIds);

        var duplicateIds = rows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicateIds.Count > 0)
        {
            throw new InvalidDataException(
                $"Der Export enthält intLedgerID mehrfach: {JoinIds(duplicateIds)}.");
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
                $"Der Export enthält Konten mehrerer Firmen des Altsystems (intCompanyID: {JoinIds(companies)}). " +
                $"Übernommen wird nur intCompanyID {legacyCompanyId}; {otherCompanies} Zeilen anderer Firmen wurden nicht berücksichtigt.");
        }

        var accounts = context.Set<LedgerAccount>();

        var alreadyImported = (await accounts
                .IgnoreQueryFilters()
                .Where(account => account.TenantId == tenantId && account.LegacyId != null)
                .Select(account => account.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // Typ, Bereich und Kontonummer der aktiven Konten, die es im neuen System schon gibt.
        var activeNumbers = (await accounts
                .IgnoreQueryFilters()
                .Where(account => account.TenantId == tenantId && !account.IsDeleted && account.AccountNumber != "")
                .Select(account => new { account.TypeNumber, account.DepartmentId, account.AccountNumber })
                .ToListAsync(cancellationToken))
            .Select(entry => (entry.TypeNumber, entry.DepartmentId, entry.AccountNumber))
            .ToHashSet();

        var withoutNumber = new List<int>();
        var withoutType = new List<int>();
        var unknownTypes = new SortedDictionary<int, List<int>>();
        var unknownDepartments = new SortedDictionary<int, List<int>>();

        foreach (var row in rows.OrderBy(source => source.Id))
        {
            if (alreadyImported.Contains(row.Id))
            {
                report.Skipped++;
                continue;
            }

            Guid? departmentId = null;
            if (row.DepartmentId is { } legacyDepartmentId)
            {
                if (departmentIds.TryGetValue(legacyDepartmentId, out var known))
                {
                    departmentId = known;
                }
                else
                {
                    if (!unknownDepartments.TryGetValue(legacyDepartmentId, out var ids))
                    {
                        ids = [];
                        unknownDepartments[legacyDepartmentId] = ids;
                    }

                    ids.Add(row.Id);
                }
            }

            var description = LedgerAccount.NormalizeDescription(row.Description);
            if (description.Length > LedgerAccount.DescriptionMaxLength)
            {
                description = description[..LedgerAccount.DescriptionMaxLength].TrimEnd();
                report.Issues.Add(
                    $"Konto {row.Id}: Die Beschreibung ist länger als {LedgerAccount.DescriptionMaxLength} Zeichen und wurde gekürzt.");
            }

            LedgerAccount account;
            try
            {
                account = LedgerAccount.Create(
                    LedgerAccountId.New(),
                    row.AccountNumber,
                    description,
                    row.TypeNumber,
                    departmentId,
                    row.Id);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Konto {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            if (!row.IsDeleted)
            {
                if (account.AccountNumber.Length == 0)
                {
                    withoutNumber.Add(row.Id);
                }
                else if (!activeNumbers.Add((account.TypeNumber, account.DepartmentId, account.AccountNumber)))
                {
                    // Die Kontonummer wird nicht verändert: Sie geht an die Buchhaltung.
                    report.Failed++;
                    report.Issues.Add(
                        $"Konto {row.Id}: Dieselbe Kontonummer trägt bereits ein anderes aktives Konto desselben Bereichs und Typs. " +
                        "Nicht übernommen; im Altsystem bereinigen oder das Konto von Hand erfassen.");
                    continue;
                }

                if (row.TypeNumber == LedgerAccount.NoType)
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

            account.SetTenant(tenantId);
            account.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                account.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                account.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.ImportedAsDeleted++;
            }

            report.Imported++;
            await accounts.AddAsync(account, cancellationToken);
        }

        if (withoutNumber.Count > 0)
        {
            report.Issues.Add(
                $"{withoutNumber.Count} aktive Konten haben im Altsystem keine Kontonummer und wurden ohne Kontonummer übernommen; " +
                $"sie ist beim nächsten Speichern in der Maske zu ergänzen (intLedgerID: {JoinIds(withoutNumber)}).");
        }

        if (withoutType.Count > 0)
        {
            report.Issues.Add(
                $"{withoutType.Count} aktive Konten haben im Altsystem keinen Typ (intType leer oder 0) und wurden ohne Typ übernommen " +
                $"(intLedgerID: {JoinIds(withoutType)}).");
        }

        foreach (var (typeNumber, ids) in unknownTypes)
        {
            report.Issues.Add(
                $"Typ {typeNumber}: Der Typ «Kontoart» (Schlüssel {LedgerAccountTypeKey}) hat im neuen System keinen aktiven Wert mit dieser Nummer" +
                $"{(knownTypeNumbers is null ? " (den Typ gibt es dort noch nicht; zuerst den Befehl «types» ausführen)" : string.Empty)}. " +
                $"Die Nummer wurde unverändert übernommen (intLedgerID: {JoinIds(ids)}).");
        }

        foreach (var (legacyDepartmentId, ids) in unknownDepartments)
        {
            report.Issues.Add(
                $"Bereich {legacyDepartmentId} (intCompDepID): Im neuen System gibt es keinen Bereich mit diesem Schlüssel des Altsystems" +
                $"{(departmentIds.Count == 0 ? " (es ist noch kein Bereich übernommen; zuerst den Befehl «departments» ausführen)" : string.Empty)}. " +
                $"Die Konten wurden ohne Bereich übernommen (intLedgerID: {JoinIds(ids)}).");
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

    /// <summary>Nummern der aktiven Werte des Typs «Kontoart»; <c>null</c>, wenn es den Typ nicht gibt.</summary>
    private static async Task<IReadOnlySet<int>?> FindTypeNumbersAsync(SystemAdminDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var typeGroup = await context.Set<TypeGroup>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(group => group.Values)
            .FirstOrDefaultAsync(
                group => group.TenantId == tenantId && group.Key == LedgerAccountTypeKey && !group.IsDeleted,
                cancellationToken);

        return typeGroup?.Values.Where(value => !value.IsDeleted).Select(value => value.Number).ToHashSet();
    }

    /// <summary>
    /// Id des Bereichs je Schlüssel des Altsystems, einschliesslich gelöschter Bereiche: Ein Konto
    /// behält den Verweis auf seinen Bereich, auch wenn dieser im Altsystem gelöscht ist.
    /// </summary>
    private static async Task<IReadOnlyDictionary<int, Guid>> FindDepartmentsAsync(SystemAdminDbContext context, Guid tenantId, CancellationToken cancellationToken)
    {
        var departments = await context.Set<Department>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(department => department.TenantId == tenantId && department.LegacyId != null)
            .Select(department => new { department.Id, LegacyId = department.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        return departments.ToDictionary(department => department.LegacyId, department => department.Id.Value);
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
