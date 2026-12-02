-- Export für die Datenübernahme «Lager» (Helios.LegacyImport warehouse-inventories; Entwurf Lager 7):
-- Zählungen der Inventur aus tblWarehouseInventoryJournal, alle Firmen und auch gelöschte (2'970).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblWarehouseInventoryJournal.json speichern (Liste flacher
-- Objekte).
--
-- intMappingID ist die Zuordnung des gezählten Orts (0 = ohne Ort); strUserName ist der Zählende.
SELECT
    J.intInventoryJournalID,
    J.intWarehouseInventoryID,
    J.intWarehouseInventoryDID,
    J.intMappingID,
    J.intItemID,
    J.strSerialNo,
    J.decQty,
    J.intStatus,
    J.intUserID,
    U.strUserName,
    J.intCompDepID,
    J.intCompanyID,
    J.dbStatus,
    J.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    J.dtmCreatedDate,
    J.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    J.dtmUpdatedDate
FROM dbo.tblWarehouseInventoryJournal AS J
LEFT OUTER JOIN dbo.tblUser AS U ON U.intUserID = J.intUserID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = J.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = J.intUpdatedBy
ORDER BY J.intInventoryJournalID;
