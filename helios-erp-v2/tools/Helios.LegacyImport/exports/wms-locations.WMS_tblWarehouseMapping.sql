-- Export für «Helios.LegacyImport wms-locations» (Entwurf WMS-Kern 3.7, 7.3): der Baum der WMS-Datenbank aus
-- tblWarehouseMapping, nur die Arten 1 bis 4 (Lagerhaus, Stockwerk, Gestell, Fach); die Bestandszeilen (Art 7)
-- liefert wms-stock. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-locations; Ergebnis als
-- <Export-Ordner>/WMS_tblWarehouseMapping.json. Gelöschte Zeilen sind enthalten. Sortiert nach Art und
-- Schlüssel, damit jeder übergeordnete Ort vor seinen Kindern steht.
SELECT
    DB_NAME() AS strSourceDb,
    M.intMappingID,
    M.intParentID,
    M.intElementID,
    M.intType,
    M.intCompanyID,
    M.dbStatus,
    M.dtmCreatedDate,
    CU.strUserName AS strCreatedByName,
    M.dtmUpdatedDate,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblWarehouseMapping AS M
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = M.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = M.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti' AND M.intType IN (1, 2, 3, 4)
ORDER BY M.intType, M.intMappingID;
