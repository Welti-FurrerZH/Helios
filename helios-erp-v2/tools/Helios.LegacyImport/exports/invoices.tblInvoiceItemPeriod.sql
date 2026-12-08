-- Export für die Datenübernahme «Rechnung» (Helios.LegacyImport invoices): Perioden der
-- Mietpositionen aus tblInvoiceItemPeriod. Nur lesend. Ergebnis als
-- <Export-Ordner>/tblInvoiceItemPeriod.json speichern (Liste flacher Objekte). Der Befehl
-- «invoices» liest diese Datei zusammen mit tblInvoice.json und tblInvoiceDetail.json.
--
-- Eine Zeile je Periode (rund 76'000), auch gelöschte (dbStatus = 'D') und aller Firmen. Die
-- Übernahme übernimmt nur Perioden, deren Position sie übernimmt; die
-- übrigen zählt sie je Grund (Position im Altsystem gelöscht, Position fehlt, Position nicht
-- übernommen, z. B. Rechnung vor dem Stichjahr). Sortiert nach intInvoiceItemPeriodID.
--
-- IsLineMissing = 1: Die Position gibt es nicht mehr, weil das Altsystem Positionen beim
-- Speichern neu anlegt und die Periode den alten Schlüssel behält (Fehler E, rund 12'800
-- Zeilen). Die Übernahme ordnet eine solche Periode über intInvoiceID, intItemID, intOrderID
-- und, bei mehreren Zeilen, über dtmDateFrom, dtmDateTo und decQty einer Zeile derselben
-- Rechnung zu (InvoiceLegacyOrphanPeriods).
--
-- Verweise als Schlüssel des Altsystems: intInvoiceDID (tblInvoiceDetail), intInvoiceID
-- (tblInvoice), intOrderID (tblOrder), intItemID (tblItem). intRentAccountDID bleibt als Zahl
-- erhalten, bis das Mietkonto gebaut ist. intPeriod ist im Altsystem ganzzahlig. intDocumentNo
-- wird nicht gebraucht (steht an der Position).
SELECT
    P.intInvoiceItemPeriodID,
    P.intInvoiceDID,
    P.intInvoiceID,
    CASE WHEN ID.intInvoiceDID IS NULL THEN 1 ELSE 0 END AS IsLineMissing,
    CASE WHEN ID.dbStatus = 'D' THEN 1 ELSE 0 END AS IsLineDeleted,
    P.intOrderID,
    P.intItemID,
    P.intRentAccountDID,
    P.intPeriod,
    P.decQty,
    P.dtmDateFrom,
    P.dtmDateTo,
    P.IsLastInvoice,
    P.intCompanyID,
    P.dbStatus,
    P.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    P.dtmCreatedDate,
    P.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    P.dtmUpdatedDate
FROM dbo.tblInvoiceItemPeriod AS P
LEFT OUTER JOIN dbo.tblInvoiceDetail AS ID ON ID.intInvoiceDID = P.intInvoiceDID
LEFT OUTER JOIN dbo.tblUser AS createdBy ON createdBy.intUserID = P.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS updatedBy ON updatedBy.intUserID = P.intUpdatedBy
ORDER BY P.intInvoiceItemPeriodID;
