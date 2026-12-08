using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Integration.CustomerStorage;

// Abfragen des Auftrags für das Kundenlager (Entwurf Kundenlager 6.2, 8.3; Paket LZ der Lager-Welle W2,
// Auftragsteil von K2). Nur lesen, ohne Route, nur über ISender (Adapter
// CustomerStorageOrderDirectoryAdapter, Paket KV); sie verlangen nur eine Anmeldung (keine Beträge,
// Vertrag M-9). Listen nach Ids umfassen höchstens 200 Ids (Vertrag K-6).

/// <summary>Ein Auftrag für das Kundenlager.</summary>
/// <param name="Id">Der Auftrag.</param>
/// <param name="Number">Seine Nummer.</param>
/// <param name="Title">Titel.</param>
/// <param name="OrderDate">Auftragsdatum.</param>
/// <param name="DepartmentId">Bereich.</param>
/// <param name="BranchId">Sparte.</param>
/// <param name="CustomerId">Debitor.</param>
/// <param name="CustomerAddressId">Adresse des Debitors.</param>
/// <param name="DossierId">Dossier.</param>
/// <param name="CreatedBy">Erfasst von.</param>
/// <param name="CreatedAt">Erfasst am.</param>
/// <param name="ModifiedBy">Geändert von.</param>
/// <param name="ModifiedAt">Geändert am.</param>
/// <param name="IsDeleted">Der Auftrag ist gelöscht.</param>
public sealed record StorageRentOrderDto(
    Guid Id,
    int Number,
    string Title,
    DateOnly OrderDate,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    Guid? CustomerAddressId,
    Guid? DossierId,
    string CreatedBy,
    DateTimeOffset CreatedAt,
    string? ModifiedBy,
    DateTimeOffset? ModifiedAt,
    bool IsDeleted);

/// <summary>Eine Lagermiete-Position für das Kundenlager.</summary>
/// <param name="PositionId">Die Position.</param>
/// <param name="OrderId">Ihr Auftrag.</param>
/// <param name="TaskId">Ihre Etappe.</param>
/// <param name="TaskNumber">Nummer der Etappe.</param>
/// <param name="SchedulingDepartmentId">Dispositionsbereich der Etappe.</param>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="ItemNumber">Artikelnummer der Momentaufnahme.</param>
/// <param name="ItemName">Bezeichnung der Momentaufnahme.</param>
/// <param name="GroupTypeNumber">Gruppenart der Momentaufnahme.</param>
/// <param name="IsWarehouseRent">Lagermiete.</param>
/// <param name="Quantity">Bestellte Menge.</param>
/// <param name="IsDeleted">Position oder Etappe ist gelöscht.</param>
public sealed record StorageRentPositionDto(
    Guid PositionId,
    Guid OrderId,
    Guid TaskId,
    int TaskNumber,
    Guid? SchedulingDepartmentId,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    decimal Quantity,
    bool IsDeleted);

// ---------------------------------------------------------------------------
// Suche (R-KL-10, A-KL-10, F-KL-18, F-KL-19)
// ---------------------------------------------------------------------------

/// <summary>
/// Kundenlager-Aufträge (R-KL-10): nicht gelöschte Aufträge mit mindestens einer nicht gelöschten
/// Position der Art «Lagermiete» (Gruppenart 3 mit Kennzeichen); nach Auftragsdatum absteigend, dann
/// Auftragsnummer; seitenweise. Leere Felder schränken nicht ein; eine angegebene, aber leere Liste
/// findet nichts.
/// </summary>
/// <remarks>
/// Wie das Original (<c>usp_ORDE_GetOrderListWarehouse.sql</c>), mit diesen Abweichungen: alle Texte als
/// Parameter (berichtigt F-KL-19); Debitor, Sachbearbeiter und Berater sind die des Auftrags (A-KL-10;
/// Original: Debitor des Auftrags, sonst des Dossiers, Zuständige des Dossiers); auch Aufträge inaktiver
/// Dossiers (A-KL-23; ob das Dossier gelöscht oder inaktiv ist, weiss das Kundenlager über das Dossier).
/// «Etappendatum» filtert das «Datum von» irgendeiner nicht gelöschten Etappe (F-KL-18).
/// Den Löschstand des Dossiers (R-KL-10 «nicht gelöschte Dossiers») kennt der Auftrag nicht und filtert
/// ihn deshalb nicht. Das Kundenlager schränkt die Dossiers vorher ein (<c>DossierIds</c>,
/// höchstens 200) und filtert die Seite nicht nachträglich: Sonst würden Seiten zu kurz und die
/// Gesamtzahl falsch.
/// </remarks>
public sealed record SearchStorageRentOrders : IQuery<PagedResult<StorageRentOrderDto>>
{
    /// <summary>Bereich des Auftrags.</summary>
    public Guid? DepartmentId { get; init; }

