using FluentAssertions;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Tests.Rental.Domain;
using Helios.Shared.Domain.Exceptions;
using static Helios.Modules.Warehouse.Tests.CustomerStorage.Domain.StorageSamples;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Domain;

/// <summary>Reine Regeln des Kundenlagers (Entwurf Kundenlager 4.9): Güter, Bestand am Stichtag, Texte, Etiketten.</summary>
public sealed class CustomerStorageRulesTests
{
    private static readonly GoodState NotStored = new(10m, 0m, null, null);

    private static readonly GoodState Stored = new(10m, 4m, LocationA, Line);

    private static GoodsMovementEntry Entry(int movement, decimal quantity, int day, int minute, StorageLocationId? from, StorageLocationId? to) =>
        new(movement, quantity, Day.AddDays(day), Now.AddDays(day).AddMinutes(minute), from, to);

    [Fact]
    public void GoodState_Bestand_nur_an_Lager()
    {
        NotStored.IsStored.Should().BeFalse();
        NotStored.Balance.Should().Be(0m);
        Stored.IsStored.Should().BeTrue();
        Stored.Balance.Should().Be(6m);
    }

    [Fact]
    public void Place_liefert_den_neuen_Zustand_und_aendert_den_alten_nicht()
    {
        var storeIn = GoodsRules.Place(NotStored with { ReturnedQuantity = 3m }, LocationA, Line);
        var same = GoodsRules.Place(Stored, LocationA, OtherLine);
        var relocate = GoodsRules.Place(Stored, LocationB, OtherLine);

        storeIn.State.Should().Be(new GoodState(10m, 0m, LocationA, Line));
        storeIn.Movement.Should().Be(new GoodsMovementResult(GoodsMovement.StoreIn, 10m, null, LocationA, false));
        same.State.Should().Be(Stored);
        same.Movement.Should().Be(GoodsRules.NoMovement, "F-KL-08: kein Ortswechsel, keine Bewegung");
        relocate.State.Should().Be(Stored with { LocationId = LocationB });
        relocate.Movement.JournalQuantity.Should().Be(6m, "F-KL-09: der Bestand, nicht die ganze Menge");
        Stored.LocationId.Should().Be(LocationA);
    }

    [Fact]
    public void Remove_Rest_nach_Teilmenge_und_volle_Auslagerung_setzt_die_Ruecknahme_0()
    {
        var part = GoodsRules.Remove(Stored, 2m);
        var full = GoodsRules.Remove(part.State, 4m);

        part.State.Should().Be(new GoodState(10m, 6m, LocationA, Line));
        part.Movement.IsFullyRemoved.Should().BeFalse();
        full.State.Should().Be(new GoodState(10m, 0m, null, Line));
        full.Movement.Should().Be(new GoodsMovementResult(GoodsMovement.Remove, 4m, LocationA, null, true));
    }

