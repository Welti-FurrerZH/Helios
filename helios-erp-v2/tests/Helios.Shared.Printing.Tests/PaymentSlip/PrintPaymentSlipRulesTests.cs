using FluentAssertions;
using Helios.Shared.Application.Printing;

namespace Helios.Shared.Printing.Tests.PaymentSlip;

/// <summary>Die Prüfungen des Zahlteils als reine Funktionen (<see cref="PrintPaymentSlipRules"/>).</summary>
public sealed class PrintPaymentSlipRulesTests
{
    private static readonly PrintPaymentSlip Valid = PaymentSlipSamples.Qrr;

    // ---- IBAN ----

    [Theory]
    [InlineData(PaymentSlipSamples.QrIban)]
    [InlineData(PaymentSlipSamples.Iban)]
    [InlineData(PaymentSlipSamples.IbanLiechtenstein)]
    [InlineData(PaymentSlipSamples.QrIbanUpperBound)]
    [InlineData("CH73 3099 9000 0000 1234 5")]
    [InlineData("ch08319990000000a1b2c")]
    public void Gueltige_IBAN(string iban)
    {
        PrintPaymentSlipRules.IsValidIban(iban).Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("CH733099900000001234")] // 20 Stellen
    [InlineData("CH73309990000000123456")] // 22 Stellen
    [InlineData("CH7430999000000012345")] // Prüfziffern falsch
    [InlineData("CH7330999000000012354")] // zwei Ziffern vertauscht
    [InlineData("DE97999999990000012345")] // anderes Land (22 Stellen, Prüfziffern richtig)
    [InlineData("AT7330999000000012345")] // anderes Land
    [InlineData("CH733099A000000012345")] // Buchstabe in der Instituts-Identifikation
    [InlineData("CH73-0999000000012345")] // Sonderzeichen
    public void Ungueltige_IBAN(string? iban)
    {
        PrintPaymentSlipRules.IsValidIban(iban).Should().BeFalse();
    }

    [Theory]
    [InlineData(PaymentSlipSamples.QrIban, true)]
    [InlineData(PaymentSlipSamples.QrIbanLowerBound, true)] // 30000
    [InlineData(PaymentSlipSamples.QrIbanUpperBound, true)] // 31999
    [InlineData(PaymentSlipSamples.IbanBelowQrRange, false)] // 29999
    [InlineData(PaymentSlipSamples.IbanAboveQrRange, false)] // 32000
    [InlineData(PaymentSlipSamples.Iban, false)]
    [InlineData(PaymentSlipSamples.IbanLiechtenstein, false)]
    [InlineData("CH7430999000000012345", false)] // im Bereich, aber Prüfziffern falsch
    [InlineData("", false)]
    public void QR_IBAN_hat_die_Instituts_Identifikation_30000_bis_31999(string iban, bool expected)
    {
        PrintPaymentSlipRules.IsQrIban(iban).Should().Be(expected);
    }

    [Fact]
    public void Die_Konten_an_den_Grenzen_sind_gueltige_IBAN()
    {
        PrintPaymentSlipRules.IsValidIban(PaymentSlipSamples.QrIbanLowerBound).Should().BeTrue();
        PrintPaymentSlipRules.IsValidIban(PaymentSlipSamples.IbanBelowQrRange).Should().BeTrue();
        PrintPaymentSlipRules.IsValidIban(PaymentSlipSamples.IbanAboveQrRange).Should().BeTrue();
    }

    // ---- QR-Referenz ----

    [Theory]
    [InlineData("21000000000313947143000901", 7)]
    [InlineData("12345600012569650020000001", 7)]
    [InlineData("00000000012569650020000001", 9)]
    [InlineData("00000000000000000000000000", 0)]
    [InlineData("", 0)]
    public void Pruefziffer_Modulo_10_rekursiv(string digits, int expected)
    {
        PrintPaymentSlipRules.Mod10Recursive(digits).Should().Be(expected);
    }

