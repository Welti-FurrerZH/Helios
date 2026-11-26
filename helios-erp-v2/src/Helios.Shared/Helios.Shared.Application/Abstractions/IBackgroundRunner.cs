namespace Helios.Shared.Application.Abstractions;

/// <summary>
/// Führt die Arbeit eines Hintergrunddienstes für jeden Mandanten aus (Geschäftskern-Vertrag,
/// Vorarbeit V-09).
/// </summary>
/// <remarks>
/// <para>
/// Ausserhalb einer Anfrage gibt es weder einen angemeldeten Benutzer noch einen Mandanten, und
/// die Abfragen der Module verlangen beides. Der Runner legt deshalb je Mandant einen eigenen
/// Scope an, setzt darin den Mandanten und meldet einen Systembenutzer
/// <c>system:&lt;jobName&gt;</c> an: angemeldet, mit genau den genannten Rechten, ohne Bezug zu
/// einem Benutzer der Systemverwaltung. Einen Systembenutzer gibt es nur in diesen Scopes, nie in
/// einer Anfrage.
/// </para>
/// <para>
/// Die Mandanten kommen aus der Systemverwaltung und werden nacheinander bearbeitet. Scheitert
/// die Arbeit für einen Mandanten, laufen die übrigen weiter; am Ende meldet der Runner alle
/// Fehler gesammelt mit <see cref="BackgroundJobFailedException"/>. Ein Abbruch über das
/// <see cref="CancellationToken"/> beendet den Lauf sofort mit
/// <see cref="OperationCanceledException"/>; die übrigen Mandanten werden dann nicht mehr
/// bearbeitet.
/// </para>
/// </remarks>
public interface IBackgroundRunner
{
    /// <summary>Führt <paramref name="work"/> nacheinander für jeden Mandanten aus.</summary>
    /// <param name="jobName">
    /// Name des Dienstes, zum Beispiel <c>offer-follow-up</c>: Buchstaben, Ziffern, «.», «-» und
    /// «_», höchstens 64 Zeichen. Er erscheint als <c>system:&lt;jobName&gt;</c> in den
    /// Änderungsfeldern und im Journal.
    /// </param>
    /// <param name="permissions">Die Rechte des Systembenutzers: genau diese, keine weiteren.</param>
    /// <param name="work">
    /// Die Arbeit für einen Mandanten. Sie erhält die Dienste aus dem Scope des Mandanten und das
    /// Abbruchsignal; ein Fehler zeigt sich als Ausnahme.
    /// </param>
    /// <param name="cancellationToken">Abbruchsignal für den ganzen Lauf.</param>
    /// <returns>Ein Task, der nach dem letzten Mandanten endet.</returns>
    /// <exception cref="BackgroundJobFailedException">Die Arbeit ist für mindestens einen Mandanten gescheitert.</exception>
    /// <exception cref="OperationCanceledException">Der Lauf wurde abgebrochen.</exception>
    Task RunForEachTenantAsync(
        string jobName,
        IReadOnlyCollection<string> permissions,
        Func<IServiceProvider, CancellationToken, Task> work,
        CancellationToken cancellationToken);
}
