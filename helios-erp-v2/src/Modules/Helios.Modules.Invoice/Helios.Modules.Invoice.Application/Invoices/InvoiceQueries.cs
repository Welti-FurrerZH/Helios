using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>Was die Maske anbieten kann (nur Anmeldung).</summary>
public sealed record GetInvoiceCapabilities : IQuery<InvoiceCapabilitiesDto>;

/// <summary>
/// «Suchen» (Entwurf 5.1): auf dem Server, geblättert. Nicht-Administratoren suchen im Bereich ihres
/// Benutzers. Ohne Rechnungsnummer, Dossier, Kunde, Zeitraum und Suchtext gelten die letzten zwölf
/// Monate. Recht: <c>invoice.invoices.view</c>.
/// </summary>
public sealed record SearchInvoices(InvoiceSearchCriteria Criteria, int Page, int PageSize) : IQuery<PagedResult<InvoiceListItemDto>>;

/// <summary>Die Rechnung mit Positionen, Summen, Liste «Auftrag» und Sperrgründen. Recht: <c>invoice.invoices.view</c>.</summary>
public sealed record GetInvoice(Guid Id) : IQuery<InvoiceDto>;

/// <summary>Dialog «Akonto» (R-52): die definitiven Akontorechnungen desselben Dossiers und Kunden. Recht: <c>invoice.invoices.view</c>.</summary>
public sealed record ListAdvanceInvoices(Guid DossierId, Guid CustomerId, Guid? ExceptInvoiceId) : IQuery<IReadOnlyList<AdvanceInvoiceDto>>;

/// <summary>Die Rechnungen eines Dossiers (nur Anmeldung).</summary>
public sealed record ListInvoicesOfDossier(Guid DossierId) : IQuery<IReadOnlyList<InvoiceSummaryDto>>;

/// <summary>Die Rechnungen mit Positionen eines Auftrags (nur Anmeldung).</summary>
public sealed record ListInvoicesOfOrder(Guid OrderId) : IQuery<IReadOnlyList<InvoiceSummaryDto>>;

