using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Finance.Domain.Banks;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Modules.Finance.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblBank</c>, wie sie das Export-Script <c>exports/banks.tblBank.sql</c> liefert.</summary>
public sealed record LegacyBankRow(
    int Id,
    int? CompanyId,
    string? Name,
    string? AccountHolder,
    string? Address1,
    string? Address2,
    string? City,
    string? State,
    string? Zip,
    string? Phone,
    int? PostalAccountNumber,
    string? PostalAccountText,
    int? EsrCustomerId,
    int? RecordType,
    int? Format,
    int? CurrencyId,
    int? ClearingNumber,
    string? Swift,
    string? Bic,
    string? AccountNumber,
    string? Iban,
    string? QrIban,
    string? QrBankId,
    bool UseQrReference,
    bool IsDeleted,
    DateTime? CreatedAt,
    string CreatedBy,
    DateTime? UpdatedAt,
    string UpdatedBy)
{
    public static IReadOnlyList<LegacyBankRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("Erwartet wird eine Liste von Zeilen.");
        }

        return document.RootElement.EnumerateArray().Select(Parse).ToList();
    }

    // Kontoangaben gehören nicht in Protokolle: Die Textform nennt nur die alte Id.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Id = ").Append(Id);
        return true;
    }

    private static LegacyBankRow Parse(JsonElement row) =>
        new(
            ReadInt(row, "intBankID") ?? throw new FormatException("intBankID fehlt."),
            ReadInt(row, "intCompanyID"),
            ReadText(row, "strBankName"),
            ReadText(row, "strAccountHolder"),
            ReadText(row, "strAddress1"),
            ReadText(row, "strAddress2"),
            ReadText(row, "strCity"),
            ReadText(row, "strState"),
            ReadText(row, "strZip"),
            ReadText(row, "strPhone"),
            ReadInt(row, "intBankAccountNo"),
            ReadText(row, "strBankAccountNo"),
            ReadInt(row, "intBESRID"),
            ReadInt(row, "intRecordType"),
            ReadInt(row, "intFormat"),
            ReadInt(row, "intCurrencyID"),
            ReadInt(row, "intClearingNo"),
            ReadText(row, "strSwiftNo"),
            ReadText(row, "strBICNo"),
            ReadText(row, "strAcountNo"),
            ReadText(row, "strIBANNo"),
            ReadText(row, "strQRIBAN"),
            ReadText(row, "strQRBankID"),
            (ReadInt(row, "IsSCORorQRR") ?? 0) != 0,
            string.Equals(ReadText(row, "dbStatus")?.Trim(), "D", StringComparison.OrdinalIgnoreCase),
            ReadDateTime(row, "dtmCreatedDate"),
            ReadText(row, "strCreatedByName") ?? $"altsystem:{ReadInt(row, "intCreatedBy")}",
            ReadDateTime(row, "dtmUpdatedDate"),
            ReadText(row, "strUpdatedByName") ?? $"altsystem:{ReadInt(row, "intUpdatedBy")}");

    /// <summary>Text; eine Zahl wird als ihr Text gelesen (z. B. eine PLZ, die als Zahl exportiert wurde).</summary>
    private static string? ReadText(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }

    /// <summary>Ganze Zahl; sie darf als Zahl, als Text («3») oder als Wahrheitswert ankommen.</summary>
    private static int? ReadInt(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return null;
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                return checked((int)value.GetDecimal());
            case JsonValueKind.String:
                var text = value.GetString()!.Trim();
                if (text.Length == 0)
                {
                    return null;
                }

                return checked((int)decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture));
            case JsonValueKind.True:
                return 1;
            case JsonValueKind.False:
                return 0;
            default:
                return null;
        }
    }

    private static DateTime? ReadDateTime(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() is { Length: > 0 } text
            ? DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.None)
            : null;
}

/// <summary>
/// Übernimmt die Bankverbindungen aus <c>tblBank</c> (Datei <c>tblBank.json</c> im Export-Ordner).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Liest nur die exportierte JSON-Datei, nie eine Altdatenbank.</item>
/// <item>Wiederholbar: bereits übernommene Zeilen (erkannt an <c>intBankID</c>) werden übersprungen.</item>
/// <item>Gelöschte Zeilen (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen.</item>
/// <item>Die Währung wird über die alte Währungs-Id zugeordnet; die Währungen müssen vorher übernommen sein.</item>
/// <item>
/// Angaben, die die neuen Regeln verletzen (z. B. eine IBAN mit falscher Prüfziffer), werden
/// trotzdem übernommen und im Bericht gemeldet. Der Bericht nennt nur alte Ids und Feldnamen,
/// keine Kontonummern und keine Namen.
/// </item>
/// </list>
/// </remarks>
public static class BankImport
{
    /// <summary>Name des Befehls auf der Kommandozeile.</summary>
    public const string Command = "banks";

    /// <summary>Datei im Export-Ordner, erzeugt mit <c>exports/banks.tblBank.sql</c>.</summary>
    public const string FileName = "tblBank.json";

    private const string Table = "tblBank";
    private const int UserNameMaxLength = 100;

