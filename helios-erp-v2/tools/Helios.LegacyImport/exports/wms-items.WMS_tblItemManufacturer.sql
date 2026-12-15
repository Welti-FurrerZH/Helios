-- Export für «Helios.LegacyImport wms-items» (Entwurf WMS-Kern 3.4, 7.2): Hersteller der WMS-Datenbank, alle
-- Spalten des Tabellenkopfs. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-items; Ergebnis als
-- <Export-Ordner>/WMS_tblItemManufacturer.json. Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    M.intManufacturerID,
    M.strCompany,
    M.strName,
    M.strAddress1,
    M.strAddress2,
    M.strCity,
    M.strState,
    M.strZip,
    M.intCountryID,
    M.strPhone,
    M.strFax,
    M.strEMail,
    M.strWeb,
    M.intCompDepID,
    M.intCompanyID,
    M.dbStatus,
    M.dtmCreatedDate,
    CU.strUserName AS strCreatedByName,
    M.dtmUpdatedDate,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblItemManufacturer AS M
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = M.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = M.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY M.intManufacturerID;
