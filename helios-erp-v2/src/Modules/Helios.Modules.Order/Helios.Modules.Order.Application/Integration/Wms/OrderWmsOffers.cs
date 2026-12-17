using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Calculation;
using Helios.Modules.Order.Application.Common;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Application.Tasks;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.Wms;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Integration.Wms;

// Angebote des Auftrags an das WMS (WMS-Kern 6.4; Paket WA der Welle W5). Ohne Route, nur über ISender
// (Adapter WmsOrderGatewayAdapter im Host); sie verlangen deshalb nur eine Anmeldung (Vertrag M-9), sind
// wiederholbar (Vertrag S-3) und nehmen höchstens 200 Ids je Aufruf (Vertrag K-6). Die Felder der
// Datensätze entsprechen eins zu eins denen von Port IWmsOrderGateway des WMS (WarehouseOrderInput =
// WmsOrderDraft ohne RequestId und DossierId). Die Namen beginnen mit «Warehouse», damit der Adapter beide
// Namensräume ohne Mehrdeutigkeit einbinden kann.

// ---------------------------------------------------------------------------
// Datensätze
// ---------------------------------------------------------------------------

/// <summary>Kopf, Etappe 1, Adressen und Leistungspositionen eines Lagerauftrags.</summary>
/// <param name="Title">Titel des Auftrags.</param>
/// <param name="OrderDate">Bestelldatum.</param>
/// <param name="CustomerReference">Referenz des Kunden.</param>
/// <param name="CustomerAddressId">Kundenadresse; leer = die Adresse des Kunden.</param>
/// <param name="CustomerContactId">Kontaktperson der Kundenadresse.</param>
/// <param name="Notes">Interne Notizen (<c>strNotes</c>); <c>null</c> = beim Ändern unverändert.</param>
/// <param name="Task">Etappe 1.</param>
/// <param name="Addresses">Lade- und Abladeadressen der Etappe 1, in dieser Reihenfolge.</param>
/// <param name="ServicePositions">Leistungspositionen der Etappe 1.</param>
/// <param name="ContactPerson">
/// Kontaktperson 1 des Kopfs (<c>Contact1</c>, alt <c>strContacPerson1</c>, <c>usp_WMS_ORDE_SaveOrder.sql:405-410, :745-749</c>);
/// <c>null</c> = unverändert. Wie die übrigen Kontaktfelder getrimmt und auf die Länge des Auftrags gekürzt: das Portal
/// erlaubt längere Werte und führt sie ungekürzt in seinen Portaldaten.
/// </param>
/// <param name="ContactPhone">Telefon 1 (<c>Phone1</c>, alt <c>strContacTel1</c>); <c>null</c> = unverändert.</param>
/// <param name="ContactMobile">Mobile (<c>Mobile</c>, alt <c>strContactMobile</c>); <c>null</c> = unverändert.</param>
/// <param name="ContactEmail">E-Mail (<c>Email</c>, alt <c>strContactEMail</c>); <c>null</c> = unverändert.</param>
/// <param name="CostCenter">Interne Kostenstelle (<c>InternalCostCenter</c>, alt <c>strContactFax</c>); <c>null</c> = unverändert.</param>
/// <param name="KeepCustomerContact">Beim Ändern bleibt <c>CustomerContactId</c> (das Portal lässt <c>intAddrDID</c> stehen).</param>
public sealed record WarehouseOrderInput(
    string Title,
    DateOnly OrderDate,
    string CustomerReference,
    Guid? CustomerAddressId,
    Guid? CustomerContactId,
    string? Notes,
    WarehouseTaskInput Task,
    IReadOnlyList<WarehouseAddressInput> Addresses,
    IReadOnlyList<WarehouseServicePositionInput> ServicePositions,
    string? ContactPerson = null,
    string? ContactPhone = null,
    string? ContactMobile = null,
    string? ContactEmail = null,
    string? CostCenter = null,
    bool KeepCustomerContact = false);

/// <summary>Angaben der Etappe 1 eines Lagerauftrags.</summary>
public sealed record WarehouseTaskInput(
    string Name,
    DateOnly DateFrom,
    DateOnly? DateTo,
    TimeOnly? CustomerTimeFrom,
    TimeOnly? CustomerTimeTo,
    string DateTimeText,
    string Volume,
    string Instructions,
    string AuxiliaryMaterial,
    string Packing,
    bool ShowInScheduling);

/// <summary>Eine Lade- oder Abladeadresse; Felder wie <see cref="OrderTaskAddressData"/>.</summary>
public sealed record WarehouseAddressInput(
    int Kind,
    string Company,
    string Name,
    string FirstName,
    string Street,
    string AddressLine2,
    string Zip,
    string City,
    Guid? CountryId,
    string Phone1,
    string Phone2,
    string Mobile,
    string Floor,
    string Distance,
    string Elevator,
    string Remarks);

/// <summary>Eine Leistungsposition.</summary>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="Quantity">Menge.</param>
/// <param name="Duration">Stunden bzw. Periode; leer = Vorgabe wie <c>AddOrderPositions</c> (R-09).</param>
/// <param name="OrderTypeNumber">Auftragsart der Zeile.</param>
/// <param name="Room">Raum.</param>
public sealed record WarehouseServicePositionInput(Guid ItemId, decimal Quantity, decimal? Duration, int OrderTypeNumber, string Room);

/// <summary>Der angelegte (oder schon bestehende) Lagerauftrag.</summary>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="TaskId">Seine Etappe 1.</param>
/// <param name="OrderNumber">Nummer des Auftrags.</param>
/// <param name="TaskNumber">Nummer der Etappe.</param>
/// <param name="WasCreated"><c>false</c>, wenn die Anfrage schon früher ausgeführt war.</param>
public sealed record WarehouseOrderCreatedDto(Guid OrderId, Guid TaskId, int OrderNumber, int TaskNumber, bool WasCreated);

/// <summary>Etappe mit Angaben des Auftrags, wie das WMS sie liest.</summary>
public sealed record WarehouseTaskInfoDto(
    Guid TaskId,
    Guid OrderId,
    int OrderNumber,
    int TaskNumber,
    string TaskName,
    DateOnly DateFrom,
    bool ShowInScheduling,
    int Status,
    string OrderTitle,
    string Volume,
    string Instructions,
    Guid? CustomerId,
    Guid? DossierId,
    long? DossierNumber,
    string FirstDeliveryAddressName,
    bool IsDeleted);

/// <summary>Kopf eines Auftrags, wie das WMS ihn liest.</summary>
public sealed record WarehouseOrderHeadDto(
    Guid OrderId,
    int Number,
    Guid? DossierId,
    long? DossierNumber,
    Guid DepartmentId,
    Guid? BranchId,
    Guid? CustomerId,
    Guid? CustomerAddressId,
    string Title,
    string CustomerReference,
    DateOnly OrderDate,
    Guid? ResponsibleUserId,
    Guid? AccountManagerUserId,
    bool IsDeleted);

