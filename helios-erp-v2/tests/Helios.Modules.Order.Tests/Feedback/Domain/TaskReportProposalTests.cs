using FluentAssertions;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Tests.Feedback.Domain;

/// <summary>Vorschlag der Ist-Zeilen aus den Zuteilungen (Entwurf Rückmeldung RF-25, 4.6).</summary>
public sealed class TaskReportProposalTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Vorschlag_nur_fuer_Zuteilungen_ohne_Ist_Zeile()
    {
        var task = FeedbackTestData.Task();
        var report = FeedbackTestData.Report(task);
        var anna = FeedbackTestData.Assignment(task.Id, OrderResourceKinds.Employee, FeedbackTestData.Anna);
        var beat = FeedbackTestData.Assignment(task.Id, OrderResourceKinds.Employee, FeedbackTestData.Beat);
        report.ApplyResources(
            [FeedbackTestData.Row(OrderResourceKinds.Employee, FeedbackTestData.Anna, hours: 8m) with { AssignmentId = anna.Id }],
            FeedbackOrigins.Screen);

        var proposals = TaskReportProposal.Build([anna, beat], report.Resources);

        var proposal = proposals.Should().ContainSingle().Subject;
        proposal.AssignmentId.Should().Be(beat.Id);
        proposal.ResourceKind.Should().Be(OrderResourceKinds.Employee);
        proposal.ResourceId.Should().Be(FeedbackTestData.Beat);
        proposal.FunctionId.Should().Be(FeedbackTestData.Function);
        proposal.DateFrom.Should().Be(FeedbackTestData.Day);
        proposal.DateTo.Should().Be(FeedbackTestData.Day);
    }

    [Fact]
    public void Die_Zeit_des_Vorschlags_ist_die_Depot_Zeit_der_Zuteilung()
    {
        var task = FeedbackTestData.Task();
        var anna = FeedbackTestData.Assignment(task.Id, OrderResourceKinds.Employee, FeedbackTestData.Anna);

        var proposal = TaskReportProposal.Build([anna], []).Single();

        proposal.TimeFrom.Should().Be(new TimeOnly(6, 30));
        proposal.TimeTo.Should().Be(new TimeOnly(17, 0));
    }

    /// <summary>
    /// Berichtigt F-Rm-07: Das Original lässt je Etappe und Ressourcennummer eine Zeile, ohne
    /// Rücksicht auf die Art; Mitarbeiter 12 und Fahrzeug 12 verdrängen sich.
    /// </summary>
    [Fact]
    public void Mitarbeiter_12_und_Fahrzeug_12_in_derselben_Etappe_bleiben_beide()
    {
        var task = FeedbackTestData.Task();
        var employee = FeedbackTestData.Assignment(task.Id, OrderResourceKinds.Employee, FeedbackTestData.Twelve);
        var vehicle = FeedbackTestData.Assignment(task.Id, OrderResourceKinds.Vehicle, FeedbackTestData.Twelve);

        var proposals = TaskReportProposal.Build([employee, vehicle], []);

        proposals.Select(proposal => (proposal.ResourceKind, proposal.ResourceId)).Should().Equal(
            (OrderResourceKinds.Employee, FeedbackTestData.Twelve),
            (OrderResourceKinds.Vehicle, FeedbackTestData.Twelve));
    }

    /// <summary>F-Rm-07, zweite Hälfte: Die Ist-Zeile des Mitarbeiters 12 verdeckt das Fahrzeug 12 nicht.</summary>
    [Fact]
    public void Eine_Ist_Zeile_deckt_nur_die_Ressource_derselben_Art()
    {
        var task = FeedbackTestData.Task();
        var report = FeedbackTestData.Report(task);
        var employee = FeedbackTestData.Assignment(task.Id, OrderResourceKinds.Employee, FeedbackTestData.Twelve);
        var vehicle = FeedbackTestData.Assignment(task.Id, OrderResourceKinds.Vehicle, FeedbackTestData.Twelve);
        report.ApplyResources([FeedbackTestData.Row(OrderResourceKinds.Employee, FeedbackTestData.Twelve, hours: 8m)], FeedbackOrigins.Screen);

        var proposals = TaskReportProposal.Build([employee, vehicle], report.Resources);

        proposals.Should().ContainSingle().Which.ResourceKind.Should().Be(OrderResourceKinds.Vehicle);
    }

    [Fact]
    public void Eine_geloeschte_Zuteilung_fehlt_im_Vorschlag()
    {
        var task = FeedbackTestData.Task();
        var anna = FeedbackTestData.Assignment(task.Id, OrderResourceKinds.Employee, FeedbackTestData.Anna);
        var deleted = FeedbackTestData.Assignment(task.Id, OrderResourceKinds.Employee, FeedbackTestData.Beat);
        deleted.MarkDeleted(Now, "test");

        var proposals = TaskReportProposal.Build([deleted, anna], []);

        proposals.Should().ContainSingle().Which.ResourceId.Should().Be(FeedbackTestData.Anna);
    }

    [Fact]
    public void Je_Ressource_bleibt_ein_Vorschlag_und_eine_Zeile_ohne_Verweis_deckt_ueber_die_Ressource()
    {
        var task = FeedbackTestData.Task();
        var report = FeedbackTestData.Report(task);
        var firstDay = FeedbackTestData.Assignment(task.Id, OrderResourceKinds.Employee, FeedbackTestData.Anna);
        var secondDay = FeedbackTestData.Assignment(task.Id, OrderResourceKinds.Employee, FeedbackTestData.Anna, FeedbackTestData.Day.AddDays(1));
        var truck = FeedbackTestData.Assignment(task.Id, OrderResourceKinds.Vehicle, FeedbackTestData.Truck);

        TaskReportProposal.Build([firstDay, secondDay, truck], [])
            .Select(proposal => proposal.AssignmentId).Should().Equal(firstDay.Id, truck.Id);

        // Von Hand erfasste Zeile ohne Verweis auf eine Zuteilung: verglichen wird Art + Ressource.
        report.ApplyResources([FeedbackTestData.Row(OrderResourceKinds.Vehicle, FeedbackTestData.Truck, kilometres: 40m)], FeedbackOrigins.Screen);
        TaskReportProposal.Build([firstDay, truck], report.Resources)
            .Should().ContainSingle().Which.AssignmentId.Should().Be(firstDay.Id);
    }

    /// <summary>
    /// Berichtigt F-Rm-08: Das Original reserviert schon beim Laden Schlüssel und zählt die Zähler
    /// hoch. Der Vorschlag ist ein reiner Wert ohne eigene Id und ändert weder Zuteilung noch Rückmeldung.
    /// </summary>
    [Fact]
    public void Der_Vorschlag_aendert_nichts_und_traegt_keine_eigene_Id()
    {
        var task = FeedbackTestData.Task();
        var report = FeedbackTestData.Report(task);
        var anna = FeedbackTestData.Assignment(task.Id, OrderResourceKinds.Employee, FeedbackTestData.Anna);

        var first = TaskReportProposal.Build([anna], report.Resources);
        var second = TaskReportProposal.Build([anna], report.Resources);

        second.Should().Equal(first, "gleiche Eingabe, gleiches Ergebnis");
        report.Resources.Should().BeEmpty();
        report.Revision.Should().Be(0);
        typeof(ProposedResource).GetProperty("Id").Should().BeNull();
    }
}
