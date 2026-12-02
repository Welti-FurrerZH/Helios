using System.Globalization;
using Helios.Modules.Order.Domain.Calculation;
using Helios.Modules.Order.Domain.Feedback;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Domain.Papers;

/// <summary>
/// Die Varianten des Formulars «Materialschein» (<c>Materialschein.lst</c>, Formular «FM-062»;
/// Entwurf Materialschein, Befund vorweg): Rüst-, Liefer- und leerer Schein sind dasselbe Formular und
/// unterscheiden sich nur in Menge, Zeilen und Vermerk.
/// </summary>
public enum MaterialSlipVariant
{
    /// <summary>«Rüstschein» (Original <c>@IsDelivery = 0</c>): bestellte Menge; gedruckt hebt er die Materialpositionen auf 20.</summary>
    Picking = 1,

    /// <summary>«Lieferschein» (<c>@IsDelivery = 1</c>): Liefermenge; gedruckt hebt er die gedruckten Positionen und die Etappe auf 22.</summary>
    Delivery = 2,

    /// <summary>«Material», der leere Schein (<c>@IsDelivery = 2</c>): Artikelkatalog ohne Mengen, ohne Vermerk.</summary>
    Blank = 3,
}

/// <summary>
/// Regeln des Materialscheins (Entwurf Materialschein 4.1, 4.4: MS-01 bis MS-10, V-01). Rein: ohne
/// Datenbank, Uhr und Benutzer.
/// </summary>
/// <remarks>
/// Fundstellen: <c>usp_ORDE_GetOrderDetailSalesRent.sql</c> (Zeilen und Menge),
/// <c>usp_ORDE_LL_InitOrderTaskDeliveryNote.sql</c> (Kopf, Dauer, Zweispaltigkeit),
/// <c>Materialschein.lst</c> (Titel, Zeitrahmen, Nummern), <c>clsOrder.cs:2077-2085</c> (Vermerk).
/// </remarks>
public static class MaterialSlipRules
{
    /// <summary>Titel einer Etappe mit dem Kennzeichen «Rücknahme» (<c>Materialschein.lst:527</c>).</summary>
    public const string ReturnTitle = "Rücknahme";

    private static readonly CultureInfo _swissGerman = CultureInfo.GetCultureInfo("de-CH");

    /// <summary>
    /// MS-01: Material ist eine Position der Art Verkauf oder Miete, nicht Lagermiete
    /// (<c>IGR.intType IN (1,3) AND IGR.IsWarehouseRent = 0</c>).
    /// </summary>
    public static bool IsMaterial(PriceLineKind kind) => kind is PriceLineKind.Sales or PriceLineKind.Rent;

    /// <summary>
    /// MS-01 aus den Momentaufnahmen der Position, gleich wie RF-02 der Rückmeldung
    /// (<see cref="AmortizationRules.IsMaterial"/>): Art 1 oder 3 und nicht Lagermiete. Anders als die
    /// Art der Position schliesst das Kennzeichen «Lagermiete» hier jede Art aus, wie das Original.
    /// </summary>
    public static bool IsMaterial(int groupTypeNumber, bool isWarehouseRent) =>
        AmortizationRules.IsMaterial(groupTypeNumber, isWarehouseRent);

    /// <summary>
    /// MS-02: Menge einer Zeile. Rüstschein: bestellte Menge. Lieferschein: Liefermenge, eine Zeile ohne
    /// Liefermenge entfällt; in den Bereichen mit bestellter Menge (MS-03) die bestellte Menge und alle
    /// Zeilen. Leerer Schein: keine Menge (0). Eine Menge 0 wird leer gedruckt.
    /// </summary>
    /// <returns>Die gedruckte Menge; <c>null</c> = die Zeile entfällt.</returns>
    public static decimal? PrintedQuantity(MaterialSlipVariant variant, bool showOrderedQuantity, decimal quantity, decimal deliveredQuantity) => variant switch
    {
        MaterialSlipVariant.Picking => quantity,
        MaterialSlipVariant.Delivery when showOrderedQuantity => quantity,
        MaterialSlipVariant.Delivery => deliveredQuantity != 0m ? deliveredQuantity : null,
        _ => 0m,
    };

    /// <summary>MS-04: Zusatz zum Zeilentext, « (V)» bei Verkauf, « (M)» bei Miete, sonst leer.</summary>
    public static string KindSuffix(PriceLineKind kind) => kind switch
    {
        PriceLineKind.Sales => " (V)",
        PriceLineKind.Rent => " (M)",
        _ => string.Empty,
    };

    /// <summary>MS-05: Zeilen der linken Hälfte, die erste Hälfte aufgerundet: (n + 1) / 2.</summary>
    public static int LeftColumnRows(int lineCount) => lineCount <= 0 ? 0 : (lineCount + 1) / 2;

    /// <summary>
    /// MS-06: Titel. Rüstschein «Rüstschein», Lieferschein «Lieferschein», leerer Schein «Material»;
    /// eine Etappe mit dem Kennzeichen «Rücknahme» heisst immer «Rücknahme».
    /// </summary>
    public static string Title(MaterialSlipVariant variant, bool isReturn)
    {
        if (isReturn)
        {
            return ReturnTitle;
        }

        return variant switch
        {
            MaterialSlipVariant.Picking => "Rüstschein",
            MaterialSlipVariant.Delivery => "Lieferschein",
            _ => "Material",
        };
    }