    [Fact]
    public void Pruefziffer_wird_nur_ueber_Ziffern_gerechnet()
    {
        var act = () => PrintPaymentSlipRules.Mod10Recursive("12A4");

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(PaymentSlipSamples.QrReference, true)]
    [InlineData("12 34560 00125 69650 02000 00017", true)] // Leerraum stört nicht
    [InlineData("210000000003139471430009017", true)]
    [InlineData("123456000125696500200000018", false)] // Prüfziffer falsch
    [InlineData("12345600012569650020000001", false)] // 26 Stellen
    [InlineData("1234560001256965002000000170", false)] // 28 Stellen
    [InlineData("12345600012569650020000001A", false)] // nicht numerisch
    [InlineData("", false)]
    [InlineData(null, false)]
    public void QR_Referenz_hat_27_Ziffern_und_eine_Pruefziffer(string? reference, bool expected)
    {
        PrintPaymentSlipRules.IsValidQrReference(reference).Should().Be(expected);
    }

    // ---- Creditor Reference ----

    [Theory]
    [InlineData(PaymentSlipSamples.CreditorReference, true)]
    [InlineData("RF60 0001 2300 0000 0125 6965", true)]
    [InlineData("rf542026inv0001256965", true)] // Kleinbuchstaben stören nicht
    [InlineData("RF25A", true)] // kürzeste Form
    [InlineData("RF6100012300000001256965", false)] // Prüfziffern falsch
    [InlineData("RF60", false)] // zu kurz
    [InlineData("RF600001230000000125696500", false)] // 26 Stellen
    [InlineData("XX6000012300000001256965", false)] // beginnt nicht mit RF
    [InlineData("RFA000012300000001256965", false)] // Prüfziffern nicht numerisch
    [InlineData("RF60000123-0000001256965", false)] // Sonderzeichen
    [InlineData("", false)]
    public void Creditor_Reference_nach_ISO_11649(string reference, bool expected)
    {
        PrintPaymentSlipRules.IsValidCreditorReference(reference).Should().Be(expected);
    }

    // ---- Betrag ----

    [Fact]
    public void Betrag_von_einem_Rappen_bis_999_999_999_99_oder_leer()
    {
        PrintPaymentSlipRules.IsValidAmount(null).Should().BeTrue();
        PrintPaymentSlipRules.IsValidAmount(0.01m).Should().BeTrue();
        PrintPaymentSlipRules.IsValidAmount(999_999_999.99m).Should().BeTrue();
        PrintPaymentSlipRules.IsValidAmount(1949.7m).Should().BeTrue();

        PrintPaymentSlipRules.IsValidAmount(0m).Should().BeFalse();
        PrintPaymentSlipRules.IsValidAmount(0.009m).Should().BeFalse();
        PrintPaymentSlipRules.IsValidAmount(-5m).Should().BeFalse();
        PrintPaymentSlipRules.IsValidAmount(1_000_000_000m).Should().BeFalse();
        PrintPaymentSlipRules.IsValidAmount(10.005m).Should().BeFalse("drei Nachkommastellen werden nicht still gerundet");
    }

    // ---- Zeichenvorrat ----

    [Fact]
    public void Erlaubt_sind_die_lateinischen_Bloecke_und_wenige_Zusatzzeichen()
    {
        PrintPaymentSlipRules.DisallowedCharacters("Zürich, Genève & Bärn: «Müller + Söhne» @ 100 % ~").Should().BeEmpty();
        PrintPaymentSlipRules.DisallowedCharacters("Łódź Čapek Őrség Ğ ſ").Should().BeEmpty("Latin Extended-A");
        PrintPaymentSlipRules.DisallowedCharacters("\x0218\x0219\x021A\x021B \x20AC").Should().BeEmpty("Ș ș Ț ț und €");
    }

    [Fact]
    public void Nicht_erlaubte_Zeichen_werden_gemeldet_jedes_einmal()
    {
        PrintPaymentSlipRules.DisallowedCharacters("Жук и Жаба").Should().Equal('Ж', 'у', 'к', 'и', 'а', 'б');
        PrintPaymentSlipRules.DisallowedCharacters("Zeile 1\nZeile 2\tEnde").Should().Equal('\n', '\t');
        PrintPaymentSlipRules.DisallowedCharacters("a\x2013b \x201Ex\x201C \x2026").Should().Equal('\x2013', '\x201E', '\x201C', '\x2026');
        PrintPaymentSlipRules.DisallowedCharacters("ǅ \x0217 \x021C").Should().HaveCount(3, "nur U+0218 bis U+021B aus diesem Block");
        PrintPaymentSlipRules.DisallowedCharacters(null).Should().BeEmpty();
    }

