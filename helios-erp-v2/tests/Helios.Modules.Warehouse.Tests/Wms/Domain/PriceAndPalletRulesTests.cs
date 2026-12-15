using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Domain;

/// <summary>Preise, Schrittkosten und die zwei Zählweisen der Paletten (WR-71, WR-72, WR-80 bis WR-82; Beispiel 4.8).</summary>
public sealed class PriceAndPalletRulesTests
{
    private static readonly Guid Category = Guid.Parse("0a5e0000-0000-4000-8000-00000000c001");
    private static readonly Guid Near = Guid.Parse("0a5e0000-0000-4000-8000-00000000d001");
    private static readonly Guid Far = Guid.Parse("0a5e0000-0000-4000-8000-00000000d002");
    private static readonly Guid Pick = Guid.Parse("0a5e0000-0000-4000-8000-00000000e001");
    private static readonly Guid Load = Guid.Parse("0a5e0000-0000-4000-8000-00000000e002");
    private static readonly Guid Drive = Guid.Parse("0a5e0000-0000-4000-8000-00000000e003");
    private static readonly Guid TaskA = Guid.Parse("0a5e0000-0000-4000-8000-00000000f001");

    private static readonly Guid X = Guid.Parse("0a5e0000-0000-4000-8000-0000000000b1");
    private static readonly Guid Y = Guid.Parse("0a5e0000-0000-4000-8000-0000000000b2");
    private static readonly Guid Z = Guid.Parse("0a5e0000-0000-4000-8000-0000000000b3");
    private static readonly Guid W = Guid.Parse("0a5e0000-0000-4000-8000-0000000000b4");
    private static readonly Guid V = Guid.Parse("0a5e0000-0000-4000-8000-0000000000b5");
    private static readonly Guid Bin1 = Guid.Parse("0a5e0000-0000-4000-8000-000000000f01");
    private static readonly Guid Bin2 = Guid.Parse("0a5e0000-0000-4000-8000-000000000f02");
    private static readonly Guid Bin3 = Guid.Parse("0a5e0000-0000-4000-8000-000000000f03");

    private static readonly DateOnly Day = new(2026, 11, 30);

    private static PriceModelFacts Model() => new(
        [new PriceDistanceFact(Far, 50m), new PriceDistanceFact(Near, 0m)],
        [new PriceStepGroupFact(1, Pick), new PriceStepGroupFact(1, Load), new PriceStepGroupFact(1, Drive), new PriceStepGroupFact(2, Load)],
        [
            new PriceEntryFact(Category, Near, Pick, 10m),
            new PriceEntryFact(Category, Near, Load, 5.5m),
            new PriceEntryFact(Category, Far, Pick, 20m),
            new PriceEntryFact(Category, Far, Load, 7m),
            new PriceEntryFact(Category, Far, Drive, 30m),
        ]);

    [Fact]
    public void Preis_ist_die_Summe_der_Stufen_fehlender_Preis_zaehlt_0()
    {
        // Distanz Near (kleinstes km von): Pick 10 + Load 5.50 + Drive fehlt (0).
        WmsPriceRules.Price(new PriceFacts(Category, 1, null, Model())).Should().Be(15.5m);
        WmsPriceRules.Price(new PriceFacts(Category, 2, null, Model())).Should().Be(5.5m);
        WmsPriceRules.Price(new PriceFacts(Category, 9, null, Model())).Should().Be(0m, "Auftragsart ohne Stufen");
        WmsPriceRules.Price(new PriceFacts(null, 1, null, Model())).Should().Be(0m, "ohne Kategorie kein Preis");
    }

    [Fact]
    public void Distanz_des_Lagerkunden_sonst_die_kleinste_F_WK_28()
    {
        WmsPriceRules.Price(new PriceFacts(Category, 1, Far, Model())).Should().Be(57m);
        WmsPriceRules.Distance(null, Model().Distances).Should().Be(Near);
        WmsPriceRules.Distance(Guid.Empty, Model().Distances).Should().Be(Near);
        WmsPriceRules.Distance(null, []).Should().BeNull();
    }

    [Fact]
    public void Schrittkosten_Preis_mal_groessere_Menge_je_Etappe_und_Stufe()
    {
        var lines = new[]
        {
            new StepCostLineFact(TaskA, Guid.NewGuid(), Category, 1, 2m, 3m),
            new StepCostLineFact(TaskA, Guid.NewGuid(), Category, 2, 4m, 1m),
        };

        var rows = WmsPriceRules.StepCost(lines, Model(), null);

        rows.Should().Equal(
            new StepCostRow(TaskA, Pick, 30m),
            new StepCostRow(TaskA, Load, 16.5m + 22m),
            new StepCostRow(TaskA, Drive, 0m));
    }

