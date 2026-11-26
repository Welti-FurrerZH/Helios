namespace Helios.Modules.Order.Domain.Calculation;

/// <summary>
/// Die vier Zeiten einer Etappe (Depot von, Depot bis, Kunde von, Kunde bis) und die Dauer des
/// Depot-Fensters als Faktor einer Dienstleistung. Reine Funktionen ohne Uhr und Datenbank.
/// </summary>
/// <remarks>
/// Fundstelle: <c>docs/geschaeft/auftrag-entwurf.md</c>, Abschnitt 4.7 (R-30, R-31) und 4.1 (R-09).
/// Original: Range <c>OrderTaskTimeRange</c> (<c>Order.resolved.xml:1223</c>) mit
/// <c>xsRange.ValidateTime1..3</c>, Schalter «Depot» in <c>xsOrderManager.TimeActive_CheckedChanged</c>
/// (<c>M:2566-2610</c>), Stunden in <c>xsOrderManager.Detail_ListChanged</c> (<c>M:2308-2335</c>).
/// </remarks>
public static class TaskTimeWindow
{
    /// <summary>
    /// Raster der Zeitauswahl in Minuten. Original: <c>FillTimeTable {tblTimeList 15 false}</c>
    /// (<c>Order.resolved.xml:356</c>); die Auswahllisten bieten nur Viertelstunden an.
    /// </summary>
    public const int RasterMinutes = 15;

    /// <summary>
    /// Stellen, mit denen der Faktor einer Position gespeichert wird (<c>decHRPeriod decimal(10,2)</c>,
    /// Entwurf 3.4). <see cref="DepotHours"/> liefert den Faktor bereits so, wie er gespeichert wird.
    /// </summary>
    public const int FactorDecimals = 2;

    /// <summary>
    /// Vorgabe «von» beim Einschalten von «Depot»: 06:30 (Original: <c>OrderManager timestart</c>,
    /// <c>Order.resolved.xml:1548</c>). Der Host kann sie über <c>Helios:Order:DefaultStartTime</c> ersetzen.
    /// </summary>
    public static readonly TimeOnly DefaultStart = new(6, 30);

    /// <summary>
    /// Vorgabe «bis» beim Einschalten von «Depot»: 18:00 (Original: <c>OrderManager timestop</c>,
    /// <c>Order.resolved.xml:1548</c>). Der Host kann sie über <c>Helios:Order:DefaultStopTime</c> ersetzen.
    /// </summary>
    public static readonly TimeOnly DefaultStop = new(18, 0);

    /// <summary>
    /// R-30: bringt die vier Zeiten in die Reihenfolge Depot von ≤ Kunde von ≤ Kunde bis ≤ Depot bis,
    /// genau wie das Original (<c>xsRange.ValidateTime1..3</c>, A13 3.4):
    /// <list type="number">
    /// <item>Depot bis vor Depot von → Depot bis := Depot von.</item>
    /// <item>Kunde von ausserhalb von Depot von bis Depot bis → Kunde von := Depot von.</item>
    /// <item>Kunde bis ausserhalb von Kunde von bis Depot bis → Kunde bis := Depot bis.</item>
    /// </list>
    /// Eine Kundenzeit ausserhalb des Depot-Fensters fällt also nicht auf die nähere Grenze, sondern
    /// öffnet das Kundenfenster auf das ganze Depot-Fenster. Werte innerhalb der Reihenfolge bleiben
    /// unverändert. Das Raster prüft <see cref="IsOnRaster"/>, nicht diese Funktion.
    /// </summary>
    /// <param name="depotFrom">Depot von (Original <c>dtmGrossTimeFrom</c>).</param>
    /// <param name="depotTo">Depot bis (Original <c>dtmGrossTimeTo</c>).</param>
    /// <param name="customerFrom">Kunde von (Original <c>dtmTimeFrom</c>).</param>
    /// <param name="customerTo">Kunde bis (Original <c>dtmTimeTo</c>).</param>
    /// <returns>Die vier Zeiten in gültiger Reihenfolge.</returns>
    public static (TimeOnly DepotFrom, TimeOnly DepotTo, TimeOnly CustomerFrom, TimeOnly CustomerTo) Normalize(
        TimeOnly depotFrom,
        TimeOnly depotTo,
        TimeOnly customerFrom,
        TimeOnly customerTo)
    {
        if (depotTo < depotFrom)
        {
            depotTo = depotFrom;
        }

        if (customerFrom < depotFrom || customerFrom > depotTo)
        {
            customerFrom = depotFrom;
        }

        if (customerTo < customerFrom || customerTo > depotTo)
        {
            customerTo = depotTo;
        }

        return (depotFrom, depotTo, customerFrom, customerTo);
    }

