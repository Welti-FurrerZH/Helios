using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Domain.Exceptions;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Domain;

/// <summary>Aggregate des WMS-Kerns (Entwurf «WMS-Kern» 3.3 bis 3.12; WR-01, WR-12, WR-13, WR-21, WR-26, WR-46, WR-51, WR-70).</summary>
public sealed class WmsEntityTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 8, 0, 0, TimeSpan.FromHours(1));
    private static readonly WmsClientId Client = WmsClientId.From(Guid.Parse("0a5e0000-0000-4000-8000-000000000c11"));
    private static readonly Guid Customer = Guid.Parse("0a5e0000-0000-4000-8000-000000000c21");
    private static readonly Guid Department = Guid.Parse("0a5e0000-0000-4000-8000-000000000c31");
    private static readonly Guid Branch = Guid.Parse("0a5e0000-0000-4000-8000-000000000c41");
    private static readonly Guid Item = Guid.Parse("0a5e0000-0000-4000-8000-000000000c51");
    private static readonly Guid UserA = Guid.Parse("0a5e0000-0000-4000-8000-000000000c61");
    private static readonly Guid UserB = Guid.Parse("0a5e0000-0000-4000-8000-000000000c62");
    private static readonly StorageLocationId BinA = StorageLocationId.From(Guid.Parse("0a5e0000-0000-4000-8000-000000000c71"));

    private static WmsClientData ClientData(int number = 4711, string abbreviation = "KD", WmsClientTexts? texts = null) => new(
        number, abbreviation, "Kunde AG", Customer, Department, Branch, null, null, null, null, "lager@example.test",
        texts ?? WmsClientTexts.Empty, "ZH", null, string.Empty);

    private static WmsItemData ItemData(bool serials = true, decimal min = 0m, decimal max = 0m, WmsClientId? client = null) => new(
        client ?? Client, "A-100", string.Empty, string.Empty, string.Empty, string.Empty, "Bürostuhl", string.Empty, null,
        null, null, null, 1, 0m, 0m, 1.2345m, 0m, 0m, 0m, min, max, 0m, 0m, string.Empty, string.Empty, string.Empty,
        false, false, false, serials, false, true);

    private static string Rule(Action act) => act.Should().Throw<BusinessRuleViolationException>().Which.Rule;

    [Fact]
    public void Lagerkunde_Pflichtfelder_WR01()
    {
        var client = WmsClient.Create(WmsClientId.New(), ClientData());
        client.Texts.ByLanguage.Keys.Should().Equal("de");
        client.IsActive.Should().BeTrue();

        Rule(() => WmsClient.Create(WmsClientId.New(), ClientData(number: 0))).Should().Be(WmsRuleNames.ClientNumberRequired);
        Rule(() => WmsClient.Create(WmsClientId.New(), ClientData(abbreviation: " "))).Should().Be(WmsRuleNames.ClientAbbreviationRequired);
        Rule(() => WmsClient.Create(WmsClientId.New(), ClientData() with { CustomerId = Guid.Empty })).Should().Be(WmsRuleNames.ClientCustomerRequired);
        WmsClient.Create(WmsClientId.New(), ClientData(abbreviation: string.Empty), legacyId: 12).Abbreviation.Should().BeEmpty("übernommene Lagerkunden dürfen ohne Kürzel bestehen");
    }

    [Fact]
    public void Texte_je_Sprache_mit_Rueckfall_Deutsch()
    {
        var texts = new WmsClientTexts(new Dictionary<string, WmsClientTextSet>
        {
            ["DE"] = new("Kunde", "Kopf", "AGB", "Fuss"),
            ["fr"] = new("Client", string.Empty, string.Empty, string.Empty),
            ["it"] = WmsClientTextSet.Empty,
        });

        var client = WmsClient.Create(WmsClientId.New(), ClientData(texts: texts));

        client.Texts.ByLanguage.Keys.Should().BeEquivalentTo("de", "fr");
        client.Texts.For("fr").DisplayName.Should().Be("Client");
        client.Texts.For("it").DisplayName.Should().Be("Kunde");
        var unknown = new WmsClientTexts(new Dictionary<string, WmsClientTextSet> { ["es"] = WmsClientTextSet.Empty });
        Rule(() => WmsClient.Create(WmsClientId.New(), ClientData(texts: unknown))).Should().Be(WmsRuleNames.ClientLanguageUnknown);
    }

    [Fact]
    public void Sparten_mit_eindeutiger_Nummer()
    {
        var client = WmsClient.Create(WmsClientId.New(), ClientData());
        var first = client.AddBranch(2, "B2", "Zweig", string.Empty);
        client.AddBranch(1, "B1", "Haupt", string.Empty);

        client.Branches.Select(branch => branch.Number).Should().Equal(1, 2);
        Rule(() => client.AddBranch(2, "X", "Doppel", string.Empty)).Should().Be(WmsRuleNames.BranchNumberExists);
        Rule(() => client.AddBranch(0, "X", "Null", string.Empty)).Should().Be(WmsRuleNames.BranchNumberRequired);
        client.RemoveBranch(first.Id);
        client.Branches.Should().ContainSingle();
    }

    [Fact]
    public void Kundenartikel_Mengen_und_Kennzeichen_WR12_WR13()
    {
        var item = WmsItem.Create(WmsItemId.New(), ItemData(min: 5m, max: 0m));
        item.Weight.Should().Be(1.2345m);

        Rule(() => WmsItem.Create(WmsItemId.New(), ItemData(min: 5m, max: 4m))).Should().Be(WmsRuleNames.ItemMaxBelowMin);
        Rule(() => item.Update(ItemData(serials: false), hasSerialsOrStock: true)).Should().Be(WmsRuleNames.ItemSerialFlagLocked);
        Rule(() => item.Update(ItemData(client: WmsClientId.New()), hasSerialsOrStock: false)).Should().Be(WmsRuleNames.ItemWrongClient);

        item.Update(ItemData(serials: false), hasSerialsOrStock: false);
        item.HasSerialNumbers.Should().BeFalse();
    }

    [Fact]
    public void Uebersetzungen_als_Json_Objekt()
    {
        WmsTranslations.Normalize(" {} ").Should().BeNull();
        WmsTranslations.Pick("{\"fr\":{\"Name\":\"Chaise\"}}", "fr", "Name", "Stuhl").Should().Be("Chaise");
        WmsTranslations.Pick("{\"fr\":{\"Name\":\"Chaise\"}}", "it", "Name", "Stuhl").Should().Be("Stuhl");
        Rule(() => WmsTranslations.Normalize("[1,2]")).Should().Be(WmsRuleNames.ValueInvalid);
        Rule(() => WmsTranslations.Normalize("{kaputt")).Should().Be(WmsRuleNames.ValueInvalid);
    }

    private static SerialTransition Transition(WmsBookingKind kind, SerialState next, StorageLocationId? location = null) =>
        new(kind, next, location, 1m, Guid.NewGuid(), null, null, null, null, string.Empty, string.Empty);

    [Fact]
    public void Seriennummer_Lebenslauf_mit_Journal_WR21_WR26()
    {
        var serial = SerialNumber.Register(SerialNumberId.New(), DataOrigin.Wms, SerialKind.Serial, "  SN-1 ", Item, Client);
        serial.Number.Should().Be("SN-1");
        serial.State.Should().Be(SerialState.Captured);

        serial.Apply(Transition(WmsBookingKind.Store, SerialState.InStock, BinA), Now, "Lager");
        serial.LocationId.Should().Be(BinA);
        serial.IsInStock.Should().BeTrue();

        serial.Apply(Transition(WmsBookingKind.RelocateOut, SerialState.InTransit), Now.AddMinutes(1), "Lager");
        serial.LocationId.Should().BeNull();

        var entry = serial.Apply(Transition(WmsBookingKind.Store, SerialState.InStock, BinA), Now.AddMinutes(2), "Lager");
        entry.Move.Should().Be(SerialMove.Inbound);
        entry.State.Should().Be(SerialState.InStock);
        entry.Quantity.Should().Be(1m);
        entry.CreatedAt.Should().Be(Now.AddMinutes(2));
        entry.CreatedByName.Should().Be("Lager");
        serial.JournalEntries.Should().HaveCount(3);
    }

    [Fact]
    public void Seriennummer_Regeln_der_Domaene()
    {
        Rule(() => SerialNumber.Register(SerialNumberId.New(), DataOrigin.Wms, SerialKind.Serial, "A B", Item, Client)).Should().Be(WmsRuleNames.SerialNumberSpace);
        Rule(() => SerialNumber.Register(SerialNumberId.New(), DataOrigin.Wms, SerialKind.Serial, "SN", Item, null)).Should().Be(WmsRuleNames.SerialClientRequired);

        var serial = SerialNumber.Register(SerialNumberId.New(), DataOrigin.Wms, SerialKind.Serial, "SN-2", Item, Client);
        Rule(() => serial.Apply(Transition(WmsBookingKind.Store, SerialState.InStock), Now, "x")).Should().Be(WmsRuleNames.SerialLocationRequired);
        Rule(() => serial.Apply(Transition(WmsBookingKind.IssueForOrder, SerialState.Issued), Now, "x")).Should().Be(WmsRuleNames.SerialState);
        serial.State.Should().Be(SerialState.Captured, "ein abgelehnter Übergang ändert nichts");
        serial.Apply(Transition(WmsBookingKind.Register, SerialState.Captured), Now, "x").Move.Should().Be(SerialMove.Captured);
        serial.JournalEntries.Should().ContainSingle();
    }

    [Fact]
    public void Verkauf_nur_ERP_aus_bei_Kunde()
    {
        var wms = SerialNumber.Import(SerialNumberId.New(), new SerialImportData(DataOrigin.Wms, SerialKind.Serial, "W-1", Item, Client, SerialState.Issued, null, null, null, false, 1));
        Rule(() => wms.Apply(Transition(WmsBookingKind.IssueForOrder, SerialState.Sold), Now, "x")).Should().Be(WmsRuleNames.SerialState);

        var erp = SerialNumber.Import(SerialNumberId.New(), new SerialImportData(DataOrigin.Erp, SerialKind.Serial, "E-1", Item, null, SerialState.Issued, null, null, null, false, 2));
        var entry = erp.Apply(Transition(WmsBookingKind.IssueForOrder, SerialState.Sold), Now, "x");
        erp.State.Should().Be(SerialState.Sold);
        entry.Move.Should().Be(SerialMove.Outbound);
    }

    [Fact]
    public void Artikelcode_schreibt_nur_Journal()
    {
        var code = SerialNumber.Register(SerialNumberId.New(), DataOrigin.Wms, SerialKind.ItemCode, "A-100", Item, Client);

        var entry = code.Apply(Transition(WmsBookingKind.Store, SerialState.InStock, BinA) with { Quantity = 25m }, Now, "x");

        code.State.Should().Be(SerialState.Captured);
        entry.Quantity.Should().Be(25m);
        entry.Move.Should().Be(SerialMove.Inbound);
    }

    [Fact]
    public void Umlagerung_schliesst_mit_der_Restmenge_WR46()
    {
        var relocation = WmsRelocation.Start(WmsRelocationId.New(), Guid.NewGuid(), Item, null, 5m, BinA, Now, UserA);

        relocation.Close(3m, Guid.NewGuid(), Now).Should().Be(3m);
        relocation.State.Should().Be(WmsRelocationState.Open);
        relocation.Close(4m, Guid.NewGuid(), Now).Should().Be(2m);
        relocation.State.Should().Be(WmsRelocationState.Closed);
        Rule(() => relocation.Close(1m, Guid.NewGuid(), Now)).Should().Be(WmsRuleNames.RelocationClosed);
    }

    private static (WmsOrder Order, Guid Task) Order()
    {
        var order = WmsOrder.Create(WmsOrderId.New(), Guid.NewGuid(), Client, null, WmsOrderSource.Mask, null);
        var task = Guid.NewGuid();
        order.AddTask(task);
        order.AddLine(task, new WmsLineInput(WmsItemId.New(), 2m, WmsLineTypes.Issue, string.Empty, 0m, null));
        order.AddLine(task, new WmsLineInput(WmsItemId.New(), 1m, WmsLineTypes.Issue, string.Empty, 0m, null));
        order.AddLine(task, new WmsLineInput(WmsItemId.New(), 3m, WmsLineTypes.Receipt, string.Empty, 0m, null));
        return (order, task);
    }

    [Fact]
    public void Sperre_und_Abbruch_einer_Etappe_WR51()
    {
        var (order, task) = Order();
        order.LinesOf(task, WmsDirection.Issue).Select(line => line.Sequence).Should().Equal(1, 2);

        order.Lock(task, UserA, WmsDirection.Issue, Now, isAdministrator: false);
        order.GetTask(task).LockedByUserId.Should().Be(UserA);
        order.LinesOf(task, WmsDirection.Issue).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.InProgress);
        order.LinesOf(task, WmsDirection.Receipt).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Open);

        Rule(() => order.Lock(task, UserB, WmsDirection.Issue, Now, isAdministrator: true)).Should().Be(WmsRuleNames.TaskLocked);
        Rule(() => order.Release(task, UserB, WmsDirection.Issue, isAdministrator: false)).Should().Be(WmsRuleNames.TaskLocked);

        order.Release(task, UserB, WmsDirection.Issue, isAdministrator: true);
        order.GetTask(task).LockedByUserId.Should().BeNull();
        order.LinesOf(task, WmsDirection.Issue).Should().OnlyContain(line => line.ProcessingState == WmsProcessingState.Open);
    }

    [Fact]
    public void Abschluss_einer_Richtung_und_keine_Sperre_ohne_offene_Zeilen()
    {
        var (order, task) = Order();
        order.Lock(task, UserA, WmsDirection.Issue, Now, isAdministrator: false);
        var first = order.LinesOf(task, WmsDirection.Issue)[0];
        order.RecordDelivery(first.Id, 2m);

        order.CompleteDirection(task, WmsDirection.Issue);

        order.GetTask(task).LockedByUserId.Should().BeNull();
        first.DeliveredQuantity.Should().Be(2m);
        Rule(() => order.Lock(task, UserA, WmsDirection.Issue, Now, isAdministrator: false)).Should().Be(WmsRuleNames.TaskCompleted);
        Rule(() => order.UpdateLine(first.Id, new WmsLineInput(first.ItemId, 5m, WmsLineTypes.Issue, string.Empty, 0m, null))).Should().Be(WmsRuleNames.LineNotChangeable);
        Rule(() => order.AddTask(task)).Should().Be(WmsRuleNames.TaskExists);
    }

    [Fact]
    public void Preismodell_Preise_nie_negativ_einer_je_Schluessel_WR70()
    {
        var model = WmsPriceModel.Create(WmsPriceModelId.New(), Client, "Standard");
        var step = model.AddStep(WmsPriceStepId.New(), 1, "Kommissionieren", 1);
        model.AddStepGroup(1, step.Id, null, "Auslagern");
        var category = WmsItemCategoryId.New();
        var distance = WmsPriceDistanceId.New();

        model.SetPrice(category, distance, step.Id, 10m);
        model.SetPrice(category, distance, step.Id, 12.5m);

        model.Prices.Should().ContainSingle().Which.Price.Should().Be(12.5m);
        Rule(() => model.SetPrice(category, distance, step.Id, -1m)).Should().Be(WmsRuleNames.PriceNegative);
        Rule(() => model.SetPrice(category, distance, WmsPriceStepId.New(), 1m)).Should().Be(WmsRuleNames.PriceStepUnknown);

        model.RemoveStep(step.Id);
        model.Prices.Should().BeEmpty();
        model.StepGroups.Should().BeEmpty();
    }

    [Fact]
    public void Distanz_km_von_hoechstens_km_bis()
    {
        var distance = WmsPriceDistance.Create(WmsPriceDistanceId.New(), Client, "Stadt", 0m, 10m, true);
        distance.KmTo.Should().Be(10m);

        Rule(() => distance.Update("Stadt", 11m, 10m, true)).Should().Be(WmsRuleNames.DistanceRangeInvalid);
    }

    [Fact]
    public void Lauf_der_Historie_ersetzt_Summen_und_Zeilen()
    {
        var line = new WmsStockHistoryLineData(Item, BinA, "H1-00-R01-01-00", "A-100", "Bürostuhl", 3m);
        var run = WmsStockHistoryRun.Create(WmsStockHistoryRunId.New(), Client, new DateOnly(2026, 11, 30), 1m, 3m, 1, [line]);

        run.Replace(2m, 5m, 2, [line, line with { LocationId = null, LocationCode = string.Empty, Quantity = 2m }]);

        run.Pallets.Should().Be(2m);
        run.Lines.Should().HaveCount(2);
        run.Lines[1].LocationId.Should().BeNull();
        Rule(() => run.Replace(0m, 0m, -1, [])).Should().Be(WmsRuleNames.HistoryLineInvalid);
    }

    [Fact]
    public void Altschluessel_nur_fuer_bekannte_Entitaeten()
    {
        var key = WmsLegacyKey.Create(" Location ", 7, Guid.NewGuid());
        key.Entity.Should().Be(WmsLegacyEntities.Location);

        Rule(() => WmsLegacyKey.Create("kunde", 7, Guid.NewGuid())).Should().Be(WmsRuleNames.LegacyEntityUnknown);
    }

    [Fact]
    public void Benutzer_Einstellung_Auftragsgruppe()
    {
        var setting = WmsUserSetting.Create(Guid.NewGuid(), UserA, " IET ");
        setting.OrderGroup.Should().Be("IET");
        Rule(() => setting.SetOrderGroup(new string('G', 101))).Should().Be(WmsRuleNames.TextTooLong);
    }

    [Fact]
    public void Datei_mit_Pruefsumme_nie_leer()
    {
        var file = WmsFile.Create(WmsFileId.New(), [1, 2, 3], "image/png");
        file.SizeBytes.Should().Be(3);
        file.Sha256.Should().HaveLength(64);

        Rule(() => WmsFile.Create(WmsFileId.New(), [], "image/png")).Should().Be(WmsRuleNames.FileEmpty);
    }

    [Fact]
    public void Buchungsvorgang_haelt_das_Ergebnis()
    {
        var booking = WmsBooking.Record(Guid.NewGuid(), Guid.NewGuid(), WmsBookingKind.Store, Client, null, UserA, 2, Now, 3, "{\"lines\":3}");

        booking.ResultJson.Should().Be("{\"lines\":3}");
        booking.LineCount.Should().Be(3);
    }
}
