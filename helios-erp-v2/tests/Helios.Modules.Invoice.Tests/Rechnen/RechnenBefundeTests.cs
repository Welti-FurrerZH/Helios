using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Modules.Invoice.Tests.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Rechnen;

/// <summary>
/// Befunde betraege/B3, B4, B8 und aus der Prüfung der Oberfläche (R-77, Fähigkeiten, Etappen eines
/// anderen Dossiers): je ein Test, der ohne die Berichtigung scheitert.
/// </summary>
public sealed class RechnenBefundeTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly InvoiceWorld _world = new();

    private static string Rule(IResultBase result) => (string)result.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey];

    private InvoiceLineProposalContext Context() =>
        new(
            new Dictionary<Guid, DateOnly?>(),
            new[] { _world.OrderHeader(_world.ChfId) }.ToDictionary(order => order.OrderId),
            _world.ChfId,
            _world.VatId,
            new InvoiceBillingOptions(15, 15, false),
            null);

    private GetBillableLinesHandler LinesHandler() => new(
        _world.Orders,
        _world.Feedback,
        _world.Rent,
        _world.Customers,
        _world.Items,
        _world.Composer,
        _world.Settings,
        _world.User,
        _world.Clock);

    private BillableLinesRequest LinesRequest(params Guid[] taskIds) => new()
    {
        DossierId = _world.DossierId,
        Tasks = [.. taskIds.Select(id => new BillableTaskSelection(id, null))],
        DepartmentId = _world.DepartmentId,
        CustomerId = _world.CustomerId,
        CurrencyId = _world.ChfId,
        VatCodeId = _world.VatId,
    };

    // ---- B3: zweite Rückmeldezeile mit demselben Artikel ----

    [Fact]
    public void B3_Jede_Rueckmeldezeile_desselben_Artikels_erhaelt_Preis_und_Rabatt_der_Auftragsposition()
    {
        // «Packer» zu 60.00/h mit 10 % Positionsrabatt; rückgemeldet 3 eigene und 2 Agenturmitarbeiter.
        var packer = _world.Position(_world.ServiceItemId, PriceLineKind.Service, quantity: 3m, factor: 8m, price: 60m) with { DiscountPercent = 10m };
        var own = new FeedbackLine(_world.TaskId, _world.ServiceItemId, 8m, 3m, FeedbackLineKind.Service);
        var agency = new FeedbackLine(_world.TaskId, _world.ServiceItemId, 8m, 2m, FeedbackLineKind.Service);

        var lines = InvoiceLineProposal.Build([packer], [own, agency], [], Context());

        lines.Should().HaveCount(2);
        lines.Should().OnlyContain(line =>
            line.Origin == InvoiceLineOrigin.Feedback && line.UnitPrice == 60m && line.DiscountPercent == 10m && line.Kind == PriceLineKind.Service);
        lines.Should().ContainSingle(line => line.OrderPositionId == packer.PositionId, "besetzt wird die Auftragsposition nur einmal");
        lines.Should().ContainSingle(line => line.OrderPositionId == null);
    }

    [Fact]
    public async Task B3_Die_zweite_Zeile_erhaelt_nicht_den_Preis_der_Preisliste()
    {
        var packer = _world.Position(_world.ServiceItemId, PriceLineKind.Service, quantity: 3m, factor: 8m, price: 60m) with { DiscountPercent = 10m };
        _world.Orders.Positions.Add(packer);
        _world.Feedback.Lines.Add(new FeedbackLine(_world.TaskId, _world.ServiceItemId, 8m, 3m, FeedbackLineKind.Service));
        _world.Feedback.Lines.Add(new FeedbackLine(_world.TaskId, _world.ServiceItemId, 8m, 2m, FeedbackLineKind.Service));
        _world.Items.ListPrices[_world.ServiceItemId] = 75m;

        var result = await LinesHandler().Handle(new GetBillableLines(LinesRequest(_world.TaskId)), None);

        result.IsSuccess.Should().BeTrue(string.Join("; ", result.Errors.Select(error => error.Message)));
        result.Value.Lines.Should().HaveCount(2).And.OnlyContain(line => line.UnitPrice == 60m && line.DiscountPercent == 10m);
        _world.Items.PriceRequests.Should().BeEmpty("der Preis der Auftragsposition ist bekannt (R-23)");
    }

    // ---- B4: Akonto-Abzug in Fremdwährung ----

    private async Task<ComposedInvoice> EuroInvoiceWithAdvanceAsync(Guid advanceCurrencyId, decimal advanceGross, decimal advanceGrossForeign, params decimal[] deducted)
    {
        _world.Finance.Rates[_world.EurId] = new InvoiceRate(_world.EurId, "EUR", false, 0.93m, true);
        var advances = new List<InvoiceAdvanceInput>();
        foreach (var amount in deducted)
        {
            var advanceId = Guid.NewGuid();
            _world.ReadStore.Advances.Add(new AdvanceInvoiceRow(advanceId, 1256001, InvoiceWorld.Today.AddDays(-60), advanceCurrencyId, advanceGross, advanceGrossForeign, 0m, 0m));
            advances.Add(new InvoiceAdvanceInput(advanceId, amount));
        }

        // CHF 27'900.00 zu Kurs 0.93 = EUR 30'000.00.
        var composed = await _world.Composer.ComposeAsync(
            _world.Header() with { CurrencyId = _world.EurId },
            [_world.ManualLine(_world.SalesItemId, 1m, 27900m)],
            advances,
            InvoiceBaseline.None,
            new InvoiceComposeOptions(),
            None);
        composed.IsSuccess.Should().BeTrue(string.Join("; ", composed.Errors.Select(error => error.Message)));
        return composed.Value;
    }

    [Fact]
    public async Task B4_Akonto_in_derselben_Fremdwaehrung_mindert_um_den_angezahlten_Betrag_in_dieser_Waehrung()
    {
        // Akontorechnung EUR 10'000.00 zu Kurs 0.95 (CHF 9'500.00); Schlussrechnung zu Kurs 0.93.
        var composed = await EuroInvoiceWithAdvanceAsync(_world.EurId, 9500m, 10000m, 9500m);

        composed.Deductions.Should().ContainSingle().Which.AmountForeign.Should().Be(10000m, "angezahlt sind EUR 10'000, nicht R2(9'500 / 0.93) = 10'215.05");
        composed.Header.AdvanceAmount.Should().Be(9500m);
        composed.Header.AdvanceAmountForeign.Should().Be(10000m);
        composed.Amounts.PayableAmountForeign.Should().Be(composed.Amounts.GrossAmountForeign - 10000m);
    }

    [Fact]
    public async Task B4_Teilbetrag_rechnet_anteilig_vom_Rest_in_Fremdwaehrung()
    {
        var composed = await EuroInvoiceWithAdvanceAsync(_world.EurId, 9500m, 10000m, 4750m);

        composed.Deductions.Single().AmountForeign.Should().Be(5000m);
        composed.Header.AdvanceAmountForeign.Should().Be(5000m);
    }

    [Fact]
    public async Task B4_Akonto_in_Hauswaehrung_wird_mit_dem_Kurs_umgerechnet_der_Kopf_ist_die_Summe_der_Abzuege()
    {
        var composed = await EuroInvoiceWithAdvanceAsync(_world.ChfId, 1000m, 1000m, 100m, 100m);

        composed.Deductions.Should().HaveCount(2).And.OnlyContain(entry => entry.AmountForeign == 107.53m, "R2(100.00 / 0.93) = 107.53");
        composed.Header.AdvanceAmountForeign.Should().Be(215.06m, "Summe der Abzüge, nicht R2(200.00 / 0.93) = 215.05");
    }

    // ---- B8: Rabattprozente auf zwei Stellen ----

    [Fact]
    public async Task B8_Rabatt_wird_vor_dem_Rechnen_auf_zwei_Stellen_gerundet()
    {
        var composed = await _world.Composer.ComposeAsync(
            _world.Header() with { DiscountPercent = 7.125m },
            [_world.ManualLine(_world.SalesItemId, 1m, 10000m)],
            [],
            InvoiceBaseline.None,
            new InvoiceComposeOptions(),
            None);

        composed.Value.Header.DiscountPercent.Should().Be(7.13m);
        composed.Value.Amounts.DiscountAmount.Should().Be(713.00m, "gerechnet wird mit dem gespeicherten Satz 7.13 %");

        var line = await _world.Composer.ComposeAsync(
            _world.Header(),
            [_world.ManualLine(_world.SalesItemId, 1m, 10000m, discount: 7.125m)],
            [],
            InvoiceBaseline.None,
            new InvoiceComposeOptions(),
            None);

        line.Value.Lines.Single().DiscountPercent.Should().Be(7.13m);
        line.Value.Amounts.DiscountAmount.Should().Be(713.00m);
    }

    [Fact]
    public async Task B8_Abschliessen_aendert_den_gespeicherten_Betrag_nicht()
    {
        var saved = await _world.SaveAsync(
            _world.Header() with { DiscountPercent = 7.125m },
            _world.ManualLine(_world.SalesItemId, 1m, 10000m),
            _world.ManualLine(_world.ServiceItemId, 2m, 95m, factor: 3.5m, discount: 2.345m));
        var draft = _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)];
        var (gross, discount, vat) = (draft.GrossAmount, draft.DiscountAmount, draft.VatAmount);

        var finalized = await _world.Finalizer.FinalizeAsync(saved.Id, null, None);

        finalized.IsSuccess.Should().BeTrue(string.Join("; ", finalized.Errors.Select(error => error.Message)));
        var final = _world.Repository.Stored[InvoiceDocumentId.From(saved.Id)];
        final.DiscountAmount.Should().Be(discount);
        final.VatAmount.Should().Be(vat);
        final.GrossAmount.Should().Be(gross, "die definitive Rechnung entspricht dem geprüften Entwurf");
    }

    // ---- Prüfung der Oberfläche ----

    [Fact]
    public async Task R77_Vorschlag_ohne_Auftrag_uebernimmt_das_Valutadatum_nur_mit_Kennzeichen()
    {
        var handler = new GetInvoiceProposalWithoutOrderHandler(
            _world.Customers,
            _world.Items,
            _world.Organisation,
            _world.Proposer,
            _world.Composer,
            _world.Factory,
            _world.Settings,
            _world.User,
            _world.Clock);
        var query = new GetInvoiceProposalWithoutOrder(_world.DepartmentId, _world.BranchId, _world.CustomerId, InvoiceKind.Invoice, InvoiceWorld.Today.AddDays(-10));

        var locked = await handler.Handle(query, None);
        _world.Organisation.CurrentUser = _world.Organisation.CurrentUser with { CanEditInvoiceValueDate = true };
        var free = await handler.Handle(query, None);

        locked.IsSuccess.Should().BeTrue(string.Join("; ", locked.Errors.Select(error => error.Message)));
        locked.Value.Header.ValueDate.Should().Be(InvoiceWorld.Today, "ohne Kennzeichen gilt das gesperrte Feld mit dem Tagesdatum");
        locked.Value.CanEditValueDate.Should().BeFalse();
        free.Value.Header.ValueDate.Should().Be(InvoiceWorld.Today.AddDays(-10));
    }

    [Fact]
    public async Task R77_Faehigkeiten_nennen_ob_das_Valutadatum_waehlbar_ist()
    {
        var handler = new GetInvoiceCapabilitiesHandler(
            _world.Orders,
            _world.Dossiers,
            new UnavailableInvoiceFeedbackSource(),
            _world.Rent,
            new UnavailableInvoiceTemplateSource(),
            new UnavailableInvoiceDocumentArchive(),
            _world.Addresses,
            _world.Settings,
            _world.User,
            _world.Organisation);

        var none = await handler.Handle(new GetInvoiceCapabilities(), None);
        _world.Organisation.CurrentUser = _world.Organisation.CurrentUser with { CanEditInvoiceValueDate = true };
        var user = await handler.Handle(new GetInvoiceCapabilities(), None);
        _world.Organisation.CurrentUser = _world.Organisation.CurrentUser with { CanEditInvoiceValueDate = false };
        _world.Organisation.Company = _world.Organisation.Company! with { IsInvoiceValueDateEditable = true };
        var company = await handler.Handle(new GetInvoiceCapabilities(), None);

        none.Value.CanEditValueDate.Should().BeFalse();
        user.Value.CanEditValueDate.Should().BeTrue("der Benutzer trägt das Kennzeichen");
        company.Value.CanEditValueDate.Should().BeTrue("die Firma trägt das Kennzeichen");
    }

    [Fact]
    public async Task Etappe_eines_anderen_Dossiers_wird_nicht_vorgeschlagen()
    {
        var otherOrderId = Guid.NewGuid();
        var otherTaskId = Guid.NewGuid();
        _world.Orders.Headers.Add(_world.OrderHeader(orderId: otherOrderId, number: 30000099) with { DossierId = Guid.NewGuid() });
        _world.Orders.Positions.Add(_world.Position(_world.SalesItemId, PriceLineKind.Sales, taskId: otherTaskId, orderId: otherOrderId, orderNumber: 30000099));
        _world.Orders.Positions.Add(_world.Position(_world.SalesItemId, PriceLineKind.Sales));

        var foreign = await LinesHandler().Handle(new GetBillableLines(LinesRequest(_world.TaskId, otherTaskId)), None);
        var own = await LinesHandler().Handle(new GetBillableLines(LinesRequest(_world.TaskId)), None);

        foreign.IsFailed.Should().BeTrue();
        Rule(foreign).Should().Be(InvoiceProposalSupport.TasksOtherDossierRule);
        own.IsSuccess.Should().BeTrue();
        own.Value.Lines.Should().ContainSingle();
    }
}
