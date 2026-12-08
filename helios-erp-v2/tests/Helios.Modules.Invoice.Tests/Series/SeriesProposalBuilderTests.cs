using FluentAssertions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Domain;
using Helios.Shared.Domain.Pricing;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Series;

/// <summary>Vorschlag der Serienfakturierung (Entwurf 4.15, R-81 bis R-83, R-86; R-23, R-24, R-46; Fehler F-05 und F-08 des Originals).</summary>
public sealed class SeriesProposalBuilderTests
{
    private readonly SeriesTestWorld _world = new();

    [Fact]
    public async Task Je_Auftrag_mit_offenen_Mietpositionen_entsteht_eine_Rechnung()
    {
        var customer = _world.AddCustomer(20001, "Testkunde Alpha");
        var first = _world.AddOrder(30001, customer);
        var second = _world.AddOrder(30002, customer, deliveryType: 2);
        _world.AddOrder(30003, customer); // ohne offene Mietposition: keine Rechnung
        var item = _world.AddItem("M-100");
        var period = _world.AddPeriod(first, item);
        _world.AddPeriod(first, _world.AddItem("M-200"));
        _world.AddPeriod(second, item);

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var invoices = result.Value.Invoices;
        invoices.Select(invoice => invoice.Dto.OrderNumber).Should().Equal(30001, 30002);
        var invoice = invoices[0];
        invoice.Dto.Status.Should().Be(SeriesInvoiceStatus.Proposal);
        invoice.Dto.IsSelected.Should().BeFalse("eine Rechnung wird erst mit dem Ankreuzen gespeichert (R-84)");
        invoice.Dto.CustomerNumber.Should().Be(20001);
        invoice.Dto.InvoiceDate.Should().Be(SeriesTestWorld.Today);
        invoice.Dto.Lines.Should().HaveCount(2).And.OnlyContain(line => line.IsSelected && line.Origin == (int)InvoiceLineOrigin.RentAccount);
        invoice.Dto.Lines[0].Key.Should().Be(SeriesRules.RentLineKey(period.RentAccountLineId, period.DateFrom, period.DateTo));
        invoices[1].Dto.DeliveryTypeName.Should().Be("Mail");

        // Kopf nach R-81: Dossier, Periodenende, gewählter MwSt.-Code, Kopftext = zweite Bezeichnung des Dossiers.
        invoice.Header.DossierId.Should().Be(_world.DossierId);
        invoice.Header.PeriodEndDate.Should().Be(SeriesTestWorld.PeriodEnd);
        invoice.Header.VatCodeId.Should().Be(_world.VatCodeId);
        invoice.Header.BankId.Should().Be(_world.BankId);
        invoice.Header.ResponsibleUserId.Should().Be(_world.UserId);
        invoice.Header.HeaderText.Should().Contain("Lagerkunde Nord");

        // Die Mietposition trägt ihre Periode und die Mietkonto-Position, aber keine Auftragsposition:
        // Sonst wäre der Auftrag nach der ersten Periode für die Serie vergeben.
        var line = invoice.SelectedLines[0];
        line.Id.Should().BeNull();
        line.OrderPositionId.Should().BeNull();
        line.Quantity.Should().Be(2m);
        line.Factor.Should().Be(3m);
        line.UnitPrice.Should().Be(100m);
        line.ServiceDate.Should().Be(period.DateFrom);
        line.Periods.Should().ContainSingle().Which.RentAccountLineId.Should().Be(period.RentAccountLineId);
        invoice.Blocking.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Mietkonto_ist_der_Vorschlag_leer()
    {
        var builder = new SeriesProposalBuilder(
            new UnavailableInvoiceRentSource(),
            _world.Orders,
            _world.OrderPositions,
            _world.Dossiers,
            _world.Customers,
            _world.Addresses,
            _world.Items,
            _world.Finance,
            _world.Organisation,
            _world.ReadStore,
            _world.Documents,
            _world.Actions,
            _world.Settings,
            _world.Clock);

        var result = await builder.BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Invoices.Should().BeEmpty();
        result.Value.BaseCurrencyIsoCode.Should().Be("CHF");
    }

    /// <summary>F-08: Im Original schrieb schon der Vorschlag Rückmeldungen und das Mietjournal.</summary>
    [Fact]
    public async Task Der_Vorschlag_schreibt_nichts()
    {
        var order = _world.AddOrder(30001, _world.AddCustomer(20001, "Testkunde Alpha"));
        _world.AddPeriod(order, _world.AddItem("M-100"));

        await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);
        await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        await _world.Rent.DidNotReceiveWithAnyArgs().ConfirmInvoicedAsync(default, default!, default);
        await _world.Orders.DidNotReceiveWithAnyArgs().SyncAsync(default, default!, default!, default, default);
        await _world.Orders.DidNotReceiveWithAnyArgs().MarkInvoicedAsync(default!, default, default, default);
        await _world.Orders.DidNotReceiveWithAnyArgs().MarkClosedAsync(default!, default, default);
        await _world.Orders.DidNotReceiveWithAnyArgs().ReleaseAsync(default, default);
        _world.Actions.SaveCalls.Should().BeEmpty();
        _world.Actions.FinalizeCalls.Should().BeEmpty();
        _world.Actions.Stored.Should().BeEmpty();
    }

