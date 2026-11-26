using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Employee.Domain.Functions;
using Helios.Modules.Employee.Infrastructure.Persistence;
using Helios.Modules.Finance.Domain.LedgerAccounts;
using Helios.Modules.Finance.Domain.Vat;
using Helios.Modules.Finance.Infrastructure.Persistence;
using Helios.Modules.Item.Domain.Categories;
using Helios.Modules.Item.Domain.Groups;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Domain.Types;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>Eine Zeile aus <c>tblItem</c>, wie sie <c>exports/items.tblItem.sql</c> liefert.</summary>
/// <remarks>Verweise sind Schlüssel des Altsystems; leer, 0 und negative Werte gelten als «kein Verweis».</remarks>
public sealed record LegacyItemRow
{
    public required int Id { get; init; }

    public int GroupId { get; init; }

    public int CategoryId { get; init; }

    public string? Number { get; init; }

    public string? Number1 { get; init; }

    public string? Number2 { get; init; }

    public string? Number3 { get; init; }

    public string? Number4 { get; init; }

    public string? NameDe { get; init; }

    public string? NameDefault { get; init; }

    public string? NameEn { get; init; }

    public string? NameFr { get; init; }

    public string? NameIt { get; init; }

    public string? TextDe { get; init; }

    public string? TextDefault { get; init; }

    public string? TextEn { get; init; }

    public string? TextFr { get; init; }

    public string? TextIt { get; init; }

    public int Unit { get; init; }

    public string? ManufacturerName { get; init; }

    public int ManufacturerId { get; init; }

    public decimal PurchasePrice { get; init; }

    public decimal ValuePrice { get; init; }

    public decimal Volume { get; init; }

    public decimal MinQuantity { get; init; }

    public decimal QuantityOnPallet { get; init; }

    public int LedgerId1 { get; init; }

    public int LedgerId2 { get; init; }

    public int VatId1 { get; init; }

    public int VatId2 { get; init; }

    public int FunctionId1 { get; init; }

    public int FunctionId2 { get; init; }

    public int DepartmentId { get; init; }

    public bool IsMultiQty { get; init; }

    public bool IsDiscountAllowed { get; init; }

    public bool IsDummyItem { get; init; }

    public bool IsSerialNo { get; init; }

    public bool IsActive { get; init; }

    public bool IsCalculateFlat { get; init; }

    public bool IsWarehouseBox { get; init; }

    /// <summary>
    /// Eine der Spalten, die das neue System nicht führt, trägt einen Wert: Gewicht, Bestellpunkt,
    /// Losgrösse, optimale Bestellmenge, maximale Bestellmenge, Rückstand, Wiederbeschaffungszeit,
    /// Lieferant oder Modell.
    /// </summary>
    public bool HasUnusedValues { get; init; }

    /// <summary>Eine der Bestandsspalten (Gesamt-, Kunden-, reservierte Menge) trägt einen Wert.</summary>
    public bool HasStock { get; init; }

    public int CompanyId { get; init; }

    public bool IsDeleted { get; init; }

    public required LegacyStamp Stamp { get; init; }

    public static IReadOnlyList<LegacyItemRow> ReadFile(string path)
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

