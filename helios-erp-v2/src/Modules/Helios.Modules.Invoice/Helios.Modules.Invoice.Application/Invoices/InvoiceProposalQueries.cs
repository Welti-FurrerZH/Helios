using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>
/// Vorschlag einer Rechnung aus dem Dossier (W-1, W-2; Entwurf 4.2, 5.2): Kopf und Liste «Auftrag».
/// Nichts wird gespeichert (F-08). Recht: <c>invoice.invoices.edit</c>.
/// </summary>
/// <param name="DossierId">Das Dossier.</param>
/// <param name="OrderId">Nur dieser Auftrag und seine direkten Unteraufträge (W-1).</param>
public sealed record GetInvoiceProposal(Guid DossierId, Guid? OrderId) : IQuery<InvoiceDto>;

/// <summary>
/// Vorschlag einer Rechnung ohne Auftrag (W-6): Kopf aus dem Dialog, keine Etappen. Der Bereich ist
/// für Nicht-Administratoren der Bereich des Benutzers. Recht: <c>invoice.invoices.edit</c>.
/// </summary>
public sealed record GetInvoiceProposalWithoutOrder(Guid DepartmentId, Guid BranchId, Guid CustomerId, InvoiceKind Kind, DateOnly? ValueDate)
    : IQuery<InvoiceDto>;

/// <summary>
/// «Neue Kopie anlegen» (W-7, R-76): Vorschlag einer Gutschrift aus einer definitiven Rechnung.
/// Gespeichert wird erst mit «Speichern» (F-09). Recht: <c>invoice.invoices.edit</c>.
/// </summary>
public sealed record GetCreditNoteProposal(Guid SourceInvoiceId) : IQuery<InvoiceDto>;

/// <summary>Die Liste «Auftrag» eines Dossiers (R-10). Recht: <c>invoice.invoices.view</c>.</summary>
public sealed record ListBillableTasksForInvoice(Guid DossierId, Guid? OrderId, Guid? InvoiceId) : IQuery<IReadOnlyList<InvoiceTaskDto>>;

/// <summary>«Etappe ankreuzen» (R-15, 4.4): Vorschlag der Positionen. Recht: <c>invoice.invoices.edit</c>.</summary>
/// <param name="ConfirmAdvanceBilling">
/// Reg. C-093: Mietperioden bis zu einem Periodenende mehr als 12 Monate voraus sind bestätigt; die
/// Bestätigung gilt nur für diesen Aufruf (<see cref="AdvanceBilling"/>).
/// </param>
public sealed record GetBillableLines(BillableLinesRequest Request, bool ConfirmAdvanceBilling = false) : IQuery<BillableLinesDto>;

/// <summary>
/// Reg. C-093, Nachprüfung VF offen 4: Plausibilitätsgrenze des Periodenendes, auch mit Bestätigung. Ein Datum wie
/// der 31.12.9999 liesse das Rechnen der Mietperioden scheitern; ein weites Datum rechnete je Position Zehntausende
/// Perioden, und das Mietkonto rechnet, bevor die Grenze der Vorausfakturierung geprüft werden kann.
/// </summary>
public sealed class GetBillableLinesValidator : AbstractValidator<GetBillableLines>
{
    public GetBillableLinesValidator()
    {
        RuleFor(query => query.Request).NotNull();
        RuleFor(query => query.Request.PeriodEndDate)
            .LessThanOrEqualTo(AdvanceBilling.MaxPlausibleDate)
            .WithMessage(AdvanceBilling.PeriodEndImplausibleMessage)
            .When(query => query.Request is not null);
    }
}

/// <summary>«Rechnen» ohne Speichern (5.3). Recht: <c>invoice.invoices.view</c>.</summary>
public sealed record CalculateInvoice(InvoiceCalculationInput Input) : IQuery<InvoiceCalculationDto>;

