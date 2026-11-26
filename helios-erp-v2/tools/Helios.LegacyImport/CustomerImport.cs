using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Address.Domain.Addresses;
using Helios.Modules.Address.Infrastructure.Persistence;
using Helios.Modules.Customer.Domain.Customers;
using Helios.Modules.Customer.Domain.Groups;
using Helios.Modules.Customer.Infrastructure.Persistence;
using Helios.Modules.Finance.Domain.Banks;
using Helios.Modules.Finance.Infrastructure.Persistence;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Spalten aus <c>tblCustomer</c>, die nicht übernommen werden. Der Bericht zählt, wie viele
/// Zeilen einen Wert tragen, damit sich belegen lässt, dass sie niemand braucht.
/// </summary>
public sealed record LegacyCustomerUnusedColumns(
    int UserId,
    int Branch,
    int LanguageId,
    int ThirdCurrencyId,
    int Classification,
    bool IsTransferFlagSet,
    int AlternateCompanyId,
    bool IsBusinessFilled,
    bool IsContactPersonFilled);

/// <summary>Eine Zeile aus <c>tblCustomer</c>, wie sie <c>exports/customers.tblCustomer.sql</c> liefert.</summary>
/// <param name="Number"><c>intSesamID</c>: die Kundennummer.</param>
/// <param name="TypeNumber"><c>intType</c>; leer gilt als 0 (kein Kundentyp).</param>
/// <param name="IsBlocked"><c>IsBalanceDueOverruled</c>: «Kunde gesperrt».</param>
/// <param name="DeliveryAddressLegacyId">
/// <c>intDeliveryAddrID</c>: abweichende Lieferadresse. Im Bestand trägt die Spalte fast nur
/// Kundennummern des Vorgängersystems Movineo (<c>xsp_MOVINEO_ImportAddressKunde</c> schrieb
/// dessen <c>K.id</c> hinein); solche Werte sind keine Adressen und gelten als «keine».
/// </param>
/// <param name="PickupAddressLegacyId"><c>intPickupAddrID</c>: abweichende Abholadresse (selten gebraucht).</param>
public sealed record LegacyCustomerRow(
    int Id,
    int Number,
    int AddressLegacyId,
    int InvoiceAddressLegacyId,
    int DeliveryAddressLegacyId,
    int PickupAddressLegacyId,
    int GroupLegacyId,
    int Priority,
    int TypeNumber,
    string? CostCenter,
    int WarehouseInvoicingPeriod,
    int RentalInvoicingPeriod,
    int CurrencyLegacyId,
    int SecondCurrencyLegacyId,
    int PaymentTermNumber,
    int AccountProposalNumber,
    int PriceListLegacyId,
    string? Remarks,
    bool IsActive,
    bool IsBlocked,
    DateTime? InactiveFrom,
    decimal DiscountPercent,
    int BankLegacyId,
    int DepartmentLegacyId,
    int CompanyId,
    bool IsDeleted,
    LegacyStamp Stamp,
    LegacyCustomerUnusedColumns Unused)
{
    /// <summary>Adressen des Altsystems tragen Schlüssel ab 2'000'001; kleinere Werte sind Kundennummern aus Movineo.</summary>
    private const int FirstLegacyAddressId = 2_000_001;

    private static int DeliveryAddressKey(int value) => value >= FirstLegacyAddressId ? value : 0;

    public static IReadOnlyList<LegacyCustomerRow> ReadFile(string path)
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

    private static LegacyCustomerRow Parse(JsonElement row) =>
        new(
            LegacyJson.ReadRequiredInt(row, "intCustomerID"),
            LegacyJson.ReadInt(row, "intSesamID") ?? 0,
            LegacyJson.ReadInt(row, "intAddrID") ?? 0,
            LegacyJson.ReadInt(row, "intInvoiceAddrID") ?? 0,
            DeliveryAddressKey(LegacyJson.ReadInt(row, "intDeliveryAddrID") ?? 0),
            LegacyJson.ReadInt(row, "intPickupAddrID") ?? 0,
            LegacyJson.ReadInt(row, "intCustomerGroupID") ?? 0,
            LegacyJson.ReadInt(row, "intPriority") ?? 0,
            LegacyJson.ReadInt(row, "intType") ?? 0,
            LegacyJson.ReadText(row, "strCostCenter"),
            LegacyJson.ReadInt(row, "intWarehousePeriodOfInvoicing") ?? 0,
            LegacyJson.ReadInt(row, "intRMMPeriodOfInvoicing") ?? 0,
            LegacyJson.ReadInt(row, "intCurrencyID") ?? 0,
            LegacyJson.ReadInt(row, "intCurrencyID2") ?? 0,
            LegacyJson.ReadInt(row, "intTermOfPaymentID") ?? 0,
            LegacyJson.ReadInt(row, "intAccountProposal") ?? 0,
            LegacyJson.ReadInt(row, "intPriceID") ?? 0,
            LegacyJson.ReadText(row, "strRemarks"),
            LegacyJson.ReadFlag(row, "IsActive"),
            LegacyJson.ReadFlag(row, "IsBalanceDueOverruled"),
            LegacyJson.ReadDateTime(row, "dtmInactiveFrom"),
            ReadDecimal(row, "decDiscount"),
            LegacyJson.ReadInt(row, "intBankID") ?? 0,
            LegacyJson.ReadInt(row, "intCompDepID") ?? 0,
            LegacyJson.ReadInt(row, "intCompanyID") ?? 0,
            LegacyJson.ReadIsDeleted(row),
            LegacyJson.ReadStamp(row),
            new LegacyCustomerUnusedColumns(
                LegacyJson.ReadInt(row, "intUserID") ?? 0,
                LegacyJson.ReadInt(row, "intBranch") ?? 0,
                LegacyJson.ReadInt(row, "intLanguageID") ?? 0,
                LegacyJson.ReadInt(row, "intCurrencyID3") ?? 0,
                LegacyJson.ReadInt(row, "intClassification") ?? 0,
                LegacyJson.ReadFlag(row, "IsSesamTransferred"),
                LegacyJson.ReadInt(row, "intAlternateCompanyID") ?? 0,
                LegacyJson.ReadFlag(row, "IsBusinessFilled"),
                LegacyJson.ReadFlag(row, "IsContactPersonFilled")));

    /// <summary>Dezimalzahl als Zahl oder als Text mit Punkt; leer = 0.</summary>
    private static decimal ReadDecimal(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return 0m;
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                return value.GetDecimal();

            case JsonValueKind.String:
                var text = (value.GetString() ?? string.Empty).Trim();
                if (text.Length == 0)
                {
                    return 0m;
                }

                return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : throw new FormatException($"{name} ist keine Zahl.");

            default:
                return 0m;
        }
    }
}

