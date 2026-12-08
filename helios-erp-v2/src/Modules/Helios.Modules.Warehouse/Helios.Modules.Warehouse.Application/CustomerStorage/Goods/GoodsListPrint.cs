using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.Printing;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Goods;

/// <summary>
/// «Drucken» der Maske «Güter» (5.8; Original <c>KundenGueterListeWF.lst</c> über
/// <c>usp_CUST_LL_GetCustRentGoods</c>): alle Güter des Kunden nach Etiketten-Nr., in der Sprache seiner Adresse, im
/// Drucklayout des Bereichs des Benutzers. Recht <c>warehouse.goods.view</c>; ohne Nebenwirkung. Mehr als
/// <see cref="CustomerGoodsLimits.PrintPartGoods"/> Güter werden in Teilen gesetzt und zu einem PDF zusammengefügt
/// (das Original druckte alle Güter in einem Stück); jeder Teil zählt seine Seiten selbst und nennt «Teil n von m».
/// </summary>
public sealed class BuildGoodsListHandler(
    IGoodsReadStore store,
    IStorageLocations locations,
    IWarehouseNames names,
    IWarehousePrintLayoutSource layouts,
    IPdfRenderer renderer,
    IPdfMerger merger,
    IDateTimeProvider clock,
    ICurrentUser currentUser,
    ILogger<BuildGoodsListHandler> logger)
    : IQueryHandler<BuildGoodsList, CustomerStoragePdf>
{
    /// <summary>Regel: der Kunde hat keine Güter.</summary>
    public const string NothingToPrintRule = CustomerStorageRuleNames.GoodsPrefix + "nothing_to_print";

    /// <summary>Regel: zu viele Güter für eine Liste.</summary>
    public const string TooManyGoodsRule = CustomerStorageRuleNames.GoodsPrefix + "too_many_to_print";

    /// <summary>Regel: das PDF lässt sich nicht erstellen.</summary>
    public const string NotPrintableRule = CustomerStorageRuleNames.GoodsPrefix + "not_printable";

    public async Task<Result<CustomerStoragePdf>> Handle(BuildGoodsList query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = CustomerStoragePermissions.EnsurePermission(currentUser, CustomerStoragePermissions.GoodsView);
        if (access.IsFailed)
        {
            return Result.Fail<CustomerStoragePdf>(access.Errors);
        }

        var customer = await CustomerGoodsLoading.CustomerAsync(names, query.CustomerId, cancellationToken).ConfigureAwait(false);
        if (customer.IsFailed)
        {
            return Result.Fail<CustomerStoragePdf>(customer.Errors);
        }

        var goods = await store.ListForPrintAsync(query.CustomerId, CustomerGoodsLimits.MaxPrintGoods + 1, cancellationToken).ConfigureAwait(false);
        if (goods.Count == 0)
        {
            return Result.Fail<CustomerStoragePdf>(CustomerStorageErrors.Rule(NothingToPrintRule, "Der Kunde hat keine Güter."));
        }

        if (goods.Count > CustomerGoodsLimits.MaxPrintGoods)
        {
            return Result.Fail<CustomerStoragePdf>(CustomerStorageErrors.Rule(
                TooManyGoodsRule,
                $"Der Kunde hat mehr als {WarehouseListFormat.Quantity(CustomerGoodsLimits.MaxPrintGoods)} Güter; die Güterliste fasst höchstens so viele."));
        }

        var lineIds = goods.Where(good => good.RentAccountLineId is { IsEmpty: false }).Select(good => good.RentAccountLineId!.Value).Distinct().ToList();
        var orders = lineIds.Count == 0
            ? new Dictionary<RentAccountLineId, GoodsLineOrder>()
            : await store.OrdersOfLinesAsync(lineIds, cancellationToken).ConfigureAwait(false);
        var view = await locations.GetAsync(cancellationToken).ConfigureAwait(false);
        var language = await LanguageAsync(customer.Value, cancellationToken).ConfigureAwait(false);
        var rows = goods
            .Select(good => new GoodsListRow(
                good,
                good.RentAccountLineId is { } line && orders.TryGetValue(line, out var order) ? order.OrderNumber : null,
                view.PathOf(good.LocationId)))
            .ToList();

        var today = clock.Today;
        var layout = await LayoutAsync(cancellationToken).ConfigureAwait(false);
        var parts = GoodsListComposer
            .ComposeParts(new GoodsListInput(customer.Value, language, rows, today), CustomerGoodsLimits.PrintPartGoods)
            .Select(document => WarehouseListLayout.WithLayout(document, layout))
            .ToList();

        try
        {
            var pdf = await RenderAsync(parts, cancellationToken).ConfigureAwait(false);
            return Result.Ok(new CustomerStoragePdf(pdf.Content, GoodsListComposer.FileName(customer.Value, today), pdf.PageCount));
        }
        catch (PrintDocumentException exception)
        {
            return Result.Fail<CustomerStoragePdf>(CustomerStorageErrors.Rule(NotPrintableRule, $"Das PDF lässt sich nicht erstellen: {exception.Message}"));
        }
    }

    /// <summary>Ein Teil wird direkt gesetzt; mehrere Teile der Reihe nach gesetzt und zusammengefügt.</summary>
    private async Task<RenderedPdf> RenderAsync(IReadOnlyList<PrintDocument> parts, CancellationToken cancellationToken)
    {
        if (parts.Count == 1)
        {
            return await renderer.RenderAsync(parts[0], cancellationToken).ConfigureAwait(false);
        }

        var files = new List<byte[]>(parts.Count);
        foreach (var part in parts)
        {
            files.Add((await renderer.RenderAsync(part, cancellationToken).ConfigureAwait(false)).Content);
        }

        return await merger.MergeAsync(files, parts[0].Title, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sprache der Adresse des Kunden (<c>usp_CUST_LL_GetCustRentGoods.sql:32</c>); ohne Adresse Deutsch.</summary>
    private async Task<string> LanguageAsync(WarehouseCustomer? customer, CancellationToken cancellationToken)
    {
        if (customer?.AddressId is not { } addressId || addressId == Guid.Empty)
        {
            return GoodsListComposer.DefaultLanguage;
        }

        var addresses = await names.GetAddressesAsync([addressId], cancellationToken).ConfigureAwait(false);
        return GoodsListComposer.Language(addresses.FirstOrDefault(address => address.Id == addressId)?.Language);
    }

    /// <summary>Layout des Bereichs des Benutzers; scheitert das Lesen, erscheint der Druck ohne Briefkopf.</summary>
    private async Task<WarehousePrintLayout?> LayoutAsync(CancellationToken cancellationToken)
    {
        Guid? department = null;
        if (names.IsAvailable && currentUser.Id is { } userId && userId.Value != Guid.Empty)
        {
            department = await names.GetUserDepartmentIdAsync(userId.Value, cancellationToken).ConfigureAwait(false);
        }

        var layout = await layouts.GetAsync(department, cancellationToken).ConfigureAwait(false);
        if (layout.IsFailed)
        {
            logger.LogWarning(
                "Güterliste drucken: Das Drucklayout des Bereichs {DepartmentId} liess sich nicht lesen ({Reason}); der Druck erscheint ohne Briefkopf.",
                department,
                string.Join("; ", layout.Errors.Select(error => error.Message)));
            return null;
        }

        return layout.Value;
    }
}

/// <summary>Eine Zeile der Güterliste.</summary>
/// <param name="Good">Gut.</param>
/// <param name="OrderNumber">Auftrags-Nr. der Lagermiete-Zeile; leer ohne Zeile.</param>
/// <param name="LocationPath">Pfad des Lagerorts; leer ohne Ort.</param>
public sealed record GoodsListRow(CustomerGood Good, int? OrderNumber, string LocationPath);

/// <summary>Was die Güterliste braucht.</summary>
/// <param name="Customer">Kunde; <c>null</c> ohne Kundenstamm.</param>
/// <param name="Language">Sprache <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c>.</param>
/// <param name="Rows">Güter in der Reihenfolge der Liste.</param>
/// <param name="PrintDate">Tag des Drucks.</param>
public sealed record GoodsListInput(WarehouseCustomer? Customer, string Language, IReadOnlyList<GoodsListRow> Rows, DateOnly PrintDate);

/// <summary>
/// Druckbild «Güterliste» (5.8): Nr., Etiketten-Nr., Auftrag, Beschreibung, Eigentümer, Menge, Rücknahme, Saldo,
/// Lagerort, Ersteinlagerung, dazu eine Summenzeile. Der Saldo ist der Bestand an Lager (ohne Lagerort 0) wie in
/// Maske und Korrektur; das Original druckte Menge minus Rücknahme auch für Güter ohne Lagerort (berichtigt).
/// Beschriftung in der Sprache der Adresse des Kunden; Querformat wie die Listen des Lagers.
/// </summary>
public static class GoodsListComposer
{
    /// <summary>Sprache ohne Adresse oder bei unbekanntem Wert.</summary>
    public const string DefaultLanguage = "de";

    private static readonly IReadOnlyDictionary<string, GoodsListLabels> _labels = new Dictionary<string, GoodsListLabels>(StringComparer.Ordinal)
    {
        ["de"] = new("Güterliste", "Kunde", "Gedruckt am", "Nr.", "Etiketten-Nr.", "Auftrag", "Beschreibung", "Eigentümer", "Menge", "Rücknahme", "Saldo", "Lagerort", "Ersteinlagerung", "Total", "Güter", "Teil", "von"),
        ["fr"] = new("Liste des biens", "Client", "Imprimé le", "N°", "N° d'étiquette", "Commande", "Description", "Propriétaire", "Quantité", "Reprise", "Solde", "Emplacement", "Premier stockage", "Total", "biens", "Partie", "sur"),
        ["it"] = new("Elenco dei beni", "Cliente", "Stampato il", "N.", "N. etichetta", "Ordine", "Descrizione", "Proprietario", "Quantità", "Ritiro", "Saldo", "Ubicazione", "Primo deposito", "Totale", "beni", "Parte", "di"),
        ["en"] = new("List of goods", "Customer", "Printed on", "No.", "Label no.", "Order", "Description", "Owner", "Quantity", "Returned", "Balance", "Location", "First stored", "Total", "goods", "Part", "of"),
    };

    /// <summary>Beschriftung der Sprache (unbekannt: Deutsch).</summary>
    public static GoodsListLabels Labels(string? language) => _labels[Language(language)];

    /// <summary>Sprache der Adresse als <c>de</c>, <c>fr</c>, <c>it</c> oder <c>en</c> (unbekannt: Deutsch).</summary>
    public static string Language(string? language)
    {
        var code = (language ?? string.Empty).Trim().ToLowerInvariant();
        return _labels.ContainsKey(code) ? code : DefaultLanguage;
    }

    /// <summary>Das Druckdokument mit allen Gütern in einer Tabelle und der Summenzeile.</summary>
    public static PrintDocument Compose(GoodsListInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        return Part(input, input.Rows, 1, 1);
    }

    /// <summary>
    /// Die Teile der Güterliste: je höchstens <paramref name="partSize"/> Güter in der Reihenfolge der Liste; jeder Teil
    /// trägt Kunde und Druckdatum, bei mehr als einem Teil zudem «Teil n von m»; die Summenzeile über alle Güter steht
    /// im letzten Teil. Ohne Güter ein Teil mit der Summenzeile.
    /// </summary>
    public static IReadOnlyList<PrintDocument> ComposeParts(GoodsListInput input, int partSize)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentOutOfRangeException.ThrowIfLessThan(partSize, 1);
        var count = Math.Max(1, (input.Rows.Count + partSize - 1) / partSize);
        var parts = new List<PrintDocument>(count);
        for (var index = 0; index < count; index++)
        {
            var rows = input.Rows.Skip(index * partSize).Take(partSize).ToList();
            parts.Add(Part(input, rows, index + 1, count));
        }

        return parts;
    }

    private static PrintDocument Part(GoodsListInput input, IReadOnlyList<GoodsListRow> partRows, int partNumber, int partCount)
    {
        var language = Language(input.Language);
        var labels = _labels[language];
        var columns = new PrintTableColumn[]
        {
            new(labels.Number, 16, PrintAlignment.Right),
            new(labels.LabelNumber, 18, PrintAlignment.Right),
            new(labels.Order, 20),
            new(labels.Description, 64),
            new(labels.Owner, 38),
            new(labels.Quantity, 16, PrintAlignment.Right),
            new(labels.Returned, 18, PrintAlignment.Right),
            new(labels.Balance, 16, PrintAlignment.Right),
            new(labels.Location, 45),
            new(labels.StoredSince, 22),
        };

        var rows = partRows
            .Select(row => new PrintTableRow(
            [
                row.Good.UniqueNumber.ToString(CultureInfo.InvariantCulture),
                row.Good.LabelNumber?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                row.OrderNumber is { } orderNumber ? WarehouseListFormat.OrderNumber(orderNumber) : string.Empty,
                row.Good.Description,
                row.Good.Owner,
                Quantity(row.Good.Quantity),
                Quantity(row.Good.ReturnedQuantity),
                Quantity(row.Good.Balance),
                row.LocationPath,
                row.Good.StoredSince is { } since ? WarehouseListFormat.Date(since) : string.Empty,
            ]))
            .ToList();
        if (partNumber == partCount)
        {
            rows.Add(new PrintTableRow(
                [
                    labels.Total,
                    $"{WarehouseListFormat.Quantity(input.Rows.Count)} {labels.GoodsCount}",
                    string.Empty,
                    string.Empty,
                    string.Empty,
                    Quantity(input.Rows.Sum(row => row.Good.Quantity)),
                    Quantity(input.Rows.Sum(row => row.Good.ReturnedQuantity)),
                    Quantity(input.Rows.Sum(row => row.Good.Balance)),
                    string.Empty,
                    string.Empty,
                ],
                PrintRowStyle.Total));
        }

        List<PrintInfoLine> info =
        [
            new PrintInfoLine(labels.Customer, CustomerText(input.Customer)),
            new PrintInfoLine(labels.PrintedOn, WarehouseListFormat.Date(input.PrintDate)),
        ];
        if (partCount > 1)
        {
            info.Add(new PrintInfoLine(
                labels.Part,
                $"{partNumber.ToString(CultureInfo.InvariantCulture)} {labels.PartOf} {partCount.ToString(CultureInfo.InvariantCulture)}"));
        }

        return new PrintDocument
        {
            Title = labels.Title,
            Language = language,
            Page = WarehouseListLayout.Landscape,
            Info = info,
            Blocks =
            [
                new PrintHeading(labels.Title, 2),
                new PrintTable(columns, rows),
            ],
        };
    }

    /// <summary>Dateiname «Güterliste-&lt;Kunden-Nr.&gt;.pdf», ohne Nummer mit dem Datum.</summary>
    public static string FileName(WarehouseCustomer? customer, DateOnly printDate) =>
        customer is { Number: > 0 }
            ? $"Güterliste-{customer.Number.ToString(CultureInfo.InvariantCulture)}.pdf"
            : $"Güterliste-{printDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.pdf";

    /// <summary>Menge wie in den Listen des Lagers (Tausendertrennung, höchstens zwei Nachkommastellen).</summary>
    public static string Quantity(decimal value) => WarehouseListFormat.Quantity(value);

    private static string CustomerText(WarehouseCustomer? customer) =>
        customer is null
            ? string.Empty
            : customer.Number > 0
                ? $"{customer.Number.ToString(CultureInfo.InvariantCulture)} {customer.Name}".Trim()
                : customer.Name;
}

/// <summary>Beschriftung der Güterliste in einer Sprache.</summary>
public sealed record GoodsListLabels(
    string Title,
    string Customer,
    string PrintedOn,
    string Number,
    string LabelNumber,
    string Order,
    string Description,
    string Owner,
    string Quantity,
    string Returned,
    string Balance,
    string Location,
    string StoredSince,
    string Total,
    string GoodsCount,
    string Part,
    string PartOf);
