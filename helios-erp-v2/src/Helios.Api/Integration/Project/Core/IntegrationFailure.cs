using FluentResults;
using Error = Helios.Shared.Application.Errors.Error;

namespace Helios.Api.Integration.Project.Core;

/// <summary>
/// Ausnahme für einen unerwarteten Fehler einer Abfrage, wenn der Port kein Ergebnis mit Fehlern
/// kennt (Leseports des Dossiers zu Kunden, Sparten und Benutzern, Entwurf «Dossier» 6.4). Diese
/// Ports melden «unbekannt» als <c>null</c> bzw. lassen den Eintrag weg; jeder andere Fehler
/// (etwa eine fehlende Anmeldung) soll nicht still als «unbekannt» gelten.
/// </summary>
/// <remarks>Die Meldung nennt die Abfrage und die Fehlercodes, keine Inhalte.</remarks>
internal static class IntegrationFailure
{
    public static InvalidOperationException Of(string query, IResultBase result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var codes = result.Errors.Select(error => (error as Error)?.Code ?? error.GetType().Name);
        return new InvalidOperationException($"Die Abfrage {query} ist unerwartet gescheitert ({string.Join(", ", codes)}).");
    }
}
