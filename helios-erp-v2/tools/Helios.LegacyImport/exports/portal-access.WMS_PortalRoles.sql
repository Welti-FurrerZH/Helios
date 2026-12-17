-- Export für «Helios.LegacyImport portal-access» (Entwurf «Kundenportal» 7.2): Rollen der WMS-Datenbank (tblRole).
-- Die Übernahme nimmt nur Rollen mit IsWebAPI = 1 (Portalrollen), gelöschte nur, wenn Rechte oder Konten auf sie
-- zeigen. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only portal-access; Ergebnis als
-- <Export-Ordner>/WMS_PortalRoles.json. Gelöschte Zeilen sind enthalten.
--
-- strSourceDb und der Filter auf DB_NAME() schützen vor der falschen Datenbank: gegen die ERP-Datenbank liefert die
-- Abfrage keine Zeile, und die Übernahme bricht ab. tblRole hat 8 Zeilen.
SELECT
    DB_NAME() AS strSourceDb,
    R.intRoleID,
    R.strRoleName,
    R.strRoleDesc,
    R.IsWebAPI,
    R.dbStatus
FROM dbo.tblRole AS R
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY R.intRoleID;
