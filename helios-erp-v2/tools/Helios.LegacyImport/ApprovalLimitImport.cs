using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.SystemAdmin.Domain.ApprovalLimits;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblUserAuditRole</c>, wie sie der Export liefert.</summary>
/// <param name="Module"><c>intSchemaTableID</c>; 0, wenn leer.</param>
/// <param name="UserId"><c>intUserID</c>; 0, wenn leer.</param>
/// <param name="DepartmentId"><c>intCompDepID</c>; 0, wenn leer («ohne Bereich»).</param>
/// <param name="Amount"><c>decAmount</c>; 0, wenn leer (wie <c>usp_COMM_GetUserAuditRole</c>).</param>
/// <param name="CompanyId"><c>intCompanyID</c>; <c>null</c>, wenn leer.</param>
public sealed record LegacyApprovalLimitRow(
    int Id,
    int Module,
    int UserId,
    int DepartmentId,
    decimal Amount,
    string Description,
    int? CompanyId,
    bool IsDeleted,
    LegacyStamp Stamp);

/// <summary>Bericht der Übernahme der Freigabegrenzen. Er nennt nur Alt-Schlüssel, nie Namen.</summary>
public sealed class ApprovalLimitImportReport
{
    public string Table { get; init; } = ApprovalLimitImport.Table;

    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Grenzen übernommen werden.</summary>
    public int LegacyCompanyId { get; set; }

    /// <summary>Die Firma des Mandanten trägt keinen Schlüssel des Altsystems; angenommen wurde die Firma 1.</summary>
    public bool LegacyCompanyIdAssumed { get; set; }

    /// <summary>Zeilen der Quelldatei.</summary>
    public int Read { get; set; }

    public int Imported { get; set; }

    /// <summary>Bereits bei einem früheren Lauf übernommen (erkannt am Alt-Schlüssel).</summary>
    public int AlreadyPresent { get; set; }

    public int Skipped => SkippedByReason.Values.Sum(list => list.Count);

    public int Failed { get; set; }

    /// <summary>Nicht übernommene Zeilen je Grund, mit den Alt-Schlüsseln aus <c>intUserAuditRoleID</c>.</summary>
    public SortedDictionary<string, LegacyIdList> SkippedByReason { get; } = new(StringComparer.Ordinal);

    /// <summary>Übernommene Zeilen, deren Beschreibung gekürzt wurde, mit den Alt-Schlüsseln aus <c>intUserAuditRoleID</c>.</summary>
    public LegacyIdList DescriptionShortened { get; } = new();

    public List<string> Issues { get; } = [];

    public void Skip(string reason, int legacyId)
    {
        if (!SkippedByReason.TryGetValue(reason, out var list))
        {
            list = new LegacyIdList();
            SkippedByReason[reason] = list;
        }

        list.LegacyIds.Add(legacyId.ToString(CultureInfo.InvariantCulture));
    }

    public string Summary() =>
        $"{Table} (Firma {LegacyCompanyId} des Altsystems{(LegacyCompanyIdAssumed ? ", angenommen" : string.Empty)}): " +
        $"{Read} Quellzeilen, {Imported} übernommen, {AlreadyPresent} bereits vorhanden, " +
        $"{Skipped} übersprungen, {Failed} fehlgeschlagen{(DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty)}";
}

/// <summary>
/// Übernimmt die Freigabegrenzen aus <c>tblUserAuditRole</c> (Maske «Benutzerautorisierung»).
/// </summary>
/// <remarks>
/// <para>
/// Gelesen wird die Datei <c>tblUserAuditRole.json</c> aus dem Export-Ordner; sie entsteht aus
/// <c>exports/approval-limits.tblUserAuditRole.sql</c>. Eine Altdatenbank wird nicht gelesen.
/// Vorher müssen <c>identity</c> und <c>departments</c> gelaufen sein: der Benutzer wird über
/// <c>User.LegacyId</c> gefunden, der Bereich über <c>Department.LegacyId</c>.
/// </para>
/// <para>
/// Der Lauf ist wiederholbar: eine Zeile, deren Alt-Schlüssel in der Firma schon vorhanden ist
/// (auch gelöscht), wird nicht noch einmal angelegt. Nicht übernommen und je Grund mit ihrem
/// Alt-Schlüssel genannt werden: Zeilen anderer Firmen, im Altsystem gelöschte Zeilen, Zeilen
/// ohne Benutzer, Zeilen für ein Modul, für das keine Grenze ausgewertet wird (alles ausser
/// 78 = Offerte), Zeilen, deren Benutzer oder Bereich nicht übernommen, im neuen System
/// gelöscht oder der Firma nicht zugeordnet ist, negative Beträge und doppelte Zeilen für
/// dasselbe Modul, denselben Benutzer und denselben Bereich (die Zeile mit dem kleinsten
/// Alt-Schlüssel gewinnt; im Altsystem galt die erste Zeile einer unsortierten Abfrage, die
/// übersprungenen Zeilen sind deshalb von Hand zu prüfen).
/// </para>
/// </remarks>
public static class ApprovalLimitImport
{
    /// <summary>Name des Befehls auf der Kommandozeile.</summary>
    public const string Command = "approval-limits";

