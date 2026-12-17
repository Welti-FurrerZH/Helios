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
/// Plan des Transfers (Schritt 1, R-63; Paket MT): nur offene Positionen, je Quellauftrag mit solchen ein
/// Schritt, kein fremder Schreibaufruf; die Fehler des Originals (F-13) sind berichtigt.
/// </summary>
public sealed class RentTransferPlanTests
{
    [Fact]
    public async Task Plant_je_Quellauftrag_mit_offenen_Mietpositionen_einen_Schritt_ohne_fremden_Schreibaufruf()
    {
        var kit = new RentTransferKit();
        var p1 = Guid.NewGuid();
        var p6 = Guid.NewGuid();
        var checklist = Guid.NewGuid();
        var open = kit.Line(OrderA, TaskA, p1);
        kit.Line(OrderA, TaskA, Guid.NewGuid(), delivered: 3m, returned: 3m);                     // Saldo 0
        kit.Line(OrderA, TaskA, Guid.NewGuid()).Close(RentCloseReason.Manual, Now);              // geschlossen
        kit.Line(OrderA, TaskA, Guid.NewGuid(), warehouseRent: true);                            // Lagermiete
        kit.Line(OrderA, TaskA, null);                                                           // ohne Auftragsposition
        kit.Line(OrderA, TaskA, Guid.NewGuid(), account: kit.Account(CustomerId, RentAccountKind.CustomerStorage));
        kit.Line(OrderA, TaskA, Guid.NewGuid(), positionDeleted: true);                          // Auftragsposition gelöscht
        var second = kit.Line(OrderB, TaskB, p6, orderNumber: 4712);
        var orderC = Guid.NewGuid();
        kit.OrdersOfDossier[SourceId].Add(orderC);
        kit.Line(orderC, Guid.NewGuid(), Guid.NewGuid(), delivered: 2m, returned: 2m, orderNumber: 4713);
        kit.Checklists.Add(new RentOrderChecklist(OrderA, Guid.NewGuid(), Guid.NewGuid()));
        kit.Checklists.Add(new RentOrderChecklist(OrderA, SourceId, checklist));

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(string.Join(" ", result.Errors.Select(e => e.Message)));
        var transfer = kit.TransferList.Should().ContainSingle().Subject;
        result.Value.Should().Be(transfer.Id.Value);
        transfer.State.Should().Be(RentTransferState.Pending);
        transfer.Steps.Should().HaveCount(2, "Auftrag C hat nur zurückgegebene Positionen und erhält keinen neuen Auftrag (F-13)");
        transfer.Steps[0].SourceOrderId.Should().Be(OrderA);
        transfer.Steps[0].LineIds.Should().Equal(open.Id);
        transfer.Steps[0].PositionIds.Should().Equal(p1);
        transfer.Steps[0].ChecklistId.Should().Be(checklist, "die Checkliste der Verknüpfung mit der Quelle (R-67)");
        transfer.Steps[1].SourceOrderId.Should().Be(OrderB);
        transfer.Steps[1].LineIds.Should().Equal(second.Id);
        transfer.Steps[1].ChecklistId.Should().BeNull();
        transfer.Steps.Select(step => step.NewOrderId).Should().OnlyHaveUniqueItems().And.NotContain(Guid.Empty);
        await kit.Orders.DidNotReceiveWithAnyArgs().TransferOrderAsync(default!, default);
        await kit.DossierDirectory.DidNotReceiveWithAnyArgs().EnsureOrderLinkAsync(default, default, default, default);
    }

    [Fact]
    public async Task Anderer_Bereich_wird_mit_Meldung_abgelehnt_statt_0_Artikel()
    {
        var kit = new RentTransferKit();
        kit.Dossiers[TargetId] = Dossier(TargetId, TargetNumber, "Fremd", department: OtherDepartment);
        kit.Line(OrderA, TaskA, Guid.NewGuid());

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);

