using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Printing;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Application.Wms.Locations;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Printing.Ports;
using Helios.Modules.Warehouse.Application.Wms.Serials;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Printing;

// ---------------------------------------------------------------------------
// Prüfer
// ---------------------------------------------------------------------------

/// <summary>Auftrag und Etappe sind Pflicht.</summary>
public sealed class PrintWmsDeliveryNoteValidator : AbstractValidator<PrintWmsDeliveryNote>
{
    /// <summary>Regeln.</summary>
    public PrintWmsDeliveryNoteValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.TaskId).NotEmpty();
    }
}

/// <summary>Mindestens eine Seriennummer, keine leere Id, höchstens die einstellbare Obergrenze.</summary>
public sealed class PrintWmsSerialLabelsValidator : AbstractValidator<PrintWmsSerialLabels>
{
    /// <summary>Regeln.</summary>
    public PrintWmsSerialLabelsValidator()
    {
        RuleFor(command => command.SerialNumberIds)
            .NotNull()
            .Must(ids => ids is { Count: > 0 and <= WmsDeskSettings.MaxLabelsPerPrintLimit })
            .WithMessage($"Bitte 1 bis {WmsDeskSettings.MaxLabelsPerPrintLimit} Seriennummern wählen.")
            .Must(ids => ids is null || ids.All(id => id != Guid.Empty))
            .WithMessage("Eine Id ist leer.");
    }
}

/// <summary>Der Lagerort ist Pflicht.</summary>
public sealed class PrintWmsBinLabelsValidator : AbstractValidator<PrintWmsBinLabels>
{
    /// <summary>Regeln.</summary>
    public PrintWmsBinLabelsValidator()
    {
        RuleFor(query => query.LocationId).NotEmpty();
    }
}

/// <summary>Der Lagerkunde ist Pflicht (WR-M63).</summary>
public sealed class PrintWmsItemInfoSheetsValidator : AbstractValidator<PrintWmsItemInfoSheets>
{
    /// <summary>Regeln.</summary>
    public PrintWmsItemInfoSheetsValidator()
    {
        RuleFor(query => query.ClientId).NotEmpty();
        RuleFor(query => query.GroupId).Must(id => id != Guid.Empty).When(query => query.GroupId.HasValue);
        RuleFor(query => query.ItemId).Must(id => id != Guid.Empty).When(query => query.ItemId.HasValue);
    }
}

// ---------------------------------------------------------------------------
// Lieferschein WMS
// ---------------------------------------------------------------------------

