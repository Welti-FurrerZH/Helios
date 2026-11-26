using System.Globalization;
using System.Text.Json;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Modules.Finance.Infrastructure.Persistence;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;
using Microsoft.EntityFrameworkCore;

namespace Helios.LegacyImport;

/// <summary>Benutzer, unter dem die Datenübernahme läuft.</summary>
public sealed class ImportUser(Guid tenantId) : ICurrentUser
{
    public const string Name = "datenuebernahme";

    public UserId? Id => null;

    public string? UserName => Name;

    public TenantId? TenantId { get; } = Shared.Domain.Primitives.TenantId.From(tenantId);

    public bool IsAuthenticated => true;

    public IReadOnlyCollection<string> Permissions => [];

    public bool HasPermission(string permission) => true;
}

/// <summary>Ergebnis eines Übernahmelaufs.</summary>
public sealed class ImportReport
{
    public string Table { get; init; } = string.Empty;

    public bool DryRun { get; init; }

    public int SourceRows { get; set; }

    public int Imported { get; set; }

    public int ImportedAsDeleted { get; set; }

    public int Skipped { get; set; }

    public int Failed { get; set; }

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"{Table}: {SourceRows} Quellzeilen, {Imported} übernommen (davon {ImportedAsDeleted} als gelöscht), " +
        $"{Skipped} übersprungen (bereits vorhanden), {Failed} fehlgeschlagen{(DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty)}";
}

/// <summary>Eine Zeile aus <c>tblCurrency</c>, wie sie das Export-Script liefert.</summary>
public sealed record LegacyCurrencyRow(
    int Id,
    int ParentId,
    string? Text,
    string? IsoCode,
    string? Symbol,
    bool IsBaseCurrency,
    decimal Rate,
    DateOnly ValidFrom,
    DateOnly ValidTo,
    bool IsDeleted,
    DateTime? CreatedAt,
    string CreatedBy,
    DateTime? UpdatedAt,
    string UpdatedBy)
{
    public static IReadOnlyList<LegacyCurrencyRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.EnumerateArray().Select(Parse).ToList();
    }

    private static LegacyCurrencyRow Parse(JsonElement row)
    {
        var created = ReadDateTime(row, "dtmCreatedDate");
        var updated = ReadDateTime(row, "dtmUpdatedDate");
        return new LegacyCurrencyRow(
            ReadInt(row, "intCurrencyID") ?? throw new FormatException("intCurrencyID fehlt."),
            ReadInt(row, "intParentID") ?? -1,
            ReadText(row, "strText"),
            ReadText(row, "strISOCode"),
            ReadText(row, "strCurrencySymbol"),
            (ReadInt(row, "IsBaseCurrency") ?? 0) != 0,
            ReadDecimal(row, "decRate") ?? 0m,
            DateOnly.FromDateTime(ReadDateTime(row, "dtmDateFrom") ?? DateTime.MinValue),
            DateOnly.FromDateTime(ReadDateTime(row, "dtmDateTo") ?? DateTime.MinValue),
            string.Equals(ReadText(row, "dbStatus"), "D", StringComparison.OrdinalIgnoreCase),
            created,
            ReadText(row, "strCreatedByName") ?? $"altsystem:{ReadInt(row, "intCreatedBy")}",
            updated,
            ReadText(row, "strUpdatedByName") ?? $"altsystem:{ReadInt(row, "intUpdatedBy")}");
    }

    private static string? ReadText(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? ReadInt(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : null;

    private static decimal? ReadDecimal(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.GetDecimal(),
            JsonValueKind.String => decimal.Parse(value.GetString()!, CultureInfo.InvariantCulture),
            _ => null,
        };
    }

    private static DateTime? ReadDateTime(JsonElement row, string name) =>
        ReadText(row, name) is { Length: > 0 } text
            ? DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.None)
            : null;
}

