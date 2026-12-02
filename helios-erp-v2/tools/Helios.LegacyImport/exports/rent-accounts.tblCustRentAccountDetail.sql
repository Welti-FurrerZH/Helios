-- Export für die Datenübernahme «Mietkonto» (Helios.LegacyImport rent-accounts; Entwurf Mietkonto 7.3):
-- Positionen aus tblCustRentAccountDetail (rund 75'000), auch gelöschte. Nur lesend. Ergebnis als
-- <Export-Ordner>/tblCustRentAccountDetail.json speichern (Liste flacher Objekte).
--
-- Dazu: Kennzeichen von Auftrag, Etappe und Position (fehlt, gelöscht), Auftrags-, Etappen- und
-- Dossiernummer (nur für den Bericht), Art und «Lagermiete» der Artikelgruppe und «Seriennummer» des
-- Artikels (Ersatz, wenn der Artikel im neuen System fehlt), die Summen des Journals (nur Vergleich im
-- Bericht) und das späteste «bis» der nicht gelöschten Rechnungsperioden aller Rechnungen und Jahre
-- (LegacyBilledThrough; Definition wie usp_INVOv3_InitInvoiceMakeRentItem.sql:264-284, dort ebenfalls
-- dbStatus <> 'D'). Die Rechnungen werden erst ab 2020 übernommen (Register C-067); das «bis» trägt
-- die Zeit davor.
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
    SELECT IIP.intRentAccountDID, MAX(IIP.dtmDateTo) AS dtmLastDateTo, MAX(IIP.IsLastInvoice) AS IsLastInvoice
    FROM dbo.tblInvoiceItemPeriod AS IIP
    WHERE IIP.dbStatus <> 'D'
    GROUP BY IIP.intRentAccountDID) AS IP ON IP.intRentAccountDID = D.intRentAccountDID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = D.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = D.intUpdatedBy
ORDER BY D.intRentAccountDID;
