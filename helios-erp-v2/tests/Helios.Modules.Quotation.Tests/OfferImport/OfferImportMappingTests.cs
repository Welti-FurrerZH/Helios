// Prüft die reinen Abbildungen des Werkzeugs (tools/Helios.LegacyImport, OfferLegacyMapping und
// OfferImportOptions). Das Testprojekt kennt das Werkzeug noch nicht; die Tests laufen, sobald die
// Projektdatei den Verweis und das Symbol HELIOS_LEGACY_IMPORT trägt:
//   <ProjectReference Include="..\..\tools\Helios.LegacyImport\Helios.LegacyImport.csproj" />
//   <DefineConstants>$(DefineConstants);HELIOS_LEGACY_IMPORT</DefineConstants>
#if HELIOS_LEGACY_IMPORT
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Quotation.Domain.CalculationTemplates;
using Helios.Modules.Quotation.Domain.OfferCalculations;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Quotation.Tests.OfferImport;

/// <summary>Reine Abbildungen der Übernahme der Offerte (Entwurf Offerte 7).</summary>
public sealed class OfferImportMappingTests
{
    private static readonly LegacyStamp Stamp = new(new DateTime(2015, 3, 4, 10, 0, 0), "mkonrad", null, "altsystem:0");

    [Fact]
    public void Leere_Daten_und_Zeiten_des_Altsystems_werden_leer()
    {
        OfferLegacyMapping.ToDate(new DateTime(1900, 1, 1)).Should().BeNull();
        OfferLegacyMapping.ToDate(null).Should().BeNull();
        OfferLegacyMapping.ToDate(new DateTime(2015, 3, 4, 13, 30, 0)).Should().Be(new DateOnly(2015, 3, 4));
        OfferLegacyMapping.ToTime(new DateTime(1900, 1, 1)).Should().BeNull();
        OfferLegacyMapping.ToTime(new DateTime(1900, 1, 1, 8, 30, 0)).Should().Be(new TimeOnly(8, 30));
    }

    [Theory]
    [InlineData("de-DE", "de")]
    [InlineData("fr-FR", "fr")]
    [InlineData("it-IT", "it")]
    [InlineData("en-US", "en")]
    [InlineData("es-ES", null)]
    [InlineData(null, null)]
    public void Sprache_kommt_aus_dem_Code_des_Altsystems(string? code, string? expected)
    {
        OfferLegacyMapping.LanguageOf(code).Should().Be(expected);
    }

    [Fact]
    public void Texte_Sprache_der_Offerte_zuerst_dann_Deutsch_dann_der_erste_nicht_leere_je_Sprache_die_juengste()
    {
        var rows = new[]
        {
            new OfferTextCandidate("en", 1, 10, "english"),
            new OfferTextCandidate("de", 2, 11, "deutsch"),
            new OfferTextCandidate("fr", 3, 12, "alt"),
            new OfferTextCandidate("fr", 3, 15, "neu"),
            new OfferTextCandidate("it", 4, 16, "   "),
        };

        OfferLegacyMapping.OrderTexts(rows, "fr").Select(text => text.Text).Should().Equal("neu", "deutsch", "english");
        OfferLegacyMapping.OrderTexts(rows, "it").Select(text => text.Text).Should().Equal("deutsch", "neu", "english");
        OfferLegacyMapping.OrderTexts(rows.Where(text => text.Language != "de"), "de").First().Text.Should().Be("neu");
    }

    [Fact]
    public void Formatierter_Text_wird_aus_RTF_gewandelt_ein_leerer_Text_gilt_als_fehlend()
    {
        var rows = new[]
        {
            new OfferTextCandidate("de", 2, 1, @"{\rtf1\ansi }"),
            new OfferTextCandidate("fr", 3, 2, @"{\rtf1\ansi {\b Demenagement}\par}"),
        };

        var converted = OfferLegacyMapping.ConvertRich(rows, "de", Offer.RichTextMaxLength);

        converted.Language.Should().Be("fr");
        converted.WasRtf.Should().BeTrue();
        converted.Value.Should().Contain("<strong>Demenagement</strong>");
        converted.LanguageCount.Should().Be(2);
    }

