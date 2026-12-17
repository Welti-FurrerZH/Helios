using System.Globalization;
using Helios.Modules.Warehouse.Application.Printing;
using Helios.Modules.Warehouse.Application.Wms.Locations;

namespace Helios.Modules.Warehouse.Application.Wms.Printing;

/// <summary>Regeln des Drucks (Entwurf Teil 2 4.12), rein und getestet.</summary>
public static class WmsPrintRules
{
    /// <summary>Text des Wunschdatums, wenn die Etappe heute ist (<c>usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS.sql:571</c>).</summary>
    public const string AsSoonAsPossible = "schnellstmöglich";

    /// <summary>Auftragsart «Lieferung Neumobiliar» (WR-M52).</summary>
    public const int NewFurnitureOrderType = 6;

    /// <summary>
    /// WR-M51: «Lieferschein», wenn die Etappe «in Disposition anzeigen» hat; sonst der Titel des Aufrufers
    /// (<c>XS.JobTitle</c>, <c>MaterialscheinWMS.lst:496</c>): aus der Maske «Rüstschein» (berichtigt: das Original setzt
    /// «Rüstscheinschein», <c>BLW/clsOrder.cs:1874</c>), im Portal die Bestätigungen (<c>clsWMSApiAccount.cs:1108-1116</c>;
    /// berichtigt: «Auftragsbestätigung» statt «Auftragsbestätigungen » in der Mehrzahl mit Leerzeichen).
    /// </summary>
    public static string DeliveryNoteTitle(WmsDeliveryNoteVariant variant, bool isShownInScheduling) =>
        isShownInScheduling
            ? "Lieferschein"
            : variant switch
            {
                WmsDeliveryNoteVariant.OrderConfirmation => "Auftragsbestätigung",
                WmsDeliveryNoteVariant.ReservationConfirmation => "Reservationsbestätigung",
                WmsDeliveryNoteVariant.ChangeConfirmation => "Änderungsbestätigung",
                _ => "Rüstschein",
            };

    /// <summary>WR-M52: Typ 6 = «LN», sonst der erste Buchstabe des Typtexts gross; ohne Text leer.</summary>
    public static string OrderTypeLetter(int orderType, string? orderTypeText)
    {
        if (orderType == NewFurnitureOrderType)
        {
            return "LN";
        }

        var text = (orderTypeText ?? string.Empty).Trim();
        return text.Length == 0 ? string.Empty : char.ToUpper(text[0], CultureInfo.GetCultureInfo("de-CH")).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// WR-M54: «schnellstmöglich», wenn das Etappendatum heute ist; sonst das Datum bzw. «von - bis» als «Wochentag,
    /// T. Monat JJJJ» (Vorlage <c>%D, %d. %M %y</c>; <c>%y</c> ist dort vierstellig, siehe der Vergleich mit «1.1.1900»).
    /// </summary>
    public static string DesiredDate(DateOnly? from, DateOnly? to, DateOnly today, string? language)
    {
        if (from is not { } start)
        {
            return string.Empty;
        }

        if (start == today)
        {
            return AsSoonAsPossible;
        }

        var culture = CultureOf(language);
        var text = Long(start, culture);
        return to is { } end && end != start ? $"{text} - {Long(end, culture)}" : text;
    }

    /// <summary>
    /// WR-M55: ohne Depot-Zeit der Zeittext der Etappe; Depot- und Kundenzeit verschieden «06:30 h ab Dispo, 07:00 h vor
    /// Ort», gleich «07:00 h vor Ort»; ohne Kundenzeit «06:30 h ab Dispo» (berichtigt: das Original druckte
    /// «06:30 h ab Dispo,  h vor Ort», <c>MaterialscheinWMS.lst:2965</c>). 00:00 gilt wie im Original als «keine Zeit».
    /// </summary>
    public static string TimeFrame(TimeOnly? depotFrom, TimeOnly? customerFrom, string? dateTimeText)
    {
        if (Set(depotFrom) is not { } depot)
        {
            return dateTimeText?.Trim() ?? string.Empty;
        }

        if (Set(customerFrom) is not { } customer)
        {
            return $"{Clock(depot)} h ab Dispo";
        }

        return depot == customer
            ? $"{Clock(customer)} h vor Ort"
            : $"{Clock(depot)} h ab Dispo, {Clock(customer)} h vor Ort";
    }

    /// <summary>WR-M50: Auftrag und Etappe wie auf den Papieren, «300-00001-M1»; ohne Auftragsnummer leer.</summary>
    public static string TaskReference(int orderNumber, int taskNumber) => WarehouseListFormat.TaskLabel(orderNumber, taskNumber);

    /// <summary>WR-M62: Ebene = zwei Zeichen nach dem ersten «-» des Fach-Kürzels; ohne «-» <c>null</c>.</summary>
    public static string? BinLevel(string? binAbbreviation) => WmsLocationSupport.LevelOf(binAbbreviation);

    /// <summary>WR-M62: Pfeil nach unten bei Ebene «00», sonst nach oben (Annahme zur Richtung).</summary>
    public static bool PointsDown(string? level) => string.Equals(level, "00", StringComparison.Ordinal);

    private static TimeOnly? Set(TimeOnly? time) => time is { } value && value != TimeOnly.MinValue ? value : null;

    private static string Clock(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static string Long(DateOnly day, CultureInfo culture) => day.ToString("dddd, d. MMMM yyyy", culture);

    private static CultureInfo CultureOf(string? language) =>
        (language ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "fr" => CultureInfo.GetCultureInfo("fr-CH"),
            "it" => CultureInfo.GetCultureInfo("it-CH"),
            "en" => CultureInfo.GetCultureInfo("en-GB"),
            _ => CultureInfo.GetCultureInfo("de-CH"),
        };
}
