using FluentAssertions;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Domain;

/// <summary>Reine Regeln der Scanner-App (Entwurf «Scanner-App» 4.7: WR-S10 bis WR-S15, WR-S22, WR-S28, WR-S32 bis WR-S34).</summary>
public sealed class ScanRulesTests
{
    private static readonly BarcodeRuleData[] TodaysRules =
    [
        new(Guid.Parse("00000000-0000-4000-8000-000000000001"), null, 10, BarcodeMatchKind.Contains, "ima", BarcodeTransform.SecondSegmentAndTwo),
        new(Guid.Parse("00000000-0000-4000-8000-000000000002"), null, 20, BarcodeMatchKind.Contains, "uzh", BarcodeTransform.SecondSegmentAndTwo),
        new(Guid.Parse("00000000-0000-4000-8000-000000000003"), null, 30, BarcodeMatchKind.LastSegmentStartsWith, "87", BarcodeTransform.SecondSegmentAndTwo),
        new(Guid.Parse("00000000-0000-4000-8000-000000000004"), null, 40, BarcodeMatchKind.LastSegmentStartsWith, "71", BarcodeTransform.SecondSegmentAndTwo),
    ];

    // ---- WR-S10 Bereinigung ----------------------------------------------------------------------

    [Theory]
    [InlineData("SN-100\r\n", false, "SN-100")]
    [InlineData("  SN 100\t", false, "SN 100")]
    [InlineData("S N\x0007 100", true, "SN100")]
    [InlineData("\r\n", false, "")]
    [InlineData(null, false, "")]
    public void Normalize_entfernt_Umbrueche_Steuerzeichen_und_in_Hinzufuegen_alle_Leerzeichen(string? raw, bool all, string expected) =>
        ScanText.Normalize(raw, all).Should().Be(expected);

    [Fact]
    public void Normalize_kuerzt_nie()
    {
        var text = new string('A', ScanText.MaxLength + 5);

        ScanText.Normalize(text, false).Should().HaveLength(ScanText.MaxLength + 5);
    }

    // ---- WR-S11 AIM-Kennung und Symbologie ----------------------------------------------------

    [Theory]
    [InlineData("]C0ZH-1-A-01", "ZH-1-A-01", ScanSymbology.Code128)]
    [InlineData("]A0SN4711", "SN4711", ScanSymbology.Code39)]
    [InlineData("]Q1SN4711", "SN4711", ScanSymbology.QrCode)]
    [InlineData("]d2SN4711", "SN4711", ScanSymbology.DataMatrix)]
    [InlineData("]E04012345678901", "4012345678901", ScanSymbology.Other)]
    public void AIM_Kennung_wird_abgetrennt(string text, string rest, ScanSymbology symbology)
    {
        var (stripped, found) = ScanText.StripAimPrefix(text);

        stripped.Should().Be(rest);
        found.Should().Be(symbology);
    }

    [Theory]
    [InlineData("SN4711")]
    [InlineData("]C")]
    [InlineData("]")]
    [InlineData("")]
    public void Ohne_AIM_Kennung_bleibt_der_Text(string text)
    {
        var (stripped, found) = ScanText.StripAimPrefix(text);

        stripped.Should().Be(text);
        found.Should().BeNull();
    }

