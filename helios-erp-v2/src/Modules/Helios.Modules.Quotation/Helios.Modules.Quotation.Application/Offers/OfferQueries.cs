using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Application.Offers;

// ---------------------------------------------------------------------------
// Einzelabruf
// ---------------------------------------------------------------------------

/// <summary>
/// Eine Offerte samt Etappen und Adressen. Verlangt das Leserecht, aber keinen Bereich: Dossier und
/// Dashboard öffnen auch Offerten anderer Bereiche (Entwurf 5).
/// </summary>
public sealed record GetOffer(Guid Id) : IQuery<OfferDto>;

public sealed class GetOfferHandler(IOfferRepository offers, ICurrentUser currentUser) : IQueryHandler<GetOffer, OfferDto>
{
    public async Task<Result<OfferDto>> Handle(GetOffer query, CancellationToken cancellationToken)
    {
        var permission = OfferSupport.EnsurePermission(currentUser, OfferPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offer = await offers.GetWithStagesAsync(OfferId.From(query.Id), cancellationToken);
        return offer is null
            ? Result.Fail<OfferDto>(OfferSupport.OfferNotFound(query.Id))
            : Result.Ok(offer.ToDto());
    }
}

// ---------------------------------------------------------------------------
// Suche mit Blättern auf dem Server (Suchdialog «suche Offerte», Dashboard)
// ---------------------------------------------------------------------------

/// <summary>
/// Eine Seite der Offertensuche, nach Datum absteigend (<c>usp_QUOT_GetQuotationList.sql:321</c>).
/// Wer nicht Administrator ist, sucht nur im eigenen Bereich (Quotation.resolved.xml:279-280,
/// :862); das prüft der Server, nicht die Maske.
/// </summary>
/// <remarks>
/// Gegenüber dem Original laufen alle Angaben als Parameter (F-16). Volumen, Verkehrsträger und
/// ETS/ETA Ort prüfen die Verkehrsträger (Paket 3); Abgangs- und Ankunftshafen entfallen (Entwurf 9.1).
/// </remarks>
public sealed record ListOffers : IQuery<PagedResult<OfferListItemDto>>
{
    /// <summary>Freie Suche über Nummer, Titel und Namen der Etappenadressen.</summary>
    public string? Search { get; init; }

    public Guid? DepartmentId { get; init; }

    public Guid? BranchId { get; init; }

    public string? NumberFrom { get; init; }

    public string? NumberTo { get; init; }

    public DateOnly? DateFrom { get; init; }

    public DateOnly? DateTo { get; init; }

    public IReadOnlyList<int>? StatusNumbers { get; init; }

    /// <summary>Status bis und mit (z. B. 10: offene Offerten für das Dashboard).</summary>
    public int? StatusTo { get; init; }

    /// <summary>Sachbearbeiter, einer davon (Dashboard: eigener Benutzer und Vertretene).</summary>
    public IReadOnlyList<Guid>? ClerkUserIds { get; init; }

    public Guid? ConsultantUserId { get; init; }

    /// <summary>Kundenadressen, eine davon.</summary>
    public IReadOnlyList<Guid>? AddressIds { get; init; }

    public Guid? CustomerId { get; init; }

    public string? Reference { get; init; }

    /// <summary>Ort einer Ladeadresse («Lade-/Abladeadresse» links).</summary>
    public string? LoadingCity { get; init; }

    /// <summary>Ort einer Abladeadresse («Lade-/Abladeadresse» rechts).</summary>
    public string? UnloadingCity { get; init; }

    /// <summary>«Volumen»: ein Verkehrsträger mit genau diesem Volumen in m³.</summary>
    public decimal? VolumeM3 { get; init; }

    /// <summary>«Verkehrsträger»: Art des Verkehrsträgers (Typgruppe 1240); 0 oder leer schränkt nicht ein.</summary>
    public int? CarrierTypeNumber { get; init; }

    /// <summary>«ETS Ort» eines Verkehrsträgers.</summary>
    public string? EtsCity { get; init; }

    /// <summary>«ETA Ort» eines Verkehrsträgers.</summary>
    public string? EtaCity { get; init; }

    /// <summary>Seite ab 1.</summary>
    public int Page { get; init; } = 1;