    [Fact]
    public void Zu_langer_formatierter_Text_wird_als_reiner_Text_gekuerzt_und_gemeldet()
    {
        var rows = new[] { new OfferTextCandidate("de", 2, 1, new string('a', 300)) };

        var converted = OfferLegacyMapping.ConvertRich(rows, "de", 120);

        converted.Value.Length.Should().BeLessThanOrEqualTo(120);
        RichText.ToPlainText(converted.Value).Should().StartWith("aaaa");
        converted.IsShortened.Should().BeTrue();
    }

    [Fact]
    public void Bezeichnung_der_Etappe_wird_einzeilig_und_RTF_reiner_Text()
    {
        var rows = new[] { new OfferTextCandidate("de", 2, 1, "Umzug\r\nTeil 1\tPacken") };

        OfferLegacyMapping.ConvertLine(rows, "de", OfferStage.NameMaxLength).Value.Should().Be("Umzug Teil 1 Packen");
        OfferLegacyMapping.ToPlain(@"{\rtf1\ansi Notiz\par}", out var wasRtf).Trim().Should().Be("Notiz");
        wasRtf.Should().BeTrue();
        OfferLegacyMapping.ToPlain("schon rein", out var plain).Should().Be("schon rein");
        plain.Should().BeFalse();
    }

    [Fact]
    public void Doppelte_Nummern_behaelt_die_juengste_die_uebrigen_erhalten_den_alten_Schluessel()
    {
        var rows = new[]
        {
            new LegacyOfferNumberRow(1, "3002015-1001", 1, false, new DateTime(2015, 1, 1)),
            new LegacyOfferNumberRow(2, " 3002015-1001 ", 1, false, new DateTime(2015, 6, 1)),
            new LegacyOfferNumberRow(3, "  ", 1, false, null),
            new LegacyOfferNumberRow(4, "3002015-1001", 1, true, new DateTime(2016, 1, 1)),
            new LegacyOfferNumberRow(5, "3002015-1001", 2, false, new DateTime(2017, 1, 1)),
            new LegacyOfferNumberRow(6, "3002015-1002", 1, false, null),
        };

        var plan = OfferLegacyMapping.PlanNumbers(rows, legacyCompanyId: 1);

        plan[2].Should().Be("3002015-1001");
        plan[1].Should().Be("3002015-1001 (alt 1)");
        plan[6].Should().Be("3002015-1002");
        plan.Should().NotContainKeys(3, 4, 5);
    }

    [Fact]
    public void Ersatznummer_passt_in_die_Offertnummer()
    {
        var number = OfferLegacyMapping.AlternativeNumber(new string('N', 48), 1234567);

        number.Length.Should().BeLessThanOrEqualTo(Offer.NumberMaxLength);
        number.Should().EndWith(" (alt 1234567)");
    }

    [Theory]
    [InlineData(1000, 800, 1.25)]
    [InlineData(1000, 0, null)]
    [InlineData(0, 800, null)]
    [InlineData(1, 100000000, null)]
    [InlineData(-100, 80, null)]
    public void Kurs_aus_dem_Verhaeltnis_der_Nettobetraege(double net, double netForeign, double? expected)
    {
        decimal? expectedRate = expected is { } rate ? (decimal)rate : null;

        OfferLegacyMapping.RateFromAmounts((decimal)net, (decimal)netForeign).Should().Be(expectedRate);
    }

    [Theory]
    [InlineData("3002026", true)]
    [InlineData("ZH2026", true)]
    [InlineData("2026", true)]
    [InlineData("tblQuotation2026", false)]
    [InlineData("TBLX2026", false)]
    [InlineData("ZH202", false)]
    [InlineData("Quotation", false)]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA2026", false)]
    [InlineData(null, false)]
    public void Zaehler_der_Offertnummern_enden_auf_vier_Ziffern_und_beginnen_nicht_mit_tbl(string? name, bool expected)
    {
        OfferLegacyMapping.IsOfferCounterName(name).Should().Be(expected);
    }

    [Fact]
    public void Etappen_der_Kalkulationszeile_aus_strSupplier()
    {
        OfferLegacyMapping.ParseStageKeys("intQuotationTaskID IN (812,813)").Should().Equal(812, 813);
        OfferLegacyMapping.ParseStageKeys(" intquotationtaskid in ( 812 , 812, 814 ) ").Should().Equal(812, 814);
        OfferLegacyMapping.ParseStageKeys("intQuotationTaskID = 5").Should().Equal(5);
        OfferLegacyMapping.ParseStageKeys("812,813,").Should().Equal(812, 813);
        OfferLegacyMapping.ParseStageKeys("intQuotationTaskID IN ()").Should().BeEmpty();
        OfferLegacyMapping.ParseStageKeys("").Should().BeEmpty();
        OfferLegacyMapping.ParseStageKeys(null).Should().BeEmpty();
        OfferLegacyMapping.ParseStageKeys("intQuotationDID > 3").Should().BeNull();
        OfferLegacyMapping.ParseStageKeys("Spedition Muster").Should().BeNull();
    }