/// <summary>
/// Lieferschein WMS (WR-M47 bis WR-M59) mit dem Recht der Maske «Auftrag» und nur für Etappen sichtbarer Lagerkunden
/// (WR-03, WR-M99; wie <c>GetDeliveryNoteData</c> und <c>ArchiveDeliveryNote</c> von Teil 1, geprüft vor dem Setzen);
/// mit Ablage an der Etappe über Teil 1 (<see cref="IWmsTaskDocumentStore"/>, ohne Dokumentablage die Ersatz-Ablage mit
/// Hinweis). Kein Statusvermerk (WR-M58). Scheitert die Ablage, kommt das PDF trotzdem, mit Grund und Hinweis.
/// </summary>
public sealed class PrintWmsDeliveryNoteHandler(
    WmsDeliveryNotePrinter printer,
    IWmsOrderReader reader,
    IWmsClientDirectory clients,
    IWmsTaskDocumentStore documents,
    IWmsDocumentArchive archive,
    ICurrentUser currentUser)
    : ICommandHandler<PrintWmsDeliveryNote, WmsDeliveryNoteResult>
{
    /// <summary>Hinweis, wenn in die Ersatz-Ablage von Teil 1 abgelegt wurde.</summary>
    public const string FallbackStoreWarning = "Abgelegt in der Ersatz-Ablage des WMS (die Dokumentablage ist nicht angeschlossen).";

    /// <inheritdoc />
    public async Task<Result<WmsDeliveryNoteResult>> Handle(PrintWmsDeliveryNote request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPrintPermissions.DeliveryNote);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        // Sichtbereich vor dem Setzen: ohne WMS-Teil dieses Auftrags «kein Lagerauftrag», sonst muss der Lagerkunde
        // der Etappe sichtbar sein. Hier und nicht im Printer, den auch das Portal (eigenes Konto, Teil 4) benutzt.
        var part = (await reader.GetTaskPartsAsync([request.TaskId], cancellationToken).ConfigureAwait(false)).FirstOrDefault();
        if (part is null || part.OrderId != request.OrderId)
        {
            return Result.Fail<WmsDeliveryNoteResult>(WmsDeliveryNotePrinter.TaskNotWms());
        }

        var visible = await WmsOrderAccess.EnsureVisibleAsync(clients, part.ClientId, cancellationToken).ConfigureAwait(false);
        if (visible.IsFailed)
        {
            return visible;
        }

        var rendered = await printer.RenderAsync(request.OrderId, request.TaskId, WmsDeliveryNoteVariant.DeliveryNote, null, cancellationToken)
            .ConfigureAwait(false);
        if (rendered.IsFailed)
        {
            return rendered.ToResult<WmsDeliveryNoteResult>();
        }

        var task = rendered.Value.Paper.Task;
        var fileName = WmsDeliveryNoteFactory.FileName(task.OrderNumber, task.TaskNumber);
        var content = rendered.Value.Pdf.Content;
        var warnings = new List<string>();
        Guid? documentId = null;
        string? notStored = null;
        if (request.StoreAtTask)
        {
            var stored = await documents.StoreAsync(
                    request.OrderId,
                    request.TaskId,
                    WmsTaskDocumentKind.DeliveryNote,
                    fileName,
                    "application/pdf",
                    content,
                    cancellationToken)
                .ConfigureAwait(false);
            if (stored.IsSuccess)
            {
                documentId = stored.Value;
                if (!archive.IsAvailable)
                {
                    warnings.Add(FallbackStoreWarning);
                }
            }
            else
            {
                notStored = stored.Errors.FirstOrDefault()?.Message ?? "Die Ablage ist gescheitert.";
                warnings.Add($"Nicht an der Etappe abgelegt: {notStored}");
            }
        }

        var pdf = new WmsPrintPdf(content, fileName, rendered.Value.Pdf.PageCount, warnings);
        return Result.Ok(new WmsDeliveryNoteResult(pdf, documentId.HasValue, documentId, notStored));
    }
}

// ---------------------------------------------------------------------------
// Seriennummer-Etiketten
// ---------------------------------------------------------------------------

