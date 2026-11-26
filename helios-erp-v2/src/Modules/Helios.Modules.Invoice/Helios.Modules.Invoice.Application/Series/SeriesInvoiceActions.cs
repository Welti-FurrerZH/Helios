using FluentResults;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Invoice.Application.Mailing;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Exceptions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Invoice.Application.Series;

/// <summary>
/// Umsetzung von <see cref="ISeriesInvoiceActions"/> über die Dienste der Einzelrechnung (Paket R2) und
/// von Druck und Mail (Paket R4). Hier steht keine Fachregel: Die Serie reicht nur weiter.
/// </summary>
internal sealed class SeriesInvoiceActions(
    ISender sender,
    IInvoiceRepository invoices,
    InvoiceDtoFactory dtoFactory,
    IInvoiceDraftWriter writer,
    IInvoiceFinalizer finalizer,
    IInvoicePdfBuilder pdfBuilder,
    IInvoiceMailer mailer) : ISeriesInvoiceActions
{
    public async Task<InvoiceDto?> LoadAsync(Guid invoiceId, CancellationToken ct)
    {
        var invoice = await invoices.GetWithLinesAsync(InvoiceDocumentId.From(invoiceId), ct);
        return invoice is null || invoice.IsDeleted ? null : await dtoFactory.FromDocumentAsync(invoice, ct);
    }

    public async Task<bool> WasMailedAsync(Guid invoiceId, CancellationToken ct) =>
        (await invoices.ListJournalAsync(InvoiceDocumentId.From(invoiceId), ct)).Any(entry => entry.Kind == InvoiceJournalKind.Mailed);

    /// <summary>Derselbe Rechenweg wie die Maske «Rechnung»: die Abfrage <see cref="CalculateInvoice"/> (Entwurf 5.3).</summary>
    public Task<Result<InvoiceCalculationDto>> CalculateAsync(InvoiceCalculationInput input, CancellationToken ct) =>
        sender.Send(new CalculateInvoice(input), ct);

    /// <summary>
    /// Der Speicherdienst der Rechnung legt die Rechnung mit der vorgegebenen Id an, führt sie als
    /// Serienrechnung des Laufs und schreibt sie in seiner eigenen Transaktion fest.
    /// </summary>
    public Task<Result<InvoiceSavedDto>> SaveDraftAsync(SeriesDraft draft, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(draft);
        return writer.SaveAsync(
            new InvoiceDraftRequest(draft.InvoiceId, null, draft.Header, draft.Lines, []) { SeriesRunId = draft.SeriesRunId },
            ct);
    }

    public Task<Result<InvoiceFinalizedDto>> FinalizeAsync(Guid invoiceId, CancellationToken ct) =>
        finalizer.FinalizeAsync(invoiceId, null, ct);

    public Task<Result<InvoicePdf>> BuildPdfAsync(IReadOnlyList<Guid> invoiceIds, bool asCopy, CancellationToken ct) =>
        pdfBuilder.BuildManyAsync(invoiceIds, asCopy, ct);

    /// <summary>Derselbe Befehl wie nach dem Druck einer einzelnen Rechnung (<see cref="RecordInvoicePrinted"/>, Paket R4).</summary>
    public Task<Result<bool>> RecordPrintedAsync(Guid invoiceId, bool asCopy, CancellationToken ct) =>
        sender.Send(new RecordInvoicePrinted(invoiceId, asCopy), ct);

    public async Task<Result<SeriesMailDelivery>> MailAsync(Guid invoiceId, CancellationToken ct)
    {
        var proposal = await mailer.ProposeAsync(invoiceId, null, ct);
        if (proposal.IsFailed)
        {
            return Result.Fail<SeriesMailDelivery>(proposal.Errors);
        }

        var recipients = proposal.Value.To.Where(address => !string.IsNullOrWhiteSpace(address)).ToList();
        if (recipients.Count == 0)
        {
            return Result.Ok(SeriesMailDelivery.NoAddress);
        }

        var sent = await mailer.SendAsync(invoiceId, proposal.Value.TemplateId, recipients, proposal.Value.Subject, proposal.Value.Body, ct);
        return sent.IsFailed ? Result.Fail<SeriesMailDelivery>(sent.Errors) : Result.Ok(new SeriesMailDelivery(recipients));
    }
}

/// <summary>
/// Umsetzung von <see cref="ISeriesRunCheckpoint"/>: speichert, was in den Datenbankkontexten der
/// Anfrage offen ist (wie <c>UnitOfWorkBehavior</c> am Ende eines Befehls, hier nach jeder Rechnung).
/// </summary>
internal sealed class SeriesRunCheckpoint(IEnumerable<IUnitOfWork> unitsOfWork) : ISeriesRunCheckpoint
{
    public async Task<Result> CommitAsync(CancellationToken ct)
    {
        try
        {
            foreach (var unitOfWork in unitsOfWork)
            {
                await unitOfWork.SaveChangesAsync(ct);
            }

            return Result.Ok();
        }
        catch (DomainException exception)
        {
            return Result.Fail(BusinessRuleError.FromException(exception));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Die Meldung nennt keine Einzelheiten der Datenbank; der Aufrufer protokolliert und hält den Lauf an.
            return Result.Fail(SeriesErrors.CheckpointFailed());
        }
    }
}

/// <summary>Registrierung der Serienfakturierung (Paket R5); der Host ruft sie neben den übrigen Diensten der Rechnung auf.</summary>
public static class SeriesRegistration
{
    public static IServiceCollection AddInvoiceSeries(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Ersatz-Umsetzung, bis der Host den Adapter zum Auftrag einträgt (Replace im Block der Rechnung).
        services.TryAddScoped<ISeriesOrderPositionSource, UnavailableSeriesOrderPositionSource>();
        services.TryAddScoped<SeriesProposalBuilder>();
        services.TryAddScoped<SeriesRunReader>();
        services.TryAddScoped<ISeriesInvoiceActions, SeriesInvoiceActions>();
        services.TryAddScoped<ISeriesRunCheckpoint, SeriesRunCheckpoint>();
        return services;
    }
}
