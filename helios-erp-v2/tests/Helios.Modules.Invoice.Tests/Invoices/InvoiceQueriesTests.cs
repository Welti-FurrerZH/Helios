using FluentAssertions;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Invoice.Tests.Invoices;

/// <summary>Suchen, Öffnen und die Angebote an andere Module (Entwurf 5.1, 8.4).</summary>
public sealed class InvoiceQueriesTests
{
    private static readonly CancellationToken None = CancellationToken.None;
    private readonly InvoiceWorld _world = new();

    private SearchInvoicesHandler SearchHandler() => new(
        _world.ReadStore,
        _world.Orders,
        _world.Customers,
        _world.Dossiers,
        _world.Organisation,
        _world.Finance,
        _world.User,
        _world.Clock);

    private InvoiceSummaryHandlers SummaryHandlers() => new(_world.ReadStore, _world.User);

    private InvoiceListRow Row(Guid? currencyId = null) =>
        new(Guid.NewGuid(), 1256001, InvoiceKind.Invoice, InvoiceStatus.Final, InvoiceWorld.Today, _world.DossierId, _world.DepartmentId, _world.BranchId, _world.CustomerId, _world.UserId, currencyId ?? _world.ChfId, 108.10m, 115.68m, false, false, LedgerExportState.Pending);

    [Fact]
    public async Task Suche_ohne_Eingrenzung_gilt_fuer_die_letzten_zwoelf_Monate_und_den_Bereich_des_Benutzers()
    {
        _world.ReadStore.ListRows.Add(Row());

        var result = await SearchHandler().Handle(new SearchInvoices(new InvoiceSearchCriteria { DepartmentId = _world.OtherDepartmentId }, 1, 50), None);

        result.IsSuccess.Should().BeTrue();
        var filter = _world.ReadStore.LastFilter!;
        filter.InvoiceDateFrom.Should().Be(InvoiceWorld.Today.AddYears(-1), "die Suche ist immer auf Beleg, Dossier, Kunde oder Zeitraum begrenzt");
        filter.DepartmentId.Should().Be(_world.DepartmentId, "wer nicht Administrator ist, sucht im Bereich seines Benutzers (3.8)");

        var item = result.Value.Items.Single();
        item.CustomerName.Should().Be("Muster AG");
        item.CustomerNumber.Should().Be(20000001);
        item.DossierNumber.Should().Be(2601234);
        item.ResponsibleUserName.Should().Be("Sachbearbeiterin Muster");
        item.CurrencyIsoCode.Should().Be("CHF");
        item.Amount.Should().Be(108.10m);
    }

    [Fact]
    public async Task Administrator_waehlt_den_Bereich_frei_und_eine_Eingrenzung_hebt_die_Vorgabe_des_Zeitraums_auf()
    {
        _world.User.Granted.Add(InvoicePermissions.Administrator);
        _world.ReadStore.ListRows.Add(Row(_world.EurId));

        var result = await SearchHandler().Handle(
            new SearchInvoices(new InvoiceSearchCriteria { DepartmentId = _world.OtherDepartmentId, NumberFrom = 1256000, CustomerIds = [_world.CustomerId], Text = " 1256 " }, 0, 0),
            None);

        var filter = _world.ReadStore.LastFilter!;
        filter.DepartmentId.Should().Be(_world.OtherDepartmentId);
        filter.InvoiceDateFrom.Should().BeNull();
        filter.NumberFrom.Should().Be(1256000);
        filter.CustomerIds.Should().Equal(_world.CustomerId);
        filter.Text.Should().Be("1256");
        result.Value.Page.Should().Be(1);
        result.Value.Items.Single().Amount.Should().Be(115.68m, "Betrag in der Währung der Rechnung");
        result.Value.Items.Single().CurrencyIsoCode.Should().Be("EUR");
    }

    [Fact]
    public async Task Kriterien_des_Auftrags_grenzen_ueber_die_Dossiers_ein()
    {
        _world.ReadStore.ListRows.Add(Row());
        _world.Orders.DossierIdsForCriteria.Add(_world.DossierId);

        await SearchHandler().Handle(new SearchInvoices(new InvoiceSearchCriteria { CustomerReference = "4711", EtaCity = "Musterhausen" }, 1, 25), None);

        _world.Orders.CriteriaCalls.Should().ContainSingle().Which.Should().Be(new InvoiceOrderCriteria("4711", null, null, null, "Musterhausen", null, null));
        _world.ReadStore.LastFilter!.DossierIds.Should().Equal(_world.DossierId);
        _world.ReadStore.LastFilter.InvoiceDateFrom.Should().BeNull("die Dossiers begrenzen die Suche");

        // Liefert der Auftrag kein Dossier, wird die Rechnung gar nicht gefragt.
        _world.Orders.DossierIdsForCriteria.Clear();
        var none = await SearchHandler().Handle(new SearchInvoices(new InvoiceSearchCriteria { LoadingCity = "Nirgendwo" }, 1, 25), None);
        none.Value.Items.Should().BeEmpty();
        _world.ReadStore.SearchCalls.Should().Be(1);
    }

