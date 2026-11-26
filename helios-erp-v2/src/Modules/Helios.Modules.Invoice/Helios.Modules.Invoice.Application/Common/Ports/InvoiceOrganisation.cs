namespace Helios.Modules.Invoice.Application.Common.Ports;

/// <summary>
/// Port P-R7 (Entwurf «Rechnung» 6.1): Firma, Bereiche und Sparten, Benutzer, Texte der Typen.
/// Adapter: <c>Integration/Invoice/Organisation/InvoiceOrganisationAdapter.cs</c> (Paket R7) mit
/// <c>GetCompanyInvoiceProfile</c>, <c>ListDepartmentOptions(IncludeDeleted: true)</c>,
/// <c>ListUserContactsByIds</c>, <c>GetUserInvoiceFlags</c>, <c>ListTypeValues</c>.
/// </summary>
public interface IInvoiceOrganisation
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist.</summary>
    bool IsAvailable { get; }

    /// <summary>Angaben der Firma für Referenz, Zahlteil und Druck; <c>null</c> ohne Anbieter.</summary>
    Task<InvoiceCompanyProfile?> GetCompanyProfileAsync(CancellationToken cancellationToken);

    /// <summary>Alle Bereiche, auch gelöschte, mit ihren Sparten.</summary>
    Task<IReadOnlyList<InvoiceDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken);

    /// <summary>Namen und Kontaktangaben der Benutzer mit diesen Ids; unbekannte fehlen.</summary>
    Task<IReadOnlyList<InvoiceUserContact>> GetUserContactsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Der angemeldete Benutzer mit Bereich und den Kennzeichen der Rechnung.</summary>
    Task<InvoiceUser> GetCurrentUserAsync(CancellationToken cancellationToken);

    /// <summary>Texte einer Typgruppe in einer Sprache, je Nummer (z. B. 1273 Zahlungskondition); leer ohne Anbieter.</summary>
    Task<IReadOnlyDictionary<int, string>> GetTypeTextsAsync(int groupKey, string language, CancellationToken cancellationToken);
}

/// <summary>Angaben der Firma für die Rechnung (R-62, R-63, R-77, 4.11).</summary>
/// <param name="QrIban">QR-IBAN der Firma; gilt ersatzweise, wenn die Bank keine führt (R-63).</param>
/// <param name="PostAccountNumber">Postkonto-Nummer; ist sie gesetzt, beginnt die QR-Referenz mit <c>000000</c> (R-62).</param>
/// <param name="PaymentReferencePrefix">Vorsatz des Kundenteils der QR-Referenz (R-62).</param>
/// <param name="OmitCustomerInPaymentReference">QR-Referenz ohne Kundennummer (R-62).</param>
/// <param name="AdvertisementText">Werbetext der Firma (formatierter Text).</param>
/// <param name="IsInvoiceValueDateEditable">«Valutadatum (Rechnung) mutierbar» (R-77).</param>
public sealed record InvoiceCompanyProfile(
    string Name,
    string Street,
    string HouseNumber,
    string PostalCode,
    string City,
    string VatNumber,
    string QrIban,
    int? PostAccountNumber,
    string PaymentReferencePrefix,
    bool OmitCustomerInPaymentReference,
    string AdvertisementText,
    bool IsInvoiceValueDateEditable)
{
    /// <summary>Ohne Kontoangaben, damit sie nicht in Protokolle geraten.</summary>
    public override string ToString() => $"InvoiceCompanyProfile {{ Name = {Name} }}";
}

/// <summary>Ein Bereich mit seinen Sparten.</summary>
/// <param name="Number">Bereichsnummer (Kostenstelle, Einstellungen je Bereich).</param>
/// <param name="Remarks">Bemerkung des Bereichs für Dokumente je Sprache (de, fr, it, en).</param>
public sealed record InvoiceDepartment(
    Guid Id,
    int Number,
    string Name,
    bool IsDeleted,
    IReadOnlyList<InvoiceBranch> Branches,
    IReadOnlyDictionary<string, string> Remarks);

/// <summary>Eine Sparte eines Bereichs.</summary>
public sealed record InvoiceBranch(Guid Id, int Number, string Name);

/// <summary>Name und Kontaktangaben eines Benutzers (Sachbearbeiter auf dem Dokument).</summary>
/// <param name="AccountingNumber">Nummer des Benutzers in der Buchhaltung (Momentaufnahme des Erstellers); <c>null</c> ohne.</param>
public sealed record InvoiceUserContact(
    Guid Id,
    string DisplayName,
    string JobFunction,
    string Phone,
    string Email,
    bool IsDeleted,
    int? AccountingNumber = null);

/// <summary>Der angemeldete Benutzer aus Sicht der Rechnung.</summary>
/// <param name="DepartmentId">Bereich des Benutzers; <c>null</c>, wenn er unbekannt ist.</param>
/// <param name="IsAdministrator">Wählt den Bereich in Suche und «Neu» frei (3.8).</param>
/// <param name="CanEditInvoiceValueDate">Kennzeichen «Valutadatum (Rechnung) mutierbar» des Benutzers (R-77).</param>
public sealed record InvoiceUser(Guid UserId, Guid? DepartmentId, bool IsAdministrator, bool CanEditInvoiceValueDate);

/// <summary>
/// Ersatz-Umsetzung: keine Firmenangaben, keine Bereiche, keine Benutzernamen, keine Typtexte; der
/// angemeldete Benutzer ohne Bereich und ohne Kennzeichen. Folge: Druck ohne Firmenangaben,
/// Zahlteil nicht möglich.
/// </summary>
public sealed class UnavailableInvoiceOrganisation : IInvoiceOrganisation
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<InvoiceCompanyProfile?> GetCompanyProfileAsync(CancellationToken cancellationToken) =>
        Task.FromResult<InvoiceCompanyProfile?>(null);

    /// <inheritdoc />
    public Task<IReadOnlyList<InvoiceDepartment>> GetDepartmentsAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceDepartment>>([]);

    /// <inheritdoc />
    public Task<IReadOnlyList<InvoiceUserContact>> GetUserContactsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<InvoiceUserContact>>([]);

    /// <inheritdoc />
    public Task<InvoiceUser> GetCurrentUserAsync(CancellationToken cancellationToken) =>
        Task.FromResult(new InvoiceUser(Guid.Empty, null, false, false));

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<int, string>> GetTypeTextsAsync(int groupKey, string language, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyDictionary<int, string>>(new Dictionary<int, string>());
}
