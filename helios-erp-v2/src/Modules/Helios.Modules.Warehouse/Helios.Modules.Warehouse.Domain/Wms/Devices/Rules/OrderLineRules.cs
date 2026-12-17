namespace Helios.Modules.Warehouse.Domain.Wms.Devices.Rules;

/// <summary>
/// Stand und Rückfragen eines Artikels auf einer Auftragsliste (Entwurf «Scanner-App» WR-S32 bis WR-S34; Original
/// <c>OrderMoveOutViewModel.cs:330-440</c>). Rein, ohne Datenzugriff; die Regeln der Funktionen (S3) rufen sie.
/// </summary>
public static class OrderLineRules
{
    /// <summary>
    /// WR-S32: Fremdartikel orange, Ist &gt; Soll orange, Ist = Soll grün (mit mindestens einem Scan), sonst offen
    /// (weiss). Den Stand «zwischengespeichert» (WR-S37) setzt die Regel «Auftrag Einlagern» selbst.
    /// </summary>
    public static OrderLineState StateOf(decimal ordered, decimal scanned, bool isForeign)
    {
        if (isForeign)
        {
            return OrderLineState.Foreign;
        }

        if (scanned > ordered)
        {
            return OrderLineState.Over;
        }

        return scanned > 0 && scanned == ordered ? OrderLineState.Complete : OrderLineState.Open;
    }

    /// <summary>
    /// WR-S33, WR-S34: welche Rückfrage ein Scan braucht.
    /// <list type="bullet">
    /// <item>Artikel nicht auf der Etappe: «Fremdartikel», einmal je Artikel (danach ohne Frage).</item>
    /// <item>Serienartikel: «Überbuchen» beim ersten Scan über Soll, danach ohne Frage.</item>
    /// <item>Mengenartikel: «Überbuchen» bei jeder Erhöhung über Soll. Das Original verglich nur die Menge des einen
    /// Codes mit dem Soll, nicht die Summe des Artikels, und fragte auch beim Verringern; hier zählt die Summe
    /// (<paramref name="scannedAfter"/>), Verringern fragt nie.</item>
    /// </list>
    /// </summary>
    /// <param name="isSerial">Serienartikel.</param>
    /// <param name="onTask">Der Artikel steht auf der Etappe.</param>
    /// <param name="ordered">Soll der Etappe.</param>
    /// <param name="scannedBefore">Summe des Artikels in der Liste vor dem Scan.</param>
    /// <param name="scannedAfter">Summe des Artikels in der Liste nach dem Scan.</param>
    /// <param name="overbookingAlreadyConfirmed">Eine Zeile des Artikels trägt schon die Bestätigung «Überbuchen».</param>
    /// <param name="foreignAlreadyConfirmed">Eine Zeile des Artikels trägt schon die Bestätigung «Fremdartikel».</param>
    public static ScanConfirmation NeedsConfirmation(
        bool isSerial,
        bool onTask,
        decimal ordered,
        decimal scannedBefore,
        decimal scannedAfter,
        bool overbookingAlreadyConfirmed,
        bool foreignAlreadyConfirmed)
    {
        if (!onTask)
        {
            return foreignAlreadyConfirmed ? ScanConfirmation.None : ScanConfirmation.ForeignItem;
        }

        if (scannedAfter <= ordered || scannedAfter <= scannedBefore)
        {
            return ScanConfirmation.None;
        }

        if (isSerial)
        {
            return overbookingAlreadyConfirmed ? ScanConfirmation.None : ScanConfirmation.Overbooking;
        }

        return ScanConfirmation.Overbooking;
    }
}
