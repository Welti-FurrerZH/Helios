using FluentAssertions;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Domain.CustomerStorage.Rules;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Domain.Exceptions;
using static Helios.Modules.Warehouse.Tests.CustomerStorage.Domain.StorageSamples;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Domain;

/// <summary>Gut des Kundenlagers (Entwurf Kundenlager 3.6, 4.3, 4.4; R-KL-23 bis R-KL-33).</summary>
public sealed class CustomerGoodTests
{
    [Fact]
    public void Create_legt_ein_Gut_ohne_Menge_und_nicht_an_Lager_an()
    {
        var good = CustomerGood.Create(CustomerId, 5001, 600_123, true);

        good.Id.IsEmpty.Should().BeFalse();
        good.CustomerId.Should().Be(CustomerId);
        good.UniqueNumber.Should().Be(5001);
        good.LabelNumber.Should().Be(600_123);
        good.IsCrate.Should().BeTrue();
        good.Quantity.Should().Be(0m);
        good.ReturnedQuantity.Should().Be(0m);
        good.Description.Should().BeEmpty();
        good.IsStored.Should().BeFalse();
        good.Balance.Should().Be(0m);
        good.RentAccountLineId.Should().BeNull();
        good.StoredSince.Should().BeNull();
    }

    [Fact]
    public void Create_prueft_Kunde_und_Bereich_der_Etiketten_Nr()
    {
        var withoutCustomer = () => CustomerGood.Create(Guid.Empty, 1, 1, false);
        var objectInCrateRange = () => CustomerGood.Create(CustomerId, 1, 600_000, false);
        var crateInObjectRange = () => CustomerGood.Create(CustomerId, 1, 599_999, true);
        var withoutNumber = () => CustomerGood.Create(CustomerId, 0, 1, false);

        withoutCustomer.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.CustomerRequired);
        objectInCrateRange.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.LabelInvalid);
        crateInObjectRange.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.LabelInvalid);
        withoutNumber.Should().Throw<ArgumentOutOfRangeException>();
        CustomerGood.Create(CustomerId, 1, 599_999, false).LabelNumber.Should().Be(599_999);
    }

    [Fact]
    public void Update_aendert_die_Stammfelder_und_die_Menge_solange_nicht_an_Lager()
    {
        var good = NewGood(quantity: 0m);

        good.Update(new CustomerGoodData("  Kommode ", "Kratzer links", "Familie Muster", 44, 3.5m, 120.25m, Day));

        good.Description.Should().Be("Kommode");
        good.Remarks.Should().Be("Kratzer links");
        good.Owner.Should().Be("Familie Muster");
        good.LabelNumber.Should().Be(44);
        good.Quantity.Should().Be(3.5m);
        good.NetWeight.Should().Be(120.25m);
        good.StoredSince.Should().Be(Day);
    }

    [Fact]
    public void Update_lehnt_eine_neue_Menge_an_Lager_ab_berichtigt_F_KL_15()
    {
        var good = StoredGood(quantity: 10m);

        var change = () => good.Update(new CustomerGoodData("Sofa", string.Empty, string.Empty, 12, 8m, 0m, Day));
        good.Update(new CustomerGoodData("Sofa gross", "neu", string.Empty, 12, 10m, 55m, Day));

        change.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.QuantityLocked);
        good.Quantity.Should().Be(10m);
        good.Description.Should().Be("Sofa gross", "die übrigen Felder ändern sich jederzeit (R-KL-31)");
        good.NetWeight.Should().Be(55m);
    }

    [Fact]
    public void Update_Etiketten_Nr_0_wird_leer_negative_und_ungueltige_Werte_werden_abgelehnt()
    {
        var good = NewGood();

        good.Update(new CustomerGoodData("Sofa", string.Empty, string.Empty, 0, 10m, 0m, default));
        var negativeLabel = () => good.Update(new CustomerGoodData("Sofa", string.Empty, string.Empty, -1, 10m, 0m, null));
        var negativeQuantity = () => good.Update(new CustomerGoodData("Sofa", string.Empty, string.Empty, null, -1m, 0m, null));
        var threeDecimals = () => good.Update(new CustomerGoodData("Sofa", string.Empty, string.Empty, null, 1.005m, 0m, null));
        var negativeWeight = () => good.Update(new CustomerGoodData("Sofa", string.Empty, string.Empty, null, 10m, -0.01m, null));

        good.LabelNumber.Should().BeNull();
        good.StoredSince.Should().BeNull("das leere Datum der Maske ist keine Ersteinlagerung");
        negativeLabel.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.LabelInvalid);
        negativeQuantity.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.GoodQuantityInvalid);
        threeDecimals.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.GoodQuantityInvalid);
        negativeWeight.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.WeightInvalid);
    }

    [Fact]
    public void Update_laesst_uebernommene_lange_Texte_stehen_neue_lange_Texte_werden_abgelehnt()
    {
        var longText = new string('x', CustomerStorageValues.DescriptionMaxLength + 50);
        var good = CustomerGood.Import(new CustomerGoodImportData { CustomerId = CustomerId, UniqueNumber = 7, Description = longText });

        good.Update(new CustomerGoodData(longText, "Bemerkung", string.Empty, null, 0m, 0m, null));
        var tooLong = () => good.Update(new CustomerGoodData(longText + "y", string.Empty, string.Empty, null, 0m, 0m, null));

        good.Description.Should().Be(longText);
        good.Remarks.Should().Be("Bemerkung");
        tooLong.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.TextTooLong);
    }

    [Fact]
    public void Place_lagert_ein_Gut_ein_R_KL_23()
    {
        var good = NewGood(quantity: 4m);

        var movement = good.Place(LocationA, Line, Day);

        movement.Should().Be(new GoodsMovementResult(GoodsMovement.StoreIn, 4m, null, LocationA, false));
        movement.HasMovement.Should().BeTrue();
        good.LocationId.Should().Be(LocationA);
        good.RentAccountLineId.Should().Be(Line);
        good.ReturnedQuantity.Should().Be(0m);
        good.StoredSince.Should().Be(Day);
        good.Balance.Should().Be(4m);
    }

    [Fact]
    public void Place_setzt_die_Ersteinlagerung_nur_beim_ersten_Mal()
    {
        var good = StoredGood(quantity: 2m);
        good.Remove(2m);

        good.Place(LocationB, OtherLine, Day.AddDays(10));

        good.StoredSince.Should().Be(Day);
        good.RentAccountLineId.Should().Be(OtherLine, "eine neue Einlagerung nimmt die gewählte Zeile");
        good.ReturnedQuantity.Should().Be(0m);
    }

    [Fact]
    public void Place_verlangt_Ort_Zeile_und_eine_Menge()
    {
        var withoutLocation = () => NewGood().Place(StorageLocationId.Empty, Line, Day);
        var withoutLine = () => NewGood().Place(LocationA, RentAccountLineId.Empty, Day);
        var withoutQuantity = () => NewGood(quantity: 0m).Place(LocationA, Line, Day);

        withoutLocation.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.LocationRequired);
        withoutLine.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.LineRequired);
        withoutQuantity.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.GoodWithoutQuantity);
    }

    [Fact]
    public void Place_an_denselben_Ort_bucht_keine_zweite_Einlagerung_berichtigt_F_KL_08()
    {
        var good = StoredGood(quantity: 10m);

        var movement = good.Place(LocationA, OtherLine, Day.AddDays(1));

        movement.Movement.Should().BeNull();
        movement.HasMovement.Should().BeFalse();
        good.Quantity.Should().Be(10m);
        good.RentAccountLineId.Should().Be(Line, "die Zeile bleibt");
    }

    [Fact]
    public void Umlagerung_bucht_den_Bestand_statt_der_ganzen_Menge_berichtigt_F_KL_09()
    {
        var good = StoredGood(quantity: 10m);
        good.Remove(4m);

        var movement = good.Place(LocationB, OtherLine, Day.AddDays(1));

        movement.Should().Be(new GoodsMovementResult(GoodsMovement.Relocate, 6m, LocationA, LocationB, false));
        good.LocationId.Should().Be(LocationB);
        good.RentAccountLineId.Should().Be(Line, "die Zeile bleibt (R-KL-24)");
        good.Balance.Should().Be(6m);
    }

    [Fact]
    public void Einlagerung_am_Gut_nur_an_Lager_berichtigt_A_KL_22()
    {
        var notStored = () => NewGood().AddQuantity(1m, Day);
        var good = StoredGood(quantity: 3m);

        var movement = good.AddQuantity(2m, Day.AddDays(3));

        notStored.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.GoodNotStored);
        movement.Should().Be(new GoodsMovementResult(GoodsMovement.StoreIn, 2m, null, LocationA, false));
        good.Quantity.Should().Be(5m);
        good.Balance.Should().Be(5m);
        good.StoredSince.Should().Be(Day, "eine gesetzte Ersteinlagerung bleibt");
    }

    [Fact]
    public void Einlagerung_am_Gut_setzt_eine_leere_Ersteinlagerung_der_Altdaten_auf_heute()
    {
        // usp_CUST_SaveCustRentGoods.sql:245: Typ 1 setzt dtmDateEntered = GETDATE(), wenn es 01.01.1900 ist.
        var added = LegacyStoredGood(quantity: 3m, returned: 0m);
        var booked = LegacyStoredGood(quantity: 3m, returned: 0m);
        var removed = LegacyStoredGood(quantity: 3m, returned: 0m);

        added.AddQuantity(2m, Day);
        booked.Book(GoodsBookingKind.StoreIn, 1m, Day.AddDays(1));
        removed.Book(GoodsBookingKind.Remove, 1m, Day);

        added.StoredSince.Should().Be(Day);
        booked.StoredSince.Should().Be(Day.AddDays(1));
        removed.StoredSince.Should().BeNull("die Auslagerung setzt keine Ersteinlagerung");
        added.Quantity.Should().Be(5m);
    }

    [Fact]
    public void Auslagerung_einer_Teilmenge_laesst_den_Rest_an_Lager()
    {
        var good = StoredGood(quantity: 10m);

        var movement = good.Remove(3m);

        movement.Should().Be(new GoodsMovementResult(GoodsMovement.Remove, 3m, LocationA, null, false));
        good.ReturnedQuantity.Should().Be(3m);
        good.Balance.Should().Be(7m);
        good.LocationId.Should().Be(LocationA);
    }

    [Fact]
    public void Ganz_ausgelagert_wird_der_Ort_leer_und_die_Ruecknahme_0_R_KL_28()
    {
        var good = StoredGood(quantity: 10m);
        good.Remove(4m);

        var movement = good.Remove(6m);

        movement.Should().Be(new GoodsMovementResult(GoodsMovement.Remove, 6m, LocationA, null, true));
        good.IsStored.Should().BeFalse();
        good.ReturnedQuantity.Should().Be(0m);
        good.Quantity.Should().Be(10m, "die Menge bleibt");
        good.RentAccountLineId.Should().Be(Line, "die Zeile bleibt");
        good.Balance.Should().Be(0m);
    }

    [Fact]
    public void Auslagerung_ueber_den_Bestand_oder_ohne_gueltige_Menge_wird_abgelehnt()
    {
        var good = StoredGood(quantity: 5m);

        var tooMuch = () => good.Remove(5.01m);
        var zero = () => good.Remove(0m);
        var threeDecimals = () => good.Remove(0.001m);
        var notStored = () => NewGood().Remove(1m);

        tooMuch.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.QuantityExceedsBalance);
        zero.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.QuantityInvalid);
        threeDecimals.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.QuantityInvalid);
        notStored.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.GoodNotStored);
        good.Balance.Should().Be(5m, "nichts wurde gebucht");
    }

    [Fact]
    public void RemoveAll_lagert_den_Bestand_aus_auch_ein_Altgut_ohne_Bestand()
    {
        var good = StoredGood(quantity: 8m);
        good.Remove(3m);
        var legacy = CustomerGood.Import(new CustomerGoodImportData
        {
            CustomerId = CustomerId,
            UniqueNumber = 9,
            Quantity = 2m,
            ReturnedQuantity = 2m,
            LocationId = LocationB,
            RentAccountLineId = Line,
        });

        var movement = good.RemoveAll();
        var legacyMovement = legacy.RemoveAll();

        movement.Should().Be(new GoodsMovementResult(GoodsMovement.Remove, 5m, LocationA, null, true));
        good.IsStored.Should().BeFalse();
        good.ReturnedQuantity.Should().Be(0m);
        legacyMovement.Should().Be(new GoodsMovementResult(GoodsMovement.Remove, 0m, LocationB, null, true));
        legacy.IsStored.Should().BeFalse();
    }

    [Fact]
    public void Buchung_am_Gut_verlangt_eine_ganze_Menge()
    {
        var good = StoredGood(quantity: 5m);

        var half = () => good.Book(GoodsBookingKind.StoreIn, 1.5m, Day);
        var storeIn = good.Book(GoodsBookingKind.StoreIn, 2m, Day);
        var remove = good.Book(GoodsBookingKind.Remove, 7m, Day);

        half.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.QuantityNotWhole);
        storeIn.Movement.Should().Be(GoodsMovement.StoreIn);
        remove.IsFullyRemoved.Should().BeTrue();
        good.IsStored.Should().BeFalse();
    }

    [Fact]
    public void Transfer_nur_ohne_Bestand_und_mit_Meldung_berichtigt_F_KL_21()
    {
        var stored = StoredGood();
        var free = StoredGood(quantity: 2m);
        free.Remove(2m);

        var locked = () => stored.TransferTo(OtherCustomerId);
        var same = () => free.TransferTo(CustomerId);
        var empty = () => free.TransferTo(Guid.Empty);

        locked.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.GoodLocked);
        same.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.TransferSameCustomer);
        empty.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.CustomerRequired);
        free.TransferTo(OtherCustomerId).Should().Be(GoodsRules.NoMovement, "ein Gut nicht an Lager bewegt sich nicht");
        free.CustomerId.Should().Be(OtherCustomerId);
        free.RentAccountLineId.Should().BeNull();
        free.ReturnedQuantity.Should().Be(0m);
        stored.CustomerId.Should().Be(CustomerId);
    }

    [Fact]
    public void Transfer_eines_Altguts_an_Lager_ohne_Bestand_lagert_es_zuerst_mit_Menge_0_aus()
    {
        // Original (MG:230): Saldo 0 → Kunde neu, Rücknahme 0, der Ort bleibt; beim neuen Kunden entstünde Bestand 5.
        var good = LegacyStoredGood(quantity: 5m, returned: 5m);

        var release = good.TransferTo(OtherCustomerId);
        var entry = GoodsJournalEntry.Record(good, null, release, "Auslagerung: Sofa", Day, Now, UserId);

        release.Should().Be(new GoodsMovementResult(GoodsMovement.Remove, 0m, LocationB, null, true) { CustomerId = CustomerId, RentAccountLineId = Line });
        good.CustomerId.Should().Be(OtherCustomerId);
        good.IsStored.Should().BeFalse();
        good.Balance.Should().Be(0m, "der Transfer erzeugt keinen Bestand");
        good.ReturnedQuantity.Should().Be(0m);
        good.RentAccountLineId.Should().BeNull();
        good.Quantity.Should().Be(5m, "die Menge bleibt");
        entry.CustomerId.Should().Be(CustomerId, "die Auslagerung gehört noch dem bisherigen Kunden");
        entry.Quantity.Should().Be(0m);
        entry.FromLocationId.Should().Be(LocationB);
    }

    [Fact]
    public void Loeschen_ist_mit_Bestand_gesperrt_R_KL_32()
    {
        var stored = StoredGood();

        var locked = () => stored.EnsureDeletable();

        locked.Should().Throw<BusinessRuleViolationException>()
            .Which.Should().Match<BusinessRuleViolationException>(error =>
                error.Rule == CustomerStorageRuleNames.GoodLocked
                && error.Message.Contains("Eintrag ist gesperrt!", StringComparison.Ordinal)
                && error.Message.Contains("Etikett 12", StringComparison.Ordinal)
                && error.Message.Contains("Sofa", StringComparison.Ordinal));
        stored.IsStored.Should().BeTrue();
        NewGood().EnsureDeletable().Should().Be(GoodsRules.NoMovement);
    }

    [Theory]
    [InlineData(2, 2)]
    [InlineData(0, 0)]
    [InlineData(1, 3)]
    public void Loeschen_eines_Altguts_an_Lager_ohne_Bestand_lagert_es_zuerst_mit_Menge_0_aus(int quantity, int returned)
    {
        // Original (MG:339): gesperrt nur bei Saldo > 0; auch mit Menge 0 eingelagerte Altgüter lassen sich löschen.
        var good = LegacyStoredGood(quantity, returned);

        var release = good.EnsureDeletable();

        release.Should().Be(new GoodsMovementResult(GoodsMovement.Remove, 0m, LocationB, null, true));
        release.CustomerId.Should().BeNull("der Kunde bleibt der des Guts");
        good.IsStored.Should().BeFalse("sonst bliebe der Ort belegt");
        good.ReturnedQuantity.Should().Be(0m);
        good.CustomerId.Should().Be(CustomerId);
    }

    [Fact]
    public void Import_ist_nachsichtig_und_uebernimmt_die_Altwerte()
    {
        var id = CustomerGoodId.New();
        var longText = new string('z', 5000);

        var good = CustomerGood.Import(new CustomerGoodImportData
        {
            Id = id,
            LegacyId = 812,
            CustomerId = CustomerId,
            UniqueNumber = 4711,
            LabelNumber = 0,
            IsCrate = true,
            Description = longText,
            Quantity = 3.456m,
            ReturnedQuantity = null,
            NetWeight = 12.345m,
            StoredSince = new DateOnly(1900, 1, 1),
            LocationId = StorageLocationId.Empty,
            RentAccountLineId = Line,
            FineArtDetails = "{\"artist\":\"Anker\"}",
        });

        good.Id.Should().Be(id);
        good.LegacyId.Should().Be(812);
        good.LabelNumber.Should().BeNull();
        good.IsCrate.Should().BeTrue();
        good.Description.Should().HaveLength(5000);
        good.Quantity.Should().Be(3.46m);
        good.ReturnedQuantity.Should().Be(0m);
        good.NetWeight.Should().Be(12.35m);
        good.StoredSince.Should().BeNull("01.01.1900 ist im Altsystem leer");
        good.LocationId.Should().BeNull();
        good.IsStored.Should().BeFalse();
        good.RentAccountLineId.Should().Be(Line);
        good.FineArtDetails.Should().Contain("Anker");
    }

    [Fact]
    public void Nettogewicht_wird_ohne_Bewegung_gesetzt_R_KL_25()
    {
        var good = StoredGood();

        good.SetNetWeight(80.5m);
        var negative = () => good.SetNetWeight(-1m);

        good.NetWeight.Should().Be(80.5m);
        negative.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(CustomerStorageRuleNames.WeightInvalid);
    }
}
