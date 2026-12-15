-- Export für «Helios.LegacyImport wms-locations» (Entwurf WMS-Kern 3.7, 7.3): Stockwerke der WMS-Datenbank
-- (Art 2) mit Kürzel. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-locations; Ergebnis als
-- <Export-Ordner>/WMS_tblWarehouseFloor.json. Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    F.intWFloorID,
    F.strFloorName,
    F.strAbbr,
    F.decVolume,
    F.intCompanyID,
    F.dbStatus,
    F.dtmCreatedDate,
    CU.strUserName AS strCreatedByName,
    F.dtmUpdatedDate,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblWarehouseFloor AS F
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = F.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = F.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY F.intWFloorID;
