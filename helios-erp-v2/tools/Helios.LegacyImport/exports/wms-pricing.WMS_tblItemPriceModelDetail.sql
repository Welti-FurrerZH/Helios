-- Export für «Helios.LegacyImport wms-pricing» (Entwurf WMS-Kern 3.10, 7.2): Preise (Kategorie, Distanz, Schritt) der WMS-Datenbank, alle
-- Spalten des Tabellenkopfs. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-pricing; Ergebnis als
-- <Export-Ordner>/WMS_tblItemPriceModelDetail.json. Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    X.intItemPriceModelDID,
    X.intItemPriceModelID,
    X.intItemCatID,
    X.intItemPriceModelDistanceID,
    X.intItemPriceModelStepsID,
    X.decPrice,
    X.intCompDepID,
    X.intCompanyID,
    X.dbStatus,
    X.dtmCreatedDate,
    X.dtmUpdatedDate,
    CU.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblItemPriceModelDetail AS X
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = X.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = X.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY X.intItemPriceModelDID;
