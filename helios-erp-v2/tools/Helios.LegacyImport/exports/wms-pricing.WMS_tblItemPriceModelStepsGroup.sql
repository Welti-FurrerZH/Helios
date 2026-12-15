-- Export für «Helios.LegacyImport wms-pricing» (Entwurf WMS-Kern 3.10, 7.2): Schrittgruppen der Preismodelle der WMS-Datenbank, alle
-- Spalten des Tabellenkopfs. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-pricing; Ergebnis als
-- <Export-Ordner>/WMS_tblItemPriceModelStepsGroup.json. Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    G.intPriceModelStepsGroupID,
    G.intItemPriceModelStepsParentID,
    G.intItemPriceModelStepsID,
    G.intOrderTyp,
    G.strDescription,
    G.intCompDepID,
    G.intCompanyID,
    G.dbStatus,
    G.dtmCreatedDate,
    G.dtmUpdatedDate,
    CU.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblItemPriceModelStepsGroup AS G
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = G.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = G.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY G.intPriceModelStepsGroupID;
