using FluentResults;
using Helios.Api.Integration.Warehouse.Core;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.Project.Application.DossierOrders;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using MediatR;

namespace Helios.Api.Integration.Warehouse.Rental;

/// <summary>
/// <see cref="IRentDossierDirectory"/> (Entwurf Mietkonto 6.3; Gesamtplan 3.2): Checklisten über
/// <see cref="GetOrderChecklistFlags"/> (je Abfrage höchstens 200 Aufträge), Verknüpfung über
/// <see cref="EnsureDossierOrderLink"/>, Suche offener Ziel-Dossiers über <see cref="SearchDossierOptions"/>
/// mit <see cref="GetDossierSummaries"/> für die Ids der Seite (die Auswahlzeile trägt weder Sachbearbeiter
/// noch Sperre). Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Die Lesemethoden kennen kein <c>Result</c>: Ein Fehler des Dossiers bricht mit einer Ausnahme ab. Die
/// Verknüpfung reicht Fehler unverändert zurück.
/// </remarks>
internal sealed class RentDossierDirectoryAdapter(ISender sender) : IRentDossierDirectory
{
    public bool IsAvailable => true;

    public async Task<IReadOnlyList<RentOrderChecklist>> GetOrderChecklistsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken cancellationToken)
    {
        var result = new List<RentOrderChecklist>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(orderIds))
        {
            var flags = await sender.Send(new GetOrderChecklistFlags(chunk), cancellationToken);
            if (flags.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(GetOrderChecklistFlags), flags);
            }

            result.AddRange(flags.Value.Select(flag => new RentOrderChecklist(flag.OrderId, flag.DossierId, flag.ChecklistId)));
        }

        return result;
    }

    public async Task<Result> EnsureOrderLinkAsync(Guid dossierId, Guid orderId, Guid? checklistId, CancellationToken cancellationToken)
    {
        var link = await sender.Send(new EnsureDossierOrderLink(dossierId, orderId, checklistId), cancellationToken);
        return link.IsFailed ? Result.Fail(link.Errors) : Result.Ok();
    }

    public async Task<RentDossierPage> SearchOpenAsync(string? search, Guid departmentId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var options = await sender.Send(
            new SearchDossierOptions(search, departmentId == Guid.Empty ? null : departmentId, OnlyOpen: true, page, pageSize),
            cancellationToken);
        if (options.IsFailed)
        {
            throw WarehouseIntegrationFailure.Of(nameof(SearchDossierOptions), options);
        }

        var ids = options.Value.Items.Select(option => option.Id).ToList();
        var byId = new Dictionary<Guid, WarehouseDossier>();
        foreach (var chunk in WarehouseIntegrationIds.Chunks(ids))
        {
            var summaries = await sender.Send(new GetDossierSummaries(chunk), cancellationToken);
            if (summaries.IsFailed)
            {
                throw WarehouseIntegrationFailure.Of(nameof(GetDossierSummaries), summaries);
            }

            foreach (var dossier in summaries.Value)
            {
                byId[dossier.Id] = new WarehouseDossier(
                    dossier.Id,
                    dossier.Number,
                    dossier.Name1,
                    dossier.DepartmentId,
                    dossier.BranchId,
                    dossier.CustomerId,
                    dossier.Responsibles.ResponsibleUserId,
                    dossier.IsActive,
                    dossier.IsOpen,
                    dossier.IsLocked,
                    dossier.IsDeleted);
            }
        }

        // Reihenfolge der Suche (Nummer absteigend); ein Dossier ohne Kurzangaben fehlt auf der Seite.
        return new RentDossierPage([.. ids.Where(byId.ContainsKey).Select(id => byId[id])], options.Value.TotalCount);
    }
}
