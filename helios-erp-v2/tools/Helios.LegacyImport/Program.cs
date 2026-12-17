using Helios.Modules.Warehouse.Infrastructure;
using Helios.Modules.Disposition.Infrastructure;
using Helios.Modules.Invoice.Infrastructure;
using Helios.Modules.Order.Infrastructure;
using Helios.Modules.Project.Infrastructure;
using Helios.Modules.Quotation.Infrastructure;
using Helios.Modules.Document.Infrastructure;
using Helios.Modules.Customer.Infrastructure;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.LegacyImport;
using Helios.Modules.Address.Infrastructure;
using Helios.Modules.Employee.Infrastructure;
using Helios.Modules.Finance.Infrastructure;
using Helios.Modules.Item.Infrastructure;
using Helios.Modules.SystemAdmin.Infrastructure;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

// Datenübernahme aus dem Altsystem XS:Dispo.
//
// Das Werkzeug liest KEINE Altdatenbank. Es verarbeitet JSON-Dateien, die vorher mit den
// nur lesenden Python-Scripts des Analyse-Projekts exportiert wurden, und schreibt in die
// neue PostgreSQL-Datenbank. Es ist wiederholbar: bereits übernommene Zeilen (erkannt am
// Schlüssel des Altsystems) werden übersprungen.
//
// Aufruf:
//   Helios.LegacyImport currencies --file <tblCurrency.json> --tenant <Guid>
//       [--settings <appsettings.json>] [--report [<bericht.json>]] [--dry-run]
//
//   Helios.LegacyImport identity --dir <Export-Ordner> --tenant <Guid> [--company <alte Firmen-Id, Vorgabe 1>]
//       [--settings <appsettings.json>] [--report [<bericht.json>]] [--dry-run]
//
//   identity übernimmt Firma, Benutzer, Rollen, Rechte und Firmenzuordnungen aus tblCompany.json,
//   xst_Language.json, tblUser.json, tblRole.json, tblUserCompany.json und xst_ContextAccess.json.
//   --tenant ist die Id der Firma im neuen System. Passwörter werden NICHT übernommen.
//
// --report ohne Dateiname legt den Bericht neben den Export-Ordner, in den Ordner «import»:
//   ...\output\export\tblCurrency.json  ->  ...\output\import\tblCurrency-report.json
//   ...\output\export                   ->  ...\output\import\identity-report.json
//
// Die Verbindungszeichenfolge kommt aus ConnectionStrings:Postgres (Datei aus --settings
// oder Umgebungsvariable ConnectionStrings__Postgres).

if (args.Length == 0 || args[0] is "-h" or "--help")
{
    Console.WriteLine("Aufruf:");
    Console.WriteLine("  Helios.LegacyImport currencies --file <json> --tenant <guid> [--settings <json>] [--report [<json>]] [--dry-run]");
    Console.WriteLine("  Helios.LegacyImport identity --dir <ordner> --tenant <guid> [--company <alte Firmen-Id, Vorgabe 1>] [--settings <json>] [--report [<json>]] [--dry-run]");
    Console.WriteLine("  Helios.LegacyImport types|vat|banks|item-categories|salutations|notices|replacements|countries|item-groups|resource-functions|filter-terms|companies|departments|ledger-accounts|customer-groups|text-blocks|contracts|mail-texts|approval-limits|agencies|text-documents|calculation-templates|project-checklists|templates|items|vehicles|addresses|agency-employees|agency-vehicles|employees|customers|item-prices|offers|offer-positions|offer-calculations|dossiers|dossier-steps|dossier-links|orders|order-tasks|order-positions|order-task-addresses|order-task-requirements|order-task-assignments|order-carriers|order-claims|order-number-counters|agency-orders|order-links|order-task-reports|order-position-reports|order-report-links|invoices|invoice-number-counter|rent-accounts|rent-journal|rent-history-counter|rent-links|rent-period-check|warehouse-locations|warehouse-stock|warehouse-movements|warehouse-inventories|customer-goods --dir <ordner> --tenant <guid> [--settings <json>] [--report [<json>]] [--dry-run]");
    Console.WriteLine("  offers zusätzlich: [--from-year <jahr>] [--texts-from-year <jahr>]");
    Console.WriteLine("  invoices zusätzlich: [--from-year <jahr, Vorgabe 2020>] [--rebuild] [--advance-accounts <konto,konto>] [--orphan-details <datei.csv>] (je Periode ohne Position: Ergebnis, Zeile, Grund)");
    Console.WriteLine("  rent-period-check zusätzlich: [--details <datei.csv>] (je Periode und je Position, nur Schlüssel, Daten und Mengen)");
    Console.WriteLine("  warehouse-movements zusätzlich: [--from-year <jahr, Vorgabe 2020>]");
    Console.WriteLine("  Helios.LegacyImport wms-clients|wms-items|wms-pictures|wms-locations|wms-stock|serial-numbers|wms-serials|wms-orders|wms-pricing|wms-history|wms-check|wms-scanner-users|wms-barcode-rules|wms-scan-drafts-check|xslager-desk-check --dir <ordner> --tenant <guid> [--department-number <nr, 301>] [--branch-number <nr, 3>] [--from-year <jahr, 2020>] [--create-missing] [--with-lines] [--settings <json>] [--report [<json>]] [--dry-run]");
    Console.WriteLine("  Helios.LegacyImport wms-align --dir <ordner> --tenant <guid> [--client <guid>] [--selection <json>] [--accept-proposal] [--report [<json>]] [--dry-run]");
    Console.WriteLine("  Helios.LegacyImport xslager-desk-rights --dir <ordner> --tenant <guid> [--settings <json>] [--report [<json>]] (nur Bericht, schreibt nie)");
    Console.WriteLine("  Helios.LegacyImport portal-access|portal-accounts|portal-addresses|portal-settings --dir <ordner> --tenant <guid> [--report [<json>]] [--dry-run] (nach countries und wms-clients, in dieser Reihenfolge; ohne Passwörter, sendet keine Mails)");
    return 1;
}

