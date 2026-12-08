using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Domain.Series;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Invoice.Application.Series;

// ---------------------------------------------------------------------------
// Serienfakturierung: Abfragen (Entwurf «Rechnung» 5.9, 8.4)
// ---------------------------------------------------------------------------

/// <summary>Was die Maske im Augenblick kann; ohne Mietkonto zeigt sie den Hinweis und die Suche (Entwurf 8.2).</summary>
public sealed record GetSeriesCapabilities : IQuery<SeriesCapabilitiesDto>;

/// <summary>
/// «Neu»: Vorschlag je Auftrag des Dossiers mit offenen Mietpositionen (R-81, R-82), dazu die schon
/// gespeicherten Rechnungen des offenen Laufs (R-86). Ohne Nebenwirkung (F-08).
/// </summary>
/// <param name="ConfirmAdvanceBilling">Reg. C-093: Periodenende mehr als 12 Monate voraus bestätigt (nur für diesen Aufruf).</param>
public sealed record GetSeriesProposal(Guid DossierId, DateOnly PeriodEndDate, Guid VatCodeId, Guid? ResponsibleUserId, bool ConfirmAdvanceBilling = false)
    : IQuery<SeriesProposalDto>;

/// <summary>Rechnet eine Rechnung des Vorschlags mit den Eingaben der Maske neu (ein Rechenweg, F-05); speichert nichts.</summary>
/// <param name="ConfirmAdvanceBilling">Reg. C-093: Periodenende mehr als 12 Monate voraus bestätigt (nur für diesen Aufruf).</param>
public sealed record CalculateSeriesInvoice(
    Guid DossierId,
    DateOnly PeriodEndDate,
    Guid VatCodeId,
    Guid? ResponsibleUserId,
    SeriesInvoiceInput Invoice,
    bool ConfirmAdvanceBilling = false)
    : IQuery<SeriesInvoiceDto>;

/// <summary>
/// Ein gespeicherter Lauf mit seinen Rechnungen und, solange er offen ist, dem restlichen Vorschlag.
/// Auch ein Lauf mit einem Periodenende über der Grenze der Vorausfakturierung bleibt lesbar und ladbar
/// (Reg. C-093); er trägt dann einen Hinweis, Rechnen und Speichern verlangen die Bestätigung je Aufruf.
/// </summary>
public sealed record GetSeriesRun(Guid Id) : IQuery<SeriesProposalDto>;

/// <summary>
/// «Suchen»: Serienrechnungen, auf dem Server gesucht und geblättert, auch die übernommenen ohne Lauf.
/// Nicht-Administratoren suchen im Bereich ihres Benutzers.
/// </summary>
public sealed record SearchSeriesRuns(SeriesSearchCriteria Criteria, int Page, int PageSize) : IQuery<PagedResult<SeriesInvoiceListItemDto>>;

/// <summary>Liste «Vorschlag Serienfakturierung» als PDF: je Rechnung Kunde, Auftrag, Positionen, Beträge; Summe des Laufs.</summary>
/// <param name="ConfirmAdvanceBilling">Reg. C-093: Periodenende mehr als 12 Monate voraus bestätigt (nur für diesen Aufruf).</param>
public sealed record GetSeriesProposalPdf(Guid DossierId, DateOnly PeriodEndDate, Guid VatCodeId, Guid? ResponsibleUserId, bool ConfirmAdvanceBilling = false)
    : IQuery<InvoicePdf>;

/// <summary>
/// Sammeldruck: ein PDF mit den definitiven Rechnungen des Laufs, jede auf neuer Seite mit eigenem
/// Zahlteil. Ein PDF fasst höchstens <see cref="InvoicePrintLimits.MaxBatch"/> Rechnungen; ein
/// grösserer Lauf wird in Teilen ausgegeben (Befund serie/B6), das Ergebnis nennt die Zahl der Teile.
/// </summary>
/// <param name="Part">Der verlangte Teil, ab 1.</param>
/// <param name="Stamp">
/// Stand der Auswahl, aus der die schon gedruckten Teile stammen (<see cref="SeriesPdfPart.Stamp"/>);
/// leer beim ersten Teil. Weicht er ab, haben sich die Grenzen der Teile verschoben: Der Teil wird
/// nicht geliefert, sondern mit <see cref="SeriesErrors.PrintChangedCode"/> abgelehnt (Befund serie/B6).
/// </param>
public sealed record GetSeriesPdf(Guid RunId, SeriesPrintKind Kind, SeriesPrintSort Sort, int Part = 1, string? Stamp = null) : IQuery<SeriesPdfPart>;

/// <summary>Ein Teil des Sammeldrucks.</summary>
/// <param name="Part">Dieser Teil, ab 1.</param>
/// <param name="PartCount">Anzahl Teile des Sammeldrucks.</param>
/// <param name="InvoiceCount">Anzahl Rechnungen des ganzen Sammeldrucks (alle Teile).</param>
/// <param name="Stamp">Stand der ganzen Auswahl (<see cref="SeriesRules.PrintStamp"/>); die weiteren Teile verlangen ihn.</param>
/// <param name="InvoiceIds">Die Rechnungen dieses Teils in der Reihenfolge des PDF; nur sie erhalten den Eintrag «gedruckt».</param>
public sealed record SeriesPdfPart(InvoicePdf Pdf, int Part, int PartCount, int InvoiceCount, string Stamp, IReadOnlyList<Guid> InvoiceIds);

