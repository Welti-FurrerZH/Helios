-- Export für «Helios.LegacyImport portal-access» (Entwurf «Kundenportal» 7.2): die Rechte je Lagerkunde, Rolle und
-- Funktion (xst_WMSContextAccess, 1'564 Zeilen). Wirksam ist nur IsEnabled (WR-P15); IsReadOnly und IsDelete zählt
-- die Übernahme nur. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only portal-access; Ergebnis als
-- <Export-Ordner>/WMS_PortalPermissions.json. Gelöschte Zeilen und Zeilen «nicht berechtigt» sind enthalten (ein
-- späterer Lauf schaltet damit früher übernommene Rechte ab).
SELECT
    DB_NAME() AS strSourceDb,
    A.intWMSContextAccessID,
    A.intWMSContextID,
    A.intRoleID,
    A.intCompDepID,
    A.IsEnabled,
    A.IsReadOnly,
    A.IsDelete,
    A.dbStatus,
    A.dtmUpdatedDate
FROM dbo.xst_WMSContextAccess AS A
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY A.intWMSContextAccessID;
