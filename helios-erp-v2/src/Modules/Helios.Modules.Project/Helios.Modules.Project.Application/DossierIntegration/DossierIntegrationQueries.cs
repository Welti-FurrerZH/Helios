using FluentResults;
using FluentValidation;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Project.Application.DossierIntegration;

// Was das Dossier anderen Modulen und Oberflächen anbietet (Geschäftskern-Vertrag 2.3; Entwurf 6.5,
// Paket 4). Alle Abfragen verlangen nur eine Anmeldung und tragen nichts Heikles (Vertrag M-9).
// Andere Module erreichen sie über ihre eigenen Ports und Adapter im Host (Welle 3) oder über die API.

/// <summary>Grenzen der Abfragen mit mehreren Ids (Vertrag K-6).</summary>
public static class DossierIntegrationLimits
{
    /// <summary>Höchstzahl der Ids je Aufruf; der Adapter des Aufrufers teilt grössere Mengen auf.</summary>
    public const int MaxIds = 200;

    /// <summary>Grösste Seite der Liste für die Buchhaltung.</summary>
    public const int MaxLedgerPageSize = 500;

    /// <summary>Vorgabe der Seitengrösse der Liste für die Buchhaltung.</summary>
    public const int DefaultLedgerPageSize = 100;
}

// ---------------------------------------------------------------------------
// Fähigkeiten (Vertrag M-7)
// ---------------------------------------------------------------------------

/// <summary>
/// Was die angeschlossenen Module schon können: liest <c>IsAvailable</c> der Ports. Die Maske
/// blendet aus, was nicht verfügbar ist.
/// </summary>
public sealed record GetDossierCapabilities : IQuery<DossierCapabilitiesDto>;

public sealed class GetDossierCapabilitiesHandler(
    IDossierQuotationReader quotations,
    IDossierOrderGateway orders,
    IDossierRelatedSearch relatedSearch,
    ICurrentUser currentUser)
    : IQueryHandler<GetDossierCapabilities, DossierCapabilitiesDto>
{
    public Task<Result<DossierCapabilitiesDto>> Handle(GetDossierCapabilities query, CancellationToken cancellationToken)
    {
        var signedIn = DossierSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return Task.FromResult<Result<DossierCapabilitiesDto>>(signedIn);
        }

        // Rechnung, Mietkonto und Dokumentablage sind noch nicht gebaut und haben deshalb noch
        // keinen Port; sie erhalten ihn mit ihrem Modul (Vertrag 6, Welle 4; Vorarbeit V-12).
        return Task.FromResult(Result.Ok(new DossierCapabilitiesDto(
            Quotations: quotations.IsAvailable,
            Orders: orders.IsAvailable,
            RelatedSearch: relatedSearch.IsAvailable,
            Invoices: false,
            RentAccount: false,
            Documents: false)));
    }
}

// ---------------------------------------------------------------------------
// Kurzangaben (Port P-2 des Auftrags; Rechnung)
// ---------------------------------------------------------------------------

