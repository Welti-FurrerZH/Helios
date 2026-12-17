using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Printing;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Printing;

/// <summary>Regeln des WMS-Drucks (Teil 2 4.12, WR-M51 bis WR-M62). Werte erfunden.</summary>
public sealed class WmsPrintRulesTests
{
    private static readonly DateOnly Today = new(2026, 12, 16);

    [Theory]
    [InlineData(WmsDeliveryNoteVariant.DeliveryNote, false, "Rüstschein")]
    [InlineData(WmsDeliveryNoteVariant.OrderConfirmation, false, "Auftragsbestätigung")]
    [InlineData(WmsDeliveryNoteVariant.ReservationConfirmation, false, "Reservationsbestätigung")]
    [InlineData(WmsDeliveryNoteVariant.ChangeConfirmation, false, "Änderungsbestätigung")]
    [InlineData(WmsDeliveryNoteVariant.DeliveryNote, true, "Lieferschein")]
    [InlineData(WmsDeliveryNoteVariant.ReservationConfirmation, true, "Lieferschein")]
    public void Titel_ist_Lieferschein_mit_Disposition_sonst_der_Titel_der_Variante(WmsDeliveryNoteVariant variant, bool shown, string expected) =>
        WmsPrintRules.DeliveryNoteTitle(variant, shown).Should().Be(expected);

    [Theory]
    [InlineData(6, "Lieferung Neumobiliar", "LN")]
    [InlineData(1, "lieferung", "L")]
    [InlineData(2, " r", "R")]
    [InlineData(3, "", "")]
    [InlineData(4, null, "")]
    public void Typ_ist_der_erste_Buchstabe_gross_und_Typ_6_LN(int type, string? text, string expected) =>
        WmsPrintRules.OrderTypeLetter(type, text).Should().Be(expected);

    [Fact]
    public void Wunschdatum_heute_ist_schnellstmoeglich_auch_mit_Enddatum() =>
        WmsPrintRules.DesiredDate(Today, Today.AddDays(2), Today, "de").Should().Be("schnellstmöglich");

    [Fact]
    public void Wunschdatum_mit_Wochentag_Monat_und_vierstelligem_Jahr()
    {
        WmsPrintRules.DesiredDate(new DateOnly(2026, 12, 18), null, Today, "de").Should().Be("Freitag, 18. Dezember 2026");
        WmsPrintRules.DesiredDate(new DateOnly(2026, 12, 18), new DateOnly(2026, 12, 18), Today, "de").Should().Be("Freitag, 18. Dezember 2026");
        WmsPrintRules.DesiredDate(new DateOnly(2026, 12, 18), new DateOnly(2026, 12, 21), Today, null)
            .Should().Be("Freitag, 18. Dezember 2026 - Montag, 21. Dezember 2026");
        WmsPrintRules.DesiredDate(null, null, Today, "de").Should().BeEmpty();
    }

    [Theory]
    [InlineData("06:30", "07:00", "", "06:30 h ab Dispo, 07:00 h vor Ort")]
    [InlineData("07:00", "07:00", "", "07:00 h vor Ort")]
    [InlineData(null, "07:00", " morgens ", "morgens")]
    [InlineData("00:00", "07:00", "nach Absprache", "nach Absprache")]
    public void Zeitrahmen_wie_die_Vorlage(string? depot, string? customer, string text, string expected) =>
        WmsPrintRules.TimeFrame(Time(depot), Time(customer), text).Should().Be(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("00:00")]
    public void Zeitrahmen_ohne_Kundenzeit_berichtigt_ohne_leeres_vor_Ort(string? customer) =>
        WmsPrintRules.TimeFrame(new TimeOnly(6, 30), Time(customer), "egal").Should().Be("06:30 h ab Dispo");

    [Fact]
    public void Auftrag_und_Etappe_wie_auf_den_Papieren()
    {
        WmsPrintRules.TaskReference(30000001, 2).Should().Be("300-00001-M2");
        WmsPrintRules.TaskReference(0, 1).Should().BeEmpty();
    }

    [Theory]
    [InlineData("F-00-03", "00", true)]
    [InlineData("F-01-03", "01", false)]
    [InlineData("F", null, false)]
    public void Ebene_aus_dem_Kuerzel_und_Pfeil_nach_unten_nur_bei_00(string abbreviation, string? level, bool down)
    {
        WmsPrintRules.BinLevel(abbreviation).Should().Be(level);
        WmsPrintRules.PointsDown(level).Should().Be(down);
    }

    private static TimeOnly? Time(string? text) => text is null ? null : TimeOnly.Parse(text, System.Globalization.CultureInfo.InvariantCulture);
}
