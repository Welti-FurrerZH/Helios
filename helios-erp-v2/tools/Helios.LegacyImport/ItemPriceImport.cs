using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Helios.Modules.Item.Domain.Items;
using Helios.Modules.Item.Domain.Prices;
using Helios.Modules.Item.Infrastructure.Persistence;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Modules.SystemAdmin.Domain.Departments;
using Helios.Modules.SystemAdmin.Infrastructure.Persistence;
using Helios.Shared.Domain.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.LegacyImport;

/// <summary>
/// Eine Zeile aus <c>tblItemPrice</c>, wie sie <c>exports/item-prices.tblItemPrice.sql</c> liefert:
/// eine Preisliste (<c>intParentID</c> -1, 0 oder leer) oder eine Gültigkeitsperiode
/// (<c>intParentID</c> = Preisliste).
/// </summary>
public sealed record LegacyPriceListRow
{
    public required int Id { get; init; }

    public int ParentId { get; init; }

    public string? NameDe { get; init; }

    public string? NameDefault { get; init; }

    public string? NameEn { get; init; }

    public string? NameFr { get; init; }

    public string? NameIt { get; init; }

    public DateTime? DateFrom { get; init; }

    public DateTime? DateTo { get; init; }

    public int DepartmentId { get; init; }

    public int CompanyId { get; init; }

    public bool IsDeleted { get; init; }

    public required LegacyStamp Stamp { get; init; }

    /// <summary>Die Zeile ist eine Preisliste, keine Periode.</summary>
    public bool IsList => ParentId <= 0;

    public static IReadOnlyList<LegacyPriceListRow> ReadFile(string path) =>
        LegacyItemPriceFiles.Read(path, row => new LegacyPriceListRow
        {
            Id = LegacyJson.ReadRequiredInt(row, "intPriceID"),
            ParentId = LegacyJson.ReadInt(row, "intParentID") ?? -1,
            NameDe = LegacyJson.ReadText(row, "strTextDe"),
            NameDefault = LegacyJson.ReadText(row, "strTextDefault"),
            NameEn = LegacyJson.ReadText(row, "strTextEn"),
            NameFr = LegacyJson.ReadText(row, "strTextFr"),
            NameIt = LegacyJson.ReadText(row, "strTextIt"),
            DateFrom = LegacyJson.ReadDateTime(row, "dtmDateFrom"),
            DateTo = LegacyJson.ReadDateTime(row, "dtmDateTo"),
            DepartmentId = LegacyJson.ReadInt(row, "intCompDepID") ?? 0,
            CompanyId = LegacyJson.ReadInt(row, "intCompanyID") ?? 0,
            IsDeleted = LegacyJson.ReadIsDeleted(row),
            Stamp = LegacyJson.ReadStamp(row),
        });
}

/// <summary>Eine Zeile aus <c>tblItemPriceDetail</c>, wie sie <c>exports/item-prices.tblItemPriceDetail.sql</c> liefert.</summary>
public sealed record LegacyItemPriceRow
{
    public required int Id { get; init; }

    /// <summary>Periode (Kindzeile in <c>tblItemPrice</c>), zu der der Preis gehört.</summary>
    public int PriceId { get; init; }

    public int ItemId { get; init; }

    public decimal Price { get; init; }

    public bool IsDeleted { get; init; }

    public required LegacyStamp Stamp { get; init; }

    public static IReadOnlyList<LegacyItemPriceRow> ReadFile(string path) =>
        LegacyItemPriceFiles.Read(path, row => new LegacyItemPriceRow
        {
            Id = LegacyJson.ReadRequiredInt(row, "intPriceDID"),
            PriceId = LegacyJson.ReadInt(row, "intPriceID") ?? 0,
            ItemId = LegacyJson.ReadInt(row, "intItemID") ?? 0,
            Price = LegacyItemPriceFiles.ReadDecimal(row, "decPrice"),
            IsDeleted = LegacyJson.ReadIsDeleted(row),
            Stamp = LegacyJson.ReadStamp(row),
        });
}