// Übernahmen einzelner Masken: Befehl -> Ablauf. Jede liest ihre JSON-Dateien aus --dir,
// gibt Zusammenfassung und Bericht selbst aus und liefert den Rückgabewert.
var tableImports = new Dictionary<string, (string ReportFile, Func<IServiceProvider, string, Guid, bool, string?, CancellationToken, Task<int>> Run)>
{
    [TypeMasterImport.Command] = ("types-report.json", TypeMasterImport.RunAsync),
    [VatImport.Command] = ("tblVAT-report.json", VatImport.RunAsync),
    [BankImport.Command] = ("tblBank-report.json", BankImport.RunAsync),
    [ItemCategoryImport.Command] = ("item-categories-report.json", ItemCategoryImport.RunAsync),
    [SalutationImport.Command] = ("salutations-report.json", SalutationImport.RunAsync),
    [NoticeImport.Command] = ("notices-report.json", NoticeImport.RunAsync),
    [ReplacementImport.Command] = ("replacements-report.json", ReplacementImport.RunAsync),
    [CountryImport.Command] = ("countries-report.json", CountryImport.RunAsync),
    [ItemGroupImport.Command] = ("item-groups-report.json", ItemGroupImport.RunAsync),
    [ResourceFunctionImport.Command] = ("resource-functions-report.json", ResourceFunctionImport.RunAsync),
    [FilterTermImport.Command] = ("filter-terms-report.json", FilterTermImport.RunAsync),
    [CompanyImport.Command] = ("companies-report.json", CompanyImport.RunAsync),
    [DepartmentImport.Command] = ("departments-report.json", DepartmentImport.RunAsync),
    [LedgerAccountImport.Command] = ("ledger-accounts-report.json", LedgerAccountImport.RunAsync),
    [CustomerGroupImport.Command] = ("customer-groups-report.json", CustomerGroupImport.RunAsync),
    [TextBlockImport.Command] = ("text-blocks-report.json", TextBlockImport.RunAsync),
    [ContractImport.Command] = ("contracts-report.json", ContractImport.RunAsync),
    [MailTextImport.Command] = ("mail-texts-report.json", MailTextImport.RunAsync),
    [ApprovalLimitImport.Command] = ("approval-limits-report.json", ApprovalLimitImport.RunAsync),
    [AgencyImport.Command] = ("agencies-report.json", AgencyImport.RunAsync),
    [TextDocumentImport.Command] = ("text-documents-report.json", TextDocumentImport.RunAsync),
    [CalculationTemplateImport.Command] = ("calculation-templates-report.json", CalculationTemplateImport.RunAsync),
    [ProjectChecklistImport.Command] = ("project-checklists-report.json", ProjectChecklistImport.RunAsync),
    [TemplateImport.Command] = ("templates-report.json", TemplateImport.RunAsync),
    [ItemImport.Command] = ("items-report.json", ItemImport.RunAsync),
    [VehicleImport.Command] = ("vehicles-report.json", VehicleImport.RunAsync),
    [AddressImport.Command] = ("addresses-report.json", AddressImport.RunAsync),
    [AgencyEmployeeImport.Command] = ("agency-employees-report.json", AgencyEmployeeImport.RunAsync),
    [AgencyVehicleImport.Command] = ("agency-vehicles-report.json", AgencyVehicleImport.RunAsync),
    [EmployeeImport.Command] = ("employees-report.json", EmployeeImport.RunAsync),
    [CustomerImport.Command] = ("customers-report.json", CustomerImport.RunAsync),
    [ItemPriceImport.Command] = ("item-prices-report.json", ItemPriceImport.RunAsync),
    [OfferImport.Command] = ("offers-report.json", (sp, dir, tenant, dry, rep, ct) => OfferImport.RunAsync(sp, dir, tenant, dry, rep, args, ct)),
    [OfferPositionImport.Command] = ("offer-positions-report.json", OfferPositionImport.RunAsync),
    [OfferCalculationImport.Command] = ("offer-calculations-report.json", OfferCalculationImport.RunAsync),
    [DossierImport.Command] = ("dossiers-report.json", DossierImport.RunAsync),
    [DossierStepImport.Command] = ("dossier-steps-report.json", DossierStepImport.RunAsync),
    [DossierLinkImport.Command] = ("dossier-links-report.json", DossierLinkImport.RunAsync),
    [OrderImport.Command] = ("orders-report.json", OrderImport.RunAsync),
    [OrderTaskImport.Command] = ("order-tasks-report.json", OrderTaskImport.RunAsync),
    [OrderPositionImport.Command] = ("order-positions-report.json", OrderPositionImport.RunAsync),
    [OrderTaskAddressImport.Command] = ("order-task-addresses-report.json", OrderTaskAddressImport.RunAsync),
    [OrderTaskRequirementImport.Command] = ("order-task-requirements-report.json", OrderTaskRequirementImport.RunAsync),
    [OrderTaskAssignmentImport.Command] = ("order-task-assignments-report.json", OrderTaskAssignmentImport.RunAsync),
    [OrderCarrierImport.Command] = ("order-carriers-report.json", OrderCarrierImport.RunAsync),
    [OrderClaimImport.Command] = ("order-claims-report.json", OrderClaimImport.RunAsync),
    [OrderNumberCounterImport.Command] = ("order-number-counters-report.json", OrderNumberCounterImport.RunAsync),
    [AgencyOrderImport.Command] = ("agency-orders-report.json", AgencyOrderImport.RunAsync),
    [OrderLinkImport.Command] = ("order-links-report.json", OrderLinkImport.RunAsync),
    [OrderTaskReportImport.Command] = ("order-task-reports-report.json", OrderTaskReportImport.RunAsync),
    [OrderPositionReportImport.Command] = ("order-position-reports-report.json", OrderPositionReportImport.RunAsync),
    [OrderReportLinkImport.Command] = ("order-report-links-report.json", OrderReportLinkImport.RunAsync),
    [InvoiceImport.Command] = ("invoices-report.json", (sp, dir, tenant, dry, rep, ct) => InvoiceImport.RunAsync(sp, dir, tenant, dry, rep, args, ct)),
    [InvoiceNumberCounterImport.Command] = ("invoice-number-counter-report.json", InvoiceNumberCounterImport.RunAsync),
    [RentAccountImport.Command] = ("rent-accounts-report.json", RentAccountImport.RunAsync),
    [RentJournalImport.Command] = ("rent-journal-report.json", RentJournalImport.RunAsync),
    [RentHistoryCounterImport.Command] = ("rent-history-counter-report.json", RentHistoryCounterImport.RunAsync),
    [RentLinkImport.Command] = ("rent-links-report.json", RentLinkImport.RunAsync),
    [RentPeriodCheck.Command] = ("rent-period-check-report.json", (sp, dir, tenant, dry, rep, ct) => RentPeriodCheck.RunAsync(sp, dir, tenant, dry, rep, args, ct)),
    [WarehouseLocationImport.Command] = ("warehouse-locations-report.json", WarehouseLocationImport.RunAsync),
    [WarehouseStockImport.Command] = ("warehouse-stock-report.json", WarehouseStockImport.RunAsync),
    [WarehouseMovementImport.Command] = ("warehouse-movements-report.json", (sp, dir, tenant, dry, rep, ct) => WarehouseMovementImport.RunAsync(sp, dir, tenant, dry, rep, args, ct)),
    [WarehouseInventoryImport.Command] = ("warehouse-inventories-report.json", WarehouseInventoryImport.RunAsync),
    [CustomerGoodsImport.Command] = ("customer-goods-report.json", CustomerGoodsImport.RunAsync),
    // WMS-Welle W5 (WU): Übernahme aus dem alten WMS, Reihenfolge nach Entwurf 7.
    [WmsClientImport.Command] = ("wms-clients-report.json", (sp, dir, tenant, dry, rep, ct) => WmsClientImport.RunAsync(sp, dir, tenant, dry, rep, args, ct)),
    [WmsItemImport.Command] = ("wms-items-report.json", WmsItemImport.RunAsync),
    [WmsPictureImport.Command] = ("wms-pictures-report.json", WmsPictureImport.RunAsync),
    [WmsLocationImport.Command] = ("wms-locations-report.json", (sp, dir, tenant, dry, rep, ct) => WmsLocationImport.RunAsync(sp, dir, tenant, dry, rep, args, ct)),
    [WmsStockImport.Command] = ("wms-stock-report.json", WmsStockImport.RunAsync),
    [SerialNumberImport.Command] = ("serial-numbers-report.json", (sp, dir, tenant, dry, rep, ct) => SerialNumberImport.RunAsync(sp, dir, tenant, dry, rep, args, ct)),
    [WmsSerialImport.Command] = ("wms-serials-report.json", WmsSerialImport.RunAsync),
    [WmsOrderImport.Command] = ("wms-orders-report.json", (sp, dir, tenant, dry, rep, ct) => WmsOrderImport.RunAsync(sp, dir, tenant, dry, rep, args, ct)),
    [WmsPricingImport.Command] = ("wms-pricing-report.json", WmsPricingImport.RunAsync),
    [WmsHistoryImport.Command] = ("wms-history-report.json", (sp, dir, tenant, dry, rep, ct) => WmsHistoryImport.RunAsync(sp, dir, tenant, dry, rep, args, ct)),
    [WmsCheck.Command] = ("wms-check-report.json", WmsCheck.RunAsync),
    // WMS-Welle W6: Abgleich nach dem Bestand (WN, C-097), Prüfläufe der Masken (OL, OW), Scanner (S5), Kundenportal (WP6).
    [WmsAlign.Command] = ("wms-align-report.json", (sp, dir, tenant, dry, rep, ct) => WmsAlign.RunAsync(sp, dir, tenant, dry, rep, args, ct)),
    [XsLagerDeskCheck.Command] = ("xslager-desk-check-report.json", XsLagerDeskCheck.RunAsync),
    [XsLagerDeskRights.Command] = ("xslager-desk-rights-report.json", XsLagerDeskRights.RunAsync),
    [WmsScannerUserCheck.Command] = ("wms-scanner-users-report.json", WmsScannerUserCheck.RunAsync),
    [WmsBarcodeRuleImport.Command] = ("wms-barcode-rules-report.json", WmsBarcodeRuleImport.RunAsync),
    [WmsScanDraftCheck.Command] = ("wms-scan-drafts-check-report.json", WmsScanDraftCheck.RunAsync),
    // Übernahme des Kundenportals, nach countries und wms-clients in dieser Reihenfolge (Entwurf «Kundenportal» 7.4).
    [PortalAccessImport.Command] = ("portal-access-report.json", PortalAccessImport.RunAsync),
    [PortalAccountImport.Command] = ("portal-accounts-report.json", PortalAccountImport.RunAsync),
    [PortalAddressImport.Command] = ("portal-addresses-report.json", PortalAddressImport.RunAsync),
    [PortalSettingsImport.Command] = ("portal-settings-report.json", PortalSettingsImport.RunAsync),
};

