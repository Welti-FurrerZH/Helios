-- Export für «Helios.LegacyImport wms-scanner-users» (Entwurf WMS-Scanner 7.1, 7.2; nur Bericht): Benutzer der
-- WMS-Datenbank mit Personal-Nr. (intAbacusID), Standort (strOccupation), Status und der Zahl ihrer aktiven
-- Firmenzuordnungen (tblUserCompany). Keine Spalte mit Zugangsdaten, keine Mobilkonten. Nur lesend. Aufruf nur mit
-- --db XS_WMS_DATA_Welti --only wms-scanner-users; Ergebnis als <Export-Ordner>/WMS_ScannerUsers.json (eigener Name:
-- WMS_tblUser.json gehört zu wms-clients). tblUser 184 und tblUserCompany 182 Zeilen: ganz gelesen.
SELECT
    DB_NAME() AS strSourceDb,
    U.intUserID,
    U.intAbacusID,
    U.strOccupation,
    U.dbStatus,
    (SELECT COUNT(*)
     FROM dbo.tblUserCompany AS UC
     WHERE UC.intUserID = U.intUserID AND ISNULL(UC.dbStatus, 'A') <> 'D') AS intCompanyLinks
FROM dbo.tblUser AS U
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY U.intUserID;