/// <summary>Liest die exportierten Dateien der Artikelpreise.</summary>
internal static class LegacyItemPriceFiles
{
    public static IReadOnlyList<TRow> Read<TRow>(string path, Func<JsonElement, TRow> parse)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (document.RootElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidDataException($"'{path}' enthält keine Liste von Zeilen.");
        }

        try
        {
            return document.RootElement.EnumerateArray().Select(parse).ToList();
        }
        catch (Exception exception) when (exception is FormatException or OverflowException or InvalidOperationException)
        {
            throw new InvalidDataException($"'{path}' ist nicht lesbar: {exception.Message}", exception);
        }
    }

    /// <summary>Liest eine Dezimalzahl, die als Zahl oder als Text exportiert wurde; leer gilt als 0.</summary>
    public static decimal ReadDecimal(JsonElement row, string name)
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

/// <summary>Die Schlüssel des neuen Systems je Schlüssel des Altsystems, für die Verweise der Preise.</summary>
/// <param name="Items">Artikel (auch gelöschte) je <c>intItemID</c>.</param>
/// <param name="Departments">Bereiche (auch gelöschte) je <c>intCompDepID</c>.</param>
public sealed record ItemPriceImportReferences(
    IReadOnlyDictionary<int, ItemId> Items,
    IReadOnlyDictionary<int, Guid> Departments);

/// <summary>
/// Übernimmt Preislisten, ihre Gültigkeitsperioden und die Artikelpreise aus <c>tblItemPrice</c>
/// und <c>tblItemPriceDetail</c> (Befehl <c>item-prices</c>).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// Gelesen werden <c>&lt;Export-Ordner&gt;/tblItemPrice.json</c> und
/// <c>&lt;Export-Ordner&gt;/tblItemPriceDetail.json</c>, nie eine Datenbank des Altsystems.
/// </item>
/// <item>
/// Wiederholbar: bereits übernommene Zeilen (erkannt an <c>intPriceID</c> bzw.
/// <c>intPriceDID</c>) werden übersprungen. Gespeichert wird in Stapeln von
/// <see cref="BatchSize"/> Preisen; ein abgebrochener Lauf lässt sich deshalb einfach wiederholen.
/// </item>
/// <item>
/// Enthält der Export Preislisten mehrerer Firmen, gilt die Firma, deren Schlüssel des
/// Altsystems an der Firma des Mandanten steht (Befehl «identity»), sonst Firma 1. Preise
/// folgen ihrer Periode, nicht ihrer eigenen Firmenspalte (wie <c>usp_ITEM_GetItemPriceDetail</c>,
/// das die Firma der Preiszeile nicht beachtet).
/// </item>
/// <item>
/// Vorher auszuführen: «departments» und «items». Ein Bereich, den es im neuen System nicht
/// gibt, wird leer übernommen. Ein Preis, dessen Artikel oder Periode es nicht gibt, wird nicht
/// übernommen; der Bericht nennt die betroffenen Zeilen.
/// </item>
/// <item>
/// Zeilen von <c>tblItemPrice</c> mit <c>intParentID</c> -1, 0 oder leer sind Preislisten, die
/// übrigen Perioden ihrer Preisliste. Trägt eine Periode dieselbe Bezeichnung wie ihre
/// Preisliste (so hat sie das Altsystem 2015 angelegt), bleibt ihre Bezeichnung leer.
/// </item>
/// <item>
/// Bezeichnung: der deutsche Text, sonst der Text in der Standardsprache der Firma. Formatierte
/// Texte (RTF) werden reiner Text. Texte in weiteren Sprachen werden nicht übernommen.
/// </item>
/// <item>
/// Trägt eine Periode denselben Artikel mehrfach, gilt der Preis mit der kleinsten Nummer; die
/// übrigen werden als gelöscht übernommen (das Altsystem nimmt die zufällig erste Zeile).
/// </item>
/// <item>Gelöschte Zeilen (<c>dbStatus = 'D'</c>) werden als gelöscht übernommen.</item>
/// <item>Der Bericht nennt Zeilen nur mit ihrem Schlüssel des Altsystems, ohne Inhalte.</item>
/// </list>
/// </remarks>
public static class ItemPriceImport
{
    public const string Command = "item-prices";