var command = args[0];
var isTableImport = tableImports.ContainsKey(command);
if (!isTableImport && command is not ("currencies" or "identity"))
{
    Console.Error.WriteLine($"Unbekannter Befehl '{command}'.");
    return 1;
}

var tenantId = Guid.Parse(Option("--tenant") ?? throw new ArgumentException("--tenant fehlt."));
var dryRun = args.Contains("--dry-run");
var file = command == "currencies" ? Option("--file") ?? throw new ArgumentException("--file fehlt.") : null;
var directory = command == "identity" || isTableImport ? Option("--dir") ?? throw new ArgumentException("--dir fehlt.") : null;
var legacyCompanyId = int.Parse(Option("--company") ?? "1", CultureInfo.InvariantCulture);

var configuration = new ConfigurationBuilder();
if (Option("--settings") is { } settings)
{
    configuration.AddJsonFile(Path.GetFullPath(settings), optional: false);
}

configuration.AddEnvironmentVariables();
var connectionString = configuration.Build().GetConnectionString("Postgres")
    ?? throw new InvalidOperationException("ConnectionStrings:Postgres ist nicht konfiguriert.");

var services = new ServiceCollection();
services.AddLogging(logging => logging.AddSimpleConsole(console => console.SingleLine = true).SetMinimumLevel(LogLevel.Warning));
services.AddSingleton<ICurrentUser>(new ImportUser(tenantId));
services.AddSharedInfrastructure();
services.AddFinanceInfrastructure(connectionString);
services.AddSystemAdminInfrastructure(connectionString);
services.AddItemInfrastructure(connectionString);
services.AddAddressInfrastructure(connectionString);
services.AddEmployeeInfrastructure(connectionString);
services.AddWarehouseInfrastructure(connectionString);
services.AddDispositionInfrastructure(connectionString);
services.AddInvoiceInfrastructure(connectionString);
services.AddOrderInfrastructure(connectionString);
services.AddProjectInfrastructure(connectionString);
services.AddQuotationInfrastructure(connectionString);
services.AddDocumentInfrastructure(connectionString);
services.AddCustomerInfrastructure(connectionString);
services.AddScoped<CurrencyImporter>();
services.AddScoped<IdentityImporter>();

