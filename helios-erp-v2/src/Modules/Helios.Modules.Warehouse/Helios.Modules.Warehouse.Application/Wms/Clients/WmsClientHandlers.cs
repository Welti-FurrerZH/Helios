using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Application.Wms.Clients;

/// <summary>Liste der Lagerkunden mit Kundennamen (Maske «Lagerkunde»).</summary>
public sealed class SearchWmsClientsHandler(IWmsClientReadStore store, IWarehouseNames names, ICurrentUser currentUser)
    : IQueryHandler<SearchWmsClients, PagedResult<WmsClientRowDto>>
{
    public async Task<Result<PagedResult<WmsClientRowDto>>> Handle(SearchWmsClients query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ClientsView);
        if (access.IsFailed)
        {
            return Result.Fail<PagedResult<WmsClientRowDto>>(access.Errors);
        }

        var page = Math.Clamp(query.Page, 1, WmsClientLimits.MaxPage);
        var pageSize = Math.Clamp(query.PageSize, 1, WmsClientLimits.MaxPageSize);
        var found = await store.SearchAsync(query.Search, query.IncludeDeleted, (page - 1) * pageSize, pageSize, cancellationToken)
            .ConfigureAwait(false);
        var customers = await CustomersAsync(names, found.Clients.Select(client => client.CustomerId), cancellationToken).ConfigureAwait(false);
        var rows = found.Clients
            .Select(client => new WmsClientRowDto(
                client.Id.Value,
                client.Version,
                client.Number,
                client.Abbreviation,
                client.Name,
                client.CustomerId,
                customers.TryGetValue(client.CustomerId, out var customer) ? customer.Name : string.Empty,
                client.DepartmentId,
                client.BranchId,
                client.OrderGroup,
                client.Email,
                client.IsActive,
                client.IsDeleted))
            .ToList();
        return Result.Ok(PagedResult<WmsClientRowDto>.Create(rows, page, pageSize, found.TotalCount));
    }

    internal static async Task<IReadOnlyDictionary<Guid, WarehouseCustomer>> CustomersAsync(
        IWarehouseNames names,
        IEnumerable<Guid> customerIds,
        CancellationToken ct)
    {
        var ids = customerIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (!names.IsAvailable || ids.Count == 0)
        {
            return new Dictionary<Guid, WarehouseCustomer>();
        }

        var customers = await names.GetCustomersAsync(ids, ct).ConfigureAwait(false);
        return customers.GroupBy(customer => customer.Id).ToDictionary(group => group.Key, group => group.First());
    }
}

/// <summary>Ein Lagerkunde mit Sparten, Texten und dem Hinweis nach WR-02.</summary>
public sealed class GetWmsClientHandler(IWmsClientReadStore store, IWarehouseNames names, ICurrentUser currentUser)
    : IQueryHandler<GetWmsClient, WmsClientDto>
{
    public async Task<Result<WmsClientDto>> Handle(GetWmsClient query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ClientsView);
        if (access.IsFailed)
        {
            return Result.Fail<WmsClientDto>(access.Errors);
        }

        var client = await store.FindAsync(query.Id, cancellationToken).ConfigureAwait(false);
        if (client is null)
        {
            return Result.Fail<WmsClientDto>(WmsClientSupport.NotFound(query.Id));
        }

        var branches = client.IsDeleted ? [] : await store.ListBranchesAsync(query.Id, cancellationToken).ConfigureAwait(false);
        var customers = await SearchWmsClientsHandler.CustomersAsync(names, [client.CustomerId], cancellationToken).ConfigureAwait(false);
        var customer = customers.GetValueOrDefault(client.CustomerId);
        return Result.Ok(new WmsClientDto(
            client.Id.Value,
            client.Version,
            client.Number,
            client.Abbreviation,
            client.Name,
            client.CustomerId,
            customer?.Name ?? string.Empty,
            customer?.Number,
            client.DepartmentId,
            client.BranchId,
            client.ResponsibleUserId,
            client.ConsultantUserId,
            client.SalesUserId,
            client.OrderChecklistId,
            client.Email,
            WmsClientSupport.TextsOf(client),
            client.OrderGroup,
            client.DefaultDistanceId?.Value,
            client.Notes,
            client.IsActive,
            client.IsDeleted,
            client.LegacyId,
            WmsClientSupport.NumberHint(client.Number, customer),
            [.. branches.Select(branch => new WmsClientBranchDto(
                branch.Id.Value, branch.Number, branch.Abbreviation, branch.Name, branch.Notes, branch.LegacyId))]));
    }
}