/// <summary>Eine Zeile aus <c>tblCustomerLicense</c>, wie sie <c>exports/customers.tblCustomerLicense.sql</c> liefert.</summary>
public sealed record LegacyCustomerLicenseRow(int Id, int CustomerId, int LicenseTypeNumber, bool IsDeleted)
{
    public static IReadOnlyList<LegacyCustomerLicenseRow> ReadFile(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"'{path}' enthält keine Liste von Zeilen.");
        }

        try
        {
            return document.RootElement.EnumerateArray()
                .Select(row => new LegacyCustomerLicenseRow(
                    LegacyJson.ReadRequiredInt(row, "intCustLicenseID"),
                    LegacyJson.ReadRequiredInt(row, "intCustomerID"),
                    LegacyJson.ReadInt(row, "intLicenseType") ?? 0,
                    LegacyJson.ReadIsDeleted(row)))
                .ToList();
        }
        catch (Exception exception) when (exception is FormatException or OverflowException or InvalidOperationException)
        {
            throw new InvalidDataException($"'{path}' ist nicht lesbar: {exception.Message}", exception);
        }
    }
}

/// <summary>Adresse des neuen Systems, auf die ein <c>intAddrID</c> des Altsystems zeigt.</summary>
/// <param name="Name">Name und Vorname in einer Zeile, wie der Kunde sie als Kopie führt.</param>
public sealed record CustomerAddressTarget(Guid Id, string Name, int Number);

/// <summary>Die Datensätze des neuen Systems, auf die Kunden verweisen, nach ihrem Schlüssel des Altsystems (auch gelöschte).</summary>
/// <param name="PriceLists">
/// Übernommene Preislisten (<c>intPriceID</c> → Id), anders als die übrigen ohne die gelöschten
/// (<see cref="LegacyPriceLists.LoadAsync"/>). Leer, solange der Befehl «item-prices» nicht lief.
/// </param>
public sealed record CustomerImportTargets(
    IReadOnlyDictionary<int, CustomerAddressTarget> Addresses,
    IReadOnlyDictionary<int, Guid> Groups,
    IReadOnlyDictionary<int, Guid> Departments,
    IReadOnlyDictionary<int, Guid> Currencies,
    IReadOnlyDictionary<int, Guid> Banks,
    IReadOnlyDictionary<int, Guid> PriceLists);

/// <summary>
/// Übernimmt Kunden aus <c>tblCustomer</c> und ihre Bewilligungen aus <c>tblCustomerLicense</c>
/// (Befehl <c>customers</c>).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Gelesen werden <c>&lt;Export-Ordner&gt;/tblCustomer.json</c> und, falls vorhanden,
/// <c>tblCustomerLicense.json</c>; nie eine Datenbank des Altsystems.
/// </item>
/// <item>
/// Wiederholbar: bereits übernommene Zeilen (erkannt an <c>intCustomerID</c>) werden übersprungen.
/// Nachgetragen werden bei ihnen einzig die Liefer- und die Abholadresse (<c>intDeliveryAddrID</c>,
/// <c>intPickupAddrID</c>; Entscheid C-034), die Kundenadresse, falls der Kunde ohne Adresse
/// übernommen wurde und es sie inzwischen gibt, und der Verweis auf die Preisliste (siehe unten).
/// Gesetzte Felder bleiben stehen; ein Kunde, der im
/// neuen System seit der Übernahme geändert wurde, bleibt unberührt. Der Bericht zählt beides.
/// </item>
/// <item>
/// Enthält der Export Kunden mehrerer Firmen, gilt die Firma, deren Schlüssel des Altsystems an
/// der Firma des Mandanten steht (Befehl «identity»), sonst Firma 1.
/// </item>
/// <item>
/// Verweise (Adressen, Kundengruppe, Bereich, Währung, Währung 2, Bank) werden über den Schlüssel
/// des Altsystems zugeordnet; vorher «addresses», «customer-groups», «departments», «currencies»
/// und «banks» ausführen. Ein nicht gelöschter Kunde mit einer Rechnungsadresse, Kundengruppe,
/// Währung, Bank oder einem Bereich, den es im neuen System nicht gibt, wird nicht übernommen und
/// zählt als fehlgeschlagen: Ohne den Verweis übernommen ginge die Zuordnung verloren, weil ein
/// weiterer Lauf die Zeile überspringt. Ein gelöschter Kunde wird in diesem Fall ohne den Verweis
/// übernommen.
/// </item>
/// <item>
/// Kunden-, Liefer- und Abholadresse, die es nicht gibt (Entscheid C-035): Der Kunde wird ohne
/// diese Adresse übernommen und im Bericht mit dem alten Schlüssel der Adresse genannt. Gibt es
/// überhaupt keine übernommenen Adressen, bricht der Lauf vorher ab.
/// </item>
/// <item>
/// Der Kunde führt eine Kopie von Name und Adressnummer seiner Adresse (für Liste und Suche);
/// sie stammt aus der übernommenen Adresse. Kunden ohne Adresse (<c>intAddrID</c> leer oder 0)
/// werden ohne Adresse übernommen; die Maske des Altsystems zeigt sie nicht.
/// </item>
/// <item>
/// Die Kundennummer (<c>intSesamID</c>) ist unter den nicht gelöschten Kunden neu eindeutig. Trägt
/// ein weiterer nicht gelöschter Kunde dieselbe Nummer, erhält er die nächste freie (höchste + 1,
/// wie beim Anlegen); der Bericht nennt die alte und die neue Nummer (Entscheid C-035).
/// </item>
/// <item>Kundentyp, Kontierungsvorschlag und Zahlungskondition werden als Nummern unverändert übernommen.</item>
/// <item>
/// Preisliste (<c>intPriceID</c>): Der Schlüssel des Altsystems wird übernommen und, sobald die
/// Preislisten übernommen sind (Befehl «item-prices»), als Verweis auf die Maske «Artikelpreise»
/// eingetragen. Das geschieht auch nachträglich bei bereits übernommenen Kunden, in Stapeln von
/// <see cref="PriceListBatchSize"/>, sofern der Kunde im neuen System seit der Übernahme nicht
/// geändert wurde. Fehlt die Preisliste, wird der Kunde trotzdem übernommen; der Schlüssel bleibt
/// stehen, und ein späterer Lauf trägt den Verweis nach. Der Bericht zählt.
/// </item>
/// <item>
/// Bemerkungen: Formatierter Text (RTF) wird reiner Text; der Bericht nennt die betroffenen
/// Kunden mit ihrem Schlüssel.
/// </item>
/// <item>«Inaktiv ab» mit dem Leerwert des Altsystems (1.1.1900) wird leer übernommen.</item>
/// <item>Gelöschte Zeilen (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen.</item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, ohne Inhalte.</item>
/// </list>
/// </remarks>
public static class CustomerImport
{
    public const string Command = "customers";

    /// <summary>Dateien im Export-Ordner, die das Export-Script liefert.</summary>
    public const string SourceFileName = "tblCustomer.json";