    /// <summary>
    /// R-30 für die Felder der Etappe, die leer sein dürfen. Fehlt eine der beiden Depot-Zeiten, hat
    /// die Etappe keine Zeit, und alle vier sind leer (Original: beide Depot-Zeiten 00:00 = «keine Zeit»,
    /// <c>M:2508-2528</c>). Sonst gilt eine fehlende Kundenzeit wie im Original 00:00: Kunde von wird
    /// Depot von, Kunde bis wird Depot bis; danach <see cref="Normalize"/>. Wer eine unvollständige
    /// Eingabe mit Meldung ablehnen will, prüft das vorher.
    /// </summary>
    /// <param name="depotFrom">Depot von oder leer.</param>
    /// <param name="depotTo">Depot bis oder leer.</param>
    /// <param name="customerFrom">Kunde von oder leer.</param>
    /// <param name="customerTo">Kunde bis oder leer.</param>
    /// <returns>Vier leere Zeiten oder vier Zeiten in gültiger Reihenfolge.</returns>
    public static (TimeOnly? DepotFrom, TimeOnly? DepotTo, TimeOnly? CustomerFrom, TimeOnly? CustomerTo) NormalizeOptional(
        TimeOnly? depotFrom,
        TimeOnly? depotTo,
        TimeOnly? customerFrom,
        TimeOnly? customerTo)
    {
        if (depotFrom is not { } from || depotTo is not { } to)
        {
            return (null, null, null, null);
        }

        var times = Normalize(from, to, customerFrom ?? from, customerTo ?? to);
        return (times.DepotFrom, times.DepotTo, times.CustomerFrom, times.CustomerTo);
    }

    /// <summary>
    /// R-31: Schalter «Depot». Eingeschaltet setzt er alle vier Zeiten auf die Vorgaben (Depot und
    /// Kunde je von = <paramref name="defaultStart"/>, bis = <paramref name="defaultStop"/>) und
    /// bringt sie in die Reihenfolge nach <see cref="Normalize"/>; ausgeschaltet leert er alle vier.
    /// Original: <c>M:2584-2608</c>.
    /// </summary>
    /// <param name="isActive">Ob «Depot» eingeschaltet wird.</param>
    /// <param name="defaultStart">Vorgabe «von», üblich <see cref="DefaultStart"/>.</param>
    /// <param name="defaultStop">Vorgabe «bis», üblich <see cref="DefaultStop"/>.</param>
    /// <returns>Die vier Zeiten der Etappe.</returns>
    public static (TimeOnly? DepotFrom, TimeOnly? DepotTo, TimeOnly? CustomerFrom, TimeOnly? CustomerTo) ApplyDepotSwitch(
        bool isActive,
        TimeOnly defaultStart,
        TimeOnly defaultStop)
    {
        if (!isActive)
        {
            return (null, null, null, null);
        }

        var times = Normalize(defaultStart, defaultStop, defaultStart, defaultStop);
        return (times.DepotFrom, times.DepotTo, times.CustomerFrom, times.CustomerTo);
    }

    /// <summary>
    /// R-30: ob eine Zeit im 15-Minuten-Raster liegt (volle Viertelstunde, ohne Sekunden).
    /// </summary>
    /// <param name="time">Die zu prüfende Zeit.</param>
    /// <returns><c>true</c> für 00:00, 00:15, …, 23:45.</returns>
    public static bool IsOnRaster(TimeOnly time) =>
        time.Ticks % (RasterMinutes * TimeSpan.TicksPerMinute) == 0;

    /// <summary>
    /// R-09: Faktor einer neuen Dienstleistung = Dauer des Depot-Fensters in Stunden,
    /// <c>(Stunden × 60 + Minuten) / 60</c> der Differenz Depot bis − Depot von; angebrochene Minuten
    /// (Sekunden) zählen wie im Original nicht. 0 ohne Zeit oder wenn bis ≤ von (kein Fenster über
    /// Mitternacht; R-30 lässt keines zu). Das Ergebnis ist kaufmännisch auf
    /// <see cref="FactorDecimals"/> Stellen gerundet, damit die Zeilenrechnung mit dem Wert rechnet,
    /// der gespeichert wird (das Original rechnete in der Maske mit dem ungerundeten Wert und
    /// speichert ihn auf zwei Stellen). Ganze Minuten ergeben nie eine Mitte zwischen zwei Stellen.
    /// </summary>
    /// <param name="from">Depot von oder leer.</param>
    /// <param name="to">Depot bis oder leer.</param>
    /// <returns>Stunden mit höchstens zwei Stellen, nie negativ.</returns>
    public static decimal DepotHours(TimeOnly? from, TimeOnly? to)
    {
        if (from is not { } start || to is not { } end || end <= start)
        {
            return 0m;
        }

        var wholeMinutes = (end.Ticks - start.Ticks) / TimeSpan.TicksPerMinute;
        return decimal.Round(wholeMinutes / 60m, FactorDecimals, MidpointRounding.AwayFromZero);
    }
}
