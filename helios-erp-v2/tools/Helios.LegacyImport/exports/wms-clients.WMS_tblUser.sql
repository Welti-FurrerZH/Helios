-- Export für «Helios.LegacyImport wms-clients» (Entwurf WMS-Kern 7.2, 7.3): Benutzer der WMS-Datenbank, nur
-- Schlüssel, Benutzername, Personal-Nr. (intAbacusID) und Standort (strOccupation). Keine Spalte mit
-- Zugangsdaten. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-clients; Ergebnis als
-- <Export-Ordner>/WMS_tblUser.json. Gelöschte Benutzer sind enthalten (ihre Namen stehen in Journalen).
SELECT
    DB_NAME() AS strSourceDb,
    U.intUserID,
    U.strUserName,
    U.intAbacusID,
    U.strOccupation,
    U.dbStatus
FROM dbo.tblUser AS U
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY U.intUserID;
