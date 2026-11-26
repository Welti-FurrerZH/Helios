using FluentResults;
using FluentValidation;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Application.Models;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Invoice.Application.Ledger;

// ---------------------------------------------------------------------------
// Bereitstellung für die Buchhaltung: Abfragen und Befehle (Entwurf Rechnung 4.13 Punkt 3, 8.4)
//
// Ablauf der Schnittstelle (späteres Paket): ListLedgerExports(Pending) → je Rechnung
// GetInvoiceLedgerRecord → LedgerInterfaceRows.Build → Einfügen in die Zwischendatenbank →
// ConfirmLedgerExport bzw. FailLedgerExport. Ein bestätigter Satz wird nie erneut geliefert; nur ein
// Administrator stellt ihn mit RequeueLedgerExport wieder ein.
// ---------------------------------------------------------------------------

/// <summary>
/// Die Übergabesätze, älteste zuerst; ohne Zustand alle. Verlangt <c>system.administrator</c>.
/// </summary>
public sealed record ListLedgerExports(LedgerExportState? State, int Page, int PageSize) : IQuery<PagedResult<LedgerExportDto>>
{
    public const int DefaultPageSize = 50;

    public const int MaxPageSize = 200;
}

public sealed class ListLedgerExportsValidator : AbstractValidator<ListLedgerExports>
{
    public ListLedgerExportsValidator()
    {
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1).WithMessage("Die Seite beginnt bei 1.");
        RuleFor(query => query.PageSize)
            .InclusiveBetween(1, ListLedgerExports.MaxPageSize)
            .WithMessage($"Die Seitengrösse liegt zwischen 1 und {ListLedgerExports.MaxPageSize}.");
        RuleFor(query => query.State)
            .Must(state => state is null || Enum.IsDefined(state.Value))
            .WithMessage("Der Zustand der Übergabe ist unbekannt.");
    }
}

public sealed class ListLedgerExportsHandler(IInvoiceReadStore store, ICurrentUser currentUser)
    : IQueryHandler<ListLedgerExports, PagedResult<LedgerExportDto>>
{
    public async Task<Result<PagedResult<LedgerExportDto>>> Handle(ListLedgerExports query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = LedgerErrors.EnsureAdministrator(currentUser);
        if (access.IsFailed)
        {
            return Result.Fail<PagedResult<LedgerExportDto>>(access.Errors);
        }

        var rows = await store.ListLedgerExportsAsync(query.State, query.Page, query.PageSize, cancellationToken);
        return Result.Ok(rows.Map(LedgerMapping.ToDto));
    }
}

/// <summary>
/// Der Übergabesatz einer definitiven Rechnung für die Schnittstelle. Nur über <c>ISender</c>;
/// verlangt eine Anmeldung (auch die des Hintergrunddienstes).
/// </summary>
public sealed record GetInvoiceLedgerRecord(Guid InvoiceId) : IQuery<InvoiceLedgerRecordDto>;

public sealed class GetInvoiceLedgerRecordValidator : AbstractValidator<GetInvoiceLedgerRecord>
{
    public GetInvoiceLedgerRecordValidator() => RuleFor(query => query.InvoiceId).NotEmpty();
}

/// <remarks>
/// Ergänzt, was die Momentaufnahme nicht führt (uebernahme/B2), aus gespeicherten Daten über die Ports:
/// Referenzauftrag des ersten Auftrags, Abacus-Nummern des Erstellers (Journal «angelegt») und des
/// abschliessenden Benutzers. Ohne Ports bleibt es bei der Momentaufnahme.
/// </remarks>
public sealed class GetInvoiceLedgerRecordHandler(
    IInvoiceRepository invoices,
    InvoiceSettings settings,
    ICurrentUser currentUser,
    IInvoiceOrderGateway? orders = null,
    IInvoiceDossierDirectory? dossiers = null,
    IInvoiceOrganisation? organisation = null)
    : IQueryHandler<GetInvoiceLedgerRecord, InvoiceLedgerRecordDto>
{
    public async Task<Result<InvoiceLedgerRecordDto>> Handle(GetInvoiceLedgerRecord query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var access = LedgerErrors.EnsureSignedIn(currentUser);
        if (access.IsFailed)
        {
            return Result.Fail<InvoiceLedgerRecordDto>(access.Errors);
        }

        var found = await invoices.ListWithLinesAsync([InvoiceDocumentId.From(query.InvoiceId)], cancellationToken);
        if (found.Count == 0)
        {
            return Result.Fail<InvoiceLedgerRecordDto>(InvoiceErrors.NotFound(query.InvoiceId));
        }

        var invoice = found[0];
        InvoiceLedgerParties? parties = null;
        var hasPorts = orders is { IsAvailable: true } || organisation is { IsAvailable: true };
        if (hasPorts && invoice.Status == InvoiceStatus.Final && !invoice.IsLegacy && invoice.DebtorSnapshot is not null)
        {
            var journal = await invoices.ListJournalAsync(invoice.Id, cancellationToken);
            parties = await InvoiceLedgerParties.ResolveAsync(invoice, journal, null, orders, dossiers, organisation, cancellationToken);
        }

        return InvoiceLedgerRecordFactory.Create(invoice, settings.ProfitAccountFrom, parties);
    }
}