    [Theory]
    [InlineData("CODE_128", ScanSymbology.Code128)]
    [InlineData("LABEL-TYPE-CODE128", ScanSymbology.Code128)]
    [InlineData("CODE_39", ScanSymbology.Code39)]
    [InlineData("QR_CODE", ScanSymbology.QrCode)]
    [InlineData("qrCode", ScanSymbology.QrCode)]
    [InlineData("DATA_MATRIX", ScanSymbology.DataMatrix)]
    [InlineData("4", ScanSymbology.DataMatrix)]
    [InlineData("EAN_13", ScanSymbology.Other)]
    public void Symbologie_des_Geraets_wird_erkannt(string value, ScanSymbology expected) =>
        ScanText.ParseSymbology(value).Should().Be(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Ohne_Angabe_keine_Symbologie(string? value) =>
        ScanText.ParseSymbology(value).Should().BeNull();

    // ---- WR-S11, WR-S15 Platzcode --------------------------------------------------------------

    [Fact]
    public void Platzcode_mit_vier_Teilen_das_Fach_darf_Striche_enthalten()
    {
        ScanText.TrySplitLocation("ZH-1-A-01-02", out var parts).Should().BeTrue();

        parts.Should().Be(new LocationCodeParts("ZH", "1", "A", "01-02"));
    }

    [Theory]
    [InlineData("ZH-1-A")]
    [InlineData("ZH--A-01")]
    [InlineData("SN4711")]
    [InlineData("")]
    [InlineData(null)]
    public void Kurze_oder_leere_Platzcodes_sind_kein_Platz_und_stuerzen_nicht_ab(string? text) =>
        ScanText.TrySplitLocation(text, out _).Should().BeFalse();

    // ---- WR-S12, WR-S14 Artikelnummer-Regeln --------------------------------------------------

    [Theory]
    [InlineData("ima_12345_87001", "12345-87")]
    [InlineData("uzh-4711-71x", "4711-71")]
    [InlineData("IMA99", "IMA99")]
    [InlineData("xyz-UZH", "xyz-UZH")]
    public void Regeln_von_heute_finden_die_Artikelnummer(string code, string expected) =>
        ItemNumberRules.Match(code, TodaysRules).Should().Be(expected);

    [Theory]
    [InlineData("A-B")]
    [InlineData("SN-4711-55")]
    [InlineData("4711-71")]
    public void Ohne_Treffer_ist_der_Code_eine_Seriennummer_und_bleibt_unveraendert(string code) =>
        ItemNumberRules.Match(code, TodaysRules).Should().BeNull();

    [Fact]
    public void Umformung_trifft_nie_eine_Seriennummer_ohne_Regel()
    {
        // VF-S05: heute wurde «abc_def_ghi» vor der Unterscheidung zu «def-gh» umgeformt und so gespeichert.
        ItemNumberRules.Match("abc_def_ghi", TodaysRules).Should().BeNull();
    }

    [Theory]
    [InlineData("A-B", "A-B")]
    [InlineData("x_y_z", "y-z")]
    [InlineData("a_b_", "a_b_")]
    [InlineData("ima_12345_87001", "12345-87")]
    [InlineData("a-b_c-d_e", "c-d-e")]
    public void Umformung_bei_drei_Teilen_auch_mit_einstelligem_letztem_Teil(string code, string expected) =>
        ItemNumberRules.Transform(code, BarcodeTransform.SecondSegmentAndTwo).Should().Be(expected);

    [Fact]
    public void Ohne_Umformung_bleibt_der_Code()
    {
        ItemNumberRules.Transform("ima_12345_87001", BarcodeTransform.None).Should().Be("ima_12345_87001");
    }

    [Fact]
    public void Regeln_werden_nach_Reihenfolge_geprueft()
    {
        BarcodeRuleData[] rules =
        [
            new(Guid.NewGuid(), null, 20, BarcodeMatchKind.Contains, "47", BarcodeTransform.None),
            new(Guid.NewGuid(), null, 10, BarcodeMatchKind.LastSegmentStartsWith, "71", BarcodeTransform.SecondSegmentAndTwo),
        ];

        ItemNumberRules.Match("uzh-4711-71x", rules).Should().Be("4711-71");
    }

    [Fact]
    public void Letzter_Teil_gibt_es_erst_ab_drei_Teilen()
    {
        ItemNumberRules.LastSegment("4711-71").Should().BeNull();
        ItemNumberRules.LastSegment("uzh-4711-71x").Should().Be("71x");
    }

    // ---- WR-S32 bis WR-S34 Aufträge -------------------------------------------------------------

    [Theory]
    [InlineData(5, 0, false, OrderLineState.Open)]
    [InlineData(5, 3, false, OrderLineState.Open)]
    [InlineData(5, 5, false, OrderLineState.Complete)]
    [InlineData(5, 6, false, OrderLineState.Over)]
    [InlineData(0, 1, true, OrderLineState.Foreign)]
    [InlineData(0, 0, false, OrderLineState.Open)]
    public void Stand_eines_Artikels(decimal ordered, decimal scanned, bool foreign, OrderLineState expected) =>
        OrderLineRules.StateOf(ordered, scanned, foreign).Should().Be(expected);

    [Fact]
    public void Serienartikel_fragt_beim_ersten_Scan_ueber_Soll_danach_nicht_mehr()
    {
        OrderLineRules.NeedsConfirmation(true, true, 2, 1, 2, false, false).Should().Be(ScanConfirmation.None);
        OrderLineRules.NeedsConfirmation(true, true, 2, 2, 3, false, false).Should().Be(ScanConfirmation.Overbooking);
        OrderLineRules.NeedsConfirmation(true, true, 2, 3, 4, true, false).Should().Be(ScanConfirmation.None);
    }

    [Fact]
    public void Mengenartikel_fragt_bei_jeder_Erhoehung_ueber_Soll_nicht_beim_Verringern()
    {
        OrderLineRules.NeedsConfirmation(false, true, 10, 8, 12, true, false).Should().Be(ScanConfirmation.Overbooking);
        OrderLineRules.NeedsConfirmation(false, true, 10, 12, 11, true, false).Should().Be(ScanConfirmation.None);
        OrderLineRules.NeedsConfirmation(false, true, 10, 4, 10, false, false).Should().Be(ScanConfirmation.None);
    }

    [Fact]
    public void Fremdartikel_fragt_einmal_je_Artikel()
    {
        OrderLineRules.NeedsConfirmation(true, false, 0, 0, 1, false, false).Should().Be(ScanConfirmation.ForeignItem);
        OrderLineRules.NeedsConfirmation(true, false, 0, 1, 2, false, true).Should().Be(ScanConfirmation.None);
    }

    // ---- WR-S22, WR-S28 Grenzen ------------------------------------------------------------------

    [Theory]
    [InlineData(1, true)]
    [InlineData(9999, true)]
    [InlineData(0, false)]
    [InlineData(10000, false)]
    [InlineData(2.5, false)]
    [InlineData(-1, false)]
    public void Menge_ist_eine_ganze_Zahl_von_1_bis_9999(decimal quantity, bool valid) =>
        DraftLimits.IsValidQuantity(quantity).Should().Be(valid);

    [Fact]
    public void Hoechstzahl_der_Zeilen_ist_die_Grenze_eines_Buchungsvorgangs() =>
        DraftLimits.MaxLines.Should().Be(Helios.Modules.Warehouse.Application.Wms.Bookings.WmsBookingLimits.MaxLines);
}
