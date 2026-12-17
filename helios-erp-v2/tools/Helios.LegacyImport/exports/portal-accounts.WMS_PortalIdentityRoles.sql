-- Export für «Helios.LegacyImport portal-accounts» (Entwurf «Kundenportal» 7.2): die Identity-Rollen (AspNetRoles,
-- 10 Zeilen). Ihr Name ist die Nummer eines Lagerkunden (tblCompanyDepartment.intDepNumber); der Bericht nennt die
-- Rollen ohne passenden Lagerkunden. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only portal-accounts;
-- Ergebnis als <Export-Ordner>/WMS_PortalIdentityRoles.json.
SELECT
    DB_NAME() AS strSourceDb,
    R.Id,
    R.Name
FROM dbo.AspNetRoles AS R
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY R.Name;