/// <summary>
/// Anlegen und Ändern eines Lagerkunden (WR-01, WR-02, WR-05): Nummer eindeutig unter nicht gelöschten, Kunde aktiv,
/// Sparte des Bereichs, Distanz des Lagerkunden. Geprüft wird nur, was sich ändert; ein später inaktiv gewordener Kunde
/// sperrt das Ändern anderer Felder nicht. Zuständige statt der festen Benutzer des Originals (F-WK-20).
/// </summary>
public sealed class SaveWmsClientHandler(
    IWmsClientRepository clients,
    IWmsClientReadStore store,
    IWarehouseNames names,
    ICurrentUser currentUser)
    : ICommandHandler<SaveWmsClient, Guid>
{
    public async Task<Result<Guid>> Handle(SaveWmsClient command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ClientsEdit);
        if (access.IsFailed)
        {
            return Result.Fail<Guid>(access.Errors);
        }

        var input = command.Input;
        WmsClient? client = null;
        if (command.Id is { } id)
        {
            client = await clients.GetAsync(WmsClientId.From(id), cancellationToken).ConfigureAwait(false);
            if (client is null)
            {
                return Result.Fail<Guid>(WmsClientSupport.NotFound(id));
            }

            if (command.ExpectedVersion is not { } version || client.Version != version)
            {
                return Result.Fail<Guid>(WmsClientSupport.Changed());
            }
        }

        var checks = await CheckAsync(client, input, cancellationToken).ConfigureAwait(false);
        if (checks.IsFailed)
        {
            return Result.Fail<Guid>(checks.Errors);
        }

        try
        {
            var data = WmsClientSupport.Data(input);
            if (client is null)
            {
                client = WmsClient.Create(WmsClientId.New(), data);
                client.SetActive(input.IsActive);
                clients.Add(client);
            }
            else
            {
                client.Update(data);
                client.SetActive(input.IsActive);
                clients.Update(client);
            }

            return Result.Ok(client.Id.Value);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(WarehouseErrors.FromException(exception));
        }
    }

    private async Task<Result> CheckAsync(WmsClient? current, WmsClientInput input, CancellationToken ct)
    {
        if (input.Number > 0 && (current is null || current.Number != input.Number)
            && await clients.NumberExistsAsync(input.Number, current?.Id, ct).ConfigureAwait(false))
        {
            return Result.Fail(WarehouseErrors.Rule(WmsRuleNames.ClientNumberExists, $"Die Nummer {input.Number} hat schon ein anderer Lagerkunde."));
        }

        if (input.CustomerId != Guid.Empty && (current is null || current.CustomerId != input.CustomerId))
        {
            var customer = await WmsClientSupport.EnsureCustomerAsync(names, input.CustomerId, ct).ConfigureAwait(false);
            if (customer.IsFailed)
            {
                return customer;
            }
        }

        if (input.DepartmentId != Guid.Empty && input.BranchId != Guid.Empty
            && (current is null || current.DepartmentId != input.DepartmentId || current.BranchId != input.BranchId))
        {
            var department = await WmsClientSupport.EnsureDepartmentAsync(names, input.DepartmentId, input.BranchId, ct).ConfigureAwait(false);
            if (department.IsFailed)
            {
                return department;
            }
        }

        if (input.DefaultDistanceId is { } distance && distance != Guid.Empty
            && (current is null || current.DefaultDistanceId?.Value != distance)
            && (current is null || !await store.DistanceBelongsToAsync(current.Id.Value, distance, ct).ConfigureAwait(false)))
        {
            return Result.Fail(WarehouseErrors.Rule(
                WmsClientRuleNames.DistanceNotOfClient,
                "Die Distanz gehört nicht zum Preismodell dieses Lagerkunden."));
        }

        return Result.Ok();
    }
}

