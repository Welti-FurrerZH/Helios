using FluentAssertions;
using Helios.Modules.Disposition.Application.AgencyOrders;
using Helios.Modules.Disposition.Application.Common;
using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Disposition.Domain.AgencyOrders;
using Helios.Modules.Disposition.Domain.Rules;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Disposition.Tests.AgencyOrders;

/// <summary>Liste und rechte Seite der Maske «Agentur Bestellung» (R-40; Entwurf Disposition 5.5).</summary>
public sealed class AgencyOrderQueryTests
{
    private static readonly Guid TaskA = Guid.Parse("d5000000-0000-4000-8000-0000000000f1");
    private static readonly Guid TaskB = Guid.Parse("d5000000-0000-4000-8000-0000000000f2");

    private static ListAgencyOrdersHandler ListHandler(AgencyScene scene, ICurrentUser user) =>
        new(scene.Loader, scene.Orders, scene.Directory, scene.Names, user);

    private static GetAgencyOrderDetailHandler DetailHandler(AgencyScene scene, ICurrentUser user) =>
        new(scene.Loader, scene.Orders, scene.Directory, scene.Names, user);

    // --- Der Tag (reine Funktion) ---------------------------------------------------

    [Fact]
    public void Der_Tag_zaehlt_nur_Agentur_Ressourcen_auf_disponierten_Etappen_des_Tages_und_Bereichs_R40()
    {
        var scene = AgencyScene.Create();
        var worker = scene.Resource(AgencyScene.Adecco, 7, "Keller Urs");
        var kept = scene.Assign(worker, TaskA);
        scene.Assign(worker, Guid.NewGuid(), status: 15);                                  // nicht disponiert
        scene.Assign(worker, Guid.NewGuid(), status: 30);                                  // rückgemeldet
        scene.Assign(worker, Guid.NewGuid(), date: AgencyScene.Day.AddDays(1));            // anderer Tag
        scene.Assign(worker, Guid.NewGuid(), departmentId: AgencyScene.Basel);             // anderer Bereich
        scene.Assign(Guid.NewGuid(), Guid.NewGuid());                                      // Ressource nicht im Bereich
        scene.Assign(worker, Guid.NewGuid(), kind: DispoResourceKinds.Employee);           // eigener Mitarbeiter

        var day = AgencyOrderDay.Build(AgencyScene.Day, AgencyScene.Zurich, scene.Assignments.Assignments, scene.Directory.Resources);

        day.Lines.Should().ContainSingle().Which.Entry.Should().BeSameAs(kept);
        day.AgencyIds.Should().Equal(AgencyScene.Adecco);
        day.LinesOf(AgencyScene.Manpower).Should().BeEmpty();
    }

    [Theory]
    [InlineData(24, false)]
    [InlineData(25, true)]
    [InlineData(26, true)]
    [InlineData(29, true)]
    [InlineData(30, false)]
    public void Bestellt_wird_fuer_Etappen_im_Status_25_bis_29(int status, bool expected) =>
        AgencyOrderSupport.IsOrderableStatus(status).Should().Be(expected);

    [Fact]
    public void Eine_Ressource_ohne_Agentur_wird_nicht_bestellt()
    {
        var scene = AgencyScene.Create();
        var free = Guid.NewGuid();
        scene.Directory.Resources.Add(new DispoAgencyResource(
            DispoResourceKinds.AgencyEmployee, free, 9, "Frei Erfasst", null, "Temporär AG", null, false, true, AgencyScene.Zurich, []));
        scene.Assign(free, TaskA);

        var day = AgencyOrderDay.Build(AgencyScene.Day, AgencyScene.Zurich, scene.Assignments.Assignments, scene.Directory.Resources);

        day.Lines.Should().BeEmpty();
    }