    [Fact]
    public void AddQuantity_prueft_die_Obergrenze_der_Spalte()
    {
        var huge = () => GoodsRules.AddQuantity(Stored, CustomerStorageValues.QuantityMax);

        huge.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.QuantityInvalid);
        GoodsRules.AddQuantity(Stored, 1m).State.Quantity.Should().Be(11m);
    }

    [Fact]
    public void Loeschen_und_Transfer_nur_ohne_Bestand_Mengenaenderung_nur_nicht_an_Lager_F_KL_15_F_KL_21()
    {
        var storedWithoutBalance = Stored with { ReturnedQuantity = 10m };
        var storedNegative = Stored with { Quantity = 1m, ReturnedQuantity = 3m };

        GoodsRules.CanDelete(NotStored).Should().BeTrue();
        GoodsRules.CanTransfer(NotStored).Should().BeTrue();
        GoodsRules.CanChangeQuantity(NotStored).Should().BeTrue();

        GoodsRules.CanDelete(Stored).Should().BeFalse();
        GoodsRules.CanTransfer(Stored).Should().BeFalse();
        GoodsRules.CanChangeQuantity(Stored).Should().BeFalse("die Menge eines Guts an Lager ändert sich nur über Buchungen");

        // R-KL-32, R-KL-33: massgebend ist der Saldo (Original decSaldo, MG:230, MG:339), nicht der Lagerort.
        GoodsRules.CanDelete(storedWithoutBalance).Should().BeTrue();
        GoodsRules.CanTransfer(storedWithoutBalance).Should().BeTrue();
        GoodsRules.CanDelete(storedNegative).Should().BeTrue();
        GoodsRules.CanTransfer(storedNegative).Should().BeTrue();
        GoodsRules.CanChangeQuantity(storedWithoutBalance).Should().BeFalse("an Lager bleibt die Menge gesperrt");

        GoodsRules.IsWholeQuantity(3m).Should().BeTrue();
        GoodsRules.IsWholeQuantity(3.10m).Should().BeFalse();
    }

    [Fact]
    public void Bestand_am_Stichtag_zaehlt_Umlagerungen_nicht_als_Zugang_berichtigt_F_KL_13()
    {
        var entries = new[]
        {
            Entry(1, 10m, 0, 0, null, LocationA),
            Entry(3, 10m, 1, 0, LocationA, LocationB),
            Entry(2, 4m, 2, 0, LocationB, null),
        };

        var position = GoodsStockAtDate.Compute(entries, Day.AddDays(2));

        position.Should().Be(new StoragePosition(6m, true, LocationB));
    }

    [Fact]
    public void Doppelte_Einlagerung_der_Altdaten_und_Typen_5_bis_7_zaehlen_0()
    {
        var entries = new[]
        {
            Entry(1, 5m, 0, 0, null, LocationA),
            Entry(1, 5m, 1, 0, LocationA, LocationA),
            Entry(5, 3m, 2, 0, null, LocationA),
            Entry(6, 3m, 2, 1, null, LocationA),
            Entry(7, 3m, 2, 2, null, LocationA),
        };

        GoodsStockAtDate.Compute(entries, Day.AddDays(5)).Should().Be(new StoragePosition(5m, true, LocationA));
    }

    [Fact]
    public void Stichtag_vor_der_ersten_Buchung_ergibt_nichts_an_Lager()
    {
        var entries = new[] { Entry(1, 5m, 3, 0, null, LocationA) };

        GoodsStockAtDate.Compute(entries, Day).Should().Be(new StoragePosition(0m, false, null));
        GoodsStockAtDate.Compute([], Day).Should().Be(new StoragePosition(0m, false, null));
    }

    [Fact]
    public void Die_zeitlich_letzte_Bewegung_bestimmt_den_Ort_bei_Auslagerung_das_von()
    {
        // Valuta und Zeitpunkt laufen auseinander: massgebend ist der Zeitpunkt der Bewegung.
        var entries = new[]
        {
            new GoodsMovementEntry(1, 5m, Day, Now.AddHours(2), null, LocationA),
            new GoodsMovementEntry(3, 5m, Day, Now.AddHours(1), LocationA, LocationB),
            new GoodsMovementEntry(2, 5m, Day.AddDays(1), Now.AddDays(1), LocationA, null),
        };

        GoodsStockAtDate.Compute(entries, Day).LocationId.Should().Be(LocationA);
        GoodsStockAtDate.Compute(entries, Day.AddDays(1)).Should().Be(new StoragePosition(0m, false, LocationA));
    }

    [Fact]
    public void Texte_der_Mietkonto_Zeile_ohne_Leerzeichen_am_Ende_R_KL_15()
    {
        StorageTexts.RentJournal(RentMoveType.Delivery, "Muster AG", "Lieferung 3").Should().Be("Einlagerung für Kunde: Muster AG Lieferung 3");
        StorageTexts.RentJournal(RentMoveType.Return, "Muster AG", null).Should().Be("Auslagerung für Kunde: Muster AG");
        StorageTexts.RentJournal(RentMoveType.Return, " Muster AG ", "   ").Should().Be("Auslagerung für Kunde: Muster AG");
        StorageTexts.RentJournal(RentMoveType.Delivery, string.Empty, null).Should().Be("Einlagerung für Kunde:");
    }

    [Fact]
    public void Texte_des_Gueterjournals_R_KL_16_R_KL_23_R_KL_24_R_KL_27()
    {
        StorageTexts.GoodsJournal(GoodsMovement.StoreIn, "Sofa", null, false).Should().Be("Einlagerung: Sofa");
        StorageTexts.GoodsJournal(GoodsMovement.Remove, "Sofa", "Teil", false).Should().Be("Auslagerung: Sofa Teil");
        StorageTexts.GoodsJournal(GoodsMovement.Remove, "Sofa", "Zeile leer", true).Should().Be("Auslagerung für Kunde: Sofa Zeile leer");
        StorageTexts.GoodsJournal(GoodsMovement.Relocate, "Sofa", string.Empty, false).Should().Be("Umlagerung: Sofa");
        StorageTexts.GoodsJournal(GoodsMovement.StoreIn, string.Empty, string.Empty, false).Should().Be("Einlagerung:");
        StorageTexts.GoodsJournal(GoodsMovement.StoreIn, new string('a', 2000), "x", false)
            .Should().HaveLength(CustomerStorageValues.TextMaxLength);
        StorageTexts.MovementName(3).Should().Be("Umlagerung", "F-KL-10: Umlagerungen zeigen einen Text");
        StorageTexts.MovementName(6).Should().Be("Typ 6");
    }

    [Fact]
    public void Etiketten_Nr_Bereiche_und_Grenzen()
    {
        LabelNumbers.Range(false).Should().Be((1, 599_999));
        LabelNumbers.Range(true).Should().Be((600_000, int.MaxValue));
        LabelNumbers.IsInRange(0, false).Should().BeFalse();
        LabelNumbers.IsInRange(1, false).Should().BeTrue();
        LabelNumbers.IsInRange(599_999, false).Should().BeTrue();
        LabelNumbers.IsInRange(600_000, false).Should().BeFalse();
        LabelNumbers.IsInRange(599_999, true).Should().BeFalse();
        LabelNumbers.IsInRange(600_000, true).Should().BeTrue();
        LabelNumbers.Normalize(null).Should().BeNull();
        LabelNumbers.Normalize(0).Should().BeNull();
        LabelNumbers.Normalize(17).Should().Be(17);
    }

    [Fact]
    public void Etiketten_Nr_Block_des_Zaehlers_bleibt_im_Bereich_berichtigt_F_KL_14()
    {
        // Das Original vergibt Objekt-Nummern mit MAX + 1 auch im Kistenbereich (usp_CUST_NewCustRentGoods.sql:40-47).
        var objectAtCrateStart = () => LabelNumbers.Block(600_000, 1, false);
        var objectBlockAcrossLimit = () => LabelNumbers.Block(599_998, 3, false);
        var objectBelowRange = () => LabelNumbers.Block(0, 1, false);
        var crateInObjectRange = () => LabelNumbers.Block(599_999, 1, true);
        var crateBeyondInt = () => LabelNumbers.Block(int.MaxValue, 2, true);
        var withoutCount = () => LabelNumbers.Block(1, 0, false);

        LabelNumbers.Block(599_999, 1, false).Should().Equal(599_999);
        LabelNumbers.Block(599_997, 3, false).Should().Equal(599_997, 599_998, 599_999);
        LabelNumbers.Block(1, 2, false).Should().Equal(1, 2);
        LabelNumbers.Block(600_000, 2, true).Should().Equal(600_000, 600_001);
        LabelNumbers.Block(int.MaxValue, 1, true).Should().Equal(int.MaxValue);
        objectAtCrateStart.Should().Throw<BusinessRuleViolationException>()
            .Which.Should().Match<BusinessRuleViolationException>(error =>
                error.Rule == CustomerStorageRuleNames.LabelRangeExhausted
                && error.Message.Contains("599999", StringComparison.Ordinal));
        objectBlockAcrossLimit.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.LabelRangeExhausted);
        objectBelowRange.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.LabelRangeExhausted);
        crateInObjectRange.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.LabelRangeExhausted);
        crateBeyondInt.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.LabelRangeExhausted);
        withoutCount.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Lagermiete_Zeile_beginnt_mit_der_ersten_Einlagerung_am_Tag_der_Valuta_VK_1()
    {
        var line = RentSamples.Line(RentSamples.WarehouseRentItem(), enteredAt: RentSamples.Now.AddDays(-30));
        var text = StorageTexts.RentJournal(RentMoveType.Delivery, "Muster AG", null);

        line.Deliver(RentJournalEntryId.New(), 2m, Day, text, RentEntrySource.Manual, null, null, Now);
        var firstStart = line.EnteredAt;
        line.Deliver(RentJournalEntryId.New(), 1m, Day.AddDays(5), text, RentEntrySource.Manual, null, null, Now.AddDays(5));

        firstStart.Should().Be(new DateTimeOffset(2026, 11, 29, 23, 0, 0, TimeSpan.Zero), "Beginn des 30.11.2026 in Schweizer Zeit");
        line.EnteredAt.Should().Be(firstStart, "nur die erste Buchung setzt den Beginn");
        line.Entries.Should().OnlyContain(entry => entry.Text == "Einlagerung für Kunde: Muster AG");
    }

    [Fact]
    public void Journalzeile_entsteht_nur_aus_einer_Bewegung()
    {
        var good = StoredGood(quantity: 10m);
        var movement = good.Remove(4m);

        var entry = GoodsJournalEntry.Record(good, OrderId, movement, StorageTexts.GoodsJournal(GoodsMovement.Remove, good.Description, null, false), Day, Now, UserId);
        var none = () => GoodsJournalEntry.Record(good, OrderId, GoodsRules.NoMovement, "x", Day, Now, UserId);
        var withoutDate = () => GoodsJournalEntry.Record(good, OrderId, movement, "x", default, Now, UserId);

        entry.GoodId.Should().Be(good.Id);
        entry.CustomerId.Should().Be(CustomerId);
        entry.OrderId.Should().Be(OrderId);
        entry.UserId.Should().Be(UserId);
        entry.Movement.Should().Be((int)GoodsMovement.Remove);
        entry.KnownMovement.Should().Be(GoodsMovement.Remove);
        entry.Quantity.Should().Be(4m);
        entry.Text.Should().Be("Auslagerung: Sofa");
        entry.ValueDate.Should().Be(Day);
        entry.MovedAt.Offset.Should().Be(TimeSpan.Zero, "timestamptz verlangt UTC");
        entry.MovedAt.Should().Be(Now.ToUniversalTime());
        entry.FromLocationId.Should().Be(LocationA);
        entry.ToLocationId.Should().BeNull();
        none.Should().Throw<ArgumentException>();
        withoutDate.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.ValueDateRequired);
    }

    [Fact]
    public void Korrektur_aendert_nur_Valuta_und_Text_und_meldet_ob_sich_etwas_geaendert_hat_R_KL_42()
    {
        var longText = new string('t', 1500);
        var entry = GoodsJournalEntry.Import(CustomerGoodId.New(), new GoodsJournalImportData
        {
            LegacyId = 99,
            Movement = 6,
            Quantity = 2m,
            Text = longText,
            ValueDate = Day,
            MovedAt = Now,
            FromLocationId = StorageLocationId.Empty,
            ToLocationId = LocationA,
        });

        entry.Correct(Day, longText).Should().BeFalse("unverändert, der lange Text der Altdaten bleibt");
        entry.Correct(Day.AddDays(1), longText).Should().BeTrue();
        var tooLong = () => entry.Correct(Day, longText + "x");
        var withoutDate = () => entry.Correct(default, "x");
        entry.Correct(Day.AddDays(1), "  neu  ").Should().BeTrue();

        tooLong.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.CorrectionTextTooLong);
        withoutDate.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.CorrectionValueDateRequired);
        entry.Text.Should().Be("neu");
        entry.ValueDate.Should().Be(Day.AddDays(1));
        entry.Movement.Should().Be(6, "Typen 5 bis 7 bleiben als Zahl");
        entry.KnownMovement.Should().BeNull();
        entry.Quantity.Should().Be(2m);
        entry.FromLocationId.Should().BeNull();
        entry.ToLocationId.Should().Be(LocationA);
        entry.LegacyId.Should().Be(99);
    }

    [Fact]
    public void Zuordnung_Position_Zeile_verlangt_alle_drei_Verweise()
    {
        var positionId = Guid.NewGuid();

        var link = CustomerStoragePosition.Link(positionId, OrderId, Line);
        var withoutPosition = () => CustomerStoragePosition.Link(Guid.Empty, OrderId, Line);
        var withoutLine = () => CustomerStoragePosition.Link(positionId, OrderId, RentAccountLineId.Empty);

        link.PositionId.Should().Be(positionId);
        link.OrderId.Should().Be(OrderId);
        link.LineId.Should().Be(Line);
        withoutPosition.Should().Throw<ArgumentException>();
        withoutLine.Should().Throw<ArgumentException>();
    }
}