    /// <summary>Dateien im Export-Ordner, die die Export-Scripts liefern.</summary>
    public const string ListFileName = "tblItemPrice.json";

    public const string PriceFileName = "tblItemPriceDetail.json";

    /// <summary>Firma des Altsystems, die gilt, wenn der Mandant mit keiner verknüpft ist.</summary>
    public const int DefaultLegacyCompanyId = 1;

    /// <summary>Anzahl Preise, die gemeinsam gespeichert werden.</summary>
    public const int BatchSize = 1000;

    /// <summary>Höchstzahl der Schlüssel, die eine Meldung des Berichts einzeln nennt.</summary>
    private const int MaxIdsPerIssue = 200;

    private const string Table = "tblItemPrice, tblItemPriceDetail";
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

            var listFile = Path.Combine(exportDirectory, ListFileName);
            var priceFile = Path.Combine(exportDirectory, PriceFileName);
            foreach (var file in new[] { listFile, priceFile })
            {
                if (!File.Exists(file))
                {
                    throw new InvalidDataException($"Die Datei '{file}' fehlt.");
                }
            }

            IReadOnlyList<LegacyPriceListRow> listRows;
            IReadOnlyList<LegacyItemPriceRow> priceRows;
            try
            {
                listRows = LegacyPriceListRow.ReadFile(listFile);
                priceRows = LegacyItemPriceRow.ReadFile(priceFile);
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException($"Der Export ist kein gültiges JSON: {exception.Message}", exception);
            }

            var context = services.GetRequiredService<ItemDbContext>();
            var systemAdmin = services.GetRequiredService<SystemAdminDbContext>();

            var legacyCompanyId = await FindLegacyCompanyIdAsync(systemAdmin, tenantId, cancellationToken);
            var references = await FindReferencesAsync(context, systemAdmin, tenantId, cancellationToken);

            report = await ImportAsync(context, listRows, priceRows, tenantId, legacyCompanyId, references, dryRun, cancellationToken);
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

    /// <summary>Übernimmt die Zeilen in den Kontext und speichert in Stapeln, ausser im Probelauf.</summary>
    /// <param name="legacyCompanyId">
    /// Firma des Altsystems, deren Preislisten übernommen werden, wenn der Export mehrere Firmen enthält.
    /// </param>
    public static async Task<ImportReport> ImportAsync(
        ItemDbContext context,
        IReadOnlyList<LegacyPriceListRow> listRows,
        IReadOnlyList<LegacyItemPriceRow> priceRows,
        Guid tenantId,
        int legacyCompanyId,
        ItemPriceImportReferences references,
        bool dryRun,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(listRows);
        ArgumentNullException.ThrowIfNull(priceRows);
        ArgumentNullException.ThrowIfNull(references);

        var duplicateListIds = listRows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicateListIds.Count > 0)
        {
            throw new InvalidDataException($"Der Export enthält intPriceID mehrfach: {JoinIds(duplicateListIds)}.");
        }

        var duplicatePriceIds = priceRows.GroupBy(row => row.Id).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        if (duplicatePriceIds.Count > 0)
        {
            throw new InvalidDataException($"Der Export enthält intPriceDID mehrfach: {JoinIds(duplicatePriceIds)}.");
        }

        var report = new ImportReport { Table = Table, DryRun = dryRun, SourceRows = listRows.Count + priceRows.Count };

