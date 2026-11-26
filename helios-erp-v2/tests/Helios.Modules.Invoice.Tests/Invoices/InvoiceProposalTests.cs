using FluentAssertions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Invoices;

/// <summary>Vorschlag von Kopf und Positionen (Entwurf 4.1 bis 4.4, 5.2): Der Vorschlag schreibt nichts.</summary>
public sealed class InvoiceProposalTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly InvoiceWorld _world = new();

    private GetInvoiceProposalHandler ProposalHandler() => new(
        _world.Dossiers,
        _world.Orders,
        _world.Items,
        _world.Organisation,
        _world.Proposer,
        _world.Composer,
        _world.Factory,
        _world.Settings,
        _world.User,
        _world.Clock);

    private GetInvoiceProposalWithoutOrderHandler WithoutOrderHandler() => new(
        _world.Customers,
        _world.Items,
        _world.Organisation,
        _world.Proposer,
        _world.Composer,
        _world.Factory,
        _world.Settings,
        _world.User,
        _world.Clock);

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

    private void AddTask(params PriceLineKind[] kinds) =>
        _world.Orders.Tasks.Add(new BillableTask(_world.TaskId, _world.OrderId, 30000001, 1, InvoiceWorld.Today.AddDays(-3), kinds, false));

    [Fact]
    public async Task F08_Der_Vorschlag_aus_dem_Dossier_schreibt_nichts()
    {
        AddTask(PriceLineKind.Service, PriceLineKind.Sales);

        var result = await ProposalHandler().Handle(new GetInvoiceProposal(_world.DossierId, null), None);

        result.IsSuccess.Should().BeTrue();
        var dto = result.Value;
        dto.IsProposal.Should().BeTrue();
        dto.Id.Should().BeNull();
        dto.Number.Should().BeNull();
        dto.Status.Should().Be(InvoiceStatus.Draft);
        dto.Lines.Should().BeEmpty();
        dto.Tasks.Should().ContainSingle().Which.DocumentLabel.Should().Be("A1, M1");
        dto.Tasks[0].IsSelected.Should().BeFalse();

        // Nichts gespeichert, kein Schreibaufruf an den Auftrag, keine Rückmeldung angelegt (das Original schrieb beim Vorschlagen).
        _world.Repository.Added.Should().BeEmpty();
        _world.Transaction.Commits.Should().Be(0);
        _world.Orders.WriteCalls.Should().Be(0);
        _world.Numbers.Committed.Should().Be(1256964);
    }

    [Fact]
    public async Task Kopf_des_Vorschlags_folgt_Dossier_Kunde_und_erstem_Auftrag()
    {
        AddTask(PriceLineKind.Sales);
        _world.Customers.Items[0] = _world.Customer() with { DiscountPercent = 5m, PaymentTermNumber = 8 };

        var dto = (await ProposalHandler().Handle(new GetInvoiceProposal(_world.DossierId, _world.OrderId), None)).Value;

        dto.Header.DossierId.Should().Be(_world.DossierId);
        dto.Header.DepartmentId.Should().Be(_world.DepartmentId);
        dto.Header.BranchId.Should().Be(_world.BranchId);
        dto.Header.CustomerId.Should().Be(_world.CustomerId);
        dto.Header.InvoiceAddressId.Should().Be(_world.AddressId, "ohne eigene Rechnungsadresse gilt die Kundenadresse (R-03)");
        dto.Header.PaymentTermNumber.Should().Be(3, "die Kondition des ersten Auftrags geht der des Kunden vor (R-04)");
        dto.Header.CurrencyId.Should().Be(_world.ChfId);
        dto.Header.BankId.Should().Be(_world.BankId);
        dto.Header.DiscountPercent.Should().Be(5m);
        dto.Header.Kind.Should().Be(InvoiceKind.Invoice);
        dto.Header.PaymentSlipKind.Should().Be(PaymentSlipKind.Qr);
        dto.Header.VatCodeId.Should().BeNull("die MwSt. wählt der Benutzer (Pflichtfeld, R-08)");
        dto.Header.ResponsibleUserId.Should().Be(_world.UserId);
        dto.Header.ValueDate.Should().BeNull();
        dto.Header.PeriodEndDate.Should().Be(InvoiceWorld.Today);
        dto.InvoiceDate.Should().Be(InvoiceWorld.Today);
        dto.Names.CustomerName.Should().Be("Muster AG");
        dto.Names.CustomerNumber.Should().Be(20000001);
        dto.Names.DossierNumber.Should().Be(2601234);
        dto.Names.DepartmentName.Should().Be("Umzug");
        dto.Names.BranchName.Should().Be("Privat");
        dto.Names.ResponsibleUserName.Should().Be("Sachbearbeiterin Muster");
        dto.Names.CurrencyIsoCode.Should().Be("CHF");
    }

    [Fact]
    public async Task F16_Bank_und_Waehrung_folgen_dem_Auftrag_nicht_dem_Kunden()
    {
        AddTask(PriceLineKind.Sales);
        _world.Orders.Headers.Clear();
        _world.Orders.Headers.Add(_world.OrderHeader(_world.EurId, 0.95m));

        var dto = (await ProposalHandler().Handle(new GetInvoiceProposal(_world.DossierId, null), None)).Value;

        dto.Header.CurrencyId.Should().Be(_world.EurId);
        dto.IsForeignCurrency.Should().BeTrue();
        _world.Finance.DefaultBankRequests.Should().Equal([_world.EurId], "die Bank wird zur Währung der Rechnung gesucht (R-06)");
    }

    [Fact]
    public async Task F14_Feste_Zahlungskondition_eines_Bereichs_ist_eine_Einstellung()
    {
        _world.Settings = InvoiceSettings.Default with { PaymentTermByDepartmentNumber = new Dictionary<int, int> { [150] = 8 } };
        AddTask(PriceLineKind.Sales);

        var dto = (await ProposalHandler().Handle(new GetInvoiceProposal(_world.DossierId, null), None)).Value;

        dto.Header.PaymentTermNumber.Should().Be(8);
    }

    [Fact]
    public async Task F24_Pauschalauftrag_erscheint_als_Hinweis_vorgeschlagen_werden_die_Positionen()
    {
        AddTask(PriceLineKind.Sales);
        _world.Orders.Headers.Clear();
        _world.Orders.Headers.Add(_world.OrderHeader(_world.ChfId, isFlatRate: true));

        var dto = (await ProposalHandler().Handle(new GetInvoiceProposal(_world.DossierId, null), None)).Value;

        dto.Hints.Should().ContainSingle().Which.Should().Be("Auftrag 30000001 ist pauschal: Betrag 1'500.00");
    }

    [Fact]
    public async Task Gesperrtes_Dossier_und_gesperrter_Kunde_erhalten_keine_neue_Rechnung()
    {
        _world.Dossiers.Items[0] = _world.Dossiers.Items[0] with { IsLocked = true, ClosingDate = new DateOnly(2026, 10, 31) };
        var locked = await ProposalHandler().Handle(new GetInvoiceProposal(_world.DossierId, null), None);

        _world.Dossiers.Items[0] = _world.Dossiers.Items[0] with { IsLocked = false, ClosingDate = null };
        _world.Customers.Items[0] = _world.Customer(isBlocked: true);
        var blocked = await ProposalHandler().Handle(new GetInvoiceProposal(_world.DossierId, null), None);

        locked.IsFailed.Should().BeTrue();
        locked.Errors[0].Message.Should().StartWith("Kein gültiges oder aktives Gutschrifts-Dossier!");
        blocked.IsFailed.Should().BeTrue();
        blocked.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoiceRuleNames.CustomerBlocked);
    }

    [Fact]
    public async Task Inaktiver_Kunde_bleibt_im_Vorschlag_leer()
    {
        _world.Customers.Items[0] = _world.Customer(isActive: false);

        var dto = (await ProposalHandler().Handle(new GetInvoiceProposal(_world.DossierId, null), None)).Value;

        dto.Header.CustomerId.Should().BeNull();
    }

    [Fact]
    public async Task Ohne_Auftrag_erfasst_nur_der_eigene_Bereich_ausser_Administratoren()
    {
        var query = new GetInvoiceProposalWithoutOrder(_world.OtherDepartmentId, Guid.NewGuid(), _world.CustomerId, InvoiceKind.CreditNote, InvoiceWorld.Today);

        var denied = await WithoutOrderHandler().Handle(query, None);
        _world.User.Granted.Add(InvoicePermissions.Administrator);
        var allowed = await WithoutOrderHandler().Handle(query, None);

        denied.IsFailed.Should().BeTrue();
        denied.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoiceRuleNames.OtherDepartment);
        allowed.IsSuccess.Should().BeTrue();
        allowed.Value.Header.DossierId.Should().BeNull("das Gutschrifts-Dossier trägt der Benutzer ein (W-6)");
        allowed.Value.Header.Kind.Should().Be(InvoiceKind.CreditNote);
        allowed.Value.Header.PaymentSlipKind.Should().Be(PaymentSlipKind.None, "eine Gutschrift erhält keinen Zahlteil");
        allowed.Value.Header.ValueDate.Should().Be(InvoiceWorld.Today);
        allowed.Value.Tasks.Should().BeEmpty();
        _world.Repository.Added.Should().BeEmpty();
    }

    [Fact]
    public async Task F14_Standardpositionen_sind_eine_Einstellung_je_Bereich_und_nicht_angekreuzt()
    {
        _world.Settings = InvoiceSettings.Default with { DefaultItemNumbersByDepartmentNumber = new Dictionary<int, string[]> { [150] = ["2000"] } };
        _world.Items.ListPrices[_world.SalesItemId] = 4.5m;

        var withSetting = (await ProposalHandler().Handle(new GetInvoiceProposal(_world.DossierId, null), None)).Value;
        _world.Settings = InvoiceSettings.Default;
        var withoutSetting = (await ProposalHandler().Handle(new GetInvoiceProposal(_world.DossierId, null), None)).Value;

        withSetting.Lines.Should().BeEmpty("Standardpositionen sind nicht angekreuzt (R-09)");
        withSetting.SuggestedLines.Should().ContainSingle();
        withSetting.SuggestedLines[0].ItemNumber.Should().Be("2000");
        withSetting.SuggestedLines[0].Quantity.Should().Be(1m);
        withSetting.SuggestedLines[0].UnitPrice.Should().Be(4.5m);
        withoutSetting.SuggestedLines.Should().BeEmpty("die Vorgabe ist leer");
    }

    [Fact]
    public async Task Etappe_ankreuzen_liefert_Dienstleistungen_aus_der_Rueckmeldung_und_schreibt_nichts()
    {
        var ordered = _world.Position(_world.ServiceItemId, PriceLineKind.Service, quantity: 2m, factor: 4m, price: 95m, itemNumber: "1000");
        var carton = _world.Position(_world.SalesItemId, PriceLineKind.Sales, quantity: 20m, price: 0m, itemNumber: "2000");
        _world.Orders.Positions.AddRange([ordered, carton]);
        _world.Feedback.Lines.Add(new FeedbackLine(_world.TaskId, _world.ServiceItemId, 5.5m, 3m, FeedbackLineKind.Service));
        _world.Items.ListPrices[_world.SalesItemId] = 4.5m;
        _world.Settings = InvoiceSettings.Default with { SalesBillableFromStatus = 15, SalesUseDeliveredQuantity = false };

        var result = await LinesHandler().Handle(
            new GetBillableLines(new BillableLinesRequest
            {
                DossierId = _world.DossierId,
                Tasks = [new BillableTaskSelection(_world.TaskId, null)],
                DepartmentId = _world.DepartmentId,
                CustomerId = _world.CustomerId,
                CurrencyId = _world.ChfId,
                VatCodeId = _world.VatId,
            }),
            None);

        result.IsSuccess.Should().BeTrue();
        var service = result.Value.Lines.Single(line => line.Origin == InvoiceLineOrigin.Feedback);
        service.Quantity.Should().Be(3m);
        service.Factor.Should().Be(5.5m);
        service.NetAmount.Should().Be(1567.50m);
        service.ItemName.Should().Be("Zügelmann");
        service.LedgerAccountNumber.Should().Be("3400");
        service.VatRatePercent.Should().Be(8.1m);
        service.ServiceDate.Should().Be(ordered.TaskDateFrom);

        // R-23: Der Preis 0 der Auftragsposition wird durch den Preis der Preisliste ersetzt.
        var sales = result.Value.Lines.Single(line => line.Origin == InvoiceLineOrigin.OrderPosition);
        sales.UnitPrice.Should().Be(4.5m);
        sales.Quantity.Should().Be(20m);
        _world.Items.PriceRequests.Should().ContainSingle().Which.DepartmentId.Should().Be(_world.DepartmentId);

        result.Value.OrderDiscounts.Should().NotBeNull();
        result.Value.OrderDiscounts!.OrderNumber.Should().Be(30000001);
        _world.Feedback.Calls.Should().Be(1, "alle Etappen in einem Aufruf");
        _world.Orders.WriteCalls.Should().Be(0);
        _world.Repository.Added.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_angekreuzte_Etappe_bleibt_der_Vorschlag_leer_und_ohne_Recht_wird_abgelehnt()
    {
        var empty = await LinesHandler().Handle(new GetBillableLines(new BillableLinesRequest { DossierId = _world.DossierId }), None);
        _world.User.Granted.Remove(InvoicePermissions.Edit);
        var denied = await LinesHandler().Handle(new GetBillableLines(new BillableLinesRequest { DossierId = _world.DossierId }), None);

        empty.Value.Lines.Should().BeEmpty();
        denied.IsFailed.Should().BeTrue();
        denied.Errors[0].Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Liste_Auftrag_zeigt_die_fakturierbaren_Etappen_mit_Dokumentennummer()
    {
        AddTask(PriceLineKind.Service);
        _world.Orders.Tasks.Add(new BillableTask(Guid.NewGuid(), _world.OrderId, 30000001, 2, InvoiceWorld.Today, [PriceLineKind.Fee], true));

        var result = await new ListBillableTasksForInvoiceHandler(_world.Orders, _world.User)
            .Handle(new ListBillableTasksForInvoice(_world.DossierId, null, null), None);

        result.Value.Select(task => task.DocumentLabel).Should().Equal("A1", "2");
        result.Value.Select(task => task.IsSelected).Should().Equal(false, true);
    }
}
