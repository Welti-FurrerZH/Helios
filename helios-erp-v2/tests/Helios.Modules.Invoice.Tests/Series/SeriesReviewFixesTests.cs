using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Domain.Series;
using Helios.Modules.Invoice.Tests.Domain;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Series;

/// <summary>
/// Berichtigungen aus der Prüfung der Serienfakturierung (Befunde serie/B1, B2, B4, B5, B6, B7, B8,
/// B10 und ablauf/B8). Jeder Test scheitert ohne seine Berichtigung.
/// </summary>
public sealed class SeriesReviewFixesTests
{
    private readonly SeriesTestWorld _world = new();

    private SaveSeriesRunHandler SaveHandler() =>
        new(_world.Runs, _world.Builder(), _world.Actions, _world.Checkpoint, _world.Rent, _world.User, NullLogger<SaveSeriesRunHandler>.Instance);

    private FinalizeSeriesRunHandler FinalizeHandler() =>
        new(_world.Runs, _world.Actions, _world.Checkpoint, _world.Clock, _world.User, NullLogger<FinalizeSeriesRunHandler>.Instance);

    private static string? Rule(IResultBase result) =>
        result.Errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null;

    // ---- serie/B1: Preis, Rabatt und Dokumentnr. aus Auftragspositionen in jedem Status ------------

    /// <summary>
    /// Nach der ersten Einzelrechnung mit Miete ist die Miet-Auftragsposition besetzt (35) oder
    /// fakturiert (45), nach «Aufträge schliessen» steht sie auf 99. Der vereinbarte Preis, der Rabatt
    /// und die Etappennummer gelten trotzdem weiter (Original <c>usp_INVOv3_InitNewInvoiceSeries.sql:747, :758-761</c>).
    /// </summary>
    [Fact]
    public async Task Preis_Rabatt_und_Dokumentnr_kommen_auch_aus_fakturierten_und_geschlossenen_Auftragspositionen()
    {
        var customer = _world.AddCustomer(20001, "Testkunde Alpha");
        var invoiced = _world.AddOrder(30001, customer);
        var closed = _world.AddOrder(30002, customer);
        var item = _world.AddItem("M-100");
        var invoicedTask = Guid.NewGuid();
        var closedTask = Guid.NewGuid();
        _world.AddPeriod(invoiced, item, taskId: invoicedTask);
        _world.AddPeriod(closed, item, taskId: closedTask);
        _world.AddPosition(invoiced, invoicedTask, item, 2.50m, 2.50m, 5m, status: 45, taskNumber: 4);
        _world.AddPosition(closed, closedTask, item, 3.00m, 3.00m, 0m, status: 99, taskNumber: 9);

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        var first = result.Value.Invoices[0].SelectedLines.Should().ContainSingle().Subject;
        first.UnitPrice.Should().Be(2.50m, "der Preis der Auftragsposition gilt, auch wenn sie schon fakturiert ist (nicht die Preisliste mit 100)");
        first.DiscountPercent.Should().Be(5m);
        first.DocumentNumber.Should().Be(4, "die Dokumentnr. kommt aus der Etappe");
        first.OrderPositionId.Should().BeNull("die Serienzeile besetzt keine Auftragsposition");
        var second = result.Value.Invoices[1].SelectedLines.Should().ContainSingle().Subject;
        second.UnitPrice.Should().Be(3.00m);
        second.DocumentNumber.Should().Be(9);
        await _world.Items.DidNotReceiveWithAnyArgs().FindPriceAsync(default!, default);
        result.Value.Warnings.Should().BeEmpty();
    }