        // Die Übernahme ordnet alle Zeilen einer Firma des neuen Systems zu. Enthält der Export
        // mehrere Firmen des Altsystems, zählt nur die Firma des Mandanten.
        var companies = listRows.Select(row => row.CompanyId).Distinct().Order().ToList();
        if (companies.Count > 1)
        {
            var otherCompanies = listRows.Where(row => row.CompanyId != legacyCompanyId).Select(row => row.Id).ToHashSet();
            var otherPrices = priceRows.Count(row => otherCompanies.Contains(row.PriceId));
            listRows = listRows.Where(row => row.CompanyId == legacyCompanyId).ToList();
            priceRows = priceRows.Where(row => !otherCompanies.Contains(row.PriceId)).ToList();
            report.Issues.Add(
                $"Der Export enthält Preislisten mehrerer Firmen des Altsystems (intCompanyID: {JoinIds(companies)}). " +
                $"Übernommen wird nur intCompanyID {legacyCompanyId}; {otherCompanies.Count} Zeilen aus tblItemPrice und " +
                $"{otherPrices} Zeilen aus tblItemPriceDetail anderer Firmen wurden nicht berücksichtigt.");
        }

        var lists = context.Set<PriceList>();
        var periods = context.Set<PriceListPeriod>();
        var prices = context.Set<ItemPrice>();

        // ----- Preislisten -------------------------------------------------------------------

        var listIds = (await lists
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(list => list.TenantId == tenantId && list.LegacyId != null)
                .Select(list => new { list.Id, LegacyId = list.LegacyId!.Value })
                .ToListAsync(cancellationToken))
            .ToDictionary(entry => entry.LegacyId, entry => entry.Id);

        var listNames = new Dictionary<int, string>();
        var withoutName = new List<int>();
        var shortened = new List<int>();
        var wasRtf = new List<int>();
        var otherLanguages = new List<int>();
        var missingDepartments = new List<int>();