    private static LegacyItemRow Parse(JsonElement row) =>
        new()
        {
            Id = LegacyJson.ReadRequiredInt(row, "intItemID"),
            GroupId = LegacyJson.ReadInt(row, "intItemGrpID") ?? 0,
            CategoryId = LegacyJson.ReadInt(row, "intItemCatID") ?? 0,
            Number = LegacyJson.ReadText(row, "strItemNo"),
            Number1 = LegacyJson.ReadText(row, "strItemNo1"),
            Number2 = LegacyJson.ReadText(row, "strItemNo2"),
            Number3 = LegacyJson.ReadText(row, "strItemNo3"),
            Number4 = LegacyJson.ReadText(row, "strItemNo4"),
            NameDe = LegacyJson.ReadText(row, "strNameDe"),
            NameDefault = LegacyJson.ReadText(row, "strNameDefault"),
            NameEn = LegacyJson.ReadText(row, "strNameEn"),
            NameFr = LegacyJson.ReadText(row, "strNameFr"),
            NameIt = LegacyJson.ReadText(row, "strNameIt"),
            TextDe = LegacyJson.ReadText(row, "strTextDe"),
            TextDefault = LegacyJson.ReadText(row, "strTextDefault"),
            TextEn = LegacyJson.ReadText(row, "strTextEn"),
            TextFr = LegacyJson.ReadText(row, "strTextFr"),
            TextIt = LegacyJson.ReadText(row, "strTextIt"),
            Unit = LegacyJson.ReadInt(row, "intUnit") ?? 0,
            ManufacturerName = LegacyJson.ReadText(row, "strManufacturerName"),
            ManufacturerId = LegacyJson.ReadInt(row, "intManufacturerID") ?? 0,
            PurchasePrice = ReadDecimal(row, "decPurchasePrice"),
            ValuePrice = ReadDecimal(row, "decValuePrice"),
            Volume = ReadDecimal(row, "decVolume"),
            MinQuantity = ReadDecimal(row, "decMinQty"),
            QuantityOnPallet = ReadDecimal(row, "decQtyOnPalette"),
            LedgerId1 = LegacyJson.ReadInt(row, "intLedgerID1") ?? 0,
            LedgerId2 = LegacyJson.ReadInt(row, "intLedgerID2") ?? 0,
            VatId1 = LegacyJson.ReadInt(row, "intVATID1") ?? 0,
            VatId2 = LegacyJson.ReadInt(row, "intVATID2") ?? 0,
            FunctionId1 = LegacyJson.ReadInt(row, "intFunctionID1") ?? 0,
            FunctionId2 = LegacyJson.ReadInt(row, "intFunctionID2") ?? 0,
            DepartmentId = LegacyJson.ReadInt(row, "intCompDepID") ?? 0,
            IsMultiQty = LegacyJson.ReadFlag(row, "IsMultiQty"),
            IsDiscountAllowed = LegacyJson.ReadFlag(row, "IsDiscountAllowed"),
            IsDummyItem = LegacyJson.ReadFlag(row, "IsDummyItem"),
            IsSerialNo = LegacyJson.ReadFlag(row, "IsSerialNo"),
            IsActive = LegacyJson.ReadFlag(row, "IsActive"),
            IsCalculateFlat = LegacyJson.ReadFlag(row, "IsCalculateFlat"),
            IsWarehouseBox = LegacyJson.ReadFlag(row, "IsWarehouseBox"),
            HasUnusedValues =
                ReadDecimal(row, "decWeight") != 0m
                || ReadDecimal(row, "decOrderPoint") != 0m
                || ReadDecimal(row, "decLotQty") != 0m
                || ReadDecimal(row, "decOptiOrderQty") != 0m
                || ReadDecimal(row, "decMaxOrderMinQty") != 0m
                || ReadDecimal(row, "decQtyBackOrder") != 0m
                || ReadDecimal(row, "intReplacementTime") != 0m
                || (LegacyJson.ReadInt(row, "intSupplierID") ?? 0) > 0
                || (LegacyJson.ReadInt(row, "intModelID") ?? 0) > 0,
            HasStock =
                ReadDecimal(row, "decQtyTotal") != 0m
                || ReadDecimal(row, "decQtyAtCustomer") != 0m
                || ReadDecimal(row, "decQtyReserved") != 0m,
            CompanyId = LegacyJson.ReadInt(row, "intCompanyID") ?? 0,
            IsDeleted = LegacyJson.ReadIsDeleted(row),
            Stamp = LegacyJson.ReadStamp(row),
        };

    /// <summary>Liest eine Dezimalzahl, die als Zahl oder als Text exportiert wurde; leer gilt als 0.</summary>
    private static decimal ReadDecimal(JsonElement row, string name)
    {
        if (!row.TryGetProperty(name, out var value))
        {
            return 0m;
        }

        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                return value.TryGetDecimal(out var number)
                    ? number
                    : throw new FormatException($"{name} ist keine Dezimalzahl.");

            case JsonValueKind.String:
                var text = (value.GetString() ?? string.Empty).Trim();
                if (text.Length == 0)
                {
                    return 0m;
                }

                return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed
                    : throw new FormatException($"{name} ist keine Dezimalzahl.");

            default:
                return 0m;
        }
    }
}

