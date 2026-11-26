using FluentResults;
using FluentValidation;
using Helios.Modules.Invoice.Application.Common;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Invoice.Application.Printing;

// ---------------------------------------------------------------------------
// Druck der Rechnung: Vorlagen zur Auswahl, PDF, Journal «gedruckt»
// (Entwurf «Rechnung» 5.7, 5.8 und 8.4)
// ---------------------------------------------------------------------------

/// <summary>Druckvorlage zur Auswahl beim Druck einer Rechnung.</summary>
/// <param name="Usage"><c>invoice</c> (Rechnung) oder <c>general</c> (alle Dokumente).</param>
/// <param name="IsDepartmentTemplate">Die Vorlage gehört zum Bereich der Rechnung (sonst gilt sie für alle Bereiche).</param>
public sealed record InvoicePrintTemplateDto(Guid Id, string Name, string Usage, bool IsDepartmentTemplate);

/// <summary>Die Vorlagen für den Druck einer Rechnung. Die Vorlage ist wahlfrei: ohne gilt das Drucklayout des Bereichs.</summary>
/// <param name="IsAvailable">Das Modul Dokumente ist angeschlossen; sonst ist die Liste leer.</param>
/// <param name="HasPaymentSlip">Der Druckbaustein des QR-Zahlteils steht zur Verfügung (Paket R3).</param>
/// <param name="HasArchive">Die Dokumentablage ist angeschlossen: Das PDF der definitiven Rechnung liegt dort als Beleg.</param>
/// <param name="Templates">Die Vorlagen nach Bezeichnung.</param>
public sealed record InvoicePrintTemplatesDto(
    bool IsAvailable,
    bool HasPaymentSlip,
    bool HasArchive,
    IReadOnlyList<InvoicePrintTemplateDto> Templates);

/// <summary>
/// Die Druckvorlagen, mit denen sich die Rechnung drucken lässt: Verwendung «Rechnung» oder «alle
/// Dokumente», des Bereichs der Rechnung oder ohne Bereich. Verlangt das Leserecht der Rechnung.
/// </summary>
public sealed record ListInvoicePrintTemplates(Guid InvoiceId) : IQuery<InvoicePrintTemplatesDto>;

public sealed class ListInvoicePrintTemplatesValidator : AbstractValidator<ListInvoicePrintTemplates>
{
    public ListInvoicePrintTemplatesValidator()
    {
        RuleFor(query => query.InvoiceId).NotEmpty();
    }
}

public sealed class ListInvoicePrintTemplatesHandler(
    IInvoiceRepository invoices,
    IInvoiceTemplateSource templates,
    IInvoicePaymentSlipSource paymentSlips,
    IInvoiceDocumentArchive archive,
    ICurrentUser currentUser)
    : IQueryHandler<ListInvoicePrintTemplates, InvoicePrintTemplatesDto>
{
    public async Task<Result<InvoicePrintTemplatesDto>> Handle(ListInvoicePrintTemplates query, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(InvoicePermissions.View))
        {
            return Result.Fail<InvoicePrintTemplatesDto>(ForbiddenError.MissingPermission(InvoicePermissions.View));
        }

        var invoice = await invoices.GetByIdAsync(InvoiceDocumentId.From(query.InvoiceId), cancellationToken);
        if (invoice is null)
        {
            return Result.Fail<InvoicePrintTemplatesDto>(InvoicePrintErrors.InvoiceNotFound(query.InvoiceId));
        }

        var departmentId = invoice.DepartmentId == Guid.Empty ? (Guid?)null : invoice.DepartmentId;
        var found = await templates.ListAsync(departmentId, cancellationToken);
        if (found.IsFailed)
        {
            return Result.Fail<InvoicePrintTemplatesDto>(found.Errors);
        }

        IReadOnlyList<InvoicePrintTemplateDto> items = found.Value
            .Where(template => InvoicePdfBuilder.TemplateUsages.Contains(template.Usage, StringComparer.Ordinal))
            .Select(template => new InvoicePrintTemplateDto(template.Id, template.Name, template.Usage, template.DepartmentId is not null))
            .ToList();
        return Result.Ok(new InvoicePrintTemplatesDto(templates.IsAvailable, paymentSlips.IsAvailable, archive.IsAvailable, items));
    }
}

