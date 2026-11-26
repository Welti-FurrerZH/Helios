using FluentAssertions;
using Helios.Modules.Quotation.Application.OfferPrinting;

namespace Helios.Modules.Quotation.Tests.OfferPrinting;

public sealed class OfferPlaceholderCatalogTests
{
    /// <summary>
    /// Die Marken der drei übernommenen Druckvorlagen «Offerte PU (Ohne Werbung)», «Offerte GU» und
    /// «Offerte PU» (Haupttext und Grussformel; Werbe- und Fusstext enthalten keine), gelesen aus
    /// dem Export <c>output/export/masterdata/tblTemplate.json</c> vom 12.11.2026.
    /// </summary>
    private static readonly string[] _templateMarkers =
    [
        "Sparte", "Bereich", "Sachbearbeiter", "TelDirekt", "EMail", "OffertDatum", "OffertNummer", "Adresse",
        "BriefAnrede", "Einleitung", "Vorname", "Nachname", "Termine", "Volumen", "LadePLZ", "LadeOrt",
        "LadeAdresse1", "AbladePLZ", "AbladeOrt", "AbladeAdresse1", "Transportgut", "Leistungsdetail1",
        "Leistungsdetail2", "Bestellung", "Kostenzusammenstellung", "Spezielles", "Bemerkungen", "Abschluss",
        "SachbearbeiterUnterschrift", "Aussendienstmitarbeiter",
    ];

    [Fact]
    public void Die_Marken_der_uebernommenen_Vorlagen_sind_bekannt_ausser_Beilage()
    {
        foreach (var name in _templateMarkers)
        {
            OfferPlaceholderCatalog.TryGet(name, out _).Should().BeTrue($"die Vorlagen verwenden [[{name}]]");
        }

        OfferPlaceholderCatalog.TryGet("Beilage", out _).Should().BeFalse("die Anhänge gibt es nicht mehr (Entwurf 2.5)");
    }

    [Fact]
    public void Namen_sind_eindeutig_und_haben_Beschreibung_und_Gruppe()
    {
        OfferPlaceholderCatalog.All.Select(placeholder => placeholder.Name).Should().OnlyHaveUniqueItems();
        OfferPlaceholderCatalog.All.Should().OnlyContain(placeholder =>
            placeholder.Description.Length > 0 && placeholder.Group.Length > 0);
    }

    [Theory]
    [InlineData("Einleitung", OfferPlaceholderKind.Text)]
    [InlineData("Instruktionen", OfferPlaceholderKind.Text)]
    [InlineData("Bestellung", OfferPlaceholderKind.Block)]
    [InlineData("KostenzusammenstellungKomplex", OfferPlaceholderKind.Block)]
    [InlineData("VerkäuferUnterschrift", OfferPlaceholderKind.Block)]
    [InlineData("Verkäufer", OfferPlaceholderKind.Value)]
    [InlineData("Packdatum3", OfferPlaceholderKind.Value)]
    public void Art_der_Marke(string name, OfferPlaceholderKind kind)
    {
        OfferPlaceholderCatalog.TryGet(name, out var placeholder).Should().BeTrue();
        placeholder!.Kind.Should().Be(kind);
    }

    [Fact]
    public void Gross_und_Kleinschreibung_zaehlen()
    {
        OfferPlaceholderCatalog.TryGet("offertnummer", out _).Should().BeFalse();
        OfferPlaceholderCatalog.TryGet(null, out _).Should().BeFalse();
    }

    [Fact]
    public void Values_fuehrt_jede_Wertmarke_und_keine_Text_oder_Blockmarke()
    {
        var values = OfferPlaceholderCatalog.Values(OfferPrintTestData.Model());

        var valueNames = OfferPlaceholderCatalog.All
            .Where(placeholder => placeholder.Kind == OfferPlaceholderKind.Value)
            .Select(placeholder => placeholder.Name);
        values.Keys.Should().BeEquivalentTo(valueNames);
    }

    [Fact]
    public void Werte_des_Belegs_und_der_Personen()
    {
        var values = OfferPlaceholderCatalog.Values(OfferPrintTestData.Model());

        values["OffertNummer"].Should().Be("3002026-1878");
        values["OffertDatum"].Should().Be("25.11.2026");
        values["ErsterKundenkontakt"].Should().Be("20.11.2026");
        values["BesichtigungsTermin"].Should().BeNull("der 01.01.1900 gilt als leer");
        values["Sparte"].Should().Be("Umzug national");
        values["Kundennummer"].Should().Be("4711");
        values["Sachbearbeiter"].Should().Be("Anna Beispiel");
        values["TelDirekt"].Should().Be("056 460 00 00");
        values["EMail"].Should().Be("anna.beispiel@example.ch");
        values["Verkäufer"].Should().Be("Vera Verkauf");
        values["Adresse"].Should().Be("Herr\nHans Muster\nBahnhofstrasse 10\nCH-5210 Windisch");
        values["AdresseAcount"].Should().BeNull();
    }

    [Fact]
    public void Kuerzel_des_Sachbearbeiters_fuer_die_Vertraege()
    {
        var model = OfferPrintTestData.Model();
        var withInitials = model with { Clerk = model.Clerk! with { Initials = " AB " } };

        OfferPlaceholderCatalog.TryGet("SachbearbeiterInitialen", out var placeholder).Should().BeTrue("die Verträge verwenden [[SachbearbeiterInitialen]]");
        placeholder!.Kind.Should().Be(OfferPlaceholderKind.Value);
        placeholder.Group.Should().Be("Personen");
        OfferPlaceholderCatalog.Values(withInitials)["SachbearbeiterInitialen"].Should().Be("AB");
        OfferPlaceholderCatalog.Values(model)["SachbearbeiterInitialen"].Should().BeNull("ohne Kürzel bleibt die Marke leer");
        OfferPlaceholderCatalog.Values(model with { Clerk = null })["SachbearbeiterInitialen"].Should().BeNull();
    }

