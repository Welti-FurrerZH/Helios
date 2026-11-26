using FluentResults;

namespace Helios.Modules.Quotation.Application.Common.Ports;

/// <summary>
/// Anschrift einer Adresse für Druck und Mail der Offerte, mit den Texten in der Sprache des
/// Dokuments (Anrede, Briefanrede, Land).
/// </summary>
/// <param name="SalutationName">Anrede, z. B. «Herr»; leer ohne Anrede.</param>
/// <param name="LetterSalutation">Briefanrede, z. B. «Sehr geehrter Herr»; leer ohne Anrede.</param>
/// <param name="IsImpersonalSalutation">
/// Unpersönliche Anrede (z. B. «Sehr geehrte Damen und Herren»): Briefanrede ohne Namen, keine
/// Anrede im Adressblock (Altsystem: Anrede 6).
/// </param>
/// <param name="AddressLine1">«Zusatz» (Altsystem <c>strAddress1</c>).</param>
/// <param name="AddressLine2">«Zusatz 2» (Altsystem <c>strAddress3</c>).</param>
/// <param name="StreetAndNumber">Strasse und Hausnummer.</param>
/// <param name="PostBox">Postfach (Altsystem <c>strAddress4</c>).</param>
/// <param name="CountryCode">ISO 3166-1 Alpha-2 des Landes; leer ohne.</param>
/// <param name="CountryName">Name des Landes in der Sprache des Dokuments.</param>
/// <param name="Language">Sprache der Adresse (de, fr, it, en).</param>
/// <param name="Contact">Die verlangte Kontaktperson; <c>null</c> ohne oder wenn die Adresse sie nicht führt.</param>
public sealed record OfferAddressEntry(
    Guid AddressId,
    string SalutationName,
    string LetterSalutation,
    bool IsImpersonalSalutation,
    string Title,
    string Name,
    string FirstName,
    string AddressLine1,
    string AddressLine2,
    string StreetAndNumber,
    string PostBox,
    string Zip,
    string City,
    string CountryCode,
    string CountryName,
    string Language,
    string Phone,
    string Mobile,
    string Email,
    OfferAddressContact? Contact);

/// <summary>Kontaktperson einer Adresse.</summary>
/// <param name="Department">Abteilung; im Adressblock eine eigene Zeile.</param>
public sealed record OfferAddressContact(
    Guid ContactId,
    string SalutationName,
    string LetterSalutation,
    bool IsImpersonalSalutation,
    string Title,
    string Name,
    string FirstName,
    string Department,
    string Phone,
    string Mobile,
    string Email);

/// <summary>
/// Adressen, Länder und Kunden für Druck und Mail der Offerte (Anbieter: Module Adressen und
/// Kunden; Entwurf «Offerte» 6.2, Pakete 4 und 5).
/// </summary>
public interface IOfferAddressBook
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>Eine Adresse mit wahlweise einer ihrer Kontaktpersonen, auch eine gelöschte.</summary>
    /// <param name="addressId">Die Adresse.</param>
    /// <param name="contactId">Die Kontaktperson; <c>null</c> ohne.</param>
    /// <param name="language">Sprache für Anrede, Briefanrede und Land (de, fr, it, en).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Die Anschrift; <c>null</c>, wenn das Adressbuch nicht angeschlossen ist.</returns>
    Task<Result<OfferAddressEntry?>> GetAddressAsync(Guid addressId, Guid? contactId, string language, CancellationToken cancellationToken);

    /// <summary>Namen der Länder in einer Sprache, mit einem Aufruf für alle Ids (Vertrag K-2).</summary>
    /// <param name="countryIds">Die Länder; unbekannte fehlen in der Antwort.</param>
    /// <param name="language">Sprache der Namen.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyDictionary<Guid, string>>> GetCountryNamesAsync(
        IReadOnlyCollection<Guid> countryIds,
        string language,
        CancellationToken cancellationToken);

    /// <summary>Nummer eines Kunden.</summary>
    /// <param name="customerId">Der Kunde.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Die Nummer; <c>null</c>, wenn das Adressbuch nicht angeschlossen ist.</returns>
    Task<Result<int?>> GetCustomerNumberAsync(Guid customerId, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange kein Adapter angeschlossen ist (Vertrag M-5): ohne Anschrift, ohne
/// Ländernamen, ohne Kundennummer. Der Druck bleibt möglich und meldet das Fehlende.
/// </summary>
public sealed class UnavailableOfferAddressBook : IOfferAddressBook
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<OfferAddressEntry?>> GetAddressAsync(Guid addressId, Guid? contactId, string language, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<OfferAddressEntry?>(null));

    /// <inheritdoc />
    public Task<Result<IReadOnlyDictionary<Guid, string>>> GetCountryNamesAsync(
        IReadOnlyCollection<Guid> countryIds,
        string language,
        CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>()));

    /// <inheritdoc />
    public Task<Result<int?>> GetCustomerNumberAsync(Guid customerId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<int?>(null));
}
