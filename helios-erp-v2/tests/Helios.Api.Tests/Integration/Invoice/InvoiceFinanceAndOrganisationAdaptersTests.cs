using FluentAssertions;
using Helios.Modules.Document.Application.PrintLayouts;
using Helios.Modules.Document.Application.Templates;
using Helios.Modules.Finance.Application.Banks;
using Helios.Modules.Finance.Application.Currencies;
using Helios.Modules.Finance.Application.LedgerAccounts;
using Helios.Modules.Finance.Application.Vat;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Quotation.Application.MailTexts;
using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Application.Types;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;

namespace Helios.Api.Tests.Integration.Invoice;

/// <summary>
/// Adapter Rechnung → Finanzen, Systemverwaltung und Dokumente, Ports P-R6 bis P-R8
/// (<c>Integration/Invoice/Finance|Organisation|Documents/</c>). Alle Namen und Kontoangaben sind
/// erfunden und keine gültigen Konten.
/// </summary>
public sealed class InvoiceFinanceAndOrganisationAdaptersTests : IDisposable
{
    private const string MadeUpIban = "XX00 TEST 0000 0000 0001";
    private const string MadeUpQrIban = "XX00 TEST 3000 0000 0002";

    private static readonly Guid Chf = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7201");
    private static readonly Guid Eur = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7202");
    private static readonly Guid Bank = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7203");
    private static readonly Guid Department = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7204");
    private static readonly Guid Branch = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7205");
    private static readonly Guid Anna = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7206");
    private static readonly Guid Template = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7207");
    private static readonly Guid MailText = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7208");
    private static readonly DateOnly Day = new(2026, 11, 26);

    private readonly InvoiceAdapterTestServices _services = new();

    private IInvoiceFinance Finance => _services.Get<IInvoiceFinance>();

    private IInvoiceOrganisation Organisation => _services.Get<IInvoiceOrganisation>();

    public void Dispose() => _services.Dispose();

    // ---- Finanzen (P-R6) ---------------------------------------------------------------------