    private static List<SerialPalletFact> Example48()
    {
        var facts = new List<SerialPalletFact>();
        void Serials(Guid item, Guid? bin, SerialState state, int count, bool accessories = false)
        {
            for (var i = 0; i < count; i++)
            {
                facts.Add(new SerialPalletFact(item, bin, accessories, true, state, 0m));
            }
        }

        Serials(X, Bin1, SerialState.InStock, 3);
        Serials(X, Bin1, SerialState.InStockReturned, 2);
        Serials(Y, Bin1, SerialState.InStock, 1);
        Serials(X, Bin2, SerialState.InStock, 4);
        facts.Add(new SerialPalletFact(Z, Bin2, false, false, null, 250m));
        Serials(W, Bin3, SerialState.InStockReturned, 2);
        Serials(V, Bin3, SerialState.InStock, 6, accessories: true);
        return facts;
    }

    [Fact]
    public void Paletten_Seriennummern_Beispiel_4_8()
    {
        PalletCount.OfSerials(Example48()).Should().Be(new PalletTotals(4, 9m, 2));
    }

    [Fact]
    public void Seriennummern_ohne_Fach_zaehlen_nur_in_der_Menge()
    {
        var facts = Example48();
        facts.AddRange(Enumerable.Range(0, 3).Select(_ => new SerialPalletFact(X, null, false, true, SerialState.InStock, 0m)));

        PalletCount.OfSerials(facts).Should().Be(new PalletTotals(4, 12m, 2));
        PalletCount.OfSerials(facts.Where(fact => fact.LocationId is null).ToList()).Should().Be(new PalletTotals(0, 3m, 0));
    }

    [Fact]
    public void Mengenartikel_eine_Gruppe_solange_Bestand_zwei_Artikel_im_Fach_zwei_Paletten()
    {
        PalletCount.OfSerials([
            new SerialPalletFact(Z, Bin2, false, false, null, 250m),
            new SerialPalletFact(Z, Bin1, false, false, null, 3m),
            new SerialPalletFact(Y, Bin2, false, false, null, 0m),
        ]).Should().Be(new PalletTotals(1, 1m, 1));

        PalletCount.OfSerials([
            new SerialPalletFact(X, Bin1, false, true, SerialState.InStock, 0m),
            new SerialPalletFact(Y, Bin1, false, true, SerialState.InStock, 0m),
        ]).Should().Be(new PalletTotals(2, 2m, 1));
    }

    [Fact]
    public void Detailzeilen_je_Artikel_und_Fach()
    {
        PalletCount.Groups(Example48()).Should().Equal(
            new PalletGroup(X, Bin1, 3m),
            new PalletGroup(Y, Bin1, 1m),
            new PalletGroup(X, Bin2, 4m),
            new PalletGroup(Z, Bin2, 1m));
    }

    private static List<JournalPalletFact> Journal48() =>
    [
        new(X, false, StockMovementKind.Inbound, null, Bin1, 5m, Day),
        new(Y, false, StockMovementKind.Inbound, null, Bin1, 1m, Day),
        new(X, false, StockMovementKind.Inbound, null, Bin2, 4m, Day),
        new(Z, false, StockMovementKind.Inbound, null, Bin2, 250m, Day),
        new(W, false, StockMovementKind.Inbound, null, Bin3, 2m, Day),
        new(V, true, StockMovementKind.Inbound, null, Bin3, 6m, Day),
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Paletten_Lagerjournal_Beispiel_4_8(bool atBothBins)
    {
        PalletCount.OfJournal(Journal48(), Day, atBothBins).Should().Be(5);
    }

    [Fact]
    public void Umlagerung_wie_Original_nur_am_Ziel_Berichtigung_an_beiden_Faechern()
    {
        var movements = new List<JournalPalletFact>
        {
            new(X, false, StockMovementKind.Inbound, null, Bin1, 1m, Day),
            new(X, false, StockMovementKind.Transfer, Bin1, Bin2, 1m, Day),
        };

        PalletCount.OfJournal(movements, Day).Should().Be(2, "Vorgabe false wie das Original");
        PalletCount.OfJournal(movements, Day, relocationAtBothBins: true).Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Umlagerung_ohne_Ziel_mindert_die_Quelle(bool atBothBins)
    {
        var movements = new List<JournalPalletFact>
        {
            new(X, false, StockMovementKind.Inbound, null, Bin1, 1m, Day),
            new(X, false, StockMovementKind.Transfer, Bin1, null, 1m, Day),
        };

        PalletCount.OfJournal(movements, Day, atBothBins).Should().Be(0);
    }

    [Fact]
    public void Saldo_0_und_negativ_Valuta_danach_Zubehoer_und_Ort_kein_Fach_zaehlen_nicht()
    {
        var movements = new List<JournalPalletFact>
        {
            new(X, false, StockMovementKind.Inbound, null, Bin1, 2m, Day),
            new(X, false, StockMovementKind.Outbound, Bin1, null, 2m, Day),
            new(Y, false, StockMovementKind.Outbound, Bin2, null, 1m, Day),
            new(Z, false, StockMovementKind.Inbound, null, Bin3, 1m, Day.AddDays(1)),
            new(V, true, StockMovementKind.Inbound, null, Bin3, 1m, Day),
            new(W, false, StockMovementKind.Inbound, null, null, 1m, Day),
        };

        PalletCount.OfJournal(movements, Day).Should().Be(0);
        PalletCount.OfJournal(movements, Day.AddDays(1)).Should().Be(1);
    }
}
