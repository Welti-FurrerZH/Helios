using FluentAssertions;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Transfers;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Modules.Warehouse.Tests.Rental.Integration;
using Helios.Shared.Application.Errors;
using NSubstitute;
using static Helios.Modules.Warehouse.Tests.Rental.Transfers.RentTransferKit;

namespace Helios.Modules.Warehouse.Tests.Rental.Transfers;

/// <summary>
/// Schritte 2a bis 2c (Entwurf Mietkonto 5, R-64 bis R-68; Paket MT): je Aufruf ein Quellauftrag, Positionen
/// umhängen mit Herkunft, Meldung am Ende; Unterbrechung und «Fortsetzen».
/// </summary>
public sealed class RentTransferResumeTests
{
    [Fact]
    public async Task Ein_Schritt_legt_den_Auftrag_an_verknuepft_ihn_und_haengt_die_Positionen_um()
    {
        var kit = new RentTransferKit();
        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var checklist = Guid.NewGuid();
        var first = kit.Line(OrderA, TaskA, p1);
        var second = kit.Line(OrderA, TaskA, p2, delivered: 4m, returned: 1m);
        kit.OrdersOfDossier[SourceId] = [OrderA];
        kit.Checklists.Add(new RentOrderChecklist(OrderA, SourceId, checklist));
        var transfer = await PlanAsync(kit);
        var step = transfer.Steps.Single();

        var result = await kit.ResumeHandler().Handle(new ResumeRentTransfer(transfer.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(string.Join(" ", result.Errors.Select(e => e.Message)));
        result.Value.State.Should().Be(RentTransferState.Completed);
        result.Value.MovedCount.Should().Be(2);
        result.Value.Message.Should().Be("2 Artikel wurden von Dossier: 202.60.10.001 nach Dossier: 202.60.10.002 transferiert.");
        result.Value.Steps.Should().ContainSingle().Which.Should().Be(new RentTransferStepDto(OrderA, step.NewOrderId, 9_001, RentTransferStepState.Done, null));
        kit.TransferRequests.Should().ContainSingle().Which.Should().BeEquivalentTo(new { step.NewOrderId, SourceOrderId = OrderA, TargetDossierId = TargetId });
        kit.TransferRequests[0].PositionIds.Should().BeEquivalentTo([p1, p2]);
        await kit.DossierDirectory.Received(1).EnsureOrderLinkAsync(TargetId, step.NewOrderId, checklist, Arg.Any<CancellationToken>());
        await kit.Protocol.DidNotReceiveWithAnyArgs().SaveAsync(default);

        foreach (var line in new[] { first, second })
        {
            line.OrderId.Should().Be(step.NewOrderId);
            line.TransferredFromOrderId.Should().Be(OrderA);
            line.TransferredAt.Should().Be(Now);
            line.OrderNumber.Should().Be(9_001);
            line.DossierId.Should().Be(TargetId);
            line.DossierNumber.Should().Be(TargetNumber);
            line.TaskId.Should().NotBe(TaskA);
            line.PositionId.Should().NotBe(line == first ? p1 : p2);
        }

        second.Balance.Should().Be(3m, "das Journal bleibt unverändert (R-66)");
    }

    [Fact]
    public async Task Je_Aufruf_genau_ein_Quellauftrag_bis_der_Transfer_abgeschlossen_ist()
    {
        var kit = new RentTransferKit();
        kit.Line(OrderA, TaskA, Guid.NewGuid());
        kit.Line(OrderB, TaskB, Guid.NewGuid(), orderNumber: 4712);
        kit.Line(OrderB, TaskB, Guid.NewGuid(), orderNumber: 4712);
        var transfer = await PlanAsync(kit);
        var handler = kit.ResumeHandler();

        var one = await handler.Handle(new ResumeRentTransfer(transfer.Id.Value), CancellationToken.None);
        var two = await handler.Handle(new ResumeRentTransfer(transfer.Id.Value), CancellationToken.None);

        one.Value.State.Should().Be(RentTransferState.Pending);
        one.Value.Steps.Select(step => step.State).Should().Equal(RentTransferStepState.Done, RentTransferStepState.Open);
        kit.TransferRequests.Should().HaveCount(2);
        two.Value.State.Should().Be(RentTransferState.Completed);
        two.Value.MovedCount.Should().Be(3);
        two.Value.Steps.Select(step => step.NewOrderNumber).Should().Equal(9_001, 9_002);
    }

    [Fact]
    public async Task Scheitert_der_Auftrag_ist_der_Transfer_unterbrochen_und_nur_das_Lager_gespeichert()
    {
        var kit = new RentTransferKit();
        var line = kit.Line(OrderA, TaskA, Guid.NewGuid());
        kit.OrdersOfDossier[SourceId] = [OrderA];
        var transfer = await PlanAsync(kit);
        kit.TransferFailure = new BusinessRuleError("Das Ziel-Dossier ist gesperrt.");

        var result = await kit.ResumeHandler().Handle(new ResumeRentTransfer(transfer.Id.Value), CancellationToken.None);

        result.IsFailed.Should().BeTrue("ein Erfolg speicherte über die Klammer auch die Reste des gescheiterten Auftrags");
        result.Errors.Should().ContainSingle().Which.Message.Should().Be("Das Ziel-Dossier ist gesperrt.");
        await kit.Protocol.Received(1).SaveAsync(Arg.Any<CancellationToken>());
        transfer.State.Should().Be(RentTransferState.Interrupted);
        transfer.Message.Should().Be("Auftrag 1 von 1: Das Ziel-Dossier ist gesperrt.");
        transfer.Steps.Single().State.Should().Be(RentTransferStepState.Open);
        transfer.Steps.Single().Error.Should().Be(transfer.Message);
        line.OrderId.Should().Be(OrderA);
        await kit.DossierDirectory.DidNotReceiveWithAnyArgs().EnsureOrderLinkAsync(default, default, default, default);
    }

    [Fact]
    public async Task Scheitert_die_Verknuepfung_bleibt_der_neue_Auftrag_und_Fortsetzen_holt_den_Schritt_nach()
    {
        var kit = new RentTransferKit();
        var line = kit.Line(OrderA, TaskA, Guid.NewGuid());
        kit.OrdersOfDossier[SourceId] = [OrderA];
        var transfer = await PlanAsync(kit);
        kit.LinkFailure = new BusinessRuleError("Keine Berechtigung für das Dossier.");

        var failed = await kit.ResumeHandler().Handle(new ResumeRentTransfer(transfer.Id.Value), CancellationToken.None);

        failed.IsFailed.Should().BeTrue();
        transfer.State.Should().Be(RentTransferState.Interrupted);
        transfer.Steps.Single().State.Should().Be(RentTransferStepState.OrderCreated);
        transfer.Steps.Single().NewOrderNumber.Should().Be(9_001);
        line.OrderId.Should().Be(OrderA);

        kit.LinkFailure = null;
        var resumed = await kit.ResumeHandler().Handle(new ResumeRentTransfer(transfer.Id.Value), CancellationToken.None);

        resumed.IsSuccess.Should().BeTrue();
        resumed.Value.State.Should().Be(RentTransferState.Completed);
        resumed.Value.Steps.Single().Error.Should().BeNull();
        kit.TransferRequests.Should().HaveCount(2).And.OnlyContain(request => request.NewOrderId == transfer.Steps.Single().NewOrderId, "wiederholbar über NewOrderId");
        line.OrderId.Should().Be(transfer.Steps.Single().NewOrderId);
        line.OrderNumber.Should().Be(9_001, "die Wiederholung legt keinen zweiten Auftrag an");
    }

    [Fact]
    public async Task Ist_im_Quellauftrag_nichts_mehr_offen_ist_der_Transfer_ohne_fremden_Aufruf_unterbrochen()
    {
        var kit = new RentTransferKit();
        var line = kit.Line(OrderA, TaskA, Guid.NewGuid());
        kit.OrdersOfDossier[SourceId] = [OrderA];
        var transfer = await PlanAsync(kit);
        line.Close(RentCloseReason.Manual, Now);

        var result = await kit.ResumeHandler().Handle(new ResumeRentTransfer(transfer.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.State.Should().Be(RentTransferState.Interrupted);
        result.Value.Message.Should().Contain("keine Mietposition mehr offen");
        kit.TransferRequests.Should().BeEmpty();
        await kit.Protocol.DidNotReceiveWithAnyArgs().SaveAsync(default);
    }

    [Fact]
    public async Task Ist_von_den_geplanten_Positionen_keine_mehr_offen_besteht_der_neue_Auftrag_aber_wird_der_Schritt_nachgeholt()
    {
        // 2a lief (neuer Auftrag gespeichert), die Speicherung danach scheiterte; inzwischen ist die Position geschlossen.
        var kit = new RentTransferKit();
        var line = kit.Line(OrderA, TaskA, Guid.NewGuid());
        kit.OrdersOfDossier[SourceId] = [OrderA];
        var transfer = await PlanAsync(kit);
        var step = transfer.Steps.Single();
        await kit.Orders.TransferOrderAsync(new RentOrderTransferRequest(step.NewOrderId, OrderA, TargetId, step.PositionIds), CancellationToken.None);
        line.Close(RentCloseReason.Manual, Now);

        var result = await kit.ResumeHandler().Handle(new ResumeRentTransfer(transfer.Id.Value), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(string.Join(" ", result.Errors.Select(e => e.Message)));
        result.Value.State.Should().Be(RentTransferState.Completed, "sonst bliebe der neue Auftrag ohne Plan und jeder neue «Transfer» endete wieder hier");
        result.Value.Steps.Single().State.Should().Be(RentTransferStepState.Done);
        result.Value.MovedCount.Should().Be(0);
        kit.TransferRequests.Should().HaveCount(2).And.OnlyContain(request => request.NewOrderId == step.NewOrderId);
        await kit.DossierDirectory.Received(1).EnsureOrderLinkAsync(TargetId, step.NewOrderId, Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
        line.OrderId.Should().Be(step.NewOrderId, "eine geschlossene Position folgt ihrer umgezogenen Auftragsposition (R-66)");
        line.IsClosed.Should().BeTrue();
    }

    [Fact]
    public async Task Alle_Positionen_einer_umgezogenen_Auftragsposition_folgen_ihr_auch_ohne_Plan_auch_geschlossene()
    {
        // R-66 wie im Original (usp_CUST_RENT_TransferRentAccount2NewProject.sql:548-562): Eine nach dem Plan geöffnete
        // Position auf derselben Auftragsposition (R-05) zieht mit; eine geschlossene folgt ebenfalls, bleibt geschlossen
        // und zählt nicht als umgezogen.
        var kit = new RentTransferKit();
        var position = Guid.NewGuid();
        var planned = kit.Line(OrderA, TaskA, position);
        kit.OrdersOfDossier[SourceId] = [OrderA];
        var closed = kit.Line(OrderA, TaskA, position, delivered: 2m);
        closed.Close(RentCloseReason.Manual, Now);
        var transfer = await PlanAsync(kit);
        var unplanned = kit.Line(OrderA, TaskA, position, delivered: 1m);
        var step = transfer.Steps.Single();

        var result = await kit.ResumeHandler().Handle(new ResumeRentTransfer(transfer.Id.Value), CancellationToken.None);

        step.LineIds.Should().Equal(planned.Id);
        result.Value.State.Should().Be(RentTransferState.Completed);
        result.Value.MovedCount.Should().Be(2);
        planned.OrderId.Should().Be(step.NewOrderId);
        unplanned.OrderId.Should().Be(step.NewOrderId);
        unplanned.PositionId.Should().Be(planned.PositionId);
        unplanned.TransferredFromOrderId.Should().Be(OrderA);
        closed.OrderId.Should().Be(step.NewOrderId);
        closed.PositionId.Should().Be(planned.PositionId);
        closed.TransferredFromOrderId.Should().Be(OrderA);
        closed.IsClosed.Should().BeTrue("Zustand, Grund und Journal bleiben");
    }

    [Fact]
    public async Task Ein_abgeschlossener_Transfer_bleibt_wie_er_ist()
    {
        var kit = new RentTransferKit();
        kit.Line(OrderA, TaskA, Guid.NewGuid());
        kit.OrdersOfDossier[SourceId] = [OrderA];
        var transfer = await PlanAsync(kit);
        await kit.ResumeHandler().Handle(new ResumeRentTransfer(transfer.Id.Value), CancellationToken.None);

        var again = await kit.ResumeHandler().Handle(new ResumeRentTransfer(transfer.Id.Value), CancellationToken.None);

        again.Value.State.Should().Be(RentTransferState.Completed);
        kit.TransferRequests.Should().ContainSingle();
    }

    [Fact]
    public async Task Unbekannter_Transfer_ist_nicht_gefunden()
    {
        var kit = new RentTransferKit();

        var result = await kit.ResumeHandler().Handle(new ResumeRentTransfer(Guid.NewGuid()), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public void Fehlt_die_Kopie_der_Etappe_gelten_Ziel_Dossier_und_heute()
    {
        var kit = new RentTransferKit();
        var line = kit.Line(OrderA, TaskA, Guid.NewGuid());
        var move = new RentPositionMove(line.PositionId!.Value, Guid.NewGuid(), Guid.NewGuid(), 3);
        var created = new RentOrderTransfer(Guid.NewGuid(), 9_100, [move]);
        var target = Dossier(TargetId, TargetNumber, "Ziel");

        var reference = ResumeRentTransferHandler.Reference(line, move, created, TargetId, target, new Dictionary<Guid, RentTaskReference>(), new DateOnly(2026, 11, 20));

        reference.Should().Be(new RentLineReference(
            created.NewOrderId, move.NewTaskId, move.NewPositionId, 9_100, new DateOnly(2026, 11, 20), 3, TargetId, TargetNumber, Department, Branch, SchedulingDepartment, false));
    }

    [Fact]
    public async Task Ohne_Recht_zum_Ausfuehren_wird_abgelehnt()
    {
        var kit = new RentTransferKit { User = RentTestUsers.SignedIn(RentalPermissions.TransferView) };

        var result = await kit.ResumeHandler().Handle(new ResumeRentTransfer(Guid.NewGuid()), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Ohne_Recht_zum_Ansehen_wird_Fortsetzen_abgelehnt()
    {
        var kit = new RentTransferKit();
        kit.Line(OrderA, TaskA, Guid.NewGuid());
        var transfer = await PlanAsync(kit);
        kit.User = RentTestUsers.SignedIn(RentalPermissions.TransferEdit, RentalPermissions.OrderEdit, RentalPermissions.DossierEdit);

        var result = await kit.ResumeHandler().Handle(new ResumeRentTransfer(transfer.Id.Value), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        kit.TransferRequests.Should().BeEmpty();
    }

    private static async Task<RentTransfer> PlanAsync(RentTransferKit kit)
    {
        var planned = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);
        planned.IsSuccess.Should().BeTrue(string.Join(" ", planned.Errors.Select(e => e.Message)));
        return kit.TransferList.Single(transfer => transfer.Id.Value == planned.Value);
    }
}
