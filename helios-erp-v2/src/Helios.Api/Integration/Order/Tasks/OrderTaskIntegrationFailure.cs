using FluentResults;
using Error = Helios.Shared.Application.Errors.Error;

namespace Helios.Api.Integration.Order.Tasks;

/// <summary>
/// Ausnahme für einen unerwarteten Fehler einer Abfrage, wenn der Port kein Ergebnis mit Fehlern
/// kennt (<c>IItemCatalog</c>, <c>ICurrencyRates</c> des Auftrags): Diese Ports melden «unbekannt»
/// als <c>null</c>, Preis 0 oder Kurs 1; jeder andere Fehler (etwa eine fehlende Anmeldung) soll
/// nicht still als «unbekannt» gelten. Muster: <c>Integration/Project/Core/IntegrationFailure.cs</c>.
/// </summary>
/// <remarks>Die Meldung nennt die Abfrage und die Fehlercodes, keine Inhalte.</remarks>
internal static class OrderTaskIntegrationFailure
{
    public static InvalidOperationException Of(string query, IResultBase result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var codes = result.Errors.Select(error => (error as Error)?.Code ?? error.GetType().Name);
        return new InvalidOperationException($"Die Abfrage {query} ist unerwartet gescheitert ({string.Join(", ", codes)}).");
    }
}
