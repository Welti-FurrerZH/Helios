using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Order.Application.Orders;

// Angebote des Auftrags an Dossier, Offerte und Finanzen (Geschäftskern-Vertrag 2.4; V-14). Die
// Abfragen verlangen nur eine Anmeldung und liefern Kurzangaben ohne Namen und Beträge (K-1).

/// <summary>Alle nicht gelöschten Aufträge eines Dossiers samt Unteraufträgen, nach Nummer (Vertrag 2.4; Port P-3).</summary>
public sealed record ListOrdersOfDossier(Guid DossierId) : IQuery<IReadOnlyList<OrderSummaryDto>>;

public sealed class ListOrdersOfDossierHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    ICurrentUser currentUser)
    : IQueryHandler<ListOrdersOfDossier, IReadOnlyList<OrderSummaryDto>>
{
    public async Task<Result<IReadOnlyList<OrderSummaryDto>>> Handle(ListOrdersOfDossier query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        IReadOnlyList<OrderEntry> found = query.DossierId == Guid.Empty ? [] : await orders.ListByDossierAsync(query.DossierId, cancellationToken);
        return Result.Ok(await OrderSummaries.ToSummariesAsync(found, tasks, cancellationToken));
    }
}

/// <summary>Alle nicht gelöschten Aufträge einer Offerte, nach Nummer (Vertrag 2.4; Oberfläche der Offerte).</summary>
public sealed record ListOrdersOfQuotation(Guid QuotationId) : IQuery<IReadOnlyList<OrderSummaryDto>>;

public sealed class ListOrdersOfQuotationHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    ICurrentUser currentUser)
    : IQueryHandler<ListOrdersOfQuotation, IReadOnlyList<OrderSummaryDto>>
{
    public async Task<Result<IReadOnlyList<OrderSummaryDto>>> Handle(ListOrdersOfQuotation query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        IReadOnlyList<OrderEntry> found = query.QuotationId == Guid.Empty ? [] : await orders.ListByQuotationAsync(query.QuotationId, cancellationToken);
        return Result.Ok(await OrderSummaries.ToSummariesAsync(found, tasks, cancellationToken));
    }
}

internal static class OrderSummaries
{
    /// <summary>Kurzangaben mit der Anzahl Etappen, gezählt in einem Zugriff für alle Aufträge.</summary>
    public static async Task<IReadOnlyList<OrderSummaryDto>> ToSummariesAsync(
        IReadOnlyList<OrderEntry> found,
        IOrderTaskRepository tasks,
        CancellationToken cancellationToken)
    {
        if (found.Count == 0)
        {
            return [];
        }

        var counts = await tasks.CountByOrdersAsync(found.Select(order => order.Id).ToList(), cancellationToken);
        return found
            .Select(order => order.ToSummary(counts.TryGetValue(order.Id, out var count) ? count : 0))
            .ToList();
    }
}

/// <summary>
/// Ids der Dossiers mit mindestens einem nicht gelöschten Auftrag, der alle Kriterien erfüllt, nach
/// Id; höchstens <paramref name="Limit"/> + 1, damit der Aufrufer «mehr» erkennt (Vertrag 2.4; Port P-4).
/// </summary>
/// <param name="Criteria">Die Kriterien.</param>
/// <param name="Limit">Höchstzahl, 1 bis 10'000.</param>
public sealed record FindDossierIdsByOrderCriteria(OrderDossierCriteria Criteria, int Limit) : IQuery<IReadOnlyList<Guid>>
{
    /// <summary>Grösste zulässige Höchstzahl.</summary>
    public const int MaxLimit = 10_000;
}

public sealed class FindDossierIdsByOrderCriteriaValidator : AbstractValidator<FindDossierIdsByOrderCriteria>
{
    public FindDossierIdsByOrderCriteriaValidator()
    {
        RuleFor(query => query.Criteria).NotNull();
        RuleFor(query => query.Limit).InclusiveBetween(1, FindDossierIdsByOrderCriteria.MaxLimit).WithMessage(OrderMessages.LimitInvalid);
    }
}

