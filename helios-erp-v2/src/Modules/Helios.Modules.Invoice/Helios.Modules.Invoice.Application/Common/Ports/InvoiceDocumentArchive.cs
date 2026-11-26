using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Invoice.Application.Common.Ports;

/// <summary>
/// Port P-R8, Teil 4 (Entwurf «Rechnung» 6.1, 5.8): Ablage des PDF einer definitiven Rechnung.
/// Anbieter: Dokumentablage (Vertrag V-12). Adapter:
/// <c>Integration/Invoice/Documents/InvoiceDocumentArchiveAdapter.cs</c> (Paket R7).
/// </summary>
public interface IInvoiceDocumentArchive
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Legt das PDF zur Rechnung ab; ein bereits abgelegtes PDF derselben Rechnung wird ersetzt (wiederholbar).</summary>
    /// <returns>Id des abgelegten Dokuments.</returns>
    Task<Result<Guid>> StoreAsync(Guid invoiceId, string fileName, byte[] content, CancellationToken cancellationToken);

    /// <summary>Das abgelegte PDF der Rechnung; <c>null</c>, wenn keines abgelegt ist.</summary>
    Task<ArchivedInvoicePdf?> FindAsync(Guid invoiceId, CancellationToken cancellationToken);
}

/// <summary>Ein abgelegtes PDF.</summary>
public sealed record ArchivedInvoicePdf(Guid DocumentId, string FileName, byte[] Content);

/// <summary>
/// Ersatz-Umsetzung: ohne Ablage wird das PDF jedes Mal neu erzeugt; Ablegen scheitert mit
/// <c>integration.invoice_document_archive.unavailable</c> (beim Abschliessen eine Warnung).
/// </summary>
public sealed class UnavailableInvoiceDocumentArchive : IInvoiceDocumentArchive
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<Guid>> StoreAsync(Guid invoiceId, string fileName, byte[] content, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<Guid>(IntegrationErrors.Unavailable("invoice_document_archive")));

    /// <inheritdoc />
    public Task<ArchivedInvoicePdf?> FindAsync(Guid invoiceId, CancellationToken cancellationToken) =>
        Task.FromResult<ArchivedInvoicePdf?>(null);
}