/// <summary>
/// Übernimmt Währungen und Kursperioden aus <c>tblCurrency</c>.
/// Zeilen mit <c>intParentID = -1</c> werden Währungen, die übrigen Kursperioden ihrer Währung.
/// Gelöschte Zeilen des Altsystems (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen,
/// damit die Kurshistorie erhalten bleibt.
/// </summary>
public sealed class CurrencyImporter(FinanceDbContext context)
{
    private const int UserNameMaxLength = 100;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    public async Task<ImportReport> RunAsync(
        IReadOnlyList<LegacyCurrencyRow> rows,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        var report = new ImportReport { Table = "tblCurrency", DryRun = dryRun, SourceRows = rows.Count };

        var alreadyImported = (await context.Currencies
                .IgnoreQueryFilters()
                .Where(currency => currency.TenantId == tenantId && currency.LegacyId != null)
                .Select(currency => currency.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        var parents = rows.Where(row => row.ParentId == -1).OrderBy(row => row.Id).ToList();
        var parentIds = parents.Select(row => row.Id).ToHashSet();
        var children = rows.Where(row => row.ParentId != -1).ToLookup(row => row.ParentId);

        foreach (var orphan in rows.Where(row => row.ParentId != -1 && !parentIds.Contains(row.ParentId)))
        {
            report.Failed++;
            report.Issues.Add($"Kursperiode {orphan.Id}: Währung {orphan.ParentId} fehlt in den Quelldaten; nicht übernommen.");
        }

        foreach (var parent in parents)
        {
            var periods = children[parent.Id].ToList();

            if (alreadyImported.Contains(parent.Id))
            {
                report.Skipped += 1 + periods.Count;
                continue;
            }

            CurrencyDefinition currency;
            try
            {
                currency = CurrencyDefinition.Create(
                    CurrencyDefinitionId.New(),
                    parent.Text,
                    parent.IsoCode,
                    parent.Symbol,
                    parent.IsBaseCurrency,
                    parent.Rate,
                    parent.ValidFrom,
                    parent.ValidTo,
                    parent.Id);
            }
            catch (DomainException exception)
            {
                report.Failed += 1 + periods.Count;
                report.Issues.Add($"Währung {parent.Id} ('{parent.Text}') und ihre {periods.Count} Kursperioden: {exception.Message}");
                continue;
            }

            currency.SetTenant(tenantId);
            currency.SetCreated(ToOffset(parent.CreatedAt), Limit(parent.CreatedBy));
            if (parent.UpdatedAt is not null)
            {
                currency.SetModified(ToOffset(parent.UpdatedAt), Limit(parent.UpdatedBy));
            }

            // Zuerst die gelöschten Perioden: sie dürfen sich mit beliebigen anderen überschneiden.
            foreach (var period in periods.OrderByDescending(row => row.IsDeleted).ThenBy(row => row.Id))
            {
                if (!string.IsNullOrWhiteSpace(period.IsoCode) || !string.IsNullOrWhiteSpace(period.Symbol))
                {
                    report.Issues.Add(
                        $"Kursperiode {period.Id}: ISO-Code/Symbol ('{period.IsoCode}', '{period.Symbol}') stehen im Altsystem auf der Periode und werden nicht übernommen.");
                }

                try
                {
                    var rate = currency.AddRate(
                        ExchangeRateId.New(), period.Text, period.Rate, period.ValidFrom, period.ValidTo, period.Id);
                    rate.SetCreated(ToOffset(period.CreatedAt), Limit(period.CreatedBy));
                    if (period.UpdatedAt is not null)
                    {
                        rate.SetModified(ToOffset(period.UpdatedAt), Limit(period.UpdatedBy));
                    }

                    if (period.IsDeleted)
                    {
                        currency.RemoveRate(rate.Id, ToOffset(period.UpdatedAt ?? period.CreatedAt), Limit(period.UpdatedBy));
                        report.ImportedAsDeleted++;
                    }

                    report.Imported++;
                }
                catch (DomainException exception)
                {
                    report.Failed++;
                    report.Issues.Add($"Kursperiode {period.Id} der Währung {parent.Id}: {exception.Message}");
                }
            }

            if (parent.IsDeleted)
            {
                currency.MarkDeleted(ToOffset(parent.UpdatedAt ?? parent.CreatedAt), Limit(parent.UpdatedBy));
                report.ImportedAsDeleted++;
            }

            report.Imported++;
            await context.Currencies.AddAsync(currency, cancellationToken);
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
