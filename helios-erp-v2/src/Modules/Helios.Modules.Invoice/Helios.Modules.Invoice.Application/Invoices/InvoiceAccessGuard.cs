using System.Globalization;
using FluentResults;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Calculation;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Invoice.Application.Invoices;

/// <summary>
/// Schutz der Rechnung auf dem Server (R-70, R-71, R-79; F-10: das Original schützt definitive
/// Rechnungen nur im Client). Von der Serienfakturierung mitbenutzt.
/// </summary>
public interface IInvoiceAccessGuard
{
    /// <summary>
    /// Prüft Recht <c>invoice.invoices.edit</c>, Status (nur Entwurf), Dossier (vorhanden, aktiv,
    /// offen) und Kunde (nicht gesperrt) der gespeicherten Rechnung.
    /// </summary>
    Task<Result> EnsureEditableAsync(InvoiceDocument invoice, CancellationToken cancellationToken);

    /// <summary>Die Sperrgründe einer Rechnung für die Anzeige (5.1): Status, Dossier gesperrt, Kunde gesperrt.</summary>
    Task<IReadOnlyList<InvoiceLockDto>> ReadLocksAsync(InvoiceDocument invoice, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IInvoiceAccessGuard" />
public sealed class InvoiceAccessGuard(
    ICurrentUser currentUser,
    IInvoiceDossierDirectory dossiers,
    IInvoiceCustomerDirectory customers) : IInvoiceAccessGuard
{
    /// <inheritdoc />
    public async Task<Result> EnsureEditableAsync(InvoiceDocument invoice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        var permission = InvoiceSupport.EnsurePermission(currentUser, InvoicePermissions.Edit);
        if (permission.IsFailed)
        {
            return permission;
        }

        var locks = await ReadLocksAsync(invoice, cancellationToken).ConfigureAwait(false);
        return locks.Count == 0 ? Result.Ok() : Result.Fail(InvoiceLocks.ToError(locks[0]));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<InvoiceLockDto>> ReadLocksAsync(InvoiceDocument invoice, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(invoice);

        var locks = new List<InvoiceLockDto>();
        if (InvoiceLocks.Status(invoice.Status) is { } statusLock)
        {
            // Eine definitive Rechnung ist ohnehin unveränderlich; weitere Gründe sind ohne Belang.
            locks.Add(statusLock);
            return locks;
        }

        if (dossiers.IsAvailable)
        {
            var dossier = await dossiers.GetAsync(invoice.DossierId, cancellationToken).ConfigureAwait(false);
            if (InvoiceLocks.Dossier(dossier, InvoiceMessages.DossierInvalid) is { } dossierLock)
            {
                locks.Add(dossierLock);
            }
        }

        if (customers.IsAvailable)
        {
            var customer = await customers.GetAsync(invoice.CustomerId, cancellationToken).ConfigureAwait(false);
            if (customer is { IsBlocked: true })
            {
                locks.Add(new InvoiceLockDto(InvoiceLocks.CustomerBlockedCode, InvoiceMessages.CustomerBlocked));
            }
        }

        return locks;
    }
}

/// <summary>Die Sperrgründe und ihre Meldungen.</summary>
internal static class InvoiceLocks
{
    public const string StatusCode = "status";
    public const string DossierLockedCode = "dossier_locked";
    public const string DossierDeletedCode = "dossier_deleted";
    public const string CustomerBlockedCode = "customer_blocked";

    /// <summary>R-70: Jede Änderung einer Rechnung im Status 40 oder 45 wird abgelehnt.</summary>
    public static InvoiceLockDto? Status(int status) =>
        InvoiceStatusRules.CanEdit(status) ? null : new InvoiceLockDto(StatusCode, InvoiceMessages.NotEditable);

    /// <summary>R-71, R-79: Das Dossier muss vorhanden, nicht gelöscht, aktiv und offen sein.</summary>
    public static InvoiceLockDto? Dossier(InvoiceDossier? dossier, string message)
    {
        if (dossier is null || dossier.IsDeleted)
        {
            return new InvoiceLockDto(DossierDeletedCode, message);
        }

        if (!dossier.IsLocked)
        {
            return null;
        }

        var number = InvoicePrintFormat.DossierNumber(dossier.Number) is { Length: > 0 } text ? " " + text : string.Empty;
        var closed = dossier.ClosingDate is { } date
            ? $" (Dossier{number} abgeschlossen am {date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)})"
            : $" (Dossier{number} ist nicht aktiv oder abgeschlossen)";
        return new InvoiceLockDto(DossierLockedCode, message + closed);
    }

    public static Helios.Shared.Application.Errors.BusinessRuleError ToError(InvoiceLockDto entry) =>
        InvoiceSupport.Rule(
            entry.Code switch
            {
                StatusCode => InvoiceRuleNames.NotEditable,
                CustomerBlockedCode => InvoiceRuleNames.CustomerBlocked,
                _ => InvoiceRuleNames.DossierInvalid,
            },
            entry.Message);
}