    /// <summary>
    /// F-05: Die Serienmaske des Originals rechnete selbst (Menge × Periode × Preis, Rabatt ohne Prüfung
    /// der Berechtigung, ohne «Pauschalpreis»). Der Nachbau rechnet über den Rechenkern der Rechnung.
    /// </summary>
    [Fact]
    public async Task Die_Serie_rechnet_ueber_den_Rechenkern_der_Rechnung()
    {
        var order = _world.AddOrder(30001, _world.AddCustomer(20001, "Testkunde Alpha"), discount: 10m);
        _world.AddPeriod(order, _world.AddItem("M-PAUSCHAL", isFlatPrice: true), quantity: 2m, period: 3m);
        _world.AddPeriod(order, _world.AddItem("M-OHNE-RABATT", isDiscountAllowed: false), quantity: 2m, period: 3m);
        _world.AddPeriod(order, _world.AddItem("M-NORMAL"), quantity: 2m, period: 3m);

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        var invoice = result.Value.Invoices.Single();
        var lines = invoice.Dto.Lines.ToDictionary(line => line.ItemNumber);

        // Pauschalpreis: die Periode zählt nicht (Original: 2 × 3 × 100 = 600).
        lines["M-PAUSCHAL"].NetAmount.Should().Be(200m);
        lines["M-PAUSCHAL"].DiscountAmount.Should().Be(20m);
        // Artikel ohne Rabattberechtigung: kein Rabatt (Original: 10 % von 600 = 60).
        lines["M-OHNE-RABATT"].NetAmount.Should().Be(600m);
        lines["M-OHNE-RABATT"].DiscountAmount.Should().Be(0m);
        // Gewöhnliche Mietposition: Menge × Periode × Preis, 10 % Rabatt.
        lines["M-NORMAL"].NetAmount.Should().Be(600m);
        lines["M-NORMAL"].DiscountAmount.Should().Be(60m);

        // Die Summen stammen aus derselben Rechnung wie die Zeilen: MwSt. je Gruppe, nicht je Zeile summiert.
        invoice.Dto.Amounts.NetAmount.Should().Be(1400m);
        invoice.Dto.Amounts.DiscountAmount.Should().Be(80m);
        invoice.Dto.Amounts.VatAmount.Should().Be(106.92m); // 1320.00 × 8.1 %
        invoice.Dto.Amounts.GrossAmount.Should().Be(1426.90m); // 1426.92 auf 5 Rappen
        invoice.Dto.Amounts.RoundingDifference.Should().Be(-0.02m);

        // Gerechnet hat die Einzelrechnung, mit dem Kopf und den angekreuzten Positionen des Vorschlags.
        var call = _world.Actions.CalculateCalls.Should().ContainSingle().Subject;
        call.Lines.Should().HaveCount(3);
        call.Header.DiscountPercent.Should().Be(10m, "ohne Kundenrabatt gelten die Rabattstufen des Auftrags (R-07)");
    }

