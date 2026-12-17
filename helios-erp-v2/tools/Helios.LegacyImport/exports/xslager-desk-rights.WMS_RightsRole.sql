-- Export für «Helios.LegacyImport xslager-desk-rights» (Entwurf WMS Teil 2, 7.4): Rollen der WMS-Datenbank,
-- nur Schlüssel, Name, Kennzeichen der Web-Schnittstelle (Portalrolle) und Status. Nur lesend; der Bericht
-- nennt Schlüssel, Zahlen und die Namen der Rollen. Aufruf nur mit --db XS_WMS_DATA_Welti --only xslager-desk-rights; Ergebnis als
-- <Export-Ordner>/WMS_RightsRole.json. Gelöschte Rollen sind enthalten (der Bericht zählt sie).
SELECT
    DB_NAME() AS strSourceDb,
    R.intRoleID,
    R.strRoleName,
    R.IsWebAPI,
    R.dbStatus
FROM dbo.tblRole AS R
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY R.intRoleID;