    public const string LicenseFileName = "tblCustomerLicense.json";

    /// <summary>Firma des Altsystems, die gilt, wenn der Mandant mit keiner verknüpft ist.</summary>
    public const int DefaultLegacyCompanyId = 1;

    /// <summary>Anzahl bereits übernommener Kunden, denen die Preisliste in einem Speichervorgang nachgetragen wird.</summary>
    public const int PriceListBatchSize = 1000;

    private const string Table = "tblCustomer";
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

            IReadOnlyList<LegacyCustomerRow> rows;
            IReadOnlyList<LegacyCustomerLicenseRow>? licenses = null;
            var licenseFile = Path.Combine(exportDirectory, LicenseFileName);
            try
            {
                rows = LegacyCustomerRow.ReadFile(sourceFile);
                if (File.Exists(licenseFile))
                {
                    licenses = LegacyCustomerLicenseRow.ReadFile(licenseFile);
                }
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"Der Export ist kein gültiges JSON: {exception.Message}", exception);
            }

            var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
            var legacyCompanyId = await FindLegacyCompanyIdAsync(systemAdmin, tenantId, cancellationToken);

            var context = services.GetRequiredService<CustomerDbContext>();
            var targets = await LoadTargetsAsync(
                services.GetRequiredService<AddressDbContext>(),
                context,
                systemAdmin,
                services.GetRequiredService<FinanceDbContext>(),
                services.GetRequiredService<ItemDbContext>(),
                tenantId,
                cancellationToken);

            // Ohne übernommene Adressen würde jeder Kunde ohne Adresse übernommen; das ist ein Bedienfehler.
            if (targets.Addresses.Count == 0 && rows.Any(row => row.AddressLegacyId > 0))
            {
                throw new InvalidDataException(
                    "Im neuen System gibt es keine übernommenen Adressen. Zuerst den Befehl «addresses» ausführen.");
            }

            report = await ImportAsync(context, rows, licenses, tenantId, legacyCompanyId, targets, dryRun, cancellationToken);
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
    /// <param name="rows">Zeilen aus <c>tblCustomer</c>.</param>
    /// <param name="licenses">Zeilen aus <c>tblCustomerLicense</c>; <c>null</c>, wenn die Datei fehlt.</param>
    /// <param name="tenantId">Firma des neuen Systems, der die Kunden zugeordnet werden.</param>
    /// <param name="legacyCompanyId">Firma des Altsystems, deren Kunden übernommen werden, wenn der Export mehrere Firmen enthält.</param>
    /// <param name="targets">Datensätze des neuen Systems, auf die Kunden verweisen.</param>
    /// <param name="dryRun">Probelauf: nichts speichern.</param>
    /// <param name="cancellationToken">Abbruch des Laufs.</param>
    public static async Task<ImportReport> ImportAsync(
        CustomerDbContext context,
        IReadOnlyList<LegacyCustomerRow> rows,
        IReadOnlyList<LegacyCustomerLicenseRow>? licenses,
        Guid tenantId,
        int legacyCompanyId,
        CustomerImportTargets targets,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(targets);

        var duplicateIds = rows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicateIds.Count > 0)
        {
            throw new InvalidDataException($"Der Export enthält intCustomerID mehrfach: {JoinIds(duplicateIds)}.");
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
                $"Der Export enthält Kunden mehrerer Firmen des Altsystems (intCompanyID: {JoinIds(companies)}). " +
                $"Übernommen wird nur intCompanyID {legacyCompanyId}; {otherCompanies} Zeilen anderer Firmen wurden nicht berücksichtigt.");
        }

        if (licenses is null)
        {
            report.Issues.Add($"Die Datei {LicenseFileName} fehlt; es wurden keine Bewilligungen übernommen.");
        }

        // Bewilligungen je Kunde: nur nicht gelöschte Zeilen mit einer Typnummer.
        var licensesByCustomer = (licenses ?? [])
            .Where(license => !license.IsDeleted && license.LicenseTypeNumber > 0)
            .GroupBy(license => license.CustomerId)
            .ToDictionary(group => group.Key, group => group.Select(license => license.LicenseTypeNumber).Distinct().Order().ToList());

        var customers = context.Set<CustomerEntry>();

        var alreadyImported = (await customers
                .IgnoreQueryFilters()
                .Where(customer => customer.TenantId == tenantId && customer.LegacyId != null)
                .Select(customer => customer.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // Kundennummern der nicht gelöschten Kunden, die es im neuen System schon gibt.
        var activeNumbers = (await customers
                .IgnoreQueryFilters()
                .Where(customer => customer.TenantId == tenantId && !customer.IsDeleted && customer.Number > 0)
                .Select(customer => customer.Number)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // Höchste Kundennummer überhaupt, auch gelöschter Kunden und aller Zeilen des Exports: Ein
        // nicht gelöschter Kunde, dessen Nummer schon ein anderer trägt, erhält die nächste darüber
        // (wie der Server beim Anlegen: höchste + 1).
        var highestNumber = await customers
            .IgnoreQueryFilters()
            .Where(customer => customer.TenantId == tenantId)
            .Select(customer => (int?)customer.Number)
            .MaxAsync(cancellationToken) ?? 0;
        highestNumber = Math.Max(highestNumber, rows.Select(row => row.Number).DefaultIfEmpty(0).Max());

        // Bereits übernommene Kunden, bei denen etwas nachzutragen sein kann: Liefer- oder
        // Abholadresse (diese Spalten kamen später dazu) oder die Kundenadresse, wenn sie bei der
        // Übernahme noch fehlte. Verfolgt geladen, damit das Nachtragen gespeichert wird.
        var rowsWithExtraAddress = rows
            .Where(row => row.DeliveryAddressLegacyId > 0 || row.PickupAddressLegacyId > 0)
            .Select(row => row.Id)
            .ToList();
        var earlier = (await customers
                .IgnoreQueryFilters()
                .Where(customer => customer.TenantId == tenantId
                    && customer.LegacyId != null
                    && (customer.AddressId == null || rowsWithExtraAddress.Contains(customer.LegacyId!.Value)))
                .ToListAsync(cancellationToken))
            .ToDictionary(customer => customer.LegacyId!.Value);
        var later = new LaterAdditions();

        // Bereits übernommene Kunden, die den Schlüssel der Preisliste führen, aber noch keinen
        // Verweis tragen: Ihnen wird die Preisliste nach dem Hauptlauf nachgetragen. Gelesen wird
        // hier nur, was die Entscheidung braucht; die Kunden selbst werden später in Stapeln geladen.
        var pendingPriceLists = (await customers
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(customer => customer.TenantId == tenantId
                    && customer.LegacyId != null
                    && customer.PriceListLegacyId != null
                    && customer.PriceListId == null)
                .Select(customer => new
                {
                    LegacyId = customer.LegacyId!.Value,
                    PriceListLegacyId = customer.PriceListLegacyId!.Value,
                    customer.ModifiedBy,
                    customer.ModifiedAt,
                })
                .ToListAsync(cancellationToken))
            .Select(entry => new PendingPriceList(entry.LegacyId, entry.PriceListLegacyId, entry.ModifiedBy, entry.ModifiedAt))
            .ToList();
        var priceListLinking = new PriceListLinking();

        // Verweise, die es im neuen System nicht gibt: Spalte -> alter Schlüssel -> Kunden.
        var unknown = new SortedDictionary<string, SortedDictionary<int, List<int>>>(StringComparer.Ordinal);

        // Adressen, die es nicht gibt, bei nicht gelöschten Kunden: ohne diese Adresse übernommen.
        var takenWithout = new SortedDictionary<string, SortedDictionary<int, List<int>>>(StringComparer.Ordinal);
        var droppedOnDeleted = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);
        var withoutAddress = new List<int>();
        var withoutNumber = new List<int>();
        var renumbered = new List<(int Id, int OldNumber, int NewNumber)>();
        var withDelivery = new List<int>();
        var withPickup = new List<int>();
        var rtfRemarks = new List<int>();
        var shortenedRemarks = new List<int>();
        var shortenedCostCenters = new List<int>();
        var licenseCustomersUsed = new HashSet<int>();

        foreach (var row in rows.OrderBy(source => source.Id))
        {
            if (alreadyImported.Contains(row.Id))
            {
                report.Skipped++;
                if (earlier.TryGetValue(row.Id, out var existing))
                {
                    CompleteEarlier(existing, row, targets, later, report);
                }

                continue;
            }

            // Befunde zu fehlenden Adressen zählen erst, wenn feststeht, dass die Zeile übernommen wird.
            var missingAddresses = new List<(string Column, int LegacyId)>();
            Guid? OptionalAddress(int legacyId, string column)
            {
                if (legacyId <= 0)
                {
                    return null;
                }

                if (targets.Addresses.TryGetValue(legacyId, out var target))
                {
                    return target.Id;
                }

                missingAddresses.Add((column, legacyId));
                return null;
            }

            // Alle Verweise prüfen, bevor entschieden wird: Der Bericht soll jeden fehlenden nennen.
            var resolved = true;
            Guid? Resolve(int legacyId, IReadOnlyDictionary<int, Guid> map, string column)
            {
                if (legacyId <= 0)
                {
                    return null;
                }

                if (map.TryGetValue(legacyId, out var id))
                {
                    return id;
                }

                if (row.IsDeleted)
                {
                    Note(droppedOnDeleted, column, row.Id);
                }
                else
                {
                    Note(unknown, column, legacyId, row.Id);
                    resolved = false;
                }

                return null;
            }

            // Kundenadresse, die es nicht gibt: Der Kunde wird ohne Adresse übernommen und im
            // Bericht genannt (Entscheid C-035); in der Maske lässt sich danach eine zuordnen.
            CustomerAddressTarget? address = null;
            if (row.AddressLegacyId > 0 && !targets.Addresses.TryGetValue(row.AddressLegacyId, out address))
            {
                missingAddresses.Add(("intAddrID", row.AddressLegacyId));
            }

            // Liefer- und Abholadresse sind selten gebraucht; fehlt die Adresse, bleibt das Feld leer.
            var deliveryAddressId = OptionalAddress(row.DeliveryAddressLegacyId, "intDeliveryAddrID");
            var pickupAddressId = OptionalAddress(row.PickupAddressLegacyId, "intPickupAddrID");

            Guid? invoiceAddressId = null;
            if (row.InvoiceAddressLegacyId > 0)
            {
                if (targets.Addresses.TryGetValue(row.InvoiceAddressLegacyId, out var invoiceAddress))
                {
                    invoiceAddressId = invoiceAddress.Id;
                }
                else if (row.IsDeleted)
                {
                    Note(droppedOnDeleted, "intInvoiceAddrID", row.Id);
                }
                else
                {
                    Note(unknown, "intInvoiceAddrID", row.InvoiceAddressLegacyId, row.Id);
                    resolved = false;
                }
            }

            var groupId = Resolve(row.GroupLegacyId, targets.Groups, "intCustomerGroupID");
            var departmentId = Resolve(row.DepartmentLegacyId, targets.Departments, "intCompDepID");
            var currencyId = Resolve(row.CurrencyLegacyId, targets.Currencies, "intCurrencyID");
            var secondCurrencyId = Resolve(row.SecondCurrencyLegacyId, targets.Currencies, "intCurrencyID2");
            var bankId = Resolve(row.BankLegacyId, targets.Banks, "intBankID");

            if (!resolved)
            {
                report.Failed++;
                continue;
            }

            // Die Kundennummer ist unter den nicht gelöschten Kunden eindeutig. Trägt sie schon ein
            // anderer, erhält dieser Kunde die nächste freie Nummer (Entscheid C-035).
            var number = row.Number;
            if (!row.IsDeleted && row.Number > 0 && activeNumbers.Contains(row.Number))
            {
                number = highestNumber + 1;
            }

            var isRtf = LegacyContractText.IsRtf(row.Remarks);
            var remarks = CustomerEntry.NormalizeText(isRtf ? LegacyContractText.ToPlainText(row.Remarks) : row.Remarks);
            if (isRtf && remarks.Length > 0)
            {
                rtfRemarks.Add(row.Id);
            }

            if (remarks.Length > CustomerEntry.RemarksMaxLength)
            {
                remarks = remarks[..CustomerEntry.RemarksMaxLength].TrimEnd();
                shortenedRemarks.Add(row.Id);
            }

            var costCenter = CustomerEntry.NormalizeName(row.CostCenter);
            if (costCenter.Length > CustomerEntry.CostCenterMaxLength)
            {
                costCenter = costCenter[..CustomerEntry.CostCenterMaxLength].TrimEnd();
                shortenedCostCenters.Add(row.Id);
            }

            licensesByCustomer.TryGetValue(row.Id, out var licenseNumbers);

            CustomerEntry customer;
            try
            {
                customer = CustomerEntry.Create(
                    CustomerEntryId.New(),
                    number,
                    new CustomerData
                    {
                        InvoiceAddressId = invoiceAddressId,
                        DeliveryAddressId = deliveryAddressId,
                        PickupAddressId = pickupAddressId,
                        GroupId = groupId is { } group ? CustomerGroupId.From(group) : null,
                        Priority = row.Priority,
                        TypeNumber = row.TypeNumber,
                        CurrencyId = currencyId,
                        SecondCurrencyId = secondCurrencyId,
                        BankId = bankId,
                        PriceListLegacyId = row.PriceListLegacyId > 0 ? row.PriceListLegacyId : null,
                        AccountProposalNumber = row.AccountProposalNumber,
                        DepartmentId = departmentId,
                        PaymentTermNumber = row.PaymentTermNumber,
                        DiscountPercent = row.DiscountPercent,
                        WarehouseInvoicingPeriod = row.WarehouseInvoicingPeriod,
                        RentalInvoicingPeriod = row.RentalInvoicingPeriod,
                        IsActive = row.IsActive,
                        InactiveFrom = ToInactiveFrom(row.InactiveFrom),
                        IsBlocked = row.IsBlocked,
                        Remarks = remarks,
                        CostCenter = costCenter,
                        LicenseTypeNumbers = licenseNumbers ?? [],
                    },
                    row.Id);

                if (address is not null)
                {
                    customer.AssignAddress(address.Id, LimitName(address.Name), Math.Max(0, address.Number));
                }
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Kunde {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            foreach (var missing in missingAddresses)
            {
                if (row.IsDeleted)
                {
                    Note(droppedOnDeleted, missing.Column, row.Id);
                }
                else
                {
                    Note(takenWithout, missing.Column, missing.LegacyId, row.Id);
                }
            }

            if (row.AddressLegacyId <= 0 && !row.IsDeleted)
            {
                withoutAddress.Add(row.Id);
            }

            if (row.Number == 0 && !row.IsDeleted)
            {
                withoutNumber.Add(row.Id);
            }

            if (number != row.Number)
            {
                renumbered.Add((row.Id, row.Number, number));
            }

            highestNumber = Math.Max(highestNumber, number);
            if (!row.IsDeleted && number > 0)
            {
                activeNumbers.Add(number);
            }

            if (deliveryAddressId is not null && !row.IsDeleted)
            {
                withDelivery.Add(row.Id);
            }

            if (pickupAddressId is not null && !row.IsDeleted)
            {
                withPickup.Add(row.Id);
            }

            if (licenseNumbers is not null)
            {
                licenseCustomersUsed.Add(row.Id);
            }

            // Die Preisliste als Verweis eintragen, wenn die Preislisten schon übernommen sind.
            // Sonst bleibt der Schlüssel stehen, und ein späterer Lauf trägt den Verweis nach.
            if (row.PriceListLegacyId > 0)
            {
                if (targets.PriceLists.TryGetValue(row.PriceListLegacyId, out var priceListId) && customer.AdoptLegacyPriceList(priceListId))
                {
                    priceListLinking.LinkedNew++;
                }
                else
                {
                    priceListLinking.NoteMissing(row.PriceListLegacyId);
                }
            }

            customer.SetTenant(tenantId);
            customer.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                customer.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                customer.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.ImportedAsDeleted++;
            }

            report.Imported++;
            await customers.AddAsync(customer, cancellationToken);
        }

        foreach (var (column, references) in unknown)
        {
            foreach (var (legacyId, ids) in references)
            {
                report.Issues.Add(
                    $"{column} {legacyId}: Im neuen System gibt es keinen Datensatz mit diesem Schlüssel des Altsystems " +
                    $"(zuerst {CommandFor(column)} ausführen). Nicht übernommen (intCustomerID: {JoinIds(ids)}).");
            }
        }

        foreach (var (column, ids) in droppedOnDeleted)
        {
            report.Issues.Add(
                $"{ids.Count} gelöschte Kunden verweisen in {column} auf einen Datensatz, den es im neuen System nicht gibt; " +
                $"sie wurden ohne diesen Verweis übernommen (intCustomerID: {JoinIds(ids)}).");
        }

        foreach (var (column, references) in takenWithout)
        {
            foreach (var (legacyId, ids) in references)
            {
                report.Issues.Add(
                    $"{column} {legacyId}: Im neuen System gibt es keine Adresse mit diesem Schlüssel des Altsystems. " +
                    $"Übernommen ohne {AddressLabel(column)} (intCustomerID: {JoinIds(ids)}).");
            }
        }

        foreach (var (id, oldNumber, newNumber) in renumbered)
        {
            report.Issues.Add(string.Create(
                CultureInfo.InvariantCulture,
                $"Kunde {id}: Die Kundennummer {oldNumber} (intSesamID) trägt bereits ein anderer nicht gelöschter Kunde. " +
                $"Übernommen mit der nächsten freien Kundennummer {newNumber}."));
        }

        AddLaterAdditions(report, rows, later, withDelivery, withPickup);

        AddIdIssue(report, withoutAddress,
            "nicht gelöschte Kunden haben im Altsystem keine Adresse (intAddrID leer oder 0) und wurden ohne Adresse übernommen; die Maske des Altsystems zeigt sie nicht");
        AddIdIssue(report, withoutNumber,
            "nicht gelöschte Kunden haben die Kundennummer 0 und wurden ohne Nummer übernommen");
        AddIdIssue(report, rtfRemarks,
            "Kunden tragen formatierte Bemerkungen (RTF); übernommen wurde der reine Text, Schrift und Auszeichnung entfallen");
        AddIdIssue(report, shortenedRemarks,
            $"Kunden tragen Bemerkungen mit mehr als {CustomerEntry.RemarksMaxLength} Zeichen; sie wurden gekürzt");
        AddIdIssue(report, shortenedCostCenters,
            $"Kunden tragen eine Kostenstelle mit mehr als {CustomerEntry.CostCenterMaxLength} Zeichen; sie wurde gekürzt");

        var licensesWithoutCustomer = licensesByCustomer.Keys.Where(id => !licenseCustomersUsed.Contains(id) && !alreadyImported.Contains(id)).Order().ToList();
        AddIdIssue(report, licensesWithoutCustomer,
            "Kunden mit Bewilligungen in tblCustomerLicense wurden nicht übernommen oder fehlen im Export; ihre Bewilligungen entfallen");

        AddUnusedColumnCounts(report, rows, legacyCompanyId);

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        await LinkEarlierPriceListsAsync(
            context, rows, pendingPriceLists, targets.PriceLists, tenantId, dryRun, priceListLinking, cancellationToken);
        AddPriceListIssues(report, rows, targets.PriceLists, priceListLinking);

        return report;
    }

    /// <summary>
    /// Trägt bei früher übernommenen Kunden die Preisliste nach, sobald es sie im neuen System gibt
    /// (Verweis auf die Maske «Artikelpreise»). Wurde der Kunde im neuen System seit der Übernahme
    /// geändert, bleibt er unberührt: Der Benutzer hat das Feld gesehen und vielleicht bewusst
    /// leer gelassen. Gespeichert wird in Stapeln, weil fast jeder Kunde eine Preisliste trägt.
    /// </summary>
    /// <param name="pending">Vor dem Hauptlauf gelesen: bereits übernommene Kunden mit altem Schlüssel und ohne Preisliste.</param>
    private static async Task LinkEarlierPriceListsAsync(
        CustomerDbContext context,
        IReadOnlyList<LegacyCustomerRow> rows,
        IReadOnlyList<PendingPriceList> pending,
        IReadOnlyDictionary<int, Guid> priceLists,
        Guid tenantId,
        bool dryRun,
        PriceListLinking linking,
        CancellationToken cancellationToken)
    {
        if (pending.Count == 0)
        {
            return;
        }

        var stamps = rows.ToDictionary(row => row.Id, row => row.Stamp);
        var toLink = new List<int>();
        foreach (var entry in pending)
        {
            stamps.TryGetValue(entry.CustomerLegacyId, out var stamp);
            if (!priceLists.ContainsKey(entry.PriceListLegacyId))
            {
                linking.NoteMissing(entry.PriceListLegacyId);
            }
            else if (!IsUntouchedSinceImport(entry.ModifiedBy, entry.ModifiedAt, stamp))
            {
                linking.NotAfterChange.Add(entry.CustomerLegacyId);
            }
            else
            {
                toLink.Add(entry.CustomerLegacyId);
            }
        }

        if (dryRun)
        {
            // Probelauf: zählen, was ein echter Lauf nachtrüge, ohne die Kunden zu laden.
            linking.LinkedEarlier += toLink.Count;
            return;
        }

        // Der Hauptlauf ist gespeichert; seine Kunden müssen nicht länger verfolgt werden.
        context.ChangeTracker.Clear();
        var customers = context.Set<CustomerEntry>();
        foreach (var batch in toLink.Order().Chunk(PriceListBatchSize))
        {
            var legacyIds = batch.ToList();
            var loaded = await customers
                .IgnoreQueryFilters()
                .AsTracking()
                .Where(customer => customer.TenantId == tenantId
                    && customer.LegacyId != null
                    && legacyIds.Contains(customer.LegacyId!.Value))
                .ToListAsync(cancellationToken);

            foreach (var customer in loaded)
            {
                // Die Domäne prüft noch einmal: nur mit altem Schlüssel und ohne eingetragene Preisliste.
                if (customer.PriceListLegacyId is { } legacyPriceListId
                    && priceLists.TryGetValue(legacyPriceListId, out var priceListId)
                    && customer.AdoptLegacyPriceList(priceListId))
                {
                    linking.LinkedEarlier++;
                }
            }

            await context.SaveChangesAsync(cancellationToken);
            context.ChangeTracker.Clear();
        }
    }

    /// <summary>Zählt, was mit den Verweisen auf Preislisten geschah; genannt werden nur Schlüssel des Altsystems.</summary>
    private static void AddPriceListIssues(
        ImportReport report,
        IReadOnlyList<LegacyCustomerRow> rows,
        IReadOnlyDictionary<int, Guid> priceLists,
        PriceListLinking linking)
    {
        var active = rows.Where(row => !row.IsDeleted).ToList();
        var withoutList = linking.Missing.Values.Sum();
        report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Preisliste: Von den {active.Count} nicht gelöschten Kunden des Exports tragen " +
            $"{active.Count(row => row.PriceListLegacyId > 0)} eine Preisliste (intPriceID). " +
            $"Verweis auf die Maske «Artikelpreise» (gelöschte Kunden mitgezählt): in diesem Lauf neu übernommen und zugeordnet " +
            $"{linking.LinkedNew}, bei bereits übernommenen Kunden nachgetragen {linking.LinkedEarlier}, im neuen System geändert " +
            $"und deshalb nicht nachgetragen {linking.NotAfterChange.Count}, ohne Preisliste im neuen System {withoutList}."));

        if (withoutList > 0 && priceLists.Count == 0)
        {
            report.Issues.Add(
                "Im neuen System gibt es keine übernommenen Preislisten; die Kunden behalten den Schlüssel des Altsystems. " +
                "Zuerst den Befehl «item-prices» ausführen, dann diesen Befehl wiederholen.");
        }
        else if (withoutList > 0)
        {
            var lists = linking.Missing.Select(entry => string.Create(CultureInfo.InvariantCulture, $"{entry.Key} × {entry.Value}"));
            report.Issues.Add(
                "Preislisten des Altsystems, die es im neuen System nicht gibt oder die gelöscht sind (intPriceID × Anzahl Kunden): " +
                string.Join(", ", lists) + ". Die Kunden behalten den Schlüssel; nach dem Befehl «item-prices» diesen Befehl wiederholen.");
        }

        AddIdIssue(report, linking.NotAfterChange,
            "bereits übernommene Kunden wurden im neuen System seit der Übernahme geändert; die Preisliste wurde nicht nachgetragen, " +
            "bitte in der Maske «Kunde» wählen");
    }

    /// <summary>
    /// Lädt die Datensätze des neuen Systems, auf die Kunden verweisen, nach ihrem Schlüssel des
    /// Altsystems; auch gelöschte, damit ein Verweis darauf nicht verloren geht.
    /// </summary>
    public static async Task<CustomerImportTargets> LoadTargetsAsync(
        AddressDbContext addressContext,
        CustomerDbContext customerContext,
        SystemAdminDbContext systemAdminContext,
        FinanceDbContext financeContext,
        ItemDbContext itemContext,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(addressContext);
        ArgumentNullException.ThrowIfNull(customerContext);
        ArgumentNullException.ThrowIfNull(systemAdminContext);
        ArgumentNullException.ThrowIfNull(financeContext);
        ArgumentNullException.ThrowIfNull(itemContext);

        var addresses = await addressContext.Set<AddressEntry>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(address => address.TenantId == tenantId && address.LegacyId != null)
            .Select(address => new { address.Id, LegacyId = address.LegacyId!.Value, address.Name, address.FirstName, address.Number })
            .ToListAsync(cancellationToken);

        var groups = await customerContext.Set<CustomerGroup>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(group => group.TenantId == tenantId && group.LegacyId != null)
            .Select(group => new { group.Id, LegacyId = group.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var departments = await systemAdminContext.Set<Department>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(department => department.TenantId == tenantId && department.LegacyId != null)
            .Select(department => new { department.Id, LegacyId = department.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var currencies = await financeContext.Currencies
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(currency => currency.TenantId == tenantId && currency.LegacyId != null)
            .Select(currency => new { currency.Id, LegacyId = currency.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var banks = await financeContext.Set<Bank>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(bank => bank.TenantId == tenantId && bank.LegacyId != null)
            .Select(bank => new { bank.Id, LegacyId = bank.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var priceLists = await LegacyPriceLists.LoadAsync(itemContext, tenantId, cancellationToken);

        return new CustomerImportTargets(
            addresses.ToDictionary(
                address => address.LegacyId,
                address => new CustomerAddressTarget(address.Id.Value, DisplayName(address.Name, address.FirstName), address.Number)),
            groups.ToDictionary(group => group.LegacyId, group => group.Id.Value),
            departments.ToDictionary(department => department.LegacyId, department => department.Id.Value),
            currencies.ToDictionary(currency => currency.LegacyId, currency => currency.Id.Value),
            banks.ToDictionary(bank => bank.LegacyId, bank => bank.Id.Value),
            priceLists);
    }

    /// <summary>Name und Vorname in einer Zeile, wie <c>AddressEntry.DisplayName</c>.</summary>
    private static string DisplayName(string name, string firstName) =>
        CustomerEntry.NormalizeName(firstName.Length == 0 ? name : name.Length == 0 ? firstName : $"{name} {firstName}");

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

    /// <summary>
    /// Zählt, wie viele Zeilen in den nicht übernommenen Spalten einen Wert tragen. Die Zahlen
    /// belegen, ob die Spalten gebraucht werden (Register der Abweichungen, Abschnitt D).
    /// </summary>
    private static void AddUnusedColumnCounts(ImportReport report, IReadOnlyList<LegacyCustomerRow> rows, int legacyCompanyId)
    {
        var active = rows.Where(row => !row.IsDeleted).ToList();
        var counts = new (string Column, int Count)[]
        {
            ("intUserID", active.Count(row => row.Unused.UserId > 0)),
            ("intBranch", active.Count(row => row.Unused.Branch > 0)),
            ("intCurrencyID3", active.Count(row => row.Unused.ThirdCurrencyId > 0)),
            ("intClassification", active.Count(row => row.Unused.Classification > 0)),
            ("IsSesamTransferred", active.Count(row => row.Unused.IsTransferFlagSet)),
            ("intAlternateCompanyID (weder 0 noch die eigene Firma)", active.Count(row => row.Unused.AlternateCompanyId > 0 && row.Unused.AlternateCompanyId != legacyCompanyId)),
            ("strBusiness", active.Count(row => row.Unused.IsBusinessFilled)),
            ("strContactPerson", active.Count(row => row.Unused.IsContactPersonFilled)),
        };

        report.Issues.Add(
            $"Nicht übernommene Spalten ohne Feld in der Maske, Anzahl der {active.Count} nicht gelöschten Kunden mit einem Wert: " +
            string.Join(", ", counts.Select(entry => string.Create(CultureInfo.InvariantCulture, $"{entry.Column} {entry.Count}"))) + ".");

        var languages = active
            .GroupBy(row => row.Unused.LanguageId)
            .OrderBy(group => group.Key)
            .Select(group => string.Create(CultureInfo.InvariantCulture, $"{group.Key} × {group.Count()}"));
        report.Issues.Add(
            "Nicht übernommene Sprache des Kunden (intLanguageID × Anzahl; die Sprache der Korrespondenz steht an der Adresse): " +
            string.Join(", ", languages) + ".");
    }

    /// <summary>
    /// Trägt bei einem früher übernommenen Kunden nach, was damals fehlte: Liefer- und
    /// Abholadresse (die Spalten kamen später dazu) und die Kundenadresse, wenn es sie inzwischen
    /// gibt. Gesetzte Felder bleiben stehen. Wurde der Kunde im neuen System seit der Übernahme
    /// geändert, bleibt er unberührt: Der Benutzer hat die Felder gesehen und vielleicht bewusst
    /// leer gelassen.
    /// </summary>
    private static void CompleteEarlier(
        CustomerEntry customer,
        LegacyCustomerRow row,
        CustomerImportTargets targets,
        LaterAdditions later,
        ImportReport report)
    {
        CustomerAddressTarget? Find(int legacyId, string column)
        {
            if (legacyId <= 0)
            {
                return null;
            }

            if (targets.Addresses.TryGetValue(legacyId, out var target))
            {
                return target;
            }

            // Bei gelöschten Kunden wird ein fehlender Verweis nicht bei jedem Lauf erneut gemeldet.
            if (!row.IsDeleted)
            {
                Note(later.Unknown, column, legacyId, row.Id);
            }

            return null;
        }

        var address = customer.AddressId is null ? Find(row.AddressLegacyId, "intAddrID") : null;
        var delivery = customer.DeliveryAddressId is null ? Find(row.DeliveryAddressLegacyId, "intDeliveryAddrID") : null;
        var pickup = customer.PickupAddressId is null ? Find(row.PickupAddressLegacyId, "intPickupAddrID") : null;
        if (address is null && delivery is null && pickup is null)
        {
            return;
        }

        if (!IsUntouchedSinceImport(customer, row.Stamp))
        {
            later.NotAfterChange.Add(row.Id);
            return;
        }

        try
        {
            if (delivery is not null || pickup is not null)
            {
                customer.Change(customer.ToData() with
                {
                    DeliveryAddressId = delivery?.Id ?? customer.DeliveryAddressId,
                    PickupAddressId = pickup?.Id ?? customer.PickupAddressId,
                });
            }

            if (address is not null)
            {
                customer.AssignAddress(address.Id, LimitName(address.Name), Math.Max(0, address.Number));
            }
        }
        catch (DomainException exception)
        {
            report.Failed++;
            report.Issues.Add($"Kunde {row.Id}: {exception.Message} Nichts nachgetragen.");
            return;
        }

        if (delivery is not null)
        {
            later.Delivery.Add(row.Id);
        }

        if (pickup is not null)
        {
            later.Pickup.Add(row.Id);
        }

        if (address is not null)
        {
            later.Address.Add(row.Id);
        }
    }

    /// <summary>
    /// Der Kunde trägt noch die Änderungs-Angaben der Übernahme: keine, die des Altsystems oder
    /// die eines früheren Laufs dieses Werkzeugs (wie bei der Übernahme der Vorlagen).
    /// </summary>
    private static bool IsUntouchedSinceImport(CustomerEntry customer, LegacyStamp stamp) =>
        IsUntouchedSinceImport(customer.ModifiedBy, customer.ModifiedAt, stamp);

    /// <summary>
    /// Dieselbe Prüfung auf den gespeicherten Änderungs-Angaben eines Kunden, ohne ihn zu laden.
    /// </summary>
    /// <param name="stamp">Audit-Angaben der Zeile im Export; <c>null</c>, wenn der Export den Kunden nicht (mehr) enthält.</param>
    private static bool IsUntouchedSinceImport(string? modifiedBy, DateTimeOffset? modifiedAt, LegacyStamp? stamp)
    {
        if (string.IsNullOrWhiteSpace(modifiedBy)
            || modifiedBy.StartsWith(LegacyJson.LegacyUserPrefix, StringComparison.Ordinal)
            || string.Equals(modifiedBy, ImportUser.Name, StringComparison.Ordinal))
        {
            return true;
        }

        // Ein Export mit Namen statt Ids (strUpdatedByName): unverändert ist der Kunde, wenn er
        // noch genau die Änderungs-Angaben des Altsystems trägt.
        return stamp?.UpdatedAt is not null
            && string.Equals(modifiedBy, Limit(stamp.UpdatedBy), StringComparison.Ordinal)
            && modifiedAt == ToOffset(stamp.UpdatedAt);
    }

    /// <summary>Zählt Liefer- und Abholadressen und nennt, was bei früher übernommenen Kunden nachgetragen wurde.</summary>
    private static void AddLaterAdditions(
        ImportReport report,
        IReadOnlyList<LegacyCustomerRow> rows,
        LaterAdditions later,
        List<int> withDelivery,
        List<int> withPickup)
    {
        var active = rows.Where(row => !row.IsDeleted).ToList();
        report.Issues.Add(string.Create(
            CultureInfo.InvariantCulture,
            $"Liefer- und Abholadresse: Von den {active.Count} nicht gelöschten Kunden des Exports tragen " +
            $"{active.Count(row => row.DeliveryAddressLegacyId > 0)} eine Lieferadresse (intDeliveryAddrID) und " +
            $"{active.Count(row => row.PickupAddressLegacyId > 0)} eine Abholadresse (intPickupAddrID). " +
            $"In diesem Lauf neu übernommen: {withDelivery.Count} mit Lieferadresse, {withPickup.Count} mit Abholadresse. " +
            $"Bei bereits übernommenen Kunden nachgetragen: {later.Delivery.Count} Lieferadressen, {later.Pickup.Count} Abholadressen, " +
            $"{later.Address.Count} Kundenadressen."));

        AddIdIssue(report, later.Delivery, "bereits übernommenen Kunden wurde die Lieferadresse (intDeliveryAddrID) nachgetragen");
        AddIdIssue(report, later.Pickup, "bereits übernommenen Kunden wurde die Abholadresse (intPickupAddrID) nachgetragen");
        AddIdIssue(report, later.Address, "bereits ohne Adresse übernommenen Kunden wurde die Kundenadresse (intAddrID) nachgetragen");
        AddIdIssue(report, later.NotAfterChange,
            "bereits übernommene Kunden wurden im neuen System seit der Übernahme geändert und blieben unberührt; " +
            "Liefer-, Abhol- oder Kundenadresse bitte in der Maske «Kunde» wählen");

        foreach (var (column, references) in later.Unknown)
        {
            foreach (var (legacyId, ids) in references)
            {
                report.Issues.Add(
                    $"{column} {legacyId}: Im neuen System gibt es keine Adresse mit diesem Schlüssel des Altsystems. " +
                    $"Bei bereits übernommenen Kunden nicht nachgetragen, sie bleiben ohne {AddressLabel(column)} (intCustomerID: {JoinIds(ids)}).");
            }
        }
    }

    private static string AddressLabel(string column) => column switch
    {
        "intDeliveryAddrID" => "Lieferadresse",
        "intPickupAddrID" => "Abholadresse",
        _ => "Kundenadresse",
    };

    /// <summary>Name einer Adresse, gekürzt auf die Länge der Kopie am Kunden.</summary>
    private static string LimitName(string name) =>
        name.Length > CustomerEntry.NameMaxLength ? name[..CustomerEntry.NameMaxLength].TrimEnd() : name;

    /// <summary>Was bei früher übernommenen Kunden nachgetragen wurde, mit den Schlüsseln des Altsystems.</summary>
    private sealed class LaterAdditions
    {
        public List<int> Delivery { get; } = [];

        public List<int> Pickup { get; } = [];

        public List<int> Address { get; } = [];

        /// <summary>Im neuen System seit der Übernahme geändert: unberührt gelassen.</summary>
        public List<int> NotAfterChange { get; } = [];

        /// <summary>Adressen, die es im neuen System nicht gibt: Spalte -> alter Schlüssel -> Kunden.</summary>
        public SortedDictionary<string, SortedDictionary<int, List<int>>> Unknown { get; } = new(StringComparer.Ordinal);
    }

    /// <summary>
    /// Ein bereits übernommener Kunde, der den Schlüssel der Preisliste führt, aber noch keinen
    /// Verweis trägt; mit seinen gespeicherten Änderungs-Angaben.
    /// </summary>
    /// <param name="CustomerLegacyId"><c>intCustomerID</c>.</param>
    /// <param name="PriceListLegacyId"><c>intPriceID</c>.</param>
    private sealed record PendingPriceList(int CustomerLegacyId, int PriceListLegacyId, string? ModifiedBy, DateTimeOffset? ModifiedAt);

    /// <summary>Was mit den Verweisen auf Preislisten geschah; nur Zahlen und Schlüssel des Altsystems.</summary>
    private sealed class PriceListLinking
    {
        /// <summary>In diesem Lauf neu übernommene Kunden, denen die Preisliste gleich zugeordnet wurde.</summary>
        public int LinkedNew { get; set; }

        /// <summary>Bereits übernommene Kunden, denen die Preisliste nachgetragen wurde.</summary>
        public int LinkedEarlier { get; set; }

        /// <summary>Bereits übernommene Kunden (<c>intCustomerID</c>), im neuen System geändert: unberührt gelassen.</summary>
        public List<int> NotAfterChange { get; } = [];

        /// <summary>Preislisten, die es im neuen System nicht gibt: <c>intPriceID</c> -> Anzahl Kunden.</summary>
        public SortedDictionary<int, int> Missing { get; } = new();

        public void NoteMissing(int legacyPriceListId)
        {
            Missing.TryGetValue(legacyPriceListId, out var count);
            Missing[legacyPriceListId] = count + 1;
        }
    }

    private static string CommandFor(string column) => column switch
    {
        "intAddrID" or "intInvoiceAddrID" => "den Befehl «addresses»",
        "intCustomerGroupID" => "den Befehl «customer-groups»",
        "intCompDepID" => "den Befehl «departments»",
        "intCurrencyID" or "intCurrencyID2" => "den Befehl «currencies»",
        "intBankID" => "den Befehl «banks»",
        _ => "die Übernahme der Stammdaten",
    };

    private static void Note(SortedDictionary<string, List<int>> target, string column, int customerId)
    {
        if (!target.TryGetValue(column, out var ids))
        {
            ids = [];
            target[column] = ids;
        }

        ids.Add(customerId);
    }

    private static void Note(SortedDictionary<string, SortedDictionary<int, List<int>>> target, string column, int legacyId, int customerId)
    {
        if (!target.TryGetValue(column, out var references))
        {
            references = new SortedDictionary<int, List<int>>();
            target[column] = references;
        }

        if (!references.TryGetValue(legacyId, out var ids))
        {
            ids = [];
            references[legacyId] = ids;
        }

        ids.Add(customerId);
    }

    private static void AddIdIssue(ImportReport report, IReadOnlyList<int> ids, string text)
    {
        if (ids.Count > 0)
        {
            report.Issues.Add($"{ids.Count} {text} (intCustomerID: {JoinIds(ids)}).");
        }
    }

    /// <summary>«Inaktiv ab» als Datum; der Leerwert des Altsystems (1.1.1900) gilt als leer.</summary>
    private static DateOnly? ToInactiveFrom(DateTime? value) =>
        value is { Year: > 1900 } date ? DateOnly.FromDateTime(date) : null;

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
