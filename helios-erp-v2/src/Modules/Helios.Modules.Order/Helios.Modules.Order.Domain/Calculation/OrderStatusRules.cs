namespace Helios.Modules.Order.Domain.Calculation;

/// <summary>
/// Status von Auftrag, Etappe und Position (Liste 1092) und was er erlaubt: Anheben,
/// ausdrückliche Rücksetzungen, Bearbeiten und Löschen. Die Zahlenwerte bleiben wie im Original,
/// weil Listen, Papiere und Schnittstellen auf Bereiche vergleichen. Kopf, Etappe und Position
/// führen je ein eigenes Statusfeld.
/// </summary>
/// <remarks>
/// Fundstelle: <c>docs/geschaeft/auftrag-entwurf.md</c>, Abschnitt 3.9, R-36 bis R-38, F-10.
/// Der Kopf ist statusunabhängig bearbeitbar; gesperrt wird er nur nach R-33 und R-34.
/// </remarks>
public static class OrderStatusRules
{
    /// <summary>15 «Auftrag erfasst»: Anlage, Übernahme, Kopie; auch nach Aufheben der Disposition.</summary>
    public const int Captured = 15;

    /// <summary>20 «bereitgestellt» (Etappe) bzw. «Rüstschein gedruckt» (Position).</summary>
    public const int Ready = 20;

    /// <summary>21 «Lagerausgang gebucht» (Position, Etappe; laut A06 11.1). Liste 1092 nennt den Wert «Auftrag bestätigt».</summary>
    public const int WarehouseIssued = 21;

    /// <summary>22 «Lieferschein gedruckt» (Position, Etappe).</summary>
    public const int DeliverySlipPrinted = 22;

    /// <summary>Höchster Status, bei dem eine Etappe samt Unterlisten bearbeitbar ist (<c>X:1193-1198</c>).</summary>
    public const int LastEditableTaskStatus = 24;

    /// <summary>25 «disponiert» (Etappe, Kopf).</summary>
    public const int Dispatched = 25;

    /// <summary>26 «Auftragsschein gedruckt» (Etappe).</summary>
    public const int PaperPrinted = 26;

    /// <summary>30 «rückgemeldet» (Kopf, Etappe, Position); auch nach Löschen einer Rechnung.</summary>
    public const int Reported = 30;

    /// <summary>35 «Rechnung erfasst» (Kopf, Position).</summary>
    public const int InvoiceCaptured = 35;

    /// <summary>40 «Rechnung abgeschlossen» (Kopf, Position).</summary>
    public const int InvoiceClosed = 40;

    /// <summary>45 «Rechnung transferiert» (Kopf, Position).</summary>
    public const int InvoiceTransferred = 45;

    /// <summary>99 «als fakturiert markiert» (Position; im Dossier gesetzt).</summary>
    public const int MarkedInvoiced = 99;

    /// <summary>
    /// Ein Auftrag ist löschbar, solange jede Etappe einen Status unter diesem Wert hat
    /// (<c>usp_ORDE_DeleteOrder.sql:35</c>).
    /// </summary>
    public const int OrderDeletableBelow = 17;

    /// <summary>
    /// Anheben: Der Status steigt, sinkt aber nie (<c>neu = max(alt, ziel)</c>), wie
    /// <c>usp_ORDE_SaveOrderScheduling.sql:158</c> und <c>usp_ORDE_SavePostOrder.sql:503</c>.
    /// Senken nur über die ausdrücklichen Rücksetzungen (<see cref="CanResetToCaptured"/>,
    /// <see cref="CanResetToReported"/>).
    /// </summary>
    /// <param name="current">Bisheriger Status.</param>
    /// <param name="target">Gewünschter Status.</param>
    /// <returns>Der höhere der beiden Werte.</returns>
    public static int Raise(int current, int target) => Math.Max(current, target);

    /// <summary>
    /// R-36: Eine Etappe ist bearbeitbar bei 15 ≤ Status ≤ 24; das gilt auch für ihre Positionen,
    /// Adressen, Bedarfe und Zuteilungen (<c>X:1193-1198</c>). Sonst lehnt der Server Änderungen mit
    /// Meldung ab (das Original verwarf sie stillschweigend, F-08).
    /// </summary>
    /// <param name="status">Status der Etappe.</param>
    /// <returns><c>true</c>, wenn die Etappe bearbeitet werden darf.</returns>
    public static bool IsTaskEditable(int status) => status is >= Captured and <= LastEditableTaskStatus;

    /// <summary>R-37: Eine Etappe ist ab Status 25 nicht mehr löschbar (<c>M:574-584</c>).</summary>
    /// <param name="status">Status der Etappe.</param>
    /// <returns><c>true</c>, wenn die Etappe gelöscht werden darf.</returns>
    public static bool IsTaskDeletable(int status) => status < Dispatched;

    /// <summary>
    /// R-38: Ein Auftrag ist löschbar, wenn jede seiner (nicht gelöschten) Etappen einen Status
    /// unter 17 hat. Berichtigt (F-10): Ein Auftrag ohne Etappe ist löschbar; im Original war er es
    /// nicht, weil <c>MAX(intStatus)</c> dann leer ist.
    /// </summary>
    /// <param name="taskStatuses">Status der nicht gelöschten Etappen.</param>
    /// <returns><c>true</c>, wenn der Auftrag gelöscht werden darf.</returns>
    public static bool IsOrderDeletable(IEnumerable<int> taskStatuses)
    {
        ArgumentNullException.ThrowIfNull(taskStatuses);
        return taskStatuses.All(status => status < OrderDeletableBelow);
    }

    /// <summary>
    /// Rücksetzung auf 15, wenn die Disposition die Sperre einer Etappe aufhebt
    /// (<c>usp_ORDE_SaveScheduling.sql:413-420</c>). Erlaubt ab 15 und vor «rückgemeldet»; eine
    /// rückgemeldete oder verrechnete Etappe setzt die Disposition nicht zurück (Annahme: das
    /// Original setzt ohne Bedingung auf 15).
    /// </summary>
    /// <param name="status">Bisheriger Status.</param>
    /// <returns><c>true</c>, wenn auf <see cref="Captured"/> zurückgesetzt werden darf.</returns>
    public static bool CanResetToCaptured(int status) => status is >= Captured and < Reported;

    /// <summary>
    /// Rücksetzung auf 30, wenn eine Rechnung gelöscht wird (<c>usp_INVO_DeleteInvoice.sql:103-112</c>).
    /// Erlaubt bei den Status der Rechnung, 35 bis 45 (Annahme: das Original setzt ohne Bedingung).
    /// </summary>
    /// <param name="status">Bisheriger Status von Kopf oder Position.</param>
    /// <returns><c>true</c>, wenn auf <see cref="Reported"/> zurückgesetzt werden darf.</returns>
    public static bool CanResetToReported(int status) => status is >= InvoiceCaptured and <= InvoiceTransferred;
}
