using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Order.Application.Orders;

// Hinweis zu den Rückgabewerten: Die Versionsmarken ändern sich erst beim Speichern, das nach dem
// Handler geschieht. Befehle geben deshalb nur die Id zurück; der Aufrufer lädt danach neu.

/// <summary>
/// Legt einen Auftrag an (Entwurf 5.1, 5.2; Vertrag 2.4): leer mit Etappe 1 oder als Abschrift einer
/// Offerte. Verlangt <see cref="OrderPermissions.Edit"/>.
/// </summary>
/// <remarks>
/// <para>
/// Mit <paramref name="DossierId"/> kommen Bereich, Sparte, Debitor, Zuständige und Bestelldatum aus
/// dem Dossier (Port P-2); <paramref name="CustomerId"/>, <paramref name="DepartmentId"/> und
/// <paramref name="BranchId"/> werden dann nicht beachtet. Ist das Dossier angeschlossen, ist
/// <paramref name="DossierId"/> Pflicht; solange nicht, entsteht der Auftrag mit Kunde und Bereich
/// direkt.
/// </para>
/// <para>
/// Mit <paramref name="QuotationId"/> liest der Befehl die Übergabe der Offerte (Port P-1, Vertrag
/// 2.7): Bereich, Sparte, Zuständige, Texte, Etappen, Adressen, Positionen mit unveränderten
/// Beträgen, Verkehrsträger und Kalkulationszeilen; Debitor bleibt der Kunde des Dossiers, ohne
/// Dossier der gewählte, sonst der Kunde der Offerte. Letzter Schritt ist die Nachmeldung an die
/// Offerte (S-2). Ohne angeschlossene Offerte wird eine Offerte abgelehnt.
/// </para>
/// </remarks>
/// <param name="DossierId">Dossier des Auftrags.</param>
/// <param name="QuotationId">Offerte, von der der Auftrag eine Abschrift wird.</param>
/// <param name="CustomerId">Debitor; nur ohne Dossier.</param>
/// <param name="DepartmentId">Bereich; nur ohne Dossier und ohne Offerte.</param>
/// <param name="BranchId">Sparte; nur ohne Dossier und ohne Offerte.</param>
public sealed record CreateOrder(
    Guid? DossierId = null,
    Guid? QuotationId = null,
    Guid? CustomerId = null,
    Guid? DepartmentId = null,
    Guid? BranchId = null) : ICommand<Guid>;

public sealed class CreateOrderValidator : AbstractValidator<CreateOrder>
{
    public CreateOrderValidator()
    {
        // Ohne Dossier und ohne Offerte wählt der Benutzer Kunde und Bereich selbst.
        RuleFor(command => command.CustomerId)
            .Must(IsSet)
            .When(command => !IsSet(command.DossierId) && !IsSet(command.QuotationId))
            .WithMessage(OrderMessages.CustomerRequired);
        RuleFor(command => command.DepartmentId)
            .Must(IsSet)
            .When(command => !IsSet(command.DossierId) && !IsSet(command.QuotationId))
            .WithMessage(OrderMessages.DepartmentRequired);
    }

    private static bool IsSet(Guid? id) => id is { } value && value != Guid.Empty;
}

