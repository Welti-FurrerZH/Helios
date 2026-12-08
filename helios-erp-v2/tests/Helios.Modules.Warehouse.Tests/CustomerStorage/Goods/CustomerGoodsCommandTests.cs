using FluentAssertions;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common;
using Helios.Modules.Warehouse.Application.CustomerStorage.Goods;
using Helios.Modules.Warehouse.Domain.CustomerStorage;
using Helios.Modules.Warehouse.Tests.CustomerStorage.Domain;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Warehouse.Tests.CustomerStorage.Goods;

/// <summary>Befehle der Maske «Güter» (R-KL-30 bis R-KL-33; A-KL-16, F-KL-15, F-KL-21).</summary>
public sealed class CustomerGoodsCommandTests
{
    private static string? RuleOf(FluentResults.IResultBase result) =>
        result.Errors.OfType<BusinessRuleError>().Select(error => error.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null).FirstOrDefault();

    private static CustomerGoodUpdate Row(CustomerGood good, int? label = null, decimal? quantity = null, string? description = null) =>
        new(good.Id.Value, good.Version, description ?? good.Description, good.Remarks, good.Owner, label ?? good.LabelNumber, quantity ?? good.Quantity, good.NetWeight, good.StoredSince);

    [Fact]
    public async Task Neu_legt_Gueter_mit_neuer_Nr_und_naechster_Etiketten_Nr_an_R_KL_30()
    {
        var kit = new GoodsTestKit();

        var result = await kit.CreateHandler().Handle(new CreateCustomerGoods(StorageSamples.CustomerId, 3, false), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(3);
        kit.Goods.Added.Select(good => good.UniqueNumber).Should().Equal(5001, 5002, 5003);
        kit.Goods.Added.Select(good => good.LabelNumber).Should().Equal(101, 102, 103);
        kit.Goods.Added.Should().OnlyContain(good => good.Quantity == 0m && !good.IsStored && good.CustomerId == StorageSamples.CustomerId);
        result.Value.Should().Equal(kit.Goods.Added.Select(good => good.Id.Value));
    }

    [Fact]
    public async Task Neu_Kiste_vergibt_Etiketten_ab_600001()
    {
        var kit = new GoodsTestKit();

        var result = await kit.CreateHandler().Handle(new CreateCustomerGoods(StorageSamples.CustomerId, 2, true), default);

        result.IsSuccess.Should().BeTrue();
        kit.Goods.Added.Select(good => good.LabelNumber).Should().Equal(600_001, 600_002);
        kit.Goods.Added.Should().OnlyContain(good => good.IsCrate);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1001)]
    public async Task Neu_verlangt_1_bis_1000(int count)
    {
        var kit = new GoodsTestKit();

        var result = await kit.CreateHandler().Handle(new CreateCustomerGoods(StorageSamples.CustomerId, count, false), default);

        RuleOf(result).Should().Be(CustomerStorageRuleNames.CountInvalid);
        kit.Goods.Added.Should().BeEmpty();
    }

    [Fact]
    public async Task Neu_fuer_unbekannten_oder_geloeschten_Kunden_scheitert()
    {
        var kit = new GoodsTestKit();
        var deleted = Guid.NewGuid();
        kit.Customers.Add(new(deleted, 30000999, "Alt", null, false, true));

        var unknown = await kit.CreateHandler().Handle(new CreateCustomerGoods(Guid.NewGuid(), 1, false), default);
        var gone = await kit.CreateHandler().Handle(new CreateCustomerGoods(deleted, 1, false), default);

        unknown.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        gone.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        kit.Goods.Added.Should().BeEmpty();
    }

    [Fact]
    public async Task Neu_fuer_inaktiven_Kunden_scheitert_mit_Regel()
    {
        // Original: die Maske bietet nur aktive Kunden an (CustomerGoods.resolved.xml:165, @IsActive = 1).
        var kit = new GoodsTestKit();
        var inactive = Guid.NewGuid();
        kit.Customers.Add(new(inactive, 30000404, "Ruhend AG", null, false, false));

        var result = await kit.CreateHandler().Handle(new CreateCustomerGoods(inactive, 2, false), default);

        RuleOf(result).Should().Be(CustomerGoodsRuleNames.CustomerInactive);
        result.Errors.Single().Message.Should().Contain("30000404 Ruhend AG");
        kit.Goods.Added.Should().BeEmpty();
    }

