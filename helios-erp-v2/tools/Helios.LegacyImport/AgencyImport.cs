using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.Employee.Domain.Agencies;
using Helios.Modules.Employee.Infrastructure.Persistence;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblTempResourceGroup</c>, wie sie <c>exports/agencies.tblTempResourceGroup.sql</c> liefert.</summary>
/// <param name="MailText"><c>strRemarks</c>: Text der Bestell-Mail, im Altsystem RTF.</param>
/// <param name="SendTime"><c>dtmTimeToSend</c>: nur die Uhrzeit zählt.</param>
/// <param name="IsActive"><c>IsActive</c>; <c>null</c>, wenn die Spalte leer ist.</param>
public sealed record LegacyAgencyRow(
    int Id,
    string? Name,
    string? ContactName,
    string? Street,
    int? CountryId,
    string? PostalCode,
    string? City,
    string? Phone,
    string? Fax,
    string? MailText,
    string? Email,
    DateTime? SendTime,
    int? IsActive,
    int? DepartmentId,
    int? CompanyId,
    bool IsDeleted,
    LegacyStamp Stamp)
{
    public static IReadOnlyList<LegacyAgencyRow> ReadFile(string path)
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

    private static LegacyAgencyRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intTempResourceGroupID"),
            LegacyJson.ReadText(row, "strAgencyName"),
            LegacyJson.ReadText(row, "strName"),
            LegacyJson.ReadText(row, "strAddress1"),
            LegacyJson.ReadInt(row, "intCountryID"),
            LegacyJson.ReadText(row, "strZip"),
            LegacyJson.ReadText(row, "strCity"),
            LegacyJson.ReadText(row, "strPhone1"),
            LegacyJson.ReadText(row, "strPhone2"),
            LegacyJson.ReadText(row, "strRemarks"),
            LegacyJson.ReadText(row, "strEMail"),
            LegacyJson.ReadDateTime(row, "dtmTimeToSend"),
            LegacyJson.ReadInt(row, "IsActive"),
            LegacyJson.ReadInt(row, "intCompDepID"),
            LegacyJson.ReadInt(row, "intCompanyID"),
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row));
}

/// <summary>Ergebnis eines Übernahmelaufs der Agenturen. Zeilen werden nur mit ihrem alten Schlüssel genannt.</summary>
public sealed class AgencyImportReport
{
    public string Table { get; init; } = string.Empty;

    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Agenturen übernommen werden; <c>null</c>, wenn der Export nur eine Firma enthält.</summary>
    public int? LegacyCompanyId { get; set; }

    public int SourceRows { get; set; }

    public int Imported { get; set; }

    public int ImportedAsDeleted { get; set; }

    public int ImportedInactive { get; set; }

    public int Skipped { get; set; }

    public int SkippedOtherCompany { get; set; }

    public int Failed { get; set; }

    /// <summary>Agenturen, deren Mail-Text aus RTF in reinen Text gewandelt wurde (<c>intTempResourceGroupID</c>).</summary>
    public List<int> RtfLegacyIds { get; } = [];

