using FluentAssertions;
using Helios.Modules.SystemAdmin.Domain.Companies;
using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Tests.Companies;

public sealed class CompanyTests
{
    private static readonly Guid Currency = Guid.NewGuid();

    private static Company Create() => Company.Create(TenantId.New(), "Muster Umzüge AG", isLoginAllowed: true, legacyId: 1);

    /// <summary>Ein vollständig ausgefülltes Formular.</summary>
    private static CompanyProfile FullProfile() => new()
    {
        Name = "  Muster Umzüge AG ",
        Business = " Umzüge und Lagerung ",
        CurrencyId = Currency,
        VatNumber = " CHE-123.456.789 MWST ",
        IsInvoiceValueDateEditable = true,
        PeriodClosingDate = new DateOnly(2025, 12, 31),
        QrIban = "ch44 3199 9123 0008 8901 2",
        PostAccountNumber = 10123456,
        PostAccountDisplay = "01-12345-6",
        EsrRecordType = 1,
        PaymentReferencePrefix = " 7 ",
        OmitCustomerInPaymentReference = true,
        AdvertisementText = "\r\nZeile 1\r\nZeile 2\u0007 \n",
        RedPaperPrinter = "Drucker 1",
        BluePaperPrinter = "Drucker 2",
        InvoicePrinter = "Drucker 3",
        DocumentPath = @"\\server\dokumente",
        TemplatePath = @"\\server\vorlagen",
        SavePath = @"\\server\ablage",
        ContactPerson = "Anna\tMuster",
        Street = "Bahnhofstrasse",
        HouseNumber = "12a",
        PostalCode = "8000",
        City = "Zürich",
        State = "ZH",
        Phone = "+41 44 000 00 00",
        Phone2 = "+41 44 000 00 01",
        Mobile = "+41 79 000 00 00",
        Fax = "+41 44 000 00 02",
        Email = " info@example.ch ",
        Website = "https://example.ch",
    };

    [Fact]
    public void Create_bleibt_wie_fuer_die_Anmeldung_und_laesst_die_uebrigen_Angaben_leer()
    {
        var id = TenantId.New();

        var company = Company.Create(id, "  Muster AG ", isLoginAllowed: true, legacyId: 3);

        company.Id.Should().Be(id);
        company.Name.Should().Be("Muster AG");
        company.IsLoginAllowed.Should().BeTrue();
        company.LegacyId.Should().Be(3);
        company.ToProfile().Should().Be(new CompanyProfile
        {
            Name = "Muster AG",
            Business = string.Empty,
            VatNumber = string.Empty,
            QrIban = string.Empty,
            PostAccountDisplay = string.Empty,
            PaymentReferencePrefix = string.Empty,
            AdvertisementText = string.Empty,
            RedPaperPrinter = string.Empty,
            BluePaperPrinter = string.Empty,
            InvoicePrinter = string.Empty,
            DocumentPath = string.Empty,
            TemplatePath = string.Empty,
            SavePath = string.Empty,
            ContactPerson = string.Empty,
            Street = string.Empty,
            HouseNumber = string.Empty,
            PostalCode = string.Empty,
            City = string.Empty,
            State = string.Empty,
            Phone = string.Empty,
            Phone2 = string.Empty,
            Mobile = string.Empty,
            Fax = string.Empty,
            Email = string.Empty,
            Website = string.Empty,
        });
    }

    [Fact]
    public void Change_aendert_nur_Name_und_Anmeldung()
    {
        var company = Create();
        company.ChangeProfile(FullProfile());

        company.Change("Neuer Name", isLoginAllowed: false);

        company.Name.Should().Be("Neuer Name");
        company.IsLoginAllowed.Should().BeFalse();
        company.City.Should().Be("Zürich");
    }