    [Fact]
    public async Task Neu_ohne_Recht_aendern_ist_verboten()
    {
        var kit = new GoodsTestKit();

        var result = await kit.CreateHandler(GoodsTestKit.User(CustomerStoragePermissions.GoodsView))
            .Handle(new CreateCustomerGoods(StorageSamples.CustomerId, 1, false), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Speichern_aendert_Felder_und_Menge_eines_Guts_ohne_Lagerort_R_KL_31()
    {
        var kit = new GoodsTestKit();
        var good = kit.Add(StorageSamples.NewGood(quantity: 1m, uniqueNumber: 1001, label: 12));

        var result = await kit.UpdateHandler().Handle(new UpdateCustomerGoods([Row(good, quantity: 4m, description: "Tisch")]), default);

        result.IsSuccess.Should().BeTrue();
        good.Quantity.Should().Be(4m);
        good.Description.Should().Be("Tisch");
    }

    [Fact]
    public async Task Speichern_lehnt_Mengenaenderung_an_Lager_ab_F_KL_15()
    {
        var kit = new GoodsTestKit();
        var good = kit.Add(StorageSamples.StoredGood(quantity: 10m));

        var result = await kit.UpdateHandler().Handle(new UpdateCustomerGoods([Row(good, quantity: 12m)]), default);

        RuleOf(result).Should().Be(CustomerStorageRuleNames.QuantityLocked);
    }

    [Fact]
    public async Task Speichern_lehnt_vergebene_Etiketten_Nr_ab_A_KL_16()
    {
        var kit = new GoodsTestKit();
        kit.Add(StorageSamples.NewGood(uniqueNumber: 1001, label: 12));
        var other = kit.Add(StorageSamples.NewGood(uniqueNumber: 1002, label: 13));

        var result = await kit.UpdateHandler().Handle(new UpdateCustomerGoods([Row(other, label: 12)]), default);

        RuleOf(result).Should().Be(CustomerStorageRuleNames.LabelInUse);
    }

    [Fact]
    public async Task Speichern_erlaubt_den_Tausch_zweier_Etiketten_Nr()
    {
        var kit = new GoodsTestKit();
        var first = kit.Add(StorageSamples.NewGood(uniqueNumber: 1001, label: 12));
        var second = kit.Add(StorageSamples.NewGood(uniqueNumber: 1002, label: 13));

        var result = await kit.UpdateHandler().Handle(new UpdateCustomerGoods([Row(first, label: 13), Row(second, label: 12)]), default);

        result.IsSuccess.Should().BeTrue();
        first.LabelNumber.Should().Be(13);
        second.LabelNumber.Should().Be(12);
    }

    [Fact]
    public async Task Speichern_ohne_Etiketten_Aenderung_prueft_alte_Doppel_nicht()
    {
        var kit = new GoodsTestKit();
        kit.Add(StorageSamples.NewGood(uniqueNumber: 1001, label: 12));
        var duplicate = kit.Add(StorageSamples.NewGood(uniqueNumber: 1002, label: 12));

        var result = await kit.UpdateHandler().Handle(new UpdateCustomerGoods([Row(duplicate, description: "Kommode")]), default);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Speichern_mit_veralteter_Versionsmarke_ist_ein_Konflikt()
    {
        var kit = new GoodsTestKit();
        var good = kit.Add(StorageSamples.NewGood());

        var result = await kit.UpdateHandler().Handle(new UpdateCustomerGoods([Row(good) with { ExpectedVersion = 7 }]), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
    }

    [Fact]
    public async Task Speichern_eines_fehlenden_Guts_meldet_nicht_gefunden()
    {
        var kit = new GoodsTestKit();
        var good = StorageSamples.NewGood();

        var result = await kit.UpdateHandler().Handle(new UpdateCustomerGoods([Row(good)]), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Loeschen_loescht_Gueter_ohne_Bestand_und_meldet_gesperrte_R_KL_32()
    {
        var kit = new GoodsTestKit();
        var free = kit.Add(StorageSamples.NewGood(uniqueNumber: 1001, label: 11));
        var stored = kit.Add(StorageSamples.StoredGood(quantity: 5m));

        var result = await kit.DeleteHandler().Handle(
            new DeleteCustomerGoods([new GoodVersion(free.Id.Value, 0), new GoodVersion(stored.Id.Value, 0)]),
            default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Done.Should().Be(1);
        result.Value.Skipped.Should().ContainSingle().Which.Should().Be(new LockedGood(stored.Id.Value, stored.LabelNumber, "Sofa"));
        kit.Goods.Removed.Should().Equal(free);
        kit.Journal.Added.Should().BeEmpty();
        kit.Occupancy.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Loeschen_eines_Guts_an_Lager_ohne_Bestand_lagert_mit_Menge_0_aus_samt_Auftrag_und_Belegung()
    {
        var kit = new GoodsTestKit();
        var legacy = kit.Add(StorageSamples.LegacyStoredGood(quantity: 4m, returned: 4m));
        kit.Store.LineOrders[StorageSamples.Line] = new GoodsLineOrder(GoodsTestKit.OrderId, 30000001);

        var result = await kit.DeleteHandler().Handle(new DeleteCustomerGoods([new GoodVersion(legacy.Id.Value, 0)]), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Done.Should().Be(1);
        kit.Goods.Removed.Should().Equal(legacy);
        legacy.IsStored.Should().BeFalse();
        var entry = kit.Journal.Added.Should().ContainSingle().Subject;
        entry.Movement.Should().Be((int)GoodsMovement.Remove);
        entry.Quantity.Should().Be(0m);
        entry.FromLocationId.Should().Be(StorageSamples.LocationB);
        entry.OrderId.Should().Be(GoodsTestKit.OrderId);
        entry.CustomerId.Should().Be(StorageSamples.CustomerId);
        entry.UserId.Should().Be(StorageSamples.UserId);
        entry.ValueDate.Should().Be(StorageSamples.Day);
        entry.Text.Should().Be("Auslagerung: Sofa (Gut gelöscht)");
        kit.Occupancy.Calls.Should().ContainSingle().Which.Should().Equal(StorageSamples.LocationB);
    }

    [Fact]
    public async Task Loeschen_ohne_Recht_loeschen_ist_verboten()
    {
        var kit = new GoodsTestKit();
        var good = kit.Add(StorageSamples.NewGood());

        var result = await kit.DeleteHandler(GoodsTestKit.User(CustomerStoragePermissions.GoodsView, CustomerStoragePermissions.GoodsEdit))
            .Handle(new DeleteCustomerGoods([new GoodVersion(good.Id.Value, 0)]), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        kit.Goods.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Loeschen_mit_veralteter_Versionsmarke_aendert_nichts()
    {
        var kit = new GoodsTestKit();
        var good = kit.Add(StorageSamples.NewGood());

        var result = await kit.DeleteHandler().Handle(new DeleteCustomerGoods([new GoodVersion(good.Id.Value, 3)]), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        kit.Goods.Removed.Should().BeEmpty();
    }

    [Fact]
    public async Task Transfer_uebergibt_Gueter_ohne_Bestand_und_meldet_gesperrte_F_KL_21()
    {
        var kit = new GoodsTestKit();
        var free = kit.Add(StorageSamples.NewGood(uniqueNumber: 1001, label: 11));
        var stored = kit.Add(StorageSamples.StoredGood(quantity: 5m));

        var result = await kit.TransferHandler().Handle(
            new TransferCustomerGoods([new GoodVersion(free.Id.Value, 0), new GoodVersion(stored.Id.Value, 0)], StorageSamples.OtherCustomerId),
            default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Done.Should().Be(1);
        result.Value.Skipped.Should().ContainSingle().Which.Id.Should().Be(stored.Id.Value);
        free.CustomerId.Should().Be(StorageSamples.OtherCustomerId);
        free.LabelNumber.Should().Be(11);
        stored.CustomerId.Should().Be(StorageSamples.CustomerId);
        kit.Journal.Added.Should().BeEmpty();
    }

    [Fact]
    public async Task Transfer_eines_Guts_an_Lager_ohne_Bestand_bucht_die_Auslagerung_beim_bisherigen_Kunden()
    {
        var kit = new GoodsTestKit();
        var legacy = kit.Add(StorageSamples.LegacyStoredGood(quantity: 4m, returned: 4m));
        kit.Store.LineOrders[StorageSamples.Line] = new GoodsLineOrder(GoodsTestKit.OrderId, 30000001);

        var result = await kit.TransferHandler().Handle(
            new TransferCustomerGoods([new GoodVersion(legacy.Id.Value, 0)], StorageSamples.OtherCustomerId),
            default);

        result.IsSuccess.Should().BeTrue();
        legacy.CustomerId.Should().Be(StorageSamples.OtherCustomerId);
        legacy.RentAccountLineId.Should().BeNull();
        legacy.ReturnedQuantity.Should().Be(0m);
        legacy.IsStored.Should().BeFalse();
        legacy.Balance.Should().Be(0m);
        var entry = kit.Journal.Added.Should().ContainSingle().Subject;
        entry.CustomerId.Should().Be(StorageSamples.CustomerId);
        entry.OrderId.Should().Be(GoodsTestKit.OrderId);
        entry.Quantity.Should().Be(0m);
        entry.Text.Should().Be("Auslagerung: Sofa (Transfer zu Kunde 30000303)");
        kit.Occupancy.Calls.Should().ContainSingle().Which.Should().Equal(StorageSamples.LocationB);
    }

    [Fact]
    public async Task Transfer_zum_eigenen_Kunden_scheitert_ganz()
    {
        var kit = new GoodsTestKit();
        var good = kit.Add(StorageSamples.NewGood());

        var result = await kit.TransferHandler().Handle(
            new TransferCustomerGoods([new GoodVersion(good.Id.Value, 0)], StorageSamples.CustomerId),
            default);

        RuleOf(result).Should().Be(CustomerStorageRuleNames.TransferSameCustomer);
    }

    [Fact]
    public async Task Transfer_zu_unbekanntem_Kunden_scheitert()
    {
        var kit = new GoodsTestKit();
        var good = kit.Add(StorageSamples.NewGood());

        var result = await kit.TransferHandler().Handle(
            new TransferCustomerGoods([new GoodVersion(good.Id.Value, 0)], Guid.NewGuid()),
            default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        good.CustomerId.Should().Be(StorageSamples.CustomerId);
    }

    [Fact]
    public async Task Transfer_zu_inaktivem_Kunden_scheitert_mit_Regel()
    {
        // Original: der Transferdialog bietet nur aktive Kunden an (CustomerGoods.resolved.xml:280, :347, @IsActive = 1).
        var kit = new GoodsTestKit();
        var good = kit.Add(StorageSamples.NewGood());
        var inactive = Guid.NewGuid();
        kit.Customers.Add(new(inactive, 30000404, "Ruhend AG", null, false, false));

        var result = await kit.TransferHandler().Handle(
            new TransferCustomerGoods([new GoodVersion(good.Id.Value, 0)], inactive),
            default);

        RuleOf(result).Should().Be(CustomerGoodsRuleNames.CustomerInactive);
        good.CustomerId.Should().Be(StorageSamples.CustomerId);
        kit.Journal.Added.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Kundenstamm_wird_Aktiv_nicht_geprueft()
    {
        var kit = new GoodsTestKit();
        kit.Names.IsAvailable.Returns(false);
        var good = kit.Add(StorageSamples.NewGood());

        var created = await kit.CreateHandler().Handle(new CreateCustomerGoods(StorageSamples.CustomerId, 1, false), default);
        var transferred = await kit.TransferHandler().Handle(
            new TransferCustomerGoods([new GoodVersion(good.Id.Value, 0)], StorageSamples.OtherCustomerId),
            default);

        created.IsSuccess.Should().BeTrue();
        transferred.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Validierung_verlangt_verschiedene_Gueter_und_hoechstens_1000()
    {
        var id = Guid.NewGuid();
        var validator = new DeleteCustomerGoodsValidator();

        validator.Validate(new DeleteCustomerGoods([new GoodVersion(id, 0), new GoodVersion(id, 0)])).IsValid.Should().BeFalse();
        validator.Validate(new DeleteCustomerGoods([])).IsValid.Should().BeFalse();
        validator.Validate(new DeleteCustomerGoods([.. Enumerable.Range(0, 1001).Select(_ => new GoodVersion(Guid.NewGuid(), 0))])).IsValid.Should().BeFalse();
        validator.Validate(new DeleteCustomerGoods([new GoodVersion(id, 0)])).IsValid.Should().BeTrue();
    }
}