    [Fact]
    public async Task Kunde_Adresse_Kontakt_und_MwSt_kommen_von_der_letzten_Serienrechnung()
    {
        var orderCustomer = _world.AddCustomer(20001, "Testkunde Alpha");
        var billedCustomer = _world.AddCustomer(20002, "Testkunde Beta");
        var address = _world.AddressList.Single(entry => entry.Id == billedCustomer.AddressId);
        var contact = address.Contacts[0];
        var order = _world.AddOrder(30001, orderCustomer);
        _world.AddPeriod(order, _world.AddItem("M-100"));
        var previousVat = Guid.NewGuid();
        _world.ReadStore.ListByOrderAsync(order.OrderId, Arg.Any<CancellationToken>()).Returns(
        [
            Summary(billedCustomer.Id, address.Id, contact.Id, previousVat, new DateOnly(2026, 9, 30), isSeries: true),
            Summary(orderCustomer.Id, null, null, _world.VatCodeId, new DateOnly(2026, 10, 15), isSeries: false),
        ]);

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        var invoice = result.Value.Invoices.Single();
        invoice.Header.CustomerId.Should().Be(billedCustomer.Id);
        invoice.Header.InvoiceAddressId.Should().Be(address.Id);
        invoice.Header.InvoiceContactId.Should().Be(contact.Id);
        invoice.Header.VatCodeId.Should().Be(previousVat);
        invoice.Dto.CustomerName.Should().Be("Testkunde Beta");
        invoice.Dto.InvoiceContactName.Should().Be(contact.Name);
        invoice.SelectedLines.Should().OnlyContain(line => line.VatCodeId == previousVat);
    }

    [Fact]
    public async Task Interner_Kunde_erhaelt_das_Dossier_des_Ursprungsauftrags_und_den_Code_der_Einstellung()
    {
        var sourceDossier = new InvoiceDossier(Guid.NewGuid(), 1_400_007, "Ursprung", _world.DepartmentId, null, null, new(null, null, null), false, null, false);
        _world.DossierList.Add(sourceDossier);
        var source = new InvoicingOrderHeader(Guid.NewGuid(), 29001, sourceDossier.Id, null, null, null, string.Empty, 0, 1, null, null, 1m, 0m, 0m, 0m, 0m, false, 0m, 0m, false);
        _world.OrderHeaders.Add(source);
        var order = _world.AddOrder(30001, _world.AddCustomer(10001, "Interner Bereich", accountProposal: 20), sourceOrderId: source.OrderId);
        _world.AddPeriod(order, _world.AddItem("M-100"));
        _world.Settings = InvoiceSettings.Default with { InternalVatCodeId = _world.InternalVatCodeId };

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        var invoice = result.Value.Invoices.Single();
        invoice.Dto.IsInternalCustomer.Should().BeTrue();
        invoice.Header.TargetDossierId.Should().Be(sourceDossier.Id);
        invoice.Dto.TargetDossierNumber.Should().Be(1_400_007);
        invoice.Header.VatCodeId.Should().Be(_world.InternalVatCodeId);
        invoice.Blocking.Should().BeEmpty();
    }

    [Fact]
    public async Task Interner_Kunde_ohne_Belastungs_Dossier_ist_nicht_speicherbar()
    {
        var order = _world.AddOrder(30001, _world.AddCustomer(10001, "Interner Bereich", accountProposal: 30));
        _world.AddPeriod(order, _world.AddItem("M-100"));

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        result.Value.Invoices.Single().Blocking.Should().ContainSingle().Which.Should().Contain("Belastungs-Dossier");
    }