/// <summary>Die Schlüssel des neuen Systems je Schlüssel des Altsystems, für alle Verweise eines Artikels.</summary>
/// <param name="UnitNumbers">
/// Nummern der aktiven Werte des Typs «Mengeneinheit» im neuen System; <c>null</c>, wenn es den
/// Typ dort (noch) nicht gibt.
/// </param>
public sealed record ItemImportReferences(
    IReadOnlyDictionary<int, ItemGroupId> Groups,
    IReadOnlyDictionary<int, ItemCategoryId> Categories,
    IReadOnlyDictionary<int, Guid> LedgerAccounts,
    IReadOnlyDictionary<int, Guid> VatCodes,
    IReadOnlyDictionary<int, Guid> Functions,
    IReadOnlyDictionary<int, Guid> Departments,
    IReadOnlySet<int>? UnitNumbers);

/// <summary>
/// Übernimmt Artikel aus <c>tblItem</c> (Befehl <c>items</c>).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Gelesen wird <c>&lt;Export-Ordner&gt;/tblItem.json</c>, nie eine Datenbank des Altsystems.</item>
/// <item>
/// Wiederholbar: bereits übernommene Zeilen (erkannt an <c>intItemID</c>) werden übersprungen.
/// Einzige Ausnahme sind die Texte in Englisch, Französisch und Italienisch (Entscheid C-025):
/// Sie werden bereits übernommenen Artikeln nachgetragen, solange der Artikel im neuen System
/// seit der Übernahme nicht geändert wurde. Im neuen System geänderte Artikel bleiben unberührt;
/// der Bericht nennt sie, wenn ihre Texte von denen des Altsystems abweichen.
/// </item>
/// <item>
/// Enthält der Export Artikel mehrerer Firmen, gilt die Firma, deren Schlüssel des Altsystems
/// an der Firma des Mandanten steht (Befehl «identity»), sonst Firma 1.
/// </item>
/// <item>
/// Vorher auszuführen: «types», «item-groups», «item-categories», «ledger-accounts», «vat»,
/// «resource-functions» und «departments». Ein Verweis, zu dem es im neuen System keinen
/// Datensatz mit diesem Schlüssel des Altsystems gibt, wird leer übernommen; der Bericht nennt
/// die betroffenen Artikel.
/// </item>
/// <item>
/// Bezeichnung und Beschreibung auf Deutsch: der deutsche Text, sonst der Text in der
/// Standardsprache der Firma (wie <c>udf_SYST_GetOneText</c> mit Arbeitssprache Deutsch). Englisch,
/// Französisch und Italienisch: der Text der Sprache, wenn er gesetzt ist und vom deutschen
/// abweicht; sonst bleibt die Sprache leer und es gilt beim Lesen der deutsche Text. Formatierte
/// Texte (RTF) werden reiner Text; der Bericht nennt die betroffenen Zeilen.
/// </item>
/// <item>Der Hersteller wird als Name übernommen (<c>tblItemManufacturer.strCompany</c>).</item>
/// <item>
/// Nicht übernommen werden die Bestände (sie gehören zum Lager) und die im Altsystem nie
/// gepflegten Spalten (Gewicht, Bestellpunkt, Losgrösse, Bestellmengen, Rückstand,
/// Wiederbeschaffungszeit, Lieferant, Modell); der Bericht nennt, wo sie Werte tragen.
/// </item>
/// <item>Gelöschte Zeilen (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen.</item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, ohne Inhalte.</item>
/// </list>
/// </remarks>
public static class ItemImport
{
    public const string Command = "items";

    /// <summary>Datei im Export-Ordner, die das Export-Script liefert.</summary>
    public const string SourceFileName = "tblItem.json";

    /// <summary>Gruppenschlüssel des Typs «Mengeneinheit» in der Maske «Typen».</summary>
    public const int UnitTypeKey = 1072;

    /// <summary>Firma des Altsystems, die gilt, wenn der Mandant mit keiner verknüpft ist.</summary>
    public const int DefaultLegacyCompanyId = 1;

    private const string Table = "tblItem";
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

