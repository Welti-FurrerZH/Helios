using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Domain.Rental.Rules;

namespace Helios.Modules.Warehouse.Tests.Rental.Domain;

/// <summary>Reine Regeln des Mietkontos (Entwurf Mietkonto 4.14; Gesamtplan 3.3).</summary>
public sealed class RentRulesTests
{
    [Fact]
    public void F07_Der_laufende_Saldo_folgt_der_Reihenfolge_des_Journals()
    {
        var balances = RentRunningBalance.Compute(
        [
            (RentMoveType.Delivery, 10m),
            (RentMoveType.Return, 4m),
            (RentMoveType.Delivery, 2m),
            (RentMoveType.Return, 8m),
        ]);

        balances.Should().Equal(10m, 6m, 8m, 0m);
        RentRunningBalance.Compute([]).Should().BeEmpty();
    }

    [Fact]
    public void R03_Ruecknahmen_verteilen_sich_nach_Eingang_auf_die_aeltesten_Positionen()
    {
        var oldest = RentAccountLineId.New();
        var middle = RentAccountLineId.New();
        var newest = RentAccountLineId.New();
        var empty = RentAccountLineId.New();
        var day = RentSamples.Now;

        var shares = RentReturnAllocator.Allocate(
        [
            (newest, day.AddDays(2), 5m),
            (empty, day.AddDays(-1), 0m),
            (oldest, day, 3m),
            (middle, day.AddDays(1), 4m),
        ],
            6m);

        shares.Should().Equal(new RentReturnShare(oldest, 3m), new RentReturnShare(middle, 3m));
        RentReturnAllocator.Allocate([(oldest, day, 3m)], 5m).Should().Equal(new RentReturnShare(oldest, 3m));
        RentReturnAllocator.Allocate([(oldest, day, 3m)], 0m).Should().BeEmpty();
    }

    [Theory]
    [InlineData(RentLineRules.RentGroupType, false, true, true)]
    [InlineData(RentLineRules.HelperGroupType, false, true, true)]
    [InlineData(RentLineRules.RentGroupType, true, true, false)]
    [InlineData(RentLineRules.RentGroupType, false, false, false)]
    [InlineData(1, false, true, false)]
    [InlineData(0, false, true, false)]
    public void R01_BelongsToRentAccount(int groupType, bool isWarehouseRent, bool withPosition, bool expected)
    {
        RentLineRules.BelongsToRentAccount(groupType, isWarehouseRent, withPosition ? Guid.NewGuid() : null).Should().Be(expected);
    }

    [Fact]
    public void R01_Eine_leere_Auftragsposition_zaehlt_als_fehlend()
    {
        RentLineRules.BelongsToRentAccount(RentLineRules.RentGroupType, false, Guid.Empty).Should().BeFalse();
    }

    [Fact]
    public void R46_Kandidat_des_automatischen_Schliessens()
    {
        var open = RentSamples.Delivered(2m);
        var closed = RentSamples.Delivered(2m);
        closed.Close(RentCloseReason.Manual, RentSamples.Now);
        var serial = RentSamples.Delivered(2m, item: RentSamples.RentItem(hasSerialNumbers: true));
        var warehouse = RentSamples.Delivered(2m, item: RentSamples.WarehouseRentItem());
        var settled = RentSamples.Delivered(2m);
        RentSamples.Return(settled, 2m);
        var withoutPosition = RentSamples.Line(reference: RentSamples.Reference(positionId: Guid.Empty));
        withoutPosition.Deliver(RentJournalEntryId.New(), 1m, RentSamples.Day, "Lieferung", RentEntrySource.Manual, null, null, RentSamples.Now);

        RentLineRules.IsAutoCloseCandidate(open).Should().BeTrue();
        RentLineRules.IsAutoCloseCandidate(closed).Should().BeTrue("auch geschlossene Positionen wie im Original");
        RentLineRules.IsAutoCloseCandidate(serial).Should().BeFalse();
        RentLineRules.IsAutoCloseCandidate(warehouse).Should().BeFalse();
        RentLineRules.IsAutoCloseCandidate(settled).Should().BeFalse("Saldo > 0 statt ≠ 0 (F-11)");
        RentLineRules.IsAutoCloseCandidate(withoutPosition).Should().BeFalse();
    }

