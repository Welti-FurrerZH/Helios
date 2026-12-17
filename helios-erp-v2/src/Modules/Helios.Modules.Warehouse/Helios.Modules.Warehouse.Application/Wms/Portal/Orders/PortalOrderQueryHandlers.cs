using System.Globalization;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Printing;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using Helios.Modules.Warehouse.Domain.Wms.Portal.Rules;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Wms.Portal.Orders;

/// <summary>
/// Auftragsliste (WR-P38, WR-P39; Original <c>GetOrder</c> <c>OR:106-417</c>): immer nur der Lagerkunde des Kontos;
/// Seite und Sortierung nach fester Liste.
/// </summary>
public sealed class SearchPortalOrdersHandler(
    IPortalAccessGuard guard,
    IWmsPortalOrderDirectory directory,
    IPortalAccountLookup accounts,
    IDateTimeProvider clock) : IQueryHandler<SearchPortalOrders, PagedResult<PortalOrderDto>>
{
    public async Task<Result<PagedResult<PortalOrderDto>>> Handle(SearchPortalOrders request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.OrdersRead);
        if (principal.IsFailed)
        {
            return principal.ToResult<PagedResult<PortalOrderDto>>();
        }

        var query = request.Query;
        var pageSize = Math.Clamp(query.PageSize, 1, PortalOrderLimits.MaxPageSize);
        var page = Math.Max(1, query.Page);
        var sort = PortalOrderSorting.Parse(query.SortBy) ?? WmsPortalOrderSort.Title;
        var found = await directory.SearchAsync(principal.Value.WmsClientId, query.Filter, page, pageSize, sort, query.Descending, cancellationToken)
            .ConfigureAwait(false);
        var views = await PortalOrderViews.ResolveCreatorsAsync(found.Items.Take(pageSize).ToList(), accounts, cancellationToken).ConfigureAwait(false);
        var today = clock.Today;
        return Result.Ok(PagedResult<PortalOrderDto>.Create(
            views.Select(view => PortalOrderViews.ToDto(view, today)).ToList(),
            page,
            pageSize,
            found.TotalCount));
    }
}

/// <summary>Einzelansicht; fremd oder unbekannt: 404 (WR-P23).</summary>
public sealed class GetPortalOrderHandler(
    IPortalAccessGuard guard,
    IWmsPortalOrderDirectory directory,
    IPortalAccountLookup accounts,
    IDateTimeProvider clock) : IQueryHandler<GetPortalOrder, PortalOrderDto>
{
    public async Task<Result<PortalOrderDto>> Handle(GetPortalOrder request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.OrdersRead);
        if (principal.IsFailed)
        {
            return principal.ToResult<PortalOrderDto>();
        }

        var view = await directory.GetAsync(principal.Value.WmsClientId, request.Id, cancellationToken).ConfigureAwait(false);
        if (view is null)
        {
            return Result.Fail<PortalOrderDto>(PortalOrderErrors.OrderNotFound(request.Id));
        }

        var resolved = await PortalOrderViews.ResolveCreatorsAsync([view], accounts, cancellationToken).ConfigureAwait(false);
        return Result.Ok(PortalOrderViews.ToDto(resolved[0], clock.Today));
    }
}

/// <summary>Ein Dokument des Auftrags; fremd oder unbekannt: 404.</summary>
public sealed class OpenPortalOrderDocumentHandler(IPortalAccessGuard guard, IWmsPortalOrderDirectory directory)
    : IQueryHandler<OpenPortalOrderDocument, WmsDocumentContent>
{
    public async Task<Result<WmsDocumentContent>> Handle(OpenPortalOrderDocument request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.OrdersRead);
        if (principal.IsFailed)
        {
            return principal.ToResult<WmsDocumentContent>();
        }

        var content = await directory.OpenDocumentAsync(principal.Value.WmsClientId, request.OrderId, request.DocumentId, cancellationToken)
            .ConfigureAwait(false);
        return content is null
            ? Result.Fail<WmsDocumentContent>(PortalOrderErrors.DocumentNotFound(request.DocumentId))
            : Result.Ok(content);
    }
}