        foreach (var row in listRows.Where(source => source.IsList).OrderBy(source => source.Id))
        {
            var name = NameOf(row, PriceList.NameMaxLength, shortened, wasRtf, otherLanguages);
            listNames[row.Id] = name;

            if (listIds.ContainsKey(row.Id))
            {
                report.Skipped++;
                continue;
            }

            Guid? departmentId = null;
            if (row.DepartmentId > 0)
            {
                if (references.Departments.TryGetValue(row.DepartmentId, out var known))
                {
                    departmentId = known;
                }
                else if (!row.IsDeleted)
                {
                    missingDepartments.Add(row.Id);
                }
            }

            PriceList list;
            try
            {
                list = PriceList.Create(PriceListId.New(), name, departmentId, row.Id);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Preisliste {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            if (name.Length == 0 && !row.IsDeleted)
            {
                withoutName.Add(row.Id);
            }

            list.SetTenant(tenantId);
            list.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                list.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                list.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.ImportedAsDeleted++;
            }

            report.Imported++;
            listIds[row.Id] = list.Id;
            await lists.AddAsync(list, cancellationToken);
        }

        // ----- Perioden ----------------------------------------------------------------------

        var periodIds = (await periods
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(period => period.TenantId == tenantId && period.LegacyId != null)
                .Select(period => new { period.Id, LegacyId = period.LegacyId!.Value })
                .ToListAsync(cancellationToken))
            .ToDictionary(entry => entry.LegacyId, entry => entry.Id);

        var withoutList = new List<int>();
        var withoutDates = new List<int>();
        var backwards = new List<int>();
        var overlapCheck = new List<(int Id, int ListId, DateOnly From, DateOnly To)>();

        foreach (var row in listRows.Where(source => !source.IsList).OrderBy(source => source.Id))
        {
            var name = NameOf(row, PriceListPeriod.NameMaxLength, shortened, wasRtf, otherLanguages);
            if (listNames.TryGetValue(row.ParentId, out var listName)
                && string.Equals(name, listName, StringComparison.CurrentCultureIgnoreCase))
            {
                // So hat das Altsystem die Perioden 2015 angelegt: mit dem Text ihrer Preisliste.
                name = string.Empty;
            }

            if (periodIds.ContainsKey(row.Id))
            {
                report.Skipped++;
                continue;
            }

            if (!listIds.TryGetValue(row.ParentId, out var listId))
            {
                report.Failed++;
                withoutList.Add(row.Id);
                continue;
            }

            // Ohne Von- oder Bis-Datum gilt die Periode im Altsystem nie (Vergleich mit NULL).
            if (row.DateFrom is null || row.DateTo is null)
            {
                report.Failed++;
                withoutDates.Add(row.Id);
                continue;
            }

            var from = DateOnly.FromDateTime(row.DateFrom.Value);
            var to = DateOnly.FromDateTime(row.DateTo.Value);
            if (to < from)
            {
                report.Failed++;
                backwards.Add(row.Id);
                continue;
            }

            PriceListPeriod period;
            try
            {
                period = PriceListPeriod.Create(PriceListPeriodId.New(), listId, name, from, to, row.Id);
            }
            catch (DomainException exception)
            {
                report.Failed++;
                report.Issues.Add($"Periode {row.Id}: {exception.Message} Nicht übernommen.");
                continue;
            }

            period.SetTenant(tenantId);
            period.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                period.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            if (row.IsDeleted)
            {
                period.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.ImportedAsDeleted++;
            }
            else
            {
                overlapCheck.Add((row.Id, row.ParentId, from, to));
            }

            report.Imported++;
            periodIds[row.Id] = period.Id;
            await periods.AddAsync(period, cancellationToken);
        }

        if (!dryRun)
        {
            // Listen und Perioden zuerst: Die Preise verweisen darauf.
            await context.SaveChangesAsync(cancellationToken);
        }

        context.ChangeTracker.Clear();

        // ----- Preise ------------------------------------------------------------------------

        var importedPrices = (await prices
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(price => price.TenantId == tenantId && price.LegacyId != null)
                .Select(price => price.LegacyId!.Value)
                .ToListAsync(cancellationToken))
            .ToHashSet();

        // Je Periode und Artikel darf es nur einen nicht gelöschten Preis geben.
        var takenPairs = (await prices
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(price => price.TenantId == tenantId && !price.IsDeleted)
                .Select(price => new { price.PeriodId, price.ItemId })
                .ToListAsync(cancellationToken))
            .Select(entry => (entry.PeriodId, entry.ItemId))
            .ToHashSet();

        var listRowIds = listRows.Where(row => row.IsList).Select(row => row.Id).ToHashSet();
        var onList = new List<int>();
        var withoutPeriod = new List<int>();
        var withoutItem = new List<int>();
        var outOfRange = new List<int>();
        var duplicates = new List<int>();
        var pending = 0;
        var deletedWithoutTarget = 0;

        foreach (var row in priceRows.OrderBy(source => source.Id))
        {
            if (importedPrices.Contains(row.Id))
            {
                report.Skipped++;
                continue;
            }

            if (!periodIds.TryGetValue(row.PriceId, out var periodId))
            {
                // Bei gelöschten Preisen ist ein Verweis ins Leere ohne Bedeutung.
                if (row.IsDeleted)
                {
                    deletedWithoutTarget++;
                }
                else if (listRowIds.Contains(row.PriceId))
                {
                    report.Failed++;
                    onList.Add(row.Id);
                }
                else
                {
                    report.Failed++;
                    withoutPeriod.Add(row.Id);
                }

                continue;
            }

            if (!references.Items.TryGetValue(row.ItemId, out var itemId))
            {
                if (row.IsDeleted)
                {
                    deletedWithoutTarget++;
                }
                else
                {
                    report.Failed++;
                    withoutItem.Add(row.Id);
                }

                continue;
            }

            var amount = decimal.Round(row.Price, 2, MidpointRounding.AwayFromZero);
            if (amount < ItemPrice.PriceMin || amount > ItemPrice.PriceMax)
            {
                report.Failed++;
                outOfRange.Add(row.Id);
                continue;
            }

            var price = ItemPrice.Create(ItemPriceId.New(), periodId, itemId, amount, row.Id);

            price.SetTenant(tenantId);
            price.SetCreated(ToOffset(row.Stamp.CreatedAt), Limit(row.Stamp.CreatedBy));
            if (row.Stamp.UpdatedAt is not null)
            {
                price.SetModified(ToOffset(row.Stamp.UpdatedAt), Limit(row.Stamp.UpdatedBy));
            }

            var isDuplicate = !row.IsDeleted && !takenPairs.Add((periodId, itemId));
            if (isDuplicate)
            {
                duplicates.Add(row.Id);
            }

            if (row.IsDeleted || isDuplicate)
            {
                price.MarkDeleted(ToOffset(row.Stamp.UpdatedAt ?? row.Stamp.CreatedAt), Limit(row.Stamp.UpdatedBy));
                report.ImportedAsDeleted++;
            }

            report.Imported++;
            await prices.AddAsync(price, cancellationToken);
            pending++;

            if (pending >= BatchSize)
            {
                if (!dryRun)
                {
                    await context.SaveChangesAsync(cancellationToken);
                }

                context.ChangeTracker.Clear();
                pending = 0;
            }
        }

        if (!dryRun && pending > 0)
        {
            await context.SaveChangesAsync(cancellationToken);
        }

        context.ChangeTracker.Clear();

        // ----- Bericht -----------------------------------------------------------------------

        AddIssue(report, withoutName, "intPriceID", "Preislisten haben keine Bezeichnung auf Deutsch oder in der Standardsprache der Firma und wurden ohne Bezeichnung übernommen");
        AddIssue(report, shortened.Distinct().ToList(), "intPriceID", "Zeilen tragen eine Bezeichnung, die länger als das Feld im neuen System ist; sie wurde gekürzt");
        AddIssue(report, wasRtf.Distinct().ToList(), "intPriceID", "Zeilen tragen eine formatierte Bezeichnung (RTF); sie wurde als reiner Text übernommen");
        AddIssue(
            report,
            otherLanguages.Distinct().ToList(),
            "intPriceID",
            "Zeilen tragen in Englisch, Französisch oder Italienisch eine Bezeichnung, die von der übernommenen abweicht; diese Texte wurden nicht übernommen");
        AddIssue(
            report,
            missingDepartments,
            "intPriceID",
            "Preislisten verweisen auf einen Bereich, den es im neuen System nicht gibt; der Bereich wurde leer übernommen");
        AddIssue(report, withoutList, "intPriceID", "Perioden verweisen auf eine Preisliste, die es nicht gibt; nicht übernommen");
        AddIssue(
            report,
            withoutDates,
            "intPriceID",
            "Perioden haben kein Von- oder kein Bis-Datum und gelten im Altsystem nie; nicht übernommen, ihre Preise ebenfalls nicht");
        AddIssue(report, backwards, "intPriceID", "Perioden enden vor ihrem Beginn; nicht übernommen, ihre Preise ebenfalls nicht");

        var overlapping = overlapCheck
            .Where(period => overlapCheck.Any(other =>
                other.Id != period.Id && other.ListId == period.ListId && other.From <= period.To && period.From <= other.To))
            .Select(period => period.Id)
            .Order()
            .ToList();
        AddIssue(
            report,
            overlapping,
            "intPriceID",
            "Perioden überschneiden sich mit einer anderen Periode derselben Preisliste; sie wurden unverändert übernommen. " +
            "Am selben Stichtag gilt die Periode mit dem jüngeren Von-Datum (das Altsystem nimmt die zufällig erste Zeile)");

        AddIssue(
            report,
            onList,
            "intPriceDID",
            "Preise hängen direkt an einer Preisliste statt an einer Periode; das Altsystem findet sie nicht (udf_ITEM_GetItemPrice). Nicht übernommen");
        AddIssue(report, withoutPeriod, "intPriceDID", "Preise verweisen auf eine Periode, die es nicht gibt oder die nicht übernommen wurde; nicht übernommen");
        AddIssue(report, withoutItem, "intPriceDID", "Preise verweisen auf einen Artikel, den es im neuen System nicht gibt (zuerst den Befehl «items» ausführen); nicht übernommen");
        AddIssue(report, outOfRange, "intPriceDID", "Preise liegen ausserhalb des erlaubten Bereichs; nicht übernommen");

        if (deletedWithoutTarget > 0)
        {
            report.Issues.Add(
                $"{deletedWithoutTarget} gelöschte Preise verweisen auf eine Periode oder einen Artikel, die es im neuen System nicht gibt; " +
                "sie wurden nicht übernommen (ohne Bedeutung, weil gelöscht).");
        }
        AddIssue(
            report,
            duplicates,
            "intPriceDID",
            "Preise wiederholen einen Artikel in derselben Periode; es gilt der Preis mit der kleinsten Nummer, diese hier wurden als gelöscht übernommen");

        return report;
    }