/// <summary>Position der Etappe für den Lieferschein WMS (WR-60).</summary>
public sealed record WarehouseDeliveryPositionDto(
    Guid PositionId,
    Guid TaskId,
    Guid ItemId,
    string ItemNumber,
    string ItemName,
    decimal Quantity,
    decimal DeliveredQuantity,
    int OrderTypeNumber,
    string Room,
    int GroupTypeNumber,
    bool IsWarehouseRent,
    bool IsDeleted);

// ---------------------------------------------------------------------------
// Regeln
// ---------------------------------------------------------------------------

/// <summary>Regelnamen, Grenzen und Portnamen der Angebote an das WMS.</summary>
public static class OrderWmsRules
{
    /// <summary>Kurzname des Artikelkatalogs in <c>IntegrationErrors.Unavailable</c>.</summary>
    public const string ItemCatalogPort = "item_catalog";

    /// <summary>Höchstzahl Adressen der Etappe 1.</summary>
    public const int MaxAddresses = 50;

    /// <summary>Höchstzahl Leistungspositionen der Etappe 1.</summary>
    public const int MaxServicePositions = 200;

    /// <summary>Höchstzahl Etappen aus <see cref="ListWarehouseTaskIds"/>.</summary>
    public const int MaxTaskIds = 2_000;

    /// <summary>Art der Adresse «Abladeadresse» (Lieferadresse).</summary>
    public const int DeliveryAddressKind = OrderTaskAddressKinds.Unloading;

    /// <summary>Gruppenart «Verkauf».</summary>
    public const int SalesGroupType = 1;

    /// <summary>Gruppenart «Miete».</summary>
    public const int RentGroupType = 3;

    /// <summary>Der Auftrag einer wiederholten Anfrage wurde inzwischen gelöscht.</summary>
    public const string RequestOrderDeleted = "order.wms.request_order_deleted";

    /// <summary>Der Auftrag hat keine Etappe mehr.</summary>
    public const string TaskMissing = "order.wms.task_missing";

    /// <summary>Ein Datum der Etappe liegt nach dem Abschlussdatum des Dossiers.</summary>
    public const string DateAfterClosing = "order.wms.date_after_closing";

    /// <summary>Meldung der Regel <see cref="ListWarehouseTaskIds"/> für den Zeitraum.</summary>
    public const string PeriodMessage = "«Von» darf nicht nach «Bis» liegen.";

    /// <summary>
    /// WR-57: Eine Position, die <see cref="UpdateWarehouseOrder"/> einer Zeile der Anfrage zuordnen und
    /// ändern darf – nicht gelöscht, ohne Rechnung, Status unter 30, ohne gelieferte Menge (Auslagerung
    /// aus dem Lager) und keine Lagermiete.
    /// </summary>
    /// <param name="position">Die Position.</param>
    public static bool IsReplaceable(OrderPosition position)
    {
        ArgumentNullException.ThrowIfNull(position);
        return !position.IsDeleted
            && !OrderRecalculation.IsInvoiced(position)
            && position.Status < OrderStatusRules.Reported
            && position.DeliveredQuantity == 0m
            && !position.IsWarehouseRent;
    }

    /// <summary>WR-59 und WR-60: Gruppenart 1 (Verkauf) oder 3 (Miete).</summary>
    /// <param name="groupTypeNumber">Gruppenart der Momentaufnahme.</param>
    public static bool IsGoodsGroup(int groupTypeNumber) => groupTypeNumber is SalesGroupType or RentGroupType;

    /// <summary>Die Etappe 1 eines Lagerauftrags: die nicht gelöschte Etappe mit der kleinsten Nummer.</summary>
    /// <param name="tasks">Die Etappen des Auftrags.</param>
    public static OrderTask? FirstTask(IEnumerable<OrderTask> tasks) =>
        tasks.Where(task => !task.IsDeleted).OrderBy(task => task.Number).ThenBy(task => task.Id.Value).FirstOrDefault();

    /// <summary>Vertrag 2.9: «Datum von» bzw. «Datum bis» liegt nach dem Abschlussdatum des Dossiers.</summary>
    /// <param name="closingDate">Abschlussdatum des Dossiers.</param>
    /// <param name="task">Die Etappe.</param>
    public static bool IsAfterClosing(DateOnly? closingDate, WarehouseTaskInput task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (closingDate is not { } closing)
        {
            return false;
        }

        var latest = task.DateTo is { } to && to > task.DateFrom ? to : task.DateFrom;
        return latest > closing;
    }
}

/// <summary>Prüft Kopf, Etappe, Adressen und Positionen eines Lagerauftrags.</summary>
public sealed class WarehouseOrderInputValidator : AbstractValidator<WarehouseOrderInput>
{
    public WarehouseOrderInputValidator()
    {
        RuleFor(input => input.OrderDate).NotEqual(default(DateOnly));
        RuleFor(input => input.CustomerAddressId).Must(id => id != Guid.Empty).WithMessage("Die Kundenadresse ist ungültig.");
        RuleFor(input => input.CustomerContactId).Must(id => id != Guid.Empty).WithMessage("Die Kontaktperson ist ungültig.");
        RuleFor(input => input.Task).NotNull();
        RuleFor(input => input.Task.DateFrom).NotEqual(default(DateOnly)).When(input => input.Task is not null);
        RuleFor(input => input.Task)
            .Must(task => task.DateTo is not { } to || to >= task.DateFrom)
            .When(input => input.Task is not null)
            .WithMessage("«Datum bis» darf nicht vor «Datum von» liegen.");
        RuleFor(input => input.Addresses)
            .NotNull()
            .Must(list => list is null || list.Count <= OrderWmsRules.MaxAddresses)
            .WithMessage($"Höchstens {OrderWmsRules.MaxAddresses} Adressen je Etappe.");
        RuleForEach(input => input.Addresses).NotNull().ChildRules(address =>
        {
            address.RuleFor(row => row.Kind).GreaterThanOrEqualTo(0);
            address.RuleFor(row => row.CountryId).Must(id => id != Guid.Empty).WithMessage("Das Land ist ungültig.");
        });
        RuleFor(input => input.ServicePositions)
            .NotNull()
            .Must(list => list is null || list.Count <= OrderWmsRules.MaxServicePositions)
            .WithMessage($"Höchstens {OrderWmsRules.MaxServicePositions} Leistungspositionen je Etappe.");
        RuleForEach(input => input.ServicePositions).NotNull().ChildRules(position =>
        {
            position.RuleFor(row => row.ItemId).NotEmpty();
            position.RuleFor(row => row.Quantity).Must(OrderTaskRules.IsQuantity).WithMessage(OrderTaskRules.NumberMessage);
            position.RuleFor(row => row.Duration)
                .Must(value => value is not { } duration || OrderTaskRules.IsQuantity(duration))
                .WithMessage(OrderTaskRules.NumberMessage);
            position.RuleFor(row => row.OrderTypeNumber).GreaterThanOrEqualTo(0);
        });
    }
}

