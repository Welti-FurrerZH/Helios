using FluentResults;
using Helios.Modules.Document.Application.PrintLayouts;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Shared.Application.Printing;
using MediatR;

namespace Helios.Api.Integration.Quotation.OfferPrinting;

/// <summary>
/// Adapter des Ports <see cref="IOfferPrintLayoutSource"/> (Offerte → Dokumente; Geschäftskern-Vertrag
/// M-4) über <see cref="GetEffectivePrintLayout"/>: das Layout der Druckvorlage, sonst die Vorgabe
/// des Bereichs der Offerte, sonst die der Firma.
/// </summary>
internal sealed class OfferPrintLayoutSourceAdapter(ISender sender) : IOfferPrintLayoutSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<OfferPrintLayout?>> GetEffectiveAsync(Guid templateId, Guid? departmentId, CancellationToken cancellationToken)
    {
        var query = new GetEffectivePrintLayout(
            templateId == Guid.Empty ? null : templateId,
            departmentId is { } department && department != Guid.Empty ? department : null);
        var result = await sender.Send(query, cancellationToken);
        if (result.IsFailed)
        {
            return Result.Fail<OfferPrintLayout?>(result.Errors);
        }

        // Seiteneinrichtung und Briefkopf so, wie ApplyTo des Anbieters sie in ein Dokument setzt.
        var layout = result.Value;
        var applied = layout.ApplyTo(new PrintDocument { Title = string.Empty });
        return Result.Ok<OfferPrintLayout?>(new OfferPrintLayout(
            layout.LayoutId,
            layout.Name,
            layout.Source,
            applied.Page,
            applied.Letterhead ?? new PrintLetterhead()));
    }
}
