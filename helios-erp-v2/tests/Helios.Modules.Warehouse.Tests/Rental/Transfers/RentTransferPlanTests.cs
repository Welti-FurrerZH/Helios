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
            kit.Line(OrderA, TaskA, Guid.NewGuid());
        }

        var result = await kit.PlanHandler().Handle(new TransferRentItems(SourceId, TargetId), CancellationToken.None);

        RuleOf(result).Should().Be(RentTransferRules.TooManyPositionsRule);
        result.Errors[0].Message.Should().Contain("Auftrag 4711").And.Contain("201");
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
    [InlineData(123456L, "123.45.6.")]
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
