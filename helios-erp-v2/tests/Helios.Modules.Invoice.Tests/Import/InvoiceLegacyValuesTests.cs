#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Import;

/// <summary>
/// Die reinen Umsetzungen der Altwerte der Rechnung (Paket R8; Entwurf Rechnung 7.4) und die Schalter
/// des Befehls «invoices». Ohne Datenbank und ohne Dateien.
/// </summary>
public sealed class InvoiceLegacyValuesTests
{
    // ----- Stichjahr -----

    [Fact]
    public void Das_Jahr_einer_Rechnung_ist_das_des_Rechnungsdatums_ersatzweise_des_Erstelldatums()
    {
        InvoiceLegacyValues.Year(new DateTime(2021, 3, 4), new DateTime(2020, 12, 30)).Should().Be(2021);
        InvoiceLegacyValues.Year(new DateTime(1900, 1, 1), new DateTime(2020, 12, 30)).Should().Be(2020, "01.01.1900 heisst «kein Datum»");
        InvoiceLegacyValues.Year(null, new DateTime(2019, 6, 1)).Should().Be(2019);
        InvoiceLegacyValues.Year(null, null).Should().BeNull();
    }

    [Fact]
    public void Ohne_Schalter_gilt_das_Stichjahr_2020()
    {
        var options = InvoiceImportOptions.Parse(["invoices", "--dir", "export", "--dry-run"]);

        options.FromYear.Should().Be(2020, "Register C-067");
        options.Rebuild.Should().BeFalse();
        options.AdvanceAccountNumbers.Should().BeEmpty();
        options.Includes(2019).Should().BeFalse();
        options.Includes(2020).Should().BeTrue();
        options.IsAdvanceAccount("2010").Should().BeFalse();
    }

    [Fact]
    public void Die_Schalter_werden_aus_der_Befehlszeile_gelesen()
    {
        var options = InvoiceImportOptions.Parse(["invoices", "--from-year", "2015", "--rebuild", "--advance-accounts", "2010, 2012,2010"]);

        options.FromYear.Should().Be(2015);
        options.Rebuild.Should().BeTrue();
        options.AdvanceAccountNumbers.Should().BeEquivalentTo("2010", "2012");
        options.IsAdvanceAccount(" 2012 ").Should().BeTrue();
        options.IsAdvanceAccount("3400").Should().BeFalse();
    }

    [Theory]
    [InlineData("--from-year")]
    [InlineData("--from-year", "zwanzig")]
    [InlineData("--from-year", "20")]
    [InlineData("--advance-accounts")]
    [InlineData("--advance-accounts", ",")]
    public void Ein_Schalter_ohne_gueltigen_Wert_bricht_ab(params string[] arguments)
    {
        var parse = () => InvoiceImportOptions.Parse(arguments);

        parse.Should().Throw<ArgumentException>();
    }

    // ----- Kopf -----

    [Theory]
    [InlineData(35, false, 35, true)]
    [InlineData(40, true, 40, true)]
    [InlineData(45, true, 45, true)]
    [InlineData(45, false, 45, true)] // Status 45 ohne Nummer bleibt 45 und steht im Bericht
    [InlineData(30, true, 45, false)] // unbekannt, mit Nummer → 45
    [InlineData(30, false, 35, false)] // unbekannt, ohne Nummer → 35
    [InlineData(null, true, 45, false)]
    [InlineData(null, false, 35, false)]
    public void Der_Status_bleibt_oder_wird_aus_der_Nummer_abgeleitet(int? legacyStatus, bool hasNumber, int expected, bool isKnown)
    {
        InvoiceLegacyValues.Status(legacyStatus, hasNumber).Should().Be((expected, isKnown));
    }

    [Fact]
    public void Rechnungsart_Nummer_Zahlschein_und_Kurs()
    {
        InvoiceLegacyValues.Kind(1).Should().Be(InvoiceKind.Invoice);
        InvoiceLegacyValues.Kind(2).Should().Be(InvoiceKind.CreditNote);
        InvoiceLegacyValues.Kind(0).Should().Be(InvoiceKind.CreditNote, "alles ausser 1 ist eine Gutschrift");

        InvoiceLegacyValues.Number(1_256_965).Should().Be(1_256_965);
        InvoiceLegacyValues.Number(0).Should().BeNull();
        InvoiceLegacyValues.Number(-1).Should().BeNull();

        InvoiceLegacyValues.PaymentSlip(0).Should().Be((PaymentSlipKind.None, true));
        InvoiceLegacyValues.PaymentSlip(1).Should().Be((PaymentSlipKind.LegacyEsr, true));
        InvoiceLegacyValues.PaymentSlip(2).Should().Be((PaymentSlipKind.Qr, true));
        InvoiceLegacyValues.PaymentSlip(7).Should().Be((PaymentSlipKind.None, false));

        InvoiceLegacyValues.ExchangeRate(0.9345m).Should().Be((0.9345m, false));
        InvoiceLegacyValues.ExchangeRate(null).Should().Be((1m, true));
        InvoiceLegacyValues.ExchangeRate(0m).Should().Be((1m, true));
        InvoiceLegacyValues.ExchangeRate(-1m).Should().Be((1m, true));
    }