    // ---- Schreibweisen ----

    [Fact]
    public void Schreibweisen_fuer_den_Druck()
    {
        PrintPaymentSlipRules.FormatIban("ch7330999000000012345").Should().Be("CH73 3099 9000 0000 1234 5");
        PrintPaymentSlipRules.FormatReference("QRR", PaymentSlipSamples.QrReference).Should().Be("12 34560 00125 69650 02000 00017");
        PrintPaymentSlipRules.FormatReference("SCOR", PaymentSlipSamples.CreditorReference).Should().Be("RF60 0001 2300 0000 0125 6965");
        PrintPaymentSlipRules.FormatReference("SCOR", "rf25a").Should().Be("RF25 A");
        PrintPaymentSlipRules.FormatReference("NON", "").Should().BeEmpty();
        PrintPaymentSlipRules.FormatAmount(1949.75m).Should().Be("1 949.75");
        PrintPaymentSlipRules.FormatAmount(1234567.8m).Should().Be("1 234 567.80");
        PrintPaymentSlipRules.FormatAmount(0.05m).Should().Be("0.05");
        PrintPaymentSlipRules.NormalizeAccount(" ch73 3099 9000 0000 1234 5 ").Should().Be(PaymentSlipSamples.QrIban);
    }

    // ---- Ganze Zahlteile ----

    [Fact]
    public void Gueltige_Zahlteile_haben_keinen_Befund()
    {
        PrintPaymentSlipRules.Validate(PaymentSlipSamples.Qrr).Should().BeEmpty();
        PrintPaymentSlipRules.Validate(PaymentSlipSamples.Scor).Should().BeEmpty();
        PrintPaymentSlipRules.Validate(PaymentSlipSamples.Blank).Should().BeEmpty();
        PrintPaymentSlipRules.Validate(Valid with { Account = "CH73 3099 9000 0000 1234 5", CurrencyIsoCode = "chf", ReferenceType = "qrr" })
            .Should().BeEmpty("Leerraum im Konto und Kleinschreibung der Kürzel stören nicht");
        PrintPaymentSlipRules.Validate(PaymentSlipSamples.Scor with { Account = PaymentSlipSamples.IbanLiechtenstein }).Should().BeEmpty();
    }

    [Fact]
    public void Konto_wird_geprueft()
    {
        Findings(Valid with { Account = "" }).Should().Contain("Das Konto (IBAN) fehlt.");
        Findings(Valid with { Account = "DE97999999990000012345" }).Should().Contain(finding => finding.Contains("CH oder LI"));
        Findings(Valid with { Account = "CH733099900000001234" }).Should().Contain("Die IBAN hat 20 statt 21 Stellen.");
        Findings(Valid with { Account = "CH7430999000000012345" }).Should().Contain("Die Prüfziffern der IBAN stimmen nicht.");
    }

    [Theory]
    [InlineData("USD")]
    [InlineData("")]
    [InlineData("CH")]
    public void Waehrung_ist_CHF_oder_EUR(string currency)
    {
        Findings(Valid with { CurrencyIsoCode = currency }).Should().ContainSingle().Which.Should().Contain("CHF und EUR");
        PrintPaymentSlipRules.Validate(Valid with { CurrencyIsoCode = "EUR" }).Should().BeEmpty();
    }

    [Fact]
    public void Betrag_wird_geprueft()
    {
        Findings(Valid with { Amount = 0m }).Should().ContainSingle().Which.Should().Contain("0.01 und 999'999'999.99");
        Findings(Valid with { Amount = 1_000_000_000m }).Should().ContainSingle().Which.Should().Contain("0.01 und 999'999'999.99");
        Findings(Valid with { Amount = 1.234m }).Should().ContainSingle().Which.Should().Contain("Nachkommastellen");
    }