    [Fact]
    public async Task Hauswaehrung_und_Kurs_am_Stichtag()
    {
        _services.Answer<ListCurrencyOptions, IReadOnlyList<CurrencyOptionDto>>(_ =>
            [new CurrencyOptionDto(Eur, "EUR Euro", "EUR", false), new CurrencyOptionDto(Chf, "CHF Franken", "CHF", true)]);
        _services.Answer<GetExchangeRate, ExchangeRateOnDateDto>(query =>
            new ExchangeRateOnDateDto(query.CurrencyId, "EUR", false, 0.9512m, null, null, Found: false));

        var home = await Finance.GetBaseCurrencyAsync(CancellationToken.None);
        var rate = await Finance.GetRateAsync(Eur, Day, CancellationToken.None);

        Finance.IsAvailable.Should().BeTrue();
        home.Should().Be(new InvoiceCurrency(Chf, "CHF", true));
        rate.Should().Be(new InvoiceRate(Eur, "EUR", false, 0.9512m, IsPeriodValid: false), "ohne Kursperiode der Kurs der Währung mit Warnung (R-45)");
        _services.Sent<GetExchangeRate>().Should().Equal(new GetExchangeRate(Eur, Day));

        _services.Fails<GetExchangeRate, ExchangeRateOnDateDto>(new NotFoundError("Währung", Eur));
        (await Finance.GetRateAsync(Eur, Day, CancellationToken.None)).Should().BeNull();
        (await Finance.GetRateAsync(Guid.Empty, Day, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task MwSt_Saetze_am_Stichtag_ohne_Satz_leer_und_Buchungskonten_nach_Ids()
    {
        var withRate = Guid.NewGuid();
        var withoutRate = Guid.NewGuid();
        var wanted = Guid.NewGuid();
        _services.Answer<ListVatRatesOn, IReadOnlyList<VatRateOnDateDto>>(_ =>
        [
            new VatRateOnDateDto(withRate, "Normalsatz", "N81", Day, Guid.NewGuid(), 8.1m, "N81", new DateOnly(2024, 1, 1), null),
            new VatRateOnDateDto(withoutRate, "Alt", "A", Day, null, null, "", null, null),
        ]);
        _services.Answer<ListLedgerAccountOptions, IReadOnlyList<LedgerAccountOptionDto>>(_ =>
            [new LedgerAccountOptionDto(wanted, "3400", "Ertrag Umzug", 1, null, null), new LedgerAccountOptionDto(Guid.NewGuid(), "3401", "Ertrag Lager", 1, null, null)]);

        var rates = await Finance.ListVatRatesAsync(Day, CancellationToken.None);
        var accounts = await Finance.GetLedgerAccountsAsync([wanted, Guid.NewGuid()], CancellationToken.None);
        var none = await Finance.GetLedgerAccountsAsync([], CancellationToken.None);

        rates.Should().Equal(new InvoiceVatRate(withRate, "Normalsatz", "N81", 8.1m), new InvoiceVatRate(withoutRate, "Alt", "A", null));
        accounts.Should().Equal(new InvoiceLedgerAccount(wanted, "3400", "Ertrag Umzug", 1));
        none.Should().BeEmpty();
        _services.Sent<ListVatRatesOn>().Should().ContainSingle().Which.Date.Should().Be(Day);
        _services.Sent<ListLedgerAccountOptions>().Should().ContainSingle("ohne Ids wird nicht gefragt");
    }

    [Fact]
    public async Task Bank_der_Rechnung_und_ihre_Kontoangaben_ohne_Kontoangaben_in_der_Textform()
    {
        _services.Answer<GetInvoiceBank, Guid?>(query => query.CurrencyId == Eur ? Bank : null);
        _services.Answer<GetBankPaymentProfile, BankPaymentProfileDto>(query => new BankPaymentProfileDto(
            query.BankId, "Beispielbank", "Muster Transport AG", MadeUpIban, MadeUpQrIban, "TESTBIC", "123456", UseQrReference: true,
            "", EsrCustomerId: 654321, ReferenceGroupSize: 5, Eur, "EUR", IsInvoiceDefault: true, IsDeleted: false));

        var proposed = await Finance.GetDefaultBankAsync(Eur, CancellationToken.None);
        var nothing = await Finance.GetDefaultBankAsync(null, CancellationToken.None);
        var profile = await Finance.GetBankPaymentProfileAsync(Bank, CancellationToken.None);

        proposed.Should().Be(Bank);
        nothing.Should().BeNull();
        profile.Should().Be(new InvoiceBankProfile(Bank, "Beispielbank", MadeUpIban, MadeUpQrIban, "123456", 654321, 5, Eur, "EUR", false));
        profile!.ToString().Should().NotContain(MadeUpIban).And.NotContain(MadeUpQrIban);

        _services.Fails<GetBankPaymentProfile, BankPaymentProfileDto>(new NotFoundError("Bank", Bank));
        (await Finance.GetBankPaymentProfileAsync(Bank, CancellationToken.None)).Should().BeNull();

        _services.Fails<GetBankPaymentProfile, BankPaymentProfileDto>(new UnauthorizedError());
        var act = () => Finance.GetBankPaymentProfileAsync(Bank, CancellationToken.None);
        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().NotContain(MadeUpIban);
    }

    // ---- Systemverwaltung (P-R7) -------------------------------------------------------------

    [Fact]
    public async Task Firma_fuer_Referenz_Zahlteil_und_Druck()
    {
        _services.Answer<GetCompanyInvoiceProfile, CompanyInvoiceProfileDto>(_ => new CompanyInvoiceProfileDto(
            "Muster Transport AG", "Beispielstrasse", "7", "8000", "Zürich", "044 000 00 00", "CHE-000.000.000 MWST", MadeUpQrIban, 12345, "77",
            OmitCustomerInPaymentReference: true, "<p>Werbetext</p>", IsInvoiceValueDateEditable: true, CurrencyId: Chf));

        var company = await Organisation.GetCompanyProfileAsync(CancellationToken.None);

        Organisation.IsAvailable.Should().BeTrue();
        company.Should().Be(new InvoiceCompanyProfile(
            "Muster Transport AG", "Beispielstrasse", "7", "8000", "Zürich", "CHE-000.000.000 MWST", MadeUpQrIban, 12345, "77", true, "<p>Werbetext</p>", true));

        _services.Fails<GetCompanyInvoiceProfile, CompanyInvoiceProfileDto>(new NotFoundError("Firma", Guid.NewGuid()));
        (await Organisation.GetCompanyProfileAsync(CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task Bereiche_mit_Sparten_und_Bemerkung_je_Sprache_in_zwei_Aufrufen()
    {
        _services.Answer<ListDepartmentOptions, IReadOnlyList<DepartmentOption>>(_ =>
        [
            new DepartmentOption(Department, 4, 300, "PU", "Privatumzüge", false, IsDeleted: false, [new DepartmentBranchOption(Branch, null, 10, "National", false)], []),
            new DepartmentOption(Guid.NewGuid(), null, 900, "ALT", "Aufgelöst", false, IsDeleted: true, [], []),
        ]);
        _services.Answer<ListDepartmentInvoiceRemarks, IReadOnlyList<DepartmentInvoiceRemarksDto>>(_ =>
            [new DepartmentInvoiceRemarksDto(Department, new Dictionary<string, string> { ["de"] = "Besten Dank.", ["fr"] = "Merci." })]);

        var departments = await Organisation.GetDepartmentsAsync(CancellationToken.None);

        departments.Should().HaveCount(2);
        departments[0].Should().BeEquivalentTo(new
        {
            Id = Department,
            Number = 300,
            Name = "Privatumzüge",
            IsDeleted = false,
            Branches = new[] { new InvoiceBranch(Branch, 10, "National") },
            Remarks = new Dictionary<string, string> { ["de"] = "Besten Dank.", ["fr"] = "Merci." },
        });
        departments[1].IsDeleted.Should().BeTrue();
        departments[1].Remarks.Should().BeEmpty();
        _services.Sent<ListDepartmentOptions>().Should().Equal(new ListDepartmentOptions(IncludeDeleted: true));
        _services.SentCount.Should().Be(2, "die Bemerkungen aller Bereiche kommen in einem Aufruf, nicht je Bereich");
    }

    [Fact]
    public async Task Benutzer_mit_Kontaktangaben_und_Nummer_der_Buchhaltung_der_angemeldete_mit_Kennzeichen()
    {
        _services.Answer<ListUserContactsByIds, IReadOnlyList<UserContactDto>>(query => query.Ids
            .Select(id => new UserContactDto(id, "Anna Beispiel", "Anna", "Beispiel", "Sachbearbeiterin", "044 000 00 01", "", "anna.beispiel@example.org", false))
            .ToList());
        _services.Answer<ListUserInvoiceFlagsByIds, IReadOnlyList<UserInvoiceFlagsDto>>(query => query.Ids
            .Select(id => new UserInvoiceFlagsDto(id, Department, false, false, 17))
            .ToList());
        _services.Answer<GetUserInvoiceFlags, UserInvoiceFlagsDto>(_ => new UserInvoiceFlagsDto(Anna, Department, true, true, 17));

        var contacts = await Organisation.GetUserContactsAsync([Anna, Anna, Guid.Empty], CancellationToken.None);
        var current = await Organisation.GetCurrentUserAsync(CancellationToken.None);

        contacts.Should().Equal(new InvoiceUserContact(Anna, "Anna Beispiel", "Sachbearbeiterin", "044 000 00 01", "anna.beispiel@example.org", false, 17));
        current.Should().Be(new InvoiceUser(Anna, Department, IsAdministrator: true, CanEditInvoiceValueDate: true));
        _services.Sent<GetUserInvoiceFlags>().Should().Equal(new GetUserInvoiceFlags());

        _services.Fails<GetUserInvoiceFlags, UserInvoiceFlagsDto>(new NotFoundError("Benutzer", Anna));
        (await Organisation.GetCurrentUserAsync(CancellationToken.None)).Should().Be(new InvoiceUser(Guid.Empty, null, false, false), "Systembenutzer eines Hintergrunddienstes");
    }

    [Fact]
    public async Task Texte_der_Typen_je_Nummer_nicht_geloeschte_zuerst()
    {
        _services.Answer<ListTypeValues, IReadOnlyList<TypeValueItem>>(_ =>
        [
            new TypeValueItem(Guid.NewGuid(), 8, "Zahlbar sofort (alt)", "", IsDeleted: true),
            new TypeValueItem(Guid.NewGuid(), 8, "Payable immédiatement", "", IsDeleted: false),
            new TypeValueItem(Guid.NewGuid(), 3, "30 jours net", "", IsDeleted: false),
        ]);

        var texts = await Organisation.GetTypeTextsAsync(1273, "fr", CancellationToken.None);

        texts.Should().BeEquivalentTo(new Dictionary<int, string> { [8] = "Payable immédiatement", [3] = "30 jours net" });
        _services.Sent<ListTypeValues>().Should().Equal(new ListTypeValues(1273, "fr", TypeValueOrder.Number, IncludeDeleted: true));
    }

    // ---- Dokumente und Mailtext (P-R8) -------------------------------------------------------

    [Fact]
    public async Task Druckvorlagen_der_Verwendung_Rechnung_und_ihr_Inhalt()
    {
        _services.Answer<ListTemplateOptions, IReadOnlyList<TemplateOptionDto>>(_ =>
            [new TemplateOptionDto(Template, Department, "Rechnung Standard", "invoice", "", null, null, MailText, null, null, null)]);
        _services.Answer<GetTemplateContent, TemplateContentDto>(query => new TemplateContentDto(
            query.Id, Department, "Rechnung Standard", "invoice", "", null, null, MailText, null, null, "fr", "<p>Texte</p>", "<p>Pub</p>", "<p>Pied</p>", "<p>Salutations</p>", "", "", "", ""));
        var templates = _services.Get<IInvoiceTemplateSource>();

        var options = await templates.ListAsync(Department, CancellationToken.None);
        var content = await templates.GetContentAsync(Template, "fr", CancellationToken.None);

        templates.IsAvailable.Should().BeTrue();
        options.Value.Should().Equal(new InvoiceTemplateOption(Template, "Rechnung Standard", Department, "invoice"));
        content.Value.Should().Be(new InvoiceTemplateContent(Template, "Rechnung Standard", "invoice", "fr", "<p>Texte</p>", "<p>Pub</p>", "<p>Pied</p>", "<p>Salutations</p>", MailText));
        _services.Sent<ListTemplateOptions>().Should().Equal(new ListTemplateOptions("invoice", Department));
        _services.Sent<GetTemplateContent>().Should().Equal(new GetTemplateContent(Template, "fr"));

        var missing = new NotFoundError("Druckvorlage", Template);
        _services.Fails<GetTemplateContent, TemplateContentDto>(missing);
        (await templates.GetContentAsync(Template, "de", CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(missing);
    }

    [Fact]
    public async Task Wirksames_Drucklayout_mit_Seiteneinrichtung_und_Briefkopf()
    {
        var layoutId = Guid.NewGuid();
        var letterhead = new PrintLetterhead { ShowPageNumbers = true };
        _services.Answer<GetEffectivePrintLayout, EffectivePrintLayoutDto>(_ =>
            new EffectivePrintLayoutDto(layoutId, "Briefkopf PU", PrintLayoutSources.Department, PrintPageSetup.A4Portrait, letterhead));
        var layouts = _services.Get<IInvoicePrintLayoutSource>();

        var layout = await layouts.GetEffectiveAsync(Guid.Empty, Department, CancellationToken.None);

        layouts.IsAvailable.Should().BeTrue();
        layout.Value.Should().Be(new InvoicePrintLayout(layoutId, "Briefkopf PU", PrintLayoutSources.Department, PrintPageSetup.A4Portrait, letterhead));
        _services.Sent<GetEffectivePrintLayout>().Should().Equal(new GetEffectivePrintLayout(null, Department));
    }

    [Fact]
    public async Task Mailtext_erster_Block_in_der_Sprache_unbekannte_Sprache_gilt_als_Deutsch()
    {
        MailTextOptionDto Block(Guid mailTextId, int blockSort, string title) =>
            new(mailTextId, Guid.NewGuid(), null, "Rechnung", "general", 0, 0m, 1, blockSort, "de", title, "<p>Text</p>", true, null, null, "Text");
        _services.Answer<ListMailTextOptions, IReadOnlyList<MailTextOptionDto>>(_ =>
            [Block(Guid.NewGuid(), 1, "Anderer"), Block(MailText, 2, "Zweiter Block"), Block(MailText, 1, "Ihre Rechnung")]);
        var mailTexts = _services.Get<IInvoiceMailTexts>();

        var found = await mailTexts.GetAsync(MailText, "xx", CancellationToken.None);
        var unknown = await mailTexts.GetAsync(Guid.NewGuid(), "de", CancellationToken.None);
        var empty = await mailTexts.GetAsync(Guid.Empty, "de", CancellationToken.None);

        mailTexts.IsAvailable.Should().BeTrue();
        found.Should().Be(new InvoiceMailText(MailText, "Ihre Rechnung", "<p>Text</p>"));
        unknown.Should().BeNull();
        empty.Should().BeNull();
        _services.Sent<ListMailTextOptions>().Should().OnlyContain(query => query.Language == "de" && query.DepartmentId == null);
    }
}