    [Fact]
    public void Telefon_des_Aussendienstmitarbeiters_ist_das_des_Beraters_nicht_des_Verkaeufers()
    {
        var values = OfferPlaceholderCatalog.Values(OfferPrintTestData.Model());

        values["AussendienstmitarbeiterTelefon"].Should().Be("079 111 22 33");
        values["AussendienstmitarbeiterEMail"].Should().Be("peter.berater@example.ch");
    }

    [Fact]
    public void Betraege_mit_Hochkomma_und_null_als_leer()
    {
        var model = OfferPrintTestData.Model() with { DiscountPercent = 2.5m };
        var values = OfferPlaceholderCatalog.Values(model);

        values["PauschalBetragNetto"].Should().Be("1'693.00");
        values["PauschalBetragBrutto"].Should().Be("1'693.00");
        values["RabattBetrag"].Should().BeNull("ein Betrag 0 gilt wie im Original als leer");
        values["RabattInProzent"].Should().Be("2.5");
        values["MwStBetrag"].Should().Be("137.13");
        values["TotalInklMwSt"].Should().Be("1'830.15");
        values["WaehrungISOCode"].Should().Be("CHF");
        values["PauschalBetragBruttoFW"].Should().BeNull("ohne Fremdwährung");
    }

    [Fact]
    public void Fremdwaehrungsbetraege_nur_mit_Fremdwaehrung()
    {
        var model = OfferPrintTestData.Model() with
        {
            Currency = new OfferPrintCurrency("EUR", "€", "CHF", true),
            Amounts = new OfferPrintAmounts(1693m, 0m, 1693m, 137.13m, 1830.15m, 1811.66m, 0m, 1811.66m),
        };

        var values = OfferPlaceholderCatalog.Values(model);

        values["PauschalBetragBruttoFW"].Should().Be("1'811.66");
        values["WaehrungISOCode"].Should().Be("EUR");
        values["WaehrungsSymbol"].Should().Be("€");
    }

    [Fact]
    public void Lade_und_Abladeadresse_der_ersten_Etappe_die_eine_hat()
    {
        // Etappe 2 steht im Modell vorne, zählt aber nach ihrer Nummer: Etappe 1 hat beide Adressen.
        var values = OfferPlaceholderCatalog.Values(OfferPrintTestData.Model());

        values["LadeOrt"].Should().Be("Windisch");
        values["LadeAdresse1"].Should().Be("Bahnhofstrasse 10");
        values["LadeStockwerk"].Should().Be("3. Stock");
        values["AbladeOrt"].Should().Be("Zürich");
        values["AbladeLand"].Should().Be("Schweiz");
    }

    [Fact]
    public void Werte_einer_Etappe_nehmen_deren_Adressen()
    {
        var model = OfferPrintTestData.Model();
        var stageTwo = model.Stages.Single(stage => stage.Id == OfferPrintTestData.StageTwoId);

        var values = OfferPlaceholderCatalog.ValuesForStage(model, stageTwo);

        values["LadeOrt"].Should().Be("Brugg");
        values["AbladeOrt"].Should().BeNull();
    }

    [Fact]
    public void Termine_je_Etappe_ohne_Option_eine_Zeile()
    {
        var model = OfferPrintTestData.Model() with
        {
            Stages =
            [
                .. OfferPrintTestData.Model().Stages,
                OfferPrintTestData.Stage(Guid.NewGuid(), 4, "Ohne Datum", null, false) with { DateTo = null },
                OfferPrintTestData.Stage(Guid.NewGuid(), 5, "Nur bis", null, false) with { DateTo = new DateOnly(2027, 1, 31) },
            ],
        };

        var values = OfferPlaceholderCatalog.Values(model);

        // Die Etappen 4 und 5 haben kein «Datum von» und werden im Druck zusammengelegt (F-20):
        // es zählt die erste, Etappe 4, ohne Datum; sie entfällt.
        values["Termine"].Should().Be("03.12.2026\n04.12.2026 - 04.03.2027");
    }

    [Fact]
    public void Verkehrstraeger_eins_bis_drei()
    {
        var model = OfferPrintTestData.Model() with
        {
            Carriers =
            [
                new OfferPrintCarrier { TypeText = "Seefracht FCL", VolumeM3 = 33.25m, WeightKg = 4250m, EtsDate = new DateOnly(2027, 1, 10), CollisCount = 120 },
                new OfferPrintCarrier { TypeText = "Luftfracht" },
            ],
        };

        var values = OfferPlaceholderCatalog.Values(model);

        values["Verkehrstraeger1"].Should().Be("Seefracht FCL");
        values["VolumenM31"].Should().Be("33.3");
        values["GewichtKG1"].Should().Be("4'250");
        values["ETSDatum1"].Should().Be("10.01.2027");
        values["AnzahlCollis1"].Should().Be("120");
        values["Verkehrstraeger2"].Should().Be("Luftfracht");
        values["VolumenM32"].Should().BeNull();
        values["Verkehrstraeger3"].Should().BeNull();
    }

    [Fact]
    public void Instruktionen_ist_die_Beschreibung_der_ersten_Etappe()
    {
        var model = OfferPrintTestData.Model();

        OfferPlaceholderCatalog.TextOf("Instruktionen", model).Should().Be("<p>Laden in [[LadeOrt]], Abladen in [[AbladeOrt]].</p>");
        OfferPlaceholderCatalog.TextOf("Einleitung", model).Should().Contain("Vielen Dank");
        OfferPlaceholderCatalog.TextOf("OffertNummer", model).Should().BeNull("keine Textmarke");
    }
}
