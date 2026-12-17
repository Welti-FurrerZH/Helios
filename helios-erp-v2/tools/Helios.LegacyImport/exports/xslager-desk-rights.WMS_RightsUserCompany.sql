-- Export für «Helios.LegacyImport xslager-desk-rights» (Entwurf WMS Teil 2, 7.4): Zuordnung der Benutzer zu
-- Lagerkunde (Mandant, intCompDepID) und Rolle, mit Kennzeichen Administrator. Nur Schlüssel; keine Drucker.
-- Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only xslager-desk-rights; Ergebnis als
-- <Export-Ordner>/WMS_RightsUserCompany.json.
SELECT
    DB_NAME() AS strSourceDb,
    UC.intUserCompanyID,
    UC.intUserID,
    UC.intCompDepID,
    UC.intRoleID,
    UC.IsAdministrator,
    UC.intCompanyID,
    UC.dbStatus
FROM dbo.tblUserCompany AS UC
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY UC.intUserCompanyID;