    [Fact]
    public void ChangeProfile_uebernimmt_alle_Angaben_bereinigt()
    {
        var company = Create();

        company.ChangeProfile(FullProfile());

        company.Name.Should().Be("Muster Umzüge AG");
        company.Business.Should().Be("Umzüge und Lagerung");
        company.CurrencyId.Should().Be(Currency);
        company.VatNumber.Should().Be("CHE-123.456.789 MWST");
        company.IsInvoiceValueDateEditable.Should().BeTrue();
        company.PeriodClosingDate.Should().Be(new DateOnly(2025, 12, 31));
        company.QrIban.Should().Be("CH4431999123000889012", "die IBAN wird ohne Leerzeichen und gross gespeichert");
        company.PostAccountNumber.Should().Be(10123456);
        company.PostAccountDisplay.Should().Be("01-12345-6");
        company.EsrRecordType.Should().Be(1);
        company.PaymentReferencePrefix.Should().Be("7");
        company.OmitCustomerInPaymentReference.Should().BeTrue();
        company.AdvertisementText.Should().Be("Zeile 1\nZeile 2", "Zeilenumbrüche werden vereinheitlicht, Steuerzeichen entfernt");
        company.RedPaperPrinter.Should().Be("Drucker 1");
        company.BluePaperPrinter.Should().Be("Drucker 2");
        company.InvoicePrinter.Should().Be("Drucker 3");
        company.DocumentPath.Should().Be(@"\\server\dokumente");
        company.TemplatePath.Should().Be(@"\\server\vorlagen");
        company.SavePath.Should().Be(@"\\server\ablage");
        company.ContactPerson.Should().Be("Anna Muster", "einzeilige Felder enthalten keine Steuerzeichen");
        company.Street.Should().Be("Bahnhofstrasse");
        company.HouseNumber.Should().Be("12a");
        company.PostalCode.Should().Be("8000");
        company.City.Should().Be("Zürich");
        company.State.Should().Be("ZH");
        company.Phone.Should().Be("+41 44 000 00 00");
        company.Phone2.Should().Be("+41 44 000 00 01");
        company.Mobile.Should().Be("+41 79 000 00 00");
        company.Fax.Should().Be("+41 44 000 00 02");
        company.Email.Should().Be("info@example.ch");
        company.Website.Should().Be("https://example.ch");
        company.IsLoginAllowed.Should().BeTrue("die Markierung gehört nicht zu den Angaben der Maske");
        company.LegacyId.Should().Be(1);
    }

    [Fact]
    public void ToProfile_liefert_den_gespeicherten_Stand_der_sich_unveraendert_wieder_speichern_laesst()
    {
        var company = Create();
        company.ChangeProfile(FullProfile());
        var stored = company.ToProfile();

        company.ChangeProfile(stored);

        company.ToProfile().Should().Be(stored);
    }

