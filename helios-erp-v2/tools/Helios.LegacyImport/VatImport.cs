using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Finance.Domain.Vat;
using Helios.Modules.Finance.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblVAT</c>, wie sie das Export-Script <c>exports/vat.tblVAT.sql</c> liefert.</summary>
public sealed record LegacyVatRow(
    int Id,
    int ParentId,
    string? Text,
    decimal Tax,
    string? VatKey,
    DateTime? DateFrom,
    DateTime? DateTo,
    int? CompanyId,
    bool IsDeleted,
    DateTime? CreatedAt,
    string CreatedBy,
    DateTime? UpdatedAt,
    string UpdatedBy)
{
    private static readonly string[] DateFormats =
    [
        "yyyy-MM-dd HH:mm:ss",
        "yyyy-MM-dd HH:mm:ss.FFFFFFF",
        "yyyy-MM-dd'T'HH:mm:ss",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF",
        "yyyy-MM-dd",
    ];

    public static IReadOnlyList<LegacyVatRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("Die Datei enthält keine Liste von Zeilen.");
        }

        return document.RootElement.EnumerateArray().Select(Parse).ToList();
    }

    private static LegacyVatRow Parse(JsonElement row)
    {
        var id = ReadInt(row, "intVATID") ?? throw new FormatException("intVATID fehlt.");
        try
        {
            return new LegacyVatRow(
                id,
                ReadInt(row, "intParentID") ?? -1,
                ReadText(row, "strText"),
                ReadDecimal(row, "decTax") ?? 0m,
                ReadText(row, "strVATKey"),
                ReadDateTime(row, "dtmDateFrom"),
                ReadDateTime(row, "dtmDateTo"),
                ReadInt(row, "intCompanyID"),
                string.Equals(ReadText(row, "dbStatus")?.Trim(), "D", StringComparison.OrdinalIgnoreCase),
                ReadDateTime(row, "dtmCreatedDate"),
                ReadText(row, "strCreatedByName") ?? $"altsystem:{ReadInt(row, "intCreatedBy")}",
                ReadDateTime(row, "dtmUpdatedDate"),
                ReadText(row, "strUpdatedByName") ?? $"altsystem:{ReadInt(row, "intUpdatedBy")}");
        }
        catch (FormatException exception)
        {
            throw new FormatException($"Zeile {id}: {exception.Message}", exception);
        }
    }

    private static string? ReadText(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // Zahlen können als Zahl oder als Text ankommen.
    private static int? ReadInt(JsonElement row, string name)
    {
        var number = ReadDecimal(row, name);
        return number is null ? null : decimal.ToInt32(number.Value);
    }

    private static decimal? ReadDecimal(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.GetDecimal(),
            JsonValueKind.String when string.IsNullOrWhiteSpace(value.GetString()) => null,
            JsonValueKind.String => decimal.Parse(value.GetString()!, NumberStyles.Number, CultureInfo.InvariantCulture),
            JsonValueKind.True => 1m,
            JsonValueKind.False => 0m,
            _ => null,
        };
    }

    private static DateTime? ReadDateTime(JsonElement row, string name) =>
        ReadText(row, name) is { Length: > 0 } text
            ? DateTime.ParseExact(text.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None)
            : null;
}

/// <summary>
/// Befehl <c>vat</c>: übernimmt MwSt.-Codes und ihre Sätze aus <c>tblVAT</c>.
/// Zeilen mit <c>intParentID = -1</c> werden Codes, die übrigen Sätze ihres Codes.
/// Gelöschte Zeilen des Altsystems (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen,
/// damit die Historie der Sätze erhalten bleibt. Wiederholbar: Codes, deren alte Id schon
/// vorhanden ist, werden samt ihren Sätzen übersprungen. Gelesen wird nur die exportierte
/// Datei <c>tblVAT.json</c>, nie eine Altdatenbank.
/// </summary>
public static class VatImport
{
    public const string Command = "vat";

    /// <summary>Name der exportierten Datei im Export-Ordner.</summary>
    public const string FileName = "tblVAT.json";

    private const int UserNameMaxLength = 100;

    /// <summary>Ersatz für fehlende Daten; das Altsystem rechnet in dem Fall mit demselben Tag (<c>ISNULL(…, '')</c>).</summary>
    private static readonly DateOnly MissingDate = new(1900, 1, 1);

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>Führt den Befehl aus und liefert den Rückgabewert des Programms (0 = in Ordnung, 1 = Abbruch, 2 = Zeilen fehlgeschlagen).</summary>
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

        var file = Path.Combine(exportDirectory, FileName);
        if (!File.Exists(file))
        {
            Console.Error.WriteLine($"Abbruch: Die Datei {Path.GetFullPath(file)} fehlt.");
            return 1;
        }

        IReadOnlyList<LegacyVatRow> rows;
        try
        {
            rows = LegacyVatRow.ReadFile(file);
        }
        catch (Exception exception) when (exception is JsonException or FormatException or OverflowException or InvalidOperationException)
        {
            Console.Error.WriteLine($"Abbruch: Die Datei {Path.GetFullPath(file)} ist nicht lesbar: {exception.Message}");
            return 1;
        }