    /// <summary>Sparte des Auftrags.</summary>
    public Guid? BranchId { get; init; }

    /// <summary>Auftragsnummer von; ohne «bis» genau diese Nummer.</summary>
    public int? OrderNumberFrom { get; init; }

    /// <summary>Auftragsnummer bis; ohne «von» höchstens diese Nummer.</summary>
    public int? OrderNumberTo { get; init; }

    /// <summary>Etappendatum von; ohne «bis» genau dieser Tag.</summary>
    public DateOnly? TaskDateFrom { get; init; }

    /// <summary>Etappendatum bis; ohne «von» höchstens dieser Tag.</summary>
    public DateOnly? TaskDateTo { get; init; }

    /// <summary>Teiltext des Titels, ohne Gross/Klein.</summary>
    public string? Title { get; init; }

    /// <summary>Dossiers (höchstens 200).</summary>
    public IReadOnlyList<Guid>? DossierIds { get; init; }

    /// <summary>Debitoren (höchstens 200).</summary>
    public IReadOnlyList<Guid>? CustomerIds { get; init; }

    /// <summary>Sachbearbeiter des Auftrags.</summary>
    public Guid? ResponsibleUserId { get; init; }

    /// <summary>Berater/Vermittler des Auftrags.</summary>
    public Guid? ExternalUserId { get; init; }

    /// <summary>Aufträge (höchstens <see cref="StorageRentOrderLimits.MaxSearchOrderIds"/>, aus der Suche nach Gütern).</summary>
    public IReadOnlyList<Guid>? OrderIds { get; init; }

    /// <summary>Seite ab 1.</summary>
    public int Page { get; init; } = 1;

    /// <summary>Zeilen je Seite (1 bis 200).</summary>
    public int PageSize { get; init; } = PagedQuery.DefaultPageSize;
}

public sealed class SearchStorageRentOrdersValidator : AbstractValidator<SearchStorageRentOrders>
{
    public SearchStorageRentOrdersValidator()
    {
        RuleFor(query => query.OrderNumberFrom).GreaterThan(0).When(query => query.OrderNumberFrom is not null);
        RuleFor(query => query.OrderNumberTo).GreaterThan(0).When(query => query.OrderNumberTo is not null);
        RuleFor(query => query.OrderNumberTo)
            .GreaterThanOrEqualTo(query => query.OrderNumberFrom)
            .When(query => query.OrderNumberFrom is not null && query.OrderNumberTo is not null)
            .WithMessage("«Auftrags-Nr. bis» darf nicht kleiner sein als «von».");
        RuleFor(query => query.TaskDateTo)
            .GreaterThanOrEqualTo(query => query.TaskDateFrom)
            .When(query => query.TaskDateFrom is not null && query.TaskDateTo is not null)
            .WithMessage("«Etappendatum bis» darf nicht vor «von» liegen.");
        RuleFor(query => query.Title).MaximumLength(StorageRentOrderLimits.MaxTitleLength);
        RuleFor(query => query.DossierIds)
            .Must(ids => StorageRentOrderLimits.IsIdList(ids, StorageRentOrderLimits.MaxIds))
            .WithMessage("Höchstens 200 Dossiers, keines leer.");
        RuleFor(query => query.CustomerIds)
            .Must(ids => StorageRentOrderLimits.IsIdList(ids, StorageRentOrderLimits.MaxIds))
            .WithMessage("Höchstens 200 Debitoren, keiner leer.");
        RuleFor(query => query.OrderIds)
            .Must(ids => StorageRentOrderLimits.IsIdList(ids, StorageRentOrderLimits.MaxSearchOrderIds))
            .WithMessage($"Höchstens {StorageRentOrderLimits.MaxSearchOrderIds} Aufträge, keiner leer.");
    }
}

