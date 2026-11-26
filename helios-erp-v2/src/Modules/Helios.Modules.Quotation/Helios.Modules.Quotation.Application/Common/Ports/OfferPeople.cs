using FluentResults;

namespace Helios.Modules.Quotation.Application.Common.Ports;

/// <summary>Ein Benutzer, wie Druck und Mail der Offerte ihn schreiben.</summary>
/// <param name="DisplayName">Vor- und Nachname, ersatzweise der Anmeldename.</param>
/// <param name="FirstName">Vorname; leer, wenn <paramref name="HasContactDetails"/> <c>false</c> ist.</param>
/// <param name="LastName">Nachname; leer, wenn <paramref name="HasContactDetails"/> <c>false</c> ist.</param>
/// <param name="Function">Funktion, z. B. «Umzugsberater».</param>
/// <param name="Phone">Telefon direkt.</param>
/// <param name="Email">E-Mail.</param>
/// <param name="HasContactDetails">
/// Vorname, Nachname, Funktion, Telefon und E-Mail sind geliefert. <c>false</c>, solange der
/// Anbieter nur Namen für Auswahllisten bietet; der Druck meldet dann die fehlenden Angaben.
/// </param>
public sealed record OfferPersonEntry(
    Guid UserId,
    string DisplayName,
    string FirstName,
    string LastName,
    string Function,
    string Phone,
    string Email,
    bool HasContactDetails)
{
    /// <summary>
    /// Kürzel (Feld «Initiale»), z. B. für <c>[[SachbearbeiterInitialen]]</c>; leer, wenn keines
    /// erfasst ist oder <see cref="HasContactDetails"/> <c>false</c> ist.
    /// </summary>
    public string Initials { get; init; } = string.Empty;
}

/// <summary>
/// Sachbearbeiter, Berater/Vermittler und Verkäufer für Druck und Mail der Offerte (Anbieter:
/// Systemverwaltung; Entwurf «Offerte» 6.2, Pakete 4 und 5).
/// </summary>
public interface IOfferPeople
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Die genannten Benutzer, auch gesperrte und gelöschte, mit einem Aufruf für alle Ids
    /// (Vertrag K-2). Unbekannte Ids fehlen in der Antwort.
    /// </summary>
    /// <param name="userIds">Die Benutzer; doppelte schaden nicht.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyList<OfferPersonEntry>>> FindManyAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}

/// <summary>Ersatz-Umsetzung, solange kein Adapter angeschlossen ist (Vertrag M-5): keine Personen.</summary>
public sealed class UnavailableOfferPeople : IOfferPeople
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<OfferPersonEntry>>> FindManyAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<OfferPersonEntry>>([]));
}