    [Fact]
    public void R51_R52_Kandidaten_des_Mietverlaufs()
    {
        var open = RentSamples.Delivered(2m);
        var closed = RentSamples.Delivered(2m);
        closed.Close(RentCloseReason.Manual, RentSamples.Now);
        var sold = RentSamples.Delivered(2m);
        var sale = sold.SellBalance(Guid.NewGuid(), Guid.NewGuid(), RentSamples.Day, RentSamples.Now);
        var delivery = sold.Entries[0];

        RentLineRules.IsHistoryCandidate(open).Should().BeTrue();
        RentLineRules.IsHistoryCandidate(closed).Should().BeFalse();
        RentLineRules.IsHistoryCandidate(RentSamples.Delivered(2m, item: RentSamples.WarehouseRentItem())).Should().BeFalse();
        RentLineRules.IsHistorySale(sold, sale).Should().BeTrue();
        RentLineRules.IsHistorySale(sold, delivery).Should().BeFalse();

        sold.MarkRecordedInHistory(sale.Id, RentHistoryRunId.New());
        RentLineRules.IsHistorySale(sold, sale).Should().BeFalse("schon erfasst");
    }

    [Fact]
    public void R43_R44_R63_Offene_Gueter_und_Transfer()
    {
        var open = RentSamples.Delivered(2m);
        var warehouse = RentSamples.Delivered(2m, item: RentSamples.WarehouseRentItem());
        var negative = RentAccountLine.ImportLegacy(new RentAccountLineLegacyData
        {
            LegacyId = 5,
            AccountId = RentAccountId.New(),
            Reference = RentSamples.Reference(),
            Item = RentSamples.RentItem(),
            Quantity = 1m,
            ReturnedQuantity = 3m,
            EnteredAt = RentSamples.Now,
        });

        RentLineRules.IsOpenRentItem(open).Should().BeTrue();
        RentLineRules.IsOpenRentItem(warehouse).Should().BeFalse();
        RentLineRules.HasOpenGoods(warehouse).Should().BeTrue("beide Kontoarten");
        RentLineRules.HasOpenGoods(negative).Should().BeTrue("Menge ≠ Rücknahme");
        RentLineRules.IsOpenRentItem(negative).Should().BeFalse();
        RentLineRules.IsTransferCandidate(open).Should().BeTrue();
        RentLineRules.IsTransferCandidate(warehouse).Should().BeFalse();
        RentLineRules.IsTransferCandidate(negative).Should().BeFalse();
        RentLineRules.IsPeriodCandidate(negative).Should().BeTrue();
    }

    [Theory]
    [InlineData(1, "Lieferung", RentEntryKind.Delivery)]
    [InlineData(1, "Verkauf ausstehender Saldo", RentEntryKind.Delivery)]
    [InlineData(2, "Verkauf ausstehender Saldo", RentEntryKind.Sale)]
    [InlineData(2, "  VERKAUF AUSSTEHENDER SALDO", RentEntryKind.Sale)]
    [InlineData(2, "Automatische Rücknahme, Mietkonto schliessen (Verkauf)", RentEntryKind.AutoReturn)]
    [InlineData(2, "automatische rücknahme", RentEntryKind.AutoReturn)]
    [InlineData(2, "Korrekturbuchung Inventur", RentEntryKind.Correction)]
    [InlineData(2, "Rücknahme: Lager", RentEntryKind.Return)]
    [InlineData(0, null, RentEntryKind.Return)]
    public void Uebernahme_der_Eintragsart(int moveType, string? text, RentEntryKind expected)
    {
        RentLegacyEntryKinds.FromLegacy(moveType, text).Should().Be(expected);
    }