/// <summary>
/// Die Schnittstelle bestätigt die Übergabe (→ <see cref="LedgerExportState.Exported"/>). Wiederholbar:
/// Ein bereits bestätigter Satz bleibt, wie er ist. Nur über <c>ISender</c>.
/// </summary>
/// <param name="InvoiceId">Die Rechnung.</param>
/// <param name="ExternalReference">Kennung des Satzes in der Zwischendatenbank, z. B. Mandant und Rechnungsnummer oder die Id der Kopfzeile.</param>
public sealed record ConfirmLedgerExport(Guid InvoiceId, string ExternalReference) : ICommand;

public sealed class ConfirmLedgerExportValidator : AbstractValidator<ConfirmLedgerExport>
{
    public ConfirmLedgerExportValidator()
    {
        RuleFor(command => command.InvoiceId).NotEmpty();
        RuleFor(command => command.ExternalReference)
            .Must(reference => (reference ?? string.Empty).Trim().Length <= InvoiceValues.ExternalReferenceMaxLength)
            .WithMessage($"Die Kennung darf höchstens {InvoiceValues.ExternalReferenceMaxLength} Zeichen lang sein.");
    }
}

public sealed class ConfirmLedgerExportHandler(IInvoiceRepository invoices, IDateTimeProvider clock, ICurrentUser currentUser)
    : ICommandHandler<ConfirmLedgerExport>
{
    public Task<Result> Handle(ConfirmLedgerExport command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return LedgerMapping.ChangeAsync(
            invoices,
            command.InvoiceId,
            LedgerErrors.EnsureSignedIn(currentUser),
            invoice => invoice.ConfirmLedgerExport(clock.UtcNow, command.ExternalReference ?? string.Empty),
            cancellationToken);
    }
}

/// <summary>
/// Die Schnittstelle meldet einen gescheiterten Versuch (→ <see cref="LedgerExportState.Failed"/>, der
/// Zähler der Versuche steigt). Wiederholbar; nach einer bestätigten Übergabe ein Fehler. Nur über <c>ISender</c>.
/// </summary>
public sealed record FailLedgerExport(Guid InvoiceId, string Message) : ICommand;

public sealed class FailLedgerExportValidator : AbstractValidator<FailLedgerExport>
{
    public FailLedgerExportValidator() => RuleFor(command => command.InvoiceId).NotEmpty();
}

public sealed class FailLedgerExportHandler(IInvoiceRepository invoices, IDateTimeProvider clock, ICurrentUser currentUser)
    : ICommandHandler<FailLedgerExport>
{
    public Task<Result> Handle(FailLedgerExport command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return LedgerMapping.ChangeAsync(
            invoices,
            command.InvoiceId,
            LedgerErrors.EnsureSignedIn(currentUser),
            invoice => invoice.FailLedgerExport(command.Message ?? string.Empty, clock.UtcNow),
            cancellationToken);
    }
}

/// <summary>
/// Stellt eine im Nachbau abgeschlossene Rechnung erneut zur Übergabe ein (→
/// <see cref="LedgerExportState.Pending"/>), auch eine bereits bestätigte. Verlangt <c>system.administrator</c>.
/// Übernommene Rechnungen lassen sich nicht einstellen.
/// </summary>
public sealed record RequeueLedgerExport(Guid InvoiceId) : ICommand;

public sealed class RequeueLedgerExportValidator : AbstractValidator<RequeueLedgerExport>
{
    public RequeueLedgerExportValidator() => RuleFor(command => command.InvoiceId).NotEmpty();
}

public sealed class RequeueLedgerExportHandler(IInvoiceRepository invoices, IDateTimeProvider clock, ICurrentUser currentUser)
    : ICommandHandler<RequeueLedgerExport>
{
    public Task<Result> Handle(RequeueLedgerExport command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return LedgerMapping.ChangeAsync(
            invoices,
            command.InvoiceId,
            LedgerErrors.EnsureAdministrator(currentUser),
            invoice => invoice.RequeueLedgerExport(clock.UtcNow),
            cancellationToken);
    }
}

/// <summary>Gemeinsames der Abfragen und Befehle der Übergabe.</summary>
internal static class LedgerMapping
{
    public static LedgerExportDto ToDto(LedgerExportRow row) => new(
        row.InvoiceId,
        row.Number,
        row.Kind,
        row.InvoiceDate,
        row.CurrencyId,
        row.GrossAmount,
        row.GrossAmountForeign,
        row.State,
        row.QueuedAt,
        row.ExportedAt,
        row.Attempts,
        row.LastError,
        row.ExternalReference);

    /// <summary>
    /// Lädt die Rechnung und wendet die Änderung an; eine Regelverletzung der Domäne wird ein Fehler.
    /// Gespeichert wird nach dem Befehl (Arbeitseinheit).
    /// </summary>
    public static async Task<Result> ChangeAsync(
        IInvoiceRepository invoices,
        Guid invoiceId,
        Result access,
        Action<InvoiceDocument> change,
        CancellationToken cancellationToken)
    {
        if (access.IsFailed)
        {
            return access;
        }

        var invoice = await invoices.GetByIdAsync(InvoiceDocumentId.From(invoiceId), cancellationToken);
        if (invoice is null)
        {
            return Result.Fail(InvoiceErrors.NotFound(invoiceId));
        }

        try
        {
            change(invoice);
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }

        return Result.Ok();
    }
}