public sealed class GetSeriesProposalValidator : AbstractValidator<GetSeriesProposal>
{
    public GetSeriesProposalValidator()
    {
        RuleFor(query => query.DossierId).NotEmpty().WithMessage("Bitte ein Dossier wählen.");
        RuleFor(query => query.VatCodeId).NotEmpty().WithMessage("Bitte die MwSt. wählen.");
        RuleFor(query => query.PeriodEndDate)
            .NotEmpty().WithMessage("Bitte das Periodenende eingeben.")
            .LessThanOrEqualTo(AdvanceBilling.MaxPlausibleDate).WithMessage(AdvanceBilling.PeriodEndImplausibleMessage);
    }
}

/// <summary>Reg. C-093, Nachprüfung VF offen 4: Plausibilitätsgrenze des Periodenendes, auch mit Bestätigung.</summary>
public sealed class GetSeriesProposalPdfValidator : AbstractValidator<GetSeriesProposalPdf>
{
    public GetSeriesProposalPdfValidator()
    {
        RuleFor(query => query.PeriodEndDate).LessThanOrEqualTo(AdvanceBilling.MaxPlausibleDate).WithMessage(AdvanceBilling.PeriodEndImplausibleMessage);
    }
}

/// <summary>
/// Reg. C-093, Nachprüfung VF offen 4: Plausibilitätsgrenze des Periodenendes und der Daten der Positionen, auch mit
/// Bestätigung. Die übrigen Prüfungen des Rechnens stehen im Handler.
/// </summary>
public sealed class CalculateSeriesInvoiceValidator : AbstractValidator<CalculateSeriesInvoice>
{
    public CalculateSeriesInvoiceValidator()
    {
        RuleFor(query => query.PeriodEndDate).LessThanOrEqualTo(AdvanceBilling.MaxPlausibleDate).WithMessage(AdvanceBilling.PeriodEndImplausibleMessage);
        RuleFor(query => query.Invoice.Lines)
            .Must(SeriesLineDates.FromPlausible).WithMessage(AdvanceBilling.DateFromImplausibleMessage)
            .Must(SeriesLineDates.ToPlausible).WithMessage(AdvanceBilling.DateToImplausibleMessage)
            .When(query => query.Invoice is not null);
    }
}

/// <summary>Plausibilitätsgrenze von «Datum (Von)» und «Datum (Bis)» der Positionen einer Serienrechnung (Nachprüfung VF, offen 4).</summary>
internal static class SeriesLineDates
{
    public static bool FromPlausible(IReadOnlyList<SeriesLineInput>? lines) =>
        lines is null || lines.All(line => line is null || AdvanceBilling.IsPlausible(line.DateFrom));

    public static bool ToPlausible(IReadOnlyList<SeriesLineInput>? lines) =>
        lines is null || lines.All(line => line is null || AdvanceBilling.IsPlausible(line.DateTo));
}

public sealed class SearchSeriesRunsValidator : AbstractValidator<SearchSeriesRuns>
{
    public const int MaxPageSize = 200;

    public SearchSeriesRunsValidator()
    {
        RuleFor(query => query.Criteria).NotNull();
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1);
        RuleFor(query => query.PageSize).InclusiveBetween(1, MaxPageSize);
    }
}

// ---------------------------------------------------------------------------
// Stand eines Laufs lesen
// ---------------------------------------------------------------------------

