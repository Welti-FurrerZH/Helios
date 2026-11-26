using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.SystemAdmin.Domain.Notices;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Eine Zeile aus dem Export <c>exports/notices.tblTextDashboard.sql</c>: eine Mitteilung aus
/// <c>tblTextDashboard</c> in einer Sprache (Titel und Text aus <c>tblTextDetail</c>).
/// </summary>
/// <param name="LanguageId"><c>intLanguageID</c> der Sprachfassung; <c>null</c>, wenn die Mitteilung keinen Titel-Eintrag hat.</param>
/// <param name="TextRowDeleted">Der Titel- oder der Text-Eintrag dieser Sprachfassung ist im Altsystem gelöscht.</param>
public sealed record LegacyNoticeRow(
    int Id,
    int CompanyId,
    DateTime? IssueDate,
    int SortOrder,
    bool IsActive,
    bool IsDeleted,
    int? LanguageId,
    string? Title,
    string? Text,
    bool TextRowDeleted,
    LegacyStamp Stamp)
{
    public static LegacyNoticeRow Parse(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intTextDashboardID"),
        LegacyJson.ReadInt(row, "intCompanyID") ?? 0,
        LegacyJson.ReadDateTime(row, "dtmIssueDate"),
        LegacyJson.ReadInt(row, "intSort") ?? 0,
        LegacyJson.ReadFlag(row, "IsActive"),
        LegacyJson.ReadIsDeleted(row),
        LegacyJson.ReadInt(row, "intLanguageID"),
        LegacyJson.ReadText(row, "strTitle"),
        LegacyJson.ReadText(row, "strText"),
        IsDeletedStatus(LegacyJson.ReadText(row, "strTitleStatus")) || IsDeletedStatus(LegacyJson.ReadText(row, "strTextStatus")),
        LegacyJson.ReadStamp(row));

    private static bool IsDeletedStatus(string? status) =>
        string.Equals(status?.Trim(), "D", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Ergebnis der Übernahme der internen Mitteilungen. Enthält nur Schlüssel des Altsystems, keine Inhalte.</summary>
public sealed class NoticeImportReport
{
    public string Table { get; init; } = "tblTextDashboard";

    public bool DryRun { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>Schlüssel der Firma im Altsystem, zu der der Mandant gehört.</summary>
    public int LegacyCompanyId { get; set; }

    /// <summary>Zeilen der Export-Datei (eine je Mitteilung und Sprachfassung).</summary>
    public int SourceRows { get; set; }

    /// <summary>Mitteilungen in der Export-Datei.</summary>
    public int SourceNotices { get; set; }

    public int Imported { get; set; }

    public int ImportedAsDeleted { get; set; }

    /// <summary>Bereits übernommen (am Schlüssel des Altsystems erkannt).</summary>
    public int Skipped { get; set; }

    public int Failed { get; set; }

    /// <summary>Mitteilungen anderer Firmen des Altsystems; sie gehören nicht zu diesem Mandanten.</summary>
    public List<int> OtherCompany { get; } = [];

    /// <summary>Text war RTF: Formatierung entfernt, als reiner Text übernommen.</summary>
    public List<int> ConvertedFromRtf { get; } = [];

    /// <summary>Text enthielt HTML: Markup entfernt, als reiner Text übernommen.</summary>
    public List<int> ConvertedFromHtml { get; } = [];

    /// <summary>Übernommen wurde eine andere Sprachfassung als die bevorzugte (Deutsch).</summary>
    public List<int> OtherLanguageUsed { get; } = [];

    /// <summary>Weitere Sprachfassungen mit abweichendem Inhalt, die nicht übernommen wurden.</summary>
    public List<int> FurtherLanguagesDropped { get; } = [];

    /// <summary>Datum fehlte im Altsystem: das Erstellungsdatum wurde verwendet.</summary>
    public List<int> IssueDateFromCreated { get; } = [];

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"{Table}: {SourceNotices} Mitteilungen in {SourceRows} Quellzeilen (Firma {LegacyCompanyId} des Altsystems), " +
        $"{Imported} übernommen (davon {ImportedAsDeleted} als gelöscht), {Skipped} übersprungen (bereits vorhanden), " +
        $"{OtherCompany.Count} anderer Firmen ausgelassen, {Failed} fehlgeschlagen; " +
        $"Text aus RTF in reinen Text gewandelt: {ConvertedFromRtf.Count}, aus HTML: {ConvertedFromHtml.Count}" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>
/// Übernimmt die internen Mitteilungen aus <c>tblTextDashboard</c> (Befehl <c>notices</c>).
/// </summary>
/// <remarks>
/// <para>
/// Gelesen wird <c>tblTextDashboard.json</c> aus dem Export-Ordner, nie eine Datenbank des
/// Altsystems. Der Lauf ist wiederholbar: bereits übernommene Mitteilungen (erkannt an
/// <c>intTextDashboardID</c>) werden übersprungen. Im Altsystem gelöschte Mitteilungen
/// (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen.
/// </para>
/// <para>
/// Der Text des Altsystems ist RTF. Er wird in reinen Text gewandelt: Absätze werden zu
/// Zeilenumbrüchen, Schrift, Farbe und Bilder entfallen. Das neue System zeigt Mitteilungen
/// ausschliesslich als reinen Text.
/// </para>
/// <para>
/// Titel und Text lagen im Altsystem je Sprache vor; das neue System führt eine Fassung.
/// Übernommen wird die deutsche Fassung, ersatzweise die Fassung mit der kleinsten Sprach-Id,
/// die einen Titel hat. Übernommen werden nur die Mitteilungen der Firma des Altsystems, mit
/// der der Mandant verknüpft ist (Befehl <c>identity</c>).
/// </para>
/// </remarks>
public static class NoticeImport
{
    public const string Command = "notices";

    public const string SourceFile = "tblTextDashboard.json";

    /// <summary><c>xst_Language.intLanguageID</c> der deutschen Fassung (<c>de-DE</c>).</summary>
    private const int PreferredLanguageId = 2;

    private const int AuditNameMaxLength = 100;

    private const int ExitOk = 0;
    private const int ExitAborted = 1;
    private const int ExitWithFailures = 2;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>Führt die Übernahme aus und liefert den Rückgabewert des Programms (0 gut, 1 Abbruch, 2 mit Fehlern).</summary>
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

        NoticeImportReport report;
        try
        {
            var rows = ReadFile(Path.Combine(Path.GetFullPath(exportDirectory), SourceFile));
            var context = services.GetRequiredService<SystemAdminDbContext>();
            report = await ImportAsync(context, rows, tenantId, dryRun, cancellationToken);
        }
        catch (InvalidDataException exception)
        {
            // Abbruch, bevor etwas gespeichert wurde: Datei fehlt oder ist unlesbar, Firma fehlt usw.
            Console.Error.WriteLine("Abbruch: " + exception.Message);
            return ExitAborted;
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

                // Umlaute lesbar statt als ü; der Bericht wird von Menschen geprüft.
                Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
            };

            var fullPath = Path.GetFullPath(reportPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            await File.WriteAllTextAsync(fullPath, JsonSerializer.Serialize(report, jsonOptions), cancellationToken);
            Console.WriteLine($"Bericht: {fullPath}");
        }

        return report.Failed > 0 ? ExitWithFailures : ExitOk;
    }

    /// <summary>Liest die Export-Datei: ein JSON-Array flacher Objekte.</summary>
    /// <exception cref="InvalidDataException">Die Datei fehlt oder hat nicht die erwartete Form.</exception>
    public static IReadOnlyList<LegacyNoticeRow> ReadFile(string path)
    {
        if (!File.Exists(path))
        {
            throw new InvalidDataException($"Die Datei '{path}' fehlt.");
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException($"Die Datei '{SourceFile}' muss ein JSON-Array enthalten.");
            }

            var rows = new List<LegacyNoticeRow>();
            var index = 0;
            foreach (var element in document.RootElement.EnumerateArray())
            {
                index++;
                if (element.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidDataException($"Die Datei '{SourceFile}', Eintrag {index}: erwartet wird ein Objekt.");
                }

                try
                {
                    rows.Add(LegacyNoticeRow.Parse(element));
                }
                catch (FormatException exception)
                {
                    throw new InvalidDataException($"Die Datei '{SourceFile}', Eintrag {index}: {exception.Message}", exception);
                }
            }

            return rows;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Die Datei '{SourceFile}' ist kein gültiges JSON: {exception.Message}", exception);
        }
    }

    /// <summary>Übernimmt die gelesenen Zeilen in den Mandanten. Speichert nur, wenn es kein Probelauf ist.</summary>
    public static async Task<NoticeImportReport> ImportAsync(
        SystemAdminDbContext context,
        IReadOnlyList<LegacyNoticeRow> rows,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);

        var report = new NoticeImportReport { DryRun = dryRun, TenantId = tenantId, SourceRows = rows.Count };

        // Die Firma des Altsystems, zu der der Mandant gehört, steht seit dem Befehl «identity» an der Firma.
        var companyKey = Helios.Shared.Domain.Primitives.TenantId.From(tenantId);
        var company = await context.Companies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .FirstOrDefaultAsync(entry => entry.Id == companyKey, cancellationToken);
        if (company is null || company.IsDeleted)
        {
            throw new InvalidDataException(
                $"Die Firma mit der Id {tenantId} gibt es im neuen System nicht. Zuerst den Befehl «identity» ausführen.");
        }

        if (company.LegacyId is not { } legacyCompanyId)
        {
            throw new InvalidDataException(
                $"Die Firma mit der Id {tenantId} ist mit keiner Firma des Altsystems verknüpft. Zuerst den Befehl «identity» ausführen.");
        }

        report.LegacyCompanyId = legacyCompanyId;

        var notices = context.Set<Notice>();
        var alreadyImported = (await notices
                .IgnoreQueryFilters()
                .Where(notice => notice.TenantId == tenantId && notice.LegacyId != null)
                .Select(notice => notice.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var groups = rows.GroupBy(row => row.Id).OrderBy(group => group.Key).ToList();
        report.SourceNotices = groups.Count;

        foreach (var group in groups)
        {
            var legacyId = group.Key;
            var head = group.First();

            if (head.CompanyId != legacyCompanyId)
            {
                report.OtherCompany.Add(legacyId);
                continue;
            }

            if (alreadyImported.Contains(legacyId))
            {
                report.Skipped++;
                continue;
            }

            var variant = ChooseVariant(group);
            var title = LegacyNoticeText.ToPlainText(variant.Title);
            var format = LegacyNoticeText.Detect(variant.Text);
            var text = LegacyNoticeText.ToPlainText(variant.Text);

            var issueDate = head.IssueDate ?? head.Stamp.CreatedAt;
            if (issueDate is null)
            {
                report.Failed++;
                report.Issues.Add($"Mitteilung {legacyId}: weder Datum noch Erstellungsdatum vorhanden; nicht übernommen.");
                continue;
            }

            Notice notice;
            try
            {
                notice = Notice.Create(
                    NoticeId.New(),
                    DateOnly.FromDateTime(issueDate.Value),
                    title,
                    text,
                    head.SortOrder,
                    head.IsActive,
                    legacyId);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Mitteilung {legacyId}: {exception.Message}");
                continue;
            }

            notice.SetTenant(tenantId);
            notice.SetCreated(ToOffset(head.Stamp.CreatedAt), Limit(head.Stamp.CreatedBy));
            if (head.Stamp.UpdatedAt is not null)
            {
                notice.SetModified(ToOffset(head.Stamp.UpdatedAt), Limit(head.Stamp.UpdatedBy));
            }

            if (head.IsDeleted)
            {
                notice.MarkDeleted(ToOffset(head.Stamp.UpdatedAt ?? head.Stamp.CreatedAt), Limit(head.Stamp.UpdatedBy));
                report.ImportedAsDeleted++;
            }

            if (head.IssueDate is null)
            {
                report.IssueDateFromCreated.Add(legacyId);
            }

            switch (format)
            {
                case LegacyTextFormat.Rtf:
                    report.ConvertedFromRtf.Add(legacyId);
                    break;
                case LegacyTextFormat.Html:
                    report.ConvertedFromHtml.Add(legacyId);
                    break;
                default:
                    break;
            }

            if (variant.LanguageId is { } languageId && languageId != PreferredLanguageId)
            {
                report.OtherLanguageUsed.Add(legacyId);
            }

            if (group.Any(other =>
                    !other.TextRowDeleted
                    && other.LanguageId != variant.LanguageId
                    && (!string.Equals(LegacyNoticeText.ToPlainText(other.Title), title, StringComparison.Ordinal)
                        || !string.Equals(LegacyNoticeText.ToPlainText(other.Text), text, StringComparison.Ordinal))))
            {
                report.FurtherLanguagesDropped.Add(legacyId);
            }

            report.Imported++;
            await notices.AddAsync(notice, cancellationToken);
        }

        if (report.OtherLanguageUsed.Count > 0)
        {
            report.Issues.Add(
                $"Ohne deutsche Fassung, andere Sprachfassung übernommen (Alt-Ids): {string.Join(", ", report.OtherLanguageUsed)}.");
        }

        if (report.FurtherLanguagesDropped.Count > 0)
        {
            report.Issues.Add(
                $"Weitere Sprachfassungen mit abweichendem Inhalt nicht übernommen (Alt-Ids): {string.Join(", ", report.FurtherLanguagesDropped)}.");
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    /// <summary>
    /// Wählt die Sprachfassung: nicht gelöschte Einträge mit Titel zuerst, darunter die deutsche,
    /// sonst die mit der kleinsten Sprach-Id.
    /// </summary>
    private static LegacyNoticeRow ChooseVariant(IEnumerable<LegacyNoticeRow> variants) =>
        variants
            .OrderBy(row => row.TextRowDeleted)
            .ThenBy(row => string.IsNullOrWhiteSpace(row.Title))
            .ThenBy(row => row.LanguageId != PreferredLanguageId)
            .ThenBy(row => row.LanguageId ?? int.MaxValue)
            .First();

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= AuditNameMaxLength ? value : value[..AuditNameMaxLength];
}