/// <summary>
/// Kurzangaben mehrerer Dossiers mit Zustand (Vertrag 2.3, 2.6, 2.9), auch inaktiver und gelöschter.
/// Unbekannte Ids fehlen; die Reihenfolge folgt den Ids, jedes Dossier erscheint einmal.
/// </summary>
public sealed record GetDossierSummaries(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<DossierSummaryDto>>;

public sealed class GetDossierSummariesValidator : AbstractValidator<GetDossierSummaries>
{
    public GetDossierSummariesValidator()
    {
        RuleFor(query => query.Ids)
            .NotNull().WithMessage("Die Ids der Dossiers fehlen.")
            .Must(ids => ids is null || ids.Count <= DossierIntegrationLimits.MaxIds)
            .WithMessage($"Es sind höchstens {DossierIntegrationLimits.MaxIds} Dossiers je Abfrage möglich.");
    }
}

public sealed class GetDossierSummariesHandler(
    IDossierRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<GetDossierSummaries, IReadOnlyList<DossierSummaryDto>>
{
    public async Task<Result<IReadOnlyList<DossierSummaryDto>>> Handle(GetDossierSummaries query, CancellationToken cancellationToken)
    {
        var signedIn = DossierSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var wanted = (query.Ids ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<DossierSummaryDto>>([]);
        }

        var today = clock.Today;
        var found = (await repository.ListByIdsAsync(wanted.Select(DossierId.From).ToList(), includeDeleted: true, cancellationToken))
            .GroupBy(dossier => dossier.Id.Value)
            .ToDictionary(group => group.Key, group => group.First());

        return Result.Ok<IReadOnlyList<DossierSummaryDto>>(wanted
            .Where(found.ContainsKey)
            .Select(id => found[id].ToSummary(today))
            .ToList());
    }
}

/// <summary>
/// Die nicht gelöschten Dossiers, die diese Offerte führen (Vertrag 2.3; Port P-8 der Offerte,
/// Hinweis beim Wählen einer Offerte), nach Nummer absteigend.
/// </summary>
public sealed record FindDossiersByQuotation(Guid QuotationId) : IQuery<IReadOnlyList<DossierSummaryDto>>;

public sealed class FindDossiersByQuotationValidator : AbstractValidator<FindDossiersByQuotation>
{
    public FindDossiersByQuotationValidator()
    {
        RuleFor(query => query.QuotationId).NotEmpty().WithMessage("Die Offerte fehlt.");
    }
}

public sealed class FindDossiersByQuotationHandler(
    IDossierRepository repository,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : IQueryHandler<FindDossiersByQuotation, IReadOnlyList<DossierSummaryDto>>
{
    public async Task<Result<IReadOnlyList<DossierSummaryDto>>> Handle(FindDossiersByQuotation query, CancellationToken cancellationToken)
    {
        var signedIn = DossierSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var today = clock.Today;
        var dossiers = await repository.ListByQuotationAsync(query.QuotationId, cancellationToken);
        return Result.Ok<IReadOnlyList<DossierSummaryDto>>(dossiers
            .Where(dossier => !dossier.IsDeleted)
            .Select(dossier => dossier.ToSummary(today))
            .ToList());
    }
}

// ---------------------------------------------------------------------------
// Serienrechnung: Kennzeichen der Auftrags-Checkliste
// ---------------------------------------------------------------------------

/// <summary>
/// Je Auftrag mit Verknüpfung im Dossier: Checkliste, «Serienrechnung» und «Vorauszahlung»
/// (Entwurf 6.5; <c>usp_INVOv4_InitNewInvoiceSeries.sql:434-442</c>). Aufträge ohne Verknüpfung
/// fehlen im Ergebnis; die Reihenfolge folgt den Ids.
/// </summary>
public sealed record GetOrderChecklistFlags(IReadOnlyList<Guid> OrderIds) : IQuery<IReadOnlyList<OrderChecklistFlagsDto>>;

public sealed class GetOrderChecklistFlagsValidator : AbstractValidator<GetOrderChecklistFlags>
{
    public GetOrderChecklistFlagsValidator()
    {
        RuleFor(query => query.OrderIds)
            .NotNull().WithMessage("Die Ids der Aufträge fehlen.")
            .Must(ids => ids is null || ids.Count <= DossierIntegrationLimits.MaxIds)
            .WithMessage($"Es sind höchstens {DossierIntegrationLimits.MaxIds} Aufträge je Abfrage möglich.");
    }
}

public sealed class GetOrderChecklistFlagsHandler(
    IDossierOrderRepository dossierOrders,
    IDossierIntegrationReader reader,
    ICurrentUser currentUser)
    : IQueryHandler<GetOrderChecklistFlags, IReadOnlyList<OrderChecklistFlagsDto>>
{
    public async Task<Result<IReadOnlyList<OrderChecklistFlagsDto>>> Handle(GetOrderChecklistFlags query, CancellationToken cancellationToken)
    {
        var signedIn = DossierSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var wanted = (query.OrderIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyList<OrderChecklistFlagsDto>>([]);
        }

        // Ein Auftrag liegt in genau einem Dossier (eindeutiger Index, Entwurf 3.7); bei doppelten
        // Zeilen gilt die erste.
        var links = new Dictionary<Guid, DossierOrder>();
        foreach (var link in await dossierOrders.ListByOrdersAsync(wanted, cancellationToken))
        {
            if (link.OrderId is { } orderId)
            {
                links.TryAdd(orderId, link);
            }
        }

        var checklistIds = links.Values
            .Select(link => link.ChecklistId)
            .OfType<Guid>()
            .Distinct()
            .ToList();
        var flags = checklistIds.Count == 0
            ? new Dictionary<Guid, ChecklistSerialInvoiceFlags>()
            : (await reader.FindChecklistFlagsAsync(checklistIds, cancellationToken))
                .GroupBy(flag => flag.ChecklistId)
                .ToDictionary(group => group.Key, group => group.First());

        return Result.Ok<IReadOnlyList<OrderChecklistFlagsDto>>(wanted
            .Where(links.ContainsKey)
            .Select(orderId =>
            {
                var link = links[orderId];
                var flag = link.ChecklistId is { } checklistId ? flags.GetValueOrDefault(checklistId) : null;
                return new OrderChecklistFlagsDto(
                    orderId,
                    link.DossierId.Value,
                    link.ChecklistId,
                    flag?.IsSerialInvoice ?? false,
                    flag?.IsPreliminaryPayment ?? false);
            })
            .ToList());
    }
}

// ---------------------------------------------------------------------------
// Buchhaltung: geänderte Dossiers (Entwurf 6.8, A-Dos-16)
// ---------------------------------------------------------------------------

/// <summary>
/// Die Dossiers, die seit <paramref name="ChangedSince"/> angelegt oder geändert wurden, auch
/// gelöschte, aufsteigend nach dem Zeitpunkt der letzten Änderung: der Ersatz für den Trigger
/// <c>utr_PROJ_InsUpdProject</c>. Die spätere Abacus-Schnittstelle holt die Änderungen seitenweise ab.
/// </summary>
/// <param name="ChangedSince">Zeitpunkt (einschliesslich), ab dem Änderungen geliefert werden.</param>
public sealed record ListDossierLedgerRecords(DateTimeOffset ChangedSince, int Page, int PageSize)
    : IQuery<PagedResult<DossierLedgerRecordDto>>;

public sealed class ListDossierLedgerRecordsHandler(
    IDossierRepository repository,
    IDossierIntegrationReader reader,
    ICurrentUser currentUser)
    : IQueryHandler<ListDossierLedgerRecords, PagedResult<DossierLedgerRecordDto>>
{
    public async Task<Result<PagedResult<DossierLedgerRecordDto>>> Handle(ListDossierLedgerRecords query, CancellationToken cancellationToken)
    {
        var signedIn = DossierSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var page = Math.Max(1, query.Page);
        var pageSize = query.PageSize < 1
            ? DossierIntegrationLimits.DefaultLedgerPageSize
            : Math.Min(query.PageSize, DossierIntegrationLimits.MaxLedgerPageSize);

        var total = await reader.CountChangedSinceAsync(query.ChangedSince, cancellationToken);
        if (total == 0)
        {
            return Result.Ok(PagedResult<DossierLedgerRecordDto>.Empty(page, pageSize));
        }

        var items = await repository.ListChangedSinceAsync(query.ChangedSince, (page - 1) * pageSize, pageSize, cancellationToken);
        return Result.Ok(PagedResult<DossierLedgerRecordDto>.Create(
            items.Select(dossier => dossier.ToLedgerRecord()).ToList(),
            page,
            pageSize,
            total));
    }
}

// ---------------------------------------------------------------------------
// Übernahme anderer Module: alter Schlüssel → Id
// ---------------------------------------------------------------------------

/// <summary>
/// Löst alte Dossierschlüssel (<c>tblProject.intProjectID</c>) in Ids auf, auch gelöschter Dossiers,
/// damit Verweise anderer Module auflösbar bleiben (Entwurf 6.5, 6.6). Unbekannte Schlüssel fehlen.
/// </summary>
public sealed record ResolveDossierLegacyIds(IReadOnlyList<int> LegacyIds) : IQuery<IReadOnlyDictionary<int, Guid>>;

public sealed class ResolveDossierLegacyIdsValidator : AbstractValidator<ResolveDossierLegacyIds>
{
    public ResolveDossierLegacyIdsValidator()
    {
        RuleFor(query => query.LegacyIds)
            .NotNull().WithMessage("Die alten Schlüssel fehlen.")
            .Must(ids => ids is null || ids.Count <= DossierIntegrationLimits.MaxIds)
            .WithMessage($"Es sind höchstens {DossierIntegrationLimits.MaxIds} Schlüssel je Abfrage möglich.");
    }
}

public sealed class ResolveDossierLegacyIdsHandler(
    IDossierIntegrationReader reader,
    ICurrentUser currentUser)
    : IQueryHandler<ResolveDossierLegacyIds, IReadOnlyDictionary<int, Guid>>
{
    public async Task<Result<IReadOnlyDictionary<int, Guid>>> Handle(ResolveDossierLegacyIds query, CancellationToken cancellationToken)
    {
        var signedIn = DossierSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var wanted = (query.LegacyIds ?? []).Where(id => id > 0).Distinct().ToList();
        if (wanted.Count == 0)
        {
            return Result.Ok<IReadOnlyDictionary<int, Guid>>(new Dictionary<int, Guid>());
        }

        return Result.Ok(await reader.ResolveLegacyIdsAsync(wanted, cancellationToken));
    }
}