// ---------------------------------------------------------------------------
// Anlegen (WR-56)
// ---------------------------------------------------------------------------

/// <summary>
/// Legt einen Lagerauftrag an (WR-56, Schritt 4): Auftrag im Dossier (Bereich, Sparte, Debitor und
/// Zuständige aus dem Dossier wie <c>CreateOrder</c>), Etappe 1, Adressen und Leistungspositionen (Preise
/// wie <c>AddOrderPositions</c>: Preisliste des Kunden, Stichtag Bestelldatum). Wiederholbar über
/// <paramref name="RequestId"/>: Eine schon ausgeführte Anfrage meldet ihren Auftrag mit
/// <c>WasCreated = false</c>.
/// </summary>
/// <remarks>
/// Anders als <c>CreateOrder</c> gelten Kopf, Etappe und Positionen der Anfrage; ohne Dossier gibt es
/// keinen Lagerauftrag (das WMS legt vorher das Monatsdossier an, WR-55). Die Verknüpfung im Dossier legt
/// das WMS danach selbst an (<c>EnsureDossierOrderLink</c>, A-WK-03).
/// </remarks>
/// <param name="RequestId">Die Anfrage des WMS.</param>
/// <param name="DossierId">Das Dossier.</param>
/// <param name="Order">Kopf, Etappe 1, Adressen, Leistungspositionen.</param>
public sealed record CreateWarehouseOrder(Guid RequestId, Guid DossierId, WarehouseOrderInput Order) : ICommand<WarehouseOrderCreatedDto>;

public sealed class CreateWarehouseOrderValidator : AbstractValidator<CreateWarehouseOrder>
{
    public CreateWarehouseOrderValidator()
    {
        RuleFor(command => command.RequestId).NotEmpty();
        RuleFor(command => command.DossierId).NotEmpty();
        RuleFor(command => command.Order).NotNull().SetValidator(new WarehouseOrderInputValidator());
    }
}

public sealed class CreateWarehouseOrderHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskAddressRepository addresses,
    IOrderWmsStore store,
    IOrderNumberAllocator numbers,
    IDossierDirectory dossiers,
    ICustomerDirectory customers,
    IDepartmentDirectory departments,
    ICurrencyRates currencyRates,
    IItemCatalog catalog,
    IOrderPriceSource prices,
    OrderRecalculator recalculator,
    ICurrentUser currentUser)
    : ICommandHandler<CreateWarehouseOrder, WarehouseOrderCreatedDto>
{
    public async Task<Result<WarehouseOrderCreatedDto>> Handle(CreateWarehouseOrder command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        // Wiederholbar: Die Anfrage ist schon ausgeführt.
        if (await store.FindRequestAsync(command.RequestId, cancellationToken) is { } done)
        {
            return await ExistingAsync(done, cancellationToken);
        }

        // (a) Prüfen und über die Ports lesen (Vertrag S-1); noch nichts ist geändert.
        if (!dossiers.IsAvailable)
        {
            return Result.Fail<WarehouseOrderCreatedDto>(IntegrationErrors.Unavailable(OrderPortNames.DossierDirectory));
        }

        var dossier = await dossiers.GetAsync(command.DossierId, cancellationToken);
        if (dossier is null || dossier.IsDeleted)
        {
            return Result.Fail<WarehouseOrderCreatedDto>(OrderSupport.DossierNotFound(command.DossierId));
        }

        if (OrderLocks.DossierLock(dossier) is { } dossierLock)
        {
            return Result.Fail<WarehouseOrderCreatedDto>(OrderSupport.Rule(OrderRules.DossierLocked, dossierLock.Message));
        }

        if (OrderSupport.NonEmpty(dossier.CustomerId) is not { } customerId)
        {
            return Result.Fail<WarehouseOrderCreatedDto>(OrderSupport.Rule(OrderRules.CustomerRequired, OrderMessages.CustomerRequired));
        }

        var input = command.Order;
        if (OrderWmsRules.IsAfterClosing(dossier.ClosingDate, input.Task))
        {
            return Result.Fail<WarehouseOrderCreatedDto>(OrderWmsSupport.AfterClosing(dossier.ClosingDate!.Value));
        }

        if (!departments.IsAvailable)
        {
            return Result.Fail<WarehouseOrderCreatedDto>(IntegrationErrors.Unavailable(OrderPortNames.DepartmentDirectory));
        }

        var department = await departments.GetAsync(dossier.DepartmentId, cancellationToken);
        if (department is null)
        {
            return Result.Fail<WarehouseOrderCreatedDto>(OrderSupport.DepartmentNotFound(dossier.DepartmentId));
        }

        CustomerReference? customer = null;
        if (customers.IsAvailable)
        {
            customer = await customers.GetAsync(customerId, cancellationToken);
            if (customer is null)
            {
                return Result.Fail<WarehouseOrderCreatedDto>(OrderSupport.CustomerNotFound(customerId));
            }

            if (customer.IsBlocked)
            {
                return Result.Fail<WarehouseOrderCreatedDto>(OrderSupport.Rule(OrderRules.CustomerBlocked, OrderLocks.CustomerLock(customer).Message));
            }
        }

        var planned = await OrderWmsSupport.PlanPositionsAsync(
            catalog,
            prices,
            input.ServicePositions,
            OrderLanguages.Default,
            input.OrderDate,
            customer?.PriceListId,
            dossier.DepartmentId,
            cancellationToken);
        if (planned.IsFailed)
        {
            return Result.Fail<WarehouseOrderCreatedDto>(planned.Errors);
        }

        var baseCurrency = await currencyRates.GetBaseCurrencyAsync(cancellationToken);
        var currencyId = customer?.CurrencyId is { } wanted && wanted != Guid.Empty && wanted != baseCurrency.CurrencyId
            ? wanted
            : (Guid?)null;
        var rate = currencyId is { } foreign ? (await currencyRates.GetRateAsync(foreign, input.OrderDate, cancellationToken)).Rate : 1m;

        // (c) Eigene Änderungen. Die Nummer wird erst gezogen, wenn alle Prüfungen bestanden sind.
        try
        {
            var number = await numbers.NextAsync(department.Number, cancellationToken);
            var origin = new OrderOrigin
            {
                DepartmentId = dossier.DepartmentId,
                BranchId = OrderSupport.NonEmpty(dossier.BranchId),
                DossierId = dossier.Id,
                ExchangeRate = rate > 0m ? rate : 1m,
            };
            var header = OrderWmsSupport.Header(new OrderHeaderData
            {
                CustomerId = customerId,
                CurrencyId = currencyId,
                PriceListId = customer?.PriceListId,
                PaymentTermNumber = customer?.PaymentTermNumber ?? 0,
                ResponsibleUserId = dossier.Responsibles.ResponsibleUserId,
                ExternalUserId = dossier.Responsibles.ConsultantUserId,
                AccountManagerUserId = dossier.Responsibles.SalesUserId,
            }, input, customer?.AddressId);
            var order = OrderEntry.Create(OrderEntryId.New(), number, origin, header);
            await orders.AddAsync(order, cancellationToken);

            var task = OrderTask.Create(OrderTaskId.New(), order.Id, 1, OrderWmsSupport.TaskData(new OrderTaskData(), input.Task));
            await tasks.AddAsync(task, cancellationToken);

            await OrderWmsSupport.AddAddressesAsync(addresses, task.Id, input.Addresses, cancellationToken);

            var created = new List<OrderPosition>();
            var sequence = 0;
            foreach (var line in planned.Value)
            {
                var position = OrderWmsSupport.NewPosition(order, task, ++sequence, line);
                await positions.AddAsync(position, cancellationToken);
                created.Add(position);
            }

            await recalculator.RecalculateAsync(order, new OrderRecalculationChanges([task], created), cancellationToken);
            await store.AddRequestAsync(
                OrderWarehouseRequest.Record(OrderWarehouseRequestId.New(), command.RequestId, order.Id, task.Id),
                cancellationToken);

            return Result.Ok(new WarehouseOrderCreatedDto(order.Id.Value, task.Id.Value, order.Number, task.Number, true));
        }
        catch (DomainException exception)
        {
            return Result.Fail<WarehouseOrderCreatedDto>(BusinessRuleError.FromException(exception));
        }
    }

    /// <summary>Die schon ausgeführte Anfrage; ein inzwischen gelöschter Auftrag ist ein Fehler.</summary>
    private async Task<Result<WarehouseOrderCreatedDto>> ExistingAsync(OrderWarehouseRequest done, CancellationToken cancellationToken)
    {
        var order = await orders.FindIncludingDeletedAsync(done.OrderId, cancellationToken);
        if (order is null || order.IsDeleted)
        {
            return Result.Fail<WarehouseOrderCreatedDto>(OrderSupport.Rule(
                OrderWmsRules.RequestOrderDeleted,
                "Der Auftrag dieser Anfrage wurde inzwischen gelöscht."));
        }

        var task = (await store.GetTasksAsync([done.TaskId.Value], cancellationToken)).FirstOrDefault();
        return Result.Ok(new WarehouseOrderCreatedDto(order.Id.Value, done.TaskId.Value, order.Number, task?.TaskNumber ?? 1, false));
    }
}