/// <summary>
/// Stellt den Stand eines Laufs zusammen: die gespeicherten Rechnungen seiner Zeilen und – solange der
/// Lauf offen und das Mietkonto angeschlossen ist – den Vorschlag für die übrigen Aufträge (R-86).
/// </summary>
public sealed class SeriesRunReader(
    SeriesProposalBuilder builder,
    ISeriesInvoiceActions actions,
    IInvoiceRentSource rent,
    IInvoiceOrderGateway orders,
    IInvoiceDossierDirectory dossiers,
    IInvoiceAddressBook addresses,
    IInvoiceFinance finance,
    IInvoiceOrganisation organisation)
{
    private const int BatchSize = 200;

    public async Task<Result<SeriesProposalDto>> ReadAsync(InvoiceSeriesRun? run, SeriesRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Gespeicherte Rechnungen des Laufs; eine gelöschte Rechnung gibt ihren Auftrag wieder frei.
        var stored = new List<(InvoiceSeriesRunItem Item, InvoiceDto Invoice)>();
        foreach (var item in run?.Items ?? [])
        {
            if (item.InvoiceId is { } invoiceId && await actions.LoadAsync(invoiceId, ct) is { } invoice)
            {
                stored.Add((item, invoice));
            }
        }

        var isOpen = run is null || run.State == InvoiceSeriesRunState.Open;
        SeriesBuild build;
        if (isOpen && rent.IsAvailable)
        {
            var built = await builder.BuildAsync(request, null, null, [.. stored.Select(entry => entry.Item.OrderId)], ct);
            if (built.IsFailed)
            {
                return Result.Fail<SeriesProposalDto>(built.Errors);
            }

            build = built.Value;
        }
        else
        {
            var dossier = await dossiers.GetAsync(request.DossierId, ct);
            if (dossier is null)
            {
                return Result.Fail<SeriesProposalDto>(SeriesErrors.DossierNotFound(request.DossierId));
            }

            var baseCurrency = await finance.GetBaseCurrencyAsync(ct);
            build = new SeriesBuild(dossier, baseCurrency?.IsoCode ?? string.Empty, false, request.ResponsibleUserId ?? Guid.Empty, [], []);
        }

        var invoices = new List<SeriesInvoiceDto>(await StoredAsync(stored, ct));
        foreach (var proposed in build.Invoices)
        {
            // Eine Zeile des Laufs ohne Rechnung trägt die Meldung des letzten Versuchs.
            var item = run?.Items.FirstOrDefault(entry => entry.OrderId == proposed.Dto.OrderId);
            invoices.Add(item is { State: InvoiceSeriesItemState.Failed }
                ? proposed.Dto with { ItemState = SeriesRules.ItemState.Failed, Message = item.Message }
                : proposed.Dto);
        }

        return Result.Ok(new SeriesProposalDto(
            run?.Id.Value,
            run?.Version,
            (int)(run?.State ?? InvoiceSeriesRunState.Open),
            build.Dossier.Id,
            build.Dossier.Number,
            build.Dossier.Name2,
            build.Dossier.IsLocked,
            request.PeriodEndDate,
            request.VatCodeId == Guid.Empty ? null : request.VatCodeId,
            build.ResponsibleUserId == Guid.Empty ? null : build.ResponsibleUserId,
            build.BaseCurrencyIsoCode,
            build.CanEditValueDate,
            [.. invoices.OrderBy(invoice => invoice.OrderNumber)],
            build.Warnings));
    }

    private async Task<IReadOnlyList<SeriesInvoiceDto>> StoredAsync(List<(InvoiceSeriesRunItem Item, InvoiceDto Invoice)> stored, CancellationToken ct)
    {
        if (stored.Count == 0)
        {
            return [];
        }

        var headers = new Dictionary<Guid, InvoicingOrderHeader>();
        foreach (var chunk in stored.Select(entry => entry.Item.OrderId).Distinct().Chunk(BatchSize))
        {
            foreach (var header in await orders.GetOrderHeadersAsync(chunk, ct))
            {
                headers[header.OrderId] = header;
            }
        }

        var addressById = new Dictionary<Guid, InvoiceAddress>();
        var addressIds = stored.Where(entry => entry.Invoice.Header.InvoiceAddressId is not null).Select(entry => entry.Invoice.Header.InvoiceAddressId!.Value).Distinct();
        foreach (var chunk in addressIds.Chunk(BatchSize))
        {
            foreach (var address in await addresses.GetManyAsync(chunk, ct))
            {
                addressById[address.Id] = address;
            }
        }

        var deliveryTypes = await organisation.GetTypeTextsAsync(SeriesRules.DeliveryTypeGroupKey, InvoiceLanguages.Default, ct);
        return [.. stored.Select(entry => ToDto(
            entry.Item,
            entry.Invoice,
            headers.GetValueOrDefault(entry.Item.OrderId),
            entry.Invoice.Header.InvoiceAddressId is { } addressId ? addressById.GetValueOrDefault(addressId) : null,
            deliveryTypes))];
    }

    /// <summary>
    /// Eine gespeicherte Serienrechnung in der Maske: gesperrt. Sie ist eine gewöhnliche Rechnung und wird
    /// in der Maske «Rechnung» geändert (R-88).
    /// </summary>
    internal static SeriesInvoiceDto ToDto(
        InvoiceSeriesRunItem item,
        InvoiceDto invoice,
        InvoicingOrderHeader? order,
        InvoiceAddress? address,
        IReadOnlyDictionary<int, string> deliveryTypes)
    {
        var line = invoice.Lines.FirstOrDefault(entry => entry.OrderId == item.OrderId);
        var contact = address?.Contacts.FirstOrDefault(entry => entry.Id == invoice.Header.InvoiceContactId);
        var deliveryType = order?.DeliveryTypeNumber ?? 0;
        var state = invoice.Status == InvoiceStatus.Draft
            ? item.State == InvoiceSeriesItemState.Failed ? SeriesRules.ItemState.Failed : SeriesRules.ItemState.Saved
            : SeriesRules.ItemState.Finalized;
        return new SeriesInvoiceDto(
            item.OrderId,
            order?.Number ?? line?.OrderNumber ?? 0,
            order?.CustomerReference ?? line?.OrderReference ?? string.Empty,
            invoice.Id,
            invoice.Version,
            invoice.Number,
            invoice.Status,
            state,
            state == SeriesRules.ItemState.Failed ? item.Message : string.Empty,
            IsSelected: false,
            IsEditable: false,
            deliveryType,
            deliveryTypes.GetValueOrDefault(deliveryType, string.Empty),
            invoice.Header.TargetDossierId,
            invoice.Names.TargetDossierNumber,
            invoice.InvoiceDate,
            invoice.Header.ValueDate,
            invoice.Header.CustomerId,
            invoice.Names.CustomerNumber ?? 0,
            invoice.Names.CustomerName,
            invoice.Names.IsInternalCustomer,
            invoice.Header.InvoiceAddressId,
            SeriesProposalBuilder.AddressName(address),
            invoice.Header.InvoiceContactId,
            contact?.Name ?? string.Empty,
            (int)invoice.Header.PaymentSlipKind,
            invoice.Header.CurrencyId,
            invoice.Names.CurrencyIsoCode,
            invoice.ExchangeRate,
            invoice.IsForeignCurrency,
            SeriesProposalBuilder.ToAmounts(invoice.Totals),
            [],
            [.. invoice.Lines.Select(ToLineDto)],
            []);
    }

    private static SeriesLineDto ToLineDto(InvoiceLineDto line) => new(
        SeriesRules.StoredLineKey(line.Id ?? Guid.Empty),
        (int)line.Origin,
        IsSelected: true,
        line.OrderNumber,
        line.OrderReference ?? string.Empty,
        line.DocumentNumber,
        line.LedgerAccountNumber ?? string.Empty,
        line.LedgerAccountName,
        (int)(line.Kind ?? Helios.Shared.Domain.Pricing.PriceLineKind.Other),
        line.ItemId,
        line.ItemNumber ?? string.Empty,
        line.ItemName ?? string.Empty,
        line.IsOverwritable,
        line.IsDiscountAllowed,
        line.IsFlatPrice,
        line.Factor,
        line.Quantity,
        line.UnitPrice,
        line.UnitPriceForeign,
        line.DiscountPercent,
        line.VatCodeId,
        line.VatRatePercent,
        line.NetAmount,
        line.DiscountAmount,
        line.VatAmount,
        line.GrossAmount,
        line.NetAmountForeign,
        line.DiscountAmountForeign,
        line.VatAmountForeign,
        line.GrossAmountForeign,
        line.DateFrom,
        line.DateTo,
        line.IsFinalInvoice,
        line.HasReturns,
        line.TextBlock ?? string.Empty);
}