    public const string Table = "tblUserAuditRole";

    public const string FileName = "tblUserAuditRole.json";

    /// <summary>Firma des Altsystems, wenn die Firma des Mandanten keinen Alt-Schlüssel trägt.</summary>
    public const int DefaultLegacyCompanyId = 1;

    public const string OtherCompany = "andere Firma des Altsystems (intCompanyID)";
    public const string DeletedInLegacy = "im Altsystem gelöscht (dbStatus = D)";
    public const string UserMissing = "ohne Benutzer (intUserID leer oder 0)";
    public const string ModuleNotEvaluated = "Modul ohne Auswertung (intSchemaTableID ist nicht 78 = Offerte)";
    public const string UserNotImported = "Benutzer nicht übernommen (im Altsystem gelöscht oder unbekannt)";
    public const string UserDeletedHere = "Benutzer im neuen System gelöscht";
    public const string UserNotInCompany = "Benutzer der Firma nicht zugeordnet";
    public const string DepartmentNotImported = "Bereich nicht übernommen (im Altsystem gelöscht oder unbekannt)";
    public const string DepartmentDeletedHere = "Bereich im neuen System gelöscht";
    public const string AmountInvalid = "Betrag unzulässig (negativ, zu gross oder mehr als zwei Nachkommastellen)";
    public const string Duplicate = "Modul, Benutzer und Bereich doppelt (Zeile mit kleinerem Alt-Schlüssel gewinnt; von Hand prüfen)";

    private const int AuditNameMaxLength = 100;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    private static readonly JsonSerializerOptions ReportJsonOptions = new()
    {
        WriteIndented = true,

        // Umlaute lesbar statt als Escape-Folge; der Bericht wird von Menschen geprüft.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    /// <summary>Führt die Übernahme aus und liefert den Exit-Code: 0 in Ordnung, 1 Abbruch, 2 Zeilen fehlgeschlagen.</summary>
    /// <param name="services">Dienste des laufenden Bereichs; aufgelöst wird <see cref="SystemAdminDbContext"/>.</param>
    /// <param name="exportDirectory">Ordner mit <c>tblUserAuditRole.json</c>.</param>
    /// <param name="tenantId">Id der Firma im neuen System.</param>
    /// <param name="dryRun">Probelauf: alles prüfen und zählen, nichts speichern.</param>
    /// <param name="reportPath">Datei für den Bericht (JSON) oder <c>null</c>, wenn keiner geschrieben wird.</param>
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

        ApprovalLimitImportReport report;
        try
        {
            var rows = ReadFile(Path.Combine(exportDirectory, FileName));
            var context = services.GetRequiredService<SystemAdminDbContext>();
            report = await ImportAsync(context, rows, tenantId, dryRun, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException exception)
        {
            // Abbruch, bevor etwas gespeichert wurde: Datei fehlt oder ist unlesbar, Firma fehlt usw.
            await Console.Error.WriteLineAsync("Abbruch: " + exception.Message).ConfigureAwait(false);
            return 1;
        }
        catch (DomainException exception)
        {
            // Beim Speichern abgelehnt (z. B. eindeutiger Index): nichts wurde übernommen.
            await Console.Error.WriteLineAsync("Abbruch beim Speichern: " + exception.Message).ConfigureAwait(false);
            return 1;
        }

        Console.WriteLine(report.Summary());
        foreach (var (reason, list) in report.SkippedByReason)
        {
            Console.WriteLine($"  - übersprungen, {reason}: {list.Count} (intUserAuditRoleID {string.Join(", ", list.LegacyIds)})");
        }

        if (report.DescriptionShortened.Count > 0)
        {
            Console.WriteLine($"  - Beschreibung gekürzt: {report.DescriptionShortened.Count} (intUserAuditRoleID {string.Join(", ", report.DescriptionShortened.LegacyIds)})");
        }

        foreach (var issue in report.Issues)
        {
            Console.WriteLine("  ! " + issue);
        }

        if (reportPath is not null)
        {
            var fullPath = Path.GetFullPath(reportPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            await File.WriteAllTextAsync(fullPath, JsonSerializer.Serialize(report, ReportJsonOptions), cancellationToken).ConfigureAwait(false);
            Console.WriteLine($"Bericht: {fullPath}");
        }

        return report.Failed > 0 ? 2 : 0;
    }

    /// <summary>Liest die exportierte Datei: ein JSON-Array flacher Objekte.</summary>
    public static IReadOnlyList<LegacyApprovalLimitRow> ReadFile(string path)
    {
        if (!File.Exists(path))
        {
            throw new InvalidDataException($"Die Datei '{path}' fehlt.");
        }

        var bytes = File.ReadAllBytes(path);
        ReadOnlyMemory<byte> json = bytes.AsSpan().StartsWith("﻿"u8) ? bytes.AsMemory(3) : bytes;
        return Parse(json);
    }

    /// <summary>Liest die Zeilen aus dem Inhalt der exportierten Datei (UTF-8, ohne Byte-Order-Mark).</summary>
    public static IReadOnlyList<LegacyApprovalLimitRow> Parse(ReadOnlyMemory<byte> json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Die Datei '{FileName}' ist kein gültiges JSON: {exception.Message}", exception);
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException($"Die Datei '{FileName}' muss ein JSON-Array enthalten.");
            }

            var rows = new List<LegacyApprovalLimitRow>();
            var seen = new HashSet<int>();
            var index = 0;
            foreach (var element in document.RootElement.EnumerateArray())
            {
                index++;
                if (element.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidDataException($"Die Datei '{FileName}', Eintrag {index}: erwartet wird ein Objekt.");
                }

                LegacyApprovalLimitRow row;
                try
                {
                    row = new LegacyApprovalLimitRow(
                        LegacyJson.ReadRequiredInt(element, "intUserAuditRoleID"),
                        LegacyJson.ReadInt(element, "intSchemaTableID") ?? 0,
                        LegacyJson.ReadInt(element, "intUserID") ?? 0,
                        LegacyJson.ReadInt(element, "intCompDepID") ?? 0,
                        ReadDecimal(element, "decAmount") ?? 0m,
                        (LegacyJson.ReadText(element, "strDescription") ?? string.Empty).Trim(),
                        LegacyJson.ReadInt(element, "intCompanyID"),
                        LegacyJson.ReadIsDeleted(element),
                        LegacyJson.ReadStamp(element));
                }
                catch (FormatException exception)
                {
                    throw new InvalidDataException($"Die Datei '{FileName}', Eintrag {index}: {exception.Message}", exception);
                }

                if (!seen.Add(row.Id))
                {
                    throw new InvalidDataException($"Die Datei '{FileName}' enthält intUserAuditRoleID {row.Id} mehrfach.");
                }

                rows.Add(row);
            }

            return rows;
        }
    }