    [Fact]
    public void Die_Rundung_wechselt_das_Vorzeichen()
    {
        // R-36: alt «gerechnet − gerundet», neu der Betrag, der zum Gesamtbetrag führt.
        InvoiceLegacyValues.RoundingDifference(-0.02m).Should().Be(0.02m);
        InvoiceLegacyValues.RoundingDifference(0.01m).Should().Be(-0.01m);
        InvoiceLegacyValues.RoundingDifference(0m).Should().Be(0m);
    }

    [Fact]
    public void Die_Zahlungsreferenz_steht_zwischen_den_Zeichen_der_Codierzeile()
    {
        const string Reference = "123456000125696500200000017";

        InvoiceLegacyValues.PaymentReference($"0100000687055>{Reference}+ 010001628>", 2)
            .Should().Be(new InvoiceLegacyReference(Reference, PaymentReferenceType.Qrr, false));
        InvoiceLegacyValues.PaymentReference($"0100000687055>{Reference}+ 010001628>", 1)
            .Should().Be(new InvoiceLegacyReference(Reference, PaymentReferenceType.None, false), "Art QRR nur beim Zahlschein «QR»");
        InvoiceLegacyValues.PaymentReference(">12 34560 00125 69650 02000 00017+", 2)
            .Should().Be(new InvoiceLegacyReference(Reference, PaymentReferenceType.Qrr, false), "Leerzeichen entfallen");
        InvoiceLegacyValues.PaymentReference(">1234567890+", 2)
            .Should().Be(new InvoiceLegacyReference("1234567890", PaymentReferenceType.None, false), "keine 27 Ziffern");
        InvoiceLegacyValues.PaymentReference(Reference, 2)
            .Should().Be(new InvoiceLegacyReference(Reference, PaymentReferenceType.Qrr, false), "ohne die beiden Zeichen gilt die ganze Zeile");
        InvoiceLegacyValues.PaymentReference(null, 2).Should().Be(new InvoiceLegacyReference(string.Empty, PaymentReferenceType.None, false));
        InvoiceLegacyValues.PaymentReference("   ", 0).Should().Be(new InvoiceLegacyReference(string.Empty, PaymentReferenceType.None, false));
    }

    [Theory]
    [InlineData("0100000687055>12345600012569650020000001712345+ 010001628>")] // länger als 27 Zeichen
    [InlineData(">12-34+")] // andere Zeichen
    [InlineData(">+")]
    public void Eine_unlesbare_Codierzeile_ergibt_keine_Referenz_und_wird_gemeldet(string codingLine)
    {
        InvoiceLegacyValues.PaymentReference(codingLine, 2).Should().Be(new InvoiceLegacyReference(string.Empty, PaymentReferenceType.None, true));
    }

    [Fact]
    public void Die_CDATA_Huelle_wird_entfernt()
    {
        InvoiceLegacyValues.StripCData("<![CDATA[Zu Handen der Buchhaltung]]>").Should().Be("Zu Handen der Buchhaltung");
        InvoiceLegacyValues.StripCData("  <![CDATA[{\\rtf1 Text}]]>  ").Should().Be("{\\rtf1 Text}");
        InvoiceLegacyValues.StripCData("ohne Hülle").Should().Be("ohne Hülle");
        InvoiceLegacyValues.StripCData(null).Should().BeEmpty();
    }

    [Fact]
    public void Prozentsaetze_bleiben_wie_gespeichert_ausserhalb_0_bis_100_werden_sie_gezaehlt()
    {
        InvoiceLegacyValues.Percent(12.5m).Should().Be((12.5m, false));
        InvoiceLegacyValues.Percent(100m).Should().Be((100m, false));
        InvoiceLegacyValues.Percent(-5m).Should().Be((-5m, true), "ein Zuschlag des Altsystems bleibt erhalten");
        InvoiceLegacyValues.Percent(150m).Should().Be((150m, true));
        InvoiceLegacyValues.Percent(12_345.678m).Should().Be((999.99m, true), "mehr fasst die Spalte nicht");
    }

    // ----- Position -----

    [Fact]
    public void Herkunft_Ruecklieferungen_und_Stichtag_der_Position()
    {
        InvoiceLegacyValues.Origin(hasOrderPosition: true, hasPeriods: true).Should().Be(InvoiceLineOrigin.OrderPosition);
        InvoiceLegacyValues.Origin(hasOrderPosition: false, hasPeriods: true).Should().Be(InvoiceLineOrigin.RentAccount);
        InvoiceLegacyValues.Origin(hasOrderPosition: false, hasPeriods: false).Should().Be(InvoiceLineOrigin.Manual);

        InvoiceLegacyValues.HasReturns("*").Should().BeTrue();
        InvoiceLegacyValues.HasReturns(" * ").Should().BeTrue();
        InvoiceLegacyValues.HasReturns(string.Empty).Should().BeFalse();
        InvoiceLegacyValues.HasReturns(null).Should().BeFalse();

        InvoiceLegacyValues.ServiceDate(new DateTime(2021, 3, 4, 7, 30, 0)).Should().Be(new DateOnly(2021, 3, 4));
        InvoiceLegacyValues.ServiceDate(new DateTime(1900, 1, 1)).Should().BeNull();
        InvoiceLegacyValues.ServiceDate(null).Should().BeNull();
    }

