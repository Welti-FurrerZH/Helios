using FluentAssertions;
using Helios.Modules.Order.Application.Feedback.Tasks;
using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Tests.Feedback.Tasks;

/// <summary>Eingabeprüfungen des Reiters «Arbeitszeiten» (RF-21, RF-31, RF-33; Entwurf 8.3).</summary>
public sealed class TaskReportValidationTests
{
    private const int Employee = OrderResourceKinds.Employee;
    private const int Vehicle = OrderResourceKinds.Vehicle;

    private static readonly SaveTaskReportValidator _save = new();
    private static readonly SearchFeedbackTasksValidator _search = new();

    private static SaveTaskReport Command(params TaskReportResourceInput[] rows) => new(Guid.NewGuid(), null, null, rows);

    [Fact]
    public void RF33_Eine_Zeile_ohne_Stunden_und_Kilometer_braucht_keine_Ressource()
    {
        var result = _save.Validate(Command(
            TaskReportWorld.Row(Employee, Guid.Empty),
            TaskReportWorld.Row(0, Guid.Empty, date: default(DateOnly))));

        result.IsValid.Should().BeTrue("solche Zeilen verwirft der Server stillschweigend");
    }

    [Fact]
    public void RF31_Eine_zaehlende_Zeile_braucht_Ressource_Art_und_Datum()
    {
        var result = _save.Validate(Command(new TaskReportResourceInput(null, null, 7, Guid.Empty, null, default, null, null, null, 4m, 0m)));

        result.Errors.Select(error => error.ErrorMessage).Should().Contain(new[]
        {
            TaskReportMessages.ResourceKindInvalid,
            TaskReportMessages.ResourceRequired,
            TaskReportMessages.DateRequired,
        });
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -0.5)]
    [InlineData(1.234, 0)]
    [InlineData(100000000, 0)]
    public void RF31_Stunden_und_Kilometer_liegen_zwischen_0_und_99999999_99_mit_zwei_Stellen(double hours, double kilometres)
    {
        var result = _save.Validate(Command(TaskReportWorld.Row(Vehicle, TaskReportWorld.Vehicle1, (decimal)hours, (decimal)kilometres)));

        result.Errors.Should().Contain(error => error.ErrorMessage == TaskReportMessages.AmountInvalid);
    }

    [Fact]
    public void RF31_Kilometer_gibt_es_nur_bei_Fahrzeugen_und_Agenturfahrzeugen()
    {
        var employee = _save.Validate(Command(TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 8m, kilometres: 12m)));
        var agencyEmployee = _save.Validate(Command(TaskReportWorld.Row(OrderResourceKinds.AgencyEmployee, TaskReportWorld.Employee1, kilometres: 12m)));
        var vehicle = _save.Validate(Command(TaskReportWorld.Row(Vehicle, TaskReportWorld.Vehicle1, kilometres: 12m)));
        var agencyVehicle = _save.Validate(Command(TaskReportWorld.Row(OrderResourceKinds.AgencyVehicle, TaskReportWorld.Vehicle1, hours: 2m, kilometres: 12m)));

        employee.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(TaskReportMessages.KilometresOnlyForVehicles);
        agencyEmployee.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(TaskReportMessages.KilometresOnlyForVehicles);
        vehicle.IsValid.Should().BeTrue();
        agencyVehicle.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Hoechstens_200_Zeilen_und_4000_Zeichen_Beschreibung()
    {
        var rows = Enumerable.Range(0, 201)
            .Select(index => TaskReportWorld.Row(Employee, TaskReportWorld.Employee1, hours: 1m, date: TaskReportWorld.Day.AddDays(index)))
            .ToArray();

        var tooMany = _save.Validate(Command(rows));
        var allowed = _save.Validate(Command(rows[..200]));
        var tooLong = _save.Validate(new SaveTaskReport(Guid.NewGuid(), null, new string('x', 4001), []));

        tooMany.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(TaskReportMessages.TooManyRows);
        allowed.IsValid.Should().BeTrue();
        tooLong.IsValid.Should().BeFalse();
    }

    [Fact]
    public void Speichern_braucht_Etappe_und_Zeilenliste()
    {
        var result = _save.Validate(new SaveTaskReport(Guid.Empty, null, null, null!));

        result.Errors.Select(error => error.PropertyName).Should().Contain(new[] { nameof(SaveTaskReport.TaskId), nameof(SaveTaskReport.Rows) });
    }

    [Fact]
    public void Die_Suche_verlangt_eine_Eingrenzung_auf_Auftrag_Dossier_oder_Datum()
    {
        var unbounded = _search.Validate(new SearchFeedbackTasks(null, null, null, null, true, false, 1, 25));
        var byOrder = _search.Validate(new SearchFeedbackTasks(300_001, null, null, null, false, false, 1, 25));
        var byDossier = _search.Validate(new SearchFeedbackTasks(null, Guid.NewGuid(), null, null, false, false, 1, 25));
        var byDay = _search.Validate(new SearchFeedbackTasks(null, null, TaskReportWorld.Day, null, false, true, 1, 25));

        unbounded.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(TaskReportMessages.SearchUnbounded);
        byOrder.IsValid.Should().BeTrue();
        byDossier.IsValid.Should().BeTrue();
        byDay.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Die_Suche_prueft_Zeitraum_und_Seitengroesse()
    {
        var reversed = _search.Validate(new SearchFeedbackTasks(null, null, TaskReportWorld.Day, TaskReportWorld.Day.AddDays(-1), false, false, 1, 25));
        var tooLarge = _search.Validate(new SearchFeedbackTasks(300_001, null, null, null, false, false, 1, 201));
        var pageZero = _search.Validate(new SearchFeedbackTasks(300_001, null, null, null, false, false, 0, 25));

        reversed.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Be(TaskReportMessages.SearchRange);
        tooLarge.IsValid.Should().BeFalse();
        pageZero.IsValid.Should().BeFalse();
    }
}
