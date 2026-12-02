-- Export für die Datenübernahme «Lager» (Helios.LegacyImport warehouse-inventories; Entwurf Lager 7):
-- Inventurzeilen aus tblWarehouseInventoryDetail (heute 0 Zeilen), alle Firmen und auch gelöschte.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblWarehouseInventoryDetail.json speichern (Liste flacher
-- Objekte; ohne Zeilen eine leere Liste).
SELECT
    D.intWarehouseInventoryDID,
    D.intWarehouseInventoryID,
    D.intMappingID,
    D.intItemID,
    D.decQty,
    D.decUpdatedQty,
    D.intMoveType,
    D.intStatus,
    D.intCompDepID,
    D.intCompanyID,
    D.dbStatus,
    D.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    D.dtmCreatedDate,
    D.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    D.dtmUpdatedDate
FROM dbo.tblWarehouseInventoryDetail AS D
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = D.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = D.intUpdatedBy
ORDER BY D.intWarehouseInventoryDID;