    [Fact]
    public void Je_Etappe_entsteht_ein_Arbeitspapier_in_der_Reihenfolge_der_Auftraege()
    {
        var scene = AgencyScene.Create();
        var one = scene.Resource(AgencyScene.Adecco, 7, "Keller Urs");
        var two = scene.Resource(AgencyScene.Adecco, 8, "Huber Eva");
        scene.Assign(one, TaskB, orderNumber: 30000020, taskNumber: 2);
        scene.Assign(one, TaskA, orderNumber: 30000012, taskNumber: 1);
        scene.Assign(two, TaskA, orderNumber: 30000012, taskNumber: 1);
        var day = AgencyOrderDay.Build(AgencyScene.Day, AgencyScene.Zurich, scene.Assignments.Assignments, scene.Directory.Resources);

        var tasks = AgencyOrderDay.TasksOf(day.LinesOf(AgencyScene.Adecco));

        tasks.Select(task => task.Label).Should().Equal("300-00012-A1", "300-00020-A2");
        tasks[0].TaskId.Should().Be(TaskA);
        tasks[0].OrderId.Should().Be(AgencyScene.OrderIdOf(30000012));
    }

    // --- Liste ------------------------------------------------------------------------

    [Fact]
    public async Task Die_Liste_zeigt_Agenturen_mit_Ressourcen_und_gespeicherte_Bestellungen()
    {
        var scene = AgencyScene.Create();
        scene.Assign(scene.Resource(AgencyScene.Adecco, 7, "Keller Urs"), TaskA);
        var saved = AgencyOrder.Create(AgencyOrderId.New(), AgencyScene.Manpower, AgencyScene.Day, AgencyScene.Zurich);
        saved.MarkFailed("kein Server");
        scene.Orders.Orders.Add(saved);
        scene.Orders.Orders.Add(AgencyOrder.Create(AgencyOrderId.New(), AgencyScene.Manpower, AgencyScene.Day.AddDays(1), AgencyScene.Zurich));

        var result = await ListHandler(scene, AgencyTestUser.Administrator()).Handle(new ListAgencyOrders(AgencyScene.Day, AgencyScene.Zurich), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().HaveCount(2);
        var adecco = result.Value[0];
        adecco.Should().BeEquivalentTo(new AgencyOrderRowDto(null, AgencyScene.Adecco, "Adecco", "16:00", AgencyOrderRules.Ready, "noch nicht gesendet", true, null, 1));
        var manpower = result.Value[1];
        manpower.Id.Should().Be(saved.Id.Value);
        manpower.Status.Should().Be(AgencyOrderRules.Failed);
        manpower.SendNote.Should().Be("Fehler: kein Server");
        manpower.CanReceiveOrders.Should().BeFalse();
        manpower.ResourceCount.Should().Be(0, "nur noch die gespeicherte Bestellung");
        manpower.Version.Should().NotBeNull();
    }

    [Fact]
    public async Task Das_Lesen_der_Liste_legt_nichts_an_F07()
    {
        var scene = AgencyScene.Create();
        scene.Assign(scene.Resource(AgencyScene.Adecco, 7, "Keller Urs"), TaskA);

        await ListHandler(scene, AgencyTestUser.Administrator()).Handle(new ListAgencyOrders(AgencyScene.Day, AgencyScene.Zurich), CancellationToken.None);
        await DetailHandler(scene, AgencyTestUser.Administrator()).Handle(new GetAgencyOrderDetail(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich), CancellationToken.None);

        scene.Orders.Orders.Should().BeEmpty();
        scene.Orders.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Ohne_Leserecht_ist_die_Liste_verboten()
    {
        var scene = AgencyScene.Create();

        var result = await ListHandler(scene, new AgencyTestUser()).Handle(new ListAgencyOrders(AgencyScene.Day, AgencyScene.Zurich), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Wer_nicht_Administrator_ist_sieht_nur_seinen_Bereich()
    {
        var scene = AgencyScene.Create();
        var dispatcher = AgencyTestUser.Dispatcher();

        var own = await ListHandler(scene, dispatcher).Handle(new ListAgencyOrders(AgencyScene.Day, AgencyScene.Zurich), CancellationToken.None);
        var other = await ListHandler(scene, dispatcher).Handle(new ListAgencyOrders(AgencyScene.Day, AgencyScene.Basel), CancellationToken.None);
        var admin = await ListHandler(scene, AgencyTestUser.Administrator()).Handle(new ListAgencyOrders(AgencyScene.Day, AgencyScene.Basel), CancellationToken.None);

        own.IsSuccess.Should().BeTrue();
        other.IsFailed.Should().BeTrue();
        other.Errors[0].Should().BeOfType<ForbiddenError>();
        other.Errors[0].Metadata["rule"].Should().Be(DispositionPermissions.DepartmentNotAllowedRule);
        admin.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void Die_Abfragen_verlangen_Datum_und_Bereich()
    {
        new ListAgencyOrdersValidator().Validate(new ListAgencyOrders(default, Guid.Empty)).Errors.Should().HaveCount(2);
        new GetAgencyOrderDetailValidator().Validate(new GetAgencyOrderDetail(Guid.Empty, default, Guid.Empty)).Errors.Should().HaveCount(3);
        new ListAgencyOrdersValidator().Validate(new ListAgencyOrders(AgencyScene.Day, AgencyScene.Zurich)).IsValid.Should().BeTrue();
    }

    // --- Rechte Seite -----------------------------------------------------------------

    [Fact]
    public async Task Die_rechte_Seite_zeigt_Ressourcen_mit_Zeit_Dauer_Dossier_und_Auftrag()
    {
        var scene = AgencyScene.Create();
        var worker = scene.Resource(AgencyScene.Adecco, 7, "Keller Urs");
        var truck = scene.Resource(AgencyScene.Adecco, 31, "31 Lieferwagen", DispoResourceKinds.AgencyVehicle);
        scene.Assign(truck, TaskA, kind: DispoResourceKinds.AgencyVehicle, time: null);
        var assigned = scene.Assign(worker, TaskA, remarks: "Bitte Sicherheitsschuhe");
        scene.Assign(scene.Resource(AgencyScene.Manpower, 3, "Fremd Fritz"), TaskA);

        var result = await DetailHandler(scene, AgencyTestUser.Administrator()).Handle(new GetAgencyOrderDetail(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var detail = result.Value;
        detail.Id.Should().BeNull();
        detail.AgencyName.Should().Be("Adecco");
        detail.Status.Should().Be(AgencyOrderRules.Ready);
        detail.SendNote.Should().Be("noch nicht gesendet");
        detail.CanReceiveOrders.Should().BeTrue();
        detail.Remarks.Should().BeEmpty();
        detail.Resources.Should().HaveCount(2, "die Ressource der anderen Agentur gehört nicht dazu");
        detail.Resources[0].Should().BeEquivalentTo(new AgencyOrderResourceDto(
            7, "Keller Urs", new TimeOnly(7, 0), "09:30", "123.26.11.001", "300-00012-A1", "Bitte Sicherheitsschuhe",
            DispoResourceKinds.AgencyEmployee, assigned.Assignment.Id, assigned.OrderId, TaskA));
        detail.Resources[1].ResourceKind.Should().Be(DispoResourceKinds.AgencyVehicle);
        detail.Resources[1].TimeFrom.Should().BeNull();
        detail.Resources[1].Duration.Should().BeEmpty();
        detail.Papers.Should().ContainSingle().Which.Should().Be(new AgencyOrderPaperDto(TaskA, assigned.OrderId, "300-00012-A1", false));
    }

    [Fact]
    public async Task Die_rechte_Seite_uebernimmt_Bemerkungen_und_Kaestchen_der_gespeicherten_Bestellung()
    {
        var scene = AgencyScene.Create();
        var worker = scene.Resource(AgencyScene.Adecco, 7, "Keller Urs");
        var first = scene.Assign(worker, TaskA);
        scene.Assign(worker, TaskB, orderNumber: 30000020, taskNumber: 2);
        var gone = Guid.NewGuid();
        var saved = AgencyOrder.Create(AgencyOrderId.New(), AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich);
        saved.ChangeRemarks("<p>Treffpunkt Rampe 3</p>");
        saved.SetPapers([
            new AgencyOrderPaperData(first.OrderId, TaskA, "300-00012-A1", true),
            new AgencyOrderPaperData(Guid.NewGuid(), gone, "300-00099-A1", true),
        ]);
        scene.Orders.Orders.Add(saved);

        var result = await DetailHandler(scene, AgencyTestUser.Administrator()).Handle(new GetAgencyOrderDetail(AgencyScene.Adecco, AgencyScene.Day, AgencyScene.Zurich), CancellationToken.None);

        result.Value.Id.Should().Be(saved.Id.Value);
        result.Value.Remarks.Should().Contain("Treffpunkt Rampe 3");
        result.Value.Papers.Select(paper => (paper.TaskId, paper.IsIncluded)).Should().Equal((TaskA, true), (TaskB, false));
        result.Value.Papers.Should().NotContain(paper => paper.TaskId == gone, "auf dieser Etappe steht keine Ressource der Agentur mehr");
    }

    [Fact]
    public async Task Eine_unbekannte_Agentur_ohne_Ressourcen_und_Bestellung_wird_nicht_gefunden()
    {
        var scene = AgencyScene.Create();

        var result = await DetailHandler(scene, AgencyTestUser.Administrator()).Handle(new GetAgencyOrderDetail(Guid.NewGuid(), AgencyScene.Day, AgencyScene.Zurich), CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Should().BeOfType<NotFoundError>();
    }

    // --- Schreibweisen ----------------------------------------------------------------

    [Theory]
    [InlineData(30000012, 1, "300-00012-A1")]
    [InlineData(5800007, 12, "58-00007-A12")]
    public void Die_Beschriftung_folgt_dem_Original_Nr_A_Etappe(int orderNumber, int taskNumber, string expected) =>
        AgencyOrderFormat.TaskLabel(orderNumber, taskNumber).Should().Be(expected);

    [Fact]
    public void Die_Dauer_ist_die_Zeit_zwischen_Beginn_und_Ende()
    {
        AgencyOrderFormat.Duration(new TimeOnly(7, 0), new TimeOnly(16, 30)).Should().Be("09:30");
        AgencyOrderFormat.Duration(new TimeOnly(7, 0), new TimeOnly(7, 0)).Should().Be("00:00");
        AgencyOrderFormat.Duration(null, new TimeOnly(7, 0)).Should().BeEmpty();
        AgencyOrderFormat.Duration(new TimeOnly(9, 0), new TimeOnly(7, 0)).Should().BeEmpty();
    }

    [Fact]
    public void Der_Dateiname_nennt_Agentur_und_Datum_ohne_unzulaessige_Zeichen_R41()
    {
        AgencyOrderFormat.FileName("Adecco", AgencyScene.Day).Should().Be("Agenturbestellung-Adecco-30.11.2026.pdf");
        AgencyOrderFormat.FileName("A/B: Temp \"Nord\"", AgencyScene.Day).Should().Be("Agenturbestellung-AB Temp Nord-30.11.2026.pdf");
        AgencyOrderFormat.FileName("  ", AgencyScene.Day).Should().Be("Agenturbestellung-30.11.2026.pdf");
    }

    [Fact]
    public void Die_Dossiernummer_steht_wie_in_der_Oberflaeche()
    {
        AgencyOrderFormat.DossierNumber(1232611001).Should().Be("123.26.11.001");
        AgencyOrderFormat.DossierNumber(2026303).Should().Be("202.63.03");
        AgencyOrderFormat.DossierNumber(4711).Should().Be("4711");
        AgencyOrderFormat.DossierNumber(null).Should().BeEmpty();
    }
}