    /// <summary>Scheitert das Lesen der Positionen, rechnet die Serie nicht still mit der Preisliste weiter.</summary>
    [Fact]
    public async Task Scheitert_das_Lesen_der_Auftragspositionen_ist_die_Rechnung_nicht_speicherbar()
    {
        var order = _world.AddOrder(30001, _world.AddCustomer(20001, "Testkunde Alpha"));
        var item = _world.AddItem("M-100");
        var task = Guid.NewGuid();
        _world.AddPeriod(order, item, taskId: task);
        _world.AddPosition(order, task, item, 2.50m, 2.50m, 0m);
        _world.OrderPositions.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<SeriesOrderPositions>("Auftrag nicht erreichbar."));
        _world.Orders.GetBillablePositionsAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<IReadOnlyList<BillablePosition>>("Auftrag nicht erreichbar."));

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        result.Value.Invoices.Single().Blocking.Should().Contain(SeriesErrors.OrderPositionsFailedMessage);
    }

    /// <summary>Solange der Auftrag das Angebot nicht hat, gilt der bisherige Weg – mit einem Hinweis statt still.</summary>
    [Fact]
    public async Task Ohne_Anschluss_der_Auftragspositionen_nennt_der_Vorschlag_den_Rueckfall()
    {
        _world.OrderPositions.IsAvailable.Returns(false);
        var order = _world.AddOrder(30001, _world.AddCustomer(20001, "Testkunde Alpha"));
        var item = _world.AddItem("M-100");
        var task = Guid.NewGuid();
        _world.AddPeriod(order, item, taskId: task);
        _world.AddPosition(order, task, item, 120m, 120m, 0m);

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        result.Value.Warnings.Should().Contain(SeriesErrors.OrderPositionsUnavailableWarning);
        result.Value.Invoices.Single().SelectedLines.Single().UnitPrice.Should().Be(120m);
        await _world.OrderPositions.DidNotReceiveWithAnyArgs().GetAsync(default!, default);
    }

    // ---- serie/B2: Gebühren des Auftrags ---------------------------------------------------------------

    /// <summary>
    /// Original <c>:913-1027</c>: Jede Serienrechnung trägt die Gebühren des Auftrags (Art 4, jeder Status)
    /// mit Menge, Preis und Rabatt der Position, Stunden/Periode der ersten Mietposition und der Art
    /// «Dienstleistung», damit die Gebühr mit der Periode zählt.
    /// </summary>
    [Fact]
    public async Task Die_Gebuehren_des_Auftrags_stehen_auf_jeder_Serienrechnung()
    {
        var order = _world.AddOrder(30001, _world.AddCustomer(20001, "Testkunde Alpha"));
        var rentItem = _world.AddItem("M-100");
        var insurance = _world.AddItem("G-900", kind: PriceLineKind.Fee);
        var task = Guid.NewGuid();
        var period = _world.AddPeriod(order, rentItem, quantity: 2m, period: 3m, taskId: task);
        _world.AddPosition(order, task, rentItem, 4.00m, 4.00m, 0m, status: 45, taskNumber: 5);
        var fee = _world.AddPosition(order, Guid.NewGuid(), insurance, 1.50m, 1.50m, 10m, status: 45, quantity: 1m);

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        var invoice = result.Value.Invoices.Single();
        invoice.SelectedLines.Should().HaveCount(2);
        var line = invoice.SelectedLines.Single(entry => entry.ItemId == insurance.Id);
        line.Origin.Should().Be(InvoiceLineOrigin.OrderPosition);
        line.Kind.Should().Be(PriceLineKind.Service, "als Dienstleistung zählt die Periode (wie R-25)");
        line.Quantity.Should().Be(1m);
        line.Factor.Should().Be(3m, "Stunden/Periode der ersten Mietposition");
        line.UnitPrice.Should().Be(1.50m);
        line.DiscountPercent.Should().Be(10m, "Rabatt der Auftragsposition");
        line.DocumentNumber.Should().Be(5);
        line.DateFrom.Should().Be(period.DateFrom);
        line.DateTo.Should().Be(period.DateTo);
        line.OrderPositionId.Should().BeNull("die Gebühr hängt meist schon an der ersten Einzelrechnung");
        line.Periods.Should().BeNullOrEmpty("die Gebühr ist keine Mietperiode");
        var dto = invoice.Dto.Lines.Single(entry => entry.ItemId == insurance.Id);
        dto.Key.Should().Be(SeriesRules.FeeLineKey(fee.PositionId));
        dto.NetAmount.Should().Be(4.50m, "1 × 3 × 1.50");
    }

    /// <summary>Die Gebühr lässt sich wie jede vorgeschlagene Zeile abwählen und ändern; sie wird nicht zur Position von Hand.</summary>
    [Fact]
    public async Task Eine_Gebuehr_laesst_sich_abwaehlen_und_aendern()
    {
        var order = _world.AddOrder(30001, _world.AddCustomer(20001, "Testkunde Alpha"));
        var insurance = _world.AddItem("G-900", kind: PriceLineKind.Fee);
        var cleaning = _world.AddItem("G-910", kind: PriceLineKind.Fee);
        _world.AddPeriod(order, _world.AddItem("M-100"));
        var dropped = _world.AddPosition(order, Guid.NewGuid(), insurance, 1.50m, 1.50m, 0m);
        var changed = _world.AddPosition(order, Guid.NewGuid(), cleaning, 2.00m, 2.00m, 0m, quantity: 1m);
        var input = SeriesTestWorld.Selected(order.OrderId) with
        {
            Lines =
            [
                new SeriesLineInput(SeriesRules.FeeLineKey(dropped.PositionId), false, insurance.Id, null, 3m, 1m, 1.50m, false, 0m, null, null, null, false, null),
                new SeriesLineInput(SeriesRules.FeeLineKey(changed.PositionId), true, cleaning.Id, null, 1m, 2m, 5m, false, 0m, null, null, null, false, null),
            ],
        };

        var result = await _world.Builder().BuildAsync(_world.Request, [input], [order.OrderId], null, CancellationToken.None);

        var invoice = result.Value.Invoices.Single();
        invoice.SelectedLines.Should().NotContain(line => line.ItemId == insurance.Id);
        var line = invoice.SelectedLines.Single(entry => entry.ItemId == cleaning.Id);
        line.Origin.Should().Be(InvoiceLineOrigin.OrderPosition);
        line.Factor.Should().Be(1m);
        line.Quantity.Should().Be(2m);
        line.UnitPrice.Should().Be(5m);
        invoice.Dto.Lines.Should().HaveCount(3, "Miete und zwei Gebühren, keine zusätzliche Position von Hand");
    }

    // ---- serie/B4: Mindestmenge ----------------------------------------------------------------------

    /// <summary>R-82, Original <c>:756</c>: mindestens die Mindestmenge des Artikels; die Periode behält die tatsächliche Menge.</summary>
    [Fact]
    public async Task Die_Mindestmenge_des_Artikels_gilt_fuer_die_Mietposition()
    {
        var order = _world.AddOrder(30001, _world.AddCustomer(20001, "Testkunde Alpha"));
        _world.AddPeriod(order, _world.AddItem("M-100", minQuantity: 10m), quantity: 3m, period: 2m);
        _world.AddPeriod(order, _world.AddItem("M-200", minQuantity: 5m), quantity: 8m, period: 2m);

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        var invoice = result.Value.Invoices.Single();
        var raised = invoice.SelectedLines.Single(line => line.ItemNumber == "M-100");
        raised.Quantity.Should().Be(10m);
        raised.Periods!.Single().Quantity.Should().Be(3m, "das Mietkonto erfährt die tatsächliche Menge");
        invoice.SelectedLines.Single(line => line.ItemNumber == "M-200").Quantity.Should().Be(8m);
        invoice.Dto.Lines.Single(line => line.ItemNumber == "M-100").NetAmount.Should().Be(2000m, "10 × 2 × 100");
    }

    // ---- serie/B5: Zahlteil der Vorrechnung ------------------------------------------------------------

    /// <summary>
    /// Original <c>:598-600</c>: Der Zahlteil kommt von der Vorrechnung. Ohne Vorrechnung gilt QR (R-08);
    /// die Eingabe der Maske gilt in beide Richtungen.
    /// </summary>
    [Fact]
    public async Task Der_Zahlteil_kommt_von_der_Vorrechnung()
    {
        var customer = _world.AddCustomer(20001, "Testkunde Alpha");
        var withoutSlip = _world.AddOrder(30001, customer);
        var withSlip = _world.AddOrder(30002, customer);
        var first = _world.AddOrder(30003, customer);
        var item = _world.AddItem("M-100");
        _world.AddPeriod(withoutSlip, item);
        _world.AddPeriod(withSlip, item);
        _world.AddPeriod(first, item);
        var previousWithout = SeriesInvoice(withoutSlip.OrderId, PaymentSlipKind.None);
        var previousWith = SeriesInvoice(withSlip.OrderId, PaymentSlipKind.Qr);
        _world.ReadStore.ListByOrderAsync(withoutSlip.OrderId, Arg.Any<CancellationToken>()).Returns([Row(previousWithout, customer.Id, isSeries: true, new DateOnly(2026, 9, 30))]);
        _world.ReadStore.ListByOrderAsync(withSlip.OrderId, Arg.Any<CancellationToken>()).Returns([Row(previousWith, customer.Id, isSeries: true, new DateOnly(2026, 9, 30))]);
        ServeDocuments(previousWithout, previousWith);

        var proposal = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        var invoices = proposal.Value.Invoices;
        invoices[0].Header.PaymentSlipKind.Should().Be(PaymentSlipKind.None, "die letzte Serienrechnung hatte keinen Zahlteil");
        invoices[0].Dto.PaymentSlipKind.Should().Be((int)PaymentSlipKind.None);
        invoices[1].Header.PaymentSlipKind.Should().Be(PaymentSlipKind.Qr);
        invoices[2].Header.PaymentSlipKind.Should().Be(PaymentSlipKind.Qr, "ohne Vorrechnung gilt QR wie bei jeder neuen Rechnung");

        // Die Eingabe der Maske gilt in beide Richtungen.
        var chosen = await _world.Builder().BuildAsync(
            _world.Request,
            [SeriesTestWorld.Selected(withoutSlip.OrderId) with { PaymentSlipKind = (int)PaymentSlipKind.Qr }, SeriesTestWorld.Selected(withSlip.OrderId) with { PaymentSlipKind = (int)PaymentSlipKind.None }],
            [withoutSlip.OrderId, withSlip.OrderId],
            null,
            CancellationToken.None);
        chosen.Value.Invoices[0].Header.PaymentSlipKind.Should().Be(PaymentSlipKind.Qr);
        chosen.Value.Invoices[1].Header.PaymentSlipKind.Should().Be(PaymentSlipKind.None);
    }

    // ---- serie/B7: letzte Einzelrechnung mit Miete ohne Grenze -------------------------------------------

    /// <summary>
    /// Original <c>:504-525</c>: Ohne Serienrechnung gelten Kunde, Adresse und Kontakt der neuesten
    /// Einzelrechnung mit einer Mietposition des Auftrags – auch wenn viele neuere ohne Miete folgen.
    /// </summary>
    [Fact]
    public async Task Die_Vorgaben_kommen_von_der_letzten_Einzelrechnung_mit_Miete_auch_hinter_vielen_neueren()
    {
        var orderCustomer = _world.AddCustomer(20001, "Auftraggeber Alpha");
        var tenant = _world.AddCustomer(20002, "Mieter Beta");
        var tenantAddress = _world.AddressList.Single(address => address.Id == tenant.AddressId);
        var order = _world.AddOrder(30001, orderCustomer);
        _world.AddPeriod(order, _world.AddItem("M-100"));

        var documents = new List<InvoiceDocument>();
        var rows = new List<InvoiceSummaryRow>();
        for (var index = 0; index < 12; index++)
        {
            // Transport, Reinigung, Nachverrechnung: ohne Miete, an den Auftraggeber.
            var document = InvoiceTestData.Draft(InvoiceTestData.Line(kind: PriceLineKind.Sales) with { OrderId = order.OrderId });
            documents.Add(document);
            rows.Add(Row(document, orderCustomer.Id, isSeries: false, new DateOnly(2026, 11, 20).AddDays(-index)));
        }

        var rentInvoice = InvoiceTestData.Draft(InvoiceTestData.Line(kind: PriceLineKind.Rent, origin: InvoiceLineOrigin.RentAccount) with { OrderId = order.OrderId });
        documents.Add(rentInvoice);
        rows.Add(Row(rentInvoice, tenant.Id, isSeries: false, new DateOnly(2026, 1, 31)) with { InvoiceAddressId = tenantAddress.Id, InvoiceContactId = tenantAddress.Contacts[0].Id });
        _world.ReadStore.ListByOrderAsync(order.OrderId, Arg.Any<CancellationToken>()).Returns(rows);
        ServeDocuments([.. documents]);

        var result = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);

        var invoice = result.Value.Invoices.Single();
        invoice.Header.CustomerId.Should().Be(tenant.Id, "die letzte Rechnung mit Miete ging an den Mieter");
        invoice.Header.InvoiceAddressId.Should().Be(tenantAddress.Id);
        invoice.Header.InvoiceContactId.Should().Be(tenantAddress.Contacts[0].Id);
    }

    // ---- serie/B10: Belastungs-Dossier nur für interne Kunden --------------------------------------------

    /// <summary>R-72: Für externe Kunden hat das Belastungs-Dossier keine Bedeutung und hält die Rechnung nicht an.</summary>
    [Fact]
    public async Task Externer_Kunde_traegt_kein_Belastungs_Dossier_und_wird_davon_nicht_angehalten()
    {
        var customer = _world.AddCustomer(20001, "Testkunde Alpha");
        var order = _world.AddOrder(30001, customer);
        _world.AddPeriod(order, _world.AddItem("M-100"));
        var closedDossier = new InvoiceDossier(Guid.NewGuid(), 1_400_009, "Abgeschlossen", _world.DepartmentId, null, null, new(null, null, null), true, new DateOnly(2026, 6, 30), false);
        _world.DossierList.Add(closedDossier);
        var previous = SeriesInvoice(order.OrderId, PaymentSlipKind.Qr);
        _world.ReadStore.ListByOrderAsync(order.OrderId, Arg.Any<CancellationToken>())
            .Returns([Row(previous, customer.Id, isSeries: true, new DateOnly(2026, 9, 30)) with { TargetDossierId = closedDossier.Id }]);
        ServeDocuments(previous);

        var proposal = await _world.Builder().BuildAsync(_world.Request, null, null, null, CancellationToken.None);
        var entered = await _world.Builder().BuildAsync(
            _world.Request, [SeriesTestWorld.Selected(order.OrderId) with { TargetDossierId = closedDossier.Id }], [order.OrderId], null, CancellationToken.None);

        foreach (var invoice in new[] { proposal.Value.Invoices.Single(), entered.Value.Invoices.Single() })
        {
            invoice.Blocking.Should().BeEmpty();
            invoice.Header.TargetDossierId.Should().BeNull();
            invoice.Dto.TargetDossierId.Should().BeNull();
        }
    }

    // ---- serie/B6: Sammeldruck in Teilen ---------------------------------------------------------------

    /// <summary>Ein Sammeldruck fasst höchstens 200 Rechnungen; ein Lauf mit 201 kommt in zwei Teilen, das Journal je Teil.</summary>
    [Fact]
    public async Task Ein_Lauf_mit_mehr_als_200_definitiven_Rechnungen_wird_in_Teilen_gedruckt()
    {
        var run = InvoiceSeriesRun.Create(InvoiceSeriesRunId.New(), _world.DossierId, SeriesTestWorld.PeriodEnd, _world.VatCodeId, _world.UserId);
        var ids = new List<Guid>();
        for (var index = 0; index < InvoicePrintLimits.MaxBatch + 1; index++)
        {
            var id = _world.Actions.AddFinal(1_256_000 + index, $"Testkunde {index:000}");
            ids.Add(id);
            run.SetItem(Guid.NewGuid(), id, InvoiceSeriesItemState.Finalized, string.Empty);
        }

        _world.StoredRun = run;
        var handler = new GetSeriesPdfHandler(_world.Runs, _world.Actions, _world.User);

        var first = await handler.Handle(new GetSeriesPdf(run.Id.Value, SeriesPrintKind.Invoices, SeriesPrintSort.Number), CancellationToken.None);
        var second = await handler.Handle(new GetSeriesPdf(run.Id.Value, SeriesPrintKind.Invoices, SeriesPrintSort.Number, 2), CancellationToken.None);
        var third = await handler.Handle(new GetSeriesPdf(run.Id.Value, SeriesPrintKind.Invoices, SeriesPrintSort.Number, 3), CancellationToken.None);

        first.IsSuccess.Should().BeTrue();
        first.Value.Should().BeEquivalentTo(new { Part = 1, PartCount = 2, InvoiceCount = 201 });
        first.Value.Pdf.FileName.Should().Be("Serienrechnungen-Teil-1-von-2.pdf");
        _world.Actions.PdfCalls[0].Ids.Should().Equal(ids.Take(200));
        second.IsSuccess.Should().BeTrue();
        _world.Actions.PdfCalls[1].Ids.Should().Equal(ids[200]);
        Rule(third).Should().Be(SeriesErrors.PrintPartOutOfRangeRule);

        // Das Journal vermerkt nur die Rechnungen des ausgegebenen Teils.
        var recorded = await new RecordSeriesPrintedHandler(_world.Runs, _world.Actions, _world.User)
            .Handle(new RecordSeriesPrinted(run.Id.Value, SeriesPrintKind.Invoices, SeriesPrintSort.Number, 2), CancellationToken.None);
        recorded.Value.Should().Be(1);
        _world.Actions.PrintedCalls.Select(call => call.Id).Should().Equal(ids[200]);
    }

    // ---- serie/B8: gleichzeitige Läufe ------------------------------------------------------------------

    /// <summary>
    /// Der Lauf liest den Vorschlag einmal zu Beginn. Speichert ein gleichzeitiger Lauf (anderes
    /// Periodenende) oder eine Einzelrechnung inzwischen eine Periode, entsteht sie nicht ein zweites Mal.
    /// </summary>
    [Fact]
    public async Task Eine_inzwischen_anderswo_gespeicherte_Periode_entsteht_nicht_doppelt()
    {
        var customer = _world.AddCustomer(20001, "Testkunde Alpha");
        var first = _world.AddOrder(30001, customer);
        var second = _world.AddOrder(30002, customer);
        var item = _world.AddItem("M-100");
        _world.AddPeriod(first, item);
        var contested = _world.AddPeriod(second, item);

        var rival = InvoiceTestData.Draft(InvoiceTestData.Line(kind: PriceLineKind.Rent, origin: InvoiceLineOrigin.RentAccount) with
        {
            OrderId = second.OrderId,
            Periods =
            [
                new InvoiceLinePeriodData
                {
                    OrderId = second.OrderId,
                    ItemId = InvoiceTestData.ItemId,
                    RentAccountLineId = contested.RentAccountLineId,
                    Period = 3m,
                    Quantity = 2m,
                    DateFrom = contested.DateFrom,
                    DateTo = contested.DateTo,
                },
            ],
        });
        var rivalSaved = false;
        _world.ReadStore.ListByOrderAsync(second.OrderId, Arg.Any<CancellationToken>())
            .Returns(_ => rivalSaved ? (IReadOnlyList<InvoiceSummaryRow>)[Row(rival, customer.Id, isSeries: true, SeriesTestWorld.Today) with { Status = InvoiceStatus.Draft }] : []);
        ServeDocuments(rival);
        _world.Actions.AfterSave = _ => rivalSaved = true;

        var result = await SaveHandler().Handle(
            new SaveSeriesRun(null, null, _world.DossierId, SeriesTestWorld.PeriodEnd, _world.VatCodeId, null,
                [SeriesTestWorld.Selected(first.OrderId), SeriesTestWorld.Selected(second.OrderId)]),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Items[0].Succeeded.Should().BeTrue();
        result.Value.Items[1].Succeeded.Should().BeFalse();
        result.Value.Items[1].Message.Should().Be(SeriesErrors.PeriodsAlreadyBilledMessage);
        _world.Actions.SaveCalls.Should().ContainSingle("die umstrittene Periode wird nicht ein zweites Mal gespeichert");
    }

    // ---- ablauf/B8: Recht der Rechnung -----------------------------------------------------------------

    /// <summary>
    /// Entscheid zu ablauf/B8: Wer Serienrechnungen speichert oder abschliesst, braucht auch
    /// «Rechnung bearbeiten». Fehlt es, lehnt die Serie ab, bevor ein Lauf entsteht.
    /// </summary>
    [Fact]
    public async Task Ohne_Recht_der_Rechnung_entsteht_kein_Lauf_und_nichts_wird_abgeschlossen()
    {
        var customer = _world.AddCustomer(20001, "Testkunde Alpha");
        var order = _world.AddOrder(30001, customer);
        _world.AddPeriod(order, _world.AddItem("M-100"));
        var save = new SaveSeriesRun(null, null, _world.DossierId, SeriesTestWorld.PeriodEnd, _world.VatCodeId, null, [SeriesTestWorld.Selected(order.OrderId)]);
        _world.User.HasPermission(InvoicePermissions.Edit).Returns(false);

        var denied = await SaveHandler().Handle(save, CancellationToken.None);

        denied.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Metadata["permission"].Should().Be(InvoicePermissions.Edit);
        denied.Errors[0].Message.Should().Contain("Rechnung bearbeiten");
        _world.StoredRun.Should().BeNull("kein halber Lauf");
        await _world.Runs.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        _world.Actions.SaveCalls.Should().BeEmpty();

        // Ein Lauf mit gespeichertem Entwurf: Abschliessen ohne das Recht schliesst nichts ab.
        _world.User.HasPermission(InvoicePermissions.Edit).Returns(true);
        var saved = await SaveHandler().Handle(save, CancellationToken.None);
        _world.User.HasPermission(InvoicePermissions.Edit).Returns(false);

        var finalize = await FinalizeHandler().Handle(new FinalizeSeriesRun(saved.Value.RunId, null), CancellationToken.None);

        finalize.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _world.Actions.FinalizeCalls.Should().BeEmpty();
        _world.StoredRun!.Items.Should().OnlyContain(item => item.State == InvoiceSeriesItemState.Saved);
    }

    // ---- Hilfen ----------------------------------------------------------------------------------------

    private static InvoiceDocument SeriesInvoice(Guid orderId, PaymentSlipKind slip) =>
        InvoiceTestData.Draft(
            InvoiceTestData.Header() with { PaymentSlipKind = slip },
            InvoiceTestData.Line(kind: PriceLineKind.Rent, origin: InvoiceLineOrigin.RentAccount) with { OrderId = orderId });

    private InvoiceSummaryRow Row(InvoiceDocument document, Guid customerId, bool isSeries, DateOnly date) =>
        new(document.Id.Value, 1_250_000, InvoiceKind.Invoice, InvoiceStatus.Final, date, date, _world.DossierId, null, customerId, null, null, _world.VatCodeId,
            _world.BaseCurrencyId, 100m, 100m, 0m, isSeries, null, false, LedgerExportState.NotRequired, 1);

    private void ServeDocuments(params InvoiceDocument[] documents) =>
        _world.Documents.ListWithLinesAsync(Arg.Any<IReadOnlyCollection<InvoiceDocumentId>>(), Arg.Any<CancellationToken>())
            .Returns(call => (IReadOnlyList<InvoiceDocument>)[.. documents.Where(document => call.Arg<IReadOnlyCollection<InvoiceDocumentId>>().Contains(document.Id))]);
}