    [Fact]
    public void Nummern_der_Etappen_bleiben_wenn_frei_sonst_die_naechste_freie()
    {
        var numbers = OfferLegacyMapping.AssignStageNumbers([(10, 1), (11, 1), (12, null), (13, 0), (14, 3)], []);

        numbers[10].Should().Be(1);
        numbers[14].Should().Be(3);
        numbers[11].Should().Be(4);
        numbers[12].Should().Be(5);
        numbers[13].Should().Be(6);
        OfferLegacyMapping.AssignStageNumbers([(20, 2)], [2])[20].Should().Be(3);
    }

    [Theory]
    [InlineData(10, 10, false)]
    [InlineData(120, 100, true)]
    [InlineData(-5, 0, true)]
    [InlineData(12.345, 12.35, true)]
    public void Prozent_werden_auf_0_bis_100_und_zwei_Stellen_begrenzt(double value, double expected, bool clamped)
    {
        OfferLegacyMapping.ClampPercent((decimal)value, out var wasClamped).Should().Be((decimal)expected);
        wasClamped.Should().Be(clamped);
    }

    [Fact]
    public void Art_ohne_Artikelgruppe_ist_Uebrige_unbekannte_Zeilenart_ist_leer()
    {
        OfferLegacyMapping.KindOf(null, isWarehouseRent: true).Should().Be(PriceLineKind.Other);
        OfferLegacyMapping.KindOf(3, isWarehouseRent: true).Should().Be(PriceLineKind.WarehouseRent);
        OfferLegacyMapping.LineKindOf(2).Should().Be(CalculationLineKind.Total);
        OfferLegacyMapping.LineKindOf(5).Should().BeNull();
    }

    [Fact]
    public void Summen_des_Verkehrstraegers_aus_den_gespeicherten_Zeilen_mit_Handwert_der_Zeile_Total()
    {
        var lines = new[]
        {
            Line(1, profitOrTotal: 0, included: true, amount: 100m, profit: 10m, sell: 110m, vat: 8.47m, currency: 1),
            Line(2, profitOrTotal: 0, included: false, amount: 20m, profit: 5m, sell: 25m, vat: 0m, currency: 1),
            Line(3, profitOrTotal: 1, included: false, amount: 0m, profit: 2m, sell: 2m, vat: 0m, currency: 0),
            Line(4, profitOrTotal: 2, included: false, amount: 100m, profit: 12m, sell: 112m, vat: 0m, currency: 0) with
            {
                ProfitPercent = 12m,
                IsProfitPercentEdited = true,
                AmountForeign = 80m,
            },
            Line(5, profitOrTotal: 0, included: true, amount: 999m, profit: 0m, sell: 999m, vat: 0m, currency: 1) with { IsDeleted = true },
        };

        var result = OfferLegacyMapping.CarrierTotals(Carrier(amount: 120m, sell: 139m), lines);

        result.Totals.Amount.Should().Be(100m);
        result.Totals.MarginAmount.Should().Be(12m);
        result.Totals.MarginPercent.Should().Be(12m);
        result.Totals.SalesAmount.Should().Be(112m);
        result.Totals.ExtrasSalesAmount.Should().Be(25m);
        result.Totals.VatAmount.Should().Be(8.47m);
        result.Totals.AmountForeign.Should().Be(80m);
        result.OverrideKind.Should().Be(MarginOverrideKind.Percent);
        result.OverrideValue.Should().Be(12m);
        result.DiffersFromCarrier.Should().BeTrue("das Original zählt die Zeile «Profit» mit (F-13)");
        OfferLegacyMapping.CarrierTotals(Carrier(amount: 120m, sell: 137m), lines).DiffersFromCarrier.Should().BeFalse();
    }