    [Fact]
    public void ChangeProfile_leert_fehlende_Angaben()
    {
        var company = Create();
        company.ChangeProfile(FullProfile());

        company.ChangeProfile(new CompanyProfile { Name = "Muster AG", CurrencyId = Guid.Empty });

        company.Business.Should().BeEmpty();
        company.CurrencyId.Should().BeNull("eine leere Id bedeutet keine Währung");
        company.QrIban.Should().BeEmpty();
        company.PostAccountNumber.Should().BeNull();
        company.EsrRecordType.Should().BeNull();
        company.PeriodClosingDate.Should().BeNull();
        company.IsInvoiceValueDateEditable.Should().BeFalse();
        company.OmitCustomerInPaymentReference.Should().BeFalse();
        company.Email.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Name_ist_erforderlich(string? name)
    {
        var company = Create();

        var act = () => company.ChangeProfile(FullProfile() with { Name = name });

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.company.name_invalid");
    }

    [Theory]
    [InlineData("CH93 0076 2011 6238 5295 8")] // Prüfziffer falsch
    [InlineData("CH93-0076-2011")]
    [InlineData("12345678901234567890")]
    [InlineData("HP LaserJet")]
    public void QrIban_muss_eine_gueltige_IBAN_sein(string iban)
    {
        var company = Create();

        var act = () => company.ChangeProfile(FullProfile() with { QrIban = iban });

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.company.qr_iban_invalid");
    }

    [Theory]
    [InlineData("CH93 0076 2011 6238 5295 7", true)]
    [InlineData("CH4431999123000889012", true)]
    [InlineData("DE89370400440532013000", true)]
    [InlineData("CH9300762011623852958", false)]
    [InlineData("ch9300762011623852957", false)] // nicht in der gespeicherten Form
    [InlineData("", false)]
    public void Iban_prueft_Aufbau_und_Pruefziffer(string text, bool expected)
    {
        var normalized = text.Contains(' ', StringComparison.Ordinal) ? Iban.Normalize(text) : text;

        Iban.IsValid(normalized).Should().Be(expected);
    }

    [Theory]
    [InlineData("info")]
    [InlineData("@example.ch")]
    [InlineData("info@")]
    [InlineData("a@b@c.ch")]
    [InlineData("in fo@example.ch")]
    public void Email_muss_wie_eine_Adresse_aussehen(string email)
    {
        var company = Create();

        var act = () => company.ChangeProfile(FullProfile() with { Email = email });

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.company.email_invalid");
    }

    [Theory]
    [InlineData("7a")]
    [InlineData("1 2")]
    [InlineData("12345678901")]
    public void Vorsatz_der_Zahlungsreferenz_besteht_aus_hoechstens_zehn_Ziffern(string prefix)
    {
        var company = Create();

        var act = () => company.ChangeProfile(FullProfile() with { PaymentReferencePrefix = prefix });

        act.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.company.payment_reference_prefix_invalid");
    }

    [Fact]
    public void Postkonto_und_Belegart_haben_Grenzen()
    {
        var company = Create();

        var negativeAccount = () => company.ChangeProfile(FullProfile() with { PostAccountNumber = -1 });
        var longAccount = () => company.ChangeProfile(FullProfile() with { PostAccountNumber = Company.PostAccountNumberMax + 1 });
        var recordType = () => company.ChangeProfile(FullProfile() with { EsrRecordType = 100 });

        negativeAccount.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.company.post_account_number_invalid");
        longAccount.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.company.post_account_number_invalid");
        recordType.Should().Throw<BusinessRuleViolationException>()
            .Which.Rule.Should().Be("systemadmin.company.esr_record_type_invalid");
    }

    [Fact]
    public void Hoechstlaengen_gelten_und_werden_ausgeschoepft()
    {
        var company = Create();
        var longest = FullProfile() with
        {
            Business = new string('b', Company.BusinessMaxLength),
            AdvertisementText = new string('w', Company.AdvertisementTextMaxLength),
            SavePath = new string('p', Company.PathMaxLength),
            Website = new string('u', Company.WebsiteMaxLength),
        };

        company.ChangeProfile(longest);
        var business = () => company.ChangeProfile(longest with { Business = new string('b', Company.BusinessMaxLength + 1) });
        var text = () => company.ChangeProfile(longest with { AdvertisementText = new string('w', Company.AdvertisementTextMaxLength + 1) });
        var path = () => company.ChangeProfile(longest with { SavePath = new string('p', Company.PathMaxLength + 1) });
        var city = () => company.ChangeProfile(longest with { City = new string('o', Company.CityMaxLength + 1) });

        business.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.company.business_invalid");
        text.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.company.advertisement_text_invalid");
        path.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.company.save_path_invalid");
        city.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("systemadmin.company.city_invalid");
    }

    [Fact]
    public void Nach_einem_Fehler_ist_die_Firma_unveraendert()
    {
        var company = Create();
        company.ChangeProfile(FullProfile());
        var before = company.ToProfile();

        // Der Fehler steckt im letzten geprüften Feld; alle anderen Werte wären gültig.
        var act = () => company.ChangeProfile(new CompanyProfile { Name = "Anderer Name", City = "Bern", Website = new string('u', Company.WebsiteMaxLength + 1) });

        act.Should().Throw<BusinessRuleViolationException>();
        company.ToProfile().Should().Be(before);
    }

    [Fact]
    public void LinkLegacyReferences_setzt_nur_die_genannten_Verweise()
    {
        var company = Create();

        company.LinkLegacyReferences(languageId: 2, priceListId: 83, countryId: null, contactId: 5);
        company.LinkLegacyReferences(languageId: null, priceListId: null, countryId: 41, contactId: null);

        company.LanguageLegacyId.Should().Be(2);
        company.PriceListLegacyId.Should().Be(83);
        company.CountryLegacyId.Should().Be(41);
        company.ContactLegacyId.Should().Be(5);
    }
}
