-- Export für die Datenübernahme «Mietkonto» (Helios.LegacyImport rent-accounts; Entwurf Mietkonto 7.3):
-- Positionen aus tblCustRentAccountDetail (rund 75'000), auch gelöschte. Nur lesend. Ergebnis als
-- <Export-Ordner>/tblCustRentAccountDetail.json speichern (Liste flacher Objekte).
--
-- Dazu: Kennzeichen von Auftrag, Etappe und Position (fehlt, gelöscht), Auftrags-, Etappen- und
-- Dossiernummer (nur für den Bericht), Art und «Lagermiete» der Artikelgruppe und «Seriennummer» des
-- Artikels (Ersatz, wenn der Artikel im neuen System fehlt) und die Summen des Journals (nur Vergleich im
-- Bericht).
--
-- «Fakturiert bis» (LegacyBilledThrough) über die nicht gelöschten Rechnungsperioden aller Rechnungen
-- und Jahre (Grundlage usp_INVOv3_InitInvoiceMakeRentItem.sql:264-284, dort ebenfalls
-- IIP.dbStatus <> 'D'; die Rechnungen werden erst ab 2020 übernommen, Register C-067, das «bis» trägt
-- die Zeit davor). Wie im Original zählen nur Perioden derselben Firma wie die Position
-- (IIP.intCompanyID = @intCompanyID, Zeile 276; hier über den Join DD): Perioden einer anderen oder
-- ohne Firma zählen nicht, ihre Anzahl steht in intOtherCompanyPeriodCount (Befund). Abweichend vom
-- Original (Prüfbericht Mietperioden, Abschnitt 4):
--
-- * Fehler A: Eine Periode ohne eigenes «bis» zählt mit dem Bis-Datum ihrer Rechnungszeile, sonst mit
--   dem Periodenende der Rechnung: MAX(COALESCE(IIP.dtmDateTo, ID.dtmDateTo, I.dtmPeriodEndDate)).
--   Leer heisst NULL oder ein Datum vor 1901 (Leerwert 01.01.1900 des Altsystems, wie
--   OrderLegacyValues.Date). IsLastDateToFallback = 1: das Ersatzdatum bestimmt den Tag von dtmLastDateTo;
--   intUndatedPeriodCount: so viele gezählte Perioden haben kein eigenes «bis». Die Übernahme meldet
--   beides als Befund.
-- * Fehler C: Nur verbuchte Rechnungen zählen. «Verbucht» ist eine nicht gelöschte Rechnung im Status
--   40 «Rechnung abgeschlossen» oder 45 «Rechnung transferiert (abgeschlossen)» (Typgruppe 1092); der
--   Status 35 «Rechnung erfasst» ist der Entwurf. Das Original prüft «abgeschlossen» als
--   intStatus > 35 (usp_INVOv2_InitNewInvoice.sql:394, usp_INVOv2_InitGetInvoice.sql:420,
--   usp_PROJ_LL_GetOpenAkonto.sql:67), die Serie überschreibt nur Rechnungen ausser 45
--   (usp_INVOv3_SaveInvoiceSeries.sql:321-325). Andere oder leere Status liest die Bedingung wie die
--   Rechnungsübernahme (InvoiceLegacyValues.Status zu exports/invoices.tblInvoice.sql): mit Nummer
--   (intInvoiceNo > 0) verbucht, ohne Nummer Entwurf. So zählt hier genau, was Helios als definitiven
--   Beleg übernimmt. Nicht verbucht sind auch Perioden, deren Rechnung fehlt oder gelöscht ist oder
--   deren Rechnungszeile gelöscht ist. Ihr spätestes «bis» steht in dtmUnbookedLastDateTo (Befund,
--   wenn es weiter reicht).
-- * Fehler B: dtmLastLineDateFrom und decLastLineFactor beschreiben die Rechnungszeile der Periode,
--   die dtmLastDateTo bestimmt (bei Gleichstand die mit dem grössten Schlüssel): das früheste «von»
--   der verbuchten Perioden dieser Position auf der Zeile (ersatzweise das «von» der Zeile) und ihr
--   Faktor (decHRPeriod). Damit prüft die Übernahme, ob die Zeile die Zelle mit dem «bis» ganz
--   abgedeckt hat. Der Faktor kommt nur, wenn die Zeile zur Position gehört: gleicher Artikel
--   (ID.intItemID) und keine andere Auftragsposition (ID.intOrderDID leer oder gleich). Eine Zeile kann
--   Perioden weiterer Positionen tragen (Prüfbericht 8.2); der Faktor einer fremden Zeile belegt keine
--   Abdeckung. Sonst NULL: Der Wert bleibt, die Übernahme meldet ihn.
--
-- IsLastInvoice gilt nur noch für verbuchte Perioden.
SELECT
    D.intRentAccountDID,
    D.intRentAccountID,
    D.intItemID,
    D.intOrderID,
    D.intOrderTaskID,
    D.intOrderDID,
    D.decQty,
    D.decQtyReturned,
    D.dtmDateEntered,
    D.IsClosed,
    D.intCompDepID,
    D.intCompDepBraID,
    D.intCompanyID,
    D.dbStatus,
    CASE WHEN O.intOrderID IS NULL THEN 1 ELSE 0 END AS IsOrderMissing,
    CASE WHEN O.dbStatus = 'D' THEN 1 ELSE 0 END AS IsOrderDeleted,
    CASE WHEN T.dbStatus = 'D' THEN 1 ELSE 0 END AS IsTaskDeleted,
    CASE WHEN OD.intOrderDID IS NULL OR OD.dbStatus = 'D' THEN 1 ELSE 0 END AS IsPositionMissing,
    O.intOrderNo,
    T.intTaskNumber,
    P.intrProjectNo,
    IGR.intType AS intItemGroupType,
    IGR.IsWarehouseRent,
    ITM.IsSerialNo,
    J.decQtyIn,
    J.decQtyOut,
    J.intJournalCount,
    IP.dtmLastDateTo,
    IP.IsLastDateToFallback,
    IP.intUndatedPeriodCount,
    IP.dtmLastLineDateFrom,
    IP.decLastLineFactor,
    IP.dtmUnbookedLastDateTo,
    IP.intOtherCompanyPeriodCount,
    IP.IsLastInvoice,
    D.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    D.dtmCreatedDate,
    D.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    D.dtmUpdatedDate
FROM dbo.tblCustRentAccountDetail AS D
LEFT OUTER JOIN dbo.tblOrder AS O ON O.intOrderID = D.intOrderID
LEFT OUTER JOIN dbo.tblOrderTask AS T ON T.intOrderTaskID = D.intOrderTaskID
LEFT OUTER JOIN dbo.tblOrderDetail AS OD ON OD.intOrderDID = D.intOrderDID
LEFT OUTER JOIN dbo.tblProject AS P ON P.intProjectID = O.intProjectID
LEFT OUTER JOIN dbo.tblItem AS ITM ON ITM.intItemID = D.intItemID
LEFT OUTER JOIN dbo.tblItemGroup AS IGR ON IGR.intItemGrpID = ITM.intItemGrpID
LEFT OUTER JOIN (
    SELECT JJ.intRentAccountDID,
           SUM(CASE WHEN JJ.intMoveType = 1 THEN JJ.decQty ELSE 0 END) AS decQtyIn,
           SUM(CASE WHEN JJ.intMoveType = 1 THEN 0 ELSE JJ.decQty END) AS decQtyOut,
           COUNT(JJ.intRAJournalID) AS intJournalCount
    FROM dbo.tblCustRentAccountJournal AS JJ
    WHERE ISNULL(JJ.dbStatus, '') <> 'D'
    GROUP BY JJ.intRentAccountDID) AS J ON J.intRentAccountDID = D.intRentAccountDID
LEFT OUTER JOIN (
    -- Je Position: «fakturiert bis» und die Angaben für die Befunde (eine Zeile je Position).
    SELECT W.intRentAccountDID,
           MAX(CASE WHEN W.IsBooked = 1 THEN W.dtmTo END) AS dtmLastDateTo,
           CASE WHEN CAST(MAX(CASE WHEN W.IsBooked = 1 THEN W.dtmTo END) AS date)
                     > ISNULL(CAST(MAX(CASE WHEN W.IsBooked = 1 THEN W.dtmOwnTo END) AS date), '19000101')
                THEN 1 ELSE 0 END AS IsLastDateToFallback,
           SUM(CASE WHEN W.IsBooked = 1 AND W.dtmOwnTo IS NULL THEN 1 ELSE 0 END) AS intUndatedPeriodCount,
           MAX(CASE WHEN W.intBookedRank = 1 AND W.IsBooked = 1 THEN W.dtmLineFrom END) AS dtmLastLineDateFrom,
           MAX(CASE WHEN W.intBookedRank = 1 AND W.IsBooked = 1 THEN W.decLineFactor END) AS decLastLineFactor,
           MAX(CASE WHEN W.IsBooked = 0 AND W.IsOtherCompany = 0 THEN W.dtmTo END) AS dtmUnbookedLastDateTo,
           SUM(W.IsOtherCompany) AS intOtherCompanyPeriodCount,
           MAX(CASE WHEN W.IsBooked = 1 THEN W.IsLastInvoice END) AS IsLastInvoice
    FROM (
        -- Je Periode: Rang unter den Perioden gleicher Buchungsart (spätestes «bis» zuerst; leeres «bis»
        -- zuletzt) und das früheste «von» der verbuchten Perioden derselben Position auf derselben Zeile.
        SELECT B.intRentAccountDID,
               B.IsBooked,
               B.dtmOwnTo,
               B.dtmTo,
               B.decLineFactor,
               B.IsOtherCompany,
               B.IsLastInvoice,
               ROW_NUMBER() OVER (
                   PARTITION BY B.intRentAccountDID, B.IsBooked
                   ORDER BY CASE WHEN B.dtmTo IS NULL THEN 1 ELSE 0 END, B.dtmTo DESC, B.intInvoiceItemPeriodID DESC) AS intBookedRank,
               MIN(CASE WHEN B.IsBooked = 1 THEN B.dtmFrom END) OVER (
                   PARTITION BY B.intRentAccountDID, B.intInvoiceDID) AS dtmLineFrom
        FROM (
            -- Je nicht gelöschte Periode: eigenes «bis», «bis» mit Ersatz, «von» mit Ersatz, Faktor der
            -- Zeile (nur wenn sie zur Position gehört), Periode einer anderen Firma (DD fehlt) und ob die
            -- Rechnung verbucht ist (eine Periode einer anderen Firma zählt nie).
            SELECT IIP.intInvoiceItemPeriodID,
                   IIP.intRentAccountDID,
                   IIP.intInvoiceDID,
                   IIP.IsLastInvoice,
                   CASE WHEN IIP.dtmDateTo >= '19010101' THEN IIP.dtmDateTo END AS dtmOwnTo,
                   COALESCE(
                       CASE WHEN IIP.dtmDateTo >= '19010101' THEN IIP.dtmDateTo END,
                       CASE WHEN ID.dtmDateTo >= '19010101' THEN ID.dtmDateTo END,
                       CASE WHEN I.dtmPeriodEndDate >= '19010101' THEN I.dtmPeriodEndDate END) AS dtmTo,
                   COALESCE(
                       CASE WHEN IIP.dtmDateFrom >= '19010101' THEN IIP.dtmDateFrom END,
                       CASE WHEN ID.dtmDateFrom >= '19010101' THEN ID.dtmDateFrom END) AS dtmFrom,
                   CASE
                       WHEN ID.intItemID = DD.intItemID
                            AND (ISNULL(ID.intOrderDID, 0) <= 0 OR ISNULL(DD.intOrderDID, 0) <= 0 OR ID.intOrderDID = DD.intOrderDID)
                       THEN ID.decHRPeriod
                   END AS decLineFactor,
                   CASE WHEN DD.intRentAccountDID IS NULL THEN 1 ELSE 0 END AS IsOtherCompany,
                   CASE
                       WHEN DD.intRentAccountDID IS NULL THEN 0
                       WHEN I.intInvoiceID IS NULL OR I.dbStatus = 'D' OR ID.dbStatus = 'D' THEN 0
                       WHEN I.intStatus IN (40, 45) THEN 1
                       WHEN I.intStatus = 35 THEN 0
                       WHEN I.intInvoiceNo > 0 THEN 1
                       ELSE 0
                   END AS IsBooked
            FROM dbo.tblInvoiceItemPeriod AS IIP
            LEFT OUTER JOIN dbo.tblCustRentAccountDetail AS DD
                ON DD.intRentAccountDID = IIP.intRentAccountDID AND DD.intCompanyID = IIP.intCompanyID
            LEFT OUTER JOIN dbo.tblInvoiceDetail AS ID ON ID.intInvoiceDID = IIP.intInvoiceDID
            LEFT OUTER JOIN dbo.tblInvoice AS I ON I.intInvoiceID = COALESCE(ID.intInvoiceID, IIP.intInvoiceID)
            WHERE IIP.dbStatus <> 'D') AS B) AS W
    GROUP BY W.intRentAccountDID) AS IP ON IP.intRentAccountDID = D.intRentAccountDID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = D.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = D.intUpdatedBy
ORDER BY D.intRentAccountDID;
