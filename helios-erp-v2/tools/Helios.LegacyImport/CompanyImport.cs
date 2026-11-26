using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Finance.Infrastructure.Persistence;
using Helios.Modules.Item.Domain.Prices;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.SystemAdmin.Domain.Companies;
using Helios.Modules.SystemAdmin.Domain.Notices;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Eine Zeile aus dem Export <c>exports/companies.tblCompany.sql</c>. Das Logo gehört bewusst
/// nicht dazu; der Export nennt nur, ob eines vorhanden ist.
/// </summary>
public sealed record LegacyCompanyProfileRow(
    int Id,
    bool IsDeleted,
    string? Business,
    int? CurrencyId,
    int? LanguageId,
    int? PriceId,
    string? DocumentPath,
    string? TemplatePath,
    string? SavePath,
    string? RedPaperPrinter,
    string? BluePaperPrinter,
    string? InvoicePrinter,
    string? Folder,
    bool IsWorkFlow,
    int? PostAccountNo,
    string? PostAccountDisplay,
    int? RecordType,
    string? VatNo,
    string? AdvertisementText,
    DateTime? PeriodClosingDate,
    int? CompNumber,
    int? WarehousePeriodOfInvoicing,
    int? RmmPeriodOfInvoicing,
    int? WBinId,
    bool HasLogo)
{
    /// <summary>Spalten, die der Export enthalten muss. Fehlt eine, stammt die Datei aus einem älteren Export.</summary>
    public static readonly IReadOnlyList<string> Columns =
    [
        "intCompanyID", "strBusiness", "intCurrencyID", "intLanguageID", "intPriceID", "strQuotationDocumentPath",
        "strQuotationTemplatePath", "strQuotationSavePath", "strRedPaperPrinter", "strBluePaperPrinter", "strInvoicePrinter",
        "strFolder", "IsWorkFlow", "intPostAccountNo", "strPostAccountNo", "intRecordType", "strVATNo", "strAdvertisementText",
        "dtmPeriodClosingDate", "dbStatus",
    ];

    public static LegacyCompanyProfileRow Parse(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intCompanyID"),
        LegacyJson.ReadIsDeleted(row),
        LegacyJson.ReadText(row, "strBusiness"),
        LegacyJson.ReadInt(row, "intCurrencyID"),
        LegacyJson.ReadInt(row, "intLanguageID"),
        LegacyJson.ReadInt(row, "intPriceID"),
        LegacyJson.ReadText(row, "strQuotationDocumentPath"),
        LegacyJson.ReadText(row, "strQuotationTemplatePath"),
        LegacyJson.ReadText(row, "strQuotationSavePath"),
        LegacyJson.ReadText(row, "strRedPaperPrinter"),
        LegacyJson.ReadText(row, "strBluePaperPrinter"),
        LegacyJson.ReadText(row, "strInvoicePrinter"),
        LegacyJson.ReadText(row, "strFolder"),
        LegacyJson.ReadFlag(row, "IsWorkFlow"),
        LegacyJson.ReadInt(row, "intPostAccountNo"),
        LegacyJson.ReadText(row, "strPostAccountNo"),
        LegacyJson.ReadInt(row, "intRecordType"),
        LegacyJson.ReadText(row, "strVATNo"),
        LegacyJson.ReadText(row, "strAdvertisementText"),
        LegacyJson.ReadDateTime(row, "dtmPeriodClosingDate"),
        LegacyJson.ReadInt(row, "intCompNumber"),
        LegacyJson.ReadInt(row, "intWarehousePeriodOfInvoicing"),
        LegacyJson.ReadInt(row, "intRMMPeriodOfInvoicing"),
        LegacyJson.ReadInt(row, "intWBinID"),
        LegacyJson.ReadFlag(row, "HasLogo"));
}

/// <summary>Eine Zeile aus dem Export <c>exports/companies.tblCompanyDetail.sql</c>: eine Adresse der Firma.</summary>
public sealed record LegacyCompanyDetailRow(
    int Id,
    int CompanyId,
    int? Type,
    bool IsDeleted,
    string? ContactPerson,
    string? Address1,
    string? Address2,
    string? Zip,
    string? City,
    string? State,
    int? CountryId,
    string? Phone1,
    string? Phone2,
    string? Mobile,
    string? Fax,
    string? Email,
    string? Url)
{
    public static LegacyCompanyDetailRow Parse(JsonElement row) => new(
        LegacyJson.ReadRequiredInt(row, "intCompanyDID"),
        LegacyJson.ReadRequiredInt(row, "intCompanyID"),
        LegacyJson.ReadInt(row, "intType"),
        LegacyJson.ReadIsDeleted(row),
        LegacyJson.ReadText(row, "strContactPerson"),
        LegacyJson.ReadText(row, "strAddress1"),
        LegacyJson.ReadText(row, "strAddress2"),
        LegacyJson.ReadText(row, "strZip"),
        LegacyJson.ReadText(row, "strCity"),
        LegacyJson.ReadText(row, "strState"),
        LegacyJson.ReadInt(row, "intCountryID"),
        LegacyJson.ReadText(row, "strPhone1"),
        LegacyJson.ReadText(row, "strPhone2"),
        LegacyJson.ReadText(row, "strMobile"),
        LegacyJson.ReadText(row, "strFax"),
        LegacyJson.ReadText(row, "strEmail"),
        LegacyJson.ReadText(row, "strURL"));
}