// ---------------------------------------------------------------------------
// Handler
// ---------------------------------------------------------------------------

public sealed class GetSeriesCapabilitiesHandler(
    IInvoiceRentSource rent,
    IInvoiceOrderGateway orders,
    IInvoiceDossierDirectory dossiers,
    InvoiceSettings settings,
    ICurrentUser currentUser)
    : IQueryHandler<GetSeriesCapabilities, SeriesCapabilitiesDto>
{
    public Task<Result<SeriesCapabilitiesDto>> Handle(GetSeriesCapabilities request, CancellationToken cancellationToken) =>
        Task.FromResult(SeriesAccess.CanView(currentUser)
            ? Result.Ok(new SeriesCapabilitiesDto(rent.IsAvailable, orders.IsAvailable, dossiers.IsAvailable, settings.MailDeliveryTypeNumbers.Length > 0))
            : Result.Fail<SeriesCapabilitiesDto>(ForbiddenError.MissingPermission(InvoicePermissions.SeriesView)));
}

/// <summary>Rechte der Serienfakturierung (Entwurf 3.8): Wer ändern darf, darf auch lesen.</summary>
internal static class SeriesAccess
{
    public static bool CanView(ICurrentUser user) =>
        user.HasPermission(InvoicePermissions.SeriesView) || user.HasPermission(InvoicePermissions.SeriesEdit);

    public static bool CanEdit(ICurrentUser user) => user.HasPermission(InvoicePermissions.SeriesEdit);

    /// <summary>
    /// Speichern und Abschliessen gehen durch die Dienste der Rechnung (R-84, R-85), die ihr eigenes
    /// Recht verlangen: Wer Serienrechnungen speichert oder abschliesst, braucht auch
    /// <see cref="InvoicePermissions.Edit"/> (Entscheid zum Befund ablauf/B8; die Rollen erhalten beide Rechte).
    /// </summary>
    public static bool CanSaveInvoices(ICurrentUser user) => user.HasPermission(InvoicePermissions.Edit);

    /// <summary>
    /// Der Sammeldruck gibt Rechnungen aus und vermerkt den Druck in ihrem Journal; wie beim Druck einer
    /// einzelnen Rechnung verlangt das <see cref="InvoicePermissions.View"/>. Ohne das Recht schriebe das
    /// Journal sonst still nichts.
    /// </summary>
    public static bool CanPrintInvoices(ICurrentUser user) => user.HasPermission(InvoicePermissions.View);

    /// <summary>Vorbedingung von Vorschlag und Lauf: Recht und Mietkonto (Entwurf 5.9).</summary>
    public static Result EnsureCanPropose(ICurrentUser user, IInvoiceRentSource rent)
    {
        if (!CanEdit(user))
        {
            return Result.Fail(ForbiddenError.MissingPermission(InvoicePermissions.SeriesEdit));
        }

        return rent.IsAvailable ? Result.Ok() : Result.Fail(IntegrationErrors.Unavailable(SeriesErrors.RentSourcePort));
    }

    /// <summary>Vorbedingung des Speicherns: wie der Vorschlag, dazu das Recht der Rechnung – geprüft, bevor ein Lauf entsteht.</summary>
    public static Result EnsureCanSave(ICurrentUser user, IInvoiceRentSource rent)
    {
        var allowed = EnsureCanPropose(user, rent);
        if (allowed.IsFailed)
        {
            return allowed;
        }

        return CanSaveInvoices(user) ? Result.Ok() : Result.Fail(SeriesErrors.InvoiceEditMissing());
    }
}

public sealed class GetSeriesProposalHandler(
    SeriesRunReader reader,
    IInvoiceSeriesRunRepository runs,
    IInvoiceRentSource rent,
    ICurrentUser currentUser)
    : IQueryHandler<GetSeriesProposal, SeriesProposalDto>
{
    public async Task<Result<SeriesProposalDto>> Handle(GetSeriesProposal request, CancellationToken cancellationToken)
    {
        var allowed = SeriesAccess.EnsureCanPropose(currentUser, rent);
        if (allowed.IsFailed)
        {
            return Result.Fail<SeriesProposalDto>(allowed.Errors);
        }

        // R-86: Ein zweiter Vorschlag für dasselbe Dossier und Periodenende setzt den offenen Lauf fort.
        var run = await runs.FindOpenAsync(request.DossierId, request.PeriodEndDate, cancellationToken);
        var result = await reader.ReadAsync(
            run,
            new SeriesRequest(request.DossierId, request.PeriodEndDate, request.VatCodeId, request.ResponsibleUserId ?? run?.ResponsibleUserId, request.ConfirmAdvanceBilling),
            cancellationToken);
        return result.IsSuccess && result.Value.IsDossierLocked
            ? Result.Fail<SeriesProposalDto>(SeriesErrors.DossierLocked())
            : result;
    }
}