    /// <summary>Agenturen, deren E-Mail-Adresse ungültig ist und deshalb nicht übernommen wurde.</summary>
    public List<int> InvalidEmailLegacyIds { get; } = [];

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"{Table}: {SourceRows} Quellzeilen, {Imported} übernommen (davon {ImportedAsDeleted} als gelöscht, " +
        $"{ImportedInactive} nicht aktiv, {RtfLegacyIds.Count} mit Mail-Text aus RTF, {InvalidEmailLegacyIds.Count} ohne die ungültige E-Mail-Adresse), " +
        $"{Skipped} übersprungen (bereits vorhanden), {SkippedOtherCompany} übersprungen (andere Firma), {Failed} fehlgeschlagen" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>
/// Übernimmt die Agenturen aus <c>tblTempResourceGroup</c> (Befehl <c>agencies</c>, Maske «Agentur Kontakt»).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Gelesen wird <c>&lt;Export-Ordner&gt;/tblTempResourceGroup.json</c>, nie eine Datenbank.</item>
/// <item>Wiederholbar: bereits übernommene Zeilen (erkannt an <c>intTempResourceGroupID</c>) werden übersprungen.</item>
/// <item>
/// Enthält der Export mehrere Firmen, gilt die Firma des Altsystems, mit der die Firma des
/// Mandanten verknüpft ist (<c>Company.LegacyId</c>, gesetzt vom Befehl <c>identity</c>), sonst Firma 1.
/// </item>
/// <item>
/// Bereich (<c>intCompDepID</c>): Verweis auf einen übernommenen Bereich (Befehl <c>departments</c>
/// zuerst). Fehlt der Bereich im neuen System, wird die Zeile nicht übernommen. 0 oder leer wird
/// ohne Bereich übernommen und gemeldet; in der Maske lässt sich die Agentur dann erst mit einem
/// Bereich speichern.
/// </item>
/// <item>
/// Land (<c>intCountryID</c>): Verweis auf ein übernommenes Land (Befehl <c>countries</c> zuerst);
/// 0 heisst «kein Land». Ein unbekanntes Land wird gemeldet und bleibt leer.
/// </item>
/// <item>
/// Mail-Text (<c>strRemarks</c>): RTF wird zu reinem Text, die Formatierung geht verloren. Der
/// Bericht nennt die betroffenen Zeilen in <see cref="AgencyImportReport.RtfLegacyIds"/>.
/// </item>
/// <item>
/// Versandzeit (<c>dtmTimeToSend</c>): nur die Uhrzeit. 00:00 gilt als «keine»: Das Altsystem
/// schrieb beim Anlegen der Agenturen diese Zeit in jede Zeile (<c>usp_EMPL_MakeTempResourceGroup</c>)
/// und zeigt sie auch für leere Werte.
/// </item>
/// <item>Aktiv: eine leere Spalte gilt als aktiv, wie die Maske des Altsystems sie zeigt.</item>
/// <item>
/// E-Mail: Das Altsystem prüfte die Adresse nicht. Eine ungültige Adresse wird nicht übernommen;
/// der Bericht nennt die Zeilen in <see cref="AgencyImportReport.InvalidEmailLegacyIds"/>.
/// </item>
/// <item>Gelöschte Zeilen (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen.</item>
/// <item>
/// Der Name ist neu unter den nicht gelöschten Agenturen eines Bereichs eindeutig. Trägt eine
/// weitere Zeile desselben Bereichs denselben Namen, erhält sie den Schlüssel des Altsystems angehängt.
/// </item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, ohne Inhalte.</item>
/// </list>
/// </remarks>
public static class AgencyImport
{
    public const string Command = "agencies";

    /// <summary>Datei im Export-Ordner, die das Export-Script liefert.</summary>
    public const string SourceFileName = "tblTempResourceGroup.json";

    private const string Table = "tblTempResourceGroup";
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

        AgencyImportReport report;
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

            IReadOnlyList<LegacyAgencyRow> rows;
            try
            {
                rows = LegacyAgencyRow.ReadFile(sourceFile);
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"'{sourceFile}' ist kein gültiges JSON: {exception.Message}", exception);
            }

            var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();

            // Die Firma wird nur gebraucht, wenn der Export mehrere enthält.
            int? legacyCompanyId = null;
            if (rows.Select(row => row.CompanyId ?? 0).Distinct().Count() > 1)
            {
                legacyCompanyId = await ResourceFunctionImport.FindLegacyCompanyIdAsync(systemAdmin, tenantId, cancellationToken);
            }

            var departments = await LegacyDepartments.LoadAsync(systemAdmin, tenantId, cancellationToken);
            var countries = (await CountryImport.LoadIdMapAsync(
                    services.GetRequiredService<AddressDbContext>(), tenantId, cancellationToken))
                .ToDictionary(pair => pair.Key, pair => pair.Value.Value);

