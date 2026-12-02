using FluentResults;
using Helios.Modules.Document.Application.PrintLayouts;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Shared.Application.Printing;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Core;

/// <summary>
/// <see cref="IWarehousePrintLayoutSource"/> (Gesamtplan 3.1): <c>GetEffectivePrintLayout</c> ohne
/// Druckvorlage (Vorgabe des Bereichs → der Firma → eingebaut), Zuordnung wie
/// <c>InvoicePrintLayoutSourceAdapter</c>.
/// </summary>
internal sealed class WarehousePrintLayoutSourceAdapter(ISender sender) : IWarehousePrintLayoutSource
{
    public bool IsAvailable => true;

    public async Task<Result<WarehousePrintLayout?>> GetAsync(Guid? departmentId, CancellationToken cancellationToken)
    {
        var query = new GetEffectivePrintLayout(
            TemplateId: null,
            DepartmentId: departmentId is { } department && department != Guid.Empty ? department : null);
        var result = await sender.Send(query, cancellationToken);
        if (result.IsFailed)
        {
            return Result.Fail<WarehousePrintLayout?>(result.Errors);
        }

        // Seiteneinrichtung und Briefkopf so, wie ApplyTo des Anbieters sie in ein Dokument setzt.
        var layout = result.Value;
        var applied = layout.ApplyTo(new PrintDocument { Title = string.Empty });
        return Result.Ok<WarehousePrintLayout?>(new WarehousePrintLayout(
            layout.LayoutId,
            layout.Name,
            layout.Source,
            applied.Page,
            applied.Letterhead ?? new PrintLetterhead()));
    }
}