public sealed class CalculateSeriesInvoiceHandler(SeriesProposalBuilder builder, IInvoiceRentSource rent, ICurrentUser currentUser)
    : IQueryHandler<CalculateSeriesInvoice, SeriesInvoiceDto>
{
    public async Task<Result<SeriesInvoiceDto>> Handle(CalculateSeriesInvoice request, CancellationToken cancellationToken)
    {
        var allowed = SeriesAccess.EnsureCanPropose(currentUser, rent);
        if (allowed.IsFailed)
        {
            return Result.Fail<SeriesInvoiceDto>(allowed.Errors);
        }

        if (request.Invoice is null || request.Invoice.OrderId == Guid.Empty)
        {
            return Result.Fail<SeriesInvoiceDto>(new ValidationError(nameof(CalculateSeriesInvoice.Invoice), "Die Rechnung fehlt."));
        }

        if ((request.Invoice.Lines?.Count ?? 0) > SeriesRules.MaxLinesPerInvoice)
        {
            return Result.Fail<SeriesInvoiceDto>(new ValidationError(nameof(CalculateSeriesInvoice.Invoice), $"Höchstens {SeriesRules.MaxLinesPerInvoice} Positionen je Rechnung."));
        }

        var built = await builder.BuildAsync(
            new SeriesRequest(request.DossierId, request.PeriodEndDate, request.VatCodeId, request.ResponsibleUserId, request.ConfirmAdvanceBilling),
            [request.Invoice],
            [request.Invoice.OrderId],
            null,
            cancellationToken);
        if (built.IsFailed)
        {
            return Result.Fail<SeriesInvoiceDto>(built.Errors);
        }

        var invoice = built.Value.Invoices.FirstOrDefault(entry => entry.Dto.OrderId == request.Invoice.OrderId);
        return invoice is null
            ? Result.Fail<SeriesInvoiceDto>(SeriesErrors.NoOpenRentItems())
            : Result.Ok(invoice.Dto);
    }
}

public sealed class GetSeriesRunHandler(SeriesRunReader reader, IInvoiceSeriesRunRepository runs, IDateTimeProvider clock, ICurrentUser currentUser)
    : IQueryHandler<GetSeriesRun, SeriesProposalDto>
{
    public async Task<Result<SeriesProposalDto>> Handle(GetSeriesRun request, CancellationToken cancellationToken)
    {
        if (!SeriesAccess.CanView(currentUser))
        {
            return Result.Fail<SeriesProposalDto>(ForbiddenError.MissingPermission(InvoicePermissions.SeriesView));
        }

        var run = await runs.GetByIdAsync(InvoiceSeriesRunId.From(request.Id), cancellationToken);
        if (run is null)
        {
            return Result.Fail<SeriesProposalDto>(SeriesErrors.RunNotFound(request.Id));
        }

        // Reg. C-093: Ein gespeicherter Lauf bleibt lesbar und ladbar, auch mit einem Periodenende über der
        // Grenze. Anzeigen verrechnet nichts; Rechnen und Speichern verlangen die Bestätigung je Aufruf.
        var result = await reader.ReadAsync(
            run,
            new SeriesRequest(run.DossierId, run.PeriodEndDate, run.VatCodeId, run.ResponsibleUserId, ConfirmAdvanceBilling: true),
            cancellationToken);
        // Der Hinweis nur beim offenen Lauf: Ein abgeschlossener lässt weder Rechnen noch Speichern zu (Nachprüfung VF, offen 3).
        return result.IsSuccess
            && run.State == InvoiceSeriesRunState.Open
            && AdvanceBilling.LoadedRunWarning(run.PeriodEndDate, clock.Today) is { } warning
            ? Result.Ok(result.Value with { Warnings = [.. result.Value.Warnings, warning] })
            : result;
    }
}