            var context = services.GetRequiredService<EmployeeDbContext>();
            report = await ImportAsync(context, rows, departments, countries, tenantId, legacyCompanyId, dryRun, cancellationToken);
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
    /// <param name="departments">Bereiche des neuen Systems: alter Schlüssel (<c>intCompDepID</c>) → neue Id.</param>
    /// <param name="countries">Länder des neuen Systems: alter Schlüssel (<c>intCountryID</c>) → neue Id.</param>
    /// <param name="legacyCompanyId">
    /// Nur Zeilen dieser Firma des Altsystems übernehmen; <c>null</c> übernimmt alle (der Export
    /// enthält dann nur eine Firma).
    /// </param>
    public static async Task<AgencyImportReport> ImportAsync(
        EmployeeDbContext context,
        IReadOnlyList<LegacyAgencyRow> rows,
        IReadOnlyDictionary<int, Guid> departments,
        IReadOnlyDictionary<int, Guid> countries,
        Guid tenantId,
        int? legacyCompanyId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(departments);
        ArgumentNullException.ThrowIfNull(countries);

        if (legacyCompanyId is null && rows.Select(row => row.CompanyId ?? 0).Distinct().Count() > 1)
        {
            throw new InvalidDataException(
                "Der Export enthält Agenturen mehrerer Firmen des Altsystems; die zu übernehmende Firma ist nicht angegeben.");
        }

        var duplicateIds = rows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicateIds.Count > 0)
        {
            throw new InvalidDataException(
                $"Der Export enthält intTempResourceGroupID mehrfach: {string.Join(", ", duplicateIds)}.");
        }

        var report = new AgencyImportReport
        {
            Table = Table,
            DryRun = dryRun,
            SourceRows = rows.Count,
            LegacyCompanyId = legacyCompanyId,
        };
        var agencies = context.Set<Agency>();

