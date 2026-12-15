using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.DeskBookings;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Tests.Wms.DeskBookings;

/// <summary>Regeln je Zeile der Handbuchung (Entwurf «WMS-Kern» 4.11; WR-91, WR-92, WR-94).</summary>
public sealed class WmsDeskLineRulesTests
{
    private static readonly WmsDeskLocationFacts BinA = Bin("ZH-1-A-01");
    private static readonly WmsDeskLocationFacts BinB = Bin("ZH-1-A-02");

    private static WmsDeskLocationFacts Bin(
        string code,
        bool isBin = true,
        bool isStored = true,
        bool isDeleted = false,
        bool isWms = true,
        bool inScope = true) =>
        new(Guid.NewGuid(), code, isBin, isStored, isDeleted, isWms, inScope);

    private static WmsDeskLineFacts Line(
        BookingMode mode,
        bool serial = true,
        decimal? quantity = null,
        IReadOnlyList<string>? serials = null,
        WmsDeskLocationFacts? source = null,
        WmsDeskLocationFacts? target = null,
        string description = "Einlagerung von Hand",
        bool known = true,
        bool active = true,
        int? duplicateOf = null,
        bool hasTask = false)
    {
        var numbers = serials ?? (serial ? ["SN-1", "SN-2"] : []);
        return new WmsDeskLineFacts(
            3,
            mode,
            known,
            active,
            serial,
            quantity ?? (serial ? numbers.Count : 4m),
            numbers,
            source,
            target,
            description,
            duplicateOf,
            hasTask,
            "A-100",
            "Museum Muster");
    }

    private static IEnumerable<string> Rules(WmsDeskLineFacts line) => WmsDeskLineRules.Validate(line).Select(issue => issue.Rule);

    [Fact]
    public void Gueltige_Zeilen_aller_Unterreiter_haben_keine_Fehler()
    {
        Rules(Line(BookingMode.Store, target: BinA)).Should().BeEmpty();
        Rules(Line(BookingMode.Remove, source: BinA)).Should().BeEmpty();
        Rules(Line(BookingMode.Move, source: BinA, target: BinB)).Should().BeEmpty();
        Rules(Line(BookingMode.Store, serial: false, quantity: 2.5m, target: BinA)).Should().BeEmpty();
        Rules(Line(BookingMode.Remove, source: BinA, hasTask: true)).Should().BeEmpty();
    }

    [Fact]
    public void Meldungen_tragen_die_Zeilennummer_der_Maske_und_sind_keine_Warnungen()
    {
        var issues = WmsDeskLineRules.Validate(Line(BookingMode.Store, description: " "));

        issues.Should().NotBeEmpty().And.OnlyContain(issue => issue.LineNumber == 3 && !issue.IsWarning);
    }

    [Fact]
    public void Serienartikel_ohne_Seriennummern_F_WK_31()
    {
        var issues = WmsDeskLineRules.Validate(Line(BookingMode.Store, serials: [], quantity: 2m, target: BinA));

        issues.Select(issue => issue.Rule).Should().Equal(WmsDeskRuleNames.SerialsRequired);
        issues[0].Message.Should().Be("Artikel A-100 führt Seriennummern: Geben Sie die Seriennummern an.");
    }

    [Fact]
    public void Serienartikel_mit_abweichender_Menge()
    {
        var issues = WmsDeskLineRules.Validate(Line(BookingMode.Store, quantity: 3m, target: BinA));

        issues.Select(issue => issue.Rule).Should().Equal(WmsDeskRuleNames.QuantityMismatch);
        issues[0].Message.Should().Be("Menge 3 entspricht nicht der Anzahl der Seriennummern (2).");
    }

    [Fact]
    public void Serienartikel_mit_doppelter_Nummer_in_der_Zeile_auch_mit_Leerzeichen_am_Rand()
    {
        var issues = WmsDeskLineRules.Validate(Line(BookingMode.Store, serials: ["SN-1", " SN-1 ", "SN-2", "SN-1"], target: BinA));

        issues.Select(issue => issue.Rule).Should().Equal(WmsDeskRuleNames.SerialDuplicate);
        issues[0].Message.Should().Be("Seriennummer SN-1 steht mehrfach in der Buchung (Zeile 3).");
    }

