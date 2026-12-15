-- Export für «Helios.LegacyImport wms-pricing» (Entwurf WMS-Kern 3.10, 7.2): Preismodelle je Lagerkunde der WMS-Datenbank, alle
-- Spalten des Tabellenkopfs. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-pricing; Ergebnis als
-- <Export-Ordner>/WMS_tblItemPriceModel.json. Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    P.intItemPriceModelID,
    P.strDescription,
    P.intCompDepID,
    P.intCompanyID,
    P.dbStatus,
    P.dtmCreatedDate,
    P.dtmUpdatedDate,
    CU.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblItemPriceModel AS P
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = P.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = P.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY P.intItemPriceModelID;
