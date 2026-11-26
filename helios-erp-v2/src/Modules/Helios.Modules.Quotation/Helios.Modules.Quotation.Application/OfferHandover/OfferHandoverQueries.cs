using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferCalculations;
using Helios.Modules.Quotation.Application.OfferPositions;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.OfferHandover;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Quotation.Application.OfferHandover;

// Abfragen, die Dossier und Auftrag über ihre Adapter aufrufen (Geschäftskern-Vertrag 2.2; Entwurf
// Offerte 5.10, Paket 7). Rechte nach Vertrag M-9: Der Snapshot trägt Beträge und Kalkulation und
// verlangt das Leserecht der Offerte; alle übrigen sind Kurzangaben und verlangen nur eine Anmeldung.

// ---------------------------------------------------------------------------
// Snapshot für den Auftrag (Port P-1 des Auftrags)
// ---------------------------------------------------------------------------

/// <summary>
/// Vollständiger Stand einer Offerte zum Kopieren in einen Auftrag (Vertrag 2.2, 2.6): Kopf mit
/// Beträgen und Texten, Etappen (auch Optionen) mit Adressen und Positionen, Verkehrsträger mit
/// Kalkulationszeilen. Zeilen, die ihren Betrag aus den Positionen holen, werden beim Lesen neu
/// gerechnet; gespeichert wird nichts. Eine gelöschte Offerte gibt es nicht (<see cref="NotFoundError"/>).
/// </summary>
/// <remarks>
/// Eine umgewandelte Offerte lässt sich weiter lesen: Jeder Auftrag, der in einem Dossier mit
/// Offerte entsteht, ist eine Abschrift dieser Offerte, auch der zweite (Vertrag 2.9).
/// </remarks>
public sealed record GetOfferSnapshot(Guid Id) : IQuery<OfferSnapshotDto>;

