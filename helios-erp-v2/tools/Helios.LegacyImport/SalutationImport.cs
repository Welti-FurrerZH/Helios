using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Address.Domain.Salutations;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Ergebnis der Übernahme der Anreden. Der Bericht nennt nur Schlüssel des Altsystems, keine Texte.</summary>
public sealed class SalutationImportReport
{
    public string Table { get; init; } = string.Empty;

    public bool DryRun { get; init; }

    /// <summary>Firma des Altsystems (<c>intCompanyID</c>), deren Anreden übernommen werden.</summary>
    public int LegacyCompanyId { get; init; }

    public int SourceRows { get; set; }

    public int Imported { get; set; }

    public int ImportedAsDeleted { get; set; }

    /// <summary>Bereits bei einem früheren Lauf übernommen.</summary>
    public int Skipped { get; set; }

    /// <summary>Zeilen anderer Firmen des Altsystems; sie werden nicht übernommen.</summary>
    public int SkippedOtherCompany { get; set; }

    public int Failed { get; set; }

    /// <summary>Zeilen mit einem Schlüssel für Text 3 («Titel»), der nicht übernommen wird.</summary>
    public int Text3KeysIgnored { get; set; }

    /// <summary>Alte Ids der in diesem Lauf übernommenen Anreden.</summary>
    public List<int> ImportedLegacyIds { get; } = [];

    /// <summary>Alte Ids, die als unpersönliche Anrede übernommen wurden.</summary>
    public List<int> ImpersonalLegacyIds { get; } = [];

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"{Table}: {SourceRows} Quellzeilen, {Imported} übernommen (davon {ImportedAsDeleted} als gelöscht), " +
        $"{Skipped} übersprungen (bereits vorhanden), {SkippedOtherCompany} übersprungen (andere Firma), " +
        $"{Failed} fehlgeschlagen{(DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty)}";
}

/// <summary>Zeile aus <c>tblAddrSalutation.json</c> (Export: <c>exports/salutations.tblAddrSalutation.sql</c>).</summary>
public sealed record LegacySalutationRow(
    int Id,
    int? CompanyId,
    int? Text3Key,
    IReadOnlyDictionary<string, string> Names,
    IReadOnlyDictionary<string, string> LetterForms,
    int NameTextRows,
    int LetterFormTextRows,
    bool IsDeleted,
    DateTime? CreatedAt,
    string CreatedBy,
    DateTime? UpdatedAt,
    string UpdatedBy)
{
    private static readonly string[] Languages = ["de", "fr", "it", "en"];

    public static IReadOnlyList<LegacySalutationRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.EnumerateArray().Select(Parse).ToList();
    }

    private static LegacySalutationRow Parse(JsonElement row) =>
        new(
            ReadInt(row, "intSalutationID") ?? throw new FormatException("intSalutationID fehlt."),
            ReadInt(row, "intCompanyID"),
            ReadInt(row, "intText3_tx_key"),
            ReadTexts(row, "strSalutation_"),
            ReadTexts(row, "strLetterSalutation_"),
            ReadInt(row, "intSalutationTextRows") ?? 0,
            ReadInt(row, "intLetterSalutationTextRows") ?? 0,
            string.Equals(ReadText(row, "dbStatus")?.Trim(), "D", StringComparison.OrdinalIgnoreCase),
            ReadDateTime(row, "dtmCreatedDate"),
            ReadText(row, "strCreatedByName") ?? $"altsystem:{ReadInt(row, "intCreatedBy")}",
            ReadDateTime(row, "dtmUpdatedDate"),
            ReadText(row, "strUpdatedByName") ?? $"altsystem:{ReadInt(row, "intUpdatedBy")}");

    private static Dictionary<string, string> ReadTexts(JsonElement row, string prefix) =>
        Languages.ToDictionary(language => language, language => ReadText(row, prefix + language) ?? string.Empty, StringComparer.Ordinal);

    private static string? ReadText(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Zahlen kommen je nach Export als Zahl oder als Text.</summary>
    private static int? ReadInt(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => (int)value.GetDecimal(),
            JsonValueKind.String when int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null,
        };
    }

    private static DateTime? ReadDateTime(JsonElement row, string name) =>
        ReadText(row, name) is { Length: > 0 } text
            ? DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.None)
            : null;
}

/// <summary>
/// Übernimmt die Anreden aus der exportierten <c>tblAddrSalutation.json</c> (samt gelöschter Zeilen
/// und der Texte je Sprache). Liest keine Altdatenbank. Wiederholbar: Bereits übernommene Zeilen
/// werden an der alten Id erkannt und übersprungen.
/// </summary>
public static class SalutationImport
{
    public const string Command = "salutations";

    /// <summary>Datei im Export-Ordner, die verarbeitet wird.</summary>
    public const string SourceFile = "tblAddrSalutation.json";

    /// <summary>Firma des Altsystems, wenn nichts anderes angegeben ist (wie beim Befehl <c>identity</c>).</summary>
    public const int DefaultLegacyCompanyId = 1;

    /// <summary>
    /// Die Prozeduren des Altsystems behandeln diese Id als unpersönliche Anrede: Briefanrede ohne
    /// Namen, keine Anrede im Adressblock (z. B. <c>usp_COMM_GetAddressFormated_WithContact</c>,
    /// <c>usp_ORDE_WORD_InitOrder</c>). Im Nachbau ist das ein Kennzeichen der Anrede.
    /// </summary>
    public const int ImpersonalLegacyId = 6;

