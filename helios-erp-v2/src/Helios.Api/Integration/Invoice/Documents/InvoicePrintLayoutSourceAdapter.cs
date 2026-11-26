using FluentResults;
using Helios.Modules.Document.Application.PrintLayouts;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Shared.Application.Printing;
using MediatR;

namespace Helios.Api.Integration.Invoice.Documents;

/// <summary>
/// Adapter des Ports <see cref="IInvoicePrintLayoutSource"/> (Rechnung → Dokumente): das wirksame
/// Drucklayout über <see cref="GetEffectivePrintLayout"/>. Die Rangfolge (Vorlage, Bereich, Firma,
/// eingebaute Vorgabe) bestimmt das Modul Dokumente.
/// </summary>
internal sealed class InvoicePrintLayoutSourceAdapter(ISender sender) : IInvoicePrintLayoutSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<InvoicePrintLayout?>> GetEffectiveAsync(Guid? templateId, Guid? departmentId, CancellationToken cancellationToken)
    {
        var query = new GetEffectivePrintLayout(
            templateId is { } template && template != Guid.Empty ? template : null,
            departmentId is { } department && department != Guid.Empty ? department : null);
        var result = await sender.Send(query, cancellationToken);
        if (result.IsFailed)
        {
            return Result.Fail<InvoicePrintLayout?>(result.Errors);
        }

        // Seiteneinrichtung und Briefkopf so, wie ApplyTo des Anbieters sie in ein Dokument setzt.
        var layout = result.Value;
        var applied = layout.ApplyTo(new PrintDocument { Title = string.Empty });
        return Result.Ok<InvoicePrintLayout?>(new InvoicePrintLayout(
            layout.LayoutId,
            layout.Name,
            layout.Source,
            applied.Page,
            applied.Letterhead ?? new PrintLetterhead()));
    }
}
