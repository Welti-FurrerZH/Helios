using FluentResults;
using Helios.Modules.Disposition.Application.AgencyOrders;
using Helios.Modules.Document.Application.PrintLayouts;
using MediatR;

namespace Helios.Api.Integration.Disposition;

/// <summary>
/// Adapter des Ports <see cref="IAgencyOrderPrintLayoutSource"/> (Disposition → Dokumente;
/// Geschäftskern-Vertrag M-4) über <see cref="GetEffectivePrintLayout"/> ohne Druckvorlage: Vorgabe
/// des Bereichs, sonst der Firma, sonst die eingebaute Vorgabe. Fehler gehen unverändert zurück.
/// </summary>
internal sealed class AgencyOrderPrintLayoutSourceAdapter(ISender sender) : IAgencyOrderPrintLayoutSource
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<Result<AgencyOrderPrintLayout?>> GetAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        var layout = await sender.Send(new GetEffectivePrintLayout(TemplateId: null, DepartmentId: departmentId == Guid.Empty ? null : departmentId), cancellationToken);
        return layout.IsFailed
            ? Result.Fail<AgencyOrderPrintLayout?>(layout.Errors)
            : Result.Ok<AgencyOrderPrintLayout?>(new AgencyOrderPrintLayout(layout.Value.Name, layout.Value.Page, layout.Value.Letterhead));
    }
}
