-- Export für «Helios.LegacyImport xslager-desk-rights» (Entwurf WMS Teil 2, 7.4): Benutzer der WMS-Datenbank,
-- nur Schlüssel, Personal-Nr. (intAbacusID), Benutzername und Status. Keine Spalte mit Zugangsdaten. Der Bericht
-- nennt nur Schlüssel und Personal-Nr.; der Name dient nur der Zuordnung, wenn die Personal-Nr. fehlt.
-- Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only xslager-desk-rights; Ergebnis als
-- <Export-Ordner>/WMS_RightsUser.json.
SELECT
    DB_NAME() AS strSourceDb,
    U.intUserID,
    U.intAbacusID,
    U.strUserName,
    U.dbStatus
FROM dbo.tblUser AS U
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY U.intUserID;