/// <summary>
/// Ergebnis der Übernahme der Firma. Enthält nur Schlüssel des Altsystems und Feldnamen, keine Inhalte.
/// </summary>
public sealed class CompanyImportReport
{
    public string Table { get; init; } = "tblCompany";

    public bool DryRun { get; init; }

    public Guid TenantId { get; init; }

    /// <summary>Schlüssel der Firma im Altsystem, zu der der Mandant gehört.</summary>
    public int LegacyCompanyId { get; set; }

    /// <summary>Adresszeile (<c>intCompanyDID</c>), aus der Adresse und Kontakt stammen; <c>null</c>, wenn es keine gibt.</summary>
    public int? LegacyDetailId { get; set; }

    /// <summary>Felder der Firma, die aus dem Altsystem gefüllt wurden.</summary>
    public List<string> Filled { get; } = [];

    /// <summary>Felder, die bereits einen Wert hatten und deshalb unverändert blieben.</summary>
    public List<string> AlreadySet { get; } = [];

    /// <summary>Felder, deren Wert im Altsystem eine Regel verletzt und nicht übernommen wurde.</summary>
    public List<string> Rejected { get; } = [];

    /// <summary>Spalten des Altsystems mit einem Wert, die das neue System nicht führt.</summary>
    public List<string> NotCarriedOver { get; } = [];

    /// <summary>Weitere Adresszeilen der Firma (<c>intCompanyDID</c>), die nicht übernommen wurden.</summary>
    public List<int> OtherDetailRows { get; } = [];

    /// <summary>Preisliste der Firma im Altsystem (<c>intPriceID</c>); <c>null</c>, wenn die Firma keine führt.</summary>
    public int? LegacyPriceListId { get; set; }

    /// <summary>
    /// Was mit dem Verweis auf die Preisliste geschah: <see cref="CompanyImport.PriceListNone"/>,
    /// <see cref="CompanyImport.PriceListLinked"/>, <see cref="CompanyImport.PriceListAlreadySet"/>,
    /// <see cref="CompanyImport.PriceListNotFound"/> oder <see cref="CompanyImport.PriceListNotAfterChange"/>.
    /// </summary>
    public string PriceList { get; set; } = CompanyImport.PriceListNone;

    public List<string> Issues { get; } = [];

    public string Summary() =>
        $"{Table}: Firma {LegacyCompanyId} des Altsystems, {Filled.Count} Felder gefüllt, {AlreadySet.Count} bereits vorhanden, " +
        $"{Rejected.Count} abgelehnt, {NotCarriedOver.Count} Spalten ohne Entsprechung, " +
        $"{OtherDetailRows.Count} weitere Adresszeilen ausgelassen, Preisliste: {PriceList}" +
        (DryRun ? " [Probelauf, nichts gespeichert]" : string.Empty);
}

/// <summary>Gemeinsame Zuordnung der Preislisten für die Übernahmen von Firma, Bereich und Kunde: alter Schlüssel → neue Id.</summary>
public static class LegacyPriceLists
{
    /// <summary>
    /// Preislisten des Mandanten, die aus dem Altsystem stammen (Befehl <c>item-prices</c>): alter
    /// Schlüssel (<c>tblItemPrice.intPriceID</c>) → neue Id. Gelöschte Preislisten gehören nicht
    /// dazu: Auf sie wird nicht verwiesen, der alte Schlüssel bleibt am Datensatz stehen.
    /// </summary>
    public static async Task<IReadOnlyDictionary<int, Guid>> LoadAsync(
        ItemDbContext context,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var lists = await context.Set<PriceList>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(list => list.TenantId == tenantId && list.LegacyId != null && !list.IsDeleted)
            .Select(list => new { LegacyId = list.LegacyId!.Value, list.Id })
            .ToListAsync(cancellationToken);

        return lists.ToDictionary(entry => entry.LegacyId, entry => entry.Id.Value);
    }

    /// <summary>
    /// Ob eine Zeile noch die Änderungs-Angaben der Übernahme trägt: keine, die des Altsystems
    /// («altsystem:…») oder die eines früheren Laufs dieses Werkzeugs. Jeder andere Name gilt als
    /// Änderung im neuen System.
    /// </summary>
    public static bool IsImportStamp(string? modifiedBy) =>
        string.IsNullOrWhiteSpace(modifiedBy)
        || modifiedBy.StartsWith(LegacyJson.LegacyUserPrefix, StringComparison.Ordinal)
        || string.Equals(modifiedBy, ImportUser.Name, StringComparison.Ordinal);
}