    /// <summary>Prüft und übernimmt die Zeilen. Gespeichert wird am Ende in einem Schritt, im Probelauf gar nicht.</summary>
    public static async Task<ApprovalLimitImportReport> ImportAsync(
        SystemAdminDbContext context,
        IReadOnlyList<LegacyApprovalLimitRow> rows,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);

        var report = new ApprovalLimitImportReport { DryRun = dryRun, Read = rows.Count };

        // Die Firma des Altsystems, zu der der Mandant gehört, steht seit dem Befehl «identity» an der Firma.
        var companyKey = TenantId.From(tenantId);
        var company = await context.Companies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Id == companyKey && !entry.IsDeleted, cancellationToken)
            .ConfigureAwait(false);
        if (company is null)
        {
            throw new InvalidDataException($"Die Firma mit der Id {tenantId} gibt es im neuen System nicht. Zuerst 'identity' ausführen.");
        }

        if (company.LegacyId is { } legacyCompanyId)
        {
            report.LegacyCompanyId = legacyCompanyId;
        }
        else
        {
            report.LegacyCompanyId = DefaultLegacyCompanyId;
            report.LegacyCompanyIdAssumed = true;
            report.Issues.Add(
                $"Die Firma des Mandanten trägt keinen Schlüssel des Altsystems; übernommen wird die Firma {DefaultLegacyCompanyId}.");
        }

        // Benutzer stehen über allen Firmen. Gelöschte werden mitgelesen, damit der Bericht den Grund nennen kann.
        var users = (await context.Users
                .IgnoreQueryFilters()
                .Where(user => user.LegacyId != null)
                .Select(user => new { user.Id, LegacyId = user.LegacyId!.Value, user.IsDeleted })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(user => user.LegacyId, user => (user.Id, user.IsDeleted));

        // Zur Firma gehört, wer eine nicht gelöschte Zuordnung hat.
        var members = (await context.Memberships
                .IgnoreQueryFilters()
                .Where(membership => membership.TenantId == tenantId && !membership.IsDeleted)
                .Select(membership => membership.UserId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToHashSet();

        // Bereiche der Firma, auch gelöschte, damit der Bericht den Grund nennen kann.
        var departments = (await context.Set<Department>()
                .IgnoreQueryFilters()
                .Where(department => department.TenantId == tenantId && department.LegacyId != null)
                .Select(department => new { department.Id, LegacyId = department.LegacyId!.Value, department.IsDeleted })
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(department => department.LegacyId, department => (department.Id, department.IsDeleted));

        // Alle Grenzen der Firma, auch gelöschte: ihr Alt-Schlüssel bleibt vergeben.
        var existing = await context.Set<ApprovalLimit>()
            .IgnoreQueryFilters()
            .Where(limit => limit.TenantId == tenantId)
            .Select(limit => new { limit.LegacyId, limit.Module, limit.UserId, limit.DepartmentId, limit.IsDeleted })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var knownLegacyIds = existing.Where(entry => entry.LegacyId is not null).Select(entry => entry.LegacyId!.Value).ToHashSet();

        // Je Modul, Benutzer und Bereich gibt es unter den nicht gelöschten Zeilen einer Firma nur eine Grenze.
        var keys = existing
            .Where(entry => !entry.IsDeleted)
            .Select(entry => (entry.Module, entry.UserId, entry.DepartmentId))
            .ToHashSet();

        foreach (var row in rows.OrderBy(row => row.Id))
        {
            if (row.CompanyId != report.LegacyCompanyId)
            {
                report.Skip(OtherCompany, row.Id);
                continue;
            }

            if (knownLegacyIds.Contains(row.Id))
            {
                report.AlreadyPresent++;
                continue;
            }

            if (Reject(row, users, members, departments) is { } reason)
            {
                report.Skip(reason, row.Id);
                continue;
            }

            var module = (ApprovalModule)row.Module;
            var userId = users[row.UserId].Id;
            DepartmentId? departmentId = row.DepartmentId > 0 ? departments[row.DepartmentId].Id : null;

            var key = (module, userId, departmentId);
            if (!keys.Add(key))
            {
                report.Skip(Duplicate, row.Id);
                continue;
            }

            var description = row.Description;
            var shortened = description.Length > ApprovalLimit.DescriptionMaxLength;
            if (shortened)
            {
                description = description[..ApprovalLimit.DescriptionMaxLength];
            }

            ApprovalLimit limit;
            try
            {
                limit = ApprovalLimit.Create(ApprovalLimitId.New(), module, userId, departmentId, row.Amount, description, row.Id);
            }
            catch (DomainException exception)
            {
                keys.Remove(key);
                report.Failed++;
                report.Issues.Add($"Freigabegrenze {row.Id}: {exception.Message}");
                continue;
            }

            limit.SetTenant(tenantId);
            limit.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                limit.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            await context.Set<ApprovalLimit>().AddAsync(limit, cancellationToken).ConfigureAwait(false);
            report.Imported++;
            if (shortened)
            {
                report.DescriptionShortened.LegacyIds.Add(row.Id.ToString(CultureInfo.InvariantCulture));
            }
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return report;
    }

    /// <summary>Grund, aus dem die Zeile nicht übernommen wird, oder <c>null</c>.</summary>
    private static string? Reject(
        LegacyApprovalLimitRow row,
        Dictionary<int, (UserId Id, bool IsDeleted)> users,
        HashSet<UserId> members,
        Dictionary<int, (DepartmentId Id, bool IsDeleted)> departments)
    {
        if (row.IsDeleted)
        {
            return DeletedInLegacy;
        }

        if (row.UserId <= 0)
        {
            return UserMissing;
        }

        if (!ApprovalModules.IsDefined(row.Module))
        {
            return ModuleNotEvaluated;
        }

        if (!users.TryGetValue(row.UserId, out var user))
        {
            return UserNotImported;
        }

        if (user.IsDeleted)
        {
            return UserDeletedHere;
        }

        if (!members.Contains(user.Id))
        {
            return UserNotInCompany;
        }

        // 0 und leer heissen «ohne Bereich» und brauchen keinen Bereich im neuen System.
        if (row.DepartmentId > 0)
        {
            if (!departments.TryGetValue(row.DepartmentId, out var department))
            {
                return DepartmentNotImported;
            }

            if (department.IsDeleted)
            {
                return DepartmentDeletedHere;
            }
        }

        return ApprovalLimit.CheckAmount(row.Amount) is null ? null : AmountInvalid;
    }

    /// <summary>Betrag als Zahl oder als Text mit Punkt als Dezimalzeichen; <c>null</c>, wenn leer.</summary>
    private static decimal? ReadDecimal(JsonElement row, string name)
    {
        if (LegacyJson.ReadText(row, name) is not { } text || string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return decimal.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new FormatException($"{name} ist keine Zahl.");
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= AuditNameMaxLength ? value : value[..AuditNameMaxLength];
}