    /// <summary>
    /// MS-07: Nummer des Scheins «&lt;Auftrag&gt;-M&lt;Etappe&gt;» (<c>Materialschein.lst:305</c>).
    /// </summary>
    /// <param name="orderNumber">Die Auftragsnummer in Schreibweise, z. B. «300-00001».</param>
    /// <param name="taskNumber">Die Nummer der Etappe.</param>
    public static string SlipNumber(string orderNumber, int taskNumber) =>
        string.IsNullOrWhiteSpace(orderNumber)
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $"{orderNumber.Trim()}-M{taskNumber}");

    /// <summary>
    /// MS-07: Eine Nummer mit der des Referenzauftrags davor, «&lt;Referenz&gt; / &lt;eigene&gt;»; ohne
    /// Referenz nur die eigene. Die Referenz ist nur gesetzt, wenn der Referenzauftrag zu einem anderen
    /// Dossier gehört (<c>usp_ORDE_LL_InitOrderTaskDeliveryNote.sql:189-233</c>).
    /// </summary>
    public static string WithReference(string own, string? reference)
    {
        var mine = own?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(reference))
        {
            return mine;
        }

        return mine.Length == 0 ? reference.Trim() : $"{reference.Trim()} / {mine}";
    }

    /// <summary>
    /// MS-07: Zeigt der Schein den Referenzauftrag? Nur wenn beide Aufträge ein Dossier haben und es
    /// verschiedene sind (gleiches Dossier oder Referenz ohne Dossier: nur die eigenen Nummern).
    /// </summary>
    public static bool ShowsReference(Guid? dossierId, Guid? referenceDossierId) =>
        dossierId is { } own && referenceDossierId is { } reference && own != Guid.Empty && reference != Guid.Empty && own != reference;

    /// <summary>
    /// MS-08: Ausführungsdatum wie im Original (<c>Materialschein.lst:2409</c>, «%D, %d. %M %y»):
    /// «Dienstag, 1. Dezember 2026», bei mehreren Tagen «von – bis».
    /// </summary>
    public static string ExecutionDate(DateOnly dateFrom, DateOnly? dateTo)
    {
        var from = LongDate(dateFrom);
        return dateTo is { } to && to != dateFrom ? $"{from} – {LongDate(to)}" : from;
    }

    /// <summary>
    /// MS-09: Dauer = (Depot-Zeit bis − Depot-Zeit von) in Stunden − Pause, nur wenn beide Zeiten gesetzt
    /// sind und das Ergebnis grösser als 0 ist (berichtigt F-Ms-08: ohne Depot-Zeiten, aber mit Pause,
    /// druckte das Original «ca. -0.5 Std.»). Die Zeiten zählen am selben Tag wie im Original
    /// (<c>DATEDIFF(mi, …)</c>); über Mitternacht ergibt das nichts.
    /// </summary>
    /// <returns>Die Dauer in Stunden; <c>null</c> = nicht gedruckt.</returns>
    public static decimal? DurationHours(TimeOnly? depotFrom, TimeOnly? depotTo, decimal breakHours)
    {
        if (depotFrom is not { } from || depotTo is not { } to)
        {
            return null;
        }

        var minutes = (decimal)(to.ToTimeSpan() - from.ToTimeSpan()).TotalMinutes;
        var hours = (minutes / 60m) - breakHours;
        return hours > 0m ? decimal.Round(hours, 2, MidpointRounding.AwayFromZero) : null;
    }

    /// <summary>
    /// MS-10: Zeitrahmen (<c>Materialschein.lst:2605</c>). Ohne Depot-Zeit der Datum/Zeit-Text der Etappe
    /// (auch wenn eine Kunden-Zeit gesetzt ist). Mit Depot-Zeit: ungleich der Kunden-Zeit «06:30 h ab
    /// Dispo, 07:00 h vor Ort», gleich «07:00 h vor Ort», ohne Kunden-Zeit «06:30 h ab Dispo» (berichtigt:
    /// das Original druckte «06:30 h ab Dispo,  h vor Ort»).
    /// </summary>
    public static string TimeFrame(TimeOnly? depotFrom, TimeOnly? customerFrom, string dateTimeText)
    {
        if (depotFrom is not { } depot)
        {
            return dateTimeText?.Trim() ?? string.Empty;
        }

        if (customerFrom is not { } customer)
        {
            return $"{Clock(depot)} h ab Dispo";
        }

        return depot == customer
            ? $"{Clock(customer)} h vor Ort"
            : $"{Clock(depot)} h ab Dispo, {Clock(customer)} h vor Ort";
    }

    /// <summary>V-01: Status der gedruckten Materialpositionen nach dem Druck; <c>null</c> = keiner.</summary>
    public static int? PositionStatusAfterPrint(MaterialSlipVariant variant) => variant switch
    {
        MaterialSlipVariant.Picking => OrderStatusRules.Ready,
        MaterialSlipVariant.Delivery => OrderStatusRules.DeliverySlipPrinted,
        _ => null,
    };

    /// <summary>V-01: Status der Etappe nach dem Druck (nur der Lieferschein, auch ohne gedruckte Zeile); <c>null</c> = keiner.</summary>
    public static int? TaskStatusAfterPrint(MaterialSlipVariant variant) => variant switch
    {
        MaterialSlipVariant.Delivery => OrderStatusRules.DeliverySlipPrinted,
        _ => null,
    };

    private static string Clock(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    private static string LongDate(DateOnly date) => date.ToString("dddd, d. MMMM yyyy", _swissGerman);
}