/// <summary>
/// Ergänzt die Firma des Mandanten um die Angaben der Maske «Firma» (Befehl <c>companies</c>).
/// </summary>
/// <remarks>
/// <para>
/// Gelesen werden <c>tblCompany.json</c> und <c>tblCompanyDetail.json</c> aus dem Export-Ordner,
/// nie eine Datenbank des Altsystems. Die Übernahme legt keine Firma an: sie ergänzt die Firma
/// des Mandanten, die der Befehl <c>identity</c> angelegt und mit der Firma des Altsystems
/// verknüpft hat. Name und «Anmeldung erlaubt» bleiben, wie sie sind.
/// </para>
/// <para>
/// Der Lauf ist wiederholbar: gefüllt werden nur Felder, die noch leer sind (bzw. Schalter, die
/// noch nicht gesetzt sind). Was inzwischen in der Maske erfasst wurde, bleibt erhalten.
/// </para>
/// <para>
/// Zweckentfremdete Spalten werden nach ihrem Inhalt zugeordnet: <c>strRedPaperPrinter</c> wird
/// zur QR-IBAN, wenn dort eine gültige IBAN steht, sonst zum ersten Drucker; <c>strInvoicePrinter</c>
/// mit dem Wert «1» wird zum Schalter «Zahlungsreferenz ohne Kundennummer», sonst zum
/// Rechnungsdrucker; <c>strFolder</c> wird zum Vorsatz der Zahlungsreferenz. Der Werbetext (RTF)
/// wird in reinen Text gewandelt.
/// </para>
/// <para>
/// Von mehreren Adresszeilen (<c>tblCompanyDetail</c>) wird eine übernommen: die nicht gelöschte
/// mit <c>intType = 1</c>, sonst die nicht gelöschte mit der kleinsten Id – dieselbe Wahl, die
/// die Auswertungen bzw. der Rechnungsdruck des Altsystems treffen.
/// </para>
/// </remarks>
public static class CompanyImport
{
    public const string Command = "companies";

    public const string CompanyFile = "tblCompany.json";

    public const string DetailFile = "tblCompanyDetail.json";

    /// <summary>Bericht: Die Firma führt im Altsystem keine Preisliste.</summary>
    public const string PriceListNone = "keine";

    /// <summary>Bericht: Die Preisliste wurde in diesem Lauf zugeordnet.</summary>
    public const string PriceListLinked = "zugeordnet";

    /// <summary>Bericht: Die Firma trägt bereits eine Preisliste; nichts geändert.</summary>
    public const string PriceListAlreadySet = "bereits zugeordnet";

    /// <summary>Bericht: Die Preisliste des Altsystems gibt es im neuen System (noch) nicht.</summary>
    public const string PriceListNotFound = "im neuen System nicht vorhanden";

    /// <summary>Bericht: Die Firma wurde im neuen System geändert; die Preisliste wurde nicht angerührt.</summary>
    public const string PriceListNotAfterChange = "nicht angerührt, Firma im neuen System geändert";

    /// <summary><c>tblCompanyDetail.intType</c> der Hauptadresse, wie die Auswertungen sie lesen.</summary>
    private const int MainAddressType = 1;

    private const int ExitOk = 0;
    private const int ExitAborted = 1;
    private const int ExitWithFailures = 2;

