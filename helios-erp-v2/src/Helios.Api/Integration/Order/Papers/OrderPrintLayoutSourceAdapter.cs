using FluentResults;
using Helios.Modules.Document.Application.PrintLayouts;
using Helios.Modules.Order.Application.Papers;
using MediatR;

namespace Helios.Api.Integration.Order.Papers;

/// <summary>
/// Adapter des Ports <see cref="IOrderPrintLayoutSource"/> (Auftrag → Dokumente; Geschäftskern-Vertrag
/// M-4) über <see cref="GetEffectivePrintLayout"/> ohne Druckvorlage: Vorgabe des Bereichs, sonst der
/// Firma, sonst die eingebaute Vorgabe. Fehler gehen unverändert zurück.
/// </summary>
internal sealed class OrderPrintLayoutSourceAdapter(ISender sender) : IOrderPrintLayoutSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<OrderPrintLayout?>> GetAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var layout = await sender.Send(new GetEffectivePrintLayout(TemplateId: null, DepartmentId: departmentId == Guid.Empty ? null : departmentId), cancellationToken);
        return layout.IsFailed
            ? Result.Fail<OrderPrintLayout?>(layout.Errors)
            : Result.Ok<OrderPrintLayout?>(new OrderPrintLayout(layout.Value.Name, layout.Value.Page, layout.Value.Letterhead));
    }
}