    [Fact]
    public void Seriennummer_in_ungueltiger_Form_nach_WR_20()
    {
        var tooLong = new string('X', 201);
        var issues = WmsDeskLineRules.Validate(Line(BookingMode.Store, serials: ["SN 1", " ", tooLong], target: BinA));

        issues.Should().HaveCount(3);
        issues.Select(issue => issue.Rule).Should().Equal(
            WmsRuleNames.SerialNumberSpace,
            WmsRuleNames.SerialNumberRequired,
            WmsRuleNames.SerialNumberTooLong);
    }

    [Fact]
    public void Mengenartikel_mit_Seriennummern_und_Menge_0()
    {
        var issues = WmsDeskLineRules.Validate(Line(BookingMode.Store, serial: false, quantity: 0m, serials: ["SN-1"], target: BinA));

        issues.Select(issue => issue.Rule).Should().Equal(WmsDeskRuleNames.SerialsNotAllowed, WmsDeskRuleNames.QuantityInvalid);
        issues[0].Message.Should().Be("Artikel A-100 ist ein Mengenartikel: nur Menge, keine Seriennummern.");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1.005)]
    public void Mengenartikel_mit_negativer_Menge_oder_drei_Nachkommastellen(decimal quantity)
    {
        Rules(Line(BookingMode.Store, serial: false, quantity: quantity, target: BinA))
            .Should().Equal(WmsDeskRuleNames.QuantityInvalid);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void Artikel_nicht_des_Lagerkunden_oder_nicht_aktiv(bool known, bool active)
    {
        var issues = WmsDeskLineRules.Validate(Line(BookingMode.Store, target: BinA, known: known, active: active));

        issues.Select(issue => issue.Rule).Should().Equal(WmsDeskRuleNames.ItemUnavailable);
        issues[0].Message.Should().Be("Artikel A-100 gehört nicht zum Lagerkunden Museum Muster oder ist nicht aktiv.");
    }

    [Fact]
    public void Quelle_und_Ziel_fehlen_je_Unterreiter()
    {
        Rules(Line(BookingMode.Store)).Should().Equal(WmsDeskRuleNames.TargetRequired);
        Rules(Line(BookingMode.Remove)).Should().Equal(WmsRuleNames.SourceRequired);
        Rules(Line(BookingMode.Move)).Should().Equal(WmsRuleNames.SourceRequired, WmsDeskRuleNames.TargetRequired);
        Rules(Line(BookingMode.Move, source: BinA)).Should().Equal(WmsDeskRuleNames.TargetRequired);
    }

    [Fact]
    public void Quelle_beim_Einlagern_und_Ziel_beim_Auslagern_sind_ohne_Bedeutung()
    {
        Rules(Line(BookingMode.Store, source: Bin("C-7", isBin: false), target: BinA)).Should().BeEmpty();
        Rules(Line(BookingMode.Remove, source: BinA, target: Bin("X", isWms: false))).Should().BeEmpty();
    }

    [Fact]
    public void Quelle_gleich_Ziel()
    {
        var issues = WmsDeskLineRules.Validate(Line(BookingMode.Move, source: BinA, target: BinA));

        issues.Select(issue => issue.Rule).Should().Equal(WmsDeskRuleNames.SameLocation);
        issues[0].Message.Should().Be("Quelle und Ziel sind dasselbe Fach.");
    }

    [Theory]
    [InlineData(false, true, false, true)]
    [InlineData(true, false, false, true)]
    [InlineData(true, true, true, true)]
    [InlineData(true, true, false, false)]
    public void Ort_kein_Fach_eines_WMS_Lagerhauses_WR_94(bool isBin, bool isStored, bool isDeleted, bool isWms)
    {
        var location = Bin("ZH-C-7", isBin, isStored, isDeleted, isWms);

        var store = WmsDeskLineRules.Validate(Line(BookingMode.Store, target: location));
        var remove = WmsDeskLineRules.Validate(Line(BookingMode.Remove, source: location));

        store.Select(issue => issue.Rule).Should().Equal(WmsDeskRuleNames.LocationNotWms);
        store[0].Message.Should().Be("ZH-C-7 ist kein Fach eines WMS-Lagerhauses.");
        remove.Select(issue => issue.Rule).Should().Equal(WmsDeskRuleNames.LocationNotWms);
    }

    [Fact]
    public void Ort_ausserhalb_des_Sichtbereichs()
    {
        var issues = WmsDeskLineRules.Validate(Line(BookingMode.Move, source: Bin("BE-1-A-01", inScope: false), target: BinA));

        issues.Select(issue => issue.Rule).Should().Equal(WmsDeskRuleNames.LocationOutOfScope);
        issues[0].Message.Should().Be("BE-1-A-01 liegt ausserhalb Ihres Bereichs.");
    }

    [Fact]
    public void Unbrauchbare_Orte_loesen_keinen_Vergleich_von_Quelle_und_Ziel_aus()
    {
        var foreign = Bin("BE-1-A-01", inScope: false);

        Rules(Line(BookingMode.Move, source: foreign, target: foreign)).Should().Equal(
            WmsDeskRuleNames.LocationOutOfScope,
            WmsDeskRuleNames.LocationOutOfScope);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Beschreibung_leer(string description)
    {
        var issues = WmsDeskLineRules.Validate(Line(BookingMode.Store, target: BinA, description: description));

        issues.Select(issue => issue.Rule).Should().Equal(WmsDeskRuleNames.DescriptionRequired);
        issues[0].Message.Should().Be("Beschreibung fehlt.");
    }

    [Fact]
    public void Beschreibung_hoechstens_1000_Zeichen()
    {
        Rules(Line(BookingMode.Store, target: BinA, description: new string('b', 1_000))).Should().BeEmpty();
        Rules(Line(BookingMode.Store, target: BinA, description: new string('b', 1_001))).Should().Equal(WmsDeskRuleNames.DescriptionRequired);
    }

    [Fact]
    public void Doppelte_Zeile_je_Artikel_und_Fach()
    {
        var store = WmsDeskLineRules.Validate(Line(BookingMode.Store, target: BinA, duplicateOf: 1));
        var move = WmsDeskLineRules.Validate(Line(BookingMode.Move, source: BinA, target: BinB, duplicateOf: 2));

        store.Select(issue => issue.Rule).Should().Equal(WmsDeskRuleNames.LineDuplicate);
        store[0].Message.Should().Be("Artikel A-100 und Fach ZH-1-A-01 stehen schon in Zeile 1.");
        move[0].Message.Should().Be("Artikel A-100 und Fach ZH-1-A-01 → ZH-1-A-02 stehen schon in Zeile 2.");
    }

    [Fact]
    public void Umlagern_mit_Etappe_ist_nicht_erlaubt_WR_93()
    {
        var issues = WmsDeskLineRules.Validate(Line(BookingMode.Move, source: BinA, target: BinB, hasTask: true));

        issues.Select(issue => issue.Rule).Should().Equal(WmsDeskRuleNames.TaskNotAllowed);
        issues[0].Message.Should().Be("Umlagern ist nicht auf einen Lagerauftrag buchbar.");
    }

    [Fact]
    public void Alle_Fehler_der_Zeile_auf_einmal()
    {
        var issues = WmsDeskLineRules.Validate(Line(BookingMode.Move, quantity: 5m, description: "", duplicateOf: 1));

        issues.Select(issue => issue.Rule).Should().BeEquivalentTo(
        [
            WmsDeskRuleNames.QuantityMismatch,
            WmsRuleNames.SourceRequired,
            WmsDeskRuleNames.TargetRequired,
            WmsDeskRuleNames.DescriptionRequired,
            WmsDeskRuleNames.LineDuplicate,
        ]);
    }

    [Fact]
    public void Unbekannter_Unterreiter_ist_ein_Programmfehler()
    {
        var act = () => WmsDeskLineRules.Validate(Line((BookingMode)9, target: BinA));

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void Doppelte_Seriennummern_ueber_Zeilen_melden_die_spaetere_Zeile_mit_der_ersten()
    {
        IReadOnlyList<(int, IReadOnlyList<string>)> lines =
        [
            (1, ["SN-1", "SN-2"]),
            (2, ["SN-3", " SN-1"]),
            (4, ["SN-2", "SN-1", "SN-1"]),
            (5, ["bad number"]),
        ];

        var issues = WmsDeskLineRules.DuplicateSerials(lines);

        issues.Select(issue => (issue.LineNumber, issue.Message)).Should().Equal(
            (2, "Seriennummer SN-1 steht mehrfach in der Buchung (Zeile 1)."),
            (4, "Seriennummer SN-2 steht mehrfach in der Buchung (Zeile 1)."),
            (4, "Seriennummer SN-1 steht mehrfach in der Buchung (Zeile 1)."));
        issues.Should().OnlyContain(issue => issue.Rule == WmsDeskRuleNames.SerialDuplicate && !issue.IsWarning);
    }
}