/// <summary>
/// Seriennummer-Etiketten (WR-M60, berichtigt FW-01: die gewählten statt einer leeren Hilfstabelle). Nur Seriennummern
/// der Herkunft WMS sichtbarer Lagerkunden (WR-03); Nummern, die sich nicht als QR-Code setzen lassen, entfallen mit
/// Hinweis. Mit «gedruckt setzen» (Recht «Kundenartikel bearbeiten») wird das Kennzeichen der gedruckten gesetzt.
/// </summary>
public sealed class PrintWmsSerialLabelsHandler(
    IWmsScanLookup lookup,
    IWmsClientDirectory clients,
    IWmsSerialReader reader,
    IPdfRenderer renderer,
    IPdfMerger merger,
    WmsDeskSettings settings,
    ICurrentUser currentUser)
    : ICommandHandler<PrintWmsSerialLabels, WmsPrintPdf>
{
    /// <summary>Dateiname.</summary>
    public const string FileName = "Seriennummer-Etiketten.pdf";

    /// <inheritdoc />
    public async Task<Result<WmsPrintPdf>> Handle(PrintWmsSerialLabels request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPrintPermissions.ItemsView);
        if (allowed.IsSuccess && request.MarkPrinted)
        {
            allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPrintPermissions.ItemsEdit);
        }

        if (allowed.IsFailed)
        {
            return allowed;
        }

        var wanted = request.SerialNumberIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count > settings.MaxLabelsPerPrint)
        {
            return Result.Fail<WmsPrintPdf>(WmsPdfOutput.TooManyLabels(wanted.Count, settings.MaxLabelsPerPrint));
        }

        var visible = await WmsSerialCommandSupport.VisibleSerialIdsAsync(lookup, clients, wanted, cancellationToken).ConfigureAwait(false);
        var found = visible.Count == 0
            ? new Dictionary<Guid, WmsSerialLabelDto>()
            : (await reader.ListLabelsAsync(visible, cancellationToken).ConfigureAwait(false)).ToDictionary(label => label.SerialId);
        var ordered = wanted.Where(found.ContainsKey).Select(id => found[id]).ToList();
        if (ordered.Count == 0)
        {
            return Result.Fail<WmsPrintPdf>(new NotFoundError("Seriennummer", wanted.FirstOrDefault()));
        }

        var warnings = new List<string>();
        if (ordered.Count < wanted.Count)
        {
            warnings.Add($"{wanted.Count - ordered.Count} Seriennummern nicht gefunden oder nicht sichtbar.");
        }

        var printable = new List<WmsSerialLabelDto>(ordered.Count);
        foreach (var label in ordered)
        {
            var problem = PrintBarcodeRules.TextProblem(label.SerialNumber.Trim(), PrintBarcodeSymbology.QrCode);
            if (problem is null)
            {
                printable.Add(label);
            }
            else
            {
                warnings.Add($"Seriennummer «{label.SerialNumber}» nicht gedruckt: {problem}");
            }
        }

        if (printable.Count == 0)
        {
            return Result.Fail<WmsPrintPdf>(WarehouseErrors.Rule(WmsPrintRuleNames.NothingToPrint, "Keine der gewählten Seriennummern lässt sich drucken."));
        }

        var labels = printable
            .Select(label => new WmsSerialLabel(label.SerialNumber, label.ItemNumber, label.ItemName, label.ClientAbbreviation))
            .ToList();
        var pdf = await WmsPdfOutput.RenderChunkedAsync(
                renderer,
                merger,
                labels,
                WmsPdfOutput.PerDocument(labels.Count, WmsPdfOutput.SerialLabelsPerDocument, WmsLabelFactory.SerialBlocksPerLabel),
                chunk => WmsLabelFactory.SerialLabels(chunk, settings.SerialLabel),
                "Seriennummer-Etiketten",
                cancellationToken)
            .ConfigureAwait(false);
        if (pdf.IsFailed)
        {
            return pdf.ToResult<WmsPrintPdf>();
        }

        if (request.MarkPrinted)
        {
            await reader.MarkPrintedAsync([.. printable.Select(label => label.SerialId)], cancellationToken).ConfigureAwait(false);
        }

        return Result.Ok(new WmsPrintPdf(pdf.Value.Content, FileName, pdf.Value.PageCount, WmsPdfOutput.Limit(warnings)));
    }
}

// ---------------------------------------------------------------------------
// Lagerplatz-Etiketten
// ---------------------------------------------------------------------------

