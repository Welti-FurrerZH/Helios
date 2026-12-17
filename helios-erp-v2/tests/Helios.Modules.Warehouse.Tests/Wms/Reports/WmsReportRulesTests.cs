#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Reports;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Domain.Wms.Rules;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Tests.Wms.Reports;

/// <summary>Reine Regeln der Listen (Entwurf «WMS-Masken» 4.12; WR-M80 bis WR-M96, FW-17, FW-21).</summary>
public sealed class WmsReportRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 16);

    [Theory]
    [InlineData(200, 50, 25)]
    [InlineData(3, 1, 33.33)]
    [InlineData(3, 2, 66.67)]
    [InlineData(8, 1, 12.5)]
    public void Lagerumschlag_ist_Auslagerungen_durch_Bestand_mal_100_mit_zwei_Stellen(decimal stock, decimal issued, decimal expected) =>
        WmsReportRules.Turnover(stock, issued).Should().Be(expected);

    [Fact]
    public void Lagerumschlag_ohne_Bestand_ist_leer_statt_Division_durch_0()
    {
        WmsReportRules.Turnover(0m, 5m).Should().BeNull("FW-17: das Original teilte durch 0");
        WmsReportRules.NoTurnover.Should().Be("–");
    }

    [Theory]
    [InlineData(0, 1, false)]
    [InlineData(1, 1, true)]
    [InlineData(2, 1, false)]
    [InlineData(3, 2, true)]
    [InlineData(2, 7, true)]
    [InlineData(0, 7, true)]
    public void Offene_Umlagerung_bei_ungerader_Zahl_oder_Zustand_Umlagerung(int entries, int status, bool open) =>
        WmsReportRules.HasOpenRelocation(entries, status).Should().Be(open);

    [Theory]
    [InlineData(SerialMove.Inbound, SerialState.InStock, WmsFlowClass.Receipt)]
    [InlineData(SerialMove.Inbound, SerialState.InStockReturned, WmsFlowClass.Receipt)]
    [InlineData(SerialMove.Inbound, SerialState.InTransit, WmsFlowClass.None)]
    [InlineData(SerialMove.Outbound, SerialState.Issued, WmsFlowClass.Issue)]
    [InlineData(SerialMove.Outbound, SerialState.Disposed, WmsFlowClass.Disposal)]
    [InlineData(SerialMove.Outbound, SerialState.InTransit, WmsFlowClass.None)]
    [InlineData(SerialMove.Relocation, SerialState.InStock, WmsFlowClass.LegacyRelocation)]
    [InlineData(SerialMove.Captured, SerialState.Captured, WmsFlowClass.None)]
    public void Uebernommene_Journalzeilen_wie_die_Prozeduren_des_Originals(SerialMove move, SerialState state, WmsFlowClass expected) =>
        WmsReportRules.ClassifySerialJournal(move, state, null).Should().Be(expected);

    [Theory]
    [InlineData(WmsBookingKind.Store, WmsFlowClass.Receipt)]
    [InlineData(WmsBookingKind.ReceiveForOrder, WmsFlowClass.Receipt)]
    [InlineData(WmsBookingKind.IssueForOrder, WmsFlowClass.Issue)]
    [InlineData(WmsBookingKind.Dispose, WmsFlowClass.Disposal)]
    [InlineData(WmsBookingKind.RelocateOut, WmsFlowClass.RelocationOut)]
    [InlineData(WmsBookingKind.RelocateIn, WmsFlowClass.RelocationIn)]
    [InlineData(WmsBookingKind.Relocate, WmsFlowClass.None)]
    [InlineData(WmsBookingKind.Register, WmsFlowClass.None)]
    public void Helios_Buchungen_nach_ihrer_Art(WmsBookingKind kind, WmsFlowClass expected)
    {
        // Die Umlagerung in zwei Schritten schreibt «Ausgang» mit Zustand 7 und «Eingang» mit Zustand 1: ohne die Art der
        // Buchung wäre der Eingang eine Einlagerung.
        WmsReportRules.ClassifySerialJournal(SerialMove.Inbound, SerialState.InStock, kind).Should().Be(expected);
    }

    [Fact]
    public void Angleichung_an_den_Bestand_ist_eine_Korrektur_nur_im_Bestand()
    {
        // Nachzug WN (C-097, Q-WK-8): Art 9 schreibt «Eingang» mit Zustand 1 und «Ausgang» mit Zustand 4; das ist weder
        // Einlagerung noch Entsorgung, ändert aber den Bestand.
        var receipt = WmsReportRules.ClassifySerialJournal(SerialMove.Inbound, SerialState.InStock, WmsBookingKind.AlignStock);
        var removal = WmsReportRules.ClassifySerialJournal(SerialMove.Outbound, SerialState.Disposed, WmsBookingKind.AlignStock);

        receipt.Should().Be(WmsFlowClass.CorrectionIn);
        removal.Should().Be(WmsFlowClass.CorrectionOut);
        WmsReportRules.SerialStockDelta(receipt).Should().Be(1);
        WmsReportRules.SerialStockDelta(removal).Should().Be(-1);
    }

    [Fact]
    public void Umlagerungen_aendern_den_Bestand_je_Kundenartikel_nicht()
    {
        // Das Original zählt Bewegung 3 nicht; ein Stück in offener Umlagerung (nur «Ausgang», Zustand 7) bleibt im Bestand.
        WmsReportRules.SerialStockDelta(WmsFlowClass.RelocationOut).Should().Be(0);
        WmsReportRules.SerialStockDelta(WmsFlowClass.RelocationIn).Should().Be(0);
        WmsReportRules.SerialStockDelta(WmsFlowClass.LegacyRelocation).Should().Be(0);
        WmsReportRules.MovementStockDelta(StockMovementKind.Outbound, 5m, WmsFlowClass.RelocationOut).Should().Be(0m);
        WmsReportRules.MovementStockDelta(StockMovementKind.Inbound, 5m, WmsFlowClass.RelocationIn).Should().Be(0m);
    }

    [Fact]
    public void Bewegungen_der_Mengenartikel_mit_und_ohne_WMS_Buchung()
    {
        WmsReportRules.ClassifyMovement(StockMovementKind.Inbound, null, false, false).Should().Be(WmsFlowClass.Receipt);
        WmsReportRules.ClassifyMovement(StockMovementKind.Outbound, null, false, false).Should().Be(WmsFlowClass.Issue);
        WmsReportRules.ClassifyMovement(StockMovementKind.Outbound, null, true, false).Should().Be(WmsFlowClass.RelocationOut, "übernommene einseitige Umlagerung (A-WK-05)");
        WmsReportRules.ClassifyMovement(StockMovementKind.Inbound, null, false, true).Should().Be(WmsFlowClass.RelocationIn);
        WmsReportRules.ClassifyMovement(StockMovementKind.Transfer, null, false, false).Should().Be(WmsFlowClass.None);
        WmsReportRules.ClassifyMovement(StockMovementKind.Outbound, WmsBookingKind.Dispose, false, false).Should().Be(WmsFlowClass.Disposal);
        WmsReportRules.ClassifyMovement(StockMovementKind.Inbound, null, false, false, inventoryCorrection: true).Should().Be(WmsFlowClass.CorrectionIn, "Inventur (Herkunft 3) ist keine Einlagerung");
        WmsReportRules.ClassifyMovement(StockMovementKind.Outbound, null, false, false, inventoryCorrection: true).Should().Be(WmsFlowClass.CorrectionOut);
        WmsReportRules.MovementStockDelta(StockMovementKind.Outbound, 4m, WmsFlowClass.CorrectionOut).Should().Be(-4m);
        WmsReportRules.MovementStockDelta(StockMovementKind.Outbound, 4m).Should().Be(-4m);
        WmsReportRules.MovementStockDelta(StockMovementKind.Transfer, 4m).Should().Be(0m);
    }

    [Fact]
    public void Filter_verlangt_den_Lagerkunden_ausser_L15_mit_alle()
    {
        var detail = WmsReportCatalog.Get(WmsReportKind.PalletsDetail);
        var bins = WmsReportCatalog.Get(WmsReportKind.BinInformation);
        var empty = new WmsReportFilter(null, true, null, null, null, null, null, null);

        Rule(WmsReportRules.ValidateFilter(detail, empty, Today)).Should().Be(WmsReportRuleNames.ClientRequired);
        var all = WmsReportRules.ValidateFilter(bins, empty, Today);
        all.IsSuccess.Should().BeTrue();
        all.Value.AllClients.Should().BeTrue();
        all.Value.ClientId.Should().BeNull();
    }

    [Fact]
    public void Filter_Stichtag_nicht_nach_heute_und_Zeitraum_von_vor_bis()
    {
        var atDate = WmsReportCatalog.Get(WmsReportKind.ItemCountAtDate);
        var period = WmsReportCatalog.Get(WmsReportKind.ItemsIssued);
        var client = ReportTestData.Client();

        Rule(WmsReportRules.ValidateFilter(atDate, client, Today)).Should().Be(WmsReportRuleNames.PeriodInvalid);
        Rule(WmsReportRules.ValidateFilter(atDate, client with { Date = Today.AddDays(1) }, Today)).Should().Be(WmsReportRuleNames.DateInFuture);
        WmsReportRules.ValidateFilter(atDate, client with { Date = Today }, Today).IsSuccess.Should().BeTrue();
        Rule(WmsReportRules.ValidateFilter(period, client with { From = Today }, Today)).Should().Be(WmsReportRuleNames.PeriodInvalid);
        Rule(WmsReportRules.ValidateFilter(period, client with { From = Today, To = Today.AddDays(-1) }, Today)).Should().Be(WmsReportRuleNames.PeriodInvalid);
        WmsReportRules.ValidateFilter(period, client with { From = Today, To = Today }, Today).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Filter_leert_fremde_Felder_und_setzt_die_Anzeige_alle()
    {
        var status = WmsReportCatalog.Get(WmsReportKind.SerialStatus);
        var filter = ReportTestData.Client() with { Date = Today, From = Today, To = Today, OrderNumber = 123456, DistanceId = Guid.NewGuid() };

        var result = WmsReportRules.ValidateFilter(status, filter, Today);

        result.Value.Should().Be(new WmsReportFilter(ReportTestData.ClientK, false, null, null, null, 123456, WmsSerialOrderFilter.All, null));
        Rule(WmsReportRules.ValidateFilter(status, filter with { OrderNumber = -4 }, Today)).Should().Be(WmsReportRuleNames.PeriodInvalid);
    }

    [Fact]
    public void Dateiname_aus_Mappe_Lagerkunde_und_Datum()
    {
        WmsReportRules.FileName(WmsReportCatalog.Get(WmsReportKind.PalletsDetail), 4711, Today).Should().Be("Anzahl-Paletten-Detail_4711_20261216.xlsx");
        WmsReportRules.FileName(WmsReportCatalog.Get(WmsReportKind.BinInformation), null, Today).Should().Be("Lagerplatz-Information_alle_20261216.xlsx");
    }

    [Fact]
    public void Meldung_zu_vieler_Zeilen_nennt_die_Grenze_in_Schweizer_Schreibweise()
    {
        var error = WmsReportRules.TooManyRows(100_000);

        error.Should().BeOfType<BusinessRuleError>();
        error.Message.Should().Contain("100'000").And.Contain("Bitte Filter einschränken");
        RuleOf(error).Should().Be(WmsReportRuleNames.TooManyRows);
    }

    [Fact]
    public void Tag_beginnt_in_Zuerich_und_beachtet_die_Sommerzeit()
    {
        var zone = new Rental.Integration.RentTestClock().SwissTimeZone;

        WmsReportRules.DayStart(new DateOnly(2026, 1, 10), zone).Should().Be(new DateTimeOffset(2026, 1, 9, 23, 0, 0, TimeSpan.Zero));
        WmsReportRules.DayStart(new DateOnly(2026, 7, 10), zone).Should().Be(new DateTimeOffset(2026, 7, 9, 22, 0, 0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData(20263031234L, "202.63.03.1234")]
    [InlineData(2261104003L, "226.11.04.003")]
    [InlineData(2026303L, "202.63.03")]
    [InlineData(555L, "555")]
    [InlineData(0L, "")]
    public void Dossier_Nr_wie_formatDossierNumber(long number, string expected) =>
        WmsReportRules.DossierNumber(number).Should().Be(expected);

    [Fact]
    public void Auftragsnummer_im_Filter_und_in_den_Listen_als_Text()
    {
        WmsReportRules.OrderNumber(15000123).Should().Be("150-00123");
        WmsReportRules.OrderNumber(0).Should().BeEmpty();
        WmsReportRules.FilterText(ReportTestData.Client() with { OrderNumber = 15000123 }).Should().Be("Filter: Auftrag 150-00123");
    }

    [Fact]
    public void Meldung_zu_vieler_Etappen_nennt_die_Grenze()
    {
        var error = WmsReportRules.TooManyTasks(2_000);

        error.Message.Should().Contain("2'000").And.Contain("Etappen").And.Contain("Bitte Filter einschränken");
        RuleOf(error).Should().Be(WmsReportRuleNames.TooManyRows);
    }

    [Fact]
    public void Masse_und_Auftrag_der_Etappe()
    {
        WmsReportRules.Dimensions(40m, 120m, 75.5m).Should().Be("40/120/75.5");
        WmsReportRules.OrderTask(123456, 2).Should().Be("1-23456-M2", "Format der Buchungstexte «150-00123-M2» (R-L27)");
        WmsReportRules.MoveText(SerialMove.Relocation).Should().Be("Umlagerung");
    }

    [Fact]
    public void Mengen_je_Prozessschritt_nur_mit_Preiszeile_und_groesser_von_bestellt_und_geliefert()
    {
        var task = Guid.NewGuid();
        var (stepA, stepB, stepIssue) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (chair, table) = (Guid.NewGuid(), Guid.NewGuid());
        var (city, region) = (Guid.NewGuid(), Guid.NewGuid());
        var model = new PriceModelFacts(
            [new PriceDistanceFact(region, 10m), new PriceDistanceFact(city, 0m)],
            [new PriceStepGroupFact(2, stepA), new PriceStepGroupFact(2, stepB), new PriceStepGroupFact(1, stepIssue)],
            [new PriceEntryFact(chair, city, stepA, 5m), new PriceEntryFact(chair, city, stepB, 2m), new PriceEntryFact(table, city, stepA, 9m), new PriceEntryFact(chair, region, stepIssue, 3m)]);
        IReadOnlyList<StepCostLineFact> lines =
        [
            new(task, Guid.NewGuid(), chair, 2, 3m, 5m),
            new(task, Guid.NewGuid(), table, 2, 4m, 0m),
            new(task, Guid.NewGuid(), null, 2, 9m, 0m),
            new(task, Guid.NewGuid(), chair, 1, 7m, 0m),
        ];

        var quantities = WmsReportRules.StepQuantities(lines, model, null);

        quantities.Should().BeEquivalentTo(new Dictionary<(Guid, Guid), decimal>
        {
            [(task, stepA)] = 9m,
            [(task, stepB)] = 5m,
        }, "Distanz ohne Vorgabe = kleinstes «Km von» (Stadt); ohne Preis bei dieser Distanz keine Menge (Auslagern nur Region)");
        WmsReportRules.StepQuantities(lines, model, region).Should().BeEquivalentTo(new Dictionary<(Guid, Guid), decimal> { [(task, stepIssue)] = 7m });
    }

    private static string? Rule(FluentResults.Result<WmsReportFilter> result) =>
        result.IsFailed ? RuleOf(result.Errors.Single()) : null;

    internal static string? RuleOf(FluentResults.IError error) =>
        error is BusinessRuleError rule && rule.Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var name) ? name as string : null;
}
#endif
