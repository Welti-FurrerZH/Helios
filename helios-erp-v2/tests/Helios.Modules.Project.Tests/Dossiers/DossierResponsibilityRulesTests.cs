using FluentAssertions;
using Helios.Modules.Project.Domain.Dossiers;

namespace Helios.Modules.Project.Tests.Dossiers;

/// <summary>R-03: wer Sachbearbeiter, Berater/Vermittler und Verkäufer sein darf.</summary>
public sealed class DossierResponsibilityRulesTests
{
    [Theory]
    // Rolle, Aussendienst, Vermittler, erlaubt
    [InlineData(DossierResponsibleRole.Responsible, false, false, true)]
    [InlineData(DossierResponsibleRole.Responsible, true, false, true)]
    [InlineData(DossierResponsibleRole.Responsible, false, true, false)]
    [InlineData(DossierResponsibleRole.Responsible, true, true, false)]
    [InlineData(DossierResponsibleRole.Consultant, false, false, false)]
    [InlineData(DossierResponsibleRole.Consultant, true, false, true)]
    [InlineData(DossierResponsibleRole.Consultant, false, true, true)]
    [InlineData(DossierResponsibleRole.Consultant, true, true, true)]
    [InlineData(DossierResponsibleRole.Sales, false, false, false)]
    [InlineData(DossierResponsibleRole.Sales, true, false, true)]
    [InlineData(DossierResponsibleRole.Sales, false, true, false)]
    [InlineData(DossierResponsibleRole.Sales, true, true, false)]
    public void Kennzeichen_bestimmen_die_Rolle(DossierResponsibleRole role, bool fieldStaff, bool middleman, bool allowed)
    {
        DossierResponsibilityRules.IsEligible(role, fieldStaff, middleman).Should().Be(allowed);
        var problem = DossierResponsibilityRules.CheckRole(role, new DossierResponsibleCandidate(Guid.NewGuid(), fieldStaff, middleman, IsSelectable: true));
        (problem is null).Should().Be(allowed);
        if (!allowed)
        {
            problem!.Rule.Should().Be(DossierResponsibilityRules.RoleNotAllowedRule);
            problem.Message.Should().StartWith(DossierResponsibilityRules.Label(role));
        }
    }

    [Fact]
    public void Ein_unbekannter_Benutzer_wird_als_solcher_gemeldet()
    {
        var problem = DossierResponsibilityRules.CheckRole(DossierResponsibleRole.Sales, null);

        problem!.Rule.Should().Be(DossierResponsibilityRules.UserUnknownRule);
        problem.Message.Should().StartWith("Verkäufer");
    }

    [Fact]
    public void Ein_gesperrter_Benutzer_steht_nicht_zur_Auswahl()
    {
        var problem = DossierResponsibilityRules.CheckRole(
            DossierResponsibleRole.Responsible,
            new DossierResponsibleCandidate(Guid.NewGuid(), IsFieldStaff: false, IsMiddleman: false, IsSelectable: false));

        problem!.Rule.Should().Be(DossierResponsibilityRules.UserNotSelectableRule);
    }

    [Fact]
    public void Check_meldet_jeden_Verstoss_in_der_Reihenfolge_der_Maske()
    {
        var middleman = new DossierResponsibleCandidate(Guid.NewGuid(), IsFieldStaff: false, IsMiddleman: true, IsSelectable: true);
        var fieldStaff = new DossierResponsibleCandidate(Guid.NewGuid(), IsFieldStaff: true, IsMiddleman: false, IsSelectable: true);

        DossierResponsibilityRules.Check(fieldStaff, middleman, fieldStaff).Should().BeEmpty();

        var problems = DossierResponsibilityRules.Check(middleman, null, middleman);

        problems.Select(problem => problem.Role).Should().Equal(
            DossierResponsibleRole.Responsible, DossierResponsibleRole.Consultant, DossierResponsibleRole.Sales);
    }
}