    [Fact]
    public void Die_MwSt_Summen_entstehen_je_Code_und_Satz_aus_den_gespeicherten_Betraegen()
    {
        var codeA = Guid.NewGuid();
        var codeB = Guid.NewGuid();
        InvoiceLegacyLineData[] lines =
        [
            Line(codeA, 7.7m, net: 100m, discount1: 10m, discount2: 0m, vat: 6.93m),
            Line(codeA, 8.1m, net: 200m, discount1: 0m, discount2: 0m, vat: 16.20m),
            Line(codeA, 7.7m, net: 50m, discount1: 0m, discount2: 5m, vat: 3.50m),
            Line(codeB, 0m, net: 30m, discount1: 0m, discount2: 0m, vat: 0m),
            Line(null, null, net: 20m, discount1: 0m, discount2: 0m, vat: 0m),
        ];

        var totals = InvoiceLegacyValues.VatTotals(lines);

        totals.Should().HaveCount(4);
        totals[0].Should().Be(new InvoiceVatGroup(codeA, 7.7m, 135m, 10.43m, 270m, 20.86m));
        totals[1].Should().Be(new InvoiceVatGroup(codeA, 8.1m, 200m, 16.20m, 400m, 32.40m));
        totals[2].Should().Be(new InvoiceVatGroup(codeB, 0m, 30m, 0m, 60m, 0m));
        totals[3].Should().Be(new InvoiceVatGroup(null, null, 20m, 0m, 40m, 0m));
        totals[0].VatAmount.Should().NotBe(Math.Round(135m * 0.077m, 2), "es wird summiert, nicht neu gerechnet (hier wären es 10.40)");
    }

    // ----- Prüfungen -----

    [Theory]
    [InlineData(687.05, 687.03, -0.02, false)] // 687.03 − (−0.02) = 687.05
    [InlineData(687.05, 687.03, 0.0, false)] // innerhalb 0.05
    [InlineData(687.05, 680.00, -0.02, true)]
    [InlineData(100.00, 100.06, 0.0, true)]
    public void Der_Kopf_stimmt_mit_den_Zeilen_ueberein_wenn_Summe_minus_Rundung_dem_Gesamtbetrag_entspricht(
        double headGross,
        double lineSum,
        double legacyRounding,
        bool differs)
    {
        InvoiceLegacyValues.HeadDiffersFromLines((decimal)headGross, (decimal)lineSum, (decimal)legacyRounding).Should().Be(differs);
    }

    [Fact]
    public void Der_Vergleich_mit_der_Neuberechnung_nennt_je_Grund_ob_er_abweicht()
    {
        var recalculated = InvoiceAmountsResult.Empty with { NetAmount = 702.05m, DiscountAmount = 66.50m, VatAmount = 51.48m, GrossAmount = 687.05m };

        InvoiceLegacyValues.Compare(702.05m, 66.50m, 51.47m, 687.05m, recalculated).Any.Should().BeFalse("ein Rappen liegt in der Toleranz");
        var difference = InvoiceLegacyValues.Compare(702.05m, 60m, 51.48m, 693.55m, recalculated);
        difference.Should().Be(new InvoiceRecalculationDifference(GrossDiffers: true, VatDiffers: false, NetDiffers: false, DiscountDiffers: true));
        difference.Any.Should().BeTrue();
    }

    [Theory]
    [InlineData(1_256_964L, 1_256_960L, 0L, 1_256_964L)]
    [InlineData(1_256_964L, 1_256_970L, 0L, 1_256_970L)] // die höchste Nummer liegt über dem Zähler
    [InlineData(1_256_964L, 1_256_960L, 1_257_000L, 1_257_000L)] // der Zähler wird nie gesenkt
    [InlineData(null, 1_256_960L, 0L, 1_256_960L)]
    [InlineData(null, 0L, -5L, 0L)]
    public void Der_Zaehler_der_Rechnungsnummern_ist_das_Groesste_aus_Altsystem_Export_und_heutigem_Stand(
        long? legacyCounter,
        long highestLegacyNumber,
        long currentValue,
        long expected)
    {
        InvoiceLegacyValues.CounterValue(legacyCounter, highestLegacyNumber, currentValue).Should().Be(expected);
    }

    private static InvoiceLegacyLineData Line(Guid? code, decimal? rate, decimal net, decimal discount1, decimal discount2, decimal vat) => new()
    {
        Line = new InvoiceLineData { VatCodeId = code, VatRatePercent = rate },
        Home = new PriceAmounts(net, discount1, discount2, 0m, 0m, net - discount1 - discount2),
        Foreign = new PriceAmounts(net * 2m, discount1 * 2m, discount2 * 2m, 0m, 0m, (net - discount1 - discount2) * 2m),
        VatAmount = vat,
        VatAmountForeign = vat * 2m,
    };
}
#endif
