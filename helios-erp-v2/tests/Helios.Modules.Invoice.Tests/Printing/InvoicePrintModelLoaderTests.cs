using FluentAssertions;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Printing;

/// <summary>
/// Das Druckmodell: Der Entwurf liest die heutigen Stammdaten, die definitive Rechnung ihre
/// Momentaufnahmen (Entwurf 3.6, Abweichung A-Inv-07).
/// </summary>
public sealed class InvoicePrintModelLoaderTests
{
    private readonly IInvoiceRepository _invoices = Substitute.For<IInvoiceRepository>();
    private readonly IInvoiceOrganisation _organisation = Substitute.For<IInvoiceOrganisation>();
    private readonly IInvoiceDossierDirectory _dossiers = Substitute.For<IInvoiceDossierDirectory>();
    private readonly IInvoiceCustomerDirectory _customers = Substitute.For<IInvoiceCustomerDirectory>();
    private readonly IInvoiceAddressBook _addresses = Substitute.For<IInvoiceAddressBook>();
    private readonly IInvoiceFinance _finance = Substitute.For<IInvoiceFinance>();

    public InvoicePrintModelLoaderTests()
    {
        _organisation.IsAvailable.Returns(true);
        _organisation.GetCompanyProfileAsync(Arg.Any<CancellationToken>()).Returns(new InvoiceCompanyProfile(
            "Muster Umzüge AG", "Beispielstrasse", "12", "8999", "Musterwil", "CHE-000.000.000 MWST",
            string.Empty, null, string.Empty, false, "<p>Werbetext der Firma</p>", false));
        _organisation.GetDepartmentsAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new InvoiceDepartment(InvoicePrintTestData.DepartmentId, 300, "Privatumzüge", false, [], new Dictionary<string, string>()),
        ]);
        _organisation.GetUserContactsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(
        [
            new InvoiceUserContact(InvoicePrintTestData.ClerkId, "Petra Beispiel", "Disposition", "+41 00 000 00 01", "petra.beispiel@example.ch", false),
        ]);
        _organisation.GetTypeTextsAsync(InvoicePrintModelLoader.UnitGroupKey, "de", Arg.Any<CancellationToken>())
            .Returns(new Dictionary<int, string> { [1] = "Stk.", [2] = "Std." });
        _organisation.GetTypeTextsAsync(InvoicePrintModelLoader.PaymentTermGroupKey, "de", Arg.Any<CancellationToken>())
            .Returns(new Dictionary<int, string> { [3] = "10 Tage netto (heute)" });

        _dossiers.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(
        [
            new InvoiceDossier(InvoicePrintTestData.DossierId, 2_261_104_003, "Umzug Probedorf – Musterwil", InvoicePrintTestData.DepartmentId, null,
                InvoicePrintTestData.CustomerId, new BusinessResponsibles(null, null, null), false, null, false),
        ]);
        _customers.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(
        [
            new InvoiceCustomer(InvoicePrintTestData.CustomerId, 20_000_099, "Heutiger Kundenname AG", InvoicePrintTestData.AddressId, null, null, 3, 0m, 0, null, true, false, false),
        ]);
        _addresses.GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(
        [
            new InvoiceAddress(
                InvoicePrintTestData.AddressId, 5001, "Heutiger Kundenname AG", ["Heutiger Kundenname AG", "Neue Gasse 9", "3998 Neuort"],
                "Neue Gasse 9", "3998", "Neuort", "CH", "de", "info@example.ch", true, false,
                [new InvoiceAddressContact(InvoicePrintTestData.ContactId, 1, "Herr", "Hans Muster", "hans.muster@example.ch")]),
        ]);
        _finance.GetRateAsync(InvoicePrintTestData.CurrencyId, Arg.Any<DateOnly>(), Arg.Any<CancellationToken>())
            .Returns(new InvoiceRate(InvoicePrintTestData.CurrencyId, "CHF", true, 1m, true));
        _finance.GetBankPaymentProfileAsync(InvoicePrintTestData.BankId, Arg.Any<CancellationToken>()).Returns(new InvoiceBankProfile(
            InvoicePrintTestData.BankId, "Heutige Bank AG", "CH0000000000000000001", InvoicePrintTestData.QrIban, "000123", 123456, null, InvoicePrintTestData.CurrencyId, "CHF", false));
    }

    private InvoicePrintModelLoader Loader() => new(_invoices, _organisation, _dossiers, _customers, _addresses, _finance);

    private async Task<InvoicePrintSource> LoadAsync(InvoiceDocument invoice, bool asCopy = false)
    {
        _invoices.GetWithLinesAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);
        var result = await Loader().LoadAsync(invoice.Id.Value, asCopy, CancellationToken.None);
        result.IsSuccess.Should().BeTrue();
        return result.Value;
    }

    [Fact]
    public async Task Entwurf_liest_die_heutigen_Stammdaten()
    {
        var source = await LoadAsync(InvoicePrintTestData.Draft());
        var model = source.Model;

        source.IsFinal.Should().BeFalse();
        source.DepartmentId.Should().Be(InvoicePrintTestData.DepartmentId);
        source.Warnings.Should().BeEmpty();
        model.IsDraft.Should().BeTrue();
        model.Number.Should().BeNull();
        model.CurrencyIsoCode.Should().Be("CHF");
        model.DepartmentName.Should().Be("Privatumzüge");
        model.Clerk.Should().Be(new InvoicePrintClerk("Petra Beispiel", "+41 00 000 00 01", "petra.beispiel@example.ch"));
        model.CompanyVatNumber.Should().Be("CHE-000.000.000 MWST");
        model.CompanyCity.Should().Be("Musterwil");
        model.CustomerNumber.Should().Be(20_000_099);
        model.DossierNumber.Should().Be(2_261_104_003);
        model.Subject.Should().Be("Umzug Probedorf – Musterwil");
        model.AddressLines.Should().Equal("Heutiger Kundenname AG", "Herr Hans Muster", "Neue Gasse 9", "3998 Neuort");
        model.RecipientEmail.Should().Be("hans.muster@example.ch", "die E-Mail des Kontakts geht der der Adresse vor");
        model.LetterSalutation.Should().Be("Sehr geehrte Damen und Herren", "der Port der Adressen führt keine Briefanrede");
        model.PaymentTermText.Should().Be("10 Tage netto (heute)");
        model.HeaderText.Should().Be("<p>Gemäss Auftrag verrechnen wir:</p>");
        model.AdvertisementText.Should().Be("<p>Werbetext der Firma</p>");
        model.PaymentSlip.Should().BeNull("ein Entwurf hat keinen Zahlteil (R-94)");
        model.Bank.Should().Be(new InvoicePrintBank("Heutige Bank AG", InvoicePrintTestData.QrIban, "Muster Umzüge AG, 8999 Musterwil", string.Empty));
    }

    [Fact]
    public async Task Positionen_und_Summen_kommen_aus_der_gespeicherten_Rechnung()
    {
        var model = (await LoadAsync(InvoicePrintTestData.Draft())).Model;

        model.Lines.Should().HaveCount(2);
        model.Lines[0].Should().BeEquivalentTo(new InvoicePrintLine
        {
            OrderNumber = 30_000_001,
            DocumentLabel = "A1",
            ServiceDate = new DateOnly(2026, 11, 18),
            OrderReference = "Bestellung 4711",
            Quantity = 2m,
            Name = "Umzugsmitarbeiter",
            Factor = 5m,
            UnitText = "Std.",
            UnitPrice = 95m,
            NetAmount = 950m,
            VatRatePercent = 8.1m,
        });
        model.Lines[1].DocumentLabel.Should().Be("M1");
        model.Lines[1].TextBlock.Should().Be("Standardgrösse", "der Textblock steht als reiner Text unter der Bezeichnung");
        model.Lines[1].UnitText.Should().Be("Stk.");
        model.Totals.NetAmount.Should().Be(1_000m);
        model.Totals.Discounts.Should().BeEmpty();
        model.Totals.VatGroups.Should().Equal(new InvoicePrintVatGroup(8.1m, 1_000m, 81m));
        model.Totals.GrossAmount.Should().Be(1_081m);
        model.Totals.PayableAmount.Should().Be(1_081m);
    }

    [Fact]
    public async Task Rabatt_einer_Zeile_steht_im_Summenblock_wenn_er_für_alle_gilt()
    {
        var model = (await LoadAsync(InvoicePrintTestData.Draft(lineDiscount: 10m))).Model;

        model.Totals.Discounts.Should().Equal(new InvoicePrintDiscount(1, 10m, 95m));
        model.Totals.NetAfterDiscount.Should().Be(905m);
        model.Lines[0].DiscountPercent.Should().Be(0m, "ein einheitlicher Satz steht nur im Summenblock");
    }

    [Fact]
    public async Task Definitive_Rechnung_liest_die_Momentaufnahmen_nicht_die_heutigen_Stammdaten()
    {
        // Seit dem Abschliessen haben sich Kunde, Adresse, Bank und der Text der Zahlungskondition geändert.
        var source = await LoadAsync(InvoicePrintTestData.Final());
        var model = source.Model;

        source.IsFinal.Should().BeTrue();
        model.IsDraft.Should().BeFalse();
        model.IsCopy.Should().BeFalse();
        model.Number.Should().Be(1_256_965);
        model.CustomerNumber.Should().Be(20_000_001, "die Kundennummer stammt aus der Momentaufnahme");
        model.AddressLines.Should().Equal("Beispiel Handels GmbH", "Herr Hans Muster", "Testweg 3", "3999 Probedorf");
        model.PaymentTermText.Should().Be("30 Tage netto");
        model.Bank.Should().Be(new InvoicePrintBank(
            "Beispielbank AG", InvoicePrintTestData.QrIban, "Muster Umzüge AG, 8999 Musterwil", "12 34560 00125 69650 02000 00017"));
        await _finance.DidNotReceiveWithAnyArgs().GetBankPaymentProfileAsync(default, default);
        await _finance.DidNotReceiveWithAnyArgs().GetRateAsync(default, default, default);
    }

    [Fact]
    public async Task Zahlteil_entsteht_aus_den_Momentaufnahmen()
    {
        var slip = (await LoadAsync(InvoicePrintTestData.Final())).Model.PaymentSlip;

        slip.Should().NotBeNull();
        slip!.Account.Should().Be(InvoicePrintTestData.QrIban);
        slip.Creditor.Should().Be(new InvoicePrintParty("Muster Umzüge AG", "Beispielstrasse", "12", "8999", "Musterwil", "CH"));
        slip.Debtor.Should().Be(new InvoicePrintParty("Beispiel Handels GmbH", "Testweg 3", string.Empty, "3999", "Probedorf", "CH"));
        slip.Amount.Should().Be(1_081m);
        slip.CurrencyIsoCode.Should().Be("CHF");
        slip.ReferenceType.Should().Be("QRR");
        slip.Reference.Should().Be(InvoicePrintTestData.QrReference);
        slip.ReferenceDisplay.Should().Be("12 34560 00125 69650 02000 00017", "27 Stellen in Fünfergruppen (R-66)");
        slip.Message.Should().BeEmpty();
        var lines = slip.QrPayload.Split("\r\n");
        lines.Take(4).Should().Equal("SPC", "0200", "1", InvoicePrintTestData.QrIban);
        lines.Should().Contain(["1081.00", "CHF", "QRR", InvoicePrintTestData.QrReference, "EPD"]);
    }

    [Fact]
    public void Kein_Zahlteil_ohne_Betrag_bei_fremder_Währung_oder_ohne_Art_QR()
    {
        // R-61
        var final = InvoicePrintTestData.Final();
        var debtor = InvoicePrintTestData.DebtorSnapshot();

        InvoicePrintModelLoader.PaymentSlip(final, debtor, InvoicePrintTestData.PaymentSnapshot()).Should().NotBeNull();
        InvoicePrintModelLoader.PaymentSlip(final, debtor, InvoicePrintTestData.PaymentSnapshot(payable: 0m)).Should().BeNull();
        InvoicePrintModelLoader.PaymentSlip(final, debtor, InvoicePrintTestData.PaymentSnapshot() with { CurrencyIsoCode = "USD" }).Should().BeNull();
        InvoicePrintModelLoader.PaymentSlip(final, debtor, InvoicePrintTestData.PaymentSnapshot() with { CurrencyIsoCode = "eur" }).Should().NotBeNull();
        InvoicePrintModelLoader.PaymentSlip(final, debtor, InvoicePrintTestData.PaymentSnapshot() with { Account = " " }).Should().BeNull();
    }

    [Fact]
    public void Zahlungspflichtiger_ist_die_Rechnungsadresse_nicht_der_Kunde()
    {
        var final = InvoicePrintTestData.Final();
        var payment = InvoicePrintTestData.PaymentSnapshot();
        var debtor = InvoicePrintTestData.DebtorSnapshot() with { CustomerName = "Konzern Beispiel Holding AG" };

        InvoicePrintModelLoader.PaymentSlip(final, debtor, payment)!.Debtor!.Name.Should().Be("Beispiel Handels GmbH");
        InvoicePrintModelLoader.PaymentSlip(final, debtor with { AddressLines = [] }, payment)!.Debtor!.Name.Should().Be("Konzern Beispiel Holding AG");
    }

    [Fact]
    public async Task F07_Ein_Betrag_für_Summenblock_Zahlteil_und_QR_Code()
    {
        // Original: Referenzbetrag aus dem Kopf des Clients, QR-Betrag aus der Drucksumme (zwei Rechenwege).
        var model = (await LoadAsync(InvoicePrintTestData.Final())).Model;

        model.Totals.PayableAmount.Should().Be(1_081m);
        model.PaymentSlip!.Amount.Should().Be(model.Totals.PayableAmount);
        model.PaymentSlip.QrPayload.Split("\r\n")[18].Should().Be("1081.00", "Zeile «Betrag» des QR-Codes");
    }

    [Fact]
    public void F20_Währung_Land_und_Referenzart_des_Zahlteils_kommen_aus_der_Rechnung()
    {
        // Original: Währung fest CHF, Land des Zahlungspflichtigen fest CH, Referenzart fest QRR.
        var debtor = InvoicePrintTestData.DebtorSnapshot() with { Street = "Hauptstrasse", HouseNumber = "5", PostalCode = "79539", City = "Lörrach", CountryIsoCode = "de" };
        var payment = InvoicePrintTestData.PaymentSnapshot(payable: 250.5m) with
        {
            Account = "CH93 0076 2011 6238 5295 7",
            CurrencyIsoCode = "EUR",
            ReferenceType = PaymentReferenceType.Scor,
            Reference = "RF18 5390 0754 7034",
        };

        var slip = InvoicePrintModelLoader.PaymentSlip(InvoicePrintTestData.Final(), debtor, payment)!;

        slip.Account.Should().Be("CH9300762011623852957");
        slip.CurrencyIsoCode.Should().Be("EUR");
        slip.Debtor!.CountryIsoCode.Should().Be("DE");
        slip.ReferenceType.Should().Be("SCOR");
        slip.Reference.Should().Be("RF18539007547034");
        slip.ReferenceDisplay.Should().Be("RF18 5390 0754 7034", "SCOR in Vierergruppen (R-66)");
        var lines = slip.QrPayload.Split("\r\n");
        lines[18..20].Should().Equal("250.50", "EUR");
        lines[26..29].Should().Equal("DE", "SCOR", "RF18539007547034");
        new PrintPaymentSlipSource().Create(slip).Findings.Should().BeEmpty("der Druckbaustein des Pakets R3 nimmt die Angaben an");
    }

    [Fact]
    public void Angaben_des_Zahlteils_werden_nach_der_Norm_bereinigt_damit_der_Druck_nicht_scheitert()
    {
        // Typografische Zeichen, Zeilenumbrüche und überlange Angaben liessen den Renderer den Zahlteil ablehnen.
        var debtor = InvoicePrintTestData.DebtorSnapshot() with
        {
            AddressLines = ["Müller\x2019s Bäckerei \x2013 Café", "Testweg 3"],
            Street = "Testweg\r\n3",
            City = "Ober-Unter-Hinter-Vorder-Musterwil am See",
        };
        var payment = InvoicePrintTestData.PaymentSnapshot() with { CreditorName = "Muster \x201EUmzüge\x201C AG" };

        var slip = InvoicePrintModelLoader.PaymentSlip(InvoicePrintTestData.Final(), debtor, payment)!;

        slip.Debtor!.Name.Should().Be("Müller's Bäckerei - Café");
        slip.Debtor.Street.Should().Be("Testweg 3");
        slip.Debtor.City.Should().Be("Ober-Unter-Hinter-Vorder-Musterwil", "gekürzt auf 35 Zeichen, ohne Leerzeichen am Ende");
        slip.Creditor.Name.Should().Be("Muster \"Umzüge\" AG");
        var lines = slip.QrPayload.Split("\r\n");
        lines[5].Should().Be(slip.Creditor.Name, "QR-Code und Druckbaustein tragen dieselben Angaben");
        lines[21..25].Should().Equal(slip.Debtor.Name, slip.Debtor.Street, slip.Debtor.HouseNumber, slip.Debtor.PostalCode);
        lines[25].Should().Be(slip.Debtor.City);
        new PrintPaymentSlipSource().Create(slip).Findings.Should().BeEmpty();
    }

    [Fact]
    public void Ohne_Namen_gibt_es_keinen_Zahlungspflichtigen_und_der_QR_Code_trägt_leere_Zeilen()
    {
        var debtor = InvoicePrintTestData.DebtorSnapshot() with { AddressLines = [], CustomerName = " " };

        var slip = InvoicePrintModelLoader.PaymentSlip(InvoicePrintTestData.Final(), debtor, InvoicePrintTestData.PaymentSnapshot())!;

        slip.Debtor.Should().BeNull();
        slip.QrPayload.Split("\r\n")[20..27].Should().OnlyContain(line => line.Length == 0);
        new PrintPaymentSlipSource().Create(slip).Block.Should().NotBeNull();
    }

    [Fact]
    public async Task Kopie_gilt_nur_für_abgeschlossene_Rechnungen()
    {
        (await LoadAsync(InvoicePrintTestData.Final(), asCopy: true)).Model.IsCopy.Should().BeTrue();
        (await LoadAsync(InvoicePrintTestData.Draft(), asCopy: true)).Model.IsCopy.Should().BeFalse("ein Entwurf ist keine Kopie");
    }

    [Fact]
    public async Task Übernommene_Rechnung_ist_nie_ein_Beleg_sie_wird_als_Kopie_aus_den_heutigen_Stammdaten_gedruckt()
    {
        var legacy = InvoiceDocument.ImportLegacy(new InvoiceLegacyData
        {
            Id = InvoiceDocumentId.New(),
            LegacyId = 4711,
            Number = 1_100_001,
            Status = InvoiceStatus.Final,
            Header = InvoicePrintTestData.Header(),
            NetAmount = 100m,
            VatAmount = 8.1m,
            GrossAmount = 108.1m,
        });

        var source = await LoadAsync(legacy);

        source.IsFinal.Should().BeFalse("abgelegt und gemailt wird nur, was im neuen System abgeschlossen wurde");
        source.Warnings.Should().Contain(InvoicePrintModelLoader.LegacyWarning);
        source.Model.IsDraft.Should().BeFalse();
        source.Model.IsCopy.Should().BeTrue();
        source.Model.Number.Should().Be(1_100_001);
        source.Model.PaymentSlip.Should().BeNull();
        source.Model.AddressLines.Should().Contain("Neue Gasse 9", "ohne Momentaufnahme gilt die heutige Adresse");
        source.Model.Totals.GrossAmount.Should().Be(108.1m);
    }

    [Fact]
    public async Task Freier_Adresstext_ersetzt_die_Anschrift()
    {
        var header = InvoicePrintTestData.Header() with { AddressText = "Erbengemeinschaft Muster\nc/o Treuhand Beispiel\n\n3997 Altdorf" };
        var invoice = InvoiceDocument.CreateDraft(InvoiceDocumentId.New(), header);

        var model = (await LoadAsync(invoice)).Model;

        model.AddressLines.Should().Equal("Erbengemeinschaft Muster", "c/o Treuhand Beispiel", "3997 Altdorf");
    }

    [Fact]
    public void Bemerkung_des_Bereichs_geht_dem_Werbetext_der_Firma_vor()
    {
        var company = new InvoiceCompanyProfile("F", "", "", "", "", "", "", null, "", false, "<p>Firma</p>", false);
        var department = new InvoiceDepartment(Guid.NewGuid(), 1, "B", false, [], new Dictionary<string, string> { ["de"] = "<p>Bereich</p>", ["fr"] = " " });

        InvoicePrintModelLoader.Advertisement(department, company, "de").Should().Be("<p>Bereich</p>");
        InvoicePrintModelLoader.Advertisement(department, company, "fr").Should().Be("<p>Bereich</p>", "fehlt die Sprache, gilt der deutsche Text");
        InvoicePrintModelLoader.Advertisement(department with { Remarks = new Dictionary<string, string>() }, company, "de").Should().Be("<p>Firma</p>");
        InvoicePrintModelLoader.Advertisement(null, null, "de").Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_angeschlossene_Module_entsteht_ein_Modell_mit_Hinweis()
    {
        var invoice = InvoicePrintTestData.Draft();
        _invoices.GetWithLinesAsync(invoice.Id, Arg.Any<CancellationToken>()).Returns(invoice);
        var loader = new InvoicePrintModelLoader(
            _invoices,
            new UnavailableInvoiceOrganisation(),
            new UnavailableInvoiceDossierDirectory(),
            new UnavailableInvoiceCustomerDirectory(),
            new UnavailableInvoiceAddressBook(),
            new UnavailableInvoiceFinance());

        var result = await loader.LoadAsync(invoice.Id.Value, false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Warnings.Should().Contain(InvoicePrintModelLoader.OrganisationWarning);
        result.Value.Model.AddressLines.Should().BeEmpty();
        result.Value.Model.Clerk.Should().BeNull();
        result.Value.Model.Lines.Should().HaveCount(2);
        result.Value.Model.CurrencyIsoCode.Should().Be("CHF");
    }

    [Fact]
    public async Task Unbekannte_Rechnung_ist_nicht_gefunden()
    {
        var result = await Loader().LoadAsync(Guid.NewGuid(), false, CancellationToken.None);

        result.Errors[0].Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Mehrere_Rechnungen_werden_gebündelt_gelesen_in_der_verlangten_Reihenfolge()
    {
        var first = InvoicePrintTestData.Final();
        var second = InvoicePrintTestData.Draft();
        _invoices.ListWithLinesAsync(Arg.Any<IReadOnlyCollection<InvoiceDocumentId>>(), Arg.Any<CancellationToken>())
            .Returns([second, first]);

        var result = await Loader().LoadManyAsync([first.Id.Value, second.Id.Value], false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(source => source.Model.InvoiceId).Should().Equal(first.Id.Value, second.Id.Value);
        await _invoices.Received(1).ListWithLinesAsync(Arg.Any<IReadOnlyCollection<InvoiceDocumentId>>(), Arg.Any<CancellationToken>());
        await _organisation.Received(1).GetCompanyProfileAsync(Arg.Any<CancellationToken>());
        await _organisation.Received(1).GetUserContactsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
        await _dossiers.Received(1).GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
        await _customers.Received(1).GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
        await _addresses.Received(1).GetManyAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
        await _organisation.Received(1).GetTypeTextsAsync(InvoicePrintModelLoader.UnitGroupKey, "de", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Fehlt_eine_der_Rechnungen_scheitert_das_Lesen()
    {
        var known = InvoicePrintTestData.Draft();
        var missing = Guid.NewGuid();
        _invoices.ListWithLinesAsync(Arg.Any<IReadOnlyCollection<InvoiceDocumentId>>(), Arg.Any<CancellationToken>()).Returns([known]);

        var result = await Loader().LoadManyAsync([known.Id.Value, missing], false, CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Should().BeOfType<NotFoundError>();
    }
}