    [Theory]
    [InlineData(0, "Verkauf ausstehender Saldo", false)]
    [InlineData(0, "Automatische Rücknahme, Mietkonto schliessen (Verkauf)", false)]
    [InlineData(0, "Rücknahme", true)]
    [InlineData(999_999_999, "Verkauf ausstehender Saldo", true)]
    [InlineData(4711, "verkauf", true)]
    [InlineData(0, "verkauf", false)]
    [InlineData(0, null, true)]
    public void Uebernahme_des_Merkers_im_Mietverlauf_erfasst(int invoicePeriodId, string? text, bool expected)
    {
        RentLegacyEntryKinds.IsRecordedInHistory(invoicePeriodId, text).Should().Be(expected);
    }

    [Fact]
    public void Uebernahme_der_Bewegungsart()
    {
        RentLegacyEntryKinds.MoveTypeFromLegacy(1).Should().Be(RentMoveType.Delivery);
        RentLegacyEntryKinds.MoveTypeFromLegacy(2).Should().Be(RentMoveType.Return);
        RentLegacyEntryKinds.MoveTypeFromLegacy(null).Should().Be(RentMoveType.Return);
        RentLegacyEntryKinds.MoveTypeFromLegacy(7).Should().Be(RentMoveType.Return);
    }

    [Fact]
    public void Namens_UUID_nach_RFC_9562_Version_5()
    {
        var dns = Guid.Parse("6ba7b810-9dad-11d1-80b4-00c04fd430c8");

        RentDeterministicIds.Create(dns, "www.example.com").Should().Be(Guid.Parse("2ed6657d-e927-568b-95e1-2665a8aea6a2"));
    }

    [Fact]
    public void R04_R19_Abgeleitete_Ids_sind_stabil_und_verschieden()
    {
        var line = RentAccountLineId.New();
        var other = RentAccountLineId.New();
        var movement = Guid.NewGuid();

        var first = RentDeterministicIds.SalePosition(line, 0);

        RentDeterministicIds.SalePosition(line, 0).Should().Be(first);
        RentDeterministicIds.SalePosition(line, 1).Should().NotBe(first, "nach «Konto öffnen» ergibt ein neuer Verkauf eine neue Position");
        RentDeterministicIds.SalePosition(other, 0).Should().NotBe(first);
        RentDeterministicIds.MovementEntry(movement, line).Should().Be(RentDeterministicIds.MovementEntry(movement, line));
        RentDeterministicIds.MovementEntry(movement, line).Should().NotBe(RentDeterministicIds.MovementEntry(movement, other));
        first.ToString("D")[14].Should().Be('5');
        var negative = () => RentDeterministicIds.SalePosition(line, -1);
        negative.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Werte_Hilfen()
    {
        RentalValues.StartOfSwissDay(new DateOnly(2026, 7, 1)).ToUniversalTime().Should().Be(new DateTimeOffset(2026, 6, 30, 22, 0, 0, TimeSpan.Zero));
        RentalValues.SwissDate(new DateTimeOffset(2026, 1, 1, 23, 30, 0, TimeSpan.Zero)).Should().Be(new DateOnly(2026, 1, 2));
        RentalValues.OptionalId(Guid.Empty).Should().BeNull();
        RentalValues.LenientQuantity(null).Should().Be(0m);
        RentalValues.LenientQuantity(1_000_000_000m).Should().Be(RentalValues.QuantityMax);
        RentalValues.LenientQuantity(-1_000_000_000m).Should().Be(-RentalValues.QuantityMax);
        RentalValues.Truncate("  abcdef ", 3).Should().Be("abc");
        RentalValues.Latest(null, new DateOnly(2026, 1, 2), new DateOnly(2025, 1, 1)).Should().Be(new DateOnly(2026, 1, 2));
        RentalValues.Latest().Should().BeNull();
    }
}
