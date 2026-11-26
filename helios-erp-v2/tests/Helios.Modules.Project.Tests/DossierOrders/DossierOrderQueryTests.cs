using FluentAssertions;
using Helios.Modules.Project.Application.Common.Ports;
using Helios.Modules.Project.Application.DossierOrders;
using Helios.Modules.Project.Application.DossierSteps;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Tests.Dossiers;
using Helios.Shared.Application.Errors;
using static Helios.Modules.Project.Tests.DossierOrders.DossierOrderCommandTests;

namespace Helios.Modules.Project.Tests.DossierOrders;

/// <summary>Die Auftragsliste des Dossiers, die Verknüpfung für die Schritte und der Port im Ersatz.</summary>
public sealed class DossierOrderQueryTests
{
    private readonly DossierOrderTestWorld _world = new();

    [Fact]
    public async Task Liste_bildet_den_Baum_mit_Kundennamen_und_Checklisten()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        var other = _world.OtherChecklist();
        var (main, mainLink) = await _world.AddLinkedOrderAsync(dossier, checklist, 120);
        var sub = _world.Gateway.Add(dossier, 121, parent: main.Id, customer: DossierSample.OtherCustomer);
        var (first, firstLink) = await _world.AddLinkedOrderAsync(dossier, other, 100);

        var result = await _world.List().Handle(new ListDossierOrders(dossier.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        var rows = result.Value;
        rows.Select(row => row.OrderId).Should().Equal(first.Id, main.Id, sub.Id);
        rows.Select(row => row.Level).Should().Equal(0, 0, 1);

        rows[0].DossierOrderId.Should().Be(firstLink.Id.Value);
        rows[0].ChecklistName.Should().Be("Lager Auftrag");
        rows[0].CustomerName.Should().Be("Muster AG");
        rows[1].DossierOrderId.Should().Be(mainLink.Id.Value);
        rows[1].ChecklistId.Should().Be(checklist.Id.Value);
        rows[1].ChecklistName.Should().Be("Umzug Auftrag");
        rows[1].OrderNumber.Should().Be(120);
        rows[1].OrderVersion.Should().Be(main.Version);
        rows[1].IsOrderMissing.Should().BeFalse();

        var subRow = rows[2];
        subRow.DossierOrderId.Should().BeNull("ein Auftrag ohne Verknüpfung erscheint «ohne Checkliste»");
        subRow.ChecklistId.Should().BeNull();
        subRow.ChecklistName.Should().BeEmpty();
        subRow.ParentOrderId.Should().Be(main.Id);
        subRow.CustomerName.Should().Be("Beispiel GmbH");

        _world.ChecklistNames.Calls.Should().Be(1, "die Checklisten kommen mit einer Abfrage");
    }

    [Fact]
    public async Task Liste_zeigt_keine_geloeschten_und_keine_verschobenen_Auftraege()
    {
        var dossier = _world.AddDossier();
        var elsewhere = _world.AddDossier(serial: 2);
        var checklist = _world.OrderChecklist();
        var (deleted, _) = await _world.AddLinkedOrderAsync(dossier, checklist, 100);
        deleted.IsDeleted = true;
        var (moved, _) = await _world.AddLinkedOrderAsync(dossier, checklist, 101);
        moved.DossierId = elsewhere.Id.Value;
        var (kept, _) = await _world.AddLinkedOrderAsync(dossier, checklist, 102);

        var rows = (await _world.List().Handle(new ListDossierOrders(dossier.Id.Value), default)).Value;

        rows.Select(row => row.OrderId).Should().Equal(kept.Id);

        var there = (await _world.List().Handle(new ListDossierOrders(elsewhere.Id.Value), default)).Value;
        there.Should().ContainSingle().Which.DossierOrderId.Should().BeNull("die Verknüpfung liegt noch im alten Dossier (S-6)");
    }

    [Fact]
    public async Task Liste_zeigt_uebernommene_Verknuepfungen_ohne_Auftrag_am_Ende()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        var order = _world.Gateway.Add(dossier, 100);
        var legacy = DossierOrder.Import(DossierOrderId.New(), new DossierOrderImportData(dossier.Id, null, 4711, checklist.Id.Value, 815));
        _world.Links.Seed(legacy);

        var rows = (await _world.List().Handle(new ListDossierOrders(dossier.Id.Value), default)).Value;

        rows.Should().HaveCount(2);
        rows[0].OrderId.Should().Be(order.Id);
        var missing = rows[1];
        missing.IsOrderMissing.Should().BeTrue();
        missing.DossierOrderId.Should().Be(legacy.Id.Value);
        missing.OrderId.Should().BeNull();
        missing.OrderNumber.Should().BeNull();
        missing.OrderVersion.Should().BeNull();
        missing.ChecklistName.Should().Be("Umzug Auftrag");
    }

    [Fact]
    public async Task Liste_ohne_Modul_Auftraege_ist_leer()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        await _world.AddLinkedOrderAsync(dossier, checklist, 100);
        var handler = new ListDossierOrdersHandler(
            _world.Dossiers,
            _world.Links,
            new UnavailableDossierOrderGateway(),
            _world.Customers,
            _world.ChecklistNames,
            DossierOrderTestWorld.Reader());