public sealed class FindDossierIdsByOrderCriteriaHandler(IOrderEntryRepository orders, ICurrentUser currentUser)
    : IQueryHandler<FindDossierIdsByOrderCriteria, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(FindDossierIdsByOrderCriteria query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var criteria = query.Criteria;
        var search = new OrderDossierSearch
        {
            OrderNumberFrom = criteria.OrderNumberFrom,
            OrderNumberTo = criteria.OrderNumberTo,
            OrderTitle = Trimmed(criteria.OrderTitle),
            TaskDateFrom = criteria.TaskDateFrom,
            TaskDateTo = criteria.TaskDateTo,
            CustomerReference = Trimmed(criteria.CustomerReference),
            VolumeM3 = criteria.VolumeM3,
            CarrierType = criteria.CarrierType,
            EtsCity = Trimmed(criteria.EtsCity),
            EtaCity = Trimmed(criteria.EtaCity),
            LoadingCity = Trimmed(criteria.LoadingCity),
            UnloadingCity = Trimmed(criteria.UnloadingCity),
        };

        var ids = await orders.FindDossierIdsAsync(search, query.Limit + 1, cancellationToken);
        return Result.Ok(ids);
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>
/// Anzahl nicht gelöschter Aufträge eines Dossiers und spätestes «Datum von» ihrer Etappen (Vertrag
/// 2.4; Port P-5; <c>P/usp_PROJ_GetMaxDateForClosing.sql</c>).
/// </summary>
public sealed record GetDossierOrderFacts(Guid DossierId) : IQuery<DossierOrderFactsDto>;

public sealed class GetDossierOrderFactsHandler(IOrderEntryRepository orders, ICurrentUser currentUser)
    : IQueryHandler<GetDossierOrderFacts, DossierOrderFactsDto>
{
    public async Task<Result<DossierOrderFactsDto>> Handle(GetDossierOrderFacts query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        if (query.DossierId == Guid.Empty)
        {
            return Result.Ok(new DossierOrderFactsDto(0, null));
        }

        var facts = await orders.GetDossierFactsAsync(query.DossierId, cancellationToken);
        return Result.Ok(new DossierOrderFactsDto(facts.OrderCount, facts.LatestTaskDate));
    }
}

/// <summary>
/// Ob ein nicht gelöschter Auftrag die Währung verwendet (Löschsperre der Währung, Reg. C-004;
/// Vertrag V-14). Gleich wie die Abfrage der Offerte; aufgerufen über den Port des Moduls Finanzen.
/// </summary>
public sealed record IsCurrencyUsed(Guid CurrencyId) : IQuery<bool>;

public sealed class IsCurrencyUsedHandler(IOrderEntryRepository orders, ICurrentUser currentUser) : IQueryHandler<IsCurrencyUsed, bool>
{
    public async Task<Result<bool>> Handle(IsCurrencyUsed query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        return query.CurrencyId == Guid.Empty
            ? Result.Ok(false)
            : Result.Ok(await orders.IsCurrencyUsedAsync(query.CurrencyId, cancellationToken));
    }
}

/// <summary>
/// Abgleich mit der Offerte (Vertrag 1.2 S-5, 2.4): meldet für jeden nicht gelöschten Auftrag mit
/// Offerte <c>MarkOrderedAsync</c> und für jeden in den letzten 30 Tagen gelöschten
/// <c>ReleaseOrderedAsync</c>. Beide Meldungen sind wiederholbar. Ersetzt
/// <c>P/usp_SYST_JOB_UpdQuationStatusAfterTransfer.sql:21-25</c>; läuft täglich (V-09) und auf Verlangen.
/// </summary>
public sealed record ReconcileQuotationLinks : ICommand<ReconcileQuotationLinksResult>
{
    /// <summary>Wie weit zurück gelöschte Aufträge der Offerte gemeldet werden.</summary>
    public static readonly TimeSpan DeletedWindow = TimeSpan.FromDays(30);
}

public sealed class ReconcileQuotationLinksHandler(
    IOrderEntryRepository orders,
    IQuotationHandoverSource quotations,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<ReconcileQuotationLinksHandler> logger)
    : ICommandHandler<ReconcileQuotationLinks, ReconcileQuotationLinksResult>
{
    public async Task<Result<ReconcileQuotationLinksResult>> Handle(ReconcileQuotationLinks command, CancellationToken cancellationToken)
    {
        var permission = OrderSupport.EnsurePermission(currentUser, OrderAdministratorPermission.Key);
        if (permission.IsFailed)
        {
            return permission;
        }

        // Ohne angeschlossene Offerte gibt es nichts zu melden (die Ersatz-Umsetzung meldet «ohne Wirkung»).
        if (!quotations.IsAvailable)
        {
            return Result.Ok(new ReconcileQuotationLinksResult(0, 0, 0));
        }

        var links = await orders.ListQuotationLinksAsync(clock.UtcNow - ReconcileQuotationLinks.DeletedWindow, cancellationToken);
        int marked = 0, released = 0, failed = 0;
        foreach (var link in links)
        {
            var result = link.IsDeleted
                ? await quotations.ReleaseOrderedAsync(link.QuotationId, link.OrderId.Value, cancellationToken)
                : await quotations.MarkOrderedAsync(link.QuotationId, link.OrderId.Value, cancellationToken);
            if (result.IsFailed)
            {
                failed++;
            }
            else if (link.IsDeleted)
            {
                released++;
            }
            else
            {
                marked++;
            }
        }

        if (failed > 0)
        {
            logger.LogWarning("Abgleich mit der Offerte: {Failed} von {Total} Meldungen sind gescheitert.", failed, links.Count);
        }

        return Result.Ok(new ReconcileQuotationLinksResult(marked, released, failed));
    }
}