    [Fact]
    public void Ohne_Zeile_Total_gelten_die_Summen_der_inkludierten_Kostenzeilen_ohne_Handwert()
    {
        var lines = new[]
        {
            Line(1, profitOrTotal: 0, included: true, amount: 100m, profit: 10m, sell: 110m, vat: 0m, currency: 1),
            Line(2, profitOrTotal: 0, included: true, amount: 50m, profit: 5m, sell: 55m, vat: 0m, currency: 2),
        };

        var result = OfferLegacyMapping.CarrierTotals(Carrier(amount: 150m, sell: 165m), lines);

        result.Totals.Amount.Should().Be(150m);
        result.Totals.MarginAmount.Should().Be(15m);
        result.Totals.MarginPercent.Should().Be(10m);
        result.Totals.AmountForeign.Should().BeNull("verschiedene Währungen werden nicht addiert (F-15)");
        result.OverrideKind.Should().Be(MarginOverrideKind.None);
    }

    [Fact]
    public void Schalter_Stichjahr_und_Stichjahr_der_Texte()
    {
        var options = OfferImportOptions.Parse(["offers", "--dir", "x", "--from-year", "2012", "--texts-from-year", "2018"]);

        options.FromYear.Should().Be(2012);
        options.TextsFromYear.Should().Be(2018);
        options.Includes(new DateOnly(2011, 12, 31)).Should().BeFalse();
        options.Includes(new DateOnly(2012, 1, 1)).Should().BeTrue();
        options.TakesTexts(new DateOnly(2017, 6, 1)).Should().BeFalse();
        OfferImportOptions.Parse(["offers"]).Should().Be(OfferImportOptions.All);

        var act = () => OfferImportOptions.Parse(["offers", "--from-year", "zwanzig"]);
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task Export_wird_Zeile_fuer_Zeile_gelesen_und_nach_Offerte_gruppiert()
    {
        using var file = new TempJson("""
            [
             {"intQuotationID": 0, "intTextNo": 1, "intTxtDID": 1, "intLanguageID": 2, "strLangCode": "de-DE", "strText": "ohne Offerte"},
             {"intQuotationID": 5, "intTextNo": 1, "intTxtDID": 2, "intLanguageID": 2, "strLangCode": "de-DE", "strText": "a"},
             {"intQuotationID": 7, "intTextNo": 5, "intTxtDID": 3, "intLanguageID": 3, "strLangCode": "fr-FR", "strText": "b"},
             {"intQuotationID": 7, "intTextNo": 6, "intTxtDID": 4, "intLanguageID": 2, "strLangCode": "de-DE", "strText": "c"},
             {"intQuotationID": 9, "intTextNo": 1, "intTxtDID": 5, "intLanguageID": 2, "strLangCode": "de-DE", "strText": "d"}
            ]
            """);
        await using var rows = OfferJsonRows<LegacyOfferTextRow>.Open(file.Path, LegacyOfferTextRow.Parse, CancellationToken.None);
        var groups = new OfferSortedGroups<LegacyOfferTextRow>(rows, row => row.OfferLegacyId, "intQuotationID");

        (await groups.TakeAsync(6)).Should().BeEmpty();
        var offer7 = await groups.TakeAsync(7);
        await groups.DrainAsync();

        offer7.Select(row => (row.TextNo, row.LanguageCode, row.Text)).Should().Equal((5, "fr-FR", "b"), (6, "de-DE", "c"));
        groups.SkippedRows.Should().Be(3);
        groups.ReadRows.Should().Be(5);
    }

    [Fact]
    public async Task Ein_nicht_sortierter_Export_bricht_ab()
    {
        using var file = new TempJson("""
            [
             {"intQuotationID": 7, "intTextNo": 1, "intTxtDID": 1, "intLanguageID": 2, "strText": "b"},
             {"intQuotationID": 5, "intTextNo": 1, "intTxtDID": 2, "intLanguageID": 2, "strText": "a"}
            ]
            """);
        await using var rows = OfferJsonRows<LegacyOfferTextRow>.Open(file.Path, LegacyOfferTextRow.Parse, CancellationToken.None);
        var groups = new OfferSortedGroups<LegacyOfferTextRow>(rows, row => row.OfferLegacyId, "intQuotationID");

        var act = () => groups.TakeAsync(7);

        await act.Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public async Task Ein_Export_ohne_Liste_bricht_ab()
    {
        using var file = new TempJson("""{"intQuotationID": 1}""");
        await using var rows = OfferJsonRows<LegacyOfferTextRow>.Open(file.Path, LegacyOfferTextRow.Parse, CancellationToken.None);

        var act = async () => await rows.NextAsync();

        await act.Should().ThrowAsync<InvalidDataException>();
    }

    [Fact]
    public void Zeile_der_Offerte_wie_sie_das_Export_Script_schreibt()
    {
        using var document = System.Text.Json.JsonDocument.Parse("""
            {"intQuotationID": 4711, "strQuotationNo": "3002015-1878", "intOrderStatus": null, "decDiscount": "5.00",
             "decNetFlatRate": "1000.00", "decNetFlatRateFC": "800.00", "dtmQuotationDate": "2015-03-04 00:00:00",
             "dtmContactTime1": "1900-01-01 08:30:00", "IsFlatRate": 1, "dbStatus": "D", "intCreatedBy": 3,
             "strCreatedByName": "mkonrad", "dtmCreatedDate": "2015-03-04 10:00:00.123000", "intUpdatedBy": 12,
             "strUpdatedByName": null, "dtmUpdatedDate": "2015-03-05 09:00:00", "IsResponsiblePersonFilled": 1,
             "decDiscount2": "0.00", "intCompDepID": 49}
            """);

        var row = LegacyOfferRow.Parse(document.RootElement);

        row.Id.Should().Be(4711);
        row.StatusNumber.Should().Be(1, "ein leerer Status gilt als «Offerte erfasst»");
        row.DiscountPercent.Should().Be(5m);
        OfferLegacyMapping.RateFromAmounts(row.NetFlatRate, row.NetFlatRateForeign).Should().Be(1.25m);
        OfferLegacyMapping.ToDate(row.OfferDate).Should().Be(new DateOnly(2015, 3, 4));
        OfferLegacyMapping.ToTime(row.ContactTime1).Should().Be(new TimeOnly(8, 30));
        row.IsFlatRate.Should().BeTrue();
        row.IsDeleted.Should().BeTrue();
        row.DepartmentLegacyId.Should().Be(49);
        row.Stamp.CreatedBy.Should().Be("mkonrad");
        row.Stamp.UpdatedBy.Should().Be("altsystem:12");
        row.Unused.IsResponsiblePersonFilled.Should().BeTrue();
        row.Unused.Discount2.Should().Be(0m);
    }

    [Fact]
    public void Kalkulationszeile_gehoert_zur_Offerte_ihres_Verkehrstraegers()
    {
        using var withCarrier = System.Text.Json.JsonDocument.Parse("""{"intQuotCalculationID": 1, "intQuotationID": 5, "intCarrierQuotationID": 7, "intQuotCarrierID": 3}""");
        using var withoutCarrier = System.Text.Json.JsonDocument.Parse("""{"intQuotCalculationID": 2, "intQuotationID": 5, "intCarrierQuotationID": null, "intQuotCarrierID": 0}""");

        LegacyOfferCalculationRow.Parse(withCarrier.RootElement).OfferLegacyId.Should().Be(7);
        LegacyOfferCalculationRow.Parse(withoutCarrier.RootElement).OfferLegacyId.Should().Be(5);
    }

    private static LegacyOfferCarrierRow Carrier(decimal amount, decimal sell) =>
        new() { Id = 3301, OfferLegacyId = 4711, Amount = amount, AmountSell = sell, Stamp = Stamp };

    private static LegacyOfferCalculationRow Line(int id, int profitOrTotal, bool included, decimal amount, decimal profit, decimal sell, decimal vat, int currency) =>
        new()
        {
            Id = id,
            OfferLegacyId = 4711,
            CarrierLegacyId = 3301,
            ProfitOrTotal = profitOrTotal,
            IsIncluded = included,
            Amount = amount,
            ProfitAmount = profit,
            AmountSell = sell,
            VatAmount = vat,
            CurrencyLegacyId = currency,
            Stamp = Stamp,
        };

    /// <summary>Ein Export in einer temporären Datei, UTF-8 ohne BOM wie vom Export-Script.</summary>
    private sealed class TempJson : IDisposable
    {
        public TempJson(string content)
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"o6-{Guid.NewGuid():N}.json");
            File.WriteAllText(Path, content, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        public string Path { get; }

        public void Dispose() => File.Delete(Path);
    }
}
#endif