public sealed class SearchStorageRentOrdersHandler(IOrderCustomerStorageStore store, ICurrentUser currentUser)
    : IQueryHandler<SearchStorageRentOrders, PagedResult<StorageRentOrderDto>>
{
    public async Task<Result<PagedResult<StorageRentOrderDto>>> Handle(SearchStorageRentOrders query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var page = OrderSupport.Page(query.Page);
        var pageSize = OrderSupport.PageSize(query.PageSize);
        var criteria = Criteria(query);
        if (criteria.FindsNothing)
        {
            return Result.Ok(PagedResult<StorageRentOrderDto>.Empty(page, pageSize));
        }

        return Result.Ok(await store.SearchOrdersAsync(criteria, page, pageSize, cancellationToken));
    }

    /// <summary>
    /// Die Einschränkungen wie im Original: nur «von» = genau diese Nummer bzw. dieser Tag (<c>:211-228</c>);
    /// ohne «von» gilt «bis» als obere Grenze (Original: ohne Wirkung). Leere Ids und leerer Text schränken
    /// nicht ein.
    /// </summary>
    /// <param name="query">Die Suche.</param>
    internal static StorageRentOrderFilter Criteria(SearchStorageRentOrders query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var (numberMin, numberMax) = Range(query.OrderNumberFrom, query.OrderNumberTo);
        var (dateMin, dateMax) = Range(query.TaskDateFrom, query.TaskDateTo);
        var title = string.IsNullOrWhiteSpace(query.Title) ? null : query.Title.Trim();
        return new StorageRentOrderFilter(
            OrderSupport.NonEmpty(query.DepartmentId),
            OrderSupport.NonEmpty(query.BranchId),
            numberMin,
            numberMax,
            dateMin,
            dateMax,
            title,
            query.DossierIds?.Distinct().ToList(),
            query.CustomerIds?.Distinct().ToList(),
            OrderSupport.NonEmpty(query.ResponsibleUserId),
            OrderSupport.NonEmpty(query.ExternalUserId),
            query.OrderIds?.Distinct().ToList());
    }

    private static (T? Min, T? Max) Range<T>(T? from, T? to)
        where T : struct
    {
        if (from is { } start)
        {
            return (start, to ?? start);
        }

        return (null, to);
    }
}

// ---------------------------------------------------------------------------
// Lesen nach Ids (auch gelöschte, K-4)
// ---------------------------------------------------------------------------

/// <summary>Aufträge für das Kundenlager, auch gelöschte (K-4); unbekannte Ids fehlen.</summary>
/// <param name="OrderIds">1 bis 200 Aufträge.</param>
public sealed record ListStorageRentOrders(IReadOnlyList<Guid> OrderIds) : IQuery<IReadOnlyList<StorageRentOrderDto>>;

public sealed class ListStorageRentOrdersValidator : AbstractValidator<ListStorageRentOrders>
{
    public ListStorageRentOrdersValidator()
    {
        RuleFor(query => query.OrderIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
    }
}

public sealed class ListStorageRentOrdersHandler(IOrderCustomerStorageStore store, ICurrentUser currentUser)
    : IQueryHandler<ListStorageRentOrders, IReadOnlyList<StorageRentOrderDto>>
{
    public async Task<Result<IReadOnlyList<StorageRentOrderDto>>> Handle(ListStorageRentOrders query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        return Result.Ok(await store.ListOrdersAsync(query.OrderIds.Distinct().ToList(), cancellationToken));
    }
}

/// <summary>
/// Nur die Lagermiete-Positionen (Gruppenart 3 mit Kennzeichen) der Aufträge, auch gelöschte (dann
/// <c>IsDeleted</c>, ebenso bei gelöschter Etappe); nach Auftrag, Etappennummer und Reihenfolge.
/// </summary>
/// <param name="OrderIds">1 bis 200 Aufträge.</param>
public sealed record ListStorageRentPositions(IReadOnlyList<Guid> OrderIds) : IQuery<IReadOnlyList<StorageRentPositionDto>>;

public sealed class ListStorageRentPositionsValidator : AbstractValidator<ListStorageRentPositions>
{
    public ListStorageRentPositionsValidator()
    {
        RuleFor(query => query.OrderIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
    }
}

public sealed class ListStorageRentPositionsHandler(IOrderCustomerStorageStore store, ICurrentUser currentUser)
    : IQueryHandler<ListStorageRentPositions, IReadOnlyList<StorageRentPositionDto>>
{
    public async Task<Result<IReadOnlyList<StorageRentPositionDto>>> Handle(ListStorageRentPositions query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        return Result.Ok(await store.ListPositionsAsync(query.OrderIds.Distinct().ToList(), cancellationToken));
    }
}

/// <summary>Grenzen der Abfragen für das Kundenlager.</summary>
public static class StorageRentOrderLimits
{
    /// <summary>Höchstzahl Dossiers bzw. Debitoren der Suche (Vertrag K-6).</summary>
    public const int MaxIds = 200;

    /// <summary>Höchstzahl Aufträge der Suche (aus der Suche nach Gütern, Entwurf Kundenlager 5.1 (b)).</summary>
    public const int MaxSearchOrderIds = 500;

    /// <summary>Längster Suchtext des Titels.</summary>
    public const int MaxTitleLength = 200;

    /// <summary>Leer (<c>null</c>) oder höchstens <paramref name="max"/> Ids, keine leer; eine leere Liste ist erlaubt.</summary>
    /// <param name="ids">Die Ids.</param>
    /// <param name="max">Die Höchstzahl.</param>
    public static bool IsIdList(IReadOnlyCollection<Guid>? ids, int max) =>
        ids is null || (ids.Count <= max && ids.All(id => id != Guid.Empty));
}
