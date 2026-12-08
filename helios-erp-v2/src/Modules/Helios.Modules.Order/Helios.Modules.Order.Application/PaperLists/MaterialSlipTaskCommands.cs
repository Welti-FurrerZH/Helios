using System.Globalization;
using FluentResults;
using FluentValidation;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Orders;
using Helios.Modules.Order.Domain.PaperLists;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Order.Application.PaperLists;

/// <summary>Eine geänderte Zeile der Maske «Materialschein bearbeiten».</summary>
/// <param name="TaskId">Die Etappe.</param>
/// <param name="MarkReady">Ansicht Bereitstellen: Kästchen «Status» ist gesetzt (L-04).</param>
/// <param name="LocationId">Ansicht Standort: der Standort; leer = kein Standort (L-05).</param>
public sealed record MaterialSlipTaskChange(Guid TaskId, bool MarkReady, Guid? LocationId);

/// <summary>
/// Speichern der Maske «Materialschein bearbeiten» (Entwurf Materialschein L-04, L-05, R-02). Ansicht
/// Bereitstellen: angehakte Etappen steigen auf Status 20 und sinken nie (berichtigt F-Ms-06); der
/// Server prüft je Zeile, dass die Etappe besteht und zu einem Auftrag des Benutzers gehört, sonst
/// Hinweis und keine Änderung. Ansicht Standort: setzt den Standort jeder gesendeten Zeile ohne
/// Statusprüfung. Die Oberfläche sendet nur geänderte Zeilen, höchstens 500.
/// </summary>
/// <param name="Mode">Die Ansicht; sie bestimmt, welches Feld der Zeilen gilt.</param>
/// <param name="Changes">Die geänderten Zeilen.</param>
public sealed record SaveMaterialSlipTasks(MaterialSlipMode Mode, IReadOnlyList<MaterialSlipTaskChange> Changes) : ICommand<MaterialSlipSaveResult>;

/// <summary>Ergebnis des Speicherns.</summary>
/// <param name="Changed">Anzahl geänderter Etappen.</param>
/// <param name="Unchanged">Anzahl gesendeter Zeilen ohne Änderung.</param>
/// <param name="Warnings">Hinweise je Etappe («305-00012-M1: …»).</param>
public sealed record MaterialSlipSaveResult(int Changed, int Unchanged, IReadOnlyList<string> Warnings);

public sealed class SaveMaterialSlipTasksValidator : AbstractValidator<SaveMaterialSlipTasks>
{
    public SaveMaterialSlipTasksValidator()
    {
        RuleFor(command => command.Mode).IsInEnum().WithMessage(PaperListSupport.ModeInvalid);
        RuleFor(command => command.Changes).NotNull().WithMessage("Die Liste der Zeilen fehlt.");
        RuleFor(command => command.Changes)
            .Must(changes => changes.Count <= PaperListLimits.MaxSaveRows)
            .When(command => command.Changes is not null)
            .WithMessage(PaperListSupport.TooManySaveRows);
        RuleFor(command => command.Changes)
            .Must(changes => changes.All(change => change is not null && change.TaskId != Guid.Empty))
            .When(command => command.Changes is { Count: <= PaperListLimits.MaxSaveRows })
            .WithMessage(PaperListSupport.TaskRequired);
        RuleFor(command => command.Changes)
            .Must(changes => changes.Where(change => change is not null).Select(change => change.TaskId).Distinct().Count() == changes.Count)
            .When(command => command.Changes is { Count: <= PaperListLimits.MaxSaveRows } changes && changes.All(change => change is not null))
            .WithMessage(PaperListSupport.TaskTwice);
    }
}

public sealed class SaveMaterialSlipTasksHandler(
    IOrderPaperTaskStore store,
    IOrderTaskRepository tasks,
    IOrderEntryRepository orders,
    ICurrentUser currentUser)
    : ICommandHandler<SaveMaterialSlipTasks, MaterialSlipSaveResult>
{
    public async Task<Result<MaterialSlipSaveResult>> Handle(SaveMaterialSlipTasks command, CancellationToken cancellationToken)
    {
        var byLocation = command.Mode == MaterialSlipMode.Location;
        var permission = byLocation
            ? PaperListSupport.EnsureLocationView(currentUser)
            : PaperListSupport.EnsurePermission(currentUser, PaperListPermissions.MaterialSlipsEdit);
        if (permission.IsFailed)
        {
            return permission;
        }

        if (currentUser.Id is not { } userId)
        {
            return Result.Fail<MaterialSlipSaveResult>(new UnauthorizedError());
        }

        if (command.Changes.Count == 0)
        {
            return Result.Ok(new MaterialSlipSaveResult(0, 0, []));
        }

        var taskIds = command.Changes.Select(change => OrderTaskId.From(change.TaskId)).ToList();
        var loaded = (await store.ListForUpdateAsync(taskIds, cancellationToken).ConfigureAwait(false))
            .Where(task => !task.IsDeleted)
            .ToDictionary(task => task.Id.Value);

        // Nur die Ansicht Bereitstellen braucht den Auftrag (Sachbearbeiter, Kennung im Hinweis).
        var ordersById = new Dictionary<Guid, OrderEntry>();
        if (!byLocation && loaded.Count > 0)
        {
            var orderIds = loaded.Values.Select(task => task.OrderId).Distinct().ToList();
            ordersById = (await orders.ListByIdsAsync(orderIds, cancellationToken).ConfigureAwait(false))
                .Where(order => !order.IsDeleted)
                .ToDictionary(order => order.Id.Value);
        }

        var warnings = new PaperWarningList();
        var changed = 0;
        var unchanged = 0;
        var missing = 0;
        foreach (var change in command.Changes)
        {
            if (!loaded.TryGetValue(change.TaskId, out var task))
            {
                missing++;
                unchanged++;
                continue;
            }

            if (byLocation)
            {
                // L-05: nur dieses Feld, ohne Statusprüfung.
                var before = task.LocationId;
                task.SetLocation(change.LocationId);
                if (task.LocationId == before)
                {
                    unchanged++;
                    continue;
                }
            }
            else
            {
                if (!ordersById.TryGetValue(task.OrderId.Value, out var order))
                {
                    missing++;
                    unchanged++;
                    continue;
                }

                var label = PaperListSupport.Label(order.Number, task.Number);
                if (order.ResponsibleUserId != userId.Value)
                {
                    warnings.Add(label, "Die Bestellung gehört nicht zu einem Ihrer Aufträge; sie wurde nicht geändert.");
                    unchanged++;
                    continue;
                }

                if (!change.MarkReady)
                {
                    // L-04: Ein Abhaken senkt nichts.
                    if (task.Status >= OrderStatusRules.Ready)
                    {
                        warnings.Add(label, string.Create(CultureInfo.InvariantCulture, $"Der Status {task.Status} bleibt; das Abhaken senkt ihn nicht."));
                    }

                    unchanged++;
                    continue;
                }

                // L-04, berichtigt F-Ms-06: nur anheben; eine veraltete Zeile senkt 25 oder 30 nicht auf 20.
                var before = task.Status;
                task.RaiseStatus(OrderStatusRules.Ready);
                if (task.Status == before)
                {
                    unchanged++;
                    continue;
                }
            }

            tasks.Update(task);
            changed++;
        }

        if (missing > 0)
        {
            warnings.AddGeneral(PaperListSupport.MissingTasks(missing));
        }

        // Die Kennung steht immer davor: Die Zeilen sind einzelne Etappen, kein gemeinsames Papier.
        return Result.Ok(new MaterialSlipSaveResult(changed, unchanged, warnings.ToList(int.MaxValue)));
    }
}