        // Bereits übernommene Zeilen (auch gelöschte).
        var imported = (await agencies
                .IgnoreQueryFilters()
                .Where(agency => agency.TenantId == tenantId && agency.LegacyId != null)
                .Select(agency => agency.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // Namen der nicht gelöschten Agenturen je Bereich, die es im neuen System schon gibt.
        var activeNameKeys = (await agencies
                .IgnoreQueryFilters()
                .Where(agency => agency.TenantId == tenantId && !agency.IsDeleted && agency.NameKey != "")
                .Select(agency => new { agency.DepartmentId, agency.NameKey })
                .ToListAsync(cancellationToken))
            .Select(entry => (entry.DepartmentId, entry.NameKey))
            .ToHashSet();

        var withoutDepartment = new List<int>();
        var withoutName = new List<int>();
        var unknownCountry = new List<int>();
        var activeByDefault = new List<int>();
        var renamed = new List<int>();

        foreach (var row in rows.OrderBy(source => source.Id))
        {
            if (legacyCompanyId is not null && (row.CompanyId ?? 0) != legacyCompanyId)
            {
                report.SkippedOtherCompany++;
                continue;
            }

            if (imported.Contains(row.Id))
            {
                report.Skipped++;
                continue;
            }

            Guid? departmentId = null;
            if (row.DepartmentId is { } legacyDepartmentId and not 0)
            {
                if (!departments.TryGetValue(legacyDepartmentId, out var mappedDepartment))
                {
                    report.Failed++;
                    report.Issues.Add(
                        $"Agentur {row.Id}: Den Bereich {legacyDepartmentId} (intCompDepID) gibt es im neuen System nicht " +
                        "(Befehl «departments» zuerst ausführen). Nicht übernommen.");
                    continue;
                }

                departmentId = mappedDepartment;
            }

            Guid? countryId = null;
            var hasUnknownCountry = false;
            if (row.CountryId is { } legacyCountryId and not 0)
            {
                if (countries.TryGetValue(legacyCountryId, out var mappedCountry))
                {
                    countryId = mappedCountry;
                }
                else
                {
                    hasUnknownCountry = true;
                }
            }

            var wasRtf = LegacyContractText.IsRtf(row.MailText);
            var mailText = LegacyContractText.ToPlainText(row.MailText);

            var emailIsValid = Agency.TryNormalizeEmail(row.Email, out _);

            var name = Agency.NormalizeLine(row.Name);
            var wasRenamed = false;
            if (!row.IsDeleted && name.Length > 0 && activeNameKeys.Contains((departmentId, Agency.NormalizeNameKey(name))))
            {
                name = $"{name} ({row.Id})";
                wasRenamed = true;
            }

            Agency agency;
            try
            {
                agency = Agency.Create(
                    AgencyId.New(),
                    new AgencyDetails(
                        name,
                        row.ContactName,
                        row.Street,
                        row.PostalCode,
                        row.City,
                        countryId,
                        row.Phone,
                        row.Fax,
                        emailIsValid ? row.Email : null,
                        mailText,
                        ToSendTime(row.SendTime),
                        row.IsActive != 0,
                        departmentId),
                    legacyId: row.Id);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Agentur {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            if (!row.IsDeleted && agency.NameKey.Length > 0 && !activeNameKeys.Add((agency.DepartmentId, agency.NameKey)))
            {
                // Auch mit angehängtem Schlüssel nicht eindeutig; kommt in echten Daten praktisch nicht vor.
                report.Failed++;
                report.Issues.Add($"Agentur {row.Id}: Der Name ist auch mit angehängtem Schlüssel nicht eindeutig. Nicht übernommen.");
                continue;
            }

            agency.SetTenant(tenantId);
            agency.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                agency.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                agency.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.ImportedAsDeleted++;
            }

            if (!agency.IsActive)
            {
                report.ImportedInactive++;
            }

            if (wasRtf)
            {
                report.RtfLegacyIds.Add(row.Id);
            }

            if (!emailIsValid)
            {
                report.InvalidEmailLegacyIds.Add(row.Id);
            }

            if (departmentId is null)
            {
                withoutDepartment.Add(row.Id);
            }

            if (agency.Name.Length == 0)
            {
                withoutName.Add(row.Id);
            }

            if (hasUnknownCountry)
            {
                unknownCountry.Add(row.Id);
            }

            if (row.IsActive is null)
            {
                activeByDefault.Add(row.Id);
            }

            if (wasRenamed)
            {
                renamed.Add(row.Id);
            }

            report.Imported++;
            imported.Add(row.Id);
            await agencies.AddAsync(agency, cancellationToken);
        }

        AddIssue(
            report,
            report.RtfLegacyIds,
            "Agenturen tragen einen formatierten Mail-Text (RTF); er wurde als reiner Text übernommen, die Formatierung ist verloren");
        AddIssue(
            report,
            report.InvalidEmailLegacyIds,
            "Agenturen tragen im Altsystem eine ungültige E-Mail-Adresse; sie wurde nicht übernommen und ist im Altsystem nachzusehen");
        AddIssue(
            report,
            withoutDepartment,
            "Agenturen haben im Altsystem keinen Bereich (intCompDepID leer oder 0); sie wurden ohne Bereich übernommen und lassen sich erst mit einem Bereich speichern");
        AddIssue(report, withoutName, "Agenturen haben im Altsystem keinen Namen; sie wurden ohne Namen übernommen");
        AddIssue(
            report,
            unknownCountry,
            "Agenturen verweisen auf ein Land, das es im neuen System nicht gibt (Befehl «countries» zuerst ausführen); sie wurden ohne Land übernommen");
        AddIssue(
            report,
            activeByDefault,
            "Agenturen haben im Altsystem kein Kennzeichen «Aktiv» (Spalte leer); sie wurden als aktiv übernommen");
        AddIssue(
            report,
            renamed,
            "Agenturen tragen einen Namen, den im selben Bereich bereits eine andere Agentur trägt; der Schlüssel des Altsystems wurde angehängt");

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    private static void AddIssue(AgencyImportReport report, List<int> legacyIds, string text)
    {
        if (legacyIds.Count > 0)
        {
            report.Issues.Add($"{legacyIds.Count} {text} (intTempResourceGroupID: {string.Join(", ", legacyIds)}).");
        }
    }

    /// <summary>Nur die Uhrzeit zählt; 00:00 heisst im Altsystem «keine Versandzeit».</summary>
    private static TimeOnly? ToSendTime(DateTime? value)
    {
        if (value is not { } moment)
        {
            return null;
        }

        var time = new TimeOnly(moment.Hour, moment.Minute);
        return time == TimeOnly.MinValue ? null : time;
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