    /// <summary>
    /// Felder, deren Wert aus dem Altsystem eine Regel verletzen kann: Regel, Name des Feldes und
    /// wie der Wert auf den bisherigen Stand zurückgesetzt wird.
    /// </summary>
    private static readonly (string Rule, string Field, Func<CompanyProfile, CompanyProfile, CompanyProfile> Reset)[] Fallbacks =
    [
        ("business", nameof(CompanyProfile.Business), (next, old) => next with { Business = old.Business }),
        ("vat_number", nameof(CompanyProfile.VatNumber), (next, old) => next with { VatNumber = old.VatNumber }),
        ("qr_iban", nameof(CompanyProfile.QrIban), (next, old) => next with { QrIban = old.QrIban }),
        ("post_account_number", nameof(CompanyProfile.PostAccountNumber), (next, old) => next with { PostAccountNumber = old.PostAccountNumber }),
        ("post_account_display", nameof(CompanyProfile.PostAccountDisplay), (next, old) => next with { PostAccountDisplay = old.PostAccountDisplay }),
        ("esr_record_type", nameof(CompanyProfile.EsrRecordType), (next, old) => next with { EsrRecordType = old.EsrRecordType }),
        ("payment_reference_prefix", nameof(CompanyProfile.PaymentReferencePrefix), (next, old) => next with { PaymentReferencePrefix = old.PaymentReferencePrefix }),
        ("advertisement_text", nameof(CompanyProfile.AdvertisementText), (next, old) => next with { AdvertisementText = old.AdvertisementText }),
        ("red_paper_printer", nameof(CompanyProfile.RedPaperPrinter), (next, old) => next with { RedPaperPrinter = old.RedPaperPrinter }),
        ("blue_paper_printer", nameof(CompanyProfile.BluePaperPrinter), (next, old) => next with { BluePaperPrinter = old.BluePaperPrinter }),
        ("invoice_printer", nameof(CompanyProfile.InvoicePrinter), (next, old) => next with { InvoicePrinter = old.InvoicePrinter }),
        ("document_path", nameof(CompanyProfile.DocumentPath), (next, old) => next with { DocumentPath = old.DocumentPath }),
        ("template_path", nameof(CompanyProfile.TemplatePath), (next, old) => next with { TemplatePath = old.TemplatePath }),
        ("save_path", nameof(CompanyProfile.SavePath), (next, old) => next with { SavePath = old.SavePath }),
        ("contact_person", nameof(CompanyProfile.ContactPerson), (next, old) => next with { ContactPerson = old.ContactPerson }),
        ("street", nameof(CompanyProfile.Street), (next, old) => next with { Street = old.Street }),
        ("house_number", nameof(CompanyProfile.HouseNumber), (next, old) => next with { HouseNumber = old.HouseNumber }),
        ("postal_code", nameof(CompanyProfile.PostalCode), (next, old) => next with { PostalCode = old.PostalCode }),
        ("city", nameof(CompanyProfile.City), (next, old) => next with { City = old.City }),
        ("state", nameof(CompanyProfile.State), (next, old) => next with { State = old.State }),
        ("phone", nameof(CompanyProfile.Phone), (next, old) => next with { Phone = old.Phone }),
        ("phone2", nameof(CompanyProfile.Phone2), (next, old) => next with { Phone2 = old.Phone2 }),
        ("mobile", nameof(CompanyProfile.Mobile), (next, old) => next with { Mobile = old.Mobile }),
        ("fax", nameof(CompanyProfile.Fax), (next, old) => next with { Fax = old.Fax }),
        ("email", nameof(CompanyProfile.Email), (next, old) => next with { Email = old.Email }),
        ("website", nameof(CompanyProfile.Website), (next, old) => next with { Website = old.Website }),
    ];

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

        CompanyImportReport report;
        try
        {
            var folder = Path.GetFullPath(exportDirectory);
            var companies = ReadFile(Path.Combine(folder, CompanyFile), CompanyFile, LegacyCompanyProfileRow.Columns, LegacyCompanyProfileRow.Parse);
            var details = ReadFile(Path.Combine(folder, DetailFile), DetailFile, [], LegacyCompanyDetailRow.Parse);
            var context = services.GetRequiredService<SystemAdminDbContext>();
            var finance = services.GetRequiredService<FinanceDbContext>();
            var item = services.GetRequiredService<ItemDbContext>();

            report = await ImportAsync(
                context,
                companies,
                details,
                (legacyCurrencyId, token) => FindCurrencyAsync(finance, tenantId, legacyCurrencyId, token),
                (legacyPriceListId, token) => FindPriceListAsync(item, tenantId, legacyPriceListId, token),
                tenantId,
                dryRun,
                cancellationToken);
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

        return report.Rejected.Count > 0 ? ExitWithFailures : ExitOk;
    }