    [Fact]
    public async Task Eingaben_der_Maske_liegen_ueber_dem_Vorschlag()
    {
        var customer = _world.AddCustomer(20001, "Testkunde Alpha");
        var other = _world.AddCustomer(20002, "Testkunde Beta");
        var order = _world.AddOrder(30001, customer);
        var first = _world.AddPeriod(order, _world.AddItem("M-100"));
        var second = _world.AddPeriod(order, _world.AddItem("M-200"));
        var fee = _world.AddItem("G-900", isOverwritable: true, kind: PriceLineKind.Fee);
        var newVat = Guid.NewGuid();
        var input = new SeriesInvoiceInput(order.OrderId, null, null, true, other.Id, null, Guid.NewGuid(), null, new DateOnly(2026, 12, 1), (int)PaymentSlipKind.None, 50m,
        [
            new SeriesLineInput(SeriesRules.RentLineKey(first.RentAccountLineId, first.DateFrom, first.DateTo), true, null, null, 4m, 5m, 80m, false, 15m, newVat, null, null, true, null),
            new SeriesLineInput(SeriesRules.RentLineKey(second.RentAccountLineId, second.DateFrom, second.DateTo), false, null, null, 3m, 2m, 100m, false, 0m, null, null, null, false, null),
            new SeriesLineInput("m:1", true, fee.Id, "Bearbeitungsgebühr November", 0m, 1m, 35m, false, 0m, null, null, null, false, null),
        ]);

        var result = await _world.Builder().BuildAsync(_world.Request, [input], [order.OrderId], null, CancellationToken.None);

        var invoice = result.Value.Invoices.Single();
        invoice.Dto.IsSelected.Should().BeTrue();
        invoice.Header.CustomerId.Should().Be(other.Id);
        invoice.Header.InvoiceAddressId.Should().Be(other.AddressId, "ein anderer Kunde bringt seine Rechnungsadresse mit");
        invoice.Header.InvoiceContactId.Should().BeNull("ein Kontakt, der nicht zur Rechnungsadresse gehört, wird leer");
        invoice.Header.PaymentSlipKind.Should().Be(PaymentSlipKind.None);
        invoice.Header.AdvanceAmount.Should().Be(50m);
        invoice.Header.ValueDate.Should().BeNull("das Valutadatum ist für diesen Benutzer nicht änderbar (R-77)");

        invoice.SelectedLines.Should().HaveCount(2, "die abgewählte Position wird nicht gespeichert");
        var rent = invoice.SelectedLines[0];
        rent.Factor.Should().Be(4m);
        rent.Quantity.Should().Be(5m);
        rent.UnitPrice.Should().Be(80m);
        rent.DiscountPercent.Should().Be(15m);
        rent.VatCodeId.Should().Be(newVat);
        rent.IsFinalInvoice.Should().BeTrue();
        rent.Periods!.Single().Period.Should().Be(4m);
        var manual = invoice.SelectedLines[1];
        manual.Origin.Should().Be(InvoiceLineOrigin.Manual);
        manual.ItemName.Should().Be("Bearbeitungsgebühr November");
        manual.OrderId.Should().Be(order.OrderId);
        manual.UnitPrice.Should().Be(35m);

        invoice.Dto.Lines.Should().HaveCount(3);
        invoice.Dto.Lines[1].IsSelected.Should().BeFalse();
        invoice.Dto.Lines[1].NetAmount.Should().Be(0m, "abgewählte Positionen zählen nicht zur Rechnung");
        invoice.Dto.Amounts.AdvanceAmount.Should().Be(50m);
    }

    [Fact]
    public async Task Gesperrter_Kunde_und_Rechnung_ohne_Position_sind_nicht_speicherbar()
    {
        var order = _world.AddOrder(30001, _world.AddCustomer(20001, "Testkunde Alpha", isBlocked: true));
        var period = _world.AddPeriod(order, _world.AddItem("M-100"));
        var input = SeriesTestWorld.Selected(order.OrderId) with
        {
            Lines = [new SeriesLineInput(SeriesRules.RentLineKey(period.RentAccountLineId, period.DateFrom, period.DateTo), false, null, null, 3m, 2m, 100m, false, 0m, null, null, null, false, null)],
        };

        var result = await _world.Builder().BuildAsync(_world.Request, [input], null, null, CancellationToken.None);

        var blocking = result.Value.Invoices.Single().Blocking;
        blocking.Should().Contain(text => text.Contains("gesperrt"));
        blocking.Should().Contain("Keine Position angekreuzt.");
    }

    /// <summary>R-43: Ein fehlender MwSt.-Satz ist ein Hinweis; der Entwurf bleibt speicherbar.</summary>
    [Fact]
    public async Task Hinweise_des_Rechnens_verhindern_das_Speichern_nicht()
    {
        var order = _world.AddOrder(30001, _world.AddCustomer(20001, "Testkunde Alpha"));
        _world.AddPeriod(order, _world.AddItem("M-100"));

        var result = await _world.Builder().BuildAsync(_world.Request with { VatCodeId = Guid.Empty }, [SeriesTestWorld.Selected(order.OrderId)], null, null, CancellationToken.None);

        var invoice = result.Value.Invoices.Single();
        invoice.SelectedLines.Should().OnlyContain(line => line.VatCodeId == null);
        invoice.Dto.Problems.Should().ContainSingle().Which.Should().Contain("MwSt.-Code");
        invoice.Blocking.Should().BeEmpty();
    }