public sealed class SearchSeriesRunsHandler(
    IInvoiceReadStore invoices,
    IInvoiceSeriesRunRepository runs,
    IInvoiceOrderGateway orders,
    IInvoiceDossierDirectory dossiers,
    IInvoiceCustomerDirectory customers,
    IInvoiceFinance finance,
    IInvoiceOrganisation organisation,
    ICurrentUser currentUser)
    : IQueryHandler<SearchSeriesRuns, PagedResult<SeriesInvoiceListItemDto>>
{
    /// <summary>Höchstzahl der Dossiers, auf die die Kriterien des Auftrags die Suche einschränken.</summary>
    public const int MaxDossiersByOrder = 500;

    private const int BatchSize = 200;

    public async Task<Result<PagedResult<SeriesInvoiceListItemDto>>> Handle(SearchSeriesRuns request, CancellationToken cancellationToken)
    {
        if (!SeriesAccess.CanView(currentUser))
        {
            return Result.Fail<PagedResult<SeriesInvoiceListItemDto>>(ForbiddenError.MissingPermission(InvoicePermissions.SeriesView));
        }

        var criteria = request.Criteria;
        IReadOnlyCollection<Guid>? dossierIds = criteria.DossierId is { } dossierId ? [dossierId] : null;

        // «Referenz» und «Lade-/Abladeadresse» gehören dem Auftrag: Er nennt die Dossiers (Entwurf 5.1).
        var orderCriteria = new InvoiceOrderCriteria(criteria.CustomerReference, null, null, null, null, criteria.LoadingCity, criteria.UnloadingCity);
        if (!orderCriteria.IsEmpty)
        {
            var found = await orders.FindDossierIdsAsync(orderCriteria, MaxDossiersByOrder, cancellationToken);
            dossierIds = dossierIds is null ? found : [.. dossierIds.Intersect(found)];
            if (dossierIds.Count == 0)
            {
                return Result.Ok(PagedResult<SeriesInvoiceListItemDto>.Empty(request.Page, request.PageSize));
            }
        }

        // Wer nicht Administrator ist, sucht im Bereich seines Benutzers (Entwurf 3.8).
        var user = await organisation.GetCurrentUserAsync(cancellationToken);
        var isAdministrator = user.IsAdministrator || currentUser.HasPermission(InvoicePermissions.Administrator);
        var filter = new InvoiceSearchFilter
        {
            IsSeries = true,
            DepartmentId = isAdministrator ? null : user.DepartmentId,
            NumberFrom = criteria.InvoiceNumberFrom,
            NumberTo = criteria.InvoiceNumberTo,
            InvoiceDateFrom = criteria.DateFrom,
            InvoiceDateTo = criteria.DateTo,
            ResponsibleUserId = criteria.ResponsibleUserId,
            CustomerIds = criteria.CustomerId is { } customerId ? [customerId] : null,
            DossierIds = dossierIds,
        };
        var page = await invoices.SearchAsync(filter, request.Page, request.PageSize, cancellationToken);
        if (page.Items.Count == 0)
        {
            return Result.Ok(PagedResult<SeriesInvoiceListItemDto>.Create([], page.Page, page.PageSize, page.TotalCount));
        }

        // Namen gebündelt (Vertrag K-2): je Liste ein Aufruf mit allen Ids der Seite.
        var customerById = (await customers.GetManyAsync([.. page.Items.Select(row => row.CustomerId).Distinct()], cancellationToken)).ToDictionary(customer => customer.Id);
        var dossierById = (await dossiers.GetManyAsync([.. page.Items.Select(row => row.DossierId).Distinct()], cancellationToken)).ToDictionary(dossier => dossier.Id);
        var userById = (await organisation.GetUserContactsAsync([.. page.Items.Select(row => row.ResponsibleUserId).Distinct()], cancellationToken)).ToDictionary(contact => contact.Id);
        var baseCurrency = await finance.GetBaseCurrencyAsync(cancellationToken);
        var isoByCurrency = new Dictionary<Guid, string>();
        foreach (var row in page.Items.Where(row => row.CurrencyId != baseCurrency?.Id).DistinctBy(row => row.CurrencyId))
        {
            isoByCurrency[row.CurrencyId] = (await finance.GetRateAsync(row.CurrencyId, row.InvoiceDate, cancellationToken))?.IsoCode ?? string.Empty;
        }

        // Lauf und sein Zustand: übernommene Serienrechnungen gehören keinem Lauf an.
        var runByInvoice = new Dictionary<Guid, Guid>();
        foreach (var chunk in page.Items.Select(row => row.Id).Chunk(BatchSize))
        {
            foreach (var summary in await invoices.ListByIdsAsync(chunk, cancellationToken))
            {
                if (summary.SeriesRunId is { } runId)
                {
                    runByInvoice[summary.Id] = runId;
                }
            }
        }

        var stateByRun = new Dictionary<Guid, int>();
        foreach (var runId in runByInvoice.Values.Distinct())
        {
            if (await runs.GetByIdAsync(InvoiceSeriesRunId.From(runId), cancellationToken) is { } run)
            {
                stateByRun[runId] = (int)run.State;
            }
        }

        var items = page.Items
            .Select(row =>
            {
                var customer = customerById.GetValueOrDefault(row.CustomerId);
                Guid? runId = runByInvoice.TryGetValue(row.Id, out var found) && stateByRun.ContainsKey(found) ? found : null;
                var isBase = baseCurrency is not null && row.CurrencyId == baseCurrency.Id;
                return new SeriesInvoiceListItemDto(
                    row.Id,
                    row.Number,
                    row.InvoiceDate,
                    row.Status,
                    row.DossierId,
                    dossierById.GetValueOrDefault(row.DossierId)?.Number,
                    customer?.Number ?? 0,
                    customer?.Name ?? string.Empty,
                    isBase ? row.GrossAmount : row.GrossAmountForeign,
                    isBase ? baseCurrency!.IsoCode : isoByCurrency.GetValueOrDefault(row.CurrencyId, string.Empty),
                    row.ResponsibleUserId,
                    userById.GetValueOrDefault(row.ResponsibleUserId)?.DisplayName ?? string.Empty,
                    runId,
                    runId is { } known ? stateByRun[known] : null,
                    row.IsLegacy);
            })
            .ToList();
        return Result.Ok(PagedResult<SeriesInvoiceListItemDto>.Create(items, page.Page, page.PageSize, page.TotalCount));
    }
}

public sealed class GetSeriesProposalPdfHandler(
    SeriesProposalBuilder builder,
    IInvoiceRentSource rent,
    IPdfRenderer renderer,
    IDateTimeProvider clock,
    ICurrentUser currentUser)
    : IQueryHandler<GetSeriesProposalPdf, InvoicePdf>
{
    public async Task<Result<InvoicePdf>> Handle(GetSeriesProposalPdf request, CancellationToken cancellationToken)
    {
        var allowed = SeriesAccess.EnsureCanPropose(currentUser, rent);
        if (allowed.IsFailed)
        {
            return Result.Fail<InvoicePdf>(allowed.Errors);
        }

        var built = await builder.BuildAsync(
            new SeriesRequest(request.DossierId, request.PeriodEndDate, request.VatCodeId, request.ResponsibleUserId, request.ConfirmAdvanceBilling),
            null,
            null,
            null,
            cancellationToken);
        if (built.IsFailed)
        {
            return Result.Fail<InvoicePdf>(built.Errors);
        }

        var document = SeriesProposalDocument.Compose(built.Value, request.PeriodEndDate, clock.Today);
        try
        {
            var pdf = await renderer.RenderAsync(document, cancellationToken);
            var number = InvoicePrintFormat.Number(built.Value.Dossier.Number);
            return Result.Ok(new InvoicePdf(pdf.Content, $"Vorschlag-Serienfakturierung-{number}.pdf", pdf.PageCount, built.Value.Warnings));
        }
        catch (PrintDocumentException exception)
        {
            return Result.Fail<InvoicePdf>(InvoicePrintErrors.NotPrintable(exception.Message));
        }
    }
}

