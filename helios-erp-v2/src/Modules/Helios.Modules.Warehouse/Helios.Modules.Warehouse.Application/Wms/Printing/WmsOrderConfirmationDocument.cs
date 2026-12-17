using FluentResults;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Printing;

/// <summary>Art der Bestätigung des Portals (Teil 4 B-10): Auftrag = Variante 2, Reservation = 3, Änderung = 4.</summary>
public enum WmsConfirmationKind
{
    /// <summary>Auftragsbestätigung.</summary>
    Order = 1,

    /// <summary>Reservationsbestätigung (Status 14).</summary>
    Reservation = 2,

    /// <summary>Änderungsbestätigung.</summary>
    Change = 3,
}

/// <summary>Ein PDF mit Dateiname (Teil 4 B-10).</summary>
public sealed record WmsPdf(string FileName, byte[] Content);

/// <summary>
/// Bestätigungs-PDF des Portals mit der Vorlage «Lieferschein WMS» (Teil 4 B-10, Original <c>@IsDelivery = 0</c>,
/// <c>BL:1037</c>; Entwurf Teil 2 6.4). Modulintern: prüft keine Rechte (der Aufrufer hat den Portal-Systembenutzer)
/// und speichert nichts.
/// </summary>
public interface IWmsOrderConfirmationDocument
{
    /// <summary>Setzt die Bestätigung der Etappe in der Sprache des Kontos.</summary>
    Task<Result<WmsPdf>> RenderAsync(Guid orderId, Guid taskId, WmsConfirmationKind kind, string language, CancellationToken cancellationToken);
}

/// <summary>
/// Umsetzung über <see cref="WmsDeliveryNotePrinter"/> (P-WD1, Teil 1, Drucklayout). Das Datum im Dateinamen ist wie im
/// Original das Etappendatum (<c>dtmDateFrom</c>, <c>BLW/clsWMSApiAccount.cs:1098-1105</c>); ohne Datum der Tag des Drucks.
/// </summary>
public sealed class WmsOrderConfirmationDocument(WmsDeliveryNotePrinter printer, IDateTimeProvider clock) : IWmsOrderConfirmationDocument
{
    /// <inheritdoc />
    public async Task<Result<WmsPdf>> RenderAsync(Guid orderId, Guid taskId, WmsConfirmationKind kind, string language, CancellationToken cancellationToken)
    {
        var variant = VariantOf(kind);
        var rendered = await printer.RenderAsync(orderId, taskId, variant, language, cancellationToken).ConfigureAwait(false);
        if (rendered.IsFailed)
        {
            return rendered.ToResult<WmsPdf>();
        }

        var task = rendered.Value.Paper.Task;
        var fileName = WmsDeliveryNoteFactory.ConfirmationFileName(
            variant,
            WmsDeliveryNoteFactory.CompanyOf(rendered.Value.Layout),
            task.DateFrom ?? clock.Today,
            task.OrderNumber,
            task.TaskNumber);
        return Result.Ok(new WmsPdf(fileName, rendered.Value.Pdf.Content));
    }

    /// <summary>Art der Bestätigung → Variante der Vorlage.</summary>
    public static WmsDeliveryNoteVariant VariantOf(WmsConfirmationKind kind) => kind switch
    {
        WmsConfirmationKind.Reservation => WmsDeliveryNoteVariant.ReservationConfirmation,
        WmsConfirmationKind.Change => WmsDeliveryNoteVariant.ChangeConfirmation,
        _ => WmsDeliveryNoteVariant.OrderConfirmation,
    };
}
