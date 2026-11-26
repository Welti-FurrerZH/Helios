using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Tests.Orders;

/// <summary>Eine Übergabe der Offerte, wie der Adapter von P-1 sie liefert (Vertrag 2.7).</summary>
internal static class QuotationSamples
{
    public static QuotationHandover Handover(Guid departmentId, Guid? branchId) => new()
    {
        QuotationId = Guid.NewGuid(),
        QuotationNumber = "ZH2026-1001",
        Version = 3,
        DepartmentId = departmentId,
        BranchId = branchId,
        Title = "Umzug nach Basel",
        CustomerAddressId = Guid.NewGuid(),
        ResponsibleUserId = Guid.NewGuid(),
        CurrencyId = TestCurrencyRates.Eur,
        ExchangeRate = 0.9345m,
        DiscountPercent = 5m,
        TextIntroduction = "<p>Einleitung</p>",
        Language = "fr",
        Tasks =
        [
            new QuotationHandoverTask(
                1,
                "Umzug",
                string.Empty,
                false,
                new DateOnly(2026, 12, 3),
                null,
                new TimeOnly(8, 0),
                new TimeOnly(12, 0),
                string.Empty,
                [
                    Address(1, 1, "Zürich"),
                    Address(2, 2, "Basel"),
                ],
                [
                    Position("D-100", "Umzugsmitarbeiter", 2, 2m, 3.5m, 95m, 101.66m, 10m, 665.00m, 66.53m, 598.47m, 711.62m, 71.20m, 640.42m),
                    Position("V-200", "Kartonschachtel", 1, 1m, 0m, 128m, 136.97m, 5m, 128.00m, 6.44m, 121.56m, 136.97m, 6.85m, 130.12m),
                ]),
            new QuotationHandoverTask(
                2,
                "Option Reinigung",
                string.Empty,
                true,
                null,
                null,
                null,
                null,
                string.Empty,
                [],
                [
                    Position("G-300", "Parkbewilligung", 4, 1m, 0m, 20m, 21.40m, 0m, 20.00m, 0m, 20.00m, 21.40m, 0m, 21.40m),
                ]),
        ],
        Carriers =
        [
            new QuotationHandoverCarrier
            {
                Carrier = new OrderCarrierData { SortOrder = 1, CarrierTypeNumber = 2, EtsCity = "Basel" },
                CalculationLines =
                [
                    new OrderCarrierCalculationLineData
                    {
                        Kind = 1,
                        SortOrder = 1,
                        Description = "Seefracht",
                        ExchangeRate = 1m,
                        Quantity = 1m,
                        Price = 500m,
                        Amount = 500m,
                        SalesPrice = 550m,
                        SalesAmount = 550m,
                    },
                ],
            },
        ],
    };

    private static QuotationHandoverAddress Address(int sortOrder, int kind, string city) =>
        new(sortOrder, kind, string.Empty, "Muster", "Hans", "Bahnhofstrasse 1", string.Empty, "8001", city, null,
            "044 000 00 00", string.Empty, string.Empty, "3. Stock", "20 m", "ja", string.Empty);

    private static QuotationHandoverPosition Position(
        string number,
        string name,
        int groupType,
        decimal quantity,
        decimal factor,
        decimal price,
        decimal priceForeign,
        decimal discount,
        decimal net,
        decimal discount1,
        decimal total,
        decimal netForeign,
        decimal discount1Foreign,
        decimal totalForeign) =>
        new(
            Guid.NewGuid(),
            number,
            name,
            1,
            groupType,
            false,
            true,
            false,
            null,
            quantity,
            factor,
            price,
            priceForeign,
            discount,
            net,
            discount1,
            0m,
            0m,
            0m,
            total,
            netForeign,
            discount1Foreign,
            0m,
            0m,
            0m,
            totalForeign);
}
