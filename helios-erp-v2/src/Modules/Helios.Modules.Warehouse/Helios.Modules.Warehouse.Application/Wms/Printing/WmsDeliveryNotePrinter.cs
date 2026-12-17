using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Printing.Ports;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Printing;

/// <summary>Ein gesetzter Lieferschein mit seiner Quelle und dem benutzten Drucklayout.</summary>
public sealed record WmsDeliveryNoteRendering(RenderedPdf Pdf, WmsDeliveryNotePaper Paper, WarehousePrintLayout? Layout);

/// <summary>
/// Setzt den Lieferschein WMS einer Etappe (Maske «Auftrag» und Bestätigungen des Portals): Angaben des Auftrags über
/// P-WD1, Zeilen und Texte des Lagerkunden über Teil 1 (<see cref="IWmsDeliveryNoteData"/>), Drucklayout des betreuenden
/// Bereichs des Lagerkunden (WR-M56). Prüft keine Rechte (das tut der Aufrufer) und speichert nichts.
/// </summary>
public sealed class WmsDeliveryNotePrinter(
    IWmsTaskPaperSource papers,
    IWmsDeliveryNoteData notes,
    IWarehousePrintLayoutSource layouts,
    IPdfRenderer renderer,
    IDateTimeProvider clock)
{
    /// <summary>Setzt den Lieferschein; <paramref name="language"/> leer = Sprache des Kunden (Vorgabe Deutsch).</summary>
    public async Task<Result<WmsDeliveryNoteRendering>> RenderAsync(
        Guid orderId,
        Guid taskId,
        WmsDeliveryNoteVariant variant,
        string? language,
        CancellationToken cancellationToken)
    {
        if (!papers.IsAvailable)
        {
            return Result.Fail<WmsDeliveryNoteRendering>(IntegrationErrors.Unavailable(UnavailableWmsTaskPaperSource.PortName));
        }

        var facts = await papers.GetAsync(orderId, taskId, cancellationToken).ConfigureAwait(false);
        if (facts.IsFailed)
        {
            return facts.ToResult<WmsDeliveryNoteRendering>();
        }

        var paperLanguage = string.IsNullOrWhiteSpace(language) ? facts.Value.CustomerLanguage : language.Trim().ToLowerInvariant();
        paperLanguage = string.IsNullOrWhiteSpace(paperLanguage) ? "de" : paperLanguage;

        // WR-M47: Nur Etappen eines Lagerauftrags; Teil 1 meldet «nicht gefunden», wenn die Etappe keinen hat.
        var data = await notes.GetAsync(taskId, paperLanguage, cancellationToken).ConfigureAwait(false);
        if (data.IsFailed)
        {
            return data.HasError<NotFoundError>()
                ? Result.Fail<WmsDeliveryNoteRendering>(TaskNotWms())
                : data.ToResult<WmsDeliveryNoteRendering>();
        }

        if (data.Value.OrderId != orderId)
        {
            return Result.Fail<WmsDeliveryNoteRendering>(TaskNotWms());
        }

        var layout = await layouts.GetAsync(data.Value.Client?.DepartmentId ?? facts.Value.DepartmentId, cancellationToken).ConfigureAwait(false);
        if (layout.IsFailed)
        {
            return layout.ToResult<WmsDeliveryNoteRendering>();
        }

        var paper = new WmsDeliveryNotePaper(facts.Value, data.Value.Client, data.Value.Lines, paperLanguage);
        var document = WmsDeliveryNoteFactory.Build(paper, variant, layout.Value, clock.Today);
        var pdf = await WmsPdfOutput.RenderAsync(renderer, document, cancellationToken).ConfigureAwait(false);
        return pdf.IsFailed
            ? pdf.ToResult<WmsDeliveryNoteRendering>()
            : Result.Ok(new WmsDeliveryNoteRendering(pdf.Value, paper, layout.Value));
    }

    /// <summary>Fehler «die Etappe gehört zu keinem Lagerauftrag dieses Auftrags» (WR-M47).</summary>
    internal static BusinessRuleError TaskNotWms() =>
        WarehouseErrors.Rule(
            WmsPrintRuleNames.TaskNotWms,
            "Die Etappe gehört zu keinem Lagerauftrag dieses Auftrags; der Lieferschein WMS ist nur für Lageraufträge.");
}