/// <summary>
/// Lagerplatz-Etiketten (WR-M62) des gewählten Orts und aller Fächer darunter im Sichtbereich (WR-M98), nur Fächer mit
/// vollständigem Platzcode, nach Platzcode; Fächer ohne vollständigen Code als Hinweisliste.
/// </summary>
public sealed class PrintWmsBinLabelsHandler(
    IWarehouseTreeReader trees,
    IWmsLocationCodes codes,
    IWarehouseNames names,
    IPdfRenderer renderer,
    IPdfMerger merger,
    WmsDeskSettings settings,
    ICurrentUser currentUser)
    : IQueryHandler<PrintWmsBinLabels, WmsPrintPdf>
{
    /// <summary>Dateiname.</summary>
    public const string FileName = "Lagerplatz-Etiketten.pdf";

    /// <inheritdoc />
    public async Task<Result<WmsPrintPdf>> Handle(PrintWmsBinLabels request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPrintPermissions.StockView);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var tree = await trees.LoadAsync(cancellationToken).ConfigureAwait(false);
        var locationId = StorageLocationId.From(request.LocationId);
        if (tree.Find(locationId) is null)
        {
            return Result.Fail<WmsPrintPdf>(WarehouseErrors.LocationNotFound(request.LocationId));
        }

        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        if (!scope.CanSee(tree, locationId))
        {
            return Result.Fail<WmsPrintPdf>(WarehouseErrors.NotVisible());
        }

        var bins = await codes.ListBinsUnderAsync(request.LocationId, WmsLocationLimits.MaxLabels, cancellationToken).ConfigureAwait(false);
        if (bins.Count > WmsLocationLimits.MaxLabels)
        {
            return Result.Fail<WmsPrintPdf>(WmsPdfOutput.TooManyLabels(bins.Count, settings.MaxLabelsPerPrint));
        }

        var shown = bins.Where(bin => !bin.IsDeleted && scope.CanSee(tree, StorageLocationId.From(bin.LocationId))).ToList();
        var withCode = shown
            .Where(bin => bin.HasCode)
            .OrderBy(bin => bin.Code, StringComparer.OrdinalIgnoreCase)
            .ThenBy(bin => bin.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var warnings = shown
            .Where(bin => !bin.HasCode)
            .OrderBy(bin => bin.Path, StringComparer.OrdinalIgnoreCase)
            .Select(bin => $"Ohne vollständigen Platzcode: {bin.Display}")
            .ToList();
        if (withCode.Count == 0)
        {
            return Result.Fail<WmsPrintPdf>(WarehouseErrors.Rule(
                WmsPrintRuleNames.NoBinsWithCode,
                "Unter diesem Lagerort gibt es kein Fach mit vollständigem Platzcode (Lager-Geschoss-Regal-Fach)."));
        }

        if (withCode.Count > settings.MaxLabelsPerPrint)
        {
            return Result.Fail<WmsPrintPdf>(WmsPdfOutput.TooManyLabels(withCode.Count, settings.MaxLabelsPerPrint));
        }

        var (width, height) = WmsLabelFactory.BinBarcodeSize(settings.BinLabel);
        var labels = new List<WmsBinLabel>(withCode.Count);
        foreach (var bin in withCode)
        {
            var problem = PrintBarcodeRules.TextProblem(bin.Code, PrintBarcodeSymbology.Code128)
                ?? PrintBarcodeRules.ModuleProblem(bin.Code, PrintBarcodeSymbology.Code128, width, height);
            if (problem is null)
            {
                labels.Add(new WmsBinLabel(bin.Code, WmsPrintRules.BinLevel(bin.Abbreviation)));
            }
            else
            {
                warnings.Add($"Platzcode «{bin.Code}» nicht gedruckt: {problem}");
            }
        }

        if (labels.Count == 0)
        {
            return Result.Fail<WmsPrintPdf>(WarehouseErrors.Rule(WmsPrintRuleNames.NothingToPrint, "Keiner der Platzcodes lässt sich als Code 128 drucken."));
        }

        var pdf = await WmsPdfOutput.RenderChunkedAsync(
                renderer,
                merger,
                labels,
                WmsPdfOutput.PerDocument(labels.Count, WmsPdfOutput.BinLabelsPerDocument, WmsLabelFactory.BinBlocksPerLabel),
                chunk => WmsLabelFactory.BinLabels(chunk, settings.BinLabel),
                "Lagerplatz-Etiketten",
                cancellationToken)
            .ConfigureAwait(false);
        return pdf.IsFailed
            ? pdf.ToResult<WmsPrintPdf>()
            : Result.Ok(new WmsPrintPdf(pdf.Value.Content, FileName, pdf.Value.PageCount, WmsPdfOutput.Limit(warnings)));
    }
}

// ---------------------------------------------------------------------------
// Infoblatt
// ---------------------------------------------------------------------------