public sealed class CreateOrderHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskAddressRepository addresses,
    IOrderCarrierRepository carriers,
    IOrderTotalsRepository totals,
    IOrderNumberAllocator numbers,
    IDossierDirectory dossiers,
    IQuotationHandoverSource quotations,
    ICustomerDirectory customers,
    IDepartmentDirectory departments,
    ICurrencyRates currencyRates,
    PricingOptions pricingOptions,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    ILogger<CreateOrderHandler> logger)
    : ICommandHandler<CreateOrder, Guid>
{
    public async Task<Result<Guid>> Handle(CreateOrder command, CancellationToken cancellationToken)
    {
        var permission = OrderSupport.EnsurePermission(currentUser, OrderPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        // (a) Prüfen und über die Ports lesen (Vertrag 1.2, S-1); noch nichts ist geändert.
        var dossierRead = await ReadDossierAsync(OrderSupport.NonEmpty(command.DossierId), cancellationToken);
        if (dossierRead.IsFailed)
        {
            return Result.Fail<Guid>(dossierRead.Errors);
        }

        var dossier = dossierRead.Value;

        QuotationHandover? handover = null;
        if (OrderSupport.NonEmpty(command.QuotationId) is { } quotationId)
        {
            var read = await quotations.GetAsync(quotationId, cancellationToken);
            if (read.IsFailed)
            {
                return Result.Fail<Guid>(read.Errors);
            }

            handover = read.Value;
        }

        var origin = Origin(command, dossier, handover);
        if (origin.DepartmentId is not { } departmentId)
        {
            return Result.Fail<Guid>(new ValidationError(nameof(CreateOrder.DepartmentId), OrderMessages.DepartmentRequired));
        }

        if (origin.CustomerId is not { } customerId)
        {
            return Result.Fail<Guid>(OrderSupport.Rule(OrderRules.CustomerRequired, OrderMessages.CustomerRequired));
        }

        if (!departments.IsAvailable)
        {
            // Ohne Bereichsnummer gibt es keine Auftragsnummer (Entwurf 6.1).
            return Result.Fail<Guid>(IntegrationErrors.Unavailable(OrderPortNames.DepartmentDirectory));
        }

        var department = await departments.GetAsync(departmentId, cancellationToken);
        if (department is null)
        {
            return Result.Fail<Guid>(OrderSupport.DepartmentNotFound(departmentId));
        }

        var customerRead = await ReadCustomerAsync(customerId, isDirect: dossier is null && handover is null, cancellationToken);
        if (customerRead.IsFailed)
        {
            return Result.Fail<Guid>(customerRead.Errors);
        }

        var customer = customerRead.Value;

        var today = clock.Today;
        var baseCurrency = await currencyRates.GetBaseCurrencyAsync(cancellationToken);

        OrderHeaderData data;
        OrderOrigin orderOrigin;
        if (handover is not null)
        {
            data = OrderHandoverWriter.Header(handover, customerId, today);
            if (data.CurrencyId == baseCurrency.CurrencyId)
            {
                // Die Hauswährung ist keine Fremdwährung (RK-11).
                data = data with { CurrencyId = null };
            }

            orderOrigin = new OrderOrigin
            {
                DepartmentId = departmentId,
                BranchId = origin.BranchId,
                DossierId = dossier?.Id,
                QuotationId = OrderSupport.NonEmpty(command.QuotationId),
                QuotationVersion = Math.Max(1, handover.Version),
                Language = handover.Language,
                ExchangeRate = data.CurrencyId is null || handover.ExchangeRate <= 0m ? 1m : handover.ExchangeRate,
            };
        }
        else
        {
            var currencyId = customer?.CurrencyId is { } wanted && wanted != Guid.Empty && wanted != baseCurrency.CurrencyId
                ? wanted
                : (Guid?)null;
            var rate = currencyId is { } foreign ? (await currencyRates.GetRateAsync(foreign, today, cancellationToken)).Rate : 1m;
            var responsibles = dossier?.Responsibles ?? new BusinessResponsibles(currentUser.Id?.Value, null, null);
            data = new OrderHeaderData
            {
                OrderDate = today,
                CustomerId = customerId,
                CustomerAddressId = customer?.AddressId,
                CurrencyId = currencyId,
                PriceListId = customer?.PriceListId,
                PaymentTermNumber = customer?.PaymentTermNumber ?? 0,
                ResponsibleUserId = responsibles.ResponsibleUserId,
                ExternalUserId = responsibles.ConsultantUserId,
                AccountManagerUserId = responsibles.SalesUserId,
            };
            orderOrigin = new OrderOrigin
            {
                DepartmentId = departmentId,
                BranchId = origin.BranchId,
                DossierId = dossier?.Id,
                ExchangeRate = rate > 0m ? rate : 1m,
            };
        }

        // (c) Eigene Änderungen. Die Nummer wird erst gezogen, wenn alle Prüfungen bestanden sind;
        // scheitert das Speichern danach, bleibt eine Lücke (Entwurf 3.10).
        OrderEntry order;
        try
        {
            var number = await numbers.NextAsync(department.Number, cancellationToken);
            order = OrderEntry.Create(OrderEntryId.New(), number, orderOrigin, data);
            await orders.AddAsync(order, cancellationToken);

            var orderTotals = OrderTotals.Create(order.Id);
            await totals.AddAsync(orderTotals, cancellationToken);

            if (handover is not null)
            {
                var writer = new OrderHandoverWriter(tasks, positions, addresses, carriers);
                var written = await writer.WriteAsync(order, handover, cancellationToken);
                OrderPricingSupport.Summarize(order, written.Positions, written.OptionTasks, OrderPricingSupport.HomeCurrencyIsChf(baseCurrency), pricingOptions, orderTotals, clock.UtcNow);
            }
            else
            {
                // Etappe 1 mit dem Bestelldatum des Dossiers, sonst heute (P/usp_ORDE_NewOrder.sql:453-538; R-32).
                var first = OrderTask.Create(
                    OrderTaskId.New(),
                    order.Id,
                    1,
                    new OrderTaskData { DateFrom = dossier?.OrderDate ?? today, ShowInScheduling = true });
                await tasks.AddAsync(first, cancellationToken);
            }
        }
        catch (DomainException exception)
        {
            return Result.Fail<Guid>(BusinessRuleError.FromException(exception));
        }

        // Nachmeldung an die Offerte als letzter Schritt (S-2): Scheitert sie, gilt der Auftrag
        // trotzdem; der Abgleich ReconcileQuotationLinks holt sie nach.
        if (handover is not null && command.QuotationId is { } markedQuotation)
        {
            var marked = await quotations.MarkOrderedAsync(markedQuotation, order.Id.Value, cancellationToken);
            if (marked.IsFailed)
            {
                logger.LogWarning(
                    "Die Offerte konnte den neuen Auftrag {OrderId} nicht vermerken; der Abgleich holt es nach.",
                    order.Id.Value);
            }
        }

        return Result.Ok(order.Id.Value);
    }

    /// <summary>Bereich, Sparte und Debitor nach Vertrag 2.4 und 2.7.</summary>
    private static (Guid? DepartmentId, Guid? BranchId, Guid? CustomerId) Origin(
        CreateOrder command,
        DossierReference? dossier,
        QuotationHandover? handover)
    {
        // Bereich und Sparte: aus der Offerte (P/usp_ORDE_CopyQuotationToOrder.sql:383-384), sonst
        // aus dem Dossier, sonst wie gewählt.
        Guid? departmentId = handover is not null
            ? OrderSupport.NonEmpty(handover.DepartmentId)
            : dossier is not null ? dossier.DepartmentId : OrderSupport.NonEmpty(command.DepartmentId);
        var branchId = handover is not null
            ? OrderSupport.NonEmpty(handover.BranchId)
            : dossier is not null ? OrderSupport.NonEmpty(dossier.BranchId) : OrderSupport.NonEmpty(command.BranchId);

        // Debitor: der Kunde des Dossiers; ohne Dossier der gewählte, sonst der Kunde der Offerte.
        var customerId = dossier is not null
            ? OrderSupport.NonEmpty(dossier.CustomerId)
            : OrderSupport.NonEmpty(command.CustomerId) ?? OrderSupport.NonEmpty(handover?.CustomerId);

        return (departmentId, branchId, customerId);
    }

    /// <summary>Das Dossier und R-33; ohne Angabe Erfolg mit <c>null</c>, wenn das Dossier nicht angeschlossen ist.</summary>
    private async Task<Result<DossierReference?>> ReadDossierAsync(Guid? dossierId, CancellationToken cancellationToken)
    {
        if (dossierId is not { } wanted)
        {
            // Ist das Dossier angeschlossen, entsteht ein Auftrag nur noch im Dossier (Vertrag 2.4).
            return dossiers.IsAvailable
                ? Result.Fail<DossierReference?>(OrderSupport.Rule(OrderRules.DossierRequired, OrderMessages.DossierRequired))
                : Result.Ok<DossierReference?>(null);
        }

        if (!dossiers.IsAvailable)
        {
            return Result.Fail<DossierReference?>(IntegrationErrors.Unavailable(OrderPortNames.DossierDirectory));
        }

        var dossier = await dossiers.GetAsync(wanted, cancellationToken);
        if (dossier is null || dossier.IsDeleted)
        {
            return Result.Fail<DossierReference?>(OrderSupport.DossierNotFound(wanted));
        }

        if (OrderLocks.DossierLock(dossier) is { } dossierLock)
        {
            return Result.Fail<DossierReference?>(OrderSupport.Rule(OrderRules.DossierLocked, dossierLock.Message));
        }

        return Result.Ok<DossierReference?>(dossier);
    }

    /// <summary>
    /// Der Debitor und R-34. Ohne angeschlossenen Kunden Erfolg mit <c>null</c> (R-34 ruht). Ein
    /// inaktiver Kunde wird nur abgelehnt, wenn der Benutzer ihn selbst gewählt hat.
    /// </summary>
    private async Task<Result<CustomerReference?>> ReadCustomerAsync(Guid customerId, bool isDirect, CancellationToken cancellationToken)
    {
        if (!customers.IsAvailable)
        {
            return Result.Ok<CustomerReference?>(null);
        }

        var customer = await customers.GetAsync(customerId, cancellationToken);
        if (customer is null)
        {
            return Result.Fail<CustomerReference?>(OrderSupport.CustomerNotFound(customerId));
        }

        if (customer.IsBlocked)
        {
            return Result.Fail<CustomerReference?>(OrderSupport.Rule(OrderRules.CustomerBlocked, OrderLocks.CustomerLock(customer).Message));
        }

        if (isDirect && !customer.IsActive)
        {
            return Result.Fail<CustomerReference?>(OrderSupport.Rule(
                OrderRules.CustomerInactive,
                string.Create(CultureInfo.InvariantCulture, $"Der Kunde {customer.Number} ist nicht aktiv; für ihn lässt sich kein Auftrag anlegen.")));
        }

        return Result.Ok<CustomerReference?>(customer);
    }
}

/// <summary>Die neu angelegten Positionen einer Umwandlung und die Etappen mit «Optionen».</summary>
internal sealed record OrderHandoverRows(IReadOnlyList<OrderPosition> Positions, IReadOnlySet<OrderTaskId> OptionTasks);

/// <summary>
/// Legt die Etappen, Adressen, Positionen und Verkehrsträger der Übergabe einer Offerte an
/// (Entwurf 5.2; Vertrag 2.7). Die Beträge der Positionen werden unverändert übernommen.
/// </summary>
internal sealed class OrderHandoverWriter(
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskAddressRepository addresses,
    IOrderCarrierRepository carriers)
{
    /// <summary>Der Kopf aus der Übergabe; Auftragsdatum ist der Tag der Umwandlung (Vertrag 2.7).</summary>
    public static OrderHeaderData Header(QuotationHandover handover, Guid customerId, DateOnly orderDate) => new()
    {
        OrderTypeNumber = handover.OrderTypeNumber,
        CustomerId = customerId,
        CustomerAddressId = handover.CustomerAddressId,
        CustomerContactId = handover.CustomerContactId,
        AccountAddressId = handover.AccountAddressId,
        AccountContactId = handover.AccountContactId,
        BookingAgentAddressId = handover.BookingAgentAddressId,
        BookingAgentContactId = handover.BookingAgentContactId,
        OriginAgentAddressId = handover.OriginAgentAddressId,
        OriginAgentContactId = handover.OriginAgentContactId,
        DestinationAgentAddressId = handover.DestinationAgentAddressId,
        DestinationAgentContactId = handover.DestinationAgentContactId,
        Title = handover.Title,
        OrderDate = orderDate,
        FirstContactDate = handover.FirstContactDate,
        SurveyDate = handover.SurveyDate,
        IsVisitRequired = handover.IsVisitRequired,
        CustomerReference = handover.CustomerReference,
        ResponsibleUserId = handover.ResponsibleUserId,
        ExternalUserId = handover.ExternalUserId,
        AccountManagerUserId = handover.AccountManagerUserId,
        ResponsiblePerson = handover.ResponsiblePerson,
        Contact1 = handover.Contact1,
        Contact2 = handover.Contact2,
        Phone1 = handover.Phone1,
        Phone2 = handover.Phone2,
        Mobile = handover.Mobile,
        InternalCostCenter = handover.InternalCostCenter,
        Email = handover.Email,
        ReachableFrom = handover.ReachableFrom,
        ReachableTo = handover.ReachableTo,
        ContactTypeNumber = handover.ContactTypeNumber,
        DeliveryTypeNumber = handover.DeliveryTypeNumber,
        PaymentTermNumber = handover.PaymentTermNumber,
        PriceListId = handover.PriceListId,
        CurrencyId = OrderSupport.NonEmpty(handover.CurrencyId),
        IsFlatRate = handover.IsFlatRate,
        FlatTotal = handover.FlatTotal,
        FlatTotalForeign = handover.FlatTotalForeign,
        DiscountPercent = handover.DiscountPercent,
        Discount2Percent = handover.Discount2Percent,
        Discount3Percent = handover.Discount3Percent,
        Discount4Percent = handover.Discount4Percent,
        IsCashInvoice = handover.IsCashInvoice,
        TextIntroduction = handover.TextIntroduction,
        TextOurServices = handover.TextOurServices,
        TextYourServices = handover.TextYourServices,
        TextSpecial = handover.TextSpecial,
        TextRemarks = handover.TextRemarks,
        TextClosing = handover.TextClosing,
        TextFreight = handover.TextFreight,
        InternalNotes = handover.InternalNotes,
        ObjectDescription = handover.ObjectDescription,
        Volume = handover.Volume,
        CleaningCompanyAddressId = handover.CleaningCompanyAddressId,
        CleaningStatusNumber = handover.CleaningStatusNumber,
    };

    public async Task<OrderHandoverRows> WriteAsync(OrderEntry order, QuotationHandover handover, CancellationToken cancellationToken)
    {
        var created = new List<OrderPosition>();
        var optionTasks = new HashSet<OrderTaskId>();
        var usedNumbers = new HashSet<int>();

        // Alle nicht gelöschten Etappen, auch Optionen (P/usp_ORDE_CopyQuotationToOrder.sql:619-741).
        foreach (var source in handover.Tasks.OrderBy(task => task.Number))
        {
            // Die Nummer der Offerte bleibt; doppelte oder fehlende erhalten die nächste freie.
            var number = source.Number > 0 && usedNumbers.Add(source.Number) ? source.Number : NextFree(usedNumbers);

            var task = OrderTask.Create(
                OrderTaskId.New(),
                order.Id,
                number,
                new OrderTaskData
                {
                    Name = source.Name,
                    Description = source.Description,
                    IsOption = source.IsOption,
                    DateFrom = source.DateFrom ?? order.OrderDate,
                    DateTo = source.DateTo,
                    CustomerTimeFrom = source.CustomerTimeFrom,
                    CustomerTimeTo = source.CustomerTimeTo,
                    DateTimeText = source.DateTimeText,
                    ShowInScheduling = true,
                });
            await tasks.AddAsync(task, cancellationToken);
            if (task.IsOption)
            {
                optionTasks.Add(task.Id);
            }

            foreach (var address in source.Addresses)
            {
                await addresses.AddAsync(
                    OrderTaskAddress.Create(OrderTaskAddressId.New(), task.Id, address.SortOrder, ToAddressData(address)),
                    cancellationToken);
            }

            var sequence = 0;
            foreach (var line in source.Positions)
            {
                var position = OrderPosition.Create(
                    OrderPositionId.New(),
                    order.Id,
                    task.Id,
                    ++sequence,
                    line.ToPositionItem(),
                    new OrderPositionData
                    {
                        Quantity = line.Quantity,
                        Factor = line.Factor,
                        UnitPrice = line.UnitPrice,
                        UnitPriceForeign = line.UnitPriceForeign,
                        DiscountPercent = line.DiscountPercent,
                    });

                // Beträge unverändert (P/usp_ORDE_CopyQuotationToOrder.sql:827-846; Vertrag 2.7).
                position.ApplyCalculation(new PriceLineResult(
                    position.Id.Value,
                    line.DiscountPercent,
                    new PriceAmounts(line.NetAmount, line.Discount1Amount, line.Discount2Amount, line.Discount3Amount, line.Discount4Amount, line.TotalAmount),
                    new PriceAmounts(
                        line.NetAmountForeign,
                        line.Discount1AmountForeign,
                        line.Discount2AmountForeign,
                        line.Discount3AmountForeign,
                        line.Discount4AmountForeign,
                        line.TotalAmountForeign)));
                await positions.AddAsync(position, cancellationToken);
                created.Add(position);
            }
        }

        foreach (var source in handover.Carriers)
        {
            var carrier = OrderCarrier.Create(OrderCarrierId.New(), order.Id, source.Carrier, source.Values);
            foreach (var line in source.CalculationLines)
            {
                carrier.AddCalculationLine(OrderCarrierCalculationLineId.New(), line);
            }

            await carriers.AddAsync(carrier, cancellationToken);
        }

        return new OrderHandoverRows(created, optionTasks);
    }

    private static int NextFree(HashSet<int> used)
    {
        var next = used.Count == 0 ? 1 : used.Max() + 1;
        used.Add(next);
        return next;
    }

    private static OrderTaskAddressData ToAddressData(QuotationHandoverAddress address) => new()
    {
        Kind = address.Kind,
        Company = address.Company,
        Name = address.Name,
        FirstName = address.FirstName,
        Street = address.Street,
        AddressLine2 = address.AddressLine2,
        Zip = address.Zip,
        City = address.City,
        CountryId = address.CountryId,
        Phone1 = address.Phone1,
        Phone2 = address.Phone2,
        Mobile = address.Mobile,
        Floor = address.Floor,
        Distance = address.Distance,
        Elevator = address.Elevator,
        Remarks = address.Remarks,

        // «Auf Materialschein drucken» kennt die Offerte nicht (Vertrag 2.7).
        PrintOnMaterialSlip = false,
    };
}
