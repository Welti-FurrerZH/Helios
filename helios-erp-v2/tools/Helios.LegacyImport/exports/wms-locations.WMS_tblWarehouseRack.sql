-- Export für «Helios.LegacyImport wms-locations» (Entwurf WMS-Kern 3.7, 7.3): Gestelle der WMS-Datenbank
-- (Art 3) mit Kürzel und Zahl der Palettenplätze (intQtyPalette). Nur lesend. Aufruf nur mit
-- --db XS_WMS_DATA_Welti --only wms-locations; Ergebnis als <Export-Ordner>/WMS_tblWarehouseRack.json.
-- Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    R.intWRackID,
    R.strRackName,
    R.strAbbr,
    R.decVolume,
    R.intQtyPalette,
    R.intCompanyID,
    R.dbStatus,
    R.dtmCreatedDate,
    CU.strUserName AS strCreatedByName,
    R.dtmUpdatedDate,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblWarehouseRack AS R
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = R.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = R.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY R.intWRackID;
