namespace Helios.Modules.Invoice.Application.Common.Ports;

/// <summary>
/// Port P-R3 (Entwurf «Rechnung» 6.1): Kunden mit den Vorgaben für die Rechnung. Adapter:
/// <c>Integration/Invoice/Customers/InvoiceCustomerDirectoryAdapter.cs</c> (Paket R7) mit
/// <c>GetCustomerOption</c> und <c>ListCustomerOptionsByIds</c>.
/// </summary>
public interface IInvoiceCustomerDirectory
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Der Kunde, auch ein inaktiver, gesperrter oder gelöschter; <c>null</c>, wenn er unbekannt ist.</summary>
    Task<InvoiceCustomer?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Die Kunden mit diesen Ids in einem Aufruf; unbekannte fehlen.</summary>
    Task<IReadOnlyList<InvoiceCustomer>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
}

/// <summary>Kunde mit den Vorgaben für den Vorschlag des Kopfs (4.2).</summary>
/// <param name="AddressId">Kundenadresse.</param>
/// <param name="InvoiceAddressId">Rechnungsadresse (R-03).</param>
/// <param name="PaymentTermNumber">Zahlungskondition (Typgruppe 1273); 0 = nicht gesetzt.</param>
/// <param name="AccountProposalNumber">Kontierungsvorschlag; 20 und 30 bedeuten «intern» (R-44, R-72).</param>
/// <param name="PriceListId">Preisliste des Kunden (R-23); <c>null</c> ohne.</param>
/// <param name="IsBlocked">Gesperrt: keine neue Rechnung (R-02).</param>
public sealed record InvoiceCustomer(
    Guid Id,
    int Number,
    string Name,
    Guid? AddressId,
    Guid? InvoiceAddressId,
    Guid? CurrencyId,
    int PaymentTermNumber,
    decimal DiscountPercent,
    int AccountProposalNumber,
    Guid? PriceListId,
    bool IsActive,
    bool IsBlocked,
    bool IsDeleted)
{
    /// <summary>Interner Kunde: Kontierungsvorschlag 20 oder 30.</summary>
    public bool IsInternal => AccountProposalNumber is 20 or 30;
}

/// <summary>Ersatz-Umsetzung: kein Kunde, leere Listen. Folge: Abschliessen wird abgelehnt.</summary>
public sealed class UnavailableInvoiceCustomerDirectory : IInvoiceCustomerDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<InvoiceCustomer?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        Task.FromResult<InvoiceCustomer?>(null);

    /// <inheritdoc />
    public Task<IReadOnlyList<InvoiceCustomer>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceCustomer>>([]);
}
