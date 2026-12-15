-- Export für «Helios.LegacyImport wms-stock» (Entwurf WMS-Kern 7.3): Bestände der WMS-Datenbank aus
-- tblWarehouseDetail mit ihrer Zuordnung im Baum (tblWarehouseMapping Art 7; intParentID ist die Zuordnung des
-- Fachs), dieselben Spalten wie exports/warehouse-stock.tblWarehouseDetail.sql. Nur lesend. Aufruf nur mit
-- --db XS_WMS_DATA_Welti --only wms-stock; Ergebnis als <Export-Ordner>/WMS_tblWarehouseDetail.json.
-- Gelöschte Zeilen sind enthalten. Eine Bestandszeile mit zwei Zuordnungen erscheint zweimal; die Übernahme
-- wählt eine und nennt den Schlüssel im Bericht.
SELECT
    DB_NAME() AS strSourceDb,
    D.intDetailID,
    D.intItemID,
    D.decQty,
    D.decQtyReserved,
    D.intRentAcountID,
    D.intCompanyID,
    D.dbStatus,
    D.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    D.dtmCreatedDate,
    D.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    D.dtmUpdatedDate,
    M.intMappingID,
    M.intParentID,
    M.dbStatus AS strMappingStatus
FROM dbo.tblWarehouseDetail AS D
LEFT OUTER JOIN dbo.tblWarehouseMapping AS M ON M.intType = 7 AND M.intElementID = D.intDetailID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = D.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = D.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY M.intParentID, D.intItemID, D.intDetailID;