        RuleOf(result).Should().Be(RentalErrors.TransferDepartmentMismatchRule);
        result.Errors[0].Message.Should().Be("Quelle und Ziel gehören zu verschiedenen Bereichen.");
        kit.TransferList.Should().BeEmpty();
    }

    [Theory]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public async Task Ein_nicht_offenes_inaktives_oder_gesperrtes_Ziel_wird_abgelehnt(bool isOpen, bool isActive, bool isLocked)
    {
        var kit = new RentTransferKit();
        kit.Dossiers[TargetId] = Dossier(TargetId, TargetNumber, "Ziel", isOpen: isOpen, isActive: isActive, isLocked: isLocked);
        kit.Line(OrderA, TaskA, Guid.NewGuid());

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);

        RuleOf(result).Should().Be(RentalErrors.TransferTargetLockedRule);
    }

    [Fact]
    public async Task Eine_gesperrte_Quelle_ist_erlaubt()
    {
        var kit = new RentTransferKit();
        kit.Dossiers[SourceId] = Dossier(SourceId, SourceNumber, "Quelle", isOpen: false, isLocked: true);
        kit.Line(OrderA, TaskA, Guid.NewGuid());

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Ziel_gleich_Quelle_wird_abgelehnt()
    {
        var kit = new RentTransferKit();

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, SourceId), CancellationToken.None);

        RuleOf(result).Should().Be(RentalErrors.TransferSameDossierRule);
    }

    [Fact]
    public async Task Ohne_offene_Mietposition_entsteht_kein_Transfer()
    {
        var kit = new RentTransferKit();
        kit.Line(OrderA, TaskA, Guid.NewGuid(), delivered: 4m, returned: 4m);

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);

        RuleOf(result).Should().Be(RentalErrors.TransferNothingOpenRule);
        kit.TransferList.Should().BeEmpty();
    }

    [Fact]
    public async Task Unbekanntes_Ziel_ist_nicht_gefunden()
    {
        var kit = new RentTransferKit();

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, Guid.NewGuid()), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Ohne_Recht_auf_Auftrag_oder_Dossier_wird_abgelehnt()
    {
        var kit = new RentTransferKit { User = RentTestUsers.SignedIn(RentalPermissions.TransferView, RentalPermissions.TransferEdit, RentalPermissions.OrderEdit) };

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task Ohne_Auftrag_meldet_der_Befehl_den_fehlenden_Port()
    {
        var kit = new RentTransferKit();
        kit.Orders.IsAvailable.Returns(false);

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);

        RuleOf(result).Should().Be($"integration.{UnavailableRentOrderDirectory.PortName}.unavailable");
    }

    [Fact]
    public async Task Mehr_Positionen_als_ein_Schritt_umziehen_kann_werden_vor_dem_Plan_abgelehnt()
    {
        var kit = new RentTransferKit();
        for (var i = 0; i <= RentTransferRules.MaxPositionsPerOrder; i++)
        {
            kit.Line(OrderA, TaskA, Guid.NewGuid(), orderNumber: 30_000_001);
        }

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);

        RuleOf(result).Should().Be(RentTransferRules.TooManyPositionsRule);
        result.Errors[0].Message.Should().Be("Auftrag 300-00001 hat 201 offene Mietpositionen; ein Transfer zieht je Auftrag höchstens 200 um.");
    }

    [Theory]
    [InlineData(0, "")]
    [InlineData(4711, "0-04711")]
    [InlineData(30_000_001, "300-00001")]
    public void Auftragsnummer_wie_in_der_Oberflaeche(int number, string expected)
    {
        RentTransferRules.OrderNumber(number).Should().Be(expected);
    }

    [Fact]
    public async Task Ohne_Recht_zum_Ansehen_wird_der_Plan_abgelehnt_bevor_er_gespeichert_ist()
    {
        var kit = new RentTransferKit { User = RentTestUsers.SignedIn(RentalPermissions.TransferEdit, RentalPermissions.OrderEdit, RentalPermissions.DossierEdit) };
        kit.Line(OrderA, TaskA, Guid.NewGuid());

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>()
            .Which.Message.Should().Contain(RentalPermissions.TransferView, "die Antwort zeigt den Stand des Transfers (GET verlangt das Recht ebenfalls)");
        kit.TransferList.Should().BeEmpty();
    }

    [Fact]
    public async Task Eine_Mietposition_deren_Auftragsposition_zu_einem_anderen_Auftrag_gehoert_zieht_nicht_um()
    {
        var kit = new RentTransferKit();
        var kept = kit.Line(OrderA, TaskA, Guid.NewGuid());
        var foreignPosition = Guid.NewGuid();
        kit.Line(OrderA, TaskA, foreignPosition);
        kit.Positions[foreignPosition] = kit.Positions[foreignPosition] with { OrderId = Guid.NewGuid() };

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var step = kit.TransferList.Single().Steps.Should().ContainSingle().Subject;
        step.LineIds.Should().Equal(new[] { kept.Id }, "TransferRentalOrder fände die fremde Position im Quellauftrag nicht (PositionNotFound)");
        step.PositionIds.Should().NotContain(foreignPosition);
    }

    [Fact]
    public async Task Lief_der_Auftrag_schon_und_scheiterte_die_eigene_Speicherung_wird_fortgesetzt_statt_ersetzt()
    {
        // Fall 1a des Nachprüfers: 2a hat den neuen Auftrag gespeichert (die Quellpositionen sind gelöscht), die
        // Speicherung von «Fortsetzen» danach scheiterte; gespeichert blieb «Pending» mit dem Schritt «Open».
        var kit = new RentTransferKit();
        var line = kit.Line(OrderA, TaskA, Guid.NewGuid());
        kit.OrdersOfDossier[SourceId] = [OrderA];
        await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);
        var transfer = kit.TransferList.Single();
        var step = transfer.Steps.Single();
        (await kit.Orders.TransferOrderAsync(new RentOrderTransferRequest(step.NewOrderId, OrderA, TargetId, step.PositionIds), CancellationToken.None))
            .IsSuccess.Should().BeTrue();
        kit.Clock.UtcNow = Now.AddHours(1);
        var otherTarget = Guid.NewGuid();
        kit.Dossiers[otherTarget] = Dossier(otherTarget, 2_026_010_003, "Anderes Ziel");

        var other = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, otherTarget), CancellationToken.None);
        var same = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);
        var resumed = await kit.ResumeHandler().Handle(new ResumeRentTransfer(transfer.Id.Value), CancellationToken.None);

        RuleOf(other).Should().Be(RentTransferRules.UnfinishedRule, "der neue Auftrag besteht, auch wenn der Schritt noch «Open» ist");
        same.Value.Should().Be(transfer.Id.Value);
        transfer.IsDeleted.Should().BeFalse("sonst ginge die Id des neuen Auftrags verloren");
        resumed.Value.State.Should().Be(RentTransferState.Completed);
        line.OrderId.Should().Be(step.NewOrderId);
        kit.TransferRequests.Should().HaveCount(2).And.OnlyContain(request => request.NewOrderId == step.NewOrderId);
    }

    [Fact]
    public async Task Ist_der_neue_Auftrag_inzwischen_geloescht_wird_der_Transfer_ersetzt_statt_die_Quelle_zu_sperren()
    {
        // Fall 1b des Nachprüfers: Schritt «OrderCreated» (2b gescheitert), danach wurde der neue Auftrag gelöscht.
        var kit = new RentTransferKit();
        kit.Line(OrderA, TaskA, Guid.NewGuid());
        var remaining = kit.Line(OrderB, TaskB, Guid.NewGuid(), orderNumber: 4712);
        await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);
        var old = kit.TransferList.Single();
        kit.LinkFailure = new BusinessRuleError("Keine Berechtigung für das Dossier.");
        (await kit.ResumeHandler().Handle(new ResumeRentTransfer(old.Id.Value), CancellationToken.None)).IsFailed.Should().BeTrue();
        old.Steps[0].State.Should().Be(RentTransferStepState.OrderCreated);
        kit.DeleteOrder(old.Steps[0].NewOrderId);
        kit.LinkFailure = null;
        var otherTarget = Guid.NewGuid();
        kit.Dossiers[otherTarget] = Dossier(otherTarget, 2_026_010_003, "Anderes Ziel");

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, otherTarget), CancellationToken.None);

        result.IsSuccess.Should().BeTrue(string.Join(" ", result.Errors.Select(e => e.Message)));
        old.IsDeleted.Should().BeTrue("ersetzt (Soft Delete)");
        var replacement = kit.TransferList.Single(t => t.Id.Value == result.Value);
        replacement.TargetDossierId.Should().Be(otherTarget);
        replacement.Steps.Should().ContainSingle().Which.LineIds.Should().Equal(new[] { remaining.Id }, "die Position von Auftrag A steht auf einer gelöschten Auftragsposition");
    }

    [Fact]
    public async Task Pending_mit_erledigtem_Schritt_lehnt_ein_anderes_Ziel_ab_solange_er_in_Arbeit_ist_danach_wird_er_ersetzt()
    {
        var kit = new RentTransferKit();
        var moved = kit.Line(OrderA, TaskA, Guid.NewGuid());
        var remaining = kit.Line(OrderB, TaskB, Guid.NewGuid(), orderNumber: 4712);
        await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);
        var old = kit.TransferList.Single();
        (await kit.ResumeHandler().Handle(new ResumeRentTransfer(old.Id.Value), CancellationToken.None)).Value.State.Should().Be(RentTransferState.Pending);
        var otherTarget = Guid.NewGuid();
        kit.Dossiers[otherTarget] = Dossier(otherTarget, 2_026_010_003, "Anderes Ziel");

        var running = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, otherTarget), CancellationToken.None);
        kit.Clock.UtcNow = Now + RentTransferRules.RunningGrace;
        var later = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, otherTarget), CancellationToken.None);

        RuleOf(running).Should().Be(RentTransferRules.UnfinishedRule);
        running.Errors[0].Message.Should().Contain("202.60.10.002");
        later.IsSuccess.Should().BeTrue(string.Join(" ", later.Errors.Select(e => e.Message)));
        old.IsDeleted.Should().BeTrue();
        kit.TransferList.Single(t => t.Id.Value == later.Value).Steps.Should().ContainSingle().Which.LineIds.Should().Equal(remaining.Id);
        moved.OrderId.Should().Be(old.Steps[0].NewOrderId, "der erledigte Schritt bleibt gültig");
    }

    [Fact]
    public async Task Pending_ohne_angefangenen_Schritt_lehnt_ein_anderes_Ziel_ab_solange_er_in_Arbeit_ist_danach_wird_er_ersetzt()
    {
        var kit = new RentTransferKit();
        kit.Line(OrderA, TaskA, Guid.NewGuid());
        await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);
        var old = kit.TransferList.Single();
        var otherTarget = Guid.NewGuid();
        kit.Dossiers[otherTarget] = Dossier(otherTarget, 2_026_010_003, "Anderes Ziel");

        kit.Clock.UtcNow = Now + RentTransferRules.RunningGrace - TimeSpan.FromSeconds(1);
        var running = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, otherTarget), CancellationToken.None);
        kit.Clock.UtcNow = Now + RentTransferRules.RunningGrace;
        var later = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, otherTarget), CancellationToken.None);

        RuleOf(running).Should().Be(RentTransferRules.UnfinishedRule, "ein Aufruf von «Fortsetzen» kann gerade laufen");
        later.IsSuccess.Should().BeTrue();
        old.IsDeleted.Should().BeTrue("ersetzt (Soft Delete)");
        kit.TransferList.Single(t => t.Id.Value == later.Value).TargetDossierId.Should().Be(otherTarget);
        await kit.Orders.DidNotReceiveWithAnyArgs().TransferOrderAsync(default!, default);
    }

    [Fact]
    public async Task Ein_liegen_gebliebener_Plan_zum_selben_Ziel_wird_mit_dem_heutigen_Stand_neu_geplant()
    {
        var kit = new RentTransferKit();
        var first = kit.Line(OrderA, TaskA, Guid.NewGuid());
        await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);
        var old = kit.TransferList.Single();
        var later = kit.Line(OrderB, TaskB, Guid.NewGuid(), orderNumber: 4712);
        kit.Clock.UtcNow = Now.AddDays(1);

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);

        result.Value.Should().NotBe(old.Id.Value);
        old.IsDeleted.Should().BeTrue();
        kit.TransferList.Single(t => t.Id.Value == result.Value).Steps.SelectMany(step => step.LineIds).Should().Equal(first.Id, later.Id);
    }

    [Fact]
    public async Task Ein_angefangener_Transfer_zum_selben_Ziel_wird_fortgesetzt_statt_neu_geplant()
    {
        var kit = new RentTransferKit();
        kit.Line(OrderA, TaskA, Guid.NewGuid());
        var first = (await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None)).Value;

        var again = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);

        again.Value.Should().Be(first);
        kit.TransferList.Should().ContainSingle();
    }

    [Fact]
    public async Task Ein_Transfer_mit_neuem_Auftrag_ohne_umgehaengte_Positionen_sperrt_ein_anderes_Ziel()
    {
        var kit = new RentTransferKit();
        kit.Line(OrderA, TaskA, Guid.NewGuid());
        await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);
        kit.LinkFailure = new BusinessRuleError("Das Dossier ist gesperrt.");
        var transfer = kit.TransferList.Single();
        await kit.ResumeHandler().Handle(new ResumeRentTransfer(transfer.Id.Value), CancellationToken.None);
        var otherTarget = Guid.NewGuid();
        kit.Dossiers[otherTarget] = Dossier(otherTarget, 2_026_010_003, "Anderes Ziel");

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, otherTarget), CancellationToken.None);

        RuleOf(result).Should().Be(RentTransferRules.UnfinishedRule);
        result.Errors[0].Message.Should().Contain("202.60.10.002");
        transfer.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Ein_unterbrochener_Transfer_ohne_offenen_neuen_Auftrag_wird_ersetzt()
    {
        var kit = new RentTransferKit();
        kit.Line(OrderA, TaskA, Guid.NewGuid());
        await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);
        kit.TransferFailure = new BusinessRuleError("Das Ziel-Dossier ist gesperrt.");
        var old = kit.TransferList.Single();
        await kit.ResumeHandler().Handle(new ResumeRentTransfer(old.Id.Value), CancellationToken.None);
        old.State.Should().Be(RentTransferState.Interrupted);

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().NotBe(old.Id.Value);
        old.IsDeleted.Should().BeTrue("ersetzt (Soft Delete)");
        kit.TransferList.Where(t => !t.IsDeleted).Should().ContainSingle();
    }

    [Fact]
    public void Gesperrtes_Ziel_ist_nicht_offen_inaktiv_oder_gesperrt()
    {
        RentTransferRules.IsLockedTarget(Dossier(TargetId, 1, "x")).Should().BeFalse();
        RentTransferRules.IsLockedTarget(Dossier(TargetId, 1, "x", isOpen: false)).Should().BeTrue();
        RentTransferRules.IsLockedTarget(Dossier(TargetId, 1, "x", isActive: false)).Should().BeTrue();
        RentTransferRules.IsLockedTarget(Dossier(TargetId, 1, "x", isLocked: true)).Should().BeTrue();
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData(0L, "")]
    [InlineData(12345L, "12345")]
    [InlineData(2_026_010_001L, "202.60.10.001")]
    [InlineData(123456L, "123.45.6")]
    [InlineData(2_026_303L, "202.63.03")]
    [InlineData(2_261_104_003L, "226.11.04.003")]
    [InlineData(20_263_031_234L, "202.63.03.1234")]
    public void Dossiernummer_wie_in_der_Oberflaeche(long? number, string expected)
    {
        RentTransferRules.DossierNumber(number).Should().Be(expected);
    }

    [Fact]
    public void Meldung_am_Ende_wie_im_Original()
    {
        RentTransferRules.CompletedMessage(3, SourceNumber, TargetNumber)
            .Should().Be("3 Artikel wurden von Dossier: 202.60.10.001 nach Dossier: 202.60.10.002 transferiert.");
    }
}
