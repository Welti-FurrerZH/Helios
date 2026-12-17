-- Export für «Helios.LegacyImport portal-settings» (Entwurf «Kundenportal» 7.2, 7.3): die Portal-Einstellungen der
-- Lagerkunden aus tblCompanyDepartment (11 Zeilen): Empfänger der Bestätigung (strOtherPagesTray), Preise anzeigen
-- (intPriceID), Text 6 und strNotes. Ohne strToken (Zugangsdaten des Master-Kontos, nicht übernommen). Nur lesend.
-- Aufruf nur mit --db XS_WMS_DATA_Welti --only portal-settings; Ergebnis als
-- <Export-Ordner>/WMS_PortalClientSettings.json. Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    CD.intCompDepID,
    CD.intDepNumber,
    CD.strEMail,
    CD.strOtherPagesTray,
    CD.intPriceID,
    CD.intText6_tx_key,
    CD.strNotes,
    CD.dbStatus,
    CD.dtmCreatedDate,
    CD.dtmUpdatedDate
FROM dbo.tblCompanyDepartment AS CD
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY CD.intCompDepID;
