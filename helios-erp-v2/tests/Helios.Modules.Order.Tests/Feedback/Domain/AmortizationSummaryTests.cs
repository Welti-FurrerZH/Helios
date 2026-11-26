using FluentAssertions;
using Helios.Modules.Order.Domain.Feedback;

namespace Helios.Modules.Order.Tests.Feedback.Domain;

/// <summary>Summen des Drucks «Amortisation Packmaterial» (Entwurf Rückmeldung RF-11, 4.6).</summary>
public sealed class AmortizationSummaryTests
{
    private static readonly Guid Dossier = Guid.Parse("0193a5c0-0000-7000-8000-0000000000d1");
    private static readonly Guid OtherDossier = Guid.Parse("0193a5c0-0000-7000-8000-0000000000d2");
    private static readonly Guid Order = Guid.Parse("0193a5c0-0000-7000-8000-0000000000a1");
    private static readonly Guid OtherOrder = Guid.Parse("0193a5c0-0000-7000-8000-0000000000a2");
    private static readonly Guid TaskOne = Guid.Parse("0193a5c0-0000-7000-8000-0000000000e1");
    private static readonly Guid TaskTwo = Guid.Parse("0193a5c0-0000-7000-8000-0000000000e2");
    private static readonly Guid TaskThree = Guid.Parse("0193a5c0-0000-7000-8000-0000000000e3");
    private static readonly Guid SchedulingDepartment = Guid.Parse("0193a5c0-0000-7000-8000-0000000000b1");

    /// <summary>Zwei Etappen eines Auftrags, Arten 1 und 3.</summary>
    private static AmortizationLine[] TwoTasks() =>
    [
        Line(TaskTwo, 2, 3, "M-200", "Wolldecke", 4m, 1.25m),      // 5.00
        Line(TaskOne, 1, 1, "V-110", "Karton gross", 1.5m, 2.35m), // 3.53 (kaufmännisch aus 3.525)
        Line(TaskOne, 1, 1, "V-100", "Karton", 10m, 3.33m),        // 33.30
        Line(TaskOne, 1, 3, "M-100", "Kleiderbox", 3m, 4.10m),     // 12.30
        Line(TaskTwo, 2, 1, "V-100", "Karton", 2.5m, 4.10m),       // 10.25
    ];

    [Fact]
    public void Summen_je_Dossier_Auftrag_Etappe_und_Art_mit_75_Prozent_je_Stufe_gerundet()
    {
        var totals = AmortizationSummary.Build(TwoTasks(), 75m);

        totals.LineCount.Should().Be(5);
        totals.Sum.Should().Be(new AmortizationSum(64.38m, 75m, 48.29m), "48.285 wird kaufmännisch 48.29");

        var dossier = totals.Dossiers.Should().ContainSingle().Subject;
        dossier.DossierId.Should().Be(Dossier);
        dossier.Sum.Should().Be(new AmortizationSum(64.38m, 75m, 48.29m));

        var order = dossier.Orders.Should().ContainSingle().Subject;
        order.OrderNumber.Should().Be(300_001);
        order.Sum.Should().Be(new AmortizationSum(64.38m, 75m, 48.29m));

        order.Tasks.Select(task => task.TaskNumber).Should().Equal(1, 2);
        var first = order.Tasks[0];
        first.TaskId.Should().Be(TaskOne);
        first.SchedulingDepartmentId.Should().Be(SchedulingDepartment);
        first.Sum.Should().Be(new AmortizationSum(49.13m, 75m, 36.85m), "36.8475 wird 36.85");

        first.Types.Select(type => type.Label).Should().Equal("Verkauf", "Miete");
        first.Types[0].IsSale.Should().BeTrue();
        first.Types[0].Sum.Should().Be(new AmortizationSum(36.83m, 75m, 27.62m), "27.6225 wird 27.62");
        first.Types[0].Lines.Select(line => line.Line.ItemName).Should().Equal("Karton", "Karton gross");
        first.Types[0].Lines.Select(line => line.Amount).Should().Equal(33.30m, 3.53m);
        first.Types[1].Sum.Should().Be(new AmortizationSum(12.30m, 75m, 9.23m), "9.225 wird 9.23");

        var second = order.Tasks[1];
        second.Sum.Should().Be(new AmortizationSum(15.25m, 75m, 11.44m), "11.4375 wird 11.44");
        second.Types[0].Sum.Should().Be(new AmortizationSum(10.25m, 75m, 7.69m), "7.6875 wird 7.69");
        second.Types[1].Sum.Should().Be(new AmortizationSum(5.00m, 75m, 3.75m));
    }

    [Fact]
    public void Prozent_0_gilt_als_100()
    {
        var totals = AmortizationSummary.Build(TwoTasks(), 0m);

        totals.Sum.Should().Be(new AmortizationSum(64.38m, 100m, 64.38m));
        var order = totals.Dossiers.Single().Orders.Single();
        order.Tasks[0].Sum.Should().Be(new AmortizationSum(49.13m, 100m, 49.13m));
        order.Tasks[0].Types[0].Sum.Should().Be(new AmortizationSum(36.83m, 100m, 36.83m));
        order.Tasks[1].Types[1].Sum.Should().Be(new AmortizationSum(5.00m, 100m, 5.00m));

        AmortizationSummary.EffectivePercent(0m).Should().Be(100m);
        AmortizationSummary.EffectivePercent(75m).Should().Be(75m);
        AmortizationSummary.PercentAmount(200m, 0m).Should().Be(200m);
        AmortizationSummary.PercentAmount(200m, 12.5m).Should().Be(25m);
        AmortizationSummary.DefaultPercent.Should().Be(75m, "Vorgabe des Originals (Reg. C-063)");
    }

    [Fact]
    public void Dossiers_bleiben_getrennt_und_Auftraege_ohne_Dossier_bilden_eine_eigene_Gruppe()
    {
        var lines = new[]
        {
            new AmortizationLine(OtherDossier, OtherOrder, 300_009, TaskThree, 1, null, 1, "V-100", "Karton", 1m, 2m),
            new AmortizationLine(null, Order, 300_001, TaskOne, 1, null, 3, "M-100", "Kleiderbox", 2m, 2m),
            new AmortizationLine(OtherDossier, Order, 300_002, TaskTwo, 4, null, 1, "V-100", "Karton", 3m, 2m),
        };

        var totals = AmortizationSummary.Build(lines, 50m);

        totals.Dossiers.Select(dossier => dossier.DossierId).Should().Equal(OtherDossier, null);
        totals.Dossiers[0].Orders.Select(order => order.OrderNumber).Should().Equal(300_002, 300_009);
        totals.Dossiers[0].Sum.Should().Be(new AmortizationSum(8m, 50m, 4m));
        totals.Dossiers[1].Sum.Should().Be(new AmortizationSum(4m, 50m, 2m));
        totals.Dossiers[1].Orders.Single().Tasks.Single().Types.Single().Label.Should().Be("Miete");
        totals.Sum.Total.Should().Be(12m);
    }

    [Fact]
    public void Ohne_Zeilen_ist_alles_null()
    {
        var totals = AmortizationSummary.Build([], 75m);

        totals.LineCount.Should().Be(0);
        totals.Dossiers.Should().BeEmpty();
        totals.Sum.Should().Be(new AmortizationSum(0m, 75m, 0m));
    }

    private static AmortizationLine Line(Guid task, int taskNumber, int groupType, string number, string name, decimal quantity, decimal price) =>
        new(Dossier, Order, 300_001, task, taskNumber, SchedulingDepartment, groupType, number, name, quantity, price);
}