            IReadOnlyList<LegacyItemRow> rows;
            try
            {
                rows = LegacyItemRow.ReadFile(sourceFile);
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"'{sourceFile}' ist kein gültiges JSON: {exception.Message}", exception);
            }

            var context = services.GetRequiredService<ItemDbContext>();
            var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();
            var finance = services.GetRequiredService<FinanceDbContext>();
            var employee = services.GetRequiredService<EmployeeDbContext>();

            var legacyCompanyId = await FindLegacyCompanyIdAsync(systemAdmin, tenantId, cancellationToken);
            var references = await FindReferencesAsync(context, systemAdmin, finance, employee, tenantId, cancellationToken);

            report = await ImportAsync(context, rows, tenantId, legacyCompanyId, references, dryRun, cancellationToken);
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
    /// <param name="legacyCompanyId">
    /// Firma des Altsystems, deren Artikel übernommen werden, wenn der Export mehrere Firmen enthält.
    /// </param>
    public static async Task<ImportReport> ImportAsync(
        ItemDbContext context,
        IReadOnlyList<LegacyItemRow> rows,
        Guid tenantId,
        int legacyCompanyId,
        ItemImportReferences references,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(references);

        var duplicateIds = rows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicateIds.Count > 0)
        {
            throw new InvalidDataException($"Der Export enthält intItemID mehrfach: {JoinIds(duplicateIds)}.");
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
                $"Der Export enthält Artikel mehrerer Firmen des Altsystems (intCompanyID: {JoinIds(companies)}). " +
                $"Übernommen wird nur intCompanyID {legacyCompanyId}; {otherCompanies} Zeilen anderer Firmen wurden nicht berücksichtigt.");
        }

        var items = context.Set<ItemDefinition>();

        // Bereits übernommene Artikel werden geladen (auch gelöschte), damit ihnen die
        // Fremdsprachentexte nachgetragen werden können.
        var alreadyImported = (await items
                .IgnoreQueryFilters()
                .Where(item => item.TenantId == tenantId && item.LegacyId != null)
                .ToListAsync(cancellationToken))
            .ToDictionary(item => item.LegacyId!.Value);

        var withoutName = new List<int>();
        var shortened = new List<int>();
        var wasRtf = new List<int>();
        var withOtherLanguages = 0;
        var toppedUp = new List<int>();
        var changedInNewSystem = new List<int>();
        var topUpCurrent = 0;
        var correctedAmounts = new List<int>();
        var unusedValues = new List<int>();
        var unknownManufacturers = new List<int>();
        var unknownUnits = new SortedDictionary<int, List<int>>();
        var missingReferences = new SortedDictionary<string, List<int>>(StringComparer.Ordinal);
        var stockRows = 0;

        foreach (var row in rows.OrderBy(source => source.Id))
        {
            var texts = LegacyItemTexts.Read(row);

            if (alreadyImported.TryGetValue(row.Id, out var known))
            {
                report.Skipped++;

                // Nachtrag der Fremdsprachentexte (Entscheid C-025): Die erste Übernahme hat nur den
                // deutschen Text mitgenommen. Wiederholbar: Stehen die Texte schon, ändert sich nichts.
                if (!texts.HasForeignTexts)
                {
                    continue;
                }

                if (!IsUnchangedSinceImport(known, row))
                {
                    // Im neuen System geänderte Artikel bleiben unberührt.
                    if (texts.DifferFrom(known))
                    {
                        changedInNewSystem.Add(row.Id);
                    }

                    continue;
                }

                try
                {
                    if (known.ChangeForeignTexts(texts.Names, texts.Descriptions))
                    {
                        toppedUp.Add(row.Id);
                        texts.AddTo(row.Id, shortened, wasRtf, germanToo: false);
                    }
                    else
                    {
                        topUpCurrent++;
                    }
                }
                catch (DomainException exception)
                {
                    report.Failed++;
                    report.Issues.Add($"Artikel {row.Id}: {exception.Message} Fremdsprachentexte nicht nachgetragen.");
                }

                continue;
            }

            texts.AddTo(row.Id, shortened, wasRtf, germanToo: true);

            var name = texts.Names.De;
            if (name.Length == 0)
            {
                withoutName.Add(row.Id);
            }

            if (texts.HasForeignTexts)
            {
                withOtherLanguages++;
            }

            var manufacturer = Shorten(
                ItemDefinition.NormalizeName(row.ManufacturerName), ItemDefinition.ManufacturerMaxLength, row.Id, shortened);
            if (row.ManufacturerId > 0 && manufacturer.Length == 0)
            {
                unknownManufacturers.Add(row.Id);
            }

            var amountsCorrected = false;
            var values = new ItemValues
            {
                Name = name,
                NameFr = texts.Names.Fr,
                NameIt = texts.Names.It,
                NameEn = texts.Names.En,
                Description = texts.Descriptions.De,
                DescriptionFr = texts.Descriptions.Fr,
                DescriptionIt = texts.Descriptions.It,
                DescriptionEn = texts.Descriptions.En,
                Number = ShortenNumber(row.Number, row.Id, shortened),
                Number1 = ShortenNumber(row.Number1, row.Id, shortened),
                Number2 = ShortenNumber(row.Number2, row.Id, shortened),
                Number3 = ShortenNumber(row.Number3, row.Id, shortened),
                Number4 = ShortenNumber(row.Number4, row.Id, shortened),
                GroupId = Resolve(references.Groups, row.GroupId, "Artikelgruppe (intItemGrpID)", row, missingReferences),
                CategoryId = Resolve(references.Categories, row.CategoryId, "Artikelkategorie (intItemCatID)", row, missingReferences),
                UnitNumber = Math.Max(0, row.Unit),
                Manufacturer = manufacturer,
                PurchasePrice = Amount(row.PurchasePrice, ItemDefinition.AmountMax, ref amountsCorrected),
                ValuePrice = Amount(row.ValuePrice, ItemDefinition.AmountMax, ref amountsCorrected),
                Volume = Amount(row.Volume, ItemDefinition.VolumeMax, ref amountsCorrected),
                MinQuantity = Amount(row.MinQuantity, ItemDefinition.AmountMax, ref amountsCorrected),
                QuantityOnPallet = Amount(row.QuantityOnPallet, ItemDefinition.AmountMax, ref amountsCorrected),
                LedgerAccountDomesticId = Resolve(references.LedgerAccounts, row.LedgerId1, "Buchungskonto Inland (intLedgerID1)", row, missingReferences),
                LedgerAccountExportId = Resolve(references.LedgerAccounts, row.LedgerId2, "Buchungskonto Export (intLedgerID2)", row, missingReferences),
                VatCodeDomesticId = Resolve(references.VatCodes, row.VatId1, "MwSt. Inland (intVATID1)", row, missingReferences),
                VatCodeExportId = Resolve(references.VatCodes, row.VatId2, "MwSt. Export (intVATID2)", row, missingReferences),
                EmployeeFunctionId = Resolve(references.Functions, row.FunctionId1, "Mitarbeiter Funktion (intFunctionID1)", row, missingReferences),
                VehicleFunctionId = Resolve(references.Functions, row.FunctionId2, "Fahrzeugtyp (intFunctionID2)", row, missingReferences),
                DepartmentId = Resolve(references.Departments, row.DepartmentId, "Bereich (intCompDepID)", row, missingReferences),
                IsDiscountAllowed = row.IsDiscountAllowed,
                IsFlatPrice = row.IsCalculateFlat,
                IsOverwritable = row.IsDummyItem,
                HasSerialNumbers = row.IsSerialNo,
                IsWarehouseBox = row.IsWarehouseBox,
                PrintOnEmptyMaterialSlip = row.IsMultiQty,
                IsActive = row.IsActive,
            };

            ItemDefinition item;
            try
            {
                item = ItemDefinition.Create(ItemId.New(), values, row.Id);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Artikel {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            if (amountsCorrected)
            {
                correctedAmounts.Add(row.Id);
            }

            if (row.HasUnusedValues)
            {
                unusedValues.Add(row.Id);
            }

            if (row.HasStock)
            {
                stockRows++;
            }

            if (!row.IsDeleted
                && item.UnitNumber != ItemDefinition.NoUnit
                && (references.UnitNumbers is null || !references.UnitNumbers.Contains(item.UnitNumber)))
            {
                if (!unknownUnits.TryGetValue(item.UnitNumber, out var ids))
                {
                    ids = [];
                    unknownUnits[item.UnitNumber] = ids;
                }

                ids.Add(row.Id);
            }

            item.SetTenant(tenantId);
            item.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                item.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                item.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.ImportedAsDeleted++;
            }

            report.Imported++;
            await items.AddAsync(item, cancellationToken);
        }

        AddIssue(report, withoutName, "Artikel haben keine Bezeichnung auf Deutsch oder in der Standardsprache der Firma und wurden ohne Bezeichnung übernommen");
        AddIssue(report, shortened.Distinct().ToList(), "Artikel tragen einen Text, der länger als das Feld im neuen System ist; er wurde gekürzt");
        AddIssue(report, wasRtf.Distinct().ToList(), "Artikel tragen einen formatierten Text (RTF); er wurde als reiner Text übernommen");

        if (withOtherLanguages > 0)
        {
            report.Issues.Add(
                $"{withOtherLanguages} neu übernommene Artikel tragen in Englisch, Französisch oder Italienisch einen Text, " +
                "der vom deutschen abweicht; er wurde in der jeweiligen Sprache übernommen.");
        }

        AddIssue(
            report,
            toppedUp,
            "bereits übernommenen Artikeln wurden die Texte in Englisch, Französisch oder Italienisch nachgetragen");

        if (topUpCurrent > 0)
        {
            report.Issues.Add(
                $"{topUpCurrent} bereits übernommene Artikel tragen ihre Texte in Englisch, Französisch oder Italienisch schon; nichts geändert.");
        }

        AddIssue(
            report,
            changedInNewSystem,
            "bereits übernommene Artikel tragen andere Texte in Englisch, Französisch oder Italienisch als der Export, wurden aber seit der " +
            "Übernahme geändert (im neuen System oder, bei einem neueren Export, im Altsystem); sie blieben unberührt");
        AddIssue(
            report,
            correctedAmounts,
            "Artikel tragen einen negativen oder zu grossen Betrag (Preis, Volumen über 10000, Menge); der Wert wurde mit 0 übernommen");
        AddIssue(report, unknownManufacturers, "Artikel verweisen auf einen Hersteller, den es im Export nicht gibt; ohne Hersteller übernommen");
        AddIssue(
            report,
            unusedValues,
            "Artikel tragen Werte in Spalten, die das neue System nicht führt (Gewicht, Bestellpunkt, Losgrösse, Bestellmengen, Rückstand, " +
            "Wiederbeschaffungszeit, Lieferant, Modell); diese Werte wurden nicht übernommen");

        foreach (var (reference, ids) in missingReferences)
        {
            report.Issues.Add(
                $"{reference}: Zu {ids.Count} Artikeln gibt es im neuen System keinen Datensatz mit dem Schlüssel des Altsystems; " +
                $"der Verweis wurde leer übernommen (intItemID: {JoinIds(ids)}).");
        }

        foreach (var (unitNumber, ids) in unknownUnits)
        {
            report.Issues.Add(
                $"Mengeneinheit {unitNumber}: Der Typ «Mengeneinheit» (Schlüssel {UnitTypeKey}) hat im neuen System keinen aktiven Wert mit dieser Nummer" +
                $"{(references.UnitNumbers is null ? " (den Typ gibt es dort noch nicht; zuerst den Befehl «types» ausführen)" : string.Empty)}. " +
                $"Die Nummer wurde unverändert übernommen (intItemID: {JoinIds(ids)}).");
        }

        if (stockRows > 0)
        {
            report.Issues.Add(
                $"{stockRows} Artikel tragen im Altsystem einen Bestand (Gesamt-, Kunden- oder reservierte Menge). " +
                "Bestände gehören zum Lager und wurden hier nicht übernommen.");
        }

        if (!dryRun)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        return report;
    }

    /// <summary>Liest für alle Verweise eines Artikels die Schlüssel des neuen Systems je Schlüssel des Altsystems.</summary>
    /// <remarks>
    /// Auch gelöschte Datensätze zählen: Ein Artikel behält den Verweis, auch wenn das Ziel im
    /// Altsystem gelöscht ist.
    /// </remarks>
    private static async Task<ItemImportReferences> FindReferencesAsync(
        ItemDbContext context,
        SystemAdminDbContext systemAdmin,
        FinanceDbContext finance,
        EmployeeDbContext employee,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var groups = await context.Set<ItemGroup>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(group => group.TenantId == tenantId && group.LegacyId != null)
            .Select(group => new { group.Id, LegacyId = group.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var categories = await context.Set<ItemCategory>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(category => category.TenantId == tenantId && category.LegacyId != null)
            .Select(category => new { category.Id, LegacyId = category.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var ledgerAccounts = await finance.Set<LedgerAccount>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(account => account.TenantId == tenantId && account.LegacyId != null)
            .Select(account => new { account.Id, LegacyId = account.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var vatCodes = await finance.Set<VatCode>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(code => code.TenantId == tenantId && code.LegacyId != null)
            .Select(code => new { code.Id, LegacyId = code.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var functions = await employee.Set<ResourceFunction>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(function => function.TenantId == tenantId && function.LegacyId != null)
            .Select(function => new { function.Id, LegacyId = function.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var departments = await systemAdmin.Set<Department>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(department => department.TenantId == tenantId && department.LegacyId != null)
            .Select(department => new { department.Id, LegacyId = department.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var unitType = await systemAdmin.Set<TypeGroup>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Include(group => group.Values)
            .FirstOrDefaultAsync(
                group => group.TenantId == tenantId && group.Key == UnitTypeKey && !group.IsDeleted,
                cancellationToken);

        return new ItemImportReferences(
            groups.ToDictionary(entry => entry.LegacyId, entry => entry.Id),
            categories.ToDictionary(entry => entry.LegacyId, entry => entry.Id),
            ledgerAccounts.ToDictionary(entry => entry.LegacyId, entry => entry.Id.Value),
            vatCodes.ToDictionary(entry => entry.LegacyId, entry => entry.Id.Value),
            functions.ToDictionary(entry => entry.LegacyId, entry => entry.Id.Value),
            departments.ToDictionary(entry => entry.LegacyId, entry => entry.Id.Value),
            unitType?.Values.Where(value => !value.IsDeleted).Select(value => value.Number).ToHashSet());
    }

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
    /// Der Schlüssel des neuen Systems zu einem Verweis des Altsystems; <c>null</c> ohne Verweis
    /// oder wenn es das Ziel im neuen System nicht gibt (dann wird der Artikel vermerkt).
    /// </summary>
    private static TId? Resolve<TId>(
        IReadOnlyDictionary<int, TId> known,
        int legacyId,
        string reference,
        LegacyItemRow row,
        SortedDictionary<string, List<int>> missing)
        where TId : struct
    {
        if (legacyId <= 0)
        {
            return null;
        }

        if (known.TryGetValue(legacyId, out var id))
        {
            return id;
        }

        // Bei gelöschten Artikeln ist ein Verweis ins Leere ohne Bedeutung.
        if (!row.IsDeleted)
        {
            if (!missing.TryGetValue(reference, out var ids))
            {
                ids = [];
                missing[reference] = ids;
            }

            ids.Add(row.Id);
        }

        return null;
    }

    /// <summary>Ein Betrag im erlaubten Bereich; sonst 0, und <paramref name="corrected"/> wird gesetzt.</summary>
    private static decimal Amount(decimal value, decimal max, ref bool corrected)
    {
        var rounded = decimal.Round(value, 2, MidpointRounding.AwayFromZero);
        if (rounded < 0m || rounded > max)
        {
            corrected = true;
            return 0m;
        }

        return rounded;
    }

    private static string ShortenNumber(string? value, int rowId, List<int> shortened) =>
        Shorten((value ?? string.Empty).Trim(), ItemDefinition.NumberMaxLength, rowId, shortened);

    private static string Shorten(string value, int maxLength, int rowId, List<int> shortened)
    {
        if (value.Length <= maxLength)
        {
            return value;
        }

        shortened.Add(rowId);
        return value[..maxLength].TrimEnd();
    }

    private static void AddIssue(ImportReport report, IReadOnlyCollection<int> ids, string text)
    {
        if (ids.Count > 0)
        {
            report.Issues.Add($"{ids.Count} {text} (intItemID: {JoinIds(ids)}).");
        }
    }

    /// <summary>
    /// Ob der Artikel seit seiner Übernahme im neuen System unverändert ist. Die Übernahme setzt
    /// die Änderungsangaben des Altsystems; jede Änderung im neuen System ersetzt sie durch ihren
    /// Zeitpunkt und ihren Benutzer. Unverändert ist ein Artikel also, solange seine letzte
    /// Änderung die des Altsystems ist – oder von der Übernahme selbst stammt (früherer Nachtrag).
    /// </summary>
    private static bool IsUnchangedSinceImport(ItemDefinition item, LegacyItemRow row)
    {
        if (string.Equals(item.ModifiedBy, ImportUser.Name, StringComparison.Ordinal))
        {
            return true;
        }

        DateTimeOffset? legacyModifiedAt = row.Stamp.UpdatedAt is null ? null : ToOffset(row.Stamp.UpdatedAt);
        return item.ModifiedAt == legacyModifiedAt;
    }

    /// <summary>
    /// Bezeichnung und Beschreibung einer Zeile in der Form des neuen Systems: reiner Text,
    /// bereinigt und auf die Feldlänge gekürzt, je Sprache.
    /// </summary>
    /// <remarks>
    /// Deutsch: der deutsche Text, sonst der Text in der Standardsprache der Firma (wie
    /// <c>udf_SYST_GetOneText</c> mit Arbeitssprache Deutsch). Englisch, Französisch, Italienisch:
    /// der Text der Sprache, wenn er gesetzt ist und vom deutschen abweicht (ohne Rücksicht auf
    /// Gross- und Kleinschreibung); sonst leer, dann gilt beim Lesen der deutsche.
    /// </remarks>
    private sealed record LegacyItemTexts(ItemTranslations Names, ItemTranslations Descriptions, bool GermanWasRtf, bool ForeignWasRtf, bool GermanShortened, bool ForeignShortened)
    {
        public bool HasForeignTexts =>
            Names.Fr.Length > 0 || Names.It.Length > 0 || Names.En.Length > 0
            || Descriptions.Fr.Length > 0 || Descriptions.It.Length > 0 || Descriptions.En.Length > 0;

        public static LegacyItemTexts Read(LegacyItemRow row)
        {
            var germanRtf = false;
            var foreignRtf = false;
            var germanShortened = false;
            var foreignShortened = false;

            var fullName = Plain(FirstNonBlank(row.NameDe, row.NameDefault), ItemDefinition.NormalizeName, ref germanRtf);
            var fullText = Plain(FirstNonBlank(row.TextDe, row.TextDefault), ItemDefinition.NormalizeText, ref germanRtf);

            string ForeignName(string? source) =>
                Foreign(source, fullName, ItemDefinition.NormalizeName, ItemDefinition.NameMaxLength, ref foreignRtf, ref foreignShortened);

            string ForeignText(string? source) =>
                Foreign(source, fullText, ItemDefinition.NormalizeText, ItemDefinition.DescriptionMaxLength, ref foreignRtf, ref foreignShortened);

            var names = new ItemTranslations(
                Cut(fullName, ItemDefinition.NameMaxLength, ref germanShortened),
                ForeignName(row.NameFr),
                ForeignName(row.NameIt),
                ForeignName(row.NameEn));
            var descriptions = new ItemTranslations(
                Cut(fullText, ItemDefinition.DescriptionMaxLength, ref germanShortened),
                ForeignText(row.TextFr),
                ForeignText(row.TextIt),
                ForeignText(row.TextEn));

            return new LegacyItemTexts(names, descriptions, germanRtf, foreignRtf, germanShortened, foreignShortened);
        }

        /// <summary>Ob der Artikel in Englisch, Französisch oder Italienisch andere Texte trägt als diese Zeile.</summary>
        public bool DifferFrom(ItemDefinition item)
        {
            var names = item.GetNames();
            var descriptions = item.GetDescriptions();
            return names.Fr != Names.Fr || names.It != Names.It || names.En != Names.En
                || descriptions.Fr != Descriptions.Fr || descriptions.It != Descriptions.It || descriptions.En != Descriptions.En;
        }

        /// <summary>Vermerkt die Zeile in den Listen des Berichts (gekürzt, RTF).</summary>
        /// <param name="germanToo">Auch die deutschen Texte wurden übernommen (nicht nur nachgetragen).</param>
        public void AddTo(int rowId, List<int> shortened, List<int> wasRtf, bool germanToo)
        {
            if (ForeignShortened || (germanToo && GermanShortened))
            {
                shortened.Add(rowId);
            }

            if (ForeignWasRtf || (germanToo && GermanWasRtf))
            {
                wasRtf.Add(rowId);
            }
        }

        private static string Plain(string? source, Func<string?, string> normalize, ref bool wasRtf)
        {
            if (LegacyContractText.IsRtf(source))
            {
                wasRtf = true;
            }

            return normalize(LegacyContractText.ToPlainText(source));
        }

        private static string Foreign(
            string? source,
            string german,
            Func<string?, string> normalize,
            int maxLength,
            ref bool wasRtf,
            ref bool shortened)
        {
            var isRtf = false;
            var text = Plain(source, normalize, ref isRtf);
            if (text.Length == 0 || string.Equals(text, german, StringComparison.OrdinalIgnoreCase))
            {
                return string.Empty;
            }

            wasRtf |= isRtf;
            return Cut(text, maxLength, ref shortened);
        }

        private static string Cut(string value, int maxLength, ref bool shortened)
        {
            if (value.Length <= maxLength)
            {
                return value;
            }

            shortened = true;
            return value[..maxLength].TrimEnd();
        }

        private static string? FirstNonBlank(params string?[] values) =>
            values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
    }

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