// ---------------------------------------------------------------------------
// Ändern (WR-57)
// ---------------------------------------------------------------------------

/// <summary>
/// Ersetzt Kopf (Titel, Bestelldatum, Referenz, Kundenadresse, Kontakt, Notizen), Etappe 1, ihre
/// Adressen und ihre Leistungspositionen (WR-57). Die Etappe muss bearbeitbar sein (Status 15 bis 24,
/// R-36), Dossier und Kunde dürfen nicht sperren (R-33, R-34).
/// </summary>
/// <remarks>
/// Leistungspositionen: Je Zeile der Anfrage wird eine offene Position desselben Artikels übernommen
/// (Menge, Faktor, Auftragsart, Raum; Preis bleibt), sonst entsteht eine neue mit Preis. Offen heisst:
/// nicht gelöscht, ohne Rechnung, Status unter 30, ohne gelieferte Menge und keine Lagermiete
/// (<see cref="OrderWmsRules.IsReplaceable"/>). Positionen ohne Zeile der Anfrage bleiben stehen und werden
/// nie gelöscht – auch die von Hand im Auftrag erfassten, die mit Lieferung aus dem Lager und die
/// Lagermiete; wie das Original seit 18.03.2023 (<c>ESQL/usp_WMS_ORDE_SaveOrder.sql:767-769</c>). Eine
/// leere Liste (Portal) ändert keine Position. Die Adressen der Etappe werden ersetzt.
/// </remarks>
/// <param name="OrderId">Der Auftrag.</param>
/// <param name="Order">Die neuen Angaben.</param>
public sealed record UpdateWarehouseOrder(Guid OrderId, WarehouseOrderInput Order) : ICommand;

public sealed class UpdateWarehouseOrderValidator : AbstractValidator<UpdateWarehouseOrder>
{
    public UpdateWarehouseOrderValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
        RuleFor(command => command.Order).NotNull().SetValidator(new WarehouseOrderInputValidator());
    }
}

public sealed class UpdateWarehouseOrderHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskAddressRepository addresses,
    IDossierDirectory dossiers,
    ICustomerDirectory customers,
    IItemCatalog catalog,
    IOrderPriceSource prices,
    OrderRecalculator recalculator,
    IReferenceOrderSync referenceSync,
    ICurrentUser currentUser)
    : ICommandHandler<UpdateWarehouseOrder>
{
    public async Task<Result> Handle(UpdateWarehouseOrder command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var order = await orders.GetByIdAsync(OrderEntryId.From(command.OrderId), cancellationToken);
        if (order is null)
        {
            return Result.Fail(OrderSupport.OrderNotFound(command.OrderId));
        }

        var locks = await OrderLocks.ReadAsync(order, dossiers, customers, cancellationToken);
        if (locks.IsLocked)
        {
            return locks.ToResult();
        }

        var input = command.Order;
        if (OrderWmsRules.IsAfterClosing(locks.Dossier?.ClosingDate, input.Task))
        {
            return Result.Fail(OrderWmsSupport.AfterClosing(locks.Dossier!.ClosingDate!.Value));
        }

        var task = OrderWmsRules.FirstTask(await tasks.ListByOrderAsync(order.Id, cancellationToken));
        if (task is null)
        {
            return Result.Fail(OrderSupport.Rule(OrderWmsRules.TaskMissing, "Der Auftrag hat keine Etappe mehr."));
        }

        var editable = OrderTaskSupport.EnsureEditable(task);
        if (editable.IsFailed)
        {
            return editable;
        }

        // Leistungspositionen zuordnen: je Zeile eine offene Position desselben Artikels; nichts wird gelöscht.
        var open = (await positions.ListByTaskAsync(task.Id, cancellationToken))
            .Where(OrderWmsRules.IsReplaceable)
            .OrderBy(position => position.Sequence)
            .ThenBy(position => position.Id.Value)
            .ToList();
        var kept = new List<(OrderPosition Position, WarehouseServicePositionInput Line)>();
        var added = new List<WarehouseServicePositionInput>();
        foreach (var line in input.ServicePositions)
        {
            var match = open.FirstOrDefault(position => position.ItemId == line.ItemId && kept.All(entry => entry.Position.Id != position.Id));
            if (match is null)
            {
                added.Add(line);
            }
            else
            {
                kept.Add((match, line));
            }
        }

        var planned = await OrderWmsSupport.PlanPositionsAsync(
            catalog,
            prices,
            added,
            order.Language,
            input.OrderDate,
            await PriceListOfAsync(order, locks.Customer, cancellationToken),
            order.DepartmentId,
            cancellationToken);
        if (planned.IsFailed)
        {
            return Result.Fail(planned.Errors);
        }

        // (c) Eigene Änderungen.
        try
        {
            order.Update(OrderWmsSupport.Header(order.ToData(), input, order.CustomerAddressId));
            orders.Update(order);

            task.Update(OrderWmsSupport.TaskData(task.ToData(), input.Task));
            tasks.Update(task);

            foreach (var address in await addresses.ListByTaskAsync(task.Id, cancellationToken))
            {
                addresses.Remove(address);
            }

            await OrderWmsSupport.AddAddressesAsync(addresses, task.Id, input.Addresses, cancellationToken);

            foreach (var (position, line) in kept)
            {
                position.Update(position.ToData() with
                {
                    Quantity = line.Quantity,
                    Factor = line.Duration ?? position.Factor,
                    OrderTypeNumber = line.OrderTypeNumber,
                    Room = line.Room,
                });
                positions.Update(position);
            }

            var created = new List<OrderPosition>();
            var sequence = await positions.NextSequenceAsync(task.Id, cancellationToken);
            foreach (var line in planned.Value)
            {
                var position = OrderWmsSupport.NewPosition(order, task, sequence++, line);
                await positions.AddAsync(position, cancellationToken);
                created.Add(position);
            }

            await recalculator.RecalculateAsync(order, OrderRecalculationChanges.WithPositions(created), cancellationToken);
            await referenceSync.SyncTaskAsync(task.Id, cancellationToken);
            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
    }

    private async Task<Guid?> PriceListOfAsync(OrderEntry order, CustomerReference? known, CancellationToken cancellationToken)
    {
        if (order.PriceListId is { } own)
        {
            return own;
        }

        if (known is not null)
        {
            return known.PriceListId;
        }

        return order.CustomerId is { } customerId && customers.IsAvailable
            ? (await customers.GetAsync(customerId, cancellationToken))?.PriceListId
            : null;
    }
}

// ---------------------------------------------------------------------------
// Löschen (WR-58)
// ---------------------------------------------------------------------------

/// <summary>
/// Löscht einen Lagerauftrag (weich) samt Etappen, Positionen, Adressen, Bedarf, Zuteilungen,
/// Verkehrsträgern, Schadenfällen und Summen wie <c>DeleteOrder</c>, aber ohne Versionsmarke: nur wenn
/// alle Etappen Status unter 17 haben (R-38), keine Position eine Rechnung trägt und weder Dossier noch
/// Kunde sperren. Wiederholbar: Ein bereits gelöschter Auftrag meldet Erfolg.
/// </summary>
/// <param name="OrderId">Der Auftrag.</param>
public sealed record DeleteWarehouseOrder(Guid OrderId) : ICommand;

public sealed class DeleteWarehouseOrderValidator : AbstractValidator<DeleteWarehouseOrder>
{
    public DeleteWarehouseOrderValidator()
    {
        RuleFor(command => command.OrderId).NotEmpty();
    }
}

public sealed class DeleteWarehouseOrderHandler(
    IOrderEntryRepository orders,
    IOrderTaskRepository tasks,
    IOrderPositionRepository positions,
    IOrderTaskAddressRepository addresses,
    IOrderTaskRequirementRepository requirements,
    IOrderTaskAssignmentRepository assignments,
    IOrderCarrierRepository carriers,
    IOrderClaimRepository claims,
    IOrderTotalsRepository totals,
    IDossierDirectory dossiers,
    ICustomerDirectory customers,
    ICurrentUser currentUser)
    : ICommandHandler<DeleteWarehouseOrder>
{
    public async Task<Result> Handle(DeleteWarehouseOrder command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var id = OrderEntryId.From(command.OrderId);
        var order = await orders.GetByIdAsync(id, cancellationToken);
        if (order is null)
        {
            // Wiederholbar (Vertrag S-3): ein schon gelöschter Auftrag meldet Erfolg.
            var deleted = await orders.FindIncludingDeletedAsync(id, cancellationToken);
            return deleted is { IsDeleted: true } ? Result.Ok() : Result.Fail(OrderSupport.OrderNotFound(command.OrderId));
        }

        var locks = await OrderLocks.ReadAsync(order, dossiers, customers, cancellationToken);
        if (locks.IsLocked)
        {
            return locks.ToResult();
        }

        var orderTasks = await tasks.ListByOrderAsync(order.Id, cancellationToken);
        if (!OrderStatusRules.IsOrderDeletable(orderTasks.Select(task => task.Status)))
        {
            return Result.Fail(OrderSupport.Rule(OrderRules.NotDeletable, OrderMessages.NotDeletable));
        }

        var orderPositions = await positions.ListByOrderAsync(order.Id, cancellationToken);
        var invoiced = OrderPositionInvoiceLock.EnsureNoneInvoiced(orderPositions, $"Der Auftrag {order.Number}");
        if (invoiced.IsFailed)
        {
            return invoiced;
        }

        foreach (var position in orderPositions)
        {
            positions.Remove(position);
        }

        foreach (var task in orderTasks)
        {
            foreach (var address in await addresses.ListByTaskAsync(task.Id, cancellationToken))
            {
                addresses.Remove(address);
            }

            foreach (var requirement in await requirements.ListByTaskAsync(task.Id, cancellationToken))
            {
                requirements.Remove(requirement);
            }

            foreach (var assignment in await assignments.ListByTaskAsync(task.Id, cancellationToken))
            {
                assignments.Remove(assignment);
            }

            tasks.Remove(task);
        }

        foreach (var carrier in await carriers.ListByOrderAsync(order.Id, cancellationToken))
        {
            carriers.Remove(carrier);
        }

        foreach (var claim in await claims.ListByOrderAsync(order.Id, cancellationToken))
        {
            claims.Remove(claim);
        }

        if (await totals.GetByIdAsync(order.Id, cancellationToken) is { } orderTotals)
        {
            totals.Remove(orderTotals);
        }

        orders.Remove(order);
        return Result.Ok();
    }
}

// ---------------------------------------------------------------------------
// Lesen
// ---------------------------------------------------------------------------

/// <summary>Etappen mit Angaben des Auftrags, auch gelöschte (mit <c>IsDeleted</c>); unbekannte fehlen.</summary>
/// <param name="TaskIds">1 bis 200 Etappen.</param>
public sealed record GetWarehouseTasks(IReadOnlyList<Guid> TaskIds) : IQuery<IReadOnlyList<WarehouseTaskInfoDto>>;

public sealed class GetWarehouseTasksValidator : AbstractValidator<GetWarehouseTasks>
{
    public GetWarehouseTasksValidator()
    {
        RuleFor(query => query.TaskIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
    }
}

public sealed class GetWarehouseTasksHandler(IOrderWmsStore store, IDossierDirectory dossiers, ICurrentUser currentUser)
    : IQueryHandler<GetWarehouseTasks, IReadOnlyList<WarehouseTaskInfoDto>>
{
    public async Task<Result<IReadOnlyList<WarehouseTaskInfoDto>>> Handle(GetWarehouseTasks query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var rows = await store.GetTasksAsync(query.TaskIds.Distinct().ToList(), cancellationToken);
        var numbers = await OrderWmsSupport.DossierNumbersAsync(dossiers, rows.Select(row => row.DossierId), cancellationToken);
        IReadOnlyList<WarehouseTaskInfoDto> result = rows
            .Select(row => row with { DossierNumber = row.DossierId is { } dossierId ? numbers.GetValueOrDefault(dossierId) : null })
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>Köpfe der Aufträge, auch gelöschter (mit <c>IsDeleted</c>); unbekannte fehlen.</summary>
/// <param name="OrderIds">1 bis 200 Aufträge.</param>
public sealed record GetWarehouseOrderHeads(IReadOnlyList<Guid> OrderIds) : IQuery<IReadOnlyList<WarehouseOrderHeadDto>>;

public sealed class GetWarehouseOrderHeadsValidator : AbstractValidator<GetWarehouseOrderHeads>
{
    public GetWarehouseOrderHeadsValidator()
    {
        RuleFor(query => query.OrderIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
    }
}

public sealed class GetWarehouseOrderHeadsHandler(IOrderWmsStore store, IDossierDirectory dossiers, ICurrentUser currentUser)
    : IQueryHandler<GetWarehouseOrderHeads, IReadOnlyList<WarehouseOrderHeadDto>>
{
    public async Task<Result<IReadOnlyList<WarehouseOrderHeadDto>>> Handle(GetWarehouseOrderHeads query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var rows = await store.GetOrderHeadsAsync(query.OrderIds.Distinct().ToList(), cancellationToken);
        var numbers = await OrderWmsSupport.DossierNumbersAsync(dossiers, rows.Select(row => row.DossierId), cancellationToken);
        IReadOnlyList<WarehouseOrderHeadDto> result = rows
            .Select(row => row with { DossierNumber = row.DossierId is { } dossierId ? numbers.GetValueOrDefault(dossierId) : null })
            .ToList();
        return Result.Ok(result);
    }
}

/// <summary>
/// Nicht gelöschte Etappen der Aufträge mit «Datum von» im Zeitraum (Listen L01, L12, L13, L16 und
/// Schrittkosten WR-72), nach Auftrag und Nummer; höchstens <see cref="OrderWmsRules.MaxTaskIds"/>.
/// </summary>
/// <param name="OrderIds">1 bis 200 Aufträge.</param>
/// <param name="From">Erster Tag.</param>
/// <param name="To">Letzter Tag.</param>
/// <param name="ShownInSchedulingOnly">Nur Etappen mit «In Disposition anzeigen».</param>
public sealed record ListWarehouseTaskIds(IReadOnlyList<Guid> OrderIds, DateOnly From, DateOnly To, bool ShownInSchedulingOnly)
    : IQuery<IReadOnlyList<Guid>>;

public sealed class ListWarehouseTaskIdsValidator : AbstractValidator<ListWarehouseTaskIds>
{
    public ListWarehouseTaskIdsValidator()
    {
        RuleFor(query => query.OrderIds).Must(OrderFollowUpSupport.IsIdList).WithMessage(OrderFollowUpSupport.IdListMessage);
        RuleFor(query => query.To).GreaterThanOrEqualTo(query => query.From).WithMessage(OrderWmsRules.PeriodMessage);
    }
}

public sealed class ListWarehouseTaskIdsHandler(IOrderWmsStore store, ICurrentUser currentUser)
    : IQueryHandler<ListWarehouseTaskIds, IReadOnlyList<Guid>>
{
    public async Task<Result<IReadOnlyList<Guid>>> Handle(ListWarehouseTaskIds query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        return Result.Ok(await store.ListTaskIdsAsync(
            query.OrderIds.Distinct().ToList(),
            query.From,
            query.To,
            query.ShownInSchedulingOnly,
            OrderWmsRules.MaxTaskIds,
            cancellationToken));
    }
}

/// <summary>
/// Positionen der Etappe der Gruppenarten 1 und 3, nicht gelöscht, nach Reihenfolge, mit Kennzeichen
/// Lagermiete: für den Lieferschein WMS (WR-60, der Lagermiete weglässt) und die Rückfrage vor «Lagerauftrag
/// abschliessen» (WR-59 schliesst auch Lagermiete). Eine unbekannte Etappe ist nicht gefunden; eine
/// gelöschte hat keine.
/// </summary>
/// <param name="TaskId">Die Etappe.</param>
public sealed record ListWarehouseDeliveryPositions(Guid TaskId) : IQuery<IReadOnlyList<WarehouseDeliveryPositionDto>>;

public sealed class ListWarehouseDeliveryPositionsValidator : AbstractValidator<ListWarehouseDeliveryPositions>
{
    public ListWarehouseDeliveryPositionsValidator()
    {
        RuleFor(query => query.TaskId).NotEmpty();
    }
}

public sealed class ListWarehouseDeliveryPositionsHandler(IOrderWmsStore store, ICurrentUser currentUser)
    : IQueryHandler<ListWarehouseDeliveryPositions, IReadOnlyList<WarehouseDeliveryPositionDto>>
{
    public async Task<Result<IReadOnlyList<WarehouseDeliveryPositionDto>>> Handle(ListWarehouseDeliveryPositions query, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var task = (await store.GetTasksAsync([query.TaskId], cancellationToken)).FirstOrDefault();
        if (task is null)
        {
            return Result.Fail<IReadOnlyList<WarehouseDeliveryPositionDto>>(OrderTaskSupport.TaskNotFound(query.TaskId));
        }

        return task.IsDeleted
            ? Result.Ok<IReadOnlyList<WarehouseDeliveryPositionDto>>([])
            : Result.Ok(await store.ListDeliveryPositionsAsync(query.TaskId, cancellationToken));
    }
}

// ---------------------------------------------------------------------------
// Nachmeldungen (WR-59, WR-61)
// ---------------------------------------------------------------------------

/// <summary>
/// Hebt den Status der Etappe an (WR-61: 21 nach abgeschlossener Auslagerung); er sinkt nie.
/// Wiederholbar; eine gelöschte Etappe meldet Erfolg ohne Wirkung (der Abgleich soll nicht ewig
/// wiederholen).
/// </summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="Status">Der Mindeststatus (15 bis 99).</param>
public sealed record RaiseWarehouseTaskStatus(Guid TaskId, int Status) : ICommand;

public sealed class RaiseWarehouseTaskStatusValidator : AbstractValidator<RaiseWarehouseTaskStatus>
{
    public RaiseWarehouseTaskStatusValidator()
    {
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.Status).InclusiveBetween(OrderStatusRules.Captured, OrderStatusRules.MarkedInvoiced);
    }
}

public sealed class RaiseWarehouseTaskStatusHandler(IOrderTaskRepository tasks, IOrderWmsStore store, ICurrentUser currentUser)
    : ICommandHandler<RaiseWarehouseTaskStatus>
{
    public async Task<Result> Handle(RaiseWarehouseTaskStatus command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var task = await tasks.GetByIdAsync(OrderTaskId.From(command.TaskId), cancellationToken);
        if (task is null)
        {
            var known = (await store.GetTasksAsync([command.TaskId], cancellationToken)).FirstOrDefault();
            return known is { IsDeleted: true } ? Result.Ok() : Result.Fail(OrderTaskSupport.TaskNotFound(command.TaskId));
        }

        if (task.Status < command.Status)
        {
            task.RaiseStatus(command.Status);
            tasks.Update(task);
        }

        return Result.Ok();
    }
}

/// <summary>
/// «Lagerauftrag abschliessen» (WR-59): Positionen der Etappe der Gruppenarten 1 und 3 mit Status unter
/// 30 erhalten Status 30 (wie <c>usp_WARE_CloseOrderTask.sql:30-40</c>, auch Lagermiete: das Original
/// prüft nur die Gruppenart). Gezählt wird die Gruppenart der Momentaufnahme in der Position.
/// Wiederholbar: ein zweiter Aufruf ändert nichts und meldet 0.
/// </summary>
/// <param name="TaskId">Die Etappe.</param>
/// <returns>Anzahl geänderter Positionen.</returns>
public sealed record CloseWarehouseTaskPositions(Guid TaskId) : ICommand<int>;

public sealed class CloseWarehouseTaskPositionsValidator : AbstractValidator<CloseWarehouseTaskPositions>
{
    public CloseWarehouseTaskPositionsValidator()
    {
        RuleFor(command => command.TaskId).NotEmpty();
    }
}

public sealed class CloseWarehouseTaskPositionsHandler(IOrderTaskRepository tasks, IOrderPositionRepository positions, ICurrentUser currentUser)
    : ICommandHandler<CloseWarehouseTaskPositions, int>
{
    public async Task<Result<int>> Handle(CloseWarehouseTaskPositions command, CancellationToken cancellationToken)
    {
        var signedIn = OrderSupport.EnsureSignedIn(currentUser);
        if (signedIn.IsFailed)
        {
            return signedIn;
        }

        var task = await tasks.GetByIdAsync(OrderTaskId.From(command.TaskId), cancellationToken);
        if (task is null)
        {
            return Result.Fail<int>(OrderTaskSupport.TaskNotFound(command.TaskId));
        }

        var closed = 0;
        foreach (var position in await positions.ListByTaskAsync(task.Id, cancellationToken))
        {
            if (position.IsDeleted || !OrderWmsRules.IsGoodsGroup(position.GroupTypeNumber) || position.Status >= OrderStatusRules.Reported)
            {
                continue;
            }

            position.RaiseStatus(OrderStatusRules.Reported);
            positions.Update(position);
            closed++;
        }

        return Result.Ok(closed);
    }
}

// ---------------------------------------------------------------------------
// Gemeinsame Teile
// ---------------------------------------------------------------------------

/// <summary>Eine Leistungsposition mit Artikel und Preis, bevor sie angelegt wird.</summary>
internal sealed record PlannedWarehousePosition(WarehouseServicePositionInput Line, OrderPositionItem Item, decimal UnitPrice);

internal static class OrderWmsSupport
{
    public static BusinessRuleError AfterClosing(DateOnly closing) =>
        OrderSupport.Rule(
            OrderWmsRules.DateAfterClosing,
            $"Das Datum der Etappe liegt nach dem Abschlussdatum des Dossiers ({closing.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)}).");

    /// <summary>
    /// Der Kopf mit den Angaben der Anfrage; ohne Kundenadresse die bisherige bzw. die des Kunden. Notiz und Kontaktfelder
    /// ohne Angabe (<c>null</c>) bleiben; mit <see cref="WarehouseOrderInput.KeepCustomerContact"/> bleibt auch die Kontaktperson
    /// der Kundenadresse (<c>usp_WMS_ORDE_SaveOrder.sql:405-410, :745-749</c>).
    /// </summary>
    public static OrderHeaderData Header(OrderHeaderData current, WarehouseOrderInput input, Guid? fallbackAddressId) => current with
    {
        Title = input.Title,
        OrderDate = input.OrderDate,
        // Das Portal nimmt die Referenz mit 200 Zeichen an und führt sie so in seinen Portaldaten; der Auftrag mit 100 wie
        // tblOrder.strCustomerOrderNo1 des ERP (Abgleich N2K, wie die Kostenstelle gekürzt statt abgelehnt).
        CustomerReference = Fit(input.CustomerReference, current.CustomerReference, OrderEntry.CustomerReferenceMaxLength) ?? string.Empty,
        CustomerAddressId = OrderSupport.NonEmpty(input.CustomerAddressId) ?? fallbackAddressId,
        CustomerContactId = input.KeepCustomerContact ? current.CustomerContactId : OrderSupport.NonEmpty(input.CustomerContactId),
        InternalNotes = input.Notes ?? current.InternalNotes,
        Contact1 = Fit(input.ContactPerson, current.Contact1, OrderEntry.ContactMaxLength),
        Phone1 = Fit(input.ContactPhone, current.Phone1, OrderEntry.PhoneMaxLength),
        Mobile = Fit(input.ContactMobile, current.Mobile, OrderEntry.PhoneMaxLength),
        Email = Fit(input.ContactEmail, current.Email, OrderEntry.EmailMaxLength),
        // Die interne Kostenstelle hat im Auftrag die Länge eines Telefons (OrderEntry: «cost_center_too_long»).
        InternalCostCenter = Fit(input.CostCenter, current.InternalCostCenter, OrderEntry.PhoneMaxLength),
    };

    /// <summary>Ein Kontaktfeld: <c>null</c> = bisheriger Wert; sonst getrimmt und höchstens <paramref name="maxLength"/> Zeichen.</summary>
    internal static string? Fit(string? value, string? current, int maxLength)
    {
        if (value is null)
        {
            return current;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength].TrimEnd();
    }

    /// <summary>Die Etappe mit den Angaben der Anfrage; übrige Felder bleiben.</summary>
    public static OrderTaskData TaskData(OrderTaskData current, WarehouseTaskInput input) => current with
    {
        Name = input.Name,
        DateFrom = input.DateFrom,
        DateTo = input.DateTo,
        CustomerTimeFrom = input.CustomerTimeFrom,
        CustomerTimeTo = input.CustomerTimeTo,
        DateTimeText = input.DateTimeText,
        Volume = input.Volume,
        Instructions = input.Instructions,
        AuxiliaryMaterial = input.AuxiliaryMaterial,
        Packing = input.Packing,
        ShowInScheduling = input.ShowInScheduling,
    };

    public static async Task AddAddressesAsync(
        IOrderTaskAddressRepository addresses,
        OrderTaskId taskId,
        IReadOnlyList<WarehouseAddressInput> inputs,
        CancellationToken cancellationToken)
    {
        var sortOrder = 0;
        foreach (var input in inputs)
        {
            var data = new OrderTaskAddressData
            {
                Kind = input.Kind,
                Company = input.Company,
                Name = input.Name,
                FirstName = input.FirstName,
                Street = input.Street,
                AddressLine2 = input.AddressLine2,
                Zip = input.Zip,
                City = input.City,
                CountryId = OrderSupport.NonEmpty(input.CountryId),
                Phone1 = input.Phone1,
                Phone2 = input.Phone2,
                Mobile = input.Mobile,
                Floor = input.Floor,
                Distance = input.Distance,
                Elevator = input.Elevator,
                Remarks = input.Remarks,
            };
            await addresses.AddAsync(OrderTaskAddress.Create(OrderTaskAddressId.New(), taskId, ++sortOrder, data), cancellationToken);
        }
    }

    /// <summary>
    /// Artikel (Katalog, in der Sprache des Auftrags; nur aktive) und Preise (Preisfindung des Auftrags wie
    /// <c>AddOrderPositions</c>, R-25) der neuen Leistungspositionen; ohne Position wird nichts gelesen.
    /// </summary>
    public static async Task<Result<IReadOnlyList<PlannedWarehousePosition>>> PlanPositionsAsync(
        IItemCatalog catalog,
        IOrderPriceSource prices,
        IReadOnlyList<WarehouseServicePositionInput> lines,
        string language,
        DateOnly priceDate,
        Guid? priceListId,
        Guid departmentId,
        CancellationToken cancellationToken)
    {
        if (lines.Count == 0)
        {
            return Result.Ok<IReadOnlyList<PlannedWarehousePosition>>([]);
        }

        if (!catalog.IsAvailable)
        {
            return Result.Fail<IReadOnlyList<PlannedWarehousePosition>>(IntegrationErrors.Unavailable(OrderWmsRules.ItemCatalogPort));
        }

        var items = new Dictionary<Guid, OrderPositionItem>();
        var unitPrices = new Dictionary<Guid, decimal>();
        var planned = new List<PlannedWarehousePosition>();
        foreach (var line in lines)
        {
            if (!items.TryGetValue(line.ItemId, out var item))
            {
                var snapshot = await catalog.GetAsync(line.ItemId, language, cancellationToken);
                if (snapshot is null)
                {
                    return Result.Fail<IReadOnlyList<PlannedWarehousePosition>>(new NotFoundError("Artikel", line.ItemId));
                }

                if (!snapshot.IsActive)
                {
                    return Result.Fail<IReadOnlyList<PlannedWarehousePosition>>(
                        OrderTaskSupport.Rule(OrderTaskRules.ItemInactive, $"Der Artikel {snapshot.Number} ist nicht aktiv."));
                }

                item = snapshot.ToPositionItem();
                items[line.ItemId] = item;

                var quote = await prices.FindPriceAsync(new OrderPriceRequest(line.ItemId, priceDate, priceListId, departmentId), cancellationToken);
                if (quote.IsFailed)
                {
                    return Result.Fail<IReadOnlyList<PlannedWarehousePosition>>(quote.Errors);
                }

                unitPrices[line.ItemId] = quote.Value.HasPrice ? MoneyRounding.Round2(quote.Value.UnitPrice) : 0m;
            }

            planned.Add(new PlannedWarehousePosition(line, item, unitPrices[line.ItemId]));
        }

        return Result.Ok<IReadOnlyList<PlannedWarehousePosition>>(planned);
    }

    /// <summary>Eine neue Leistungsposition; Faktor = Dauer der Anfrage, sonst die Vorgabe von <c>AddOrderPositions</c>.</summary>
    public static OrderPosition NewPosition(OrderEntry order, OrderTask task, int sequence, PlannedWarehousePosition planned)
    {
        var kind = PriceLineKinds.FromItemGroup(planned.Item.GroupTypeNumber, planned.Item.IsWarehouseRent);
        return OrderPosition.Create(
            OrderPositionId.New(),
            order.Id,
            task.Id,
            sequence,
            planned.Item,
            new OrderPositionData
            {
                Quantity = planned.Line.Quantity,
                Factor = planned.Line.Duration ?? AddOrderPositionsHandler.DefaultFactor(kind, task),
                UnitPrice = planned.UnitPrice,
                UnitPriceForeign = OrderPricingMapping.ForeignUnitPrice(planned.UnitPrice, OrderPricingTerms.Of(order)),
                OrderTypeNumber = planned.Line.OrderTypeNumber,
                Room = planned.Line.Room,
            });
    }

    /// <summary>Dossiernummern über das Dossier in einem Aufruf; ohne angeschlossenes Dossier keine.</summary>
    public static async Task<IReadOnlyDictionary<Guid, long?>> DossierNumbersAsync(
        IDossierDirectory dossiers,
        IEnumerable<Guid?> dossierIds,
        CancellationToken cancellationToken)
    {
        var wanted = dossierIds.OfType<Guid>().Where(id => id != Guid.Empty).Distinct().ToList();
        if (wanted.Count == 0 || !dossiers.IsAvailable)
        {
            return new Dictionary<Guid, long?>();
        }

        return (await dossiers.GetManyAsync(wanted, cancellationToken)).ToDictionary(dossier => dossier.Id, dossier => dossier.Number);
    }
}