/// <summary>
/// Infoblätter (WR-M63; berichtigt FW-23: «mit Seriennummer» leer = alle) der nicht gelöschten Kundenartikel eines
/// sichtbaren Lagerkunden, optional Gruppe oder ein Artikel, nach Artikelnummer. Bilder, die kein PNG oder JPEG sind
/// oder sich nicht setzen lassen, entfallen mit Hinweis.
/// </summary>
public sealed class PrintWmsItemInfoSheetsHandler(
    IWmsClientDirectory clients,
    IWmsItemReadStore items,
    IWmsSerialQueries queries,
    IWmsItemCatalog catalog,
    IWarehousePrintLayoutSource layouts,
    IPdfRenderer renderer,
    IPdfMerger merger,
    WmsDeskSettings settings,
    ICurrentUser currentUser)
    : IQueryHandler<PrintWmsItemInfoSheets, WmsPrintPdf>
{
    /// <summary>Ids je Seite der Suche.</summary>
    public const int SearchPageSize = 500;

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <inheritdoc />
    public async Task<Result<WmsPrintPdf>> Handle(PrintWmsItemInfoSheets request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var allowed = WarehousePermissions.EnsurePermission(currentUser, WmsPrintPermissions.ItemsView);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        var client = await clients.GetAsync(request.ClientId, cancellationToken).ConfigureAwait(false);
        var visible = await clients.GetVisibleClientIdsAsync(cancellationToken).ConfigureAwait(false);
        if (client is null || client.IsDeleted || !WmsSerialAccess.CanSee(visible, client.Id))
        {
            return Result.Fail<WmsPrintPdf>(WmsSerialAccess.ClientNotFound(request.ClientId));
        }

        var ids = await SelectAsync(request, cancellationToken).ConfigureAwait(false);
        if (ids.IsFailed)
        {
            return ids.ToResult<WmsPrintPdf>();
        }

        if (ids.Value.Count == 0)
        {
            return Result.Fail<WmsPrintPdf>(WarehouseErrors.Rule(WmsPrintRuleNames.NothingToPrint, "Für diese Auswahl gibt es keine Kundenartikel."));
        }

        var layout = await layouts.GetAsync(client.DepartmentId, cancellationToken).ConfigureAwait(false);
        if (layout.IsFailed)
        {
            return layout.ToResult<WmsPrintPdf>();
        }

        var warnings = new List<string>();
        var parts = new List<RenderedPdf>();
        var budget = new PictureBudget(WmsPdfOutput.PictureBudgetBytes);
        long renderedBytes = 0;
        var perDocument = WmsPdfOutput.PerDocument(ids.Value.Count, WmsPdfOutput.SheetsPerDocument, WmsLabelFactory.InfoSheetBlocksPerSheet);
        foreach (var chunk in ids.Value.Chunk(perDocument))
        {
            var sheets = await SheetsAsync(chunk, warnings, budget, cancellationToken).ConfigureAwait(false);
            if (sheets.Count == 0)
            {
                continue;
            }

            var part = await WmsPdfOutput.RenderAsync(renderer, WmsLabelFactory.InfoSheets(sheets, layout.Value), cancellationToken).ConfigureAwait(false);
            if (part.IsFailed && sheets.Any(sheet => sheet.Picture is not null))
            {
                // Ein Bild lässt sich nicht setzen (beschädigt, zu viele Bildpunkte): diese Blätter ohne Bilder.
                warnings.Add($"Bilder der Artikel {sheets[0].ItemNumber} bis {sheets[^1].ItemNumber} nicht druckbar; ohne Bilder gedruckt.");
                var bare = sheets.Select(sheet => sheet with { Picture = null }).ToList();
                part = await WmsPdfOutput.RenderAsync(renderer, WmsLabelFactory.InfoSheets(bare, layout.Value), cancellationToken).ConfigureAwait(false);
            }

            if (part.IsFailed)
            {
                return part.ToResult<WmsPrintPdf>();
            }

            // Früh abbrechen, sobald die Teile zusammen über der Grenze des Zusammenfügens liegen (nicht erst danach).
            renderedBytes += part.Value.Content.Length;
            if (renderedBytes > PdfMergeLimits.MaxTotalBytes)
            {
                return Result.Fail<WmsPrintPdf>(WmsPdfOutput.TooLarge());
            }

            parts.Add(part.Value);
        }

        if (parts.Count == 0)
        {
            return Result.Fail<WmsPrintPdf>(WarehouseErrors.Rule(WmsPrintRuleNames.NothingToPrint, "Für diese Auswahl gibt es keine Kundenartikel."));
        }

        if (budget.Skipped > 0)
        {
            warnings.Insert(0, string.Create(
                CultureInfo.InvariantCulture,
                $"Ab Artikel {budget.FirstSkipped} ohne Bild gedruckt ({budget.Skipped} {(budget.Skipped == 1 ? "Blatt" : "Blätter")}): die Bilder ergäben zusammen mehr als {WmsPdfOutput.PictureBudgetBytes / (1024 * 1024)} MB."));
        }

        var pdf = await WmsPdfOutput.MergeAsync(merger, parts, "Artikelinfoblatt", cancellationToken).ConfigureAwait(false);
        if (pdf.IsFailed)
        {
            return pdf.ToResult<WmsPrintPdf>();
        }

        var fileName = WarehouseListFormat.FileName("Artikelinfoblatt", string.IsNullOrWhiteSpace(client.Abbreviation) ? client.Name : client.Abbreviation);
        return Result.Ok(new WmsPrintPdf(pdf.Value.Content, fileName, pdf.Value.PageCount, WmsPdfOutput.Limit(warnings)));
    }

    /// <summary>Die Ids nach Artikelnummer, gefiltert nach «mit Seriennummer»; mehr als die Obergrenze → «Bitte Auswahl einschränken».</summary>
    private async Task<Result<IReadOnlyList<Guid>>> SelectAsync(PrintWmsItemInfoSheets request, CancellationToken cancellationToken)
    {
        var query = new WmsItemQuery(
            request.ClientId,
            request.ItemId,
            null,
            null,
            request.GroupId,
            null,
            null,
            null,
            OnlyActive: false,
            WmsAvailabilityFilter.None,
            WmsItemSort.Number,
            Descending: false);
        var result = new List<Guid>();
        for (var skip = 0; ; skip += SearchPageSize)
        {
            var page = await items.SearchAsync(query, skip, SearchPageSize, cancellationToken).ConfigureAwait(false);
            if (skip == 0 && request.WithSerialNumbers is null && page.TotalCount > settings.MaxLabelsPerPrint)
            {
                return Result.Fail<IReadOnlyList<Guid>>(WmsPdfOutput.TooManyLabels(page.TotalCount, settings.MaxLabelsPerPrint));
            }

            if (page.ItemIds.Count == 0)
            {
                break;
            }

            if (request.WithSerialNumbers is { } withSerials)
            {
                var flags = (await items.ListByIdsAsync(page.ItemIds, cancellationToken).ConfigureAwait(false))
                    .ToDictionary(item => item.Id.Value, item => item.HasSerialNumbers);
                result.AddRange(page.ItemIds.Where(id => flags.TryGetValue(id, out var has) && has == withSerials));
            }
            else
            {
                result.AddRange(page.ItemIds);
            }

            if (result.Count > settings.MaxLabelsPerPrint)
            {
                return Result.Fail<IReadOnlyList<Guid>>(WmsPdfOutput.TooManyLabels(result.Count, settings.MaxLabelsPerPrint));
            }

            if (page.ItemIds.Count < SearchPageSize || skip + SearchPageSize >= page.TotalCount)
            {
                break;
            }
        }

        return Result.Ok<IReadOnlyList<Guid>>(result);
    }

    /// <summary>Die Blätter eines Teils in der Reihenfolge der Ids, mit dem ersten Bild, wenn es PNG oder JPEG ist.</summary>
    private async Task<List<WmsInfoSheet>> SheetsAsync(IReadOnlyList<Guid> ids, List<string> warnings, PictureBudget budget, CancellationToken cancellationToken)
    {
        var found = (await queries.ListItemSheetsAsync(ids, WmsValues.DefaultLanguage, cancellationToken).ConfigureAwait(false))
            .ToDictionary(sheet => sheet.ItemId);
        var sheets = new List<WmsInfoSheet>(ids.Count);
        foreach (var id in ids)
        {
            if (!found.TryGetValue(id, out var sheet))
            {
                continue;
            }

            var picture = sheet.HasPicture ? await PictureAsync(sheet, warnings, budget, cancellationToken).ConfigureAwait(false) : null;
            sheets.Add(new WmsInfoSheet(
                sheet.ItemNumber,
                sheet.ClientName,
                sheet.ItemName,
                sheet.LengthCm,
                sheet.WidthCm,
                sheet.HeightCm,
                sheet.Color,
                sheet.Material,
                picture));
        }

        return sheets;
    }

    private async Task<PrintImage?> PictureAsync(WmsItemInfoSheetDto sheet, List<string> warnings, PictureBudget budget, CancellationToken cancellationToken)
    {
        if (budget.IsExhausted)
        {
            // Nach Erschöpfen des Budgets wird kein Bild mehr gelesen; ein einziger Hinweis zählt die Blätter.
            budget.Skip(sheet.ItemNumber);
            return null;
        }

        var picture = await catalog.OpenFirstPictureAsync(sheet.ItemId, cancellationToken).ConfigureAwait(false);
        if (picture is null)
        {
            return null;
        }

        await using var stream = picture.Content;
        using var buffer = new MemoryStream();
        var chunk = new byte[81_920];
        int read;
        while ((read = await stream.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > PrintBarcodeRules.PictureMaxBytes)
            {
                warnings.Add($"Bild von {sheet.ItemNumber} grösser als 10 MB; ohne Bild gedruckt.");
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        var content = buffer.ToArray();
        var isPng = content.AsSpan().StartsWith(PngSignature);
        var isJpeg = content.Length > 3 && content[0] == 0xFF && content[1] == 0xD8 && content[2] == 0xFF;
        if (!isPng && !isJpeg)
        {
            warnings.Add($"Bild von {sheet.ItemNumber} ist kein PNG oder JPEG; ohne Bild gedruckt.");
            return null;
        }

        if (!budget.TryTake(content.Length))
        {
            budget.Skip(sheet.ItemNumber);
            return null;
        }

        return new PrintImage(content, isPng ? "image/png" : "image/jpeg");
    }

    /// <summary>Bytes der Bilder eines Drucks; erschöpft, sobald ein Bild nicht mehr passt (danach keines mehr).</summary>
    private sealed class PictureBudget(long bytes)
    {
        private long _remaining = bytes;

        public bool IsExhausted { get; private set; }

        public int Skipped { get; private set; }

        public string? FirstSkipped { get; private set; }

        public bool TryTake(long length)
        {
            if (IsExhausted || length > _remaining)
            {
                IsExhausted = true;
                return false;
            }

            _remaining -= length;
            return true;
        }

        public void Skip(string itemNumber)
        {
            FirstSkipped ??= itemNumber;
            Skipped++;
        }
    }
}

// ---------------------------------------------------------------------------
// Fähigkeiten
// ---------------------------------------------------------------------------

/// <summary>Was der Druck kann; verlangt nur eine Anmeldung (<c>V</c> M-7).</summary>
public sealed class GetWmsDeskCapabilitiesHandler(
    IWmsTaskPaperSource papers,
    IWmsDocumentArchive archive,
    IWmsOrderGateway orders,
    WmsDeskSettings settings,
    ICurrentUser currentUser)
    : IQueryHandler<GetWmsDeskCapabilities, WmsDeskCapabilitiesDto>
{
    /// <inheritdoc />
    public Task<Result<WmsDeskCapabilitiesDto>> Handle(GetWmsDeskCapabilities request, CancellationToken cancellationToken)
    {
        var signedIn = WarehousePermissions.EnsureSignedIn(currentUser);
        return Task.FromResult(signedIn.IsFailed
            ? signedIn.ToResult<WmsDeskCapabilitiesDto>()
            : Result.Ok(new WmsDeskCapabilitiesDto(papers.IsAvailable, archive.IsAvailable, orders.IsAvailable, settings.StoreDeliveryNoteByDefault)));
    }
}