public sealed class GetSeriesPdfHandler(
    IInvoiceSeriesRunRepository runs,
    ISeriesInvoiceActions actions,
    ICurrentUser currentUser)
    : IQueryHandler<GetSeriesPdf, SeriesPdfPart>
{
    public async Task<Result<SeriesPdfPart>> Handle(GetSeriesPdf request, CancellationToken cancellationToken)
    {
        if (!SeriesAccess.CanView(currentUser))
        {
            return Result.Fail<SeriesPdfPart>(ForbiddenError.MissingPermission(InvoicePermissions.SeriesView));
        }

        if (!SeriesAccess.CanPrintInvoices(currentUser))
        {
            return Result.Fail<SeriesPdfPart>(SeriesErrors.InvoiceViewMissing());
        }

        var run = await runs.GetByIdAsync(InvoiceSeriesRunId.From(request.RunId), cancellationToken);
        if (run is null)
        {
            return Result.Fail<SeriesPdfPart>(SeriesErrors.RunNotFound(request.RunId));
        }

        var part = await SeriesPrintSelection.SelectPartAsync(run, request.Kind, request.Sort, request.Part, actions, cancellationToken);

        // Die Teile werden einzeln verlangt und jedes Mal neu geschnitten: Hat sich die Auswahl seit dem ersten
        // Teil geändert, verschieben sich die Grenzen. Dann kein Teil, sonst würden Rechnungen übersprungen oder
        // doppelt gedruckt (Befund serie/B6).
        if (!string.IsNullOrEmpty(request.Stamp) && !string.Equals(request.Stamp, part.Stamp, StringComparison.Ordinal))
        {
            return Result.Fail<SeriesPdfPart>(SeriesErrors.PrintSelectionChanged(part.InvoiceCount, part.PartCount));
        }

        if (part.InvoiceCount == 0)
        {
            return Result.Fail<SeriesPdfPart>(SeriesErrors.NothingToPrint());
        }

        if (part.Invoices.Count == 0)
        {
            return Result.Fail<SeriesPdfPart>(SeriesErrors.PrintPartOutOfRange(request.Part, part.PartCount));
        }

        // Ein Sammeldruck fasst höchstens InvoicePrintLimits.MaxBatch Rechnungen; ein grösserer Lauf kommt in Teilen (Befund serie/B6).
        var pdf = await actions.BuildPdfAsync([.. part.Invoices.Select(invoice => invoice.Id!.Value)], request.Kind == SeriesPrintKind.Copies, cancellationToken);
        if (pdf.IsFailed)
        {
            return Result.Fail<SeriesPdfPart>(pdf.Errors);
        }

        var file = part.PartCount > 1
            ? pdf.Value with { FileName = string.Create(CultureInfo.InvariantCulture, $"Serienrechnungen-Teil-{part.Part}-von-{part.PartCount}.pdf") }
            : pdf.Value;
        return Result.Ok(new SeriesPdfPart(file, part.Part, part.PartCount, part.InvoiceCount, part.Stamp, [.. part.Invoices.Select(invoice => invoice.Id!.Value)]));
    }
}

/// <summary>Die Rechnungen eines Teils des Sammeldrucks.</summary>
/// <param name="Invoices">Die Rechnungen dieses Teils in der Reihenfolge des Drucks; leer, wenn es den Teil nicht gibt.</param>
/// <param name="InvoiceCount">Alle Rechnungen des Sammeldrucks.</param>
/// <param name="Stamp">Stand der ganzen Auswahl (<see cref="SeriesRules.PrintStamp"/>).</param>
internal sealed record SeriesPrintPart(IReadOnlyList<InvoiceDto> Invoices, int Part, int PartCount, int InvoiceCount, string Stamp);

/// <summary>Welche Rechnungen eines Laufs der Sammeldruck ausgibt (Entwurf 5.9); dieselbe Auswahl für PDF und Journal.</summary>
internal static class SeriesPrintSelection
{
    /// <summary>
    /// Die Rechnungen des verlangten Teils: alle nach <see cref="SelectAsync"/>, sortiert, in Teilen zu
    /// höchstens <see cref="InvoicePrintLimits.MaxBatch"/> (die Grenze eines Sammeldrucks).
    /// </summary>
    public static async Task<SeriesPrintPart> SelectPartAsync(
        InvoiceSeriesRun run,
        SeriesPrintKind kind,
        SeriesPrintSort sort,
        int part,
        ISeriesInvoiceActions actions,
        CancellationToken ct)
    {
        var finals = await SelectAsync(run, kind, actions, ct);
        var sorted = SeriesRules.SortForPrint(finals, sort, invoice => invoice.Number, invoice => invoice.Names.CustomerName);
        var partCount = SeriesRules.PrintPartCount(sorted.Count, InvoicePrintLimits.MaxBatch);
        IReadOnlyList<InvoiceDto> invoices = part < 1 || part > partCount
            ? []
            : [.. sorted.Skip((part - 1) * InvoicePrintLimits.MaxBatch).Take(InvoicePrintLimits.MaxBatch)];
        var stamp = SeriesRules.PrintStamp(kind, sort, sorted.Select(invoice => invoice.Id!.Value));
        return new SeriesPrintPart(invoices, part, partCount, sorted.Count, stamp);
    }

