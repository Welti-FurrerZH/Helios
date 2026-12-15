-- Export für «Helios.LegacyImport wms-locations» (Entwurf WMS-Kern 3.7, 7.3): Fächer der WMS-Datenbank (Art 4)
-- mit Kürzel und Massen in cm (decLength, decWidth, decHeight). Nur lesend. Aufruf nur mit
-- --db XS_WMS_DATA_Welti --only wms-locations; Ergebnis als <Export-Ordner>/WMS_tblWarehouseBin.json.
-- Gelöschte Zeilen sind enthalten. decVolumeOccupied wird nicht übernommen.
SELECT
    DB_NAME() AS strSourceDb,
    B.intWBinID,
    B.strBinName,
    B.strAbbr,
    B.decVolume,
    B.decLength,
    B.decWidth,
    B.decHeight,
    B.IsOZL,
    B.IsZFL,
    B.IsReserve,
    B.intCompanyID,
    B.dbStatus,
    B.dtmCreatedDate,
    CU.strUserName AS strCreatedByName,
    B.dtmUpdatedDate,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblWarehouseBin AS B
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = B.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = B.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY B.intWBinID;