public sealed class GetOfferSnapshotHandler(
    IOfferRepository offers,
    IOfferPositionReader positions,
    IOfferCarrierReader carriers,
    IOfferAmountReader amounts,
    ICurrentUser currentUser)
    : IQueryHandler<GetOfferSnapshot, OfferSnapshotDto>
{
    public async Task<Result<OfferSnapshotDto>> Handle(GetOfferSnapshot query, CancellationToken cancellationToken)
    {
        var permission = OfferSupport.EnsurePermission(currentUser, OfferPermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var offer = query.Id == Guid.Empty ? null : await offers.GetWithStagesAsync(OfferId.From(query.Id), cancellationToken);
        if (offer is null)
        {
            return Result.Fail<OfferSnapshotDto>(OfferSupport.OfferNotFound(query.Id));
        }

        var positionList = await positions.ListAsync(offer.Id, cancellationToken);
        var carrierList = await carriers.ListAsync(offer.Id, cancellationToken);
        var totals = await amounts.GetAsync([offer.Id], cancellationToken);
        var isLegacySnapshot = totals.TryGetValue(offer.Id, out var value) && value.IsLegacySnapshot;
        return Result.Ok(offer.ToSnapshot(positionList, carrierList, isLegacySnapshot));
    }
}

// ---------------------------------------------------------------------------
// Kurzangaben für das Dossier (Port P-6 des Dossiers)
// ---------------------------------------------------------------------------

/// <summary>
/// Kurzangaben mehrerer Offerten in einem Aufruf (Vertrag 2.2, 2.6; ersetzt <c>GetOfferSummary</c>
/// aus Entwurf 5.10), auch gelöschter (K-4). Jede gefundene Offerte erscheint einmal, in der
/// Reihenfolge ihres ersten Vorkommens; unbekannte Ids fehlen ohne Fehler. Verlangt nur eine
/// Anmeldung (M-9). Original: <c>usp_PROJ_GetProjectDetail.sql:77-95</c> liest Nummer, Status,
/// Kunde und Titel.
/// </summary>
/// <param name="Ids">Höchstens <see cref="MaxIds"/> Ids, doppelte mitgezählt (K-6).</param>
public sealed record GetOfferSummaries(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<OfferSummaryDto>>
{
    /// <summary>Obergrenze der Ids je Aufruf (Vertrag 2.1, K-6).</summary>
    public const int MaxIds = 200;
}

public sealed class GetOfferSummariesHandler(IOfferSummaryRepository summaries, ICurrentUser currentUser)
    : IQueryHandler<GetOfferSummaries, IReadOnlyList<OfferSummaryDto>>
{
    public async Task<Result<IReadOnlyList<OfferSummaryDto>>> Handle(GetOfferSummaries query, CancellationToken cancellationToken)
    {
        var signedIn = OfferHandoverSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var ids = query.Ids ?? [];
        if (ids.Count > GetOfferSummaries.MaxIds)
        {
            return Result.Fail<IReadOnlyList<OfferSummaryDto>>(new ValidationError(
                nameof(GetOfferSummaries.Ids),
                $"Es sind höchstens {GetOfferSummaries.MaxIds} Ids je Abfrage erlaubt; grössere Mengen bitte aufteilen.",
                ids.Count));
        }

        var wanted = ids.Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<OfferSummaryDto>>([]);
        }

        var found = await summaries.ListByIdsIncludingDeletedAsync(wanted.Select(OfferId.From).ToList(), cancellationToken);
        var byId = new Dictionary<Guid, Offer>(found.Count);
        foreach (var offer in found)
        {
            byId.TryAdd(offer.Id.Value, offer);
        }

        IReadOnlyList<OfferSummaryDto> result = wanted.Where(byId.ContainsKey).Select(id => byId[id].ToSummary()).ToList();
        return Result.Ok(result);
    }
}

// ---------------------------------------------------------------------------
// Auswahl «Offerte wählen» im Dossier
// ---------------------------------------------------------------------------

/// <summary>
/// Auswahlzeilen für «Offerte wählen» des Dossiers (Vertrag 2.2), sortiert nach Datum absteigend.
/// Ohne <paramref name="StatusNumbers"/> nur Status 1 «Offerte erfasst», wie das Original
/// (<c>Project.resolved.xml:359</c>). Verlangt nur eine Anmeldung: Das Dossier gibt Bereich und
/// Sparte vor; ein eigener Bereich des Benutzers wird nicht erzwungen.
/// </summary>
/// <param name="Search">Freie Suche über Nummer, Titel und Namen der Etappenadressen.</param>
/// <param name="StatusNumbers">Nur diese Status; leer oder ohne Angabe nur Status 1.</param>
/// <param name="CustomerId">Nur Offerten dieses Kunden.</param>
/// <param name="DepartmentId">Nur dieser Bereich.</param>
/// <param name="BranchId">Nur diese Sparte (gegenüber Entwurf 5.10 neu, Vertrag W-20).</param>
/// <param name="Page">Seite ab 1.</param>
/// <param name="PageSize">Zeilen je Seite, 1 bis 200.</param>
public sealed record SearchOfferOptions(
    string? Search,
    IReadOnlyList<int>? StatusNumbers,
    Guid? CustomerId,
    Guid? DepartmentId,
    Guid? BranchId,
    int Page = 1,
    int PageSize = PagedQuery.DefaultPageSize) : IQuery<PagedResult<OfferOptionDto>>;

public sealed class SearchOfferOptionsHandler(
    IOfferRepository offers,
    IOfferAddresseeNames addressees,
    ICurrentUser currentUser)
    : IQueryHandler<SearchOfferOptions, PagedResult<OfferOptionDto>>
{
    /// <summary>Status, wenn der Aufrufer keinen nennt: «Offerte erfasst».</summary>
    public static IReadOnlyList<int> DefaultStatusNumbers { get; } = [OfferStatus.Captured];

    public async Task<Result<PagedResult<OfferOptionDto>>> Handle(SearchOfferOptions query, CancellationToken cancellationToken)
    {
        var signedIn = OfferHandoverSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var page = Math.Max(1, query.Page);
        var pageSize = query.PageSize < 1 ? PagedQuery.DefaultPageSize : Math.Min(query.PageSize, PagedQuery.MaxPageSize);
        var criteria = new OfferSearchCriteria
        {
            Text = query.Search,
            StatusNumbers = query.StatusNumbers is { Count: > 0 } statuses ? statuses : DefaultStatusNumbers,
            CustomerId = OfferHandoverSupport.NonEmpty(query.CustomerId),
            DepartmentId = OfferHandoverSupport.NonEmpty(query.DepartmentId),
            BranchId = OfferHandoverSupport.NonEmpty(query.BranchId),
        };

        var result = await offers.SearchAsync(criteria, (page - 1) * pageSize, pageSize, cancellationToken);

        // Namen der Empfänger gebündelt: ein Aufruf für die ganze Seite (Vertrag K-2).
        var addressIds = result.Items.Select(offer => offer.AddressId).OfType<Guid>().Distinct().ToList();
        IReadOnlyDictionary<Guid, string> names = addressIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await addressees.GetNamesAsync(addressIds, cancellationToken);

        IReadOnlyList<OfferOptionDto> items = result.Items
            .Select(offer => offer.ToOption(offer.AddressId is { } addressId && names.TryGetValue(addressId, out var name) ? name : string.Empty))
            .ToList();
        return Result.Ok(PagedResult<OfferOptionDto>.Create(items, page, pageSize, result.TotalCount));
    }
}

// ---------------------------------------------------------------------------
// Vorschlag für ein neues Dossier
// ---------------------------------------------------------------------------

/// <summary>
/// Vorschlag für ein neues Dossier aus der Offerte (Vertrag 2.2, Dossier-Entwurf R-05): Sparte,
/// Kunde, Adressen, Titel, Zuständige und «Datum von» der Etappe mit der kleinsten Nummer. Verlangt
/// nur eine Anmeldung. Eine gelöschte Offerte gibt es nicht (<see cref="NotFoundError"/>).
/// </summary>
public sealed record GetOfferDossierProposal(Guid Id) : IQuery<OfferDossierProposalDto>;

public sealed class GetOfferDossierProposalHandler(IOfferRepository offers, ICurrentUser currentUser)
    : IQueryHandler<GetOfferDossierProposal, OfferDossierProposalDto>
{
    public async Task<Result<OfferDossierProposalDto>> Handle(GetOfferDossierProposal query, CancellationToken cancellationToken)
    {
        var signedIn = OfferHandoverSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var offer = query.Id == Guid.Empty ? null : await offers.GetWithStagesAsync(OfferId.From(query.Id), cancellationToken);
        return offer is null
            ? Result.Fail<OfferDossierProposalDto>(OfferSupport.OfferNotFound(query.Id))
            : Result.Ok(offer.ToDossierProposal());
    }
}

// ---------------------------------------------------------------------------
// Fähigkeiten der Maske (Vertrag M-7)
// ---------------------------------------------------------------------------

/// <summary>
/// Meldet der Oberfläche der Offerte, was angeschlossen ist: <c>Dossiers</c> = Port P-8 hat einen
/// Adapter. Ohne ihn blendet die Maske «Dossier anlegen» und die Verweise aus. Verlangt nur eine Anmeldung.
/// </summary>
public sealed record GetOfferCapabilities : IQuery<OfferCapabilitiesDto>;

public sealed class GetOfferCapabilitiesHandler(IOfferDossierDirectory dossiers, ICurrentUser currentUser)
    : IQueryHandler<GetOfferCapabilities, OfferCapabilitiesDto>
{
    public Task<Result<OfferCapabilitiesDto>> Handle(GetOfferCapabilities query, CancellationToken cancellationToken)
    {
        var signedIn = OfferHandoverSupport.EnsureSignedIn(currentUser);
        return Task.FromResult(signedIn.IsFailed
            ? Result.Fail<OfferCapabilitiesDto>(signedIn.Errors)
            : Result.Ok(new OfferCapabilitiesDto(dossiers.IsAvailable)));
    }
}

/// <summary>Gemeinsame Prüfungen des Pakets 7.</summary>
internal static class OfferHandoverSupport
{
    /// <summary>Folgebefehle und Kurzangaben verlangen nur eine Anmeldung (Vertrag M-9).</summary>
    public static Result EnsureSignedIn(ICurrentUser currentUser) =>
        currentUser.IsAuthenticated ? Result.Ok() : Result.Fail(new UnauthorizedError());

    public static Guid? NonEmpty(Guid? value) => value is { } id && id != Guid.Empty ? id : null;
}