    private const string Table = "tblAddrSalutation";
    private const int UserNameMaxLength = 100;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>Führt die Übernahme für die Firma <see cref="DefaultLegacyCompanyId"/> aus und liefert den Exit-Code.</summary>
    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken) =>
        RunAsync(services, exportDirectory, tenantId, DefaultLegacyCompanyId, dryRun, reportPath, cancellationToken);

    /// <summary>
    /// Führt die Übernahme aus. Exit-Code: 0 = in Ordnung, 1 = Abbruch vor dem Speichern
    /// (Datei fehlt oder ist unlesbar), 2 = mindestens eine Zeile ist fehlgeschlagen.
    /// </summary>
    /// <param name="legacyCompanyId">Firma des Altsystems (<c>intCompanyID</c>), deren Anreden zum Mandanten gehören.</param>
    public static async Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        int legacyCompanyId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);

        var sourcePath = Path.Combine(Path.GetFullPath(exportDirectory), SourceFile);
        if (!File.Exists(sourcePath))
        {
            await Console.Error.WriteLineAsync($"Abbruch: {sourcePath} fehlt.");
            return 1;
        }

        IReadOnlyList<LegacySalutationRow> rows;
        try
        {
            rows = LegacySalutationRow.ReadFile(sourcePath);
        }
        catch (Exception exception) when (exception is JsonException or FormatException or InvalidOperationException)
        {
            await Console.Error.WriteLineAsync($"Abbruch: {sourcePath} ist nicht lesbar ({exception.Message}).");
            return 1;
        }

        var context = services.GetRequiredService<AddressDbContext>();
        var report = await ImportAsync(context, rows, tenantId, legacyCompanyId, dryRun, cancellationToken);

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

        return report.Failed > 0 ? 2 : 0;
    }

    /// <summary>Übernimmt die Zeilen in den Kontext und speichert, ausser im Probelauf.</summary>
    public static async Task<SalutationImportReport> ImportAsync(
        AddressDbContext context,
        IReadOnlyList<LegacySalutationRow> rows,
        Guid tenantId,
        int legacyCompanyId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);

        var report = new SalutationImportReport
        {
            Table = Table,
            DryRun = dryRun,
            LegacyCompanyId = legacyCompanyId,
            SourceRows = rows.Count,
        };

        var salutations = context.Set<Salutation>();
        var alreadyImported = (await salutations
                .IgnoreQueryFilters()
                .Where(salutation => salutation.TenantId == tenantId && salutation.LegacyId != null)
                .Select(salutation => salutation.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var seen = new HashSet<int>();
        foreach (var row in rows.OrderBy(row => row.Id))
        {
            if (!seen.Add(row.Id))
            {
                report.Failed++;
                report.Issues.Add($"Anrede {row.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde verarbeitet.");
                continue;
            }

            if (row.CompanyId != legacyCompanyId)
            {
                report.SkippedOtherCompany++;
                report.Issues.Add(
                    $"Anrede {row.Id}: gehört im Altsystem zur Firma {row.CompanyId?.ToString(CultureInfo.InvariantCulture) ?? "(leer)"}, " +
                    $"übernommen wird die Firma {legacyCompanyId}; nicht übernommen.");
                continue;
            }

            if (alreadyImported.Contains(row.Id))
            {
                report.Skipped++;
                continue;
            }

            if (row.Text3Key is > 0)
            {
                // «Titel» (intText3_tx_key) liest im Altsystem weder eine Maske noch ein Dokument.
                report.Text3KeysIgnored++;
            }

            if (row.NameTextRows > LanguageCode.All.Count || row.LetterFormTextRows > LanguageCode.All.Count)
            {
                report.Issues.Add(
                    $"Anrede {row.Id}: im Altsystem gibt es mehr Textzeilen als Sprachen " +
                    $"(Anrede {row.NameTextRows}, Brief {row.LetterFormTextRows}); die Texte bitte prüfen.");
            }

            if (string.IsNullOrWhiteSpace(row.Names["de"]))
            {
                report.Issues.Add($"Anrede {row.Id}: hat keinen deutschen Text; unverändert übernommen, in der Maske bitte ergänzen.");
            }

            var isImpersonal = row.Id == ImpersonalLegacyId;

            Salutation salutation;
            try
            {
                salutation = Salutation.Create(
                    SalutationId.New(),
                    row.Names["de"],
                    row.LetterForms["de"],
                    isImpersonal,
                    Salutation.TranslationLanguages
                        .Select(language => new SalutationText(language, row.Names[language.Value], row.LetterForms[language.Value]))
                        .Where(text => !string.IsNullOrWhiteSpace(text.Name) || !string.IsNullOrWhiteSpace(text.LetterForm)),
                    row.Id);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Anrede {row.Id}: {exception.Message}");
                continue;
            }

            salutation.SetTenant(tenantId);
            salutation.SetCreated(ToOffset(row.CreatedAt), Limit(row.CreatedBy));
            if (row.UpdatedAt is not null)
            {
                salutation.SetModified(ToOffset(row.UpdatedAt), Limit(row.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                salutation.MarkDeleted(ToOffset(row.UpdatedAt ?? row.CreatedAt), Limit(row.UpdatedBy));
                report.ImportedAsDeleted++;
            }

            if (isImpersonal)
            {
                report.ImpersonalLegacyIds.Add(row.Id);
            }

            report.Imported++;
            report.ImportedLegacyIds.Add(row.Id);
            await salutations.AddAsync(salutation, cancellationToken);
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