    // Das Altsystem speichert Ortszeit ohne Zeitzone.
    private static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("Europe/Zurich");

    /// <summary>Übernimmt alle Zeilen der Datei. Enthält sie mehrere Firmen, bricht der Lauf ab.</summary>
    /// <returns>0: fehlerfrei; 1: Abbruch, nichts gespeichert; 2: mindestens eine Zeile nicht übernommen.</returns>
    public static Task<int> RunAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken) =>
        RunForCompanyAsync(services, exportDirectory, tenantId, legacyCompanyId: null, dryRun, reportPath, cancellationToken);

    /// <summary>Wie <see cref="RunAsync"/>, übernimmt aber nur die Zeilen der genannten alten Firma (<c>intCompanyID</c>).</summary>
    public static async Task<int> RunForCompanyAsync(
        IServiceProvider services,
        string exportDirectory,
        Guid tenantId,
        int? legacyCompanyId,
        bool dryRun,
        string? reportPath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(exportDirectory);

        var path = Path.Combine(exportDirectory, FileName);
        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"Abbruch: {path} fehlt. Die Datei entsteht aus exports/banks.tblBank.sql.");
            return 1;
        }

        IReadOnlyList<LegacyBankRow> rows;
        try
        {
            rows = LegacyBankRow.ReadFile(path);
        }
        catch (Exception exception) when (exception is JsonException or FormatException or OverflowException or InvalidOperationException)
        {
            // Die Meldung des Lesers kann den gelesenen Wert enthalten; sie wird deshalb nicht ausgegeben.
            Console.Error.WriteLine($"Abbruch: {path} ist nicht lesbar ({exception.GetType().Name}). Erwartet wird eine Liste flacher Objekte mit den Spalten aus exports/banks.tblBank.sql.");
            return 1;
        }

        var companies = rows.Select(row => row.CompanyId ?? 0).Distinct().Order().ToList();
        if (legacyCompanyId is null && companies.Count > 1)
        {
            Console.Error.WriteLine(
                $"Abbruch: {FileName} enthält Banken mehrerer Firmen (intCompanyID {string.Join(", ", companies)}). " +
                "Bitte die Firma angeben, damit keine fremden Banken in diesen Mandanten gelangen.");
            return 1;
        }

        var otherCompanies = legacyCompanyId is null ? 0 : rows.Count(row => (row.CompanyId ?? 0) != legacyCompanyId);
        if (legacyCompanyId is not null)
        {
            rows = rows.Where(row => (row.CompanyId ?? 0) == legacyCompanyId).ToList();
        }

        var report = new ImportReport { Table = Table, DryRun = dryRun, SourceRows = rows.Count };
        if (otherCompanies > 0)
        {
            report.Issues.Add($"{otherCompanies} Zeilen anderer Firmen wurden nicht berücksichtigt (übernommen wird nur intCompanyID {legacyCompanyId}).");
        }

        var context = services.GetRequiredService<FinanceDbContext>();
        var banks = context.Set<Bank>();

        var alreadyImported = (await banks
                .IgnoreQueryFilters()
                .Where(bank => bank.TenantId == tenantId && bank.LegacyId != null)
                .Select(bank => bank.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // Alte Währungs-Id -> übernommene Währung (auch gelöschte, damit der Verweis nicht verloren geht).
        var currencies = (await context.Currencies
                .IgnoreQueryFilters()
                .Where(currency => currency.TenantId == tenantId && currency.LegacyId != null)
                .Select(currency => new { LegacyId = currency.LegacyId!.Value, currency.Id, currency.IsDeleted })
                .ToListAsync(cancellationToken))
            .ToDictionary(currency => currency.LegacyId);

        var withViolations = 0;
        var seen = new HashSet<int>();

        foreach (var row in rows.OrderBy(entry => entry.Id))
        {
            if (!seen.Add(row.Id))
            {
                report.Failed++;
                report.Issues.Add($"Bank {row.Id}: kommt in den Quelldaten mehrfach vor; nur die erste Zeile wurde berücksichtigt.");
                continue;
            }

            if (alreadyImported.Contains(row.Id))
            {
                report.Skipped++;
                continue;
            }

            var deletedNote = row.IsDeleted ? " (im Altsystem gelöscht)" : string.Empty;

            CurrencyDefinitionId? currencyId = null;
            if (row.CurrencyId is > 0)
            {
                if (currencies.TryGetValue(row.CurrencyId.Value, out var currency))
                {
                    currencyId = currency.Id;
                    if (currency.IsDeleted && !row.IsDeleted)
                    {
                        report.Issues.Add($"Bank {row.Id}: verweist auf die gelöschte Währung {row.CurrencyId}. Der Verweis wurde übernommen; in der Maske ist eine andere Währung zu wählen.");
                    }
                }
                else
                {
                    report.Issues.Add($"Bank {row.Id}{deletedNote}: Währung {row.CurrencyId} ist nicht übernommen (zuerst die Währungen übernehmen). Die Bank wurde ohne Währung übernommen.");
                }
            }

            var details = new BankDetails
            {
                Name = row.Name,
                AccountHolder = row.AccountHolder,
                Street = row.Address1,
                AddressLine2 = row.Address2,
                PostalCode = row.Zip,
                City = row.City,
                Canton = row.State,
                Phone = row.Phone,
                CurrencyId = currencyId,
                AccountNumber = row.AccountNumber,
                Iban = row.Iban,
                Bic = ChooseBic(row, deletedNote, report),
                ClearingNumber = row.ClearingNumber,
                QrIban = row.QrIban,
                ReferenceCustomerId = row.QrBankId,
                UseQrReference = row.UseQrReference,
                PostalAccountNumber = ChoosePostalAccount(row, deletedNote, report),
                EsrCustomerId = row.EsrCustomerId,
                EsrRecordType = row.RecordType,
                ReferenceGroupSize = row.Format,
            };

            Bank bank;
            try
            {
                bank = Bank.ImportLegacy(BankId.New(), details, row.Id);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Bank {row.Id}{deletedNote}: nicht übernommen. {exception.Message}");
                continue;
            }

            bank.SetTenant(tenantId);
            bank.SetCreated(ToOffset(row.CreatedAt), Limit(row.CreatedBy));
            if (row.UpdatedAt is not null)
            {
                bank.SetModified(ToOffset(row.UpdatedAt), Limit(row.UpdatedBy));
            }

            var violations = bank.FindRuleViolations();
            if (violations.Count > 0)
            {
                withViolations++;
                foreach (var violation in violations)
                {
                    report.Issues.Add(
                        $"Bank {row.Id}{deletedNote}: Feld {violation.Property} verletzt die Regel {violation.Rule}. " +
                        "Der Wert wurde unverändert übernommen und muss bei der nächsten Änderung in der Maske berichtigt werden.");
                }
            }

            if (row.IsDeleted)
            {
                bank.MarkDeleted(ToOffset(row.UpdatedAt ?? row.CreatedAt), Limit(row.UpdatedBy));
                report.ImportedAsDeleted++;
            }

            report.Imported++;
            await banks.AddAsync(bank, cancellationToken);
        }

        if (withViolations > 0)
        {
            report.Issues.Add($"{withViolations} übernommene Banken verletzen mindestens eine der neuen Regeln (Einzelheiten oben).");
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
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

        return report.Failed > 0 ? 2 : 0;
    }

    /// <summary>
    /// Das Altsystem führt «Swift-Nr.» und «BIC-Nr.» als zwei Felder für dieselbe Angabe.
    /// Übernommen wird der BIC, sonst die Swift-Nr.; weichen beide voneinander ab, steht das im Bericht.
    /// </summary>
    private static string? ChooseBic(LegacyBankRow row, string deletedNote, ImportReport report)
    {
        var bic = BankFormats.Compact(row.Bic);
        var swift = BankFormats.Compact(row.Swift);
        if (bic.Length > 0 && swift.Length > 0 && !string.Equals(bic, swift, StringComparison.Ordinal))
        {
            report.Issues.Add($"Bank {row.Id}{deletedNote}: strSwiftNo und strBICNo weichen voneinander ab. Übernommen wurde strBICNo; strSwiftNo ist zu prüfen.");
        }

        return bic.Length > 0 ? bic : swift;
    }

    /// <summary>
    /// Das Altsystem führt die Postkonto-Nummer doppelt: als Text («01-12345-6») und als Zahl der
    /// Codierzeile. Übernommen wird der Text, sonst die Zahl; weichen beide voneinander ab, steht das im Bericht.
    /// </summary>
    private static string? ChoosePostalAccount(LegacyBankRow row, string deletedNote, ImportReport report)
    {
        var text = (row.PostalAccountText ?? string.Empty).Trim();
        var number = row.PostalAccountNumber is > 0
            ? row.PostalAccountNumber.Value.ToString("D9", CultureInfo.InvariantCulture)
            : string.Empty;

        if (text.Length == 0)
        {
            return number;
        }

        if (number.Length > 0)
        {
            var fromText = BankFormats.TryNormalizePostalAccount(text, out var normalizedText) ? normalizedText : text;
            var fromNumber = BankFormats.TryNormalizePostalAccount(number, out var normalizedNumber) ? normalizedNumber : number;
            if (!string.Equals(fromText, fromNumber, StringComparison.Ordinal))
            {
                report.Issues.Add($"Bank {row.Id}{deletedNote}: strBankAccountNo und intBankAccountNo bezeichnen nicht dasselbe Postkonto. Übernommen wurde strBankAccountNo; intBankAccountNo ist zu prüfen.");
            }
        }

        return text;
    }

    private static DateTimeOffset ToOffset(DateTime? local)
    {
        var value = DateTime.SpecifyKind(local ?? new DateTime(2000, 1, 1), DateTimeKind.Unspecified);
        return new DateTimeOffset(value, SwissTime.GetUtcOffset(value)).ToUniversalTime();
    }

    private static string Limit(string value) =>
        value.Length <= UserNameMaxLength ? value : value[..UserNameMaxLength];
}
