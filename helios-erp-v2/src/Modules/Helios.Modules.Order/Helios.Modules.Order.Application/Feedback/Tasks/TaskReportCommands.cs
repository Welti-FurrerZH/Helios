using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Application.Feedback.Common;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Modules.Order.Domain.Orders;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.Feedback.Tasks;

// Reiter «Arbeitszeiten»: Speichern (= rückmelden; Entwurf Rückmeldung 5.7; Original
// clsOrder.SavePostOrderTaskResource → usp_ORDE_SavePostOrder). Je geänderter Etappe ein Befehl; die
// Oberfläche lädt danach den Auftrag neu.

/// <summary>
/// Speichert die Ist-Zeilen einer Etappe und meldet sie damit zurück. Verlangt
/// <c>order.feedback.edit</c>; die Rechte der Maske «Auftrag» und die Sperren aus Dossier und Kunde
/// gelten hier nicht (RF-46, RF-48).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Zeilen ohne Stunden und ohne Kilometer verwirft der Server stillschweigend (RF-33).</item>
/// <item>Bleibt mindestens eine Zeile: Etappe und Auftrag auf mindestens 30, Dienstleistungspositionen
/// der Etappe auf mindestens 30, Rückmeldung 30 (RF-37). Bleibt keine: gespeicherte Zeilen werden
/// gelöscht, kein Status ändert sich.</item>
/// <item>Eine rückgemeldete Ressource ohne Zuteilung wird der Etappe zugeteilt (RF-38); bestehende
/// Zuteilungen bleiben unverändert.</item>
/// <item>Verrechnete Rückmeldungen und verrechnete oder an den Lohn übertragene Zeilen sind gesperrt
/// (RF-45).</item>
/// </list>
/// </remarks>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="ExpectedVersion">
/// Versionsmarke der gelesenen Rückmeldung; leer, solange die Etappe keine hat. Stimmt sie nicht
/// (auch: es gibt inzwischen eine Rückmeldung), antwortet der Server mit einem Konflikt (409).
/// </param>
/// <param name="Description">«Beschreibung»; <c>null</c> lässt die gespeicherte stehen bzw. übernimmt die Bezeichnung der Etappe.</param>
/// <param name="Rows">Alle Ist-Zeilen der Etappe, höchstens 200.</param>
/// <returns>
/// Die Id der Rückmeldung; die leere Id, wenn es nichts zu speichern gab (keine Zeile mit Stunden
/// oder Kilometern und noch keine Rückmeldung).
/// </returns>
public sealed record SaveTaskReport(
    Guid TaskId,
    uint? ExpectedVersion,
    string? Description,
    IReadOnlyList<TaskReportResourceInput> Rows) : ICommand<Guid>;

/// <summary>
/// Prüft eine Ist-Zeile der Maske (RF-31). Pflichtfelder gelten nur für Zeilen, die nach RF-33
/// zählen; die Domäne prüft dieselben Regeln nochmals (<see cref="TaskReportRules.Normalize"/>).
/// </summary>
public sealed class TaskReportResourceInputValidator : AbstractValidator<TaskReportResourceInput>
{
    public TaskReportResourceInputValidator()
    {
        RuleFor(row => row.Id).NotEqual(Guid.Empty).When(row => row.Id is not null);
        RuleFor(row => row.HoursWorked).Must(TaskReportRows.IsAmount).WithMessage(TaskReportMessages.AmountInvalid);
        RuleFor(row => row.Kilometres).Must(TaskReportRows.IsAmount).WithMessage(TaskReportMessages.AmountInvalid);

        When(TaskReportRows.Counts, () =>
        {
            RuleFor(row => row.ResourceKind).Must(OrderResourceKinds.IsValid).WithMessage(TaskReportMessages.ResourceKindInvalid);
            RuleFor(row => row.ResourceId).NotEmpty().WithMessage(TaskReportMessages.ResourceRequired);
            RuleFor(row => row.DateFrom).NotEqual(default(DateOnly)).WithMessage(TaskReportMessages.DateRequired);
            RuleFor(row => row.Kilometres)
                .Must((row, kilometres) => kilometres == 0m || TaskReportRules.AllowsKilometres(row.ResourceKind))
                .When(row => OrderResourceKinds.IsValid(row.ResourceKind))
                .WithMessage(TaskReportMessages.KilometresOnlyForVehicles);
        });
    }
}

public sealed class SaveTaskReportValidator : AbstractValidator<SaveTaskReport>
{
    public SaveTaskReportValidator()
    {
        RuleFor(command => command.TaskId).NotEmpty();
        RuleFor(command => command.Description).MaximumLength(OrderTaskReport.DescriptionMaxLength);
        RuleFor(command => command.Rows).NotNull();
        RuleFor(command => command.Rows)
            .Must(rows => rows.Count <= FeedbackDefaults.MaxResourceRowsPerSave)
            .WithMessage(TaskReportMessages.TooManyRows)
            .When(command => command.Rows is not null);
        RuleForEach(command => command.Rows)
            .NotNull()
            .WithMessage(TaskReportMessages.RowRequired)
            .SetValidator(new TaskReportResourceInputValidator());
    }
}

public sealed class SaveTaskReportHandler(ITaskReportWriter writer, ICurrentUser currentUser)
    : ICommandHandler<SaveTaskReport, Guid>
{
    public async Task<Result<Guid>> Handle(SaveTaskReport command, CancellationToken cancellationToken)
    {
        var permission = FeedbackErrors.EnsurePermission(currentUser, FeedbackPermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        return await writer.SaveAsync(
            new TaskReportWrite
            {
                TaskId = command.TaskId,
                ExpectedVersion = command.ExpectedVersion,
                Description = command.Description,
                Rows = command.Rows.Select(row => row.ToData()).ToList(),
                Origin = FeedbackOrigins.Screen,
            },
            cancellationToken);
    }
}
