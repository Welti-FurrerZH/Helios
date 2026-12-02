using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;

/// <summary>
/// P-W4: Port zur Rechnung (Entwurf Kundenlager 6.1): Dossiers zu einem Bereich von Rechnungs-Nr. für das
/// Suchfeld «Re.-Nr.». Adapter: <c>I/Warehouse/CustomerStorage/CustomerStorageInvoiceLookupAdapter.cs</c>
/// (Paket KV) über <c>FindDossierIdsByInvoiceNumber</c>.
/// </summary>
public interface ICustomerStorageInvoiceLookup
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist; dann ist «Re.-Nr.» ausgeblendet.</summary>
    bool IsAvailable { get; }

    /// <summary>Dossiers der Rechnungen mit Nummer von bis (höchstens <paramref name="limit"/>).</summary>
    Task<Result<IReadOnlyList<Guid>>> FindDossierIdsByInvoiceNumberAsync(long? from, long? to, int limit, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung, solange die Rechnung nicht angeschlossen ist: die Suche scheitert mit «nicht verfügbar».</summary>
public sealed class UnavailableCustomerStorageInvoiceLookup : ICustomerStorageInvoiceLookup
{
    /// <summary>Kurzname des Ports.</summary>
    public const string PortName = "customer_storage_invoice_lookup";

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<Guid>>> FindDossierIdsByInvoiceNumberAsync(long? from, long? to, int limit, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<IReadOnlyList<Guid>>(IntegrationErrors.Unavailable(PortName)));
}
