using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Domain;

/// <summary>Erfundene Kunden, Orte und Güter für die Tests des Kundenlager-Kerns (Paket KK).</summary>
internal static class StorageSamples
{
    public static readonly Guid CustomerId = Guid.Parse("6b000000-0000-4000-8000-000000000001");

    public static readonly Guid OtherCustomerId = Guid.Parse("6b000000-0000-4000-8000-000000000002");

    public static readonly Guid OrderId = Guid.Parse("6b000000-0000-4000-8000-000000000003");

    public static readonly Guid UserId = Guid.Parse("6b000000-0000-4000-8000-000000000004");

    public static readonly StorageLocationId LocationA = StorageLocationId.From(Guid.Parse("6b000000-0000-4000-8000-0000000000a1"));

    public static readonly StorageLocationId LocationB = StorageLocationId.From(Guid.Parse("6b000000-0000-4000-8000-0000000000b1"));

    public static readonly RentAccountLineId Line = RentAccountLineId.From(Guid.Parse("6b000000-0000-4000-8000-0000000000c1"));

    public static readonly RentAccountLineId OtherLine = RentAccountLineId.From(Guid.Parse("6b000000-0000-4000-8000-0000000000c2"));

    public static readonly DateOnly Day = new(2026, 11, 30);

    /// <summary>30.11.2026 10:15 Schweizer Zeit.</summary>
    public static readonly DateTimeOffset Now = new(2026, 11, 30, 10, 15, 0, TimeSpan.FromHours(1));

    /// <summary>Neues Gut (Etikett 12) mit Menge und Beschreibung «Sofa», nicht an Lager.</summary>
    public static CustomerGood NewGood(decimal quantity = 10m, int uniqueNumber = 1001, int label = 12)
    {
        var good = CustomerGood.Create(CustomerId, uniqueNumber, label, false);
        good.Update(new CustomerGoodData("Sofa", string.Empty, string.Empty, label, quantity, 0m, null));
        return good;
    }

    /// <summary>
    /// Übernommenes Gut «Sofa» (Etikett 12) an <see cref="LocationB"/> auf der Zeile <see cref="Line"/>, ohne
    /// Ersteinlagerung; Menge und Rücknahme wie in den Altdaten, auch Saldo ≤ 0.
    /// </summary>
    public static CustomerGood LegacyStoredGood(decimal quantity, decimal returned) =>
        CustomerGood.Import(new CustomerGoodImportData
        {
            CustomerId = CustomerId,
            UniqueNumber = 2001,
            LabelNumber = 12,
            Description = "Sofa",
            Quantity = quantity,
            ReturnedQuantity = returned,
            LocationId = LocationB,
            RentAccountLineId = Line,
        });

    /// <summary>Gut an <paramref name="location"/> auf der Zeile <see cref="Line"/>.</summary>
    public static CustomerGood StoredGood(decimal quantity = 10m, StorageLocationId? location = null)
    {
        var good = NewGood(quantity);
        good.Place(location ?? LocationA, Line, Day);
        return good;
    }
}