    /// <summary>Liest für die Verweise der Preise die Schlüssel des neuen Systems je Schlüssel des Altsystems.</summary>
    /// <remarks>Auch gelöschte Datensätze zählen: Ein Preis behält den Verweis auf einen gelöschten Artikel.</remarks>
    private static async Task<ItemPriceImportReferences> FindReferencesAsync(
        ItemDbContext context,
        SystemAdminDbContext systemAdmin,
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var items = await context.Set<ItemDefinition>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.LegacyId != null)
            .Select(item => new { item.Id, LegacyId = item.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        var departments = await systemAdmin.Set<Department>()
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(department => department.TenantId == tenantId && department.LegacyId != null)
            .Select(department => new { department.Id, LegacyId = department.LegacyId!.Value })
            .ToListAsync(cancellationToken);

        return new ItemPriceImportReferences(
            items.ToDictionary(entry => entry.LegacyId, entry => entry.Id),
            departments.ToDictionary(entry => entry.LegacyId, entry => entry.Id.Value));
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
    /// Die Bezeichnung einer Zeile: der deutsche Text, sonst der Text in der Standardsprache der
    /// Firma (wie <c>udf_SYST_GetOneText</c> mit Arbeitssprache Deutsch), als reiner Text und auf
    /// die Feldlänge gekürzt.
    /// </summary>
    private static string NameOf(
        LegacyPriceListRow row,
        int maxLength,
        List<int> shortened,
        List<int> wasRtf,
        List<int> otherLanguages)
    {
        var source = FirstNonBlank(row.NameDe, row.NameDefault);
        if (LegacyContractText.IsRtf(source))
        {
            wasRtf.Add(row.Id);
        }

        var full = PriceList.NormalizeName(LegacyContractText.ToPlainText(source));

        var key = full.ToUpperInvariant();
        var hasOtherLanguage = new[] { row.NameEn, row.NameFr, row.NameIt }
            .Select(other => PriceList.NormalizeName(LegacyContractText.ToPlainText(other)).ToUpperInvariant())
            .Any(other => other.Length > 0 && other != key);
        if (hasOtherLanguage && !row.IsDeleted)
        {
            otherLanguages.Add(row.Id);
        }

        if (full.Length <= maxLength)
        {
            return full;
        }

        shortened.Add(row.Id);
        return full[..maxLength].TrimEnd();
    }

    private static void AddIssue(ImportReport report, IReadOnlyCollection<int> ids, string idColumn, string text)
    {
        if (ids.Count == 0)
        {
            return;
        }

        var more = ids.Count > MaxIdsPerIssue ? $" und {ids.Count - MaxIdsPerIssue} weitere" : string.Empty;
        report.Issues.Add($"{ids.Count} {text} ({idColumn}: {JoinIds(ids.Take(MaxIdsPerIssue))}{more}).");
    }

    private static string? FirstNonBlank(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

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