    /// <summary>Zeilen je Seite, 1 bis 200 (Vorgabe 25).</summary>
    public int PageSize { get; init; } = PagedQuery.DefaultPageSize;
}

public sealed class ListOffersHandler(
    IOfferRepository offers,
    IOfferUserContext users,
    IEnumerable<IOfferAmountReader> amountReaders,
    ICurrentUser currentUser)
    : IQueryHandler<ListOffers, PagedResult<OfferListItemDto>>
{
    public async Task<Result<PagedResult<OfferListItemDto>>> Handle(ListOffers query, CancellationToken cancellationToken)
    {
        var permission = OfferSupport.EnsurePermission(currentUser, OfferPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var page = Math.Max(1, query.Page);
        var pageSize = query.PageSize < 1 ? PagedQuery.DefaultPageSize : Math.Min(query.PageSize, PagedQuery.MaxPageSize);

        var departmentId = query.DepartmentId is { } wanted && wanted != Guid.Empty ? wanted : (Guid?)null;
        if (!OfferSupport.IsAdministrator(currentUser))
        {
            // Nur der eigene Bereich; ohne Bereich findet die Suche nichts.
            var own = currentUser.Id is { } userId ? await users.GetDepartmentIdAsync(userId.Value, cancellationToken) : null;
            if (own is null || (departmentId is not null && departmentId != own))
            {
                return Result.Ok(PagedResult<OfferListItemDto>.Empty(page, pageSize));
            }

            departmentId = own;
        }

        var criteria = new OfferSearchCriteria
        {
            Text = query.Search,
            DepartmentId = departmentId,
            BranchId = NonEmpty(query.BranchId),
            NumberFrom = query.NumberFrom,
            NumberTo = query.NumberTo,
            DateFrom = query.DateFrom,
            DateTo = query.DateTo,
            StatusNumbers = query.StatusNumbers is { Count: > 0 } statuses ? statuses : null,
            StatusTo = query.StatusTo,
            ClerkUserIds = query.ClerkUserIds is { Count: > 0 } clerks ? clerks : null,
            ConsultantUserId = NonEmpty(query.ConsultantUserId),
            AddressIds = query.AddressIds is { Count: > 0 } addresses ? addresses : null,
            CustomerId = NonEmpty(query.CustomerId),
            Reference = query.Reference,
            LoadingCity = query.LoadingCity,
            UnloadingCity = query.UnloadingCity,
            VolumeM3 = query.VolumeM3,
            CarrierTypeNumber = query.CarrierTypeNumber is > 0 ? query.CarrierTypeNumber : null,
            EtsCity = query.EtsCity,
            EtaCity = query.EtaCity,
        };

        var result = await offers.SearchAsync(criteria, (page - 1) * pageSize, pageSize, cancellationToken);

        // «Betrag» aus den Summen von Paket 2, in einem Zug für die ganze Seite.
        IReadOnlyDictionary<OfferId, OfferAmounts> amounts = new Dictionary<OfferId, OfferAmounts>();
        var reader = amountReaders.FirstOrDefault();
        if (reader is not null && result.Items.Count > 0)
        {
            amounts = await reader.GetAsync(result.Items.Select(offer => offer.Id).ToList(), cancellationToken);
        }

        IReadOnlyList<OfferListItemDto> items = result.Items
            .Select(offer => offer.ToListItem(amounts.TryGetValue(offer.Id, out var value) ? value : null))
            .ToList();
        return Result.Ok(PagedResult<OfferListItemDto>.Create(items, page, pageSize, result.TotalCount));
    }

    private static Guid? NonEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;
}

// ---------------------------------------------------------------------------
// Journal, Vorgaben, Verwendung einer Währung
// ---------------------------------------------------------------------------

/// <summary>Das Journal einer Offerte, die neuesten Einträge zuerst.</summary>
public sealed record ListOfferEvents(Guid OfferId) : IQuery<IReadOnlyList<OfferEventDto>>;

public sealed class ListOfferEventsHandler(IOfferRepository offers, IOfferEventRepository events, ICurrentUser currentUser)
    : IQueryHandler<ListOfferEvents, IReadOnlyList<OfferEventDto>>
{
    public async Task<Result<IReadOnlyList<OfferEventDto>>> Handle(ListOfferEvents query, CancellationToken cancellationToken)
    {
        var permission = OfferSupport.EnsurePermission(currentUser, OfferPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var id = OfferId.From(query.OfferId);
        if (!await offers.ExistsAsync(id, cancellationToken))
        {
            return Result.Fail<IReadOnlyList<OfferEventDto>>(OfferSupport.OfferNotFound(query.OfferId));
        }

        var entries = await events.ListByOfferAsync(id, cancellationToken);
        IReadOnlyList<OfferEventDto> result = entries.Select(entry => entry.ToDto()).ToList();
        return Result.Ok(result);
    }
}

/// <summary>Vorgaben der Maske für den angemeldeten Benutzer: Administrator, eigener Bereich, wählbare Status.</summary>
public sealed record GetOfferSettings : IQuery<OfferSettingsDto>;

public sealed class GetOfferSettingsHandler(IOfferUserContext users, ICurrentUser currentUser) : IQueryHandler<GetOfferSettings, OfferSettingsDto>
{
    public async Task<Result<OfferSettingsDto>> Handle(GetOfferSettings query, CancellationToken cancellationToken)
    {
        var permission = OfferSupport.EnsurePermission(currentUser, OfferPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var department = currentUser.Id is { } userId ? await users.GetDepartmentIdAsync(userId.Value, cancellationToken) : null;
        return Result.Ok(new OfferSettingsDto(OfferSupport.IsAdministrator(currentUser), department, OfferStatusRules.Manual));
    }
}

/// <summary>
/// Ob eine nicht gelöschte Offerte die Währung verwendet (Löschsperre der Währung, Register C-004;
/// Vertrag V-14). Verlangt nur eine Anmeldung; aufgerufen über den Port des Moduls Finanzen.
/// </summary>
public sealed record IsCurrencyUsed(Guid CurrencyId) : IQuery<bool>;

public sealed class IsCurrencyUsedHandler(IOfferRepository offers, ICurrentUser currentUser) : IQueryHandler<IsCurrencyUsed, bool>
{
    public async Task<Result<bool>> Handle(IsCurrencyUsed query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<bool>(new UnauthorizedError());
        }

        return query.CurrencyId == Guid.Empty
            ? Result.Ok(false)
            : Result.Ok(await offers.IsCurrencyUsedAsync(query.CurrencyId, cancellationToken));
    }
}
