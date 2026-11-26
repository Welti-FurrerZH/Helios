using FluentResults;
using Error = Helios.Shared.Application.Errors.Error;

namespace Helios.Api.Integration.Quotation.OfferHandover;

/// <summary>
/// Ausnahme für einen unerwarteten Fehler einer Abfrage, wenn der Port kein Ergebnis mit Fehlern
/// kennt (<c>IOfferDossierDirectory</c>, <c>IOfferAddresseeNames</c> der Offerte). Diese Ports melden
/// «keines» als leere Liste bzw. lassen unbekannte Einträge weg; jeder andere Fehler (etwa eine
/// fehlende Anmeldung) soll nicht still als «kein Dossier» gelten, sonst liesse die Löschsperre eine
/// Offerte durch, die ein Dossier führt. Muster: <c>Integration/Project/Core/IntegrationFailure.cs</c>.
/// </summary>
/// <remarks>Die Meldung nennt die Abfrage und die Fehlercodes, keine Inhalte.</remarks>
internal static class OfferHandoverIntegrationFailure
{
    public static InvalidOperationException Of(string query, IResultBase result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var codes = result.Errors.Select(error => (error as Error)?.Code ?? error.GetType().Name);
        return new InvalidOperationException($"Die Abfrage {query} ist unerwartet gescheitert ({string.Join(", ", codes)}).");
    }
}
