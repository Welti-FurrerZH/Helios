-- Export für «Helios.LegacyImport wms-pricing» (Entwurf WMS-Kern 3.10, 7.2): Distanzstufen der Preismodelle der WMS-Datenbank, alle
-- Spalten des Tabellenkopfs. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-pricing; Ergebnis als
-- <Export-Ordner>/WMS_tblItemPriceModelDistance.json. Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    D.intItemPriceModelDistanceID,
    D.strDescription,
    D.decKmFrom,
    D.decKmTo,
    D.IsShowWeb,
    D.intCompDepID,
    D.intCompanyID,
    D.dbStatus,
    D.dtmCreatedDate,
    D.dtmUpdatedDate,
    CU.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblItemPriceModelDistance AS D
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = D.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = D.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY D.intItemPriceModelDistanceID;
