using Helios.Modules.SystemAdmin.Domain.Identity;
using Helios.Modules.SystemAdmin.Domain.Identity.Devices;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.SystemAdmin.Application.Identity.Devices;

/// <summary>
/// Datenzugriff für Handgeräte und die Anmeldung mit Personal-Nr. und PIN. Arbeitet wie
/// <see cref="IIdentityStore"/> über Firmen hinweg: vor der Anmeldung steht die Firma der Anfrage
/// noch nicht fest, deshalb nennt jede Methode, die Daten einer Firma liest, die Firma ausdrücklich.
/// </summary>
/// <remarks>
/// Gespeichert wird über denselben Kontext wie bei <see cref="IIdentityStore"/>; dessen
/// <see cref="IIdentityStore.SaveChangesAsync"/> speichert auch die Änderungen an Geräten.
/// </remarks>
public interface ISignInDeviceStore
{
    /// <summary>Höchstens so viele Geräte zeigt die Maske je Firma.</summary>
    const int MaxDevicesPerCompany = 500;

    /// <summary>Höchstens so viele Benutzer mit derselben Personal-Nr. werden gelesen; einer wäre richtig.</summary>
    const int MaxUsersPerPersonnelNumber = 20;

    /// <summary>Höchstens so viele offene Sitzungen werden je Gerät oder Benutzer gelesen und beendet.</summary>
    const int MaxOpenSessions = 500;

    /// <summary>
    /// Nicht gelöschte Benutzer mit dieser Personal-Nr. (Feld «Mitarb.-Nr.»), über alle Firmen, auch
    /// gesperrte; nicht gesperrte zuerst, höchstens <see cref="MaxUsersPerPersonnelNumber"/>. Gesperrte
    /// lassen die Aufrufer aus (WR-S01).
    /// </summary>
    Task<IReadOnlyList<User>> FindUsersByAbacusNumberAsync(int abacusNumber, CancellationToken cancellationToken);

    /// <summary>Das nicht gelöschte Gerät mit diesem Geheimnis-Hash, gleich welcher Firma.</summary>
    Task<SignInDevice?> FindDeviceBySecretHashAsync(string secretHash, CancellationToken cancellationToken);

    /// <summary>Das nicht gelöschte Gerät mit diesem Hash eines offenen Einmalcodes, gleich welcher Firma.</summary>
    Task<SignInDevice?> FindDeviceByEnrollmentHashAsync(string codeHash, CancellationToken cancellationToken);

    /// <summary>Das Gerät der Firma; <c>null</c>, wenn es in dieser Firma nicht (mehr) besteht.</summary>
    Task<SignInDevice?> GetDeviceAsync(SignInDeviceId deviceId, TenantId companyId, CancellationToken cancellationToken);

    /// <summary>Die Geräte der Firma, nach Name; höchstens <see cref="MaxDevicesPerCompany"/>.</summary>
    Task<IReadOnlyList<SignInDevice>> ListDevicesAsync(TenantId companyId, CancellationToken cancellationToken);

    Task AddDeviceAsync(SignInDevice device, CancellationToken cancellationToken);

    /// <summary>
    /// Die Sitzungen am Gerät, die weder beendet noch abgelaufen sind (<see cref="Session.ExpiresAt"/>
    /// nach <paramref name="now"/>); die neuesten zuerst, höchstens <see cref="MaxOpenSessions"/>.
    /// </summary>
    Task<IReadOnlyList<Session>> ListOpenSessionsOfDeviceAsync(SignInDeviceId deviceId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Die Sitzungen des Benutzers an Handgeräten, die weder beendet noch abgelaufen sind; die neuesten
    /// zuerst, höchstens <see cref="MaxOpenSessions"/>.
    /// </summary>
    Task<IReadOnlyList<Session>> ListOpenDeviceSessionsAsync(UserId userId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Benutzernamen (Anmeldenamen) der Benutzer, auch gelöschter; unbekannte Ids fehlen.</summary>
    Task<IReadOnlyDictionary<UserId, string>> GetUserNamesAsync(IReadOnlyCollection<UserId> userIds, CancellationToken cancellationToken);
}
