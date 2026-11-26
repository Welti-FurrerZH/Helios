using FluentAssertions;
using FluentResults;
using Helios.Modules.Project.Application.DossierOrders;
using Helios.Modules.Project.Application.Dossiers;
using Helios.Modules.Project.Domain.DossierOrders;
using Helios.Modules.Project.Domain.Dossiers;
using Helios.Modules.Project.Tests.Dossiers;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Project.Tests.DossierOrders;

/// <summary>Hinzufügen, Kopieren und Löschen von Aufträgen im Dossier (R-20 bis R-22, R-24; Vertrag 1.5).</summary>
public sealed class DossierOrderCommandTests
{
    private readonly DossierOrderTestWorld _world = new();

    // -----------------------------------------------------------------------
    // Hinzufügen
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Hinzufuegen_legt_Auftrag_Verknuepfung_und_Schritte_der_Checkliste_an()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();

        var result = await _world.Add().Handle(new AddOrderToDossier(dossier.Id.Value, checklist.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        _world.Gateway.Created.Should().Equal((dossier.Id.Value, (Guid?)null));
        var link = _world.Links.Live.Should().ContainSingle().Which;
        link.OrderId.Should().Be(result.Value);
        link.DossierId.Should().Be(dossier.Id);
        link.ChecklistId.Should().Be(checklist.Id.Value);
        _world.StepsOf(link.Id).Select(step => step.ChecklistStepId)
            .Should().BeEquivalentTo([DossierOrderTestWorld.PointA, DossierOrderTestWorld.PointB]);
        _world.StepsOf(link.Id).Should().OnlyContain(step => step.DossierId == dossier.Id && !step.IsDone);
    }

    [Fact]
    public async Task Hinzufuegen_in_einem_Dossier_mit_Offerte_legt_den_Auftrag_aus_der_Offerte_an()
    {
        var quotation = Guid.Parse("40000000-0000-0000-0000-0000000000aa");
        var dossier = Dossier.Open(
            DossierId.New(),
            DossierNumber.Compose(DossierSample.Prefix, 7),
            DossierSample.Header(quotation: quotation, quotationNumber: "O-26-0042"),
            DossierClock.Today);
        await _world.Dossiers.AddAsync(dossier);
        var checklist = _world.OrderChecklist();

        var first = await _world.Add().Handle(new AddOrderToDossier(dossier.Id.Value, checklist.Id.Value), default);
        var second = await _world.Add().Handle(new AddOrderToDossier(dossier.Id.Value, checklist.Id.Value), default);

        first.IsSuccess.Should().BeTrue();
        second.IsSuccess.Should().BeTrue("jeder weitere Auftrag ist wieder eine Abschrift der Offerte (R-20)");
        _world.Gateway.Created.Should().Equal((dossier.Id.Value, quotation), (dossier.Id.Value, quotation));
        _world.Links.Live.Should().HaveCount(2);
    }

    [Fact]
    public async Task Hinzufuegen_ohne_Modul_Auftraege_meldet_nicht_verfuegbar()
    {
        _world.Gateway = new FakeDossierOrderGateway { IsAvailable = false };
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();

        var result = await _world.Add().Handle(new AddOrderToDossier(dossier.Id.Value, checklist.Id.Value), default);

        RuleOf(result).Should().Be("integration.dossier_order_gateway.unavailable");
        _world.Gateway.Created.Should().BeEmpty();
        _world.Links.All.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Hinzufuegen_ist_im_inaktiven_oder_abgeschlossenen_Dossier_gesperrt(bool closed)
    {
        var dossier = _world.AddDossier();
        if (closed)
        {
            dossier.SetClosingDate(DossierClock.Today.AddDays(-1));
        }
        else
        {
            dossier.SetActive(false);
        }

        var checklist = _world.OrderChecklist();

        var result = await _world.Add().Handle(new AddOrderToDossier(dossier.Id.Value, checklist.Id.Value), default);

        RuleOf(result).Should().Be(DossierOrderSupport.DossierLockedRule);
        _world.Gateway.Created.Should().BeEmpty();
    }

    [Fact]
    public async Task Hinzufuegen_am_Tag_des_Abschlussdatums_ist_noch_erlaubt()
    {
        var dossier = _world.AddDossier();
        dossier.SetClosingDate(DossierClock.Today);
        var checklist = _world.OrderChecklist();

        var result = await _world.Add().Handle(new AddOrderToDossier(dossier.Id.Value, checklist.Id.Value), default);

        result.IsSuccess.Should().BeTrue("gesperrt ist erst ab dem Tag nach dem Abschlussdatum (A-Dos-09)");
    }

    [Fact]
    public async Task Hinzufuegen_bei_gesperrtem_Kunden_ist_gesperrt()
    {
        var dossier = _world.AddDossier();
        _world.Customers.Customers[DossierSample.Customer] = _world.Customers.Customers[DossierSample.Customer] with { IsBlocked = true };
        var checklist = _world.OrderChecklist();

        var result = await _world.Add().Handle(new AddOrderToDossier(dossier.Id.Value, checklist.Id.Value), default);

        RuleOf(result).Should().Be(DossierOrderSupport.CustomerBlockedRule);
        _world.Gateway.Created.Should().BeEmpty();
    }

    [Fact]
    public async Task Hinzufuegen_ohne_Kundenleser_meldet_nicht_verfuegbar()
    {
        _world.Customers = new FakeDossierCustomerReader { IsAvailable = false };
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();

        var result = await _world.Add().Handle(new AddOrderToDossier(dossier.Id.Value, checklist.Id.Value), default);

        RuleOf(result).Should().Be("integration.dossier_customer_reader.unavailable");
    }

    [Fact]
    public async Task Hinzufuegen_prueft_die_Auftrags_Checkliste_nach_R_11()
    {
        var dossier = _world.AddDossier();
        var project = _world.OrderChecklist("Dossier", isProject: true);
        var otherBranch = _world.OrderChecklist("Andere Sparte", branchId: DossierSample.OtherBranch);
        var deleted = _world.OrderChecklist("Gelöscht");
        _world.Checklists.Remove(deleted);

        RuleOf(await _world.Add().Handle(new AddOrderToDossier(dossier.Id.Value, project.Id.Value), default))
            .Should().Be(DossierOrderSupport.ChecklistNotForOrderRule);
        RuleOf(await _world.Add().Handle(new AddOrderToDossier(dossier.Id.Value, otherBranch.Id.Value), default))
            .Should().Be(DossierOrderSupport.ChecklistBranchMismatchRule);
        RuleOf(await _world.Add().Handle(new AddOrderToDossier(dossier.Id.Value, deleted.Id.Value), default))
            .Should().Be(DossierOrderSupport.ChecklistDeletedRule);
        (await _world.Add().Handle(new AddOrderToDossier(dossier.Id.Value, Guid.NewGuid()), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _world.Gateway.Created.Should().BeEmpty("ohne passende Checkliste entsteht kein Auftrag");
    }

    [Fact]
    public async Task Hinzufuegen_verlangt_das_Aenderungsrecht()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();

        var result = await _world.Add(DossierOrderTestWorld.Reader()).Handle(new AddOrderToDossier(dossier.Id.Value, checklist.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Hinzufuegen_reicht_den_Fehler_des_Auftrags_unveraendert_durch()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        var refused = new BusinessRuleError("Die Offerte ist gelöscht.");
        _world.Gateway.FailWith = refused;

        var result = await _world.Add().Handle(new AddOrderToDossier(dossier.Id.Value, checklist.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(refused);
        _world.Links.All.Should().BeEmpty();
        _world.Steps.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Unbekanntes_Dossier_ist_nicht_gefunden()
    {
        var checklist = _world.OrderChecklist();

        var result = await _world.Add().Handle(new AddOrderToDossier(Guid.NewGuid(), checklist.Id.Value), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    // -----------------------------------------------------------------------
    // Kopieren
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Kopieren_uebergibt_Bereich_und_Sparte_des_Dossiers_und_verknuepft_die_Kopie()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        var other = _world.OtherChecklist();
        var (source, _) = await _world.AddLinkedOrderAsync(dossier, checklist, 100);

        var result = await _world.Copy().Handle(new CopyOrderInDossier(dossier.Id.Value, source.Id, other.Id.Value, AsSubOrder: true), default);

        result.IsSuccess.Should().BeTrue();
        _world.Gateway.Copied.Should().Equal((source.Id, DossierSample.Department, (Guid?)DossierSample.Branch, true));
        _world.Gateway.Order(result.Value).ParentId.Should().Be(source.Id);
        var link = _world.Links.Live.Single(entry => entry.OrderId == result.Value);
        link.DossierId.Should().Be(dossier.Id);
        link.ChecklistId.Should().Be(other.Id.Value);
        _world.StepsOf(link.Id).Select(step => step.ChecklistStepId).Should().Equal(DossierOrderTestWorld.PointX);
    }

    [Fact]
    public async Task Kopieren_verlangt_eine_Quelle_in_diesem_Dossier()
    {
        var dossier = _world.AddDossier();
        var elsewhere = _world.AddDossier(serial: 2);
        var checklist = _world.OrderChecklist();
        var foreign = _world.Gateway.Add(elsewhere, 200);

        var result = await _world.Copy().Handle(new CopyOrderInDossier(dossier.Id.Value, foreign.Id, checklist.Id.Value, false), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _world.Gateway.Copied.Should().BeEmpty();
    }

    [Fact]
    public async Task Kopieren_ist_im_gesperrten_Dossier_nicht_moeglich()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        var (source, _) = await _world.AddLinkedOrderAsync(dossier, checklist, 100);
        dossier.SetActive(false);

        var result = await _world.Copy().Handle(new CopyOrderInDossier(dossier.Id.Value, source.Id, checklist.Id.Value, false), default);

        RuleOf(result).Should().Be(DossierOrderSupport.DossierLockedRule);
        _world.Gateway.Copied.Should().BeEmpty();
    }

    // -----------------------------------------------------------------------
    // Löschen
    // -----------------------------------------------------------------------

    [Fact]
    public async Task Loeschen_loescht_Auftrag_Verknuepfung_und_Schritte()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        var (order, link) = await _world.AddLinkedOrderAsync(dossier, checklist, 100);

        var result = await _world.Remove().Handle(new RemoveOrderFromDossier(dossier.Id.Value, order.Id, order.Version), default);

        result.IsSuccess.Should().BeTrue();
        _world.Gateway.Deleted.Should().Equal((order.Id, order.Version));
        link.IsDeleted.Should().BeTrue();
        _world.StepsOf(link.Id).Should().BeEmpty();
        _world.Steps.All.Should().HaveCount(2).And.OnlyContain(step => step.IsDeleted, "Soft Delete");
    }

    [Fact]
    public async Task Loeschen_verlangt_das_Loeschrecht()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        var (order, link) = await _world.AddLinkedOrderAsync(dossier, checklist, 100);
        var editor = new DossierCurrentUser(DossierSample.Anna, DossierPermissions.View, DossierPermissions.Edit);

        var result = await _world.Remove(editor).Handle(new RemoveOrderFromDossier(dossier.Id.Value, order.Id, order.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _world.Gateway.Deleted.Should().BeEmpty();
        link.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Loeschen_lehnt_der_Auftrag_ab_dann_bleibt_alles()
    {
        var dossier = _world.AddDossier();
        var checklist = _world.OrderChecklist();
        var (order, link) = await _world.AddLinkedOrderAsync(dossier, checklist, 100);

        var result = await _world.Remove().Handle(new RemoveOrderFromDossier(dossier.Id.Value, order.Id, order.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        order.IsDeleted.Should().BeFalse();
        link.IsDeleted.Should().BeFalse();
        _world.StepsOf(link.Id).Should().HaveCount(2);
    }

    [Fact]
    public async Task Loeschen_eines_Auftrags_ohne_Verknuepfung_loescht_nur_den_Auftrag()
    {
        var dossier = _world.AddDossier();
        var order = _world.Gateway.Add(dossier, 100);

        var result = await _world.Remove().Handle(new RemoveOrderFromDossier(dossier.Id.Value, order.Id, order.Version), default);

        result.IsSuccess.Should().BeTrue();
        order.IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task Loeschen_eines_Auftrags_aus_einem_anderen_Dossier_ist_nicht_gefunden()
    {
        var dossier = _world.AddDossier();
        var elsewhere = _world.AddDossier(serial: 2);
        var order = _world.Gateway.Add(elsewhere, 100);

        var result = await _world.Remove().Handle(new RemoveOrderFromDossier(dossier.Id.Value, order.Id, order.Version), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _world.Gateway.Deleted.Should().BeEmpty();
    }

    [Fact]
    public async Task Loeschen_ist_bei_gesperrtem_Kunden_nicht_moeglich()
    {
        var dossier = _world.AddDossier();
        var order = _world.Gateway.Add(dossier, 100);
        _world.Customers.Customers[DossierSample.Customer] = _world.Customers.Customers[DossierSample.Customer] with { IsBlocked = true };

        var result = await _world.Remove().Handle(new RemoveOrderFromDossier(dossier.Id.Value, order.Id, order.Version), default);

        RuleOf(result).Should().Be(DossierOrderSupport.CustomerBlockedRule);
        _world.Gateway.Deleted.Should().BeEmpty();
    }

    internal static string? RuleOf(IResultBase result)
    {
        result.IsFailed.Should().BeTrue();
        return result.Errors[0].Metadata.TryGetValue(BusinessRuleError.RuleMetadataKey, out var rule) ? rule as string : null;
    }
}