    [Fact]
    public void IBAN_Art_und_Referenzart_muessen_zusammenpassen()
    {
        Findings(Valid with { Account = PaymentSlipSamples.Iban })
            .Should().ContainSingle().Which.Should().Contain("QR-Referenz (QRR) verlangt eine QR-IBAN");
        Findings(PaymentSlipSamples.Scor with { Account = PaymentSlipSamples.QrIban })
            .Should().ContainSingle().Which.Should().Contain("QR-IBAN verlangt die QR-Referenz");
        Findings(PaymentSlipSamples.Blank with { Account = PaymentSlipSamples.QrIban })
            .Should().ContainSingle().Which.Should().Contain("QR-IBAN verlangt die QR-Referenz");
    }

    [Fact]
    public void Referenz_wird_nach_ihrer_Art_geprueft()
    {
        Findings(Valid with { Reference = "123456000125696500200000018", ReferenceDisplay = "" })
            .Should().ContainSingle().Which.Should().Be("Die Prüfziffer der QR-Referenz stimmt nicht.");
        Findings(Valid with { Reference = "12345600012569650020000001", ReferenceDisplay = "" })
            .Should().ContainSingle().Which.Should().Be("Die QR-Referenz hat 26 statt 27 Stellen.");
        Findings(Valid with { Reference = "", ReferenceDisplay = "" })
            .Should().ContainSingle().Which.Should().Be("Die QR-Referenz fehlt.");
        Findings(PaymentSlipSamples.Scor with { Reference = "RF6100012300000001256965" })
            .Should().ContainSingle().Which.Should().Be("Die Prüfziffern der Creditor Reference stimmen nicht.");
        Findings(PaymentSlipSamples.Blank with { Reference = "4711" })
            .Should().ContainSingle().Which.Should().Contain("NON");
        Findings(Valid with { ReferenceType = "ESR" })
            .Should().ContainSingle().Which.Should().Contain("«ESR» ist unbekannt");
        Findings(Valid with { ReferenceType = "" })
            .Should().ContainSingle().Which.Should().Contain("Die Referenzart fehlt");
    }

    [Fact]
    public void Gedruckte_Referenz_muss_der_Referenz_entsprechen()
    {
        PrintPaymentSlipRules.Validate(Valid with { ReferenceDisplay = "123456 00012 56965 00200 00001 7" }).Should().BeEmpty("die Gruppen sind frei");
        Findings(Valid with { ReferenceDisplay = "12 34560 00125 69650 02000 00018" })
            .Should().ContainSingle().Which.Should().Be("Die gedruckte Referenz weicht von der Referenz ab.");
    }

    [Fact]
    public void Pflichtfelder_des_Zahlungsempfaengers()
    {
        Findings(Valid with { Creditor = null! }).Should().Contain("Der Zahlungsempfänger fehlt.");
        Findings(Valid with { Creditor = new("", "", "", "", "", "") }).Should().Contain("Der Zahlungsempfänger fehlt.");
        Findings(Valid with { Creditor = PaymentSlipSamples.Creditor with { Name = " " } })
            .Should().ContainSingle().Which.Should().Be("Zahlungsempfänger: Der Name fehlt.");
        Findings(Valid with { Creditor = PaymentSlipSamples.Creditor with { PostalCode = "" } })
            .Should().ContainSingle().Which.Should().Be("Zahlungsempfänger: Die Postleitzahl fehlt.");
        Findings(Valid with { Creditor = PaymentSlipSamples.Creditor with { City = "" } })
            .Should().ContainSingle().Which.Should().Be("Zahlungsempfänger: Der Ort fehlt.");
        Findings(Valid with { Creditor = PaymentSlipSamples.Creditor with { CountryIsoCode = "" } })
            .Should().ContainSingle().Which.Should().Be("Zahlungsempfänger: Das Land fehlt.");
        Findings(Valid with { Creditor = PaymentSlipSamples.Creditor with { CountryIsoCode = "CHE" } })
            .Should().ContainSingle().Which.Should().Contain("kein ISO-Code aus zwei Buchstaben");

        PrintPaymentSlipRules.Validate(Valid with { Creditor = PaymentSlipSamples.Creditor with { Street = "", HouseNumber = "" } })
            .Should().BeEmpty("Strasse und Hausnummer dürfen fehlen");
    }

