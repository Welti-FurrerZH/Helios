using FluentAssertions;
using Helios.Modules.Finance.Domain.Banks;
using Helios.Modules.Finance.Domain.Currencies;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Finance.Tests.Banks;

public sealed class BankTests
{
    internal const string ValidIban = "CH9300762011623852957";
    internal const string ValidQrIban = "CH4431999123000889012";
    internal const string ValidGermanIban = "DE89370400440532013000";

    private static BankDetails Details() =>
        new()
        {
            Name = "Zürcher Kantonalbank",
            AccountHolder = "Muster Transport AG",
            City = "Zürich",
            Iban = ValidIban,
        };

    // ---- Formate -----------------------------------------------------------

    [Theory]
    [InlineData("CH93 0076 2011 6238 5295 7")]
    [InlineData("ch9300762011623852957")]
    [InlineData("LI21 0881 0000 2324 013A A")]
    [InlineData("DE89 3704 0044 0532 0130 00")]
    public void IsValidIban_erkennt_gueltige_IBAN(string iban)
    {
        BankFormats.IsValidIban(iban).Should().BeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("CH93 0076 2011 6238 5295 8")] // falsche Prüfziffer
    [InlineData("CH93 0076 2011 6238 5295")] // CH mit 20 statt 21 Zeichen
    [InlineData("1234 0076 2011 6238 5295 7")] // kein Ländercode
    [InlineData("CH93-0076-2011-6238-5295-7")] // Bindestriche gehören nicht in eine IBAN
    [InlineData("CH93 0076 2011 6238 5295 7 0000 0000 0000 0000")] // zu lang
    public void IsValidIban_lehnt_ungueltige_IBAN_ab(string? iban)
    {
        BankFormats.IsValidIban(iban).Should().BeFalse();
    }

    [Fact]
    public void IsValidQrIban_verlangt_eine_IID_von_30000_bis_31999()
    {
        BankFormats.IsValidQrIban("CH44 3199 9123 0008 8901 2").Should().BeTrue();
        BankFormats.IsValidQrIban("CH21 3080 8001 2345 6782 7").Should().BeTrue();
        BankFormats.IsValidQrIban(ValidIban).Should().BeFalse("die IID 00762 liegt nicht im QR-Bereich");
        BankFormats.IsValidQrIban(ValidGermanIban).Should().BeFalse("eine QR-IBAN gibt es nur für CH und LI");
        BankFormats.IsValidQrIban("CH45 3199 9123 0008 8901 2").Should().BeFalse("die Prüfziffer stimmt nicht");
    }

    [Fact]
    public void FormatInGroupsOfFour_gliedert_fuer_die_Anzeige()
    {
        BankFormats.FormatInGroupsOfFour(ValidIban).Should().Be("CH93 0076 2011 6238 5295 7");
        BankFormats.FormatInGroupsOfFour(" ch93 00762011 6238 52957 ").Should().Be("CH93 0076 2011 6238 5295 7");
        BankFormats.FormatInGroupsOfFour(ValidGermanIban).Should().Be("DE89 3704 0044 0532 0130 00");
        BankFormats.FormatInGroupsOfFour(null).Should().BeEmpty();
    }

    [Theory]
    [InlineData("ZKBKCHZZ", true)]
    [InlineData("zkbkchzz80a", true)]
    [InlineData("POFICHBEXXX", true)]
    [InlineData("ZKBKCHZ", false)]
    [InlineData("ZKBKCHZZ80", false)]
    [InlineData("ZKB1CHZZ", false)]
    [InlineData("", false)]
    public void IsValidBic_prueft_Laenge_und_Aufbau(string bic, bool expected)
    {
        BankFormats.IsValidBic(bic).Should().Be(expected);
    }

    [Theory]
    [InlineData("01-162-8", "01-162-8")]
    [InlineData("010001628", "01-162-8")]
    [InlineData(" 01-039139-1 ", "01-39139-1")]
    public void TryNormalizePostalAccount_bringt_gueltige_Nummern_in_die_Form_mit_Bindestrichen(string input, string expected)
    {
        BankFormats.TryNormalizePostalAccount(input, out var normalized).Should().BeTrue();
        normalized.Should().Be(expected);
    }

    [Theory]
    [InlineData("01-162-9")] // falsche Prüfziffer
    [InlineData("1-162-8")]
    [InlineData("01-1234567-8")]
    [InlineData("0100016")]
    [InlineData("AB-162-8")]
    [InlineData("")]
    public void TryNormalizePostalAccount_lehnt_ungueltige_Nummern_ab(string input)
    {
        BankFormats.TryNormalizePostalAccount(input, out var normalized).Should().BeFalse();
        normalized.Should().BeEmpty();
    }

