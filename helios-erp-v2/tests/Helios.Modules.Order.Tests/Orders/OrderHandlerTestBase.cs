using FluentResults;
using Helios.Modules.Order.Application.Orders;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Tests.Orders;

/// <summary>Gemeinsame Teile der Tests der Befehle und Abfragen des Kopfs (Paket 3).</summary>
public abstract class OrderHandlerTestBase
{
    internal static readonly DateOnly Today = new(2026, 11, 25);

    internal static readonly PricingOptions Pricing = new();

    internal static Guid Zurich => TestDepartmentDirectory.Zurich;

    internal InMemoryOrderEntryRepository Orders { get; } = new();

    internal InMemoryOrderTaskRepository Tasks { get; } = new();

    internal InMemoryOrderPositionRepository Positions { get; } = new();

    internal InMemoryOrderTaskAddressRepository Addresses { get; } = new();

    internal InMemoryOrderTaskRequirementRepository Requirements { get; } = new();

    internal InMemoryOrderTaskAssignmentRepository Assignments { get; } = new();

    internal InMemoryOrderCarrierRepository Carriers { get; } = new();

    internal InMemoryOrderClaimRepository Claims { get; } = new();

    internal InMemoryOrderTotalsRepository Totals { get; } = new();

    internal TestOrderNumberAllocator Numbers { get; } = new();

    internal TestDossierDirectory Dossiers { get; } = new();

    internal TestCustomerDirectory Customers { get; } = new();

    internal TestDepartmentDirectory Departments { get; } = new();

    internal TestCurrencyRates Rates { get; } = new();

    internal TestItemCatalog Items { get; } = new();

    internal TestQuotationSource Quotations { get; } = new();

    internal RecordingRecalculator Recalculator { get; } = new();

    internal OrderTestClock Clock { get; } = new();

    internal OrderAccessGuard Guard(OrderTestUser user) => new(user, Dossiers, Customers);

    internal async Task<OrderEntry> SeedOrderAsync(
        Guid? customerId = null,
        Guid? dossierId = null,
        int number = 300_001,
        Guid? quotationId = null,
        OrderEntryId? parentId = null,
        Guid? currencyId = null,
        decimal exchangeRate = 1m,
        decimal discountPercent = 0m,
        string title = "Umzug Muster")
    {
        var order = OrderEntry.Create(
            OrderEntryId.New(),
            number,
            new OrderOrigin
            {
                DepartmentId = Zurich,
                DossierId = dossierId,
                QuotationId = quotationId,
                ParentOrderId = parentId,
                ExchangeRate = exchangeRate,
            },
            new OrderHeaderData
            {
                OrderDate = Today,
                Title = title,
                CustomerId = customerId ?? Guid.Parse("0e0e0000-0000-4000-8000-000000000001"),
                CurrencyId = currencyId,
                DiscountPercent = discountPercent,
            });
        await Orders.AddAsync(order);
        return order;
    }

    internal async Task<OrderTask> SeedTaskAsync(OrderEntry order, int number = 1, int status = 15, bool isOption = false, DateOnly? dateFrom = null)
    {
        var task = OrderTask.Create(
            OrderTaskId.New(),
            order.Id,
            number,
            new OrderTaskData { Name = "Etappe " + number, DateFrom = dateFrom ?? new DateOnly(2026, 12, 1), IsOption = isOption, InsuranceNumber = 2 },
            new OrderTaskState(status));
        await Tasks.AddAsync(task);
        return task;
    }

    internal async Task<OrderPosition> SeedPositionAsync(
        OrderEntry order,
        OrderTask task,
        decimal unitPrice = 100m,
        decimal quantity = 2m,
        bool isDiscountAllowed = true,
        decimal discountPercent = 0m,
        Guid? itemId = null,
        int sequence = 1)
    {
        var position = OrderPosition.Create(
            OrderPositionId.New(),
            order.Id,
            task.Id,
            sequence,
            new OrderPositionItem(itemId ?? Guid.NewGuid(), "V-100", "Kartonschachtel", 1, 1, false, isDiscountAllowed, false, null),
            new OrderPositionData
            {
                Quantity = quantity,
                UnitPrice = unitPrice,
                UnitPriceForeign = unitPrice,
                DiscountPercent = discountPercent,
                Room = "Küche",
                OrderTypeNumber = 3,
            });
        await Positions.AddAsync(position);
        return position;
    }

    internal static string? RuleOf(IResultBase result) =>
        result.Errors
            .OfType<BusinessRuleError>()
            .Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null)
            .FirstOrDefault();
}