    [Fact]
    public void Pflichtfelder_des_Zahlungspflichtigen_gelten_nur_wenn_er_angegeben_ist()
    {
        PrintPaymentSlipRules.Validate(Valid with { Debtor = null }).Should().BeEmpty();
        PrintPaymentSlipRules.Validate(Valid with { Debtor = new("", " ", "", "", "", "") }).Should().BeEmpty("ganz leer gilt als nicht angegeben");

        Findings(Valid with { Debtor = PaymentSlipSamples.Debtor with { Name = "" } })
            .Should().ContainSingle().Which.Should().Be("Zahlungspflichtiger: Der Name fehlt.");
        Findings(Valid with { Debtor = new("Muster Immobilien AG", "", "", "", "", "") })
            .Should().BeEquivalentTo(
                "Zahlungspflichtiger: Die Postleitzahl fehlt.",
                "Zahlungspflichtiger: Der Ort fehlt.",
                "Zahlungspflichtiger: Das Land fehlt.");
    }

    [Fact]
    public void Hoechstlaengen_der_Felder()
    {
        var longest = new PrintPaymentParty(new string('N', 70), new string('S', 70), new string('1', 16), new string('9', 16), new string('O', 35), "CH");
        PrintPaymentSlipRules.Validate(Valid with { Creditor = longest, Debtor = longest, Message = new string('M', 140) }).Should().BeEmpty();

        Findings(Valid with { Creditor = longest with { Name = new string('N', 71) } })
            .Should().ContainSingle().Which.Should().Be("Zahlungsempfänger: Der Name ist länger als 70 Zeichen (71).");
        Findings(Valid with { Creditor = longest with { Street = new string('S', 71) } }).Should().ContainSingle().Which.Should().Contain("Die Strasse ist länger als 70");
        Findings(Valid with { Creditor = longest with { HouseNumber = new string('1', 17) } }).Should().ContainSingle().Which.Should().Contain("Die Hausnummer ist länger als 16");
        Findings(Valid with { Debtor = longest with { PostalCode = new string('9', 17) } }).Should().ContainSingle().Which.Should().Contain("Zahlungspflichtiger: Die Postleitzahl ist länger als 16");
        Findings(Valid with { Debtor = longest with { City = new string('O', 36) } }).Should().ContainSingle().Which.Should().Contain("Der Ort ist länger als 35");
        Findings(Valid with { Message = new string('M', 141) }).Should().ContainSingle().Which.Should().Be("Die Mitteilung ist länger als 140 Zeichen (141).");
    }

    [Fact]
    public void Nicht_erlaubte_Zeichen_fuehren_zu_einem_Befund_statt_still_zu_verschwinden()
    {
        Findings(Valid with { Debtor = PaymentSlipSamples.Debtor with { Name = "Жук AG" } })
            .Should().ContainSingle().Which.Should().StartWith("Zahlungspflichtiger: Der Name enthält nicht erlaubte Zeichen: «Ж» U+0416");
        Findings(Valid with { Message = "Zeile 1\nZeile 2" })
            .Should().ContainSingle().Which.Should().Be("Die Mitteilung enthält nicht erlaubte Zeichen: U+000A.");
        Findings(Valid with { Creditor = PaymentSlipSamples.Creditor with { City = "Zürich \x2013 Nord" } })
            .Should().ContainSingle().Which.Should().Contain("Der Ort enthält nicht erlaubte Zeichen").And.Contain("U+2013");
    }

    [Fact]
    public void Mehrere_Maengel_ergeben_mehrere_Befunde()
    {
        var findings = Findings(Valid with { Account = "", CurrencyIsoCode = "USD", Amount = 0m, Reference = "1", ReferenceDisplay = "" });

        findings.Should().HaveCount(4);
    }

    private static IReadOnlyList<string> Findings(PrintPaymentSlip slip)
    {
        var findings = PrintPaymentSlipRules.Validate(slip);
        findings.Should().NotBeEmpty();
        return findings;
    }
}