/// <summary>Bildet den Vorschlag des Kopfs (Entwurf 4.2, R-01 bis R-08).</summary>
public sealed class InvoiceHeaderProposer(
    IInvoiceCustomerDirectory customers,
    IInvoiceAddressBook addresses,
    IInvoiceFinance finance,
    IInvoiceOrganisation organisation,
    InvoiceSettings settings,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
{
    /// <param name="dossierId">Gutschrifts-Dossier; leer bei einer Rechnung ohne Auftrag.</param>
    /// <param name="firstOrder">Erster Auftrag der Liste nach Auftragsnummer (R-04, R-05).</param>
    public async Task<Result<InvoiceHeaderInput>> ProposeAsync(
        Guid? dossierId,
        Guid departmentId,
        Guid? branchId,
        Guid? customerId,
        InvoiceKind kind,
        DateOnly? valueDate,
        InvoicingOrderHeader? firstOrder,
        CancellationToken cancellationToken)
    {
        // R-02: Kunde des Dossiers; nicht aktiv → Feld leer; gesperrt → keine neue Rechnung.
        var customer = customerId is { } wanted ? await customers.GetAsync(wanted, cancellationToken).ConfigureAwait(false) : null;
        if (customer is { IsBlocked: true })
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.CustomerBlocked, InvoiceMessages.CustomerBlocked));
        }

        if (customer is { IsActive: false } or { IsDeleted: true })
        {
            customer = null;
        }

        // R-04: feste Kondition des Bereichs (Einstellung), sonst des ersten Auftrags, sonst des Kunden.
        var departments = await organisation.GetDepartmentsAsync(cancellationToken).ConfigureAwait(false);
        var department = departments.FirstOrDefault(entry => entry.Id == departmentId);
        var paymentTerm = (department is null ? null : settings.PaymentTermFor(department.Number))
            ?? (firstOrder is { PaymentTermNumber: > 0 } ? firstOrder.PaymentTermNumber : (int?)null)
            ?? customer?.PaymentTermNumber
            ?? 0;

        // R-05: Währung des ersten Auftrags, sonst des Kunden, sonst Hauswährung.
        var baseCurrency = await finance.GetBaseCurrencyAsync(cancellationToken).ConfigureAwait(false);
        var currencyId = InvoiceSupport.NonEmpty(firstOrder?.CurrencyId) ?? InvoiceSupport.NonEmpty(customer?.CurrencyId) ?? baseCurrency?.Id;

        // R-06: die als «Vorgabe für Rechnungen» bezeichnete Bank zur Währung der Rechnung (F-16).
        var bankId = await finance.GetDefaultBankAsync(currencyId, cancellationToken).ConfigureAwait(false);

        return Result.Ok(new InvoiceHeaderInput
        {
            Kind = kind,
            DossierId = dossierId,
            DepartmentId = departmentId,
            BranchId = InvoiceSupport.NonEmpty(branchId),
            // R-08: Sachbearbeiter ist der angemeldete Benutzer (Annahme des Entwurfs).
            ResponsibleUserId = currentUser.Id?.Value,
            CustomerId = customer?.Id,
            InvoiceAddressId = await InvoiceAddressAsync(customer, cancellationToken).ConfigureAwait(false),
            ValueDate = valueDate,
            PeriodEndDate = clock.Today,
            PaymentTermNumber = paymentTerm,
            CurrencyId = currencyId,
            // R-40: MwSt. leer (Pflicht); R-44: interner Kunde erhält den Code der Einstellung.
            VatCodeId = customer is { IsInternal: true } ? InvoiceSupport.NonEmpty(settings.InternalVatCodeId) : null,
            BankId = bankId,
            PaymentSlipKind = kind == InvoiceKind.CreditNote ? PaymentSlipKind.None : PaymentSlipKind.Qr,
            // R-07: Rabatt des Kunden.
            DiscountPercent = customer?.DiscountPercent ?? 0m,
        });
    }

    /// <summary>R-03: Rechnungsadresse des Kunden, wenn gesetzt und aktiv, sonst die Kundenadresse.</summary>
    private async Task<Guid?> InvoiceAddressAsync(InvoiceCustomer? customer, CancellationToken cancellationToken)
    {
        if (customer is null)
        {
            return null;
        }

        if (InvoiceSupport.NonEmpty(customer.InvoiceAddressId) is not { } invoiceAddressId)
        {
            return InvoiceSupport.NonEmpty(customer.AddressId);
        }

        if (!addresses.IsAvailable)
        {
            return invoiceAddressId;
        }

        var found = await addresses.GetManyAsync([invoiceAddressId], cancellationToken).ConfigureAwait(false);
        return found.Any(address => address.Id == invoiceAddressId && address.IsActive && !address.IsDeleted)
            ? invoiceAddressId
            : InvoiceSupport.NonEmpty(customer.AddressId);
    }
}

