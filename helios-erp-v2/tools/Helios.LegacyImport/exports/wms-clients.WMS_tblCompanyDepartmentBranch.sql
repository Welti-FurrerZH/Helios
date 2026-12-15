-- Export für «Helios.LegacyImport wms-clients» (Entwurf WMS-Kern 7.2): Sparten der Lagerkunden aus
-- tblCompanyDepartmentBranch der WMS-Datenbank. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti
-- --only wms-clients; Ergebnis als <Export-Ordner>/WMS_tblCompanyDepartmentBranch.json. Gelöschte Zeilen sind
-- enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    B.intCompDepBraID,
    B.intCompDepID,
    B.intDepBraNumber,
    B.strAbbr,
    B.strName,
    B.strNotes,
    B.intCompanyID,
    B.dbStatus,
    B.dtmCreatedDate,
    CU.strUserName AS strCreatedByName,
    B.dtmUpdatedDate,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblCompanyDepartmentBranch AS B
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = B.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = B.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY B.intCompDepBraID;