// wms-orders --create-missing liest Helios:Warehouse:Wms:MonthDossierName (Name1 des Monatsdossiers, WR-55) wie der Host.
services.AddSingleton<IConfiguration>(configuration.Build());
services.UseHostWmsSettings(configuration.Build()); // xslager-desk-check: L05 wie der Host (C-097)

await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();

if (isTableImport)
{
    var (reportFile, run) = tableImports[command];
    var exportDirectory = Path.GetFullPath(directory!);
    return await run(scope.ServiceProvider, exportDirectory, tenantId, dryRun, ReportPathFor(exportDirectory, reportFile), CancellationToken.None);
}

ImportOutcome outcome;
try
{
    outcome = command == "identity"
        ? await RunIdentityAsync(directory!)
        : await RunCurrenciesAsync(file!);
}
catch (InvalidDataException exception)
{
    // Abbruch, bevor etwas gespeichert wurde: Datei fehlt, Passwort-Spalte im Export, Firma fehlt usw.
    Console.Error.WriteLine("Abbruch: " + exception.Message);
    return 1;
}

Console.WriteLine(outcome.Summary);
foreach (var issue in outcome.Issues)
{
    Console.WriteLine("  ! " + issue);
}

if (outcome.ReportPath is { } reportPath)
{
    var jsonOptions = new JsonSerializerOptions
    {
        WriteIndented = true,

        // Umlaute lesbar statt als ü; der Bericht wird von Menschen geprüft.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(reportPath))!);
    await File.WriteAllTextAsync(reportPath, JsonSerializer.Serialize(outcome.Report, jsonOptions));
    Console.WriteLine($"Bericht: {Path.GetFullPath(reportPath)}");
}

return outcome.Failed > 0 ? 2 : 0;

async Task<ImportOutcome> RunCurrenciesAsync(string sourceFile)
{
    var rows = LegacyCurrencyRow.ReadFile(sourceFile);
    var result = await scope.ServiceProvider.GetRequiredService<CurrencyImporter>().RunAsync(rows, tenantId, dryRun);
    return new ImportOutcome(
        result,
        result.Summary(),
        result.Issues,
        result.Failed,
        ReportPathFor(Path.GetDirectoryName(Path.GetFullPath(sourceFile))!, $"{result.Table}-report.json"));
}

async Task<ImportOutcome> RunIdentityAsync(string sourceDirectory)
{
    var data = LegacyIdentityData.ReadDirectory(sourceDirectory);
    var result = await scope.ServiceProvider.GetRequiredService<IdentityImporter>().RunAsync(data, tenantId, legacyCompanyId, dryRun);
    return new ImportOutcome(
        result,
        result.Summary(),
        result.Issues,
        result.Failed,
        ReportPathFor(Path.GetFullPath(sourceDirectory), "identity-report.json"));
}

string? Option(string name)
{
    var index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}

// --report <Datei> schreibt genau dorthin. --report allein (am Ende oder vor der nächsten Option)
// legt den Bericht in den Ordner «import» neben dem Ordner der Quelldaten.
string? ReportPathFor(string sourceDirectory, string fileName)
{
    var index = Array.IndexOf(args, "--report");
    if (index < 0)
    {
        return null;
    }

    if (index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
    {
        return args[index + 1];
    }

    var source = Path.TrimEndingDirectorySeparator(sourceDirectory);
    return Path.Combine(Path.GetDirectoryName(source) ?? source, "import", fileName);
}

/// <summary>Was ein Befehl dem Hauptprogramm zurückgibt: Bericht, Konsolentext und Fehlerzahl.</summary>
internal sealed record ImportOutcome(object Report, string Summary, IReadOnlyList<string> Issues, int Failed, string? ReportPath);