    /// <summary>Liest eine Export-Datei: ein JSON-Array flacher Objekte.</summary>
    /// <exception cref="InvalidDataException">Die Datei fehlt, hat nicht die erwartete Form oder stammt aus einem älteren Export.</exception>
    public static IReadOnlyList<TRow> ReadFile<TRow>(
        string path,
        string fileName,
        IReadOnlyList<string> requiredColumns,
        Func<JsonElement, TRow> parse)
    {
        ArgumentNullException.ThrowIfNull(requiredColumns);
        ArgumentNullException.ThrowIfNull(parse);

        if (!File.Exists(path))
        {
            throw new InvalidDataException($"Die Datei '{path}' fehlt.");
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidDataException($"Die Datei '{fileName}' muss ein JSON-Array enthalten.");
            }

            var rows = new List<TRow>();
            var index = 0;
            foreach (var element in document.RootElement.EnumerateArray())
            {
                index++;
                if (element.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidDataException($"Die Datei '{fileName}', Eintrag {index}: erwartet wird ein Objekt.");
                }

                if (!LegacyJson.HasAll(element, requiredColumns))
                {
                    throw new InvalidDataException(
                        $"Die Datei '{fileName}', Eintrag {index}: es fehlen Spalten. Die Datei stammt nicht aus dem Export " +
                        $"'exports/{Command}.{Path.GetFileNameWithoutExtension(fileName)}.sql'; bitte den Export wiederholen.");
                }

                try
                {
                    rows.Add(parse(element));
                }
                catch (FormatException exception)
                {
                    throw new InvalidDataException($"Die Datei '{fileName}', Eintrag {index}: {exception.Message}", exception);
                }
            }

            return rows;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Die Datei '{fileName}' ist kein gültiges JSON: {exception.Message}", exception);
        }
    }

    /// <summary>Ergänzt die Firma des Mandanten. Speichert nur, wenn es kein Probelauf ist.</summary>
    /// <param name="findCurrency">
    /// Liefert zur Währung des Altsystems (<c>intCurrencyID</c>) die Id der übernommenen Währung
    /// des Mandanten oder <c>null</c>, wenn sie (noch) nicht übernommen ist.
    /// </param>
    /// <param name="findPriceList">
    /// Liefert zur Preisliste des Altsystems (<c>intPriceID</c>) die Id der übernommenen, nicht
    /// gelöschten Preisliste des Mandanten oder <c>null</c>, wenn es sie (noch) nicht gibt.
    /// </param>
    public static async Task<CompanyImportReport> ImportAsync(
        SystemAdminDbContext context,
        IReadOnlyList<LegacyCompanyProfileRow> companies,
        IReadOnlyList<LegacyCompanyDetailRow> details,
        Func<int, CancellationToken, Task<Guid?>> findCurrency,
        Func<int, CancellationToken, Task<Guid?>> findPriceList,
        Guid tenantId,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(companies);
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(findCurrency);
        ArgumentNullException.ThrowIfNull(findPriceList);

        var report = new CompanyImportReport { DryRun = dryRun, TenantId = tenantId };

        // Die Firma des Altsystems, zu der der Mandant gehört, steht seit dem Befehl «identity» an der Firma.
        var companyKey = Helios.Shared.Domain.Primitives.TenantId.From(tenantId);
        var company = await context.Companies
            .IgnoreQueryFilters()
            .AsTracking()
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

        var matches = companies.Where(row => row.Id == legacyCompanyId).ToList();
        if (matches.Count != 1)
        {
            throw new InvalidDataException(
                $"Die Datei '{CompanyFile}' enthält die Firma {legacyCompanyId} des Altsystems {matches.Count}-mal; erwartet wird genau eine Zeile.");
        }

        var source = matches[0];
        if (source.IsDeleted)
        {
            throw new InvalidDataException($"Die Firma {legacyCompanyId} ist im Altsystem gelöscht; es wird nichts übernommen.");
        }

        var ownDetails = details
            .Where(row => row.CompanyId == legacyCompanyId && !row.IsDeleted)
            .OrderBy(row => row.Type != MainAddressType)
            .ThenBy(row => row.Id)
            .ToList();
        var detail = ownDetails.FirstOrDefault();
        report.LegacyDetailId = detail?.Id;
        report.OtherDetailRows.AddRange(ownDetails.Skip(1).Select(row => row.Id));
        if (report.OtherDetailRows.Count > 0)
        {
            report.Issues.Add(
                $"Die Firma hat im Altsystem mehrere Adresszeilen. Übernommen wurde Zeile {detail!.Id}; nicht übernommen (Alt-Ids): " +
                $"{string.Join(", ", report.OtherDetailRows)}.");
        }

        var current = company.ToProfile();
        var next = current;

        // ---- tblCompany ----------------------------------------------------------------
        next = FillText(report, next, nameof(CompanyProfile.Business), current.Business, source.Business, value => next with { Business = value });
        next = FillText(report, next, nameof(CompanyProfile.VatNumber), current.VatNumber, source.VatNo, value => next with { VatNumber = value });
        next = FillText(report, next, nameof(CompanyProfile.PostAccountDisplay), current.PostAccountDisplay, source.PostAccountDisplay, value => next with { PostAccountDisplay = value });
        next = FillText(report, next, nameof(CompanyProfile.BluePaperPrinter), current.BluePaperPrinter, source.BluePaperPrinter, value => next with { BluePaperPrinter = value });
        next = FillText(report, next, nameof(CompanyProfile.DocumentPath), current.DocumentPath, source.DocumentPath, value => next with { DocumentPath = value });
        next = FillText(report, next, nameof(CompanyProfile.TemplatePath), current.TemplatePath, source.TemplatePath, value => next with { TemplatePath = value });
        next = FillText(report, next, nameof(CompanyProfile.SavePath), current.SavePath, source.SavePath, value => next with { SavePath = value });
        next = FillText(report, next, nameof(CompanyProfile.PaymentReferencePrefix), current.PaymentReferencePrefix, source.Folder, value => next with { PaymentReferencePrefix = value });

        // strRedPaperPrinter: QR-IBAN (so nutzt sie der Rechnungsdruck) oder tatsächlich ein Drucker.
        var firstPrinter = (source.RedPaperPrinter ?? string.Empty).Trim();
        if (Iban.IsValid(Iban.Normalize(firstPrinter)))
        {
            next = FillText(report, next, nameof(CompanyProfile.QrIban), current.QrIban, firstPrinter, value => next with { QrIban = value });
        }
        else
        {
            next = FillText(report, next, nameof(CompanyProfile.RedPaperPrinter), current.RedPaperPrinter, firstPrinter, value => next with { RedPaperPrinter = value });
        }

        // strInvoicePrinter: der Wert «1» ist kein Drucker, sondern der Schalter der Zahlungsreferenz.
        var invoicePrinter = (source.InvoicePrinter ?? string.Empty).Trim();
        if (invoicePrinter == "1")
        {
            next = FillSwitch(report, next, nameof(CompanyProfile.OmitCustomerInPaymentReference), current.OmitCustomerInPaymentReference, true, () => next with { OmitCustomerInPaymentReference = true });
        }
        else
        {
            next = FillText(report, next, nameof(CompanyProfile.InvoicePrinter), current.InvoicePrinter, invoicePrinter, value => next with { InvoicePrinter = value });
        }

        next = FillSwitch(report, next, nameof(CompanyProfile.IsInvoiceValueDateEditable), current.IsInvoiceValueDateEditable, source.IsWorkFlow, () => next with { IsInvoiceValueDateEditable = true });

        // 0 bedeutet im Altsystem «nicht erfasst» (usp_COMM_GetCompany liefert für NULL ebenfalls 0).
        if (source.PostAccountNo is { } postAccount && postAccount != 0)
        {
            next = FillValue(report, next, nameof(CompanyProfile.PostAccountNumber), current.PostAccountNumber is not null, () => next with { PostAccountNumber = postAccount });
        }

        if (source.RecordType is { } recordType && recordType != 0)
        {
            next = FillValue(report, next, nameof(CompanyProfile.EsrRecordType), current.EsrRecordType is not null, () => next with { EsrRecordType = recordType });
        }

        // Ein Datum vor 1901 ist der Ersatzwert des Altsystems für «kein Datum».
        if (source.PeriodClosingDate is { Year: > 1900 } closingDate)
        {
            var day = DateOnly.FromDateTime(closingDate);
            next = FillValue(report, next, nameof(CompanyProfile.PeriodClosingDate), current.PeriodClosingDate is not null, () => next with { PeriodClosingDate = day });
        }

        // Der Werbetext war formatiert (RTF); übernommen wird der reine Text.
        var advertisementFormat = LegacyNoticeText.Detect(source.AdvertisementText);
        var advertisementText = LegacyNoticeText.ToPlainText(source.AdvertisementText);
        var filledBefore = report.Filled.Count;
        next = FillText(report, next, nameof(CompanyProfile.AdvertisementText), current.AdvertisementText, advertisementText, value => next with { AdvertisementText = value });
        if (report.Filled.Count > filledBefore && advertisementFormat != LegacyTextFormat.Plain)
        {
            report.Issues.Add("Der Werbetext war formatiert; übernommen wurde der reine Text ohne Schrift, Farbe und Bilder.");
        }

        if (source.CurrencyId is { } legacyCurrencyId && legacyCurrencyId > 0)
        {
            if (current.CurrencyId is not null)
            {
                report.AlreadySet.Add(nameof(CompanyProfile.CurrencyId));
            }
            else if (await findCurrency(legacyCurrencyId, cancellationToken) is { } currencyId)
            {
                next = next with { CurrencyId = currencyId };
                report.Filled.Add(nameof(CompanyProfile.CurrencyId));
            }
            else
            {
                report.Issues.Add(
                    $"Die Währung {legacyCurrencyId} des Altsystems ist im Mandanten nicht vorhanden; die Währung der Firma bleibt leer. " +
                    "Zuerst den Befehl «currencies» ausführen, dann diesen Befehl wiederholen.");
            }
        }

        // ---- tblCompanyDetail ------------------------------------------------------------
        if (detail is not null)
        {
            next = FillText(report, next, nameof(CompanyProfile.ContactPerson), current.ContactPerson, detail.ContactPerson, value => next with { ContactPerson = value });
            next = FillText(report, next, nameof(CompanyProfile.Street), current.Street, detail.Address1, value => next with { Street = value });
            next = FillText(report, next, nameof(CompanyProfile.HouseNumber), current.HouseNumber, detail.Address2, value => next with { HouseNumber = value });
            next = FillText(report, next, nameof(CompanyProfile.PostalCode), current.PostalCode, detail.Zip, value => next with { PostalCode = value });
            next = FillText(report, next, nameof(CompanyProfile.City), current.City, detail.City, value => next with { City = value });
            next = FillText(report, next, nameof(CompanyProfile.State), current.State, detail.State, value => next with { State = value });
            next = FillText(report, next, nameof(CompanyProfile.Phone), current.Phone, detail.Phone1, value => next with { Phone = value });
            next = FillText(report, next, nameof(CompanyProfile.Phone2), current.Phone2, detail.Phone2, value => next with { Phone2 = value });
            next = FillText(report, next, nameof(CompanyProfile.Mobile), current.Mobile, detail.Mobile, value => next with { Mobile = value });
            next = FillText(report, next, nameof(CompanyProfile.Fax), current.Fax, detail.Fax, value => next with { Fax = value });
            next = FillText(report, next, nameof(CompanyProfile.Email), current.Email, detail.Email, value => next with { Email = value });
            next = FillText(report, next, nameof(CompanyProfile.Website), current.Website, detail.Url, value => next with { Website = value });
        }

        ApplyProfile(company, current, next, report);

        // Ob die Firma im neuen System seit der Übernahme geändert wurde. Dann hat ein Benutzer
        // die Preisliste gesehen und vielleicht bewusst geändert oder geleert: Die Übernahme
        // rührt sie nicht mehr an. Geprüft wird der gespeicherte Stand, bevor dieser Lauf speichert.
        var untouched = LegacyPriceLists.IsImportStamp(company.ModifiedBy);

        // Verweise auf Stammdaten, die es im neuen System noch nicht gibt: nur setzen, wo noch keiner
        // steht. Den Schlüssel der Preisliste zudem nur, solange die Firma keine Preisliste trägt und
        // unverändert ist: Leert ein Benutzer die Preisliste, entfällt der Schlüssel (Company.ChangeProfile)
        // und darf nicht wiederkommen.
        var linkPriceListKey = company.PriceListLegacyId is null && company.PriceListId is null && untouched;
        company.LinkLegacyReferences(
            company.LanguageLegacyId is null ? Positive(source.LanguageId) : null,
            linkPriceListKey ? Positive(source.PriceId) : null,
            company.CountryLegacyId is null ? Positive(detail?.CountryId) : null,
            company.ContactLegacyId is null ? detail?.Id : null);

        await LinkPriceListAsync(company, Positive(source.PriceId), untouched, findPriceList, report, cancellationToken);

        // Spalten ohne Entsprechung: nur nennen, wenn dort etwas steht.
        NoteNotCarriedOver(report, "intCompNumber", source.CompNumber is not null and not 0);
        NoteNotCarriedOver(report, "intWarehousePeriodOfInvoicing", source.WarehousePeriodOfInvoicing is not null and not 0);
        NoteNotCarriedOver(report, "intRMMPeriodOfInvoicing", source.RmmPeriodOfInvoicing is not null and not 0);
        NoteNotCarriedOver(report, "intWBinID", source.WBinId is not null and not 0);
        NoteNotCarriedOver(report, "picLogo", source.HasLogo);
        if (report.NotCarriedOver.Count > 0)
        {
            report.Issues.Add(
                $"Spalten des Altsystems mit einem Wert, die das neue System nicht führt: {string.Join(", ", report.NotCarriedOver)}.");
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    /// <summary>
    /// Setzt die Preisliste der Firma aus dem Schlüssel des Altsystems, sobald die Preislisten
    /// übernommen sind (Befehl <c>item-prices</c>), auch nachträglich bei einem späteren Lauf.
    /// Eine Firma, die im neuen System geändert wurde oder schon eine Preisliste trägt, bleibt
    /// unberührt. Der Bericht nennt nur den Schlüssel des Altsystems.
    /// </summary>
    private static async Task LinkPriceListAsync(
        Helios.Modules.SystemAdmin.Domain.Identity.Company company,
        int? sourcePriceListId,
        bool untouched,
        Func<int, CancellationToken, Task<Guid?>> findPriceList,
        CompanyImportReport report,
        CancellationToken cancellationToken)
    {
        report.LegacyPriceListId = company.PriceListLegacyId ?? sourcePriceListId;
        if (report.LegacyPriceListId is not { } legacyPriceListId)
        {
            report.PriceList = PriceListNone;
            return;
        }

        if (company.PriceListId is not null)
        {
            report.PriceList = PriceListAlreadySet;
            report.AlreadySet.Add(nameof(CompanyProfile.PriceListId));
            return;
        }

        if (!untouched || company.PriceListLegacyId is null)
        {
            report.PriceList = PriceListNotAfterChange;
            report.Issues.Add(
                $"Die Firma wurde im neuen System seit der Übernahme geändert; die Preisliste {legacyPriceListId} des Altsystems " +
                "wurde nicht zugeordnet. Bitte in der Maske «Firma» wählen.");
            return;
        }

        if (await findPriceList(legacyPriceListId, cancellationToken) is { } priceListId && company.AdoptLegacyPriceList(priceListId))
        {
            report.PriceList = PriceListLinked;
            report.Filled.Add(nameof(CompanyProfile.PriceListId));
            return;
        }

        report.PriceList = PriceListNotFound;
        report.Issues.Add(
            $"Die Preisliste {legacyPriceListId} des Altsystems ist im Mandanten nicht vorhanden oder gelöscht; die Preisliste der Firma " +
            "bleibt leer, der Schlüssel bleibt erhalten. Zuerst den Befehl «item-prices» ausführen, dann diesen Befehl wiederholen.");
    }

    /// <summary>
    /// Setzt die ergänzten Angaben. Verletzt ein Wert des Altsystems eine Regel, bleibt jenes Feld
    /// auf dem bisherigen Stand und die übrigen werden trotzdem übernommen.
    /// </summary>
    private static void ApplyProfile(
        Helios.Modules.SystemAdmin.Domain.Identity.Company company,
        CompanyProfile current,
        CompanyProfile next,
        CompanyImportReport report)
    {
        // Jeder Durchgang nimmt höchstens ein Feld zurück; mehr Durchgänge als Felder braucht es nie.
        for (var attempt = 0; attempt <= Fallbacks.Length; attempt++)
        {
            try
            {
                company.ChangeProfile(next);
                return;
            }
            catch (BusinessRuleViolationException exception)
            {
                var fallback = Array.Find(Fallbacks, entry => exception.Rule == $"systemadmin.company.{entry.Rule}_invalid");
                if (fallback.Reset is null || report.Rejected.Contains(fallback.Field))
                {
                    // Eine Regel, die nicht an einem übernommenen Feld hängt: nichts übernehmen.
                    throw new InvalidDataException($"Die Firma lässt sich nicht ergänzen: {exception.Message}", exception);
                }

                next = fallback.Reset(next, current);
                report.Filled.Remove(fallback.Field);
                report.Rejected.Add(fallback.Field);
                report.Issues.Add($"Feld {fallback.Field}: {exception.Message} Der Wert des Altsystems wurde nicht übernommen.");
            }
        }
    }

    /// <summary>Übernimmt einen Text, wenn das Feld noch leer ist und das Altsystem einen Wert hat.</summary>
    private static CompanyProfile FillText(
        CompanyImportReport report,
        CompanyProfile profile,
        string field,
        string? currentValue,
        string? legacyValue,
        Func<string, CompanyProfile> set)
    {
        var value = (legacyValue ?? string.Empty).Trim();
        if (value.Length == 0)
        {
            return profile;
        }

        return FillValue(report, profile, field, !string.IsNullOrEmpty(currentValue), () => set(value));
    }

    /// <summary>Setzt einen Schalter, wenn er noch nicht gesetzt ist und im Altsystem gesetzt war.</summary>
    private static CompanyProfile FillSwitch(
        CompanyImportReport report,
        CompanyProfile profile,
        string field,
        bool currentValue,
        bool legacyValue,
        Func<CompanyProfile> set) =>
        legacyValue ? FillValue(report, profile, field, currentValue, set) : profile;

    private static CompanyProfile FillValue(
        CompanyImportReport report,
        CompanyProfile profile,
        string field,
        bool alreadySet,
        Func<CompanyProfile> set)
    {
        if (alreadySet)
        {
            report.AlreadySet.Add(field);
            return profile;
        }

        report.Filled.Add(field);
        return set();
    }

    private static void NoteNotCarriedOver(CompanyImportReport report, string column, bool hasValue)
    {
        if (hasValue)
        {
            report.NotCarriedOver.Add(column);
        }
    }

    private static int? Positive(int? value) => value is > 0 ? value : null;

    /// <summary>Die übernommene Währung des Mandanten zum Schlüssel des Altsystems.</summary>
    private static async Task<Guid?> FindCurrencyAsync(
        FinanceDbContext finance,
        Guid tenantId,
        int legacyCurrencyId,
        CancellationToken cancellationToken)
    {
        var ids = await finance.Currencies
            .IgnoreQueryFilters()
            .Where(currency => currency.TenantId == tenantId && currency.LegacyId == legacyCurrencyId && !currency.IsDeleted)
            .Select(currency => currency.Id)
            .ToListAsync(cancellationToken);

        return ids.Count == 1 ? ids[0].Value : null;
    }

    /// <summary>Die übernommene, nicht gelöschte Preisliste des Mandanten zum Schlüssel des Altsystems.</summary>
    private static async Task<Guid?> FindPriceListAsync(
        ItemDbContext item,
        Guid tenantId,
        int legacyPriceListId,
        CancellationToken cancellationToken)
    {
        var lists = await LegacyPriceLists.LoadAsync(item, tenantId, cancellationToken);
        return lists.TryGetValue(legacyPriceListId, out var id) ? id : null;
    }
}
