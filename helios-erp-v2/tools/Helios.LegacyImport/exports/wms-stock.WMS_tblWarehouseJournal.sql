-- Export für «Helios.LegacyImport wms-stock» (Entwurf WMS-Kern 7.3, A-WK-05): Lagerjournal der WMS-Datenbank
-- aus tblWarehouseJournal (rund 29'000 Zeilen), alle Jahre, dieselben Spalten wie
-- exports/warehouse-movements.tblWarehouseJournal.sql. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti
-- --only wms-stock; Ergebnis als <Export-Ordner>/WMS_tblWarehouseJournal.json. Gelöschte Zeilen sind
-- enthalten. Sortiert nach intJournalID: Die Übernahme zählt die Zeilen eines Vorgangs (intQueueID) in dieser
-- Reihenfolge. Nicht exportiert: intPurchaseID, intDetailID, strSerialNo (die Seriennummern führt das
-- Seriennummer-Journal), IsPrinted.
SELECT
    DB_NAME() AS strSourceDb,
    J.intJournalID,
    J.intItemID,
    J.intOrderDID,
    OD.intOrderID,
    OD.intOrderTaskID,
    J.intMoveType,
    J.decQty,
    J.intWarehouseIDFrom,
    J.intWFloorIDFrom,
    J.intWRackIDFrom,
    J.intWBinIDFrom,
    J.intWarehouseIDTo,
    J.intWFloorIDTo,
    J.intWRackIDTo,
    J.intWBinIDTo,
    J.strText,
    J.dtmMoveDate,
    J.dtmMoveTime,
    J.intUserID,
    U.strUserName,
    J.intCustomerID,
    J.intQueueID,
    J.intCompanyID,
    J.dbStatus,
    J.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    J.dtmCreatedDate,
    J.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    J.dtmUpdatedDate
FROM dbo.tblWarehouseJournal AS J
LEFT OUTER JOIN dbo.tblOrderDetail AS OD ON OD.intOrderDID = J.intOrderDID AND J.intOrderDID <> 0
LEFT OUTER JOIN dbo.tblUser AS U ON U.intUserID = J.intUserID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = J.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = J.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY J.intJournalID;
