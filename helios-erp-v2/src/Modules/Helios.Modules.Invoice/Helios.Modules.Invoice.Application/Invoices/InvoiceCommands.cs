using System.Globalization;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using Microsoft.Extensions.Logging;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>
/// «Löschen» (Entwurf 5.6, R-78): nur ein Entwurf. Löscht logisch und schreibt fest (Versionsmarke),
/// gibt danach genau die Ist-Zeilen der Rückmeldung und die Auftragspositionen dieser Rechnung frei
/// (F-11: das Original setzte nach Auftrag und Artikel zurück; <c>usp_INVO_DeleteInvoice.sql:102-131</c>).
/// Eine definitive Rechnung wird abgelehnt (F-10). Recht: <c>invoice.invoices.delete</c>.
/// </summary>
/// <remarks>
/// Berichtigt (Nachprüfung A-ablauf, offen 3): Bisher gab das Löschen zuerst frei. Gewann ein
/// gleichzeitiges Speichern, endete das Löschen mit einem Versionskonflikt, und der Entwurf blieb mit
/// freien Positionen bestehen. Jetzt ist die Freigabe eine Nachmeldung: Scheitert sie, ist die Rechnung
/// trotzdem gelöscht, und der Abgleich (5.10 b) gibt die verwaisten Bezüge nach der Schonfrist frei.
/// </remarks>
public sealed record DeleteInvoice(Guid Id, uint ExpectedVersion) : ICommand;

/// <summary>
/// «Aufträge schliessen» (W-9): Positionen der Etappen ohne Rechnungsbezug erhalten Status 99 und den
/// Bezug zur gewählten Rechnung. Recht: <c>invoice.invoices.edit</c>.
/// </summary>
public sealed record CloseTasksWithoutInvoice(Guid InvoiceId, IReadOnlyList<Guid> TaskIds) : ICommand;

/// <param name="transaction">
/// Klammer, in der das Löschen festgeschrieben wird, bevor freigegeben wird; der Host trägt sie immer
/// ein. Ohne Klammer (nur Attrappen im Arbeitsspeicher) läuft die Arbeit direkt.
/// </param>
public sealed class DeleteInvoiceHandler(
    IInvoiceRepository repository,
    IInvoiceOrderGateway orders,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    IInvoiceFeedbackSource? feedback = null,
    ILogger<DeleteInvoiceHandler>? logger = null,
    IInvoiceFinalizeTransaction? transaction = null) : ICommandHandler<DeleteInvoice>
{
    public async Task<Result> Handle(DeleteInvoice command, CancellationToken cancellationToken)
    {
        var permission = InvoiceSupport.EnsurePermission(currentUser, InvoicePermissions.Delete);
        if (permission.IsFailed)
        {
            return permission;
        }

        var invoice = await repository.GetWithLinesAsync(InvoiceDocumentId.From(command.Id), cancellationToken).ConfigureAwait(false);
        if (invoice is null)
        {
            return Result.Fail(InvoiceSupport.InvoiceNotFound(command.Id));
        }

        // R-70: Löschen nur aus Status 35; der Server prüft den Status, nicht nur das Recht.
        if (!invoice.IsDraft)
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.NotDeletable, InvoiceMessages.NotDeletable));
        }

        if (invoice.Version != command.ExpectedVersion)
        {
            return Result.Fail(InvoiceSupport.InvoiceChanged());
        }

        // Zuerst löschen und festschreiben: Ein gleichzeitiges Speichern scheitert an der Versionsmarke,
        // oder das Löschen scheitert, ohne etwas freigegeben zu haben (Vertrag S-1: vor dem fremden
        // Schreibaufruf liegt keine eigene Änderung offen).
        Task<Result<bool>> RemoveAsync(CancellationToken _)
        {
            try
            {
                invoice.AddJournal(InvoiceJournalKind.Deleted, clock.UtcNow, currentUser.Id?.Value, "Rechnung gelöscht.");
                repository.Remove(invoice);
                return Task.FromResult(Result.Ok(true));
            }
            catch (DomainException exception)
            {
                return Task.FromResult(Result.Fail<bool>(BusinessRuleError.FromException(exception)));
            }
        }

        var deleted = transaction is null
            ? await RemoveAsync(cancellationToken).ConfigureAwait(false)
            : await transaction.ExecuteAsync(RemoveAsync, cancellationToken).ConfigureAwait(false);
        if (deleted.IsFailed)
        {
            return Result.Fail(deleted.Errors);
        }

        await ReleaseAsync(invoice.Id.Value, cancellationToken).ConfigureAwait(false);
        return Result.Ok();
    }

    /// <summary>
    /// Nachmeldung des Löschens: zuerst die Ist-Zeilen der Rückmeldung (betraege B1), dann die
    /// Auftragspositionen dieser Rechnung (R-73). Scheitern die Ist-Zeilen, bleiben die Positionen
    /// besetzt: An ihnen erkennt der Abgleich (5.10 b) die verwaiste Rechnung und gibt beides frei.
    /// Fehler werden nur protokolliert; die Rechnung ist gelöscht.
    /// </summary>
    private async Task ReleaseAsync(Guid invoiceId, CancellationToken cancellationToken)
    {
        try
        {
            if (feedback is { IsAvailable: true })
            {
                var hours = await feedback.ReleaseAsync(invoiceId, null, cancellationToken).ConfigureAwait(false);
                if (hours.IsFailed)
                {
                    logger?.LogWarning("Rechnung {InvoiceId} gelöscht: Die Ist-Zeilen der Rückmeldung liessen sich nicht freigeben; der Abgleich holt es nach.", invoiceId);
                    return;
                }
            }

            var released = await orders.ReleaseAsync(invoiceId, cancellationToken).ConfigureAwait(false);
            if (released.IsFailed)
            {
                logger?.LogWarning("Rechnung {InvoiceId} gelöscht: Die Auftragspositionen liessen sich nicht freigeben; der Abgleich holt es nach.", invoiceId);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogWarning(
                "Rechnung {InvoiceId} gelöscht: Die Freigabe ist gescheitert ({ErrorType}); der Abgleich holt sie nach.",
                invoiceId,
                exception.GetType().FullName);
        }
    }
}