public sealed class GetInvoiceProposalHandler(
    IInvoiceDossierDirectory dossiers,
    IInvoiceOrderGateway orders,
    IInvoiceItemCatalog items,
    IInvoiceOrganisation organisation,
    InvoiceHeaderProposer proposer,
    InvoiceComposer composer,
    InvoiceDtoFactory factory,
    InvoiceSettings settings,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IQueryHandler<GetInvoiceProposal, InvoiceDto>
{
    public async Task<Result<InvoiceDto>> Handle(GetInvoiceProposal query, CancellationToken cancellationToken)
    {
        var permission = InvoiceSupport.EnsurePermission(currentUser, InvoicePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (!dossiers.IsAvailable)
        {
            return Result.Fail(IntegrationErrors.Unavailable("invoice_dossier_directory"));
        }

        var dossier = await dossiers.GetAsync(query.DossierId, cancellationToken).ConfigureAwait(false);
        if (dossier is null)
        {
            return Result.Fail(InvoiceSupport.DossierNotFound(query.DossierId));
        }

        // R-79: Ein abgeschlossenes oder inaktives Dossier nimmt keine neue Rechnung an.
        if (InvoiceLocks.Dossier(dossier, InvoiceMessages.DossierInvalid) is { } dossierLock)
        {
            return Result.Fail(InvoiceLocks.ToError(dossierLock));
        }

        var tasks = await orders.ListBillableTasksAsync(dossier.Id, InvoiceSupport.NonEmpty(query.OrderId), null, cancellationToken).ConfigureAwait(false);
        if (tasks.IsFailed)
        {
            return Result.Fail(tasks.Errors);
        }

        var headers = await InvoiceProposalSupport.ReadOrdersAsync(
            orders,
            [.. tasks.Value.Select(task => task.OrderId), .. InvoiceSupport.Ids([query.OrderId])],
            cancellationToken).ConfigureAwait(false);
        var firstOrder = headers.Values.Where(order => !order.IsDeleted).OrderBy(order => order.Number).FirstOrDefault();

        var header = await proposer.ProposeAsync(
            dossier.Id,
            dossier.DepartmentId,
            dossier.BranchId,
            dossier.CustomerId,
            InvoiceKind.Invoice,
            null,
            firstOrder,
            cancellationToken).ConfigureAwait(false);
        if (header.IsFailed)
        {
            return Result.Fail(header.Errors);
        }

        var composed = await composer.ComposeAsync(header.Value, [], [], InvoiceBaseline.None, new InvoiceComposeOptions(), cancellationToken)
            .ConfigureAwait(false);
        if (composed.IsFailed)
        {
            return Result.Fail(composed.Errors);
        }

        var dto = await factory.FromProposalAsync(
            composed.Value,
            InvoiceMapping.ToTaskDtos(tasks.Value),
            [],
            InvoiceProposalSupport.FlatRateHints(headers.Values),
            null,
            cancellationToken).ConfigureAwait(false);

        var suggested = await InvoiceProposalSupport.SuggestedLinesAsync(
            header.Value,
            organisation,
            items,
            composer,
            settings,
            clock.Today,
            cancellationToken).ConfigureAwait(false);
        return Result.Ok(dto with { SuggestedLines = suggested });
    }
}

public sealed class GetInvoiceProposalWithoutOrderHandler(
    IInvoiceCustomerDirectory customers,
    IInvoiceItemCatalog items,
    IInvoiceOrganisation organisation,
    InvoiceHeaderProposer proposer,
    InvoiceComposer composer,
    InvoiceDtoFactory factory,
    InvoiceSettings settings,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IQueryHandler<GetInvoiceProposalWithoutOrder, InvoiceDto>
{
    public async Task<Result<InvoiceDto>> Handle(GetInvoiceProposalWithoutOrder query, CancellationToken cancellationToken)
    {
        var permission = InvoiceSupport.EnsurePermission(currentUser, InvoicePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (query.DepartmentId == Guid.Empty)
        {
            return Result.Fail(InvoiceSupport.Required("department", InvoiceMessages.DepartmentRequired));
        }

        if (query.BranchId == Guid.Empty)
        {
            return Result.Fail(InvoiceSupport.Required("branch", InvoiceMessages.BranchRequired));
        }

        if (query.CustomerId == Guid.Empty)
        {
            return Result.Fail(InvoiceSupport.Required("customer", InvoiceMessages.CustomerRequired));
        }

        // 3.8: Wer nicht Administrator ist, erfasst nur im Bereich seines Benutzers (Original: nur im Client gesperrt).
        var department = await InvoiceProposalSupport.EnsureOwnDepartmentAsync(currentUser, organisation, query.DepartmentId, cancellationToken)
            .ConfigureAwait(false);
        if (department.IsFailed)
        {
            return department;
        }

        if (customers.IsAvailable && await customers.GetAsync(query.CustomerId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Result.Fail(InvoiceSupport.CustomerNotFound(query.CustomerId));
        }

        // R-77: Das Valutadatum des Dialogs wählt nur, wer es ändern darf (Kennzeichen der Firma oder
        // des Benutzers); sonst gilt die Vorgabe des gesperrten Felds, das Tagesdatum (Original:
        // xsInvoiceManager.cs:195-199, :363-379). Wie beim Speichern sperrt ohne angeschlossene
        // Systemverwaltung nichts.
        var valueDate = organisation.IsAvailable && !await InvoiceValueDate.CanEditAsync(organisation, cancellationToken).ConfigureAwait(false)
            ? clock.Today
            : query.ValueDate;
        var header = await proposer.ProposeAsync(
            null,
            query.DepartmentId,
            query.BranchId,
            query.CustomerId,
            query.Kind,
            valueDate,
            null,
            cancellationToken).ConfigureAwait(false);
        if (header.IsFailed)
        {
            return Result.Fail(header.Errors);
        }

        var composed = await composer.ComposeAsync(header.Value, [], [], InvoiceBaseline.None, new InvoiceComposeOptions(), cancellationToken)
            .ConfigureAwait(false);
        if (composed.IsFailed)
        {
            return Result.Fail(composed.Errors);
        }

        var dto = await factory.FromProposalAsync(composed.Value, [], [], [], null, cancellationToken).ConfigureAwait(false);
        var suggested = await InvoiceProposalSupport.SuggestedLinesAsync(
            header.Value,
            organisation,
            items,
            composer,
            settings,
            clock.Today,
            cancellationToken).ConfigureAwait(false);
        return Result.Ok(dto with { SuggestedLines = suggested });
    }
}

public sealed class GetCreditNoteProposalHandler(
    IInvoiceRepository repository,
    InvoiceComposer composer,
    InvoiceDtoFactory factory,
    InvoiceSettings settings,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : IQueryHandler<GetCreditNoteProposal, InvoiceDto>
{
    public async Task<Result<InvoiceDto>> Handle(GetCreditNoteProposal query, CancellationToken cancellationToken)
    {
        var permission = InvoiceSupport.EnsurePermission(currentUser, InvoicePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var source = await repository.GetWithLinesAsync(InvoiceDocumentId.From(query.SourceInvoiceId), cancellationToken).ConfigureAwait(false);
        if (source is null)
        {
            return Result.Fail(InvoiceSupport.InvoiceNotFound(query.SourceInvoiceId));
        }

        if (!InvoiceProposalSupport.CanBeCredited(source))
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.CreditNoteSource, InvoiceMessages.CreditNoteSource));
        }

        var (header, lines) = InvoiceProposalSupport.CreditNoteOf(source, settings, clock.Today);
        var composed = await composer.ComposeAsync(header, lines, [], InvoiceBaseline.None, new InvoiceComposeOptions(), cancellationToken)
            .ConfigureAwait(false);
        if (composed.IsFailed)
        {
            return Result.Fail(composed.Errors);
        }

        return Result.Ok(await factory.FromProposalAsync(composed.Value, [], [], [], source.Number, cancellationToken).ConfigureAwait(false));
    }
}

public sealed class ListBillableTasksForInvoiceHandler(IInvoiceOrderGateway orders, ICurrentUser currentUser)
    : IQueryHandler<ListBillableTasksForInvoice, IReadOnlyList<InvoiceTaskDto>>
{
    public async Task<Result<IReadOnlyList<InvoiceTaskDto>>> Handle(ListBillableTasksForInvoice query, CancellationToken cancellationToken)
    {
        var permission = InvoiceSupport.EnsurePermission(currentUser, InvoicePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var tasks = await orders.ListBillableTasksAsync(
            query.DossierId,
            InvoiceSupport.NonEmpty(query.OrderId),
            InvoiceSupport.NonEmpty(query.InvoiceId),
            cancellationToken).ConfigureAwait(false);
        return tasks.IsFailed ? Result.Fail(tasks.Errors) : Result.Ok(InvoiceMapping.ToTaskDtos(tasks.Value));
    }
}

public sealed class GetBillableLinesHandler(
    IInvoiceOrderGateway orders,
    IInvoiceFeedbackSource feedback,
    IInvoiceRentSource rent,
    IInvoiceCustomerDirectory customers,
    IInvoiceItemCatalog items,
    InvoiceComposer composer,
    InvoiceSettings settings,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<GetBillableLinesHandler>? logger = null) : IQueryHandler<GetBillableLines, BillableLinesDto>
{
    public async Task<Result<BillableLinesDto>> Handle(GetBillableLines query, CancellationToken cancellationToken)
    {
        var permission = InvoiceSupport.EnsurePermission(currentUser, InvoicePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var request = query.Request;
        var taskDates = (request.Tasks ?? [])
            .Where(task => task.TaskId != Guid.Empty)
            .GroupBy(task => task.TaskId)
            .ToDictionary(group => group.Key, group => group.First().DateFrom);
        if (taskDates.Count == 0)
        {
            return Result.Ok(new BillableLinesDto([], null, [], []));
        }

        var invoiceId = InvoiceSupport.NonEmpty(request.InvoiceId);
        var positions = new List<BillablePosition>();
        foreach (var chunk in InvoiceSupport.Chunks(taskDates.Keys))
        {
            var found = await orders.GetBillablePositionsAsync(chunk, invoiceId, cancellationToken).ConfigureAwait(false);
            if (found.IsFailed)
            {
                return Result.Fail(found.Errors);
            }

            positions.AddRange(found.Value);
        }

        var today = clock.Today;
        var orderHeaders = await InvoiceProposalSupport.ReadOrdersAsync(orders, [.. positions.Select(position => position.OrderId)], cancellationToken)
            .ConfigureAwait(false);

        // Die Etappen gehören zum Dossier der Rechnung: Gehört ein Auftrag einem anderen Dossier oder
        // ist er nicht lesbar, wird nichts vorgeschlagen (Liste «Auftrag» nur aus diesem Dossier, R-10).
        if (positions.Exists(position => orderHeaders.GetValueOrDefault(position.OrderId)?.DossierId != request.DossierId))
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceProposalSupport.TasksOtherDossierRule, InvoiceProposalSupport.TasksOtherDossierMessage));
        }

        // Auftrag «Welle 7»: Dienstleistungen aus den rückgemeldeten Stunden je Funktion; die schon an
        // diese Rechnung gebundenen Ist-Zeilen erscheinen beim erneuten Laden wieder (Befund B1).
        var feedbackLines = new List<FeedbackLine>();
        foreach (var chunk in InvoiceSupport.Chunks(taskDates.Keys))
        {
            feedbackLines.AddRange(await feedback.GetServiceLinesAsync(chunk, invoiceId, cancellationToken).ConfigureAwait(false));
        }

        var periodEnd = request.PeriodEndDate ?? today;
        var rentLines = rent.IsAvailable
            ? await rent.ListOpenPeriodsAsync(request.DossierId, [.. orderHeaders.Keys], periodEnd, cancellationToken)
                .ConfigureAwait(false)
            : [];

        // Reg. C-093: Bringt der Vorschlag Mietperioden, darf das Periodenende höchstens 12 Monate voraus liegen,
        // sonst nur mit Bestätigung dieses Aufrufs. Das Lesen beim Mietkonto hat keine Nebenwirkung (R-38).
        if (rentLines.Any(line => line.TaskId is { } rentTaskId && taskDates.ContainsKey(rentTaskId)))
        {
            var advance = AdvanceBilling.Check(periodEnd, today, query.ConfirmAdvanceBilling);
            if (advance.IsFailed)
            {
                return Result.Fail(advance.Errors);
            }

            // Nachprüfung VF, offen 6: Die Bestätigung der Einzelrechnung steht im Protokoll (wer, wann, bis wann).
            if (query.ConfirmAdvanceBilling && AdvanceBilling.IsBeyondLimit(periodEnd, today))
            {
                logger?.LogInformation(
                    "Rechnung {InvoiceId}: Vorausfakturierung über {Months} Monate bestätigt von Benutzer {UserId}: Dossier {DossierId}, Periodenende {PeriodEnd}.",
                    invoiceId,
                    AdvanceBilling.MaxMonthsAhead,
                    currentUser.Id?.Value,
                    request.DossierId,
                    AdvanceBilling.Date(periodEnd));
            }
        }

        // «Rabattberechtigt» und «Pauschalpreis» einer Rückmeldezeile ohne Auftragsposition kommen aus
        // dem Artikel (Original :415-416); die Bezeichnung liest das Zusammenstellen in der Sprache der Rechnung.
        // Die Mietzeilen brauchen die Mindestmenge ihres Artikels (R-82, Original :587), auch ohne Rückmeldung.
        var feedbackItems = new Dictionary<Guid, InvoiceItem>();
        foreach (var chunk in InvoiceSupport.Chunks(feedbackLines.Select(line => line.ItemId).Concat(rentLines.Select(line => line.ItemId))))
        {
            foreach (var item in await items.GetManyAsync(chunk, InvoiceLanguages.Default, cancellationToken).ConfigureAwait(false))
            {
                feedbackItems[item.Id] = item;
            }
        }

        var context = new InvoiceLineProposalContext(
            taskDates,
            orderHeaders,
            InvoiceSupport.NonEmpty(request.CurrencyId),
            InvoiceSupport.NonEmpty(request.VatCodeId),
            settings.BillingOptions,
            invoiceId,
            feedbackItems);
        var proposed = InvoiceLineProposal.Build(positions, feedbackLines, [.. rentLines.Where(line => line.TaskId is { } id && taskDates.ContainsKey(id))], context);

        // R-23: Preis der Auftragsposition, wenn ≠ 0; sonst Preisliste des Auftrags, des Kunden, Standardpreisliste.
        var warnings = new List<string>();
        var customer = InvoiceSupport.NonEmpty(request.CustomerId) is { } customerId
            ? await customers.GetAsync(customerId, cancellationToken).ConfigureAwait(false)
            : null;
        // Reg. C-091: Eine Zeile mit «Festpreis je Periode» trägt ihren Preis schon (RentFixedPrice); auch 0 ist gewollt.
        var fixedPriceLineIds = RentFixedPrice.LineIds(rentLines);
        var priced = new List<InvoiceLineInput>(proposed.Count);
        var prices = new Dictionary<(Guid ItemId, Guid? PriceListId), decimal?>();
        foreach (var line in proposed)
        {
            if (line.UnitPrice != 0m
                || line.ItemId == Guid.Empty
                || RentFixedPrice.IsFixed(line.Periods?.Select(period => period.RentAccountLineId), fixedPriceLineIds))
            {
                priced.Add(line);
                continue;
            }

            var order = line.OrderId is { } orderId ? orderHeaders.GetValueOrDefault(orderId) : null;
            var priceListId = InvoiceSupport.NonEmpty(order?.PriceListId) ?? InvoiceSupport.NonEmpty(customer?.PriceListId);
            if (!prices.TryGetValue((line.ItemId, priceListId), out var price))
            {
                price = await items.FindPriceAsync(
                    new InvoicePriceRequest(line.ItemId, request.ValueDate ?? today, line.Quantity, priceListId, InvoiceSupport.NonEmpty(request.DepartmentId)),
                    cancellationToken).ConfigureAwait(false);
                prices[(line.ItemId, priceListId)] = price;
            }

            priced.Add(line with { UnitPrice = price ?? 0m, UnitPriceForeign = 0m });
        }

        // Namen, Konto, Satz und Fremdwährungspreis wie beim Rechnen; der Gesamtrabatt folgt mit «Rechnen».
        var header = new InvoiceHeaderInput
        {
            DossierId = request.DossierId,
            DepartmentId = request.DepartmentId,
            CustomerId = request.CustomerId,
            CurrencyId = request.CurrencyId,
            VatCodeId = request.VatCodeId,
            ValueDate = request.ValueDate,
            PeriodEndDate = request.PeriodEndDate,
        };
        var composed = await composer.ComposeAsync(header, priced, [], new InvoiceBaseline(invoiceId, null, null, null), new InvoiceComposeOptions(), cancellationToken)
            .ConfigureAwait(false);
        if (composed.IsFailed)
        {
            return Result.Fail(composed.Errors);
        }

        warnings.AddRange(composed.Value.Warnings);
        if (composed.Value.Lines.Any(line =>
                line.UnitPrice == 0m && !RentFixedPrice.IsFixed(line.Periods.Select(period => period.RentAccountLineId), fixedPriceLineIds)))
        {
            warnings.Add("Für mindestens eine Position ist kein Preis erfasst.");
        }

        // R-07: Rabattstufen des ersten Auftrags der geladenen Positionen.
        var firstOrder = orderHeaders.Values
            .Where(order => composed.Value.Lines.Any(line => line.OrderId == order.OrderId))
            .OrderBy(order => order.Number)
            .FirstOrDefault();
        var discounts = firstOrder is null
            ? null
            : new InvoiceOrderDiscountsDto(
                firstOrder.OrderId,
                firstOrder.Number,
                firstOrder.DiscountPercent,
                firstOrder.Discount2Percent,
                firstOrder.Discount3Percent,
                firstOrder.Discount4Percent);

        return Result.Ok(new BillableLinesDto(
            InvoiceMapping.ToLineDtos(composed.Value),
            discounts,
            warnings,
            InvoiceProposalSupport.FlatRateHints(orderHeaders.Values.Where(order => composed.Value.Lines.Any(line => line.OrderId == order.OrderId)))));
    }
}

public sealed class CalculateInvoiceHandler(InvoiceComposer composer, ICurrentUser currentUser)
    : IQueryHandler<CalculateInvoice, InvoiceCalculationDto>
{
    public async Task<Result<InvoiceCalculationDto>> Handle(CalculateInvoice query, CancellationToken cancellationToken)
    {
        var permission = InvoiceSupport.EnsurePermission(currentUser, InvoicePermissions.View);
        if (permission.IsFailed)
        {
            return permission;
        }

        var input = query.Input;
        var composed = await composer.ComposeAsync(
            input.Header ?? new InvoiceHeaderInput(),
            input.Lines ?? [],
            input.Advances ?? [],
            new InvoiceBaseline(InvoiceSupport.NonEmpty(input.InvoiceId), input.PreviousDiscountPercent, null, null),
            new InvoiceComposeOptions(ApplyCustomerDefaults: input.ApplyCustomerDefaults),
            cancellationToken).ConfigureAwait(false);
        if (composed.IsFailed)
        {
            return Result.Fail(composed.Errors);
        }

        var value = composed.Value;
        return Result.Ok(new InvoiceCalculationDto(
            InvoiceMapping.ToLineDtos(value),
            InvoiceMapping.ToVatGroupDtos(value.Amounts.VatGroups, value.VatCodes),
            InvoiceMapping.ToTotalsDto(value.Amounts, value.Header.AdvanceAmount, value.Header.AdvanceAmountForeign),
            value.Header.ExchangeRate,
            value.IsForeignCurrency,
            value.CurrencyIsoCode,
            value.Header.Language,
            InvoiceSupport.NonEmpty(value.Header.VatCodeId),
            value.Customer?.IsInternal ?? false,
            value.Warnings));
    }
}

/// <summary>Gemeinsames der Vorschläge.</summary>
internal static class InvoiceProposalSupport
{
    /// <summary>Regel: Eine angekreuzte Etappe gehört nicht zum Dossier der Rechnung.</summary>
    public const string TasksOtherDossierRule = "invoice.invoice.tasks_other_dossier";

    public const string TasksOtherDossierMessage = "Die Etappen gehören nicht zum Dossier der Rechnung.";

    /// <summary>W-7: Quelle ist eine abgeschlossene Rechnung (Status 40 oder 45) mit Nummer und Rechnungsart «Rechnung».</summary>
    public static bool CanBeCredited(InvoiceDocument source) =>
        source.IsLocked && source.Kind == InvoiceKind.Invoice && source.Number is > 0;

    public static async Task<IReadOnlyDictionary<Guid, InvoicingOrderHeader>> ReadOrdersAsync(
        IInvoiceOrderGateway orders,
        IReadOnlyCollection<Guid> orderIds,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, InvoicingOrderHeader>();
        foreach (var chunk in InvoiceSupport.Chunks(orderIds))
        {
            foreach (var order in await orders.GetOrderHeadersAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                result[order.OrderId] = order;
            }
        }

        return result;
    }

    /// <summary>F-24: Der Pauschalbetrag eines Auftrags wird nicht vorgeschlagen, aber als Hinweis gezeigt (Reg. C-066).</summary>
    public static IReadOnlyList<string> FlatRateHints(IEnumerable<InvoicingOrderHeader> orders) =>
        [
            .. orders
                .Where(order => order.IsFlatRate && !order.IsDeleted)
                .OrderBy(order => order.Number)
                .Select(order =>
                    $"Auftrag {order.Number.ToString(CultureInfo.InvariantCulture)} ist pauschal: Betrag {order.FlatTotal.ToString("N2", SwissNumbers)}"),
        ];

    /// <summary>3.8: Nicht-Administratoren arbeiten nur im Bereich ihres Benutzers.</summary>
    public static async Task<Result> EnsureOwnDepartmentAsync(
        ICurrentUser currentUser,
        IInvoiceOrganisation organisation,
        Guid departmentId,
        CancellationToken cancellationToken)
    {
        if (InvoiceSupport.IsAdministrator(currentUser) || !organisation.IsAvailable)
        {
            return Result.Ok();
        }

        var user = await organisation.GetCurrentUserAsync(cancellationToken).ConfigureAwait(false);
        return user.IsAdministrator || user.DepartmentId == departmentId
            ? Result.Ok()
            : Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.OtherDepartment, InvoiceMessages.OtherDepartment));
    }

    /// <summary>
    /// R-76: Abschrift der Rechnung als Gutschrift: Zahlungskondition aus der Einstellung, Valutadatum
    /// heute, ohne Zahlteil und Akonto; Positionen mit Konto und Stichtag unverändert und positiv, als
    /// Abschrift (<see cref="InvoiceLineOrigin.Copy"/>): Der Bezug der Auftragsposition bleibt bei der
    /// ursprünglichen Rechnung (F-25). Satz, Schlüssel und Beträge der unveränderten Positionen sowie
    /// die Kopfsummen hält <see cref="InvoiceComposer"/> aus der Rechnung fest (<see cref="CreditNoteCopy"/>).
    /// </summary>
    public static (InvoiceHeaderInput Header, IReadOnlyList<InvoiceLineInput> Lines) CreditNoteOf(
        InvoiceDocument source,
        InvoiceSettings settings,
        DateOnly today)
    {
        var header = InvoiceMapping.ToHeaderInput(source) with
        {
            Kind = InvoiceKind.CreditNote,
            PaymentTermNumber = settings.CreditNotePaymentTermNumber,
            ValueDate = today,
            PaymentSlipKind = PaymentSlipKind.None,
            AdvanceAmount = 0m,
            AdvanceAmountForeign = 0m,
            IsAdvanceInForeignCurrency = false,
            SourceInvoiceId = source.Id.Value,
        };

        var fallbackDate = source.ValueDate ?? source.PeriodEndDate;
        IReadOnlyList<InvoiceLineInput> lines =
        [
            .. source.Lines.Select(line => new InvoiceLineInput
            {
                Id = null,
                Origin = InvoiceLineOrigin.Copy,
                OrderId = line.OrderId,
                OrderNumber = line.OrderNumber,
                OrderReference = line.OrderReference,
                OrderTaskId = line.OrderTaskId,
                DocumentNumber = line.DocumentNumber,
                OrderPositionId = line.OrderPositionId,
                ItemId = line.ItemId,
                ItemNumber = line.ItemNumber,
                ItemName = line.ItemName,
                UnitNumber = line.UnitNumber,
                IsOverwritable = line.IsOverwritable,
                IsDiscountAllowed = line.IsDiscountAllowed,
                IsFlatPrice = line.IsFlatPrice,
                Kind = line.Kind,
                TextBlock = line.TextBlock,
                LedgerAccountId = line.LedgerAccountId,
                LedgerAccountNumber = line.LedgerAccountNumber,
                Quantity = line.Quantity,
                Factor = line.Factor,
                UnitPrice = line.UnitPrice,
                UnitPriceForeign = line.UnitPriceForeign,
                DiscountPercent = line.DiscountPercent,
                VatCodeId = line.VatCodeId,
                ServiceDate = line.ServiceDate ?? fallbackDate,
                DateFrom = line.DateFrom,
                DateTo = line.DateTo,
                IsFinalInvoice = line.IsFinalInvoice,
                HasReturns = line.HasReturns,
                Periods = [.. line.Periods.Select(period => InvoiceMapping.ToPeriodInput(period.ToData()) with { Id = null })],
            }),
        ];
        return (header, lines);
    }

    /// <summary>
    /// R-09: die Standardartikel des Bereichs (Einstellung, Vorgabe leer) als nicht angekreuzte
    /// Positionen mit Menge 1 und dem Preis der Preisliste (F-14: im Original fest eingebaut).
    /// </summary>
    public static async Task<IReadOnlyList<InvoiceLineDto>> SuggestedLinesAsync(
        InvoiceHeaderInput header,
        IInvoiceOrganisation organisation,
        IInvoiceItemCatalog items,
        InvoiceComposer composer,
        InvoiceSettings settings,
        DateOnly today,
        CancellationToken cancellationToken)
    {
        if (settings.DefaultItemNumbersByDepartmentNumber.Count == 0 || header.DepartmentId is not { } departmentId)
        {
            return [];
        }

        var departments = await organisation.GetDepartmentsAsync(cancellationToken).ConfigureAwait(false);
        var department = departments.FirstOrDefault(entry => entry.Id == departmentId);
        var numbers = department is null ? [] : settings.DefaultItemNumbersFor(department.Number);
        if (numbers.Count == 0)
        {
            return [];
        }

        var found = await items.FindByNumbersAsync([.. numbers], InvoiceLanguages.Default, cancellationToken).ConfigureAwait(false);
        var lines = new List<InvoiceLineInput>();
        foreach (var item in numbers.Select(number => found.FirstOrDefault(entry => entry.Number == number)).Where(item => item is not null))
        {
            var price = await items.FindPriceAsync(
                new InvoicePriceRequest(item!.Id, header.ValueDate ?? today, 1m, null, departmentId),
                cancellationToken).ConfigureAwait(false);
            lines.Add(new InvoiceLineInput
            {
                Origin = InvoiceLineOrigin.Manual,
                ItemId = item.Id,
                Quantity = 1m,
                UnitPrice = price ?? 0m,
                VatCodeId = header.VatCodeId,
            });
        }

        if (lines.Count == 0)
        {
            return [];
        }

        var composed = await composer.ComposeAsync(header, lines, [], InvoiceBaseline.None, new InvoiceComposeOptions(), cancellationToken)
            .ConfigureAwait(false);
        return composed.IsSuccess ? InvoiceMapping.ToLineDtos(composed.Value) : [];
    }

    private static readonly NumberFormatInfo SwissNumbers = new() { NumberGroupSeparator = "'", NumberDecimalSeparator = "." };
}