/// <summary>
/// Das PDF einer Rechnung zur Vorschau und zum Druck im Browser (Entwurf 5.8). Entwurf: mit
/// Vermerk, ohne Nummer und Zahlteil. Definitive Rechnung: der beim Abschliessen abgelegte Beleg;
/// mit <paramref name="AsCopy"/> entsteht ein neues PDF mit dem Zusatz «Kopie». Die Abfrage selbst
/// schreibt nichts in die Rechnung (das Journal «gedruckt» trägt <see cref="RecordInvoicePrinted"/>
/// nach); fehlt der Beleg einer definitiven Rechnung in der Ablage, wird er dort nachgetragen.
/// Verlangt das Leserecht der Rechnung.
/// </summary>
/// <param name="TemplateId">Druckvorlage; <c>null</c> = ohne (Drucklayout des Bereichs).</param>
public sealed record GetInvoicePdf(Guid Id, Guid? TemplateId, bool AsCopy) : IQuery<InvoicePdf>;

public sealed class GetInvoicePdfValidator : AbstractValidator<GetInvoicePdf>
{
    public GetInvoicePdfValidator()
    {
        RuleFor(query => query.Id).NotEmpty();
    }
}

public sealed class GetInvoicePdfHandler(IInvoicePdfArchive pdfs, ICurrentUser currentUser) : IQueryHandler<GetInvoicePdf, InvoicePdf>
{
    public async Task<Result<InvoicePdf>> Handle(GetInvoicePdf query, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(InvoicePermissions.View))
        {
            return Result.Fail<InvoicePdf>(ForbiddenError.MissingPermission(InvoicePermissions.View));
        }

        return await pdfs.GetAsync(query.Id, query.TemplateId, query.AsCopy, cancellationToken);
    }
}

/// <summary>
/// Hält im Journal der Rechnung fest, dass sie gedruckt wurde (Entwurf 5.8): nur bei einer
/// definitiven Rechnung und je Benutzer nur beim ersten Mal am Tag (Schweizer Zeit). Der Controller
/// sendet den Befehl nach einem gelungenen <see cref="GetInvoicePdf"/>; die Vorschau eines Entwurfs
/// bleibt ohne Wirkung. Verlangt das Leserecht der Rechnung.
/// </summary>
/// <returns><c>true</c>, wenn ein Eintrag geschrieben wurde.</returns>
public sealed record RecordInvoicePrinted(Guid Id, bool AsCopy) : ICommand<bool>;

public sealed class RecordInvoicePrintedValidator : AbstractValidator<RecordInvoicePrinted>
{
    public RecordInvoicePrintedValidator()
    {
        RuleFor(command => command.Id).NotEmpty();
    }
}

public sealed class RecordInvoicePrintedHandler(
    IInvoiceRepository invoices,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<RecordInvoicePrinted, bool>
{
    /// <summary>Text des Eintrags für einen Druck des Belegs.</summary>
    public const string PrintedText = "Gedruckt";

    /// <summary>Text des Eintrags für eine Kopie.</summary>
    public const string CopyPrintedText = "Gedruckt (Kopie)";

    public async Task<Result<bool>> Handle(RecordInvoicePrinted command, CancellationToken cancellationToken)
    {
        if (!currentUser.HasPermission(InvoicePermissions.View))
        {
            return Result.Fail<bool>(ForbiddenError.MissingPermission(InvoicePermissions.View));
        }

        var id = InvoiceDocumentId.From(command.Id);
        var invoice = await invoices.GetByIdAsync(id, cancellationToken);
        if (invoice is null)
        {
            return Result.Fail<bool>(InvoicePrintErrors.InvoiceNotFound(command.Id));
        }

        if (!invoice.IsFinal)
        {
            return Result.Ok(false);
        }

        var userId = currentUser.Id?.Value;
        var today = SwissDay(clock.UtcNow);
        var journal = await invoices.ListJournalAsync(id, cancellationToken);
        if (journal.Any(entry => entry.Kind == InvoiceJournalKind.Printed && entry.UserId == userId && SwissDay(entry.At) == today))
        {
            return Result.Ok(false);
        }

        // Eine übernommene Rechnung druckt das neue System immer als Kopie (der Beleg liegt im Altsystem).
        invoice.AddJournal(InvoiceJournalKind.Printed, clock.UtcNow, userId, command.AsCopy || invoice.IsLegacy ? CopyPrintedText : PrintedText);
        return Result.Ok(true);
    }

    private DateOnly SwissDay(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, clock.SwissTimeZone).DateTime);
}