/// <summary>
/// Bestätigung als PDF zum Herunterladen (5.10 Punkt 5, B-10): gleiche Vorlage wie die Mail, aber keine Mail. Eine
/// Reservation (Status 14) erscheint als Reservationsbestätigung, sonst als Auftragsbestätigung.
/// </summary>
public sealed class GetPortalOrderConfirmationHandler(
    IPortalAccessGuard guard,
    IWmsPortalOrderDirectory directory,
    IWmsOrderConfirmationDocument confirmations) : IQueryHandler<GetPortalOrderConfirmation, WmsPdf>
{
    public async Task<Result<WmsPdf>> Handle(GetPortalOrderConfirmation request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.OrdersRead);
        if (principal.IsFailed)
        {
            return principal.ToResult<WmsPdf>();
        }

        var view = await directory.GetAsync(principal.Value.WmsClientId, request.OrderId, cancellationToken).ConfigureAwait(false);
        if (view is null)
        {
            return Result.Fail<WmsPdf>(PortalOrderErrors.OrderNotFound(request.OrderId));
        }

        var kind = view.TaskStatus == PortalOrderStatus.Reservation ? WmsConfirmationKind.Reservation : WmsConfirmationKind.Order;
        return await confirmations.RenderAsync(view.OrderId, view.TaskId, kind, PortalLanguages.Of(principal.Value.Language), cancellationToken)
            .ConfigureAwait(false);
    }
}

/// <summary>Kostenstellen (WR-P43; Original <c>GetCostcenter</c> <c>OR:467-524</c>): ohne leere, ohne Doppel, sortiert.</summary>
public sealed class ListPortalCostCentersHandler(IPortalAccessGuard guard, IWmsPortalOrderDirectory directory)
    : IQueryHandler<ListPortalCostCenters, IReadOnlyList<string>>
{
    public async Task<Result<IReadOnlyList<string>>> Handle(ListPortalCostCenters request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var principal = guard.Require(PortalFunctions.CostCentersRead);
        if (principal.IsFailed)
        {
            return principal.ToResult<IReadOnlyList<string>>();
        }

        var costCenters = await directory.ListCostCentersAsync(principal.Value.WmsClientId, cancellationToken).ConfigureAwait(false);
        return Result.Ok(Normalize(costCenters));
    }

    /// <summary>Getrimmt, ohne leere, ohne Doppel (ohne Rücksicht auf Gross-/Kleinschreibung), sortiert, begrenzt.</summary>
    public static IReadOnlyList<string> Normalize(IEnumerable<string?> costCenters)
    {
        ArgumentNullException.ThrowIfNull(costCenters);
        var comparer = StringComparer.Create(CultureInfo.InvariantCulture, ignoreCase: true);
        return costCenters
            .Select(value => value?.Trim() ?? string.Empty)
            .Where(value => value.Length > 0)
            .Distinct(comparer)
            .Order(comparer)
            .Take(PortalOrderLimits.MaxCostCenters)
            .ToList();
    }
}

/// <summary>Sprache der Dokumente und Mails: Sprache des Kontos, sonst Deutsch.</summary>
public static class PortalLanguages
{
    /// <summary>Vorgabe.</summary>
    public const string Default = WmsValues.DefaultLanguage;

    /// <summary>Eine der Sprachen des WMS (<see cref="WmsValues.Languages"/>); alles andere Deutsch.</summary>
    public static string Of(string? language)
    {
        var code = (language ?? string.Empty).Trim().ToLowerInvariant();
        if (code.Length > 2)
        {
            code = code[..2];
        }

        return WmsValues.Languages.Contains(code) ? code : Default;
    }
}
