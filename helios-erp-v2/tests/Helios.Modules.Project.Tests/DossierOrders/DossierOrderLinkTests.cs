using FluentAssertions;
using Helios.Modules.Project.Application.DossierOrders;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Tests.Dossiers;
using Helios.Shared.Application.Errors;
using static Helios.Modules.Project.Tests.DossierOrders.DossierOrderCommandTests;

namespace Helios.Modules.Project.Tests.DossierOrders;

/// <summary>Transfer, «Checkliste nachtragen» und das Umhängen der Verknüpfungen (R-23; Vertrag 1.2 S-6, 2.3, 2.5).</summary>
public sealed class DossierOrderLinkTests
{
    private readonly DossierOrderTestWorld _world = new();

    // -----------------------------------------------------------------------
    // Transfer
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Transfer_verschiebt_Auftraege_samt_Unterauftraegen_Verknuepfungen_und_Schritten()
    {
        var source = _world.AddDossier();
        var target = _world.AddDossier(serial: 2);
        var checklist = _world.OrderChecklist();
        var (main, mainLink) = await _world.AddLinkedOrderAsync(source, checklist, 100);
        var (sub, subLink) = await _world.AddLinkedOrderAsync(source, checklist, 101, parent: main.Id);
        var (stays, staysLink) = await _world.AddLinkedOrderAsync(source, checklist, 200);
        _world.StepsOf(mainLink.Id)[0].SetDone(true, DossierClock.Now, "anna");

        var result = await _world.Transfer().Handle(new TransferDossierOrders(source.Id.Value, [main.Id], target.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        _world.Gateway.Moved.Should().ContainSingle().Which.OrderIds.Should().Equal(main.Id);
        main.DossierId.Should().Be(target.Id.Value);
        sub.DossierId.Should().Be(target.Id.Value, "der Auftrag nimmt seine Unteraufträge mit");
        mainLink.DossierId.Should().Be(target.Id);
        subLink.DossierId.Should().Be(target.Id, "die Verknüpfungen aller gemeldeten Aufträge folgen");
        staysLink.DossierId.Should().Be(source.Id);
        stays.DossierId.Should().Be(source.Id.Value);
        _world.StepsOf(mainLink.Id).Concat(_world.StepsOf(subLink.Id)).Should().OnlyContain(step => step.DossierId == target.Id);
        _world.StepsOf(mainLink.Id).Count(step => step.IsDone).Should().Be(1, "die Kennzeichen wandern mit");
        _world.StepsOf(staysLink.Id).Should().OnlyContain(step => step.DossierId == source.Id);
    }

    [Fact]
    public async Task Transfer_verlangt_das_Kennzeichen_Auftragstransfer()
    {
        var source = _world.AddDossier();
        var target = _world.AddDossier(serial: 2);
        var order = _world.Gateway.Add(source, 100);

        var result = await _world.Transfer(DossierOrderTestWorld.EditorWithoutTransfer())
            .Handle(new TransferDossierOrders(source.Id.Value, [order.Id], target.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _world.Gateway.Moved.Should().BeEmpty();
    }

    [Fact]
    public async Task Transfer_in_dasselbe_Dossier_ist_nicht_zulaessig()
    {
        var source = _world.AddDossier();
        var order = _world.Gateway.Add(source, 100);

        var result = await _world.Transfer().Handle(new TransferDossierOrders(source.Id.Value, [order.Id], source.Id.Value), default);

        RuleOf(result).Should().Be(DossierOrderSupport.TransferSameDossierRule);
    }

    [Fact]
    public async Task Transfer_in_ein_gesperrtes_Zieldossier_ist_nicht_moeglich()
    {
        var source = _world.AddDossier();
        var target = _world.AddDossier(serial: 2);
        target.SetClosingDate(DossierClock.Today.AddDays(-3));
        var order = _world.Gateway.Add(source, 100);

        var result = await _world.Transfer().Handle(new TransferDossierOrders(source.Id.Value, [order.Id], target.Id.Value), default);

        RuleOf(result).Should().Be(DossierOrderSupport.TargetLockedRule);
        _world.Gateway.Moved.Should().BeEmpty();
    }

    [Fact]
    public async Task Transfer_aus_einem_gesperrten_Dossier_ist_nicht_moeglich()
    {
        var source = _world.AddDossier();
        var target = _world.AddDossier(serial: 2);
        var order = _world.Gateway.Add(source, 100);
        source.SetActive(false);

        var result = await _world.Transfer().Handle(new TransferDossierOrders(source.Id.Value, [order.Id], target.Id.Value), default);

        RuleOf(result).Should().Be(DossierOrderSupport.DossierLockedRule);
    }

    [Fact]
    public async Task Transfer_eines_Auftrags_aus_einem_anderen_Dossier_ist_nicht_gefunden()
    {
        var source = _world.AddDossier();
        var target = _world.AddDossier(serial: 2);
        var mine = _world.Gateway.Add(source, 100);
        var foreign = _world.Gateway.Add(target, 300);

        var result = await _world.Transfer().Handle(new TransferDossierOrders(source.Id.Value, [mine.Id, foreign.Id], target.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _world.Gateway.Moved.Should().BeEmpty();
        mine.DossierId.Should().Be(source.Id.Value);
    }

    [Fact]
    public async Task Transfer_reicht_den_Fehler_des_Auftrags_durch_und_haengt_nichts_um()
    {
        var source = _world.AddDossier();
        var target = _world.AddDossier(serial: 2);
        var checklist = _world.OrderChecklist();
        var (order, link) = await _world.AddLinkedOrderAsync(source, checklist, 100);
        _world.Gateway.FailWith = new BusinessRuleError("Das Zieldossier ist gesperrt.");

        var result = await _world.Transfer().Handle(new TransferDossierOrders(source.Id.Value, [order.Id], target.Id.Value), default);

        result.IsFailed.Should().BeTrue();
        link.DossierId.Should().Be(source.Id);
    }

    // -----------------------------------------------------------------------
    // Checkliste nachtragen (EnsureDossierOrderLink)
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Nachtragen_legt_die_Verknuepfung_eines_Auftrags_ohne_Checkliste_an()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        var order = _world.Gateway.Add(dossier, 100);

        var result = await _world.Ensure().Handle(new EnsureDossierOrderLink(dossier.Id.Value, order.Id, checklist.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        var link = _world.Links.Live.Should().ContainSingle().Which;
        result.Value.Should().Be(link.Id.Value);
        link.OrderId.Should().Be(order.Id);
        link.ChecklistId.Should().Be(checklist.Id.Value);
        _world.StepsOf(link.Id).Should().HaveCount(2);
    }

    [Fact]
    public async Task Nachtragen_ist_wiederholbar()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        var order = _world.Gateway.Add(dossier, 100);
        var command = new EnsureDossierOrderLink(dossier.Id.Value, order.Id, checklist.Id.Value);

        var first = await _world.Ensure().Handle(command, default);
        _world.StepsOf(DossierOrderId.From(first.Value))[0].SetDone(true, DossierClock.Now, "anna");
        var second = await _world.Ensure().Handle(command, default);

        second.Value.Should().Be(first.Value);
        _world.Links.All.Should().ContainSingle();
        _world.Steps.All.Should().HaveCount(2, "keine Doppel, kein Schritt gelöscht");
        _world.StepsOf(DossierOrderId.From(first.Value)).Count(step => step.IsDone).Should().Be(1);
    }

    [Fact]
    public async Task Nachtragen_mit_anderer_Checkliste_ersetzt_die_Schritte()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        var other = _world.OtherChecklist();
        var (order, link) = await _world.AddLinkedOrderAsync(dossier, checklist, 100);

        var result = await _world.Ensure().Handle(new EnsureDossierOrderLink(dossier.Id.Value, order.Id, other.Id.Value), default);

        result.Value.Should().Be(link.Id.Value);
        link.ChecklistId.Should().Be(other.Id.Value);
        _world.StepsOf(link.Id).Select(step => step.ChecklistStepId).Should().Equal(DossierOrderTestWorld.PointX);
    }

    [Fact]
    public async Task Nachtragen_ohne_Checkliste_behaelt_die_bestehende()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        var (order, link) = await _world.AddLinkedOrderAsync(dossier, checklist, 100);

        var result = await _world.Ensure().Handle(new EnsureDossierOrderLink(dossier.Id.Value, order.Id, null), default);

        result.Value.Should().Be(link.Id.Value);
        link.ChecklistId.Should().Be(checklist.Id.Value);
        _world.StepsOf(link.Id).Should().HaveCount(2);
    }

    [Fact]
    public async Task Nachtragen_haengt_eine_Verknuepfung_aus_einem_anderen_Dossier_samt_Schritten_um()
    {
        var old = _world.AddDossier();
        var dossier = _world.AddDossier(serial: 2);
        var checklist = _world.OrderChecklist();
        var (order, link) = await _world.AddLinkedOrderAsync(old, checklist, 100);
        _world.StepsOf(link.Id)[0].SetDone(true, DossierClock.Now, "anna");
        order.DossierId = dossier.Id.Value;   // der Auftrag ist schon verschoben, die Verknüpfung nicht (S-6)

        var result = await _world.Ensure().Handle(new EnsureDossierOrderLink(dossier.Id.Value, order.Id, checklist.Id.Value), default);

        result.Value.Should().Be(link.Id.Value);
        link.DossierId.Should().Be(dossier.Id);
        _world.StepsOf(link.Id).Should().HaveCount(2).And.OnlyContain(step => step.DossierId == dossier.Id);
        _world.StepsOf(link.Id).Count(step => step.IsDone).Should().Be(1);
    }

    [Fact]
    public async Task Nachtragen_beim_Umhaengen_mit_anderer_Checkliste_legt_die_neuen_Schritte_hier_an()
    {
        var old = _world.AddDossier();
        var dossier = _world.AddDossier(serial: 2);
        var checklist = _world.OrderChecklist();
        var other = _world.OtherChecklist();
        var (order, link) = await _world.AddLinkedOrderAsync(old, checklist, 100);
        order.DossierId = dossier.Id.Value;

        var result = await _world.Ensure().Handle(new EnsureDossierOrderLink(dossier.Id.Value, order.Id, other.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        link.DossierId.Should().Be(dossier.Id);
        link.ChecklistId.Should().Be(other.Id.Value);
        var live = _world.StepsOf(link.Id);
        live.Select(step => step.ChecklistStepId).Should().Equal(DossierOrderTestWorld.PointX);
        live.Should().OnlyContain(step => step.DossierId == dossier.Id);
        _world.Steps.All.Count(step => step.IsDeleted).Should().Be(2, "die Schritte der alten Checkliste fallen weg");
    }

    [Fact]
    public async Task Nachtragen_verlangt_dass_der_Auftrag_laut_Auftrag_in_diesem_Dossier_liegt()
    {
        var dossier = _world.AddDossier();
        var elsewhere = _world.AddDossier(serial: 2);
        var checklist = _world.OrderChecklist();
        var order = _world.Gateway.Add(elsewhere, 100);

        var result = await _world.Ensure().Handle(new EnsureDossierOrderLink(dossier.Id.Value, order.Id, checklist.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _world.Links.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Nachtragen_ohne_Modul_Auftraege_meldet_nicht_verfuegbar()
    {
        _world.Gateway = new FakeDossierOrderGateway { IsAvailable = false };
        var dossier = _world.AddDossier();

        var result = await _world.Ensure().Handle(new EnsureDossierOrderLink(dossier.Id.Value, Guid.NewGuid(), null), default);

        RuleOf(result).Should().Be("integration.dossier_order_gateway.unavailable");
    }

    // -----------------------------------------------------------------------
    // Folgebefehle für andere Module
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Verknuepfung_entfernen_loescht_sie_samt_Schritten_und_ist_wiederholbar()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        var (order, link) = await _world.AddLinkedOrderAsync(dossier, checklist, 100);

        (await _world.RemoveLink().Handle(new RemoveDossierOrderLink(order.Id), default)).IsSuccess.Should().BeTrue();
        (await _world.RemoveLink().Handle(new RemoveDossierOrderLink(order.Id), default)).IsSuccess.Should().BeTrue();

        link.IsDeleted.Should().BeTrue();
        _world.StepsOf(link.Id).Should().BeEmpty();
    }

    [Fact]
    public async Task Verknuepfungen_umhaengen_folgt_dem_Auftrag_auch_in_ein_gesperrtes_Dossier()
    {
        var old = _world.AddDossier();
        var target = _world.AddDossier(serial: 2);
        target.SetActive(false);
        var checklist = _world.OrderChecklist();
        var (order, link) = await _world.AddLinkedOrderAsync(old, checklist, 100);
        var unlinked = _world.Gateway.Add(old, 101);

        var result = await _world.MoveLinks().Handle(new MoveDossierOrderLinks([order.Id, unlinked.Id], target.Id.Value), default);
        var again = await _world.MoveLinks().Handle(new MoveDossierOrderLinks([order.Id, unlinked.Id], target.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        again.IsSuccess.Should().BeTrue();
        link.DossierId.Should().Be(target.Id);
        _world.StepsOf(link.Id).Should().OnlyContain(step => step.DossierId == target.Id);
        _world.Links.All.Should().ContainSingle("ein Auftrag ohne Verknüpfung bleibt ohne");
    }

    [Fact]
    public async Task Folgebefehle_verlangen_eine_Anmeldung()
    {
        var target = _world.AddDossier();

        (await _world.RemoveLink(DossierCurrentUser.Anonymous()).Handle(new RemoveDossierOrderLink(Guid.NewGuid()), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        (await _world.MoveLinks(DossierCurrentUser.Anonymous()).Handle(new MoveDossierOrderLinks([Guid.NewGuid()], target.Id.Value), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }
}
