using FluentResults;
using Helios.Modules.Order.Application.Integration.WmsPrint;
using Helios.Modules.Warehouse.Application.Wms.Printing.Ports;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Wms.Printing;

/// <summary>
/// Port P-WD1 des WMS-Drucks über die Abfrage <see cref="GetWmsTaskPaperFacts"/> des Auftrags (nur Anmeldung, liest
/// ausschliesslich). Fehler des Auftrags (nicht gefunden, nicht angemeldet) gibt der Adapter unverändert weiter.
/// </summary>
internal sealed class WmsTaskPaperSourceAdapter(ISender sender) : IWmsTaskPaperSource
{
    public bool IsAvailable => true;

    public async Task<Result<WmsTaskPaperFacts>> GetAsync(Guid orderId, Guid taskId, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetWmsTaskPaperFacts(orderId, taskId), cancellationToken);
        return result.IsFailed ? result.ToResult<WmsTaskPaperFacts>() : Result.Ok(Map(result.Value));
    }

    private static WmsTaskPaperFacts Map(WmsTaskPaperFactsDto facts) =>
        new(
            facts.OrderId,
            facts.OrderNumber,
            facts.OrderTitle,
            facts.DossierNumber,
            facts.DepartmentId,
            facts.CustomerId,
            facts.CustomerLanguage,
            facts.OrderingPartyName,
            facts.ResponsibleName,
            facts.ResponsiblePhone,
            facts.ContactName,
            facts.ContactPhone,
            facts.TaskId,
            facts.TaskNumber,
            facts.TaskName,
            facts.DateFrom,
            facts.DateTo,
            facts.DepotTimeFrom,
            facts.CustomerTimeFrom,
            facts.DateTimeText,
            facts.IsShownInScheduling,
            facts.RemarkRichText,
            facts.Instruction,
            [.. facts.Addresses.Select(address => new WmsPaperAddress(address.Kind, address.PostalCode, address.City, address.Street))]);
}
