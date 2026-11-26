using FluentAssertions;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Order.Tests.Domain;

public sealed class OrderTaskRowTests
{
    private static readonly OrderTaskId Task = OrderTaskId.New();

    private static OrderTaskAssignmentData Employee() => new()
    {
        ResourceKind = OrderResourceKinds.Employee,
        ResourceId = Guid.NewGuid(),
        DateFrom = new DateOnly(2026, 12, 1),
        DateTo = new DateOnly(2026, 12, 1),
    };

    [Fact]
    public void Adresse_ist_eine_Abschrift_mit_Reihenfolge()
    {
        var address = OrderTaskAddress.Create(
            OrderTaskAddressId.New(),
            Task,
            2,
            new OrderTaskAddressData
            {
                Kind = OrderTaskAddressKinds.Unloading,
                Name = "  Muster ",
                City = "Zürich",
                CountryId = Guid.Empty,
                Remarks = "Lift defekt\r\nSchlüssel beim Hauswart",
            });

        address.SortOrder.Should().Be(2);
        address.Kind.Should().Be(2);
        address.Name.Should().Be("Muster");
        address.CountryId.Should().BeNull();
        address.Remarks.Should().Be("Lift defekt\nSchlüssel beim Hauswart", "die Bemerkung ist reiner Text");
        address.PrintOnMaterialSlip.Should().BeFalse();

        address.ChangeSortOrder(1);
        address.SortOrder.Should().Be(1);
    }

    [Fact]
    public void Adresse_lehnt_zu_lange_Texte_ab()
    {
        var act = () => OrderTaskAddress.Create(OrderTaskAddressId.New(), Task, 1, new OrderTaskAddressData { City = new string('x', 201) });

        act.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.address.text_too_long");
    }

    [Fact]
    public void Bedarf_braucht_Faehigkeit_oder_Bewilligung()
    {
        var neither = () => OrderTaskRequirement.Create(OrderTaskRequirementId.New(), Task, new OrderTaskRequirementData { FunctionId = Guid.Empty });
        var license = OrderTaskRequirement.Create(OrderTaskRequirementId.New(), Task, new OrderTaskRequirementData { LicenseTypeNumber = 3, Quantity = 2m });
        var function = OrderTaskRequirement.Create(OrderTaskRequirementId.New(), Task, new OrderTaskRequirementData { FunctionId = Guid.NewGuid() });

        neither.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.requirement.function_or_license_required");
        license.FunctionId.Should().BeNull();
        license.Quantity.Should().Be(2m);
        function.Quantity.Should().Be(1m);
    }

    [Fact]
    public void Zuteilung_Datum_bis_nie_vor_Datum_von()
    {
        var assignment = OrderTaskAssignment.Create(
            OrderTaskAssignmentId.New(),
            Task,
            Employee() with { DateFrom = new DateOnly(2026, 12, 3), DateTo = new DateOnly(2026, 12, 1) });

        assignment.DateTo.Should().Be(new DateOnly(2026, 12, 3), "R-41 setzt «Datum bis» auf «Datum von»");
        assignment.IsWish.Should().BeTrue("der Dialog legt Wunsch-Zuteilungen an");
        assignment.IsScheduled.Should().BeFalse();

        assignment.MoveTo(new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 9));
        assignment.DateFrom.Should().Be(new DateOnly(2026, 12, 10));
        assignment.DateTo.Should().Be(new DateOnly(2026, 12, 10));
    }

    [Fact]
    public void Zuteilung_verlangt_Art_und_Ressource()
    {
        var kind = () => OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), Task, Employee() with { ResourceKind = 5 });
        var resource = () => OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), Task, Employee() with { ResourceId = Guid.Empty });

        kind.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.assignment.resource_kind_invalid");
        resource.Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.assignment.resource_required");
    }

    [Fact]
    public void Disponieren_einer_Zuteilung_behaelt_einen_hoeheren_Stand()
    {
        var assignment = OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), Task, Employee() with { ScheduleState = 2 });

        assignment.MarkScheduled(isLeader: true, smsStatus: 1);

        assignment.ScheduleState.Should().Be(2);
        assignment.IsProtected.Should().BeTrue();
        assignment.IsLeader.Should().BeTrue();
        assignment.SmsStatus.Should().Be(1);
    }

    [Fact]
    public void Zuteilung_aendert_die_Faehigkeit_und_die_Agentur_Bestellung()
    {
        var assignment = OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), Task, Employee());
        var function = Guid.NewGuid();
        var agencyOrder = Guid.NewGuid();

        assignment.ChangeFunction(function);
        assignment.LinkAgencyOrder(agencyOrder);
        assignment.FunctionId.Should().Be(function);
        assignment.AgencyOrderId.Should().Be(agencyOrder);

        assignment.ChangeFunction(Guid.Empty);
        assignment.LinkAgencyOrder(null);
        assignment.FunctionId.Should().BeNull();
        assignment.AgencyOrderId.Should().BeNull();
    }

    [Fact]
    public void Zuteilung_kann_nicht_ihr_eigener_Ersatz_sein()
    {
        var assignment = OrderTaskAssignment.Create(OrderTaskAssignmentId.New(), Task, Employee());

        assignment.Invoking(a => a.Update(a.ToData() with { AlternateAssignmentId = a.Id }))
            .Should().Throw<BusinessRuleViolationException>().Which.Rule.Should().Be("order.assignment.alternate_invalid");
    }
}