    /// <summary>R-86: Aufträge, die im Lauf schon eine Rechnung haben, werden nicht erneut vorgeschlagen.</summary>
    [Fact]
    public async Task Auftraege_mit_Rechnung_im_Lauf_fehlen_im_Vorschlag()
    {
        var customer = _world.AddCustomer(20001, "Testkunde Alpha");
        var done = _world.AddOrder(30001, customer);
        var open = _world.AddOrder(30002, customer);
        var item = _world.AddItem("M-100");
        _world.AddPeriod(done, item);
        _world.AddPeriod(open, item);

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, [done.OrderId], CancellationToken.None);

        result.Value.Invoices.Select(invoice => invoice.Dto.OrderNumber).Should().Equal(30002);
    }

    [Fact]
    public async Task Unbekanntes_Dossier_wird_abgelehnt()
    {
        var result = await _world.Builder().BuildAsync(_world.Request with { DossierId = Guid.NewGuid() }, null, null, null, CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Message.Should().Contain("Dossier");
    }

    /// <summary>
    /// R-86: Das Mietkonto erfährt von einer Rechnung erst beim Abschliessen (R-87). Perioden auf einem
    /// Entwurf – auch aus einem anderen Lauf oder aus der Maske «Rechnung» – und auf einer Rechnung, deren
    /// Nachmeldung fehlt, schlägt die Serie nicht erneut vor; eine überschneidende Periode zählt als
    /// fakturiert. Übernommene definitive Rechnungen sperren nichts, ihre Zeit deckt «fakturiert bis» am
    /// Mietkonto (übernommene Entwürfe und Storno-Gutschriften: SeriesHeldRentPeriodsTests).
    /// </summary>
    [Fact]
    public async Task Perioden_auf_einer_nicht_geloeschten_Rechnung_werden_nicht_erneut_vorgeschlagen()
    {
        var customer = _world.AddCustomer(20001, "Testkunde Alpha");
        var partly = _world.AddOrder(30001, customer);
        var fully = _world.AddOrder(30002, customer);
        var legacyOnly = _world.AddOrder(30003, customer);
        var item = _world.AddItem("M-100");
        var billed = _world.AddPeriod(partly, item);
        var open = _world.AddPeriod(partly, _world.AddItem("M-200"));
        var overlapping = _world.AddPeriod(fully, item);
        var untouched = _world.AddPeriod(legacyOnly, item);

        var draft = RentInvoice(partly.OrderId, billed.RentAccountLineId, billed.DateFrom, billed.DateTo);
        var other = RentInvoice(fully.OrderId, overlapping.RentAccountLineId, new DateOnly(2026, 10, 1), new DateOnly(2026, 11, 15));
        var legacy = RentInvoice(legacyOnly.OrderId, untouched.RentAccountLineId, untouched.DateFrom, untouched.DateTo);
        _world.ReadStore.ListByOrderAsync(partly.OrderId, Arg.Any<CancellationToken>()).Returns([Row(draft, InvoiceStatus.Draft, isLegacy: false)]);
        _world.ReadStore.ListByOrderAsync(fully.OrderId, Arg.Any<CancellationToken>()).Returns([Row(other, InvoiceStatus.Final, isLegacy: false)]);
        _world.ReadStore.ListByOrderAsync(legacyOnly.OrderId, Arg.Any<CancellationToken>()).Returns([Row(legacy, InvoiceStatus.Final, isLegacy: true)]);
        _world.Documents.ListWithLinesAsync(Arg.Any<IReadOnlyCollection<InvoiceDocumentId>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<InvoiceDocument>)[.. new[] { draft, other, legacy }.Where(document => call.Arg<IReadOnlyCollection<InvoiceDocumentId>>().Contains(document.Id))]);

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        var invoices = result.Value.Invoices;
        invoices.Select(invoice => invoice.Dto.OrderNumber).Should().Equal(30001, 30003);
        invoices[0].Dto.Lines.Should().ContainSingle().Which.Key.Should().Be(SeriesRules.RentLineKey(open.RentAccountLineId, open.DateFrom, open.DateTo));
        invoices[1].Dto.Lines.Should().ContainSingle().Which.Key.Should().Be(SeriesRules.RentLineKey(untouched.RentAccountLineId, untouched.DateFrom, untouched.DateTo));

        // Gebündelt gelesen: ein Aufruf für alle Rechnungen des Vorschlags.
        await _world.Documents.Received(1).ListWithLinesAsync(Arg.Any<IReadOnlyCollection<InvoiceDocumentId>>(), Arg.Any<CancellationToken>());
    }

    /// <summary>
    /// R-23, R-24: Preis aus der Auftragsposition derselben Etappe und desselben Artikels, wenn er ≠ 0 ist;
    /// Rabatt ist der Gesamtrabatt des Auftrags, wenn er > 0 ist, sonst der Rabatt der Auftragsposition.
    /// Ohne Auftragsposition gilt die Preisfindung.
    /// </summary>
    [Fact]
    public async Task Preis_und_Rabatt_kommen_aus_der_Auftragsposition_der_Etappe()
    {
        var customer = _world.AddCustomer(20001, "Testkunde Alpha");
        var withOrderDiscount = _world.AddOrder(30001, customer, discount: 10m);
        var withoutOrderDiscount = _world.AddOrder(30002, customer);
        var item = _world.AddItem("M-100");
        var unpriced = _world.AddItem("M-200");
        var firstTask = Guid.NewGuid();
        var secondTask = Guid.NewGuid();
        _world.AddPeriod(withOrderDiscount, item, taskId: firstTask);
        _world.AddPeriod(withoutOrderDiscount, item, taskId: secondTask);
        _world.AddPeriod(withoutOrderDiscount, unpriced);
        _world.AddPosition(withOrderDiscount, firstTask, item, 120m, 120m, 5m);
        _world.AddPosition(withoutOrderDiscount, secondTask, item, 130m, 130m, 5m);

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        var first = result.Value.Invoices[0].SelectedLines.Should().ContainSingle().Subject;
        first.UnitPrice.Should().Be(120m);
        first.DiscountPercent.Should().Be(10m, "der Gesamtrabatt des Auftrags geht dem Rabatt der Position vor (R-24)");
        first.DocumentNumber.Should().Be(7);
        var second = result.Value.Invoices[1].SelectedLines;
        second.Single(line => line.ItemId == item.Id).Should().BeEquivalentTo(new { UnitPrice = 130m, DiscountPercent = 5m });
        second.Single(line => line.ItemId == unpriced.Id).UnitPrice.Should().Be(100m, "ohne Auftragsposition gilt die Preisfindung");
        await _world.Items.Received(1).FindPriceAsync(Arg.Is<InvoicePriceRequest>(request => request.ItemId == unpriced.Id && request.Date == SeriesTestWorld.Today), Arg.Any<CancellationToken>());
    }

    /// <summary>R-23: Stichtag der Preisfindung ist das Valutadatum, sonst heute.</summary>
    [Fact]
    public async Task Die_Preisfindung_gilt_am_Valutadatum()
    {
        _world.Organisation.GetCurrentUserAsync(Arg.Any<CancellationToken>()).Returns(new InvoiceUser(_world.UserId, _world.DepartmentId, false, CanEditInvoiceValueDate: true));
        var order = _world.AddOrder(30001, _world.AddCustomer(20001, "Testkunde Alpha"));
        _world.AddPeriod(order, _world.AddItem("M-100"));
        var valueDate = new DateOnly(2026, 12, 15);

        var result = await _world.Builder().BuildAsync(_world.Request, [SeriesTestWorld.Selected(order.OrderId) with { ValueDate = valueDate }], null, null, CancellationToken.None);

        result.Value.Invoices.Single().Header.ValueDate.Should().Be(valueDate);
        await _world.Items.Received(1).FindPriceAsync(Arg.Is<InvoicePriceRequest>(request => request.Date == valueDate), Arg.Any<CancellationToken>());
    }

    /// <summary>R-46: Den Fremdwährungspreis der Auftragsposition übernimmt die Rechnung nur in der Währung des Auftrags; sonst gilt R2(p / k).</summary>
    [Fact]
    public async Task Der_Fremdwaehrungspreis_des_Auftrags_gilt_nur_in_seiner_Waehrung()
    {
        var euro = Guid.NewGuid();
        var customer = _world.AddCustomer(20001, "Testkunde Alpha");
        _world.CustomerList[0] = customer with { CurrencyId = euro };
        var customerCurrency = _world.AddOrder(30001, customer);
        var orderCurrency = _world.AddOrder(30002, customer);
        _world.OrderHeaders[1] = orderCurrency with { CurrencyId = euro, ExchangeRate = 0.95m };
        var item = _world.AddItem("M-100");
        var firstTask = Guid.NewGuid();
        var secondTask = Guid.NewGuid();
        _world.AddPeriod(customerCurrency, item, taskId: firstTask);
        _world.AddPeriod(orderCurrency, item, taskId: secondTask);
        _world.AddPosition(customerCurrency, firstTask, item, 100m, 90m, 0m);
        _world.AddPosition(orderCurrency, secondTask, item, 100m, 105m, 0m);
        _world.Finance.GetRateAsync(euro, Arg.Any<DateOnly>(), Arg.Any<CancellationToken>()).Returns(new InvoiceRate(euro, "EUR", false, 0.9345m, true));

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        result.Value.Invoices[0].SelectedLines.Single().UnitPriceForeign.Should().Be(107.01m, "die Rechnung lautet auf die Währung des Kunden: R2(100 / 0.9345)");
        result.Value.Invoices[1].SelectedLines.Single().UnitPriceForeign.Should().Be(105m, "die Rechnung trägt Währung und Kurs des Auftrags");
    }

    /// <summary>F-23: Im Original war die Periode ganzzahlig abgelegt; halbe Perioden gingen verloren.</summary>
    [Fact]
    public async Task Halbe_Perioden_bleiben_erhalten()
    {
        var order = _world.AddOrder(30001, _world.AddCustomer(20001, "Testkunde Alpha"));
        _world.AddPeriod(order, _world.AddItem("M-100"), quantity: 2m, period: 1.5m);

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        var invoice = result.Value.Invoices.Single();
        var line = invoice.SelectedLines.Single();
        line.Factor.Should().Be(1.5m);
        line.Periods!.Single().Period.Should().Be(1.5m);
        invoice.Dto.Lines.Single().NetAmount.Should().Be(300m, "2 × 1.5 × 100");
    }

    /// <summary>Eine Rechnung mit einer Mietposition und ihrer Periode (Mietkonto-Position und Zeitraum).</summary>
    private static InvoiceDocument RentInvoice(Guid orderId, Guid rentAccountLineId, DateOnly from, DateOnly to) =>
        InvoiceTestData.Draft(InvoiceTestData.Line(kind: PriceLineKind.Rent, origin: InvoiceLineOrigin.RentAccount) with
        {
            OrderId = orderId,
            Periods =
            [
                new InvoiceLinePeriodData
                {
                    OrderId = orderId,
                    ItemId = InvoiceTestData.ItemId,
                    RentAccountLineId = rentAccountLineId,
                    Period = 3m,
                    Quantity = 2m,
                    DateFrom = from,
                    DateTo = to,
                },
            ],
        });

    private InvoiceSummaryRow Row(InvoiceDocument document, int status, bool isLegacy) =>
        new(document.Id.Value, status == InvoiceStatus.Final ? 1_256_100 : null, InvoiceKind.Invoice, status, SeriesTestWorld.Today, SeriesTestWorld.Today, _world.DossierId, null,
            _world.CustomerList[0].Id, null, null, _world.VatCodeId, _world.BaseCurrencyId, 100m, 100m, 0m, false, null, isLegacy, LedgerExportState.NotRequired, 1);

    private InvoiceSummaryRow Summary(Guid customerId, Guid? addressId, Guid? contactId, Guid vatCodeId, DateOnly date, bool isSeries) =>
        new(Guid.NewGuid(), 1_250_000, InvoiceKind.Invoice, InvoiceStatus.Final, date, date, _world.DossierId, null, customerId, addressId, contactId, vatCodeId,
            _world.BaseCurrencyId, 100m, 100m, 0m, isSeries, null, true, LedgerExportState.LegacyAssumed, 1);
}
