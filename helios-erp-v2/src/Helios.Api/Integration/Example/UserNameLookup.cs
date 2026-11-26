using FluentResults;
using Helios.Shared.Application.Business;

namespace Helios.Api.Integration.Example;

// ---------------------------------------------------------------------------
// Muster: Port mit Ersatz-Umsetzung «nicht verfügbar» (Geschäftskern-Vertrag, M-2 und M-5)
// ---------------------------------------------------------------------------
//
// In einem Modul liegt eine solche Datei unter
//   Helios.Modules.<Modul>.Application/Common/Ports/<Port ohne I>.cs
// (Namensraum Helios.Modules.<Modul>.Application.Common.Ports) und enthält genau das, was hier
// steht: Schnittstelle, eigene Datensätze, Ersatz-Umsetzung. Die DependencyInjection.cs des Moduls
// trägt die Ersatz-Umsetzung ein:
//
//   services.TryAddScoped<IUserNameLookup, UnavailableUserNameLookup>();
//
// Der Adapter im Host (UserNameLookupAdapter.cs) ersetzt sie in AddHeliosIntegration.
//
// Dieses Beispiel liegt im Host, damit es ohne Änderung an einem Modul läuft und getestet ist. Ein
// Modul kennt den Host nicht und benutzt es deshalb nicht: Wer Benutzernamen braucht (Regel K-2),
// legt in seinem Modul einen eigenen Port nach diesem Muster an.

/// <summary>Name eines Benutzers, um einen Verweis auf ihn zu beschriften (Regel K-2).</summary>
/// <param name="UserId">Id des Benutzers.</param>
/// <param name="DisplayName">Angezeigter Name.</param>
/// <param name="Initials">Kürzel; darf leer sein.</param>
/// <param name="IsLocked"><c>true</c>, wenn der Benutzer gesperrt ist; er beschriftet dann nur noch bestehende Verweise.</param>
public sealed record UserNameEntry(Guid UserId, string DisplayName, string Initials, bool IsLocked);

/// <summary>Benutzernamen nach Ids (Beispiel-Port; Anbieter: Systemverwaltung).</summary>
public interface IUserNameLookup
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Die Namen der genannten Benutzer, mit einem Aufruf für alle Ids einer Antwort (K-2).
    /// Ids, die die Firma der Sitzung nicht kennt, fehlen in der Antwort.
    /// </summary>
    /// <param name="userIds">Die gesuchten Ids; doppelte schaden nicht.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Die gefundenen Einträge, sortiert nach dem angezeigten Namen.</returns>
    Task<Result<IReadOnlyList<UserNameEntry>>> FindManyAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);

    /// <summary>Ein einzelner Benutzer, auch ein gesperrter.</summary>
    /// <param name="userId">Die gesuchte Id.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Der Eintrag; <c>NotFoundError</c>, wenn die Firma der Sitzung den Benutzer nicht kennt.</returns>
    Task<Result<UserNameEntry>> GetAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange kein Adapter angeschlossen ist (M-5). Listen bleiben benutzbar und
/// erscheinen ohne Namen; was ohne Anbieter nicht geht, scheitert mit
/// <see cref="IntegrationErrors.Unavailable(string)"/>.
/// </summary>
public sealed class UnavailableUserNameLookup : IUserNameLookup
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<UserNameEntry>>> FindManyAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<UserNameEntry>>([]));

    /// <inheritdoc />
    public Task<Result<UserNameEntry>> GetAsync(Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Fail<UserNameEntry>(IntegrationErrors.Unavailable("user_name_lookup")));
}