    // ---- Anlegen und Ändern ------------------------------------------------

    [Fact]
    public void Create_normalisiert_Eingaben()
    {
        var currencyId = CurrencyDefinitionId.New();
        var bank = Bank.Create(BankId.New(), new BankDetails
        {
            Name = "  Zürcher Kantonalbank ",
            AccountHolder = " Muster Transport AG ",
            Street = " Bahnhofstrasse 9 ",
            PostalCode = " 8001 ",
            City = " Zürich ",
            CurrencyId = currencyId,
            AccountNumber = " 1100-1234.567 ",
            Iban = " ch93 0076 2011 6238 5295 7 ",
            Bic = " zkbkchzz80a ",
            ClearingNumber = 700,
            QrIban = "ch44 3199 9123 0008 8901 2",
            ReferenceCustomerId = " 123456 ",
            UseQrReference = true,
            PostalAccountNumber = "010001628",
            EsrCustomerId = 0,
            EsrRecordType = 1,
            ReferenceGroupSize = 5,
        });

        bank.Name.Should().Be("Zürcher Kantonalbank");
        bank.AccountHolder.Should().Be("Muster Transport AG");
        bank.Street.Should().Be("Bahnhofstrasse 9");
        bank.PostalCode.Should().Be("8001");
        bank.City.Should().Be("Zürich");
        bank.CurrencyId.Should().Be(currencyId);
        bank.AccountNumber.Should().Be("1100-1234.567");
        bank.Iban.Should().Be(ValidIban, "die IBAN wird ohne Leerzeichen gespeichert");
        bank.IbanFormatted.Should().Be("CH93 0076 2011 6238 5295 7");
        bank.Bic.Should().Be("ZKBKCHZZ80A");
        bank.ClearingNumber.Should().Be(700);
        bank.QrIban.Should().Be(ValidQrIban);
        bank.QrIbanFormatted.Should().Be("CH44 3199 9123 0008 8901 2");
        bank.ReferenceCustomerId.Should().Be("123456");
        bank.UseQrReference.Should().BeTrue();
        bank.PostalAccountNumber.Should().Be("01-162-8");
        bank.EsrCustomerId.Should().BeNull("0 bedeutet im Altsystem «leer»");
        bank.EsrRecordType.Should().Be(1);
        bank.ReferenceGroupSize.Should().Be(5);
        bank.LegacyId.Should().BeNull();
        bank.FindRuleViolations().Should().BeEmpty();
    }

    [Fact]
    public void Create_kommt_mit_dem_Namen_allein_aus()
    {
        var bank = Bank.Create(BankId.New(), new BankDetails { Name = "Kasse" });

        bank.Iban.Should().BeEmpty();
        bank.QrIban.Should().BeEmpty();
        bank.Bic.Should().BeEmpty();
        bank.CurrencyId.Should().BeNull();
        bank.IbanFormatted.Should().BeEmpty();
    }

    [Fact]
    public void Create_behandelt_eine_leere_Waehrungs_Id_als_keine_Waehrung()
    {
        var bank = Bank.Create(BankId.New(), Details() with { CurrencyId = CurrencyDefinitionId.Empty });

        bank.CurrencyId.Should().BeNull();
    }

