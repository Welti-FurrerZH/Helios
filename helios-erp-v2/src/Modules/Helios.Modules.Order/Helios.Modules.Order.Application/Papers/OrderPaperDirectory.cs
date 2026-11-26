using FluentResults;

namespace Helios.Modules.Order.Application.Papers;

/// <summary>
/// Namen und Anschriften für die Auftragspapiere aus anderen Modulen (Adressen, Länder, Benutzer,
/// Typen der Systemverwaltung, Ressourcen und Funktionen des Moduls Mitarbeiter). Der Auftrag führt
/// nur Ids (Entwurf 3.11). Adapter (Paket 7): <c>Integration/Order/Papers/OrderPaperDirectoryAdapter.cs</c>.
/// </summary>
/// <remarks>
/// Alle Listen mit allen Ids in einem Aufruf (Vertrag K-2); über 200 Ids teilt der Adapter auf (K-6).
/// Unbekannte Ids fehlen ohne Fehler. Der Port liegt in diesem Ordner, weil Paket 7
/// <c>Common/Ports/</c> nicht ändert.
/// </remarks>
public interface IOrderPaperDirectory
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist (Vertrag 1.1, M-5).</summary>
    bool IsAvailable { get; }

    /// <summary>Adressen des Adressstamms mit ihren Kontaktpersonen, auch inaktive und gelöschte.</summary>
    Task<Result<IReadOnlyList<OrderPaperAddress>>> GetAddressesAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken);

    /// <summary>Länder mit Namen in der Sprache des Papiers, ersatzweise Deutsch.</summary>
    Task<Result<IReadOnlyList<OrderPaperCountry>>> GetCountriesAsync(IReadOnlyCollection<Guid> countryIds, string language, CancellationToken cancellationToken);

    /// <summary>Name, Telefon und E-Mail der Benutzer (Reg. C-051: für jeden angemeldeten Benutzer lesbar).</summary>
    Task<Result<IReadOnlyList<OrderPaperPerson>>> GetUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>Bezeichnungen der Werte einer Typgruppe (auch gelöschter Werte) in der Sprache des Papiers.</summary>
    Task<Result<IReadOnlyDictionary<int, string>>> GetTypeTextsAsync(int groupKey, string language, CancellationToken cancellationToken);

    /// <summary>Namen der zugeteilten Ressourcen (Arten nach <c>OrderResourceKinds</c>), auch inaktiver.</summary>
    Task<Result<IReadOnlyList<OrderPaperResource>>> GetResourcesAsync(IReadOnlyCollection<OrderPaperResourceKey> resources, CancellationToken cancellationToken);

    /// <summary>Namen der Funktionen (Fähigkeiten, Fahrzeugtypen), auch inaktiver.</summary>
    Task<Result<IReadOnlyDictionary<Guid, string>>> GetFunctionNamesAsync(IReadOnlyCollection<Guid> functionIds, CancellationToken cancellationToken);
}

/// <summary>Eine Adresse des Adressstamms, wie die Papiere sie brauchen.</summary>
public sealed record OrderPaperAddress(
    Guid Id,
    string Title,
    string Name,
    string FirstName,
    string AddressLine1,
    string AddressLine2,
    string Street,
    string PostBox,
    string Zip,
    string City,
    Guid? CountryId,
    string Phone,
    string Mobile,
    string Email,
    IReadOnlyList<OrderPaperContact> Contacts);

/// <summary>Kontaktperson einer Adresse.</summary>
/// <param name="DisplayName">Name zur Anzeige, z. B. «Muster Hans».</param>
public sealed record OrderPaperContact(Guid Id, string DisplayName, string Phone, string Mobile, string Email);

/// <summary>Ein Land.</summary>
/// <param name="IsoCode">ISO-3166-Kürzel mit zwei Buchstaben, z. B. «CH».</param>
public sealed record OrderPaperCountry(Guid Id, string IsoCode, string Name);

/// <summary>Ein Benutzer (Sachbearbeiter, Berater).</summary>
public sealed record OrderPaperPerson(Guid Id, string DisplayName, string Phone, string Email);

/// <summary>Schlüssel einer zugeteilten Ressource.</summary>
/// <param name="Kind">1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug.</param>
/// <param name="Id">Id im Modul Mitarbeiter.</param>
public readonly record struct OrderPaperResourceKey(int Kind, Guid Id);

/// <summary>Name einer Ressource.</summary>
public sealed record OrderPaperResource(int Kind, Guid Id, string Name);

/// <summary>
/// Ersatz-Umsetzung, solange die anderen Module nicht angeschlossen sind: keine Namen. Die Papiere
/// entstehen trotzdem; wo ein Name fehlt, bleibt das Feld leer, und das PDF meldet es als Hinweis.
/// </summary>
public sealed class UnavailableOrderPaperDirectory : IOrderPaperDirectory
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<OrderPaperAddress>>> GetAddressesAsync(IReadOnlyCollection<Guid> addressIds, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<OrderPaperAddress>>([]));

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<OrderPaperCountry>>> GetCountriesAsync(IReadOnlyCollection<Guid> countryIds, string language, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<OrderPaperCountry>>([]));

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<OrderPaperPerson>>> GetUsersAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<OrderPaperPerson>>([]));

    /// <inheritdoc />
    public Task<Result<IReadOnlyDictionary<int, string>>> GetTypeTextsAsync(int groupKey, string language, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyDictionary<int, string>>(new Dictionary<int, string>()));

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<OrderPaperResource>>> GetResourcesAsync(IReadOnlyCollection<OrderPaperResourceKey> resources, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<OrderPaperResource>>([]));

    /// <inheritdoc />
    public Task<Result<IReadOnlyDictionary<Guid, string>>> GetFunctionNamesAsync(IReadOnlyCollection<Guid> functionIds, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyDictionary<Guid, string>>(new Dictionary<Guid, string>()));
}