    /// <summary>
    /// Die definitiven Rechnungen des Laufs; bei <see cref="SeriesPrintKind.PaperOnly"/> ohne die
    /// gemailten. Entwürfe und gelöschte Rechnungen werden nie gedruckt.
    /// </summary>
    public static async Task<IReadOnlyList<InvoiceDto>> SelectAsync(InvoiceSeriesRun run, SeriesPrintKind kind, ISeriesInvoiceActions actions, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(actions);

        var finals = new List<InvoiceDto>();
        foreach (var item in run.Items)
        {
            if (item.InvoiceId is { } invoiceId
                && await actions.LoadAsync(invoiceId, ct) is { Status: InvoiceStatus.Final } invoice
                && (kind != SeriesPrintKind.PaperOnly || !await actions.WasMailedAsync(invoiceId, ct)))
            {
                finals.Add(invoice);
            }
        }

        return finals;
    }
}

/// <summary>Baut die Liste «Vorschlag Serienfakturierung» als Druckdokument (Entwurf 5.9).</summary>
public static class SeriesProposalDocument
{
    public static PrintDocument Compose(SeriesBuild build, DateOnly periodEndDate, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(build);

        var blocks = new List<PrintBlock> { new PrintHeading("Vorschlag Serienfakturierung") };
        var columns = new PrintTableColumn[]
        {
            new("Artikel", 52),
            new("Zeitraum", 36),
            new("Periode", 14, PrintAlignment.Right),
            new("Menge", 15, PrintAlignment.Right),
            new("Preis", 18, PrintAlignment.Right),
            new("Rabatt %", 12, PrintAlignment.Right),
            new("Betrag", 18, PrintAlignment.Right),
        };
        foreach (var invoice in build.Invoices.Select(entry => entry.Dto))
        {
            var foreign = invoice.IsForeignCurrency;
            blocks.Add(new PrintHeading(
                $"Auftrag {InvoicePrintFormat.OrderNumber(invoice.OrderNumber)} · Kunde {invoice.CustomerNumber} {invoice.CustomerName}".Trim(),
                2));
            var rows = invoice.Lines
                .Where(line => line.IsSelected)
                .Select(line => new PrintTableRow(
                [
                    $"{line.ItemNumber} {line.ItemName}".Trim(),
                    line.DateFrom is null ? string.Empty : $"{InvoicePrintFormat.Date(line.DateFrom)} – {InvoicePrintFormat.Date(line.DateTo)}",
                    InvoicePrintFormat.Quantity(line.Factor),
                    InvoicePrintFormat.Quantity(line.Quantity),
                    InvoicePrintFormat.Amount(foreign ? line.UnitPriceForeign : line.UnitPrice),
                    InvoicePrintFormat.Percent(line.DiscountPercent),
                    InvoicePrintFormat.Amount(foreign ? line.NetAmountForeign - line.DiscountAmountForeign : line.NetAmount - line.DiscountAmount),
                ]))
                .ToList();
            var amounts = invoice.Amounts;
            rows.Add(new PrintTableRow(
                ["Netto", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, InvoicePrintFormat.Amount(foreign ? amounts.NetAmountForeign - amounts.DiscountAmountForeign : amounts.NetAmount - amounts.DiscountAmount)],
                PrintRowStyle.Subtotal));
            rows.Add(new PrintTableRow(
                ["MwSt.", string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, InvoicePrintFormat.Amount(foreign ? amounts.VatAmountForeign : amounts.VatAmount)],
                PrintRowStyle.Subtotal));
            rows.Add(new PrintTableRow(
                [$"Gesamtbetrag {invoice.CurrencyIsoCode}".Trim(), string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, InvoicePrintFormat.Amount(foreign ? amounts.GrossAmountForeign : amounts.GrossAmount)],
                PrintRowStyle.Total));
            blocks.Add(new PrintTable(columns, rows));
            blocks.Add(new PrintSpacer(4));
        }

        // Summe des Laufs in Hauswährung (jede Rechnung trägt ihren Gesamtbetrag auch in Hauswährung).
        blocks.Add(new PrintHeading("Summe des Laufs", 2));
        blocks.Add(new PrintKeyValues(
        [
            new PrintInfoLine("Rechnungen", build.Invoices.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new PrintInfoLine("Nettobetrag", InvoicePrintFormat.Amount(build.Invoices.Sum(entry => entry.Dto.Amounts.NetAmount - entry.Dto.Amounts.DiscountAmount))),
            new PrintInfoLine("MwSt.-Betrag", InvoicePrintFormat.Amount(build.Invoices.Sum(entry => entry.Dto.Amounts.VatAmount))),
            new PrintInfoLine($"Gesamtbetrag {build.BaseCurrencyIsoCode}".Trim(), InvoicePrintFormat.Amount(build.Invoices.Sum(entry => entry.Dto.Amounts.GrossAmount))),
        ]));

        return new PrintDocument
        {
            Title = "Vorschlag Serienfakturierung",
            Info =
            [
                new PrintInfoLine("Dossier", $"{InvoicePrintFormat.DossierNumber(build.Dossier.Number)} {build.Dossier.Name2}".Trim()),
                new PrintInfoLine("Periodenende", InvoicePrintFormat.Date(periodEndDate)),
                new PrintInfoLine("Erstellt am", InvoicePrintFormat.Date(today)),
            ],
            Blocks = blocks,
        };
    }
}