public sealed class CloseTasksWithoutInvoiceHandler(
    IInvoiceRepository repository,
    IInvoiceOrderGateway orders,
    ICurrentUser currentUser,
    IDateTimeProvider clock) : ICommandHandler<CloseTasksWithoutInvoice>
{
    public async Task<Result> Handle(CloseTasksWithoutInvoice command, CancellationToken cancellationToken)
    {
        var permission = InvoiceSupport.EnsurePermission(currentUser, InvoicePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var taskIds = InvoiceSupport.Ids((command.TaskIds ?? []).Select(id => (Guid?)id));
        if (taskIds.Count == 0)
        {
            return Result.Fail(new ValidationError(nameof(command.TaskIds), InvoiceMessages.CloseTasksEmpty));
        }

        var invoice = await repository.GetByIdAsync(InvoiceDocumentId.From(command.InvoiceId), cancellationToken).ConfigureAwait(false);
        if (invoice is null)
        {
            return Result.Fail(InvoiceSupport.InvoiceNotFound(command.InvoiceId));
        }

        // Die Etappen gehören zum Dossier der gewählten Rechnung.
        var billable = await orders.ListBillableTasksAsync(invoice.DossierId, null, invoice.Id.Value, cancellationToken).ConfigureAwait(false);
        if (billable.IsFailed)
        {
            return Result.Fail(billable.Errors);
        }

        var known = billable.Value.Select(task => task.TaskId).ToHashSet();
        if (!taskIds.All(known.Contains))
        {
            return Result.Fail(InvoiceSupport.Rule(InvoiceRuleNames.CloseTasksOtherDossier, InvoiceMessages.CloseTasksOtherDossier));
        }

        var closed = await orders.MarkClosedAsync(taskIds, invoice.Id.Value, cancellationToken).ConfigureAwait(false);
        if (closed.IsFailed)
        {
            return closed;
        }

        var count = taskIds.Count.ToString(CultureInfo.InvariantCulture);
        invoice.AddJournal(
            InvoiceJournalKind.ClosedTasks,
            clock.UtcNow,
            currentUser.Id?.Value,
            taskIds.Count == 1 ? "Aufträge geschlossen: 1 Etappe ohne Rechnung." : $"Aufträge geschlossen: {count} Etappen ohne Rechnung.");
        return Result.Ok();
    }
}
