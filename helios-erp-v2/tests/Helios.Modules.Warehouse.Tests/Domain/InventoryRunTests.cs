using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Inventory;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Tests.Domain;

/// <summary>Inventurlauf (Entwurf «Lager» 3.4, 3.6, R-L40 bis R-L45).</summary>
public sealed class InventoryRunTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 0, 0, TimeSpan.FromHours(1));
    private static readonly DateOnly Today = new(2026, 12, 2);
    private static readonly StorageLocationId Bin = StorageLocationId.New();
    private static readonly Guid Item = Guid.Parse("7b2d4f10-0000-4000-8000-000000000003");

    private static InventoryRun NewRun() =>
        InventoryRun.Create(InventoryRunId.New(), 12, " Jahresinventur ", Today, WarehouseSamples.DepartmentA, Guid.NewGuid());

    private static T Rule<T>(Action action)
        where T : Exception => action.Should().Throw<T>().Which;

    [Fact]
    public void Neue_Inventur_im_Status_1_mit_Datum_F_L20()
    {
        var run = NewRun();

        run.Status.Should().Be(InventoryStatus.Captured, "im Original Status 0 (nicht in Liste 1376)");
        run.InventoryDate.Should().Be(Today, "im Original 1.1.1900");
        run.Name.Should().Be("Jahresinventur");
        run.Number.Should().Be(12);

        var withoutName = () => InventoryRun.Create(InventoryRunId.New(), 1, " ", Today, null, null);
        withoutName.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(WarehouseRuleNames.InventoryNameRequired);
    }

    [Fact]
    public void Zaehlung_braucht_Ort_Artikel_und_Menge_ab_null_R_L41()
    {
        var run = NewRun();
        run.AddCount(Bin, Item, 0m, "", null, InventoryCountOrigin.Hand, Now).Quantity.Should().Be(0m);

        Rule<BusinessRuleViolationException>(() => run.AddCount(null, Item, 1m, "", null, InventoryCountOrigin.Hand, Now))
            .Rule.Should().Be(WarehouseRuleNames.InventoryCountInvalid);
        Rule<BusinessRuleViolationException>(() => run.AddCount(Bin, Item, -1m, "", null, InventoryCountOrigin.Scanner, Now))
            .Rule.Should().Be(WarehouseRuleNames.InventoryCountInvalid);

        var imported = run.AddCount(null, null, 3m, "", null, InventoryCountOrigin.Migration, Now, legacyId: 5, countedByName: "M. Muster", status: 2);
        imported.Status.Should().Be(2);
        imported.IsCompressible.Should().BeFalse();
    }

    [Fact]
    public void Seriennummer_zaehlt_je_Lauf_einmal()
    {
        var run = NewRun();
        run.AddCount(Bin, Item, 1m, "SN-1", null, InventoryCountOrigin.Scanner, Now);

        Rule<BusinessRuleViolationException>(() => run.AddCount(Bin, Item, 1m, "sn-1", null, InventoryCountOrigin.Scanner, Now))
            .Rule.Should().Be(WarehouseRuleNames.InventorySerialDuplicate);
        run.AddCount(Bin, Item, 1m, "", null, InventoryCountOrigin.Hand, Now);
        run.AddCount(Bin, Item, 1m, "", null, InventoryCountOrigin.Hand, Now);
        run.Counts.Should().HaveCount(3);
    }

    [Fact]
    public void Nur_erfasste_Zaehlungen_lassen_sich_loeschen()
    {
        var run = NewRun();
        var first = run.AddCount(Bin, Item, 1m, "", null, InventoryCountOrigin.Hand, Now);
        var second = run.AddCount(Bin, Item, 2m, "", null, InventoryCountOrigin.Hand, Now);

        run.RemoveCount(first.Id);
        run.Counts.Should().Equal(second);

        run.Compress();
        Rule<BusinessRuleViolationException>(() => run.RemoveCount(second.Id)).Rule.Should().Be(WarehouseRuleNames.InventoryCountNotRemovable);
        Rule<BusinessRuleViolationException>(() => run.RemoveCount(Guid.NewGuid())).Rule.Should().Be(WarehouseRuleNames.InventoryCountNotFound);
    }

    [Fact]
    public void Komprimieren_ist_wiederholbar_und_erhoeht_die_Zeile_F_L23()
    {
        var run = NewRun();
        var otherBin = StorageLocationId.New();
        run.AddCount(Bin, Item, 2m, "", null, InventoryCountOrigin.Hand, Now);
        run.AddCount(Bin, Item, 3m, "", null, InventoryCountOrigin.Hand, Now);
        run.AddCount(otherBin, Item, 1m, "", null, InventoryCountOrigin.Hand, Now);

        run.Compress().Should().HaveCount(2);
        run.Status.Should().Be(InventoryStatus.Compressed);
        run.Lines.Single(line => line.LocationId == Bin).CountedQuantity.Should().Be(5m);
        run.Counts.Should().OnlyContain(count => count.Status == 2 && count.LineId != null);

        run.AddCount(Bin, Item, 4m, "", null, InventoryCountOrigin.Hand, Now);
        run.Compress().Should().ContainSingle();
        run.Lines.Should().HaveCount(2);
        run.Lines.Single(line => line.LocationId == Bin).CountedQuantity.Should().Be(9m, "im Original ging Komprimieren nur einmal");

        Rule<BusinessRuleViolationException>(() => run.Compress()).Rule.Should().Be(WarehouseRuleNames.InventoryNothingToCompress);
    }

    [Fact]
    public void Verbuchen_in_einem_Schritt_F_L24()
    {
        var run = NewRun();
        run.AddCount(Bin, Item, 4m, "", null, InventoryCountOrigin.Hand, Now);
        var other = Guid.NewGuid();
        run.AddCount(Bin, other, 1m, "", null, InventoryCountOrigin.Hand, Now);

        Rule<BusinessRuleViolationException>(() => run.MarkBooked([])).Rule.Should().Be(WarehouseRuleNames.InventoryNotCompressed);
        run.Compress();

        run.AddCount(Bin, Item, 1m, "", null, InventoryCountOrigin.Hand, Now);
        var line = run.Lines.Single(entry => entry.ItemId == Item);
        Rule<BusinessRuleViolationException>(() => run.MarkBooked([new InventoryLineBooking(line.Id, 6m, 4m, StockMovementKind.Outbound, StockMovementId.New())]))
            .Rule.Should().Be(WarehouseRuleNames.InventoryUncompressedCounts);
        run.Compress();

        Rule<BusinessRuleViolationException>(() => run.MarkBooked([])).Rule.Should().Be(WarehouseRuleNames.InventoryNothingToBook);

        var movement = StockMovementId.New();
        run.MarkBooked([new InventoryLineBooking(line.Id, 6m, 5m, StockMovementKind.Outbound, movement)]);

        run.Status.Should().Be(InventoryStatus.Booked);
        line.Status.Should().Be(3);
        line.SystemQuantity.Should().Be(6m);
        line.CorrectedQuantity.Should().Be(5m);
        line.MoveKind.Should().Be(StockMovementKind.Outbound);
        line.MovementId.Should().Be(movement);
        run.Counts.Where(count => count.LineId == line.Id).Should().OnlyContain(count => count.Status == 3);
        run.Lines.Single(entry => entry.ItemId == other).Status.Should().Be(2, "ohne gesetzte Korrektur bleibt die Zeile komprimiert");
    }

    [Fact]
    public void Verbuchter_Lauf_ist_unveraenderlich_ausser_der_Bezeichnung_R_L45()
    {
        var run = NewRun();
        run.AddCount(Bin, Item, 4m, "", null, InventoryCountOrigin.Hand, Now);
        run.Compress();
        var line = run.Lines.Single();
        run.MarkBooked([new InventoryLineBooking(line.Id, 4m, 4m, null, null)]);

        run.Rename("Jahresinventur 2026");
        run.Name.Should().Be("Jahresinventur 2026");
        Rule<BusinessRuleViolationException>(() => run.AddCount(Bin, Item, 1m, "", null, InventoryCountOrigin.Hand, Now))
            .Rule.Should().Be(WarehouseRuleNames.InventoryClosed);
        Rule<BusinessRuleViolationException>(() => run.Compress()).Rule.Should().Be(WarehouseRuleNames.InventoryClosed);
        Rule<BusinessRuleViolationException>(() => run.MarkBooked([])).Rule.Should().Be(WarehouseRuleNames.InventoryClosed);
    }

    [Fact]
    public void Zeile_fuer_Bestand_ohne_Zaehlung_und_Uebernahme_von_Zeilen()
    {
        var run = NewRun();
        run.AddCount(Bin, Item, 4m, "", null, InventoryCountOrigin.Hand, Now);
        Rule<BusinessRuleViolationException>(() => run.AddUncountedLine(Bin, Guid.NewGuid())).Rule.Should().Be(WarehouseRuleNames.InventoryNotCompressed);
        run.Compress();

        var uncounted = run.AddUncountedLine(Bin, Guid.NewGuid());
        uncounted.CountedQuantity.Should().Be(0m);
        Rule<BusinessRuleViolationException>(() => run.AddUncountedLine(Bin, Item)).Rule.Should().Be(WarehouseRuleNames.InventoryLineExists);

        var imported = InventoryRun.Import(InventoryRunId.New(), 3, "", Today, InventoryStatus.ClosedWithoutBooking, null, null, legacyId: 3);
        var importedLine = imported.ImportLine(Bin, Item, 2m, 3, StockMovementKind.Inbound, 1m, 2m, null, legacyId: 30);
        importedLine.IsBooked.Should().BeTrue();
        imported.IsClosed.Should().BeTrue();
    }
}