/// <summary>Löscht einen Lagerkunden weich, nur ohne Bestand seiner Kundenartikel und ohne offene Zeilen (WR-04).</summary>
public sealed class DeleteWmsClientHandler(IWmsClientRepository clients, IWmsClientReadStore store, ICurrentUser currentUser)
    : ICommandHandler<DeleteWmsClient>
{
    public async Task<Result> Handle(DeleteWmsClient command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ClientsDelete);
        if (access.IsFailed)
        {
            return access;
        }

        var client = await clients.GetAsync(WmsClientId.From(command.Id), cancellationToken).ConfigureAwait(false);
        if (client is null)
        {
            return Result.Fail(WmsClientSupport.NotFound(command.Id));
        }

        if (client.Version != command.ExpectedVersion)
        {
            return Result.Fail(WmsClientSupport.Changed());
        }

        if (await store.HasStockAsync(command.Id, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(WarehouseErrors.Rule(
                WmsRuleNames.ClientNotDeletable,
                $"Der Lagerkunde «{client.Name}» hat Kundenartikel an Lager und lässt sich nicht löschen."));
        }

        if (await store.HasOpenLinesAsync(command.Id, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(WarehouseErrors.Rule(
                WmsRuleNames.ClientNotDeletable,
                $"Der Lagerkunde «{client.Name}» hat offene Kundenartikel-Zeilen in Lageraufträgen und lässt sich nicht löschen."));
        }

        clients.Remove(client);
        return Result.Ok();
    }
}

/// <summary>Anlegen und Ändern einer Sparte (WR-03: Nummer &gt; 0 und eindeutig je Lagerkunde, Name Pflicht).</summary>
public sealed class SaveWmsClientBranchHandler(IWmsClientRepository clients, ICurrentUser currentUser)
    : ICommandHandler<SaveWmsClientBranch, Guid>
{
    public async Task<Result<Guid>> Handle(SaveWmsClientBranch command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ClientsEdit);
        if (access.IsFailed)
        {
            return Result.Fail<Guid>(access.Errors);
        }

        var client = await clients.GetAsync(WmsClientId.From(command.ClientId), cancellationToken).ConfigureAwait(false);
        if (client is null)
        {
            return Result.Fail<Guid>(WmsClientSupport.NotFound(command.ClientId));
        }

        try
        {
            Guid branchId;
            if (command.BranchId is { } existing)
            {
                client.UpdateBranch(WmsClientBranchId.From(existing), command.Number, command.Abbreviation, command.Name, command.Notes);
                branchId = existing;
            }
            else
            {
                branchId = client.AddBranch(command.Number, command.Abbreviation, command.Name, command.Notes).Id.Value;
            }

            clients.Update(client);
            return Result.Ok(branchId);
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(WarehouseErrors.FromException(exception));
        }
    }
}

/// <summary>Löscht eine Sparte weich, nur ohne nicht gelöschte WMS-Aufträge dieser Sparte (WR-03).</summary>
public sealed class DeleteWmsClientBranchHandler(IWmsClientRepository clients, IWmsClientReadStore store, ICurrentUser currentUser)
    : ICommandHandler<DeleteWmsClientBranch>
{
    public async Task<Result> Handle(DeleteWmsClientBranch command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var access = WarehousePermissions.EnsurePermission(currentUser, WmsPermissions.ClientsDelete);
        if (access.IsFailed)
        {
            return access;
        }

        var client = await clients.GetAsync(WmsClientId.From(command.ClientId), cancellationToken).ConfigureAwait(false);
        if (client is null)
        {
            return Result.Fail(WmsClientSupport.NotFound(command.ClientId));
        }

        var branch = client.Branches.FirstOrDefault(candidate => candidate.Id.Value == command.BranchId);
        if (branch is null)
        {
            return Result.Fail(new NotFoundError("Sparte", command.BranchId));
        }

        if (await store.BranchHasOrdersAsync(command.ClientId, command.BranchId, cancellationToken).ConfigureAwait(false))
        {
            return Result.Fail(WarehouseErrors.Rule(
                WmsRuleNames.BranchNotDeletable,
                $"Auf der Sparte «{branch.Name}» stehen Lageraufträge; sie lässt sich nicht löschen."));
        }

        try
        {
            client.RemoveBranch(branch.Id);
            clients.Update(client);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(WarehouseErrors.FromException(exception));
        }
    }
}