/// <summary>Kurzangaben zu höchstens 200 Rechnungen (nur Anmeldung).</summary>
public sealed record GetInvoiceSummaries(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<InvoiceSummaryDto>>;

/// <summary>Angebot an das Dossier (R-79): Anzahl Rechnungen, Entwürfe, spätestes Rechnungsdatum (nur Anmeldung, ohne Route).</summary>
public sealed record GetDossierInvoiceFacts(Guid DossierId) : IQuery<DossierInvoiceFactsDto>;

/// <summary>Angebot an die Suche des Dossiers: Dossiers mit Rechnungen in diesem Nummernbereich (nur Anmeldung, ohne Route).</summary>
public sealed record FindDossierIdsByInvoiceNumber(long? NumberFrom, long? NumberTo, int Limit) : IQuery<IReadOnlyList<Guid>>;

/// <summary>Löschsperre der Finanzen: Eine Rechnung nennt diese Währung (nur Anmeldung, ohne Route).</summary>
public sealed record IsCurrencyUsed(Guid CurrencyId) : IQuery<bool>;

/// <summary>Löschsperre der Finanzen: Eine Rechnung nennt diese Bank (nur Anmeldung, ohne Route).</summary>
public sealed record IsBankUsed(Guid BankId) : IQuery<bool>;

/// <summary>Löschsperre der Finanzen: Eine Rechnung oder Position nennt diesen MwSt.-Code (nur Anmeldung, ohne Route).</summary>
public sealed record IsVatCodeUsed(Guid VatCodeId) : IQuery<bool>;

/// <summary>Löschsperre des Kunden: Eine Rechnung nennt diesen Kunden (nur Anmeldung, ohne Route).</summary>
public sealed record IsCustomerUsed(Guid CustomerId) : IQuery<bool>;

/// <summary>Fähigkeiten der Maske; die Systemverwaltung liefert das Kennzeichen «Valutadatum mutierbar» (R-77), ohne sie ist es aus.</summary>
public sealed class GetInvoiceCapabilitiesHandler(
    IInvoiceOrderGateway orders,
    IInvoiceDossierDirectory dossiers,
    IInvoiceFeedbackSource feedback,
    IInvoiceRentSource rent,
    IInvoiceTemplateSource templates,
    IInvoiceDocumentArchive archive,
    IInvoiceAddressBook addresses,
    InvoiceSettings settings,
    ICurrentUser currentUser,
    IInvoiceOrganisation? organisation = null) : IQueryHandler<GetInvoiceCapabilities, InvoiceCapabilitiesDto>
{
    public async Task<Result<InvoiceCapabilitiesDto>> Handle(GetInvoiceCapabilities query, CancellationToken cancellationToken)
    {
        var signedIn = InvoiceSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        // R-77: dieselbe Regel wie beim Beleg (InvoiceDto.CanEditValueDate), für den Dialog «Neu» ohne Auftrag.
        var canEditValueDate = organisation is not null
            && await InvoiceValueDate.CanEditAsync(organisation, cancellationToken).ConfigureAwait(false);
        return Result.Ok(new InvoiceCapabilitiesDto(
            orders.IsAvailable,
            dossiers.IsAvailable,
            feedback.IsAvailable,
            rent.IsAvailable,
            templates.IsAvailable,
            archive.IsAvailable,
            addresses.IsAvailable,
            settings.LedgerExportEnabled,
            canEditValueDate));
    }
}

public sealed class SearchInvoicesHandler(
    IInvoiceReadStore readStore,
    IInvoiceOrderGateway orders,
    IInvoiceCustomerDirectory customers,
    IInvoiceDossierDirectory dossiers,
    IInvoiceOrganisation organisation,
    IInvoiceFinance finance,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IQueryHandler<SearchInvoices, PagedResult<InvoiceListItemDto>>
{
    /// <summary>Höchstzahl der Dossiers, die der Auftrag zu seinen Kriterien liefert.</summary>
    public const int OrderCriteriaLimit = 1000;

    public async Task<Result<PagedResult<InvoiceListItemDto>>> Handle(SearchInvoices query, CancellationToken cancellationToken)
    {
        var permission = InvoiceSupport.EnsurePermission(currentUser, InvoicePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var criteria = query.Criteria ?? new InvoiceSearchCriteria();
        var page = InvoiceSupport.Page(query.Page);
        var pageSize = InvoiceSupport.PageSize(query.PageSize);
        if (criteria.Status is { } status && status is not (InvoiceStatus.Draft or InvoiceStatus.LegacyClosed or InvoiceStatus.Final))
        {
            return Result.Fail(new ValidationError(nameof(criteria.Status), "Der Status muss 35, 40 oder 45 sein."));
        }

        // 3.8, 5.1: Bereich ist für Nicht-Administratoren fest der Bereich des Benutzers.
        var departmentId = InvoiceSupport.NonEmpty(criteria.DepartmentId);
        if (!InvoiceSupport.IsAdministrator(currentUser) && organisation.IsAvailable)
        {
            var user = await organisation.GetCurrentUserAsync(cancellationToken).ConfigureAwait(false);
            if (!user.IsAdministrator)
            {
                if (user.DepartmentId is null)
                {
                    return Result.Ok(PagedResult<InvoiceListItemDto>.Empty(page, pageSize));
                }

                departmentId = user.DepartmentId;
            }
        }

        // Kriterien, die dem Auftrag gehören: über die Dossiers eingrenzen (5.1).
        IReadOnlyCollection<Guid>? dossierIds = InvoiceSupport.NonEmpty(criteria.DossierId) is { } dossierId ? [dossierId] : null;
        var orderCriteria = new InvoiceOrderCriteria(
            criteria.CustomerReference,
            criteria.VolumeM3,
            criteria.CarrierType,
            criteria.EtsCity,
            criteria.EtaCity,
            criteria.LoadingCity,
            criteria.UnloadingCity);
        if (!orderCriteria.IsEmpty)
        {
            var found = await orders.FindDossierIdsAsync(orderCriteria, OrderCriteriaLimit, cancellationToken).ConfigureAwait(false);
            dossierIds = dossierIds is null ? found : [.. dossierIds.Intersect(found)];
            if (dossierIds.Count == 0)
            {
                return Result.Ok(PagedResult<InvoiceListItemDto>.Empty(page, pageSize));
            }
        }

        var customerIds = InvoiceSupport.Ids((criteria.CustomerIds ?? []).Select(id => (Guid?)id));
        var text = string.IsNullOrWhiteSpace(criteria.Text) ? null : criteria.Text.Trim();

        // Altdaten: Die Suche ist immer auf Beleg, Dossier, Kunde oder Zeitraum begrenzt.
        var dateFrom = criteria.InvoiceDateFrom;
        var isBounded = criteria.NumberFrom is not null
            || criteria.NumberTo is not null
            || dossierIds is not null
            || customerIds.Count > 0
            || criteria.InvoiceDateFrom is not null
            || criteria.InvoiceDateTo is not null
            || text is not null;
        if (!isBounded)
        {
            dateFrom = clock.Today.AddYears(-1);
        }

        var filter = new InvoiceSearchFilter
        {
            DepartmentId = departmentId,
            BranchId = InvoiceSupport.NonEmpty(criteria.BranchId),
            NumberFrom = criteria.NumberFrom,
            NumberTo = criteria.NumberTo,
            InvoiceDateFrom = dateFrom,
            InvoiceDateTo = criteria.InvoiceDateTo,
            Status = criteria.Status,
            Kind = criteria.Kind,
            ResponsibleUserId = InvoiceSupport.NonEmpty(criteria.ResponsibleUserId),
            AmountFrom = criteria.AmountFrom,
            AmountTo = criteria.AmountTo,
            CustomerIds = customerIds.Count > 0 ? customerIds : null,
            DossierIds = dossierIds,
            IsSeries = criteria.IsSeries,
            Text = text,
        };

        var rows = await readStore.SearchAsync(filter, page, pageSize, cancellationToken).ConfigureAwait(false);
        if (rows.Items.Count == 0)
        {
            return Result.Ok(PagedResult<InvoiceListItemDto>.Create([], rows.Page, rows.PageSize, rows.TotalCount));
        }

        // Namen gebündelt: je Port ein Aufruf für die ganze Seite (Vertrag K-2).
        var customersById = (await customers.GetManyAsync(InvoiceSupport.Ids(rows.Items.Select(row => (Guid?)row.CustomerId)), cancellationToken)
            .ConfigureAwait(false)).ToDictionary(customer => customer.Id);
        var dossiersById = (await dossiers.GetManyAsync(InvoiceSupport.Ids(rows.Items.Select(row => (Guid?)row.DossierId)), cancellationToken)
            .ConfigureAwait(false)).ToDictionary(dossier => dossier.Id);
        var usersById = (await organisation.GetUserContactsAsync(InvoiceSupport.Ids(rows.Items.Select(row => (Guid?)row.ResponsibleUserId)), cancellationToken)
            .ConfigureAwait(false)).ToDictionary(user => user.Id);

        var baseCurrency = await finance.GetBaseCurrencyAsync(cancellationToken).ConfigureAwait(false);
        var isoByCurrency = new Dictionary<Guid, string>();
        if (baseCurrency is not null)
        {
            isoByCurrency[baseCurrency.Id] = baseCurrency.IsoCode;
        }

        foreach (var currencyId in rows.Items.Select(row => row.CurrencyId).Distinct().Where(id => !isoByCurrency.ContainsKey(id)))
        {
            var rate = await finance.GetRateAsync(currencyId, clock.Today, cancellationToken).ConfigureAwait(false);
            isoByCurrency[currencyId] = rate?.IsoCode ?? string.Empty;
        }

        return Result.Ok(rows.Map(row =>
        {
            var customer = customersById.GetValueOrDefault(row.CustomerId);
            var isForeign = baseCurrency is not null && row.CurrencyId != baseCurrency.Id;
            return new InvoiceListItemDto(
                row.Id,
                row.Number,
                row.InvoiceDate,
                row.Kind,
                row.Status,
                row.CustomerId,
                customer?.Number,
                customer?.Name ?? string.Empty,
                row.DossierId,
                dossiersById.GetValueOrDefault(row.DossierId)?.Number,
                row.DepartmentId,
                isForeign ? row.GrossAmountForeign : row.GrossAmount,
                row.GrossAmount,
                row.GrossAmountForeign,
                row.CurrencyId,
                isoByCurrency.GetValueOrDefault(row.CurrencyId) ?? string.Empty,
                row.ResponsibleUserId,
                usersById.GetValueOrDefault(row.ResponsibleUserId)?.DisplayName ?? string.Empty,
                row.IsSeries,
                row.IsLegacy,
                row.LedgerExportState);
        }));
    }
}

public sealed class GetInvoiceHandler(IInvoiceRepository repository, InvoiceDtoFactory factory, ICurrentUser currentUser)
    : IQueryHandler<GetInvoice, InvoiceDto>
{
    public async Task<Result<InvoiceDto>> Handle(GetInvoice query, CancellationToken cancellationToken)
    {
        var permission = InvoiceSupport.EnsurePermission(currentUser, InvoicePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var invoice = await repository.GetWithLinesAsync(InvoiceDocumentId.From(query.Id), cancellationToken).ConfigureAwait(false);
        return invoice is null
            ? Result.Fail(InvoiceSupport.InvoiceNotFound(query.Id))
            : Result.Ok(await factory.FromDocumentAsync(invoice, cancellationToken).ConfigureAwait(false));
    }
}

public sealed class ListAdvanceInvoicesHandler(IInvoiceReadStore readStore, ICurrentUser currentUser)
    : IQueryHandler<ListAdvanceInvoices, IReadOnlyList<AdvanceInvoiceDto>>
{
    public async Task<Result<IReadOnlyList<AdvanceInvoiceDto>>> Handle(ListAdvanceInvoices query, CancellationToken cancellationToken)
    {
        var permission = InvoiceSupport.EnsurePermission(currentUser, InvoicePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var rows = await readStore.ListAdvanceInvoicesAsync(
            query.DossierId,
            query.CustomerId,
            InvoiceSupport.NonEmpty(query.ExceptInvoiceId),
            cancellationToken).ConfigureAwait(false);
        return Result.Ok<IReadOnlyList<AdvanceInvoiceDto>>([.. rows.Select(InvoiceMapping.ToAdvanceDto)]);
    }
}

public sealed class InvoiceSummaryHandlers(IInvoiceReadStore readStore, ICurrentUser currentUser)
    : IQueryHandler<ListInvoicesOfDossier, IReadOnlyList<InvoiceSummaryDto>>,
        IQueryHandler<ListInvoicesOfOrder, IReadOnlyList<InvoiceSummaryDto>>,
        IQueryHandler<GetInvoiceSummaries, IReadOnlyList<InvoiceSummaryDto>>,
        IQueryHandler<GetDossierInvoiceFacts, DossierInvoiceFactsDto>,
        IQueryHandler<FindDossierIdsByInvoiceNumber, IReadOnlyList<Guid>>
{
    /// <summary>Höchstzahl der Dossiers der Suche nach Rechnungsnummer.</summary>
    public const int MaxDossierLimit = 10_000;

    public async Task<Result<IReadOnlyList<InvoiceSummaryDto>>> Handle(ListInvoicesOfDossier query, CancellationToken cancellationToken)
    {
        var signedIn = InvoiceSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        return Summaries(await readStore.ListByDossierAsync(query.DossierId, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<IReadOnlyList<InvoiceSummaryDto>>> Handle(ListInvoicesOfOrder query, CancellationToken cancellationToken)
    {
        var signedIn = InvoiceSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        return Summaries(await readStore.ListByOrderAsync(query.OrderId, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<IReadOnlyList<InvoiceSummaryDto>>> Handle(GetInvoiceSummaries query, CancellationToken cancellationToken)
    {
        var signedIn = InvoiceSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var ids = InvoiceSupport.Ids((query.Ids ?? []).Select(id => (Guid?)id));
        if (ids.Count > InvoiceSupport.MaxIds)
        {
            return Result.Fail(new ValidationError(nameof(query.Ids), InvoiceMessages.TooManyIds));
        }

        return ids.Count == 0
            ? Result.Ok<IReadOnlyList<InvoiceSummaryDto>>([])
            : Summaries(await readStore.ListByIdsAsync(ids, cancellationToken).ConfigureAwait(false));
    }

    public async Task<Result<DossierInvoiceFactsDto>> Handle(GetDossierInvoiceFacts query, CancellationToken cancellationToken)
    {
        var signedIn = InvoiceSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var facts = await readStore.GetDossierFactsAsync(query.DossierId, cancellationToken).ConfigureAwait(false);
        return Result.Ok(new DossierInvoiceFactsDto(facts.InvoiceCount, facts.DraftCount, facts.LatestInvoiceDate));
    }

    public async Task<Result<IReadOnlyList<Guid>>> Handle(FindDossierIdsByInvoiceNumber query, CancellationToken cancellationToken)
    {
        var signedIn = InvoiceSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        if (query.NumberFrom is null && query.NumberTo is null)
        {
            return Result.Ok<IReadOnlyList<Guid>>([]);
        }

        if (query.Limit is < 1 or > MaxDossierLimit)
        {
            return Result.Fail(new ValidationError(nameof(query.Limit), "Die Höchstzahl muss zwischen 1 und 10'000 liegen."));
        }

        return Result.Ok(await readStore.FindDossierIdsByNumberAsync(query.NumberFrom, query.NumberTo, query.Limit, cancellationToken)
            .ConfigureAwait(false));
    }

    private static Result<IReadOnlyList<InvoiceSummaryDto>> Summaries(IReadOnlyList<InvoiceSummaryRow> rows) =>
        Result.Ok<IReadOnlyList<InvoiceSummaryDto>>([.. rows.Select(InvoiceMapping.ToSummaryDto)]);
}

public sealed class InvoiceUsageHandlers(IInvoiceReadStore readStore, ICurrentUser currentUser)
    : IQueryHandler<IsCurrencyUsed, bool>,
        IQueryHandler<IsBankUsed, bool>,
        IQueryHandler<IsVatCodeUsed, bool>,
        IQueryHandler<IsCustomerUsed, bool>
{
    public Task<Result<bool>> Handle(IsCurrencyUsed query, CancellationToken cancellationToken) =>
        IsReferencedAsync(InvoiceReferenceKind.Currency, query.CurrencyId, cancellationToken);

    public Task<Result<bool>> Handle(IsBankUsed query, CancellationToken cancellationToken) =>
        IsReferencedAsync(InvoiceReferenceKind.Bank, query.BankId, cancellationToken);

    public Task<Result<bool>> Handle(IsVatCodeUsed query, CancellationToken cancellationToken) =>
        IsReferencedAsync(InvoiceReferenceKind.VatCode, query.VatCodeId, cancellationToken);

    public Task<Result<bool>> Handle(IsCustomerUsed query, CancellationToken cancellationToken) =>
        IsReferencedAsync(InvoiceReferenceKind.Customer, query.CustomerId, cancellationToken);

    private async Task<Result<bool>> IsReferencedAsync(InvoiceReferenceKind kind, Guid id, CancellationToken cancellationToken)
    {
        var signedIn = InvoiceSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        return id == Guid.Empty
            ? Result.Ok(false)
            : Result.Ok(await readStore.IsReferencedAsync(kind, id, cancellationToken).ConfigureAwait(false));
    }
}