/// <summary>Reine Regeln zu den Berichtigungen (Schlüssel der Gebühr, Mindestmenge, Zahlteil, Teile des Sammeldrucks).</summary>
public sealed class SeriesReviewRulesTests
{
    [Fact]
    public void Gebuehren_tragen_einen_eigenen_Schluessel_und_sind_keine_Positionen_von_Hand()
    {
        var positionId = Guid.NewGuid();
        var key = SeriesRules.FeeLineKey(positionId);

        key.Should().Be(SeriesRules.FeeLineKey(positionId));
        SeriesRules.IsFeeLineKey(key).Should().BeTrue();
        SeriesRules.IsRentLineKey(key).Should().BeFalse();
        SeriesRules.IsProposedLineKey(key).Should().BeTrue();
        SeriesRules.IsProposedLineKey("m:1").Should().BeFalse();
    }

    [Theory]
    [InlineData(3, 10, 10)]
    [InlineData(12, 10, 12)]
    [InlineData(2.5, 0, 2.5)]
    public void Die_Menge_ist_mindestens_die_Mindestmenge(decimal quantity, decimal minQuantity, decimal expected) =>
        SeriesRules.RentQuantity(quantity, minQuantity).Should().Be(expected);

    [Fact]
    public void Der_Zahlteil_der_Vorrechnung_gilt_ESR_wird_QR()
    {
        SeriesRules.SlipFromPrevious(PaymentSlipKind.None).Should().Be(PaymentSlipKind.None);
        SeriesRules.SlipFromPrevious(PaymentSlipKind.LegacyEsr).Should().Be(PaymentSlipKind.Qr);
        SeriesRules.SlipFromPrevious(PaymentSlipKind.Qr).Should().Be(PaymentSlipKind.Qr);
        SeriesRules.SlipFromPrevious(null).Should().Be(PaymentSlipKind.Qr);
        SeriesRules.SlipFromInput(0).Should().Be(PaymentSlipKind.None);
        SeriesRules.SlipFromInput(2).Should().Be(PaymentSlipKind.Qr);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(200, 1)]
    [InlineData(201, 2)]
    [InlineData(400, 2)]
    [InlineData(401, 3)]
    public void Der_Sammeldruck_hat_Teile_zu_hoechstens_200_Rechnungen(int invoices, int parts) =>
        SeriesRules.PrintPartCount(invoices, InvoicePrintLimits.MaxBatch).Should().Be(parts);
}