    [Fact]
    public async Task Suche_verlangt_das_Leserecht_und_einen_gueltigen_Status()
    {
        var invalid = await SearchHandler().Handle(new SearchInvoices(new InvoiceSearchCriteria { Status = 30 }, 1, 25), None);
        _world.User.Granted.Clear();
        var denied = await SearchHandler().Handle(new SearchInvoices(new InvoiceSearchCriteria(), 1, 25), None);

        invalid.Errors[0].Should().BeOfType<ValidationError>();
        denied.Errors[0].Should().BeOfType<ForbiddenError>();
        _world.ReadStore.SearchCalls.Should().Be(0);
    }

    [Fact]
    public async Task Oeffnen_liefert_Kopf_Positionen_Summen_Liste_Auftrag_und_Sperrgruende()
    {
        var position = Guid.NewGuid();
        var saved = await _world.SaveAsync(null, _world.OrderLine(position, _world.SalesItemId, 2m, 10m), _world.ManualLine(_world.ServiceItemId, 1m, 95m, factor: 2m));
        var otherTask = Guid.NewGuid();
        _world.Orders.Tasks.Add(new BillableTask(_world.TaskId, _world.OrderId, 30000001, 1, InvoiceWorld.Today.AddDays(-3), [PriceLineKind.Sales], true));
        _world.Orders.Tasks.Add(new BillableTask(otherTask, _world.OrderId, 30000001, 2, InvoiceWorld.Today, [PriceLineKind.Service], false));
        var handler = new GetInvoiceHandler(_world.Repository, _world.Factory, _world.User);

        var draft = (await handler.Handle(new GetInvoice(saved.Id), None)).Value;

        draft.Id.Should().Be(saved.Id);
        draft.IsProposal.Should().BeFalse();
        draft.IsEditable.Should().BeTrue();
        draft.Locks.Should().BeEmpty();
        draft.Lines.Should().HaveCount(2);
        draft.Lines.Select(line => line.Sequence).Should().Equal(1, 2);
        draft.Lines.Should().OnlyContain(line => line.LedgerAccountName == "Dienstleistungsertrag");
        draft.Totals.NetAmount.Should().Be(210m);
        draft.VatGroups.Should().ContainSingle().Which.VatName.Should().Be("MwSt. normal");
        draft.Tasks.Select(task => (task.TaskNumber, task.IsSelected)).Should().Equal((1, true), (2, false));
        draft.Tasks[0].DateFrom.Should().Be(InvoiceWorld.Today, "das auf der Rechnung geführte Datum der Etappe (R-14)");
        draft.Names.CustomerName.Should().Be("Muster AG");

        // Nach dem Abschliessen: gesperrt durch den Status, nur noch die eigenen Etappen.
        await _world.Finalizer.FinalizeAsync(saved.Id, 0, None);
        var final = (await handler.Handle(new GetInvoice(saved.Id), None)).Value;

        final.Status.Should().Be(InvoiceStatus.Final);
        final.Number.Should().Be(1256965);
        final.IsEditable.Should().BeFalse();
        final.Locks.Should().ContainSingle().Which.Code.Should().Be("status");
        final.Tasks.Should().ContainSingle().Which.DocumentLabel.Should().Be("M1");
        final.PaymentReference.Should().NotBeEmpty();

        (await handler.Handle(new GetInvoice(Guid.NewGuid()), None)).Errors[0].Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Entwurf_in_gesperrtem_Dossier_oder_fuer_gesperrten_Kunden_nennt_die_Sperrgruende()
    {
        var saved = await _world.SaveAsync(null, _world.ManualLine(_world.SalesItemId, 1m, 10m));
        _world.Dossiers.Items[0] = _world.Dossiers.Items[0] with { IsLocked = true };
        _world.Customers.Items[0] = _world.Customer(isBlocked: true);

        var dto = (await new GetInvoiceHandler(_world.Repository, _world.Factory, _world.User).Handle(new GetInvoice(saved.Id), None)).Value;

        dto.Locks.Select(entry => entry.Code).Should().Equal("dossier_locked", "customer_blocked");
        dto.IsEditable.Should().BeFalse();
    }

    [Fact]
    public async Task Angebote_an_Dossier_und_Auftrag_verlangen_nur_die_Anmeldung()
    {
        _world.User.Granted.Clear();
        var first = Guid.NewGuid();
        _world.ReadStore.Summaries.Add(FakeReadStore.Summary(first, _world.DossierId, InvoiceStatus.Final, 1256001, new DateOnly(2026, 10, 15)));
        _world.ReadStore.Summaries.Add(FakeReadStore.Summary(Guid.NewGuid(), _world.DossierId, InvoiceStatus.Draft));
        _world.ReadStore.Summaries.Add(FakeReadStore.Summary(Guid.NewGuid(), Guid.NewGuid(), InvoiceStatus.Final, 1256002));

        (await SummaryHandlers().Handle(new ListInvoicesOfDossier(_world.DossierId), None)).Value.Should().HaveCount(2);
        (await SummaryHandlers().Handle(new ListInvoicesOfOrder(_world.OrderId), None)).Value.Should().HaveCount(3);
        (await SummaryHandlers().Handle(new GetInvoiceSummaries([first]), None)).Value.Should().ContainSingle().Which.Number.Should().Be(1256001);

        var facts = (await SummaryHandlers().Handle(new GetDossierInvoiceFacts(_world.DossierId), None)).Value;
        facts.Should().Be(new DossierInvoiceFactsDto(2, 1, InvoiceWorld.Today));

        (await SummaryHandlers().Handle(new FindDossierIdsByInvoiceNumber(1256001, 1256001, 100), None)).Value.Should().Equal(_world.DossierId);
        (await SummaryHandlers().Handle(new FindDossierIdsByInvoiceNumber(null, null, 100), None)).Value.Should().BeEmpty();
        (await SummaryHandlers().Handle(new FindDossierIdsByInvoiceNumber(1, null, 0), None)).IsFailed.Should().BeTrue();

        var tooMany = await SummaryHandlers().Handle(new GetInvoiceSummaries([.. Enumerable.Range(0, 201).Select(_ => Guid.NewGuid())]), None);
        tooMany.Errors[0].Should().BeOfType<ValidationError>("höchstens 200 Ids je Aufruf");

        _world.User.IsAuthenticated = false;
        (await SummaryHandlers().Handle(new ListInvoicesOfDossier(_world.DossierId), None)).Errors[0].Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Loeschsperren_der_Stammdaten_fragen_die_Rechnung()
    {
        var handlers = new InvoiceUsageHandlers(_world.ReadStore, _world.User);
        _world.ReadStore.References.Add((InvoiceReferenceKind.Bank, _world.BankId));

        (await handlers.Handle(new IsBankUsed(_world.BankId), None)).Value.Should().BeTrue();
        (await handlers.Handle(new IsCurrencyUsed(_world.ChfId), None)).Value.Should().BeFalse();
        (await handlers.Handle(new IsVatCodeUsed(_world.VatId), None)).Value.Should().BeFalse();
        (await handlers.Handle(new IsCustomerUsed(Guid.Empty), None)).Value.Should().BeFalse();
    }

    [Fact]
    public async Task Dialog_Akonto_zeigt_Gesamtbetrag_bereits_angerechnet_und_Rest()
    {
        _world.ReadStore.Advances.Add(new AdvanceInvoiceRow(Guid.NewGuid(), 1256001, InvoiceWorld.Today, _world.ChfId, 1000m, 1000m, 400m, 400m));

        var result = await new ListAdvanceInvoicesHandler(_world.ReadStore, _world.User)
            .Handle(new ListAdvanceInvoices(_world.DossierId, _world.CustomerId, null), None);

        result.Value.Should().ContainSingle().Which.Should().Match<AdvanceInvoiceDto>(row =>
            row.GrossAmount == 1000m && row.DeductedAmount == 400m && row.RemainingAmount == 600m);
    }

    [Fact]
    public async Task Faehigkeiten_folgen_den_angeschlossenen_Ports()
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
            _world.User);

        var result = await handler.Handle(new GetInvoiceCapabilities(), None);

        result.Value.Should().Be(new InvoiceCapabilitiesDto(true, true, false, false, false, false, true, true));
    }
}
