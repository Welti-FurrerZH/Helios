using System.Globalization;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.Orders.Portal;

/// <summary>
/// Abbildung eines Portalauftrags auf den Lagerauftrag (Teil 4 B-4) und der Masken-Eingabe auf die Portaldaten.
/// </summary>
/// <remarks>
/// Felder wie im Original <c>EP/usp_WMS_ORDE_SaveOrder.sql</c>: Bemerkungen → Notiz des Auftrags (<c>strNotes</c>, :415),
/// Umfang der Etappe = Titel + Zeilenumbruch + Bemerkungen (:508), Beschreibung → Instruktion (:520), Ausführungsdatum und
/// -zeit → «Datum von» und Zeit (:510, :512); Adressen nach WR-P28 (:602, :613-614). Zeilenumbrüche bleiben (WR-P47).
/// Kontakt und Kostenstelle (:405-410, :745-749) gehen über <see cref="Header(WmsPortalOrderInput, int)"/> mit dem Entwurf
/// in den Kopf des Auftrags (<c>WmsOrderService.Draft</c>); beim Ändern bleibt die Kontaktperson der Kundenadresse, und die
/// Notiz wird nur bei Aufträgen aus dem Portal zu den Bemerkungen.
/// Beim Ändern bleibt die Bezeichnung der Etappe (das Original legte die Etappe neu an und leerte sie, :762, :773-833); nur
/// «Reservation» weicht beim Wechsel 14 → 15.
/// </remarks>
public static class WmsPortalOrderMapping
{
    /// <summary>Kopf, Etappe 1 und Adressen für den Port; Leistungspositionen führt das Portal nicht.</summary>
    /// <param name="input">Eingabe des Portals.</param>
    /// <param name="status">Gespeicherter Status (14 oder 15).</param>
    /// <param name="today">Heute (Auftrags- und Ausführungsdatum, wenn leer).</param>
    /// <param name="currentTaskName">Beim Ändern die Bezeichnung der Etappe im Auftrag; <c>null</c> beim Anlegen.</param>
    public static WmsOrderInput Order(WmsPortalOrderInput input, int status, DateOnly today, string? currentTaskName = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        return new WmsOrderInput(
            WmsValues.Clean(input.Title),
            input.OrderDate ?? today,
            WmsValues.Clean(input.CustomerReference),
            null,
            null,
            input.Remarks ?? string.Empty,
            new WmsTaskDraft(
                TaskName(status, currentTaskName),
                input.ExecutionDate ?? today,
                null,
                input.ExecutionTime,
                null,
                string.Empty,
                Volume(input.Title, input.Remarks),
                input.Description ?? string.Empty,
                string.Empty,
                string.Empty,
                false),
            Addresses(input.Addresses),
            []);
    }

    /// <summary>
    /// Bezeichnung der Etappe: bei 14 «Reservation» (so sieht die Disposition die Reservation); sonst die bisherige, ausser
    /// sie lautet «Reservation» (Wechsel 14 → 15); beim Anlegen leer.
    /// </summary>
    public static string TaskName(int status, string? currentTaskName)
    {
        if (status == WmsPortalOrderStatuses.Reservation)
        {
            return WmsPortalOrderLimits.ReservationTaskName;
        }

        var current = currentTaskName ?? string.Empty;
        return string.Equals(current.Trim(), WmsPortalOrderLimits.ReservationTaskName, StringComparison.OrdinalIgnoreCase) ? string.Empty : current;
    }

    /// <summary>Umfang der Etappe wie im Original: Titel, bei Bemerkungen mit Zeilenumbruch und Bemerkungen.</summary>
    public static string Volume(string? title, string? remarks) =>
        string.IsNullOrWhiteSpace(remarks) ? WmsValues.Clean(title) : WmsValues.Clean(title) + "\n" + remarks;