    [Fact]
    public void Create_lehnt_leere_Id_ab()
    {
        var act = () => Bank.Create(BankId.Empty, Details());

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Create_erlaubt_eine_auslaendische_IBAN()
    {
        var bank = Bank.Create(BankId.New(), Details() with { Iban = "DE89 3704 0044 0532 0130 00" });

        bank.Iban.Should().Be(ValidGermanIban);
    }

    public static TheoryData<BankDetails, string> InvalidDetails() =>
        new()
        {
            { Details() with { Name = "  " }, "finance.bank.name_required" },
            { Details() with { Name = new string('x', Bank.NameMaxLength + 1) }, "finance.bank.name_too_long" },
            { Details() with { Iban = "CH93 0076 2011 6238 5295 8" }, "finance.bank.iban_invalid" },
            { Details() with { Iban = ValidQrIban }, "finance.bank.iban_is_qr_iban" },
            { Details() with { QrIban = "CH44 3199 9123 0008 8901 3" }, "finance.bank.qr_iban_invalid" },
            { Details() with { QrIban = ValidIban }, "finance.bank.qr_iban_not_qr" },
            { Details() with { Bic = "ZKB" }, "finance.bank.bic_invalid" },
            { Details() with { ReferenceCustomerId = "12A" }, "finance.bank.reference_customer_id_invalid" },
            { Details() with { ReferenceCustomerId = "1234567" }, "finance.bank.reference_customer_id_invalid" },
            { Details() with { PostalAccountNumber = "01-162-9" }, "finance.bank.postal_account_invalid" },
            { Details() with { ClearingNumber = -1 }, "finance.bank.clearing_number_out_of_range" },
            { Details() with { ClearingNumber = 100_000 }, "finance.bank.clearing_number_out_of_range" },
            { Details() with { EsrCustomerId = -1 }, "finance.bank.esr_customer_id_negative" },
            { Details() with { EsrRecordType = 100 }, "finance.bank.esr_record_type_out_of_range" },
            { Details() with { ReferenceGroupSize = 28 }, "finance.bank.reference_group_size_out_of_range" },
        };

    [Theory]
    [MemberData(nameof(InvalidDetails))]
    public void Create_lehnt_Regelverletzungen_ab(BankDetails details, string rule)
    {
        var act = () => Bank.Create(BankId.New(), details);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be(rule);
    }

    [Fact]
    public void Change_ersetzt_alle_Angaben_und_laesst_bei_einem_Fehler_alles_unveraendert()
    {
        var bank = Bank.Create(BankId.New(), Details());

        bank.Change(new BankDetails { Name = "PostFinance", QrIban = ValidQrIban, UseQrReference = true });

        bank.Name.Should().Be("PostFinance");
        bank.AccountHolder.Should().BeEmpty();
        bank.Iban.Should().BeEmpty();
        bank.QrIban.Should().Be(ValidQrIban);
        bank.UseQrReference.Should().BeTrue();

        var act = () => bank.Change(new BankDetails { Name = "Andere Bank", Iban = "CH00" });

        act.Should().Throw<BusinessRuleViolationException>();
        bank.Name.Should().Be("PostFinance", "eine abgelehnte Änderung ändert nichts");
    }

    [Fact]
    public void Meldungen_der_Regeln_nennen_die_Kontonummer_nicht()
    {
        const string wrongIban = "CH9300762011623852958";

        var violations = BankRules.Check(Details() with { Iban = wrongIban, QrIban = wrongIban });

        violations.Should().HaveCount(2);
        violations.Should().OnlyContain(violation => !violation.Message.Contains(wrongIban, StringComparison.Ordinal));
        (Details() with { Iban = wrongIban }).ToString().Should().NotContain(wrongIban, "die Textform kann in ein Protokoll geraten");
    }

    // ---- Übernahme aus dem Altsystem ---------------------------------------

    [Fact]
    public void ImportLegacy_uebernimmt_auch_Angaben_die_die_Regeln_verletzen_und_meldet_sie()
    {
        var bank = Bank.ImportLegacy(
            BankId.New(),
            new BankDetails { Name = null, Iban = " ch93 0076 2011 6238 5295 8 ", Bic = "zkb", QrIban = ValidIban, ClearingNumber = 0 },
            legacyId: 3);

        bank.LegacyId.Should().Be(3);
        bank.Name.Should().BeEmpty();
        bank.Iban.Should().Be("CH9300762011623852958", "auch eine ungültige IBAN wird bereinigt gespeichert");
        bank.Bic.Should().Be("ZKB");
        bank.ClearingNumber.Should().BeNull();
        bank.FindRuleViolations().Select(violation => violation.Rule).Should().BeEquivalentTo(
            "finance.bank.name_required",
            "finance.bank.iban_invalid",
            "finance.bank.qr_iban_not_qr",
            "finance.bank.bic_invalid");
    }

    [Fact]
    public void ImportLegacy_lehnt_nur_ab_was_die_Tabelle_nicht_aufnehmen_kann()
    {
        var act = () => Bank.ImportLegacy(
            BankId.New(), new BankDetails { Name = new string('x', Bank.NameMaxLength + 1) }, legacyId: 4);

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("finance.bank.name_too_long");
    }

    [Fact]
    public void Eine_uebernommene_Bank_mit_Regelverletzung_muss_beim_Aendern_berichtigt_werden()
    {
        var bank = Bank.ImportLegacy(BankId.New(), new BankDetails { Name = "Altbank", Iban = "CH00" }, legacyId: 5);

        var unchanged = () => bank.Change(bank.ToDetails() with { Name = "Altbank AG" });
        unchanged.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("finance.bank.iban_invalid");

        bank.Change(bank.ToDetails() with { Name = "Altbank AG", Iban = ValidIban });
        bank.Iban.Should().Be(ValidIban);
        bank.LegacyId.Should().Be(5, "der Schlüssel des Altsystems bleibt erhalten");
    }
}
