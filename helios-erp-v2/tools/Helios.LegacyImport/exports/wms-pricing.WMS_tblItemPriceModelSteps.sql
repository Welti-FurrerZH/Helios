-- Export für «Helios.LegacyImport wms-pricing» (Entwurf WMS-Kern 3.10, 7.2): Schritte der Preismodelle der WMS-Datenbank, alle
-- Spalten des Tabellenkopfs. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-pricing; Ergebnis als
-- <Export-Ordner>/WMS_tblItemPriceModelSteps.json. Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    S.intItemPriceModelStepsID,
    S.intItemPriceModelID,
    S.intOrderTyp,
    S.strDescription,
    S.intCompDepID,
    S.intCompanyID,
    S.dbStatus,
    S.dtmCreatedDate,
    S.dtmUpdatedDate,
    CU.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblItemPriceModelSteps AS S
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = S.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = S.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY S.intItemPriceModelStepsID;