    /// <summary>Adressen der Etappe (WR-P28): Gebäude-Nr. → «Firma», Adresszeile 3 → «Stockwerk», Gebäudecode → «Distanz».</summary>
    public static IReadOnlyList<WmsAddressDraft> Addresses(IReadOnlyList<WmsPortalOrderAddress>? addresses) =>
        (addresses ?? [])
            .Where(address => address is not null)
            .OrderBy(address => address.Kind)
            .ThenBy(address => address.SortOrder)
            .Select(address => new WmsAddressDraft(
                address.Kind,
                address.BuildingNumber is { } building ? building.ToString(CultureInfo.InvariantCulture) : string.Empty,
                WmsValues.Clean(address.Name),
                WmsValues.Clean(address.FirstName),
                WmsValues.Clean(address.AddressLine1),
                WmsValues.Clean(address.AddressLine2),
                WmsValues.Clean(address.Zip),
                WmsValues.Clean(address.City),
                address.CountryId is { } country && country != Guid.Empty ? country : null,
                WmsValues.Clean(address.Phone),
                string.Empty,
                WmsValues.Clean(address.Mobile),
                WmsValues.Clean(address.AddressLine3),
                WmsValues.Clean(address.BuildingCode),
                string.Empty,
                address.Remarks ?? string.Empty))
            .ToList();

    /// <summary>Portaldaten aus der Eingabe des Portals.</summary>
    public static WmsPortalOrderHeader Header(WmsPortalOrderInput input, int status)
    {
        ArgumentNullException.ThrowIfNull(input);
        return new WmsPortalOrderHeader(
            input.Title ?? string.Empty,
            input.OrderDate,
            input.CustomerReference ?? string.Empty,
            input.CostCenter ?? string.Empty,
            input.ContactPerson ?? string.Empty,
            input.ContactPhone ?? string.Empty,
            input.ContactMobile ?? string.Empty,
            input.ContactEmail ?? string.Empty,
            input.ExecutionDate,
            input.ExecutionTime,
            input.Description ?? string.Empty,
            input.Remarks ?? string.Empty,
            status,
            (input.Addresses ?? []).Where(address => address is not null).ToList());
    }

    /// <summary>
    /// Portaldaten eines in den Masken erfassten Lagerauftrags: ohne Kontakt, Kostenstelle und Bemerkungen (die Notiz des
    /// Auftrags ist intern und erscheint nicht im Portal), Status 15.
    /// </summary>
    public static WmsPortalOrderHeader Header(WmsOrderInput order)
    {
        ArgumentNullException.ThrowIfNull(order);
        return new WmsPortalOrderHeader(
            order.Title ?? string.Empty,
            order.OrderDate,
            order.CustomerReference ?? string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            order.Task?.DateFrom,
            order.Task?.CustomerTimeFrom,
            order.Task?.Instructions ?? string.Empty,
            string.Empty,
            WmsPortalOrderStatuses.Entered,
            PortalAddresses(order.Addresses));
    }

    /// <summary>Etappenadressen zurück in die Form des Portals (Umkehrung von WR-P28).</summary>
    public static IReadOnlyList<WmsPortalOrderAddress> PortalAddresses(IReadOnlyList<WmsAddressDraft>? addresses) =>
        (addresses ?? [])
            .Where(address => address is not null)
            .Select((address, index) => new WmsPortalOrderAddress(
                address.Kind,
                index + 1,
                null,
                int.TryParse(address.Company, NumberStyles.Integer, CultureInfo.InvariantCulture, out var building) ? building : null,
                address.Name ?? string.Empty,
                address.FirstName ?? string.Empty,
                address.Street ?? string.Empty,
                address.AddressLine2 ?? string.Empty,
                address.Floor ?? string.Empty,
                address.Distance ?? string.Empty,
                address.Zip ?? string.Empty,
                address.City ?? string.Empty,
                address.CountryId,
                address.Phone1 ?? string.Empty,
                address.Mobile ?? string.Empty,
                address.Remarks ?? string.Empty))
            .ToList();

    /// <summary>Auftragsnummer als Text des Portals.</summary>
    public static string OrderNumber(int number) => number.ToString(CultureInfo.InvariantCulture);
}