        var result = await handler.Handle(new ListDossierOrders(dossier.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty("eine Verknüpfung ohne bekannten lebenden Auftrag erscheint nicht");
    }

    [Fact]
    public async Task Liste_reicht_den_Fehler_des_Auftrags_durch()
    {
        var dossier = _world.AddDossier();
        var refused = new BusinessRuleError("Aufträge sind gerade nicht lesbar.");
        _world.Gateway.ListFailsWith = refused;

        var result = await _world.List().Handle(new ListDossierOrders(dossier.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(refused);
    }

    [Fact]
    public async Task Liste_verlangt_das_Leserecht_und_ein_bekanntes_Dossier()
    {
        var dossier = _world.AddDossier();

        (await _world.List(DossierCurrentUser.WithoutPermissions()).Handle(new ListDossierOrders(dossier.Id.Value), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        (await _world.List().Handle(new ListDossierOrders(Guid.NewGuid()), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // -----------------------------------------------------------------------
    // Verknüpfung für die Schritte (IDossierOrderLinkLookup des Pakets «Checkliste und Schritte»)
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Lookup_liefert_die_nicht_geloeschte_Verknuepfung()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        var (order, link) = await _world.AddLinkedOrderAsync(dossier, checklist, 100);
        var lookup = new DossierOrderLinkLookup(_world.Links);

        var found = await lookup.FindAsync(link.Id);

        found.Should().Be(new DossierOrderLinkInfo(link.Id, dossier.Id, order.Id, checklist.Id.Value));
        (await lookup.FindAsync(DossierOrderId.New())).Should().BeNull();
        (await lookup.FindAsync(DossierOrderId.Empty)).Should().BeNull();

        _world.Links.Remove(link);
        (await lookup.FindAsync(link.Id)).Should().BeNull();
    }

    [Fact]
    public async Task Die_Auftrags_Checkliste_ist_ueber_das_Lookup_lesbar()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        var (_, link) = await _world.AddLinkedOrderAsync(dossier, checklist, 100);
        var handler = new ListDossierStepsHandler(
            _world.Dossiers,
            _world.Steps,
            _world.Checklists,
            _world.Checklists,
            new DossierOrderLinkLookup(_world.Links),
            DossierOrderTestWorld.Editor());

        var result = await handler.Handle(new ListDossierSteps(dossier.Id.Value, link.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.DossierOrderId.Should().Be(link.Id.Value);
        result.Value.ChecklistId.Should().Be(checklist.Id.Value);
        result.Value.ChecklistName.Should().Be("Umzug Auftrag");
        result.Value.Steps.Should().HaveCount(2);
    }

    // -----------------------------------------------------------------------
    // Ersatz-Umsetzung des Ports P-3 und Eingabeprüfung
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Ersatz_des_Ports_liefert_eine_leere_Liste_und_lehnt_alles_andere_ab()
    {
        var gateway = new UnavailableDossierOrderGateway();
        const string rule = "integration.dossier_order_gateway.unavailable";

        gateway.IsAvailable.Should().BeFalse();
        (await gateway.ListAsync(Guid.NewGuid(), default)).Value.Should().BeEmpty();
        RuleOf(await gateway.CreateAsync(Guid.NewGuid(), null, default)).Should().Be(rule);
        RuleOf(await gateway.CopyAsync(Guid.NewGuid(), Guid.NewGuid(), null, false, default)).Should().Be(rule);
        RuleOf(await gateway.DeleteAsync(Guid.NewGuid(), 1, default)).Should().Be(rule);
        RuleOf(await gateway.MoveAsync([Guid.NewGuid()], Guid.NewGuid(), default)).Should().Be(rule);
        (await gateway.CreateAsync(Guid.NewGuid(), null, default)).Errors[0].Should().BeOfType<BusinessRuleError>()
            .Which.Code.Should().Be(ErrorCodes.BusinessRule.ResourceUnavailable);
    }

    [Fact]
    public void Eingabepruefung_der_Befehle()
    {
        new AddOrderToDossierValidator().Validate(new AddOrderToDossier(Guid.NewGuid(), Guid.Empty)).IsValid.Should().BeFalse();
        new AddOrderToDossierValidator().Validate(new AddOrderToDossier(Guid.NewGuid(), Guid.NewGuid())).IsValid.Should().BeTrue();

        var transfer = new TransferDossierOrdersValidator();
        transfer.Validate(new TransferDossierOrders(Guid.NewGuid(), [], Guid.NewGuid())).IsValid.Should().BeFalse();
        transfer.Validate(new TransferDossierOrders(Guid.NewGuid(), [Guid.Empty], Guid.NewGuid())).IsValid.Should().BeFalse();
        transfer.Validate(new TransferDossierOrders(Guid.NewGuid(), [Guid.NewGuid()], Guid.Empty)).IsValid.Should().BeFalse();
        transfer.Validate(new TransferDossierOrders(
                Guid.NewGuid(),
                Enumerable.Range(0, DossierOrderSupport.MaxOrderIds + 1).Select(_ => Guid.NewGuid()).ToList(),
                Guid.NewGuid()))
            .IsValid.Should().BeFalse();
        transfer.Validate(new TransferDossierOrders(Guid.NewGuid(), [Guid.NewGuid()], Guid.NewGuid())).IsValid.Should().BeTrue();

        new EnsureDossierOrderLinkValidator().Validate(new EnsureDossierOrderLink(Guid.NewGuid(), Guid.NewGuid(), Guid.Empty))
            .IsValid.Should().BeFalse();
        new EnsureDossierOrderLinkValidator().Validate(new EnsureDossierOrderLink(Guid.NewGuid(), Guid.NewGuid(), null))
            .IsValid.Should().BeTrue();
        new RemoveOrderFromDossierValidator().Validate(new RemoveOrderFromDossier(Guid.NewGuid(), Guid.Empty, 3))
            .IsValid.Should().BeFalse();
    }
}
