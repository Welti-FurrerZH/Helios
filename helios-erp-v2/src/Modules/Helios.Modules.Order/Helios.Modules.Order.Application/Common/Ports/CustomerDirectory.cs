namespace Helios.Modules.Order.Application.Common.Ports;

/// <summary>
/// Kunden (Debitoren) aus dem Modul Kunde (Entwurf Auftrag 6.1). Adapter (Paket 3):
/// <c>Integration/Order/Orders/CustomerDirectoryAdapter.cs</c> mit <c>GetCustomerOption(id)</c>.
/// </summary>
public interface ICustomerDirectory
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist (Vertrag 1.1, M-5).</summary>
    bool IsAvailable { get; }

    /// <summary>Der Kunde, auch ein inaktiver oder gesperrter; <c>null</c>, wenn unbekannt.</summary>
    Task<CustomerReference?> GetAsync(Guid customerId, CancellationToken cancellationToken);
}

/// <summary>Kurzangabe eines Kunden.</summary>
/// <param name="Id">Id des Kunden.</param>
/// <param name="Number">Kundennummer.</param>
/// <param name="Name">Name des Kunden.</param>
/// <param name="AddressId">Kundenadresse; Vorgabe der Kundenadresse eines neuen Auftrags.</param>
/// <param name="CurrencyId">Währung des Kunden; Vorgabe eines neuen Auftrags.</param>
/// <param name="PriceListId">Preisliste des Kunden als Verweis (Vertrag 5, VA-3).</param>
/// <param name="PaymentTermNumber">Zahlungskondition.</param>
/// <param name="IsBlocked">Gesperrt (alt <c>IsBalanceDueOverruled</c>; R-34).</param>
/// <param name="IsActive">Aktiv.</param>
public sealed record CustomerReference(
    Guid Id,
    int Number,
    string Name,
    Guid? AddressId,
    Guid? CurrencyId,
    Guid? PriceListId,
    int PaymentTermNumber,
    bool IsBlocked,
    bool IsActive);

/// <summary>
/// Ersatz-Umsetzung, solange das Modul Kunde nicht angeschlossen ist (Entwurf 6.1): kein Kunde. Folge:
/// R-34 (Kunde gesperrt) ruht.
/// </summary>
public sealed class UnavailableCustomerDirectory : ICustomerDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<CustomerReference?> GetAsync(Guid customerId, CancellationToken cancellationToken) =>
        Task.FromResult<CustomerReference?>(null);
}
