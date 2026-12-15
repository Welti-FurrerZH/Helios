-- Export für «Helios.LegacyImport wms-locations» (Entwurf WMS-Kern 3.7, 7.3): Lagerhäuser der WMS-Datenbank
-- (Art 1) mit Kürzel. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-locations; Ergebnis als
-- <Export-Ordner>/WMS_tblWarehouse.json. Gelöschte Zeilen sind enthalten. Die gespeicherten Summen
-- (intTotalRacks, intTotalBins, decTotalVolume, decTotalAvailable, decTotalOccupied) werden nicht übernommen.
SELECT
    DB_NAME() AS strSourceDb,
    W.intWarehouseID,
    W.strName,
    W.strAbbr,
    W.strAddress1,
    W.strAddress2,
    W.strCity,
    W.strState,
    W.strZip,
    W.intCountryID,
    W.strPhone,
    W.strFax,
    W.IsRepair,
    W.intCustomerID,
    W.intCompDepID,
    W.intCompanyID,
    W.dbStatus,
    W.dtmCreatedDate,
    CU.strUserName AS strCreatedByName,
    W.dtmUpdatedDate,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblWarehouse AS W
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = W.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = W.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY W.intWarehouseID;