        // tblVAT ist je Firma geführt. Der Befehl kennt nur die Zielfirma; mehrere Firmen in
        // einer Datei liessen sich nicht zuordnen.
        var companies = rows.Select(row => row.CompanyId ?? 0).Distinct().Order().ToList();
        if (companies.Count > 1)
        {
            Console.Error.WriteLine(
                $"Abbruch: {FileName} enthält Zeilen mehrerer Firmen (intCompanyID {string.Join(", ", companies)}). " +
                "Bitte je Firma getrennt exportieren.");
            return 1;
        }

        var context = services.GetRequiredService<FinanceDbContext>();
        var report = await ImportAsync(context, rows, tenantId, dryRun, cancellationToken);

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

    /// <summary>Übernimmt die Zeilen in den Kontext. Der Bericht nennt Zeilen nur mit ihrer alten Id.</summary>
    public static async Task<ImportReport> ImportAsync(
        FinanceDbContext context,
        IReadOnlyList<LegacyVatRow> rows,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);

        var report = new ImportReport { Table = "tblVAT", DryRun = dryRun, SourceRows = rows.Count };
        var codes = context.Set<VatCode>();

        var alreadyImported = (await codes
                .IgnoreQueryFilters()
                .Where(code => code.TenantId == tenantId && code.LegacyId != null)
                .Select(code => code.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var parents = rows.Where(row => row.ParentId == -1).OrderBy(row => row.Id).ToList();
        var parentIds = parents.Select(row => row.Id).ToHashSet();
        var children = rows.Where(row => row.ParentId != -1).ToLookup(row => row.ParentId);

        foreach (var orphan in rows.Where(row => row.ParentId != -1 && !parentIds.Contains(row.ParentId)))
        {
            report.Failed++;
            report.Issues.Add($"Satz {orphan.Id}: Code {orphan.ParentId} fehlt in den Quelldaten; nicht übernommen.");
        }

        foreach (var parent in parents)
        {
            var periods = children[parent.Id].ToList();

            if (alreadyImported.Contains(parent.Id))
            {
                report.Skipped += 1 + periods.Count;
                continue;
            }

            VatCode code;
            try
            {
                code = VatCode.Create(VatCodeId.New(), parent.Text, parent.VatKey, parent.Id);
            }
            catch (DomainException exception)
            {
                report.Failed += 1 + periods.Count;
                report.Issues.Add($"Code {parent.Id} und seine {periods.Count} Sätze: {exception.Message}");
                continue;
            }

            if (parent.Tax != 0m)
            {
                // Satz und Gültigkeit auf dem Code selbst liest im Altsystem kein Beleg; massgebend sind die Sätze darunter.
                report.Issues.Add(
                    $"Code {parent.Id}: Der Satz {parent.Tax.ToString(CultureInfo.InvariantCulture)} steht im Altsystem auf dem Code selbst und wird nicht übernommen.");
            }

            code.SetTenant(tenantId);
            code.SetCreated(ToOffset(parent.CreatedAt), Limit(parent.CreatedBy));
            if (parent.UpdatedAt is not null)
            {
                code.SetModified(ToOffset(parent.UpdatedAt), Limit(parent.UpdatedBy));
            }

            // Zuerst die gelöschten Sätze: sie dürfen sich mit beliebigen anderen überschneiden.
            foreach (var period in periods.OrderByDescending(row => row.IsDeleted).ThenBy(row => row.Id))
            {
                if (period.DateFrom is null || period.DateTo is null)
                {
                    report.Issues.Add($"Satz {period.Id}: Datum von/bis fehlt; als {MissingDate:dd.MM.yyyy} übernommen.");
                }

                try
                {
                    var rate = code.AddRate(
                        VatRateId.New(),
                        period.Text,
                        period.VatKey,
                        period.Tax,
                        ToDate(period.DateFrom),
                        ToDate(period.DateTo),
                        period.Id);
                    rate.SetCreated(ToOffset(period.CreatedAt), Limit(period.CreatedBy));
                    if (period.UpdatedAt is not null)
                    {
                        rate.SetModified(ToOffset(period.UpdatedAt), Limit(period.UpdatedBy));
                    }

                    if (period.IsDeleted)
                    {
                        code.RemoveRate(rate.Id, ToOffset(period.UpdatedAt ?? period.CreatedAt), Limit(period.UpdatedBy));
                        report.ImportedAsDeleted++;
                    }

                    report.Imported++;
                }
                catch (DomainException exception)
                {
                    report.Failed++;
                    report.Issues.Add($"Satz {period.Id} des Codes {parent.Id}: {exception.Message}");
                }
            }

            if (parent.IsDeleted)
            {
                code.MarkDeleted(ToOffset(parent.UpdatedAt ?? parent.CreatedAt), Limit(parent.UpdatedBy));
                report.ImportedAsDeleted++;
            }

            report.Imported++;
            await codes.AddAsync(code, cancellationToken);
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    /// <summary>Die Gültigkeit zählt in ganzen Tagen; eine Uhrzeit im Altsystem wird abgeschnitten.</summary>
    private static DateOnly ToDate(DateTime? value) =>
        value is null ? MissingDate : DateOnly.FromDateTime(value.Value);

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
