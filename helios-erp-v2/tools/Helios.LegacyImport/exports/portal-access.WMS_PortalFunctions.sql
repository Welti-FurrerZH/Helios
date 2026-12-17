-- Export für «Helios.LegacyImport portal-access» (Entwurf «Kundenportal» 7.2, 3.5): die Funktionen des Portals
-- (xst_WMSContext, 22 Zeilen). Die Übernahme ordnet strMethod dem Funktionskatalog zu; strName erscheint nur als
-- Beschriftung im Bericht. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only portal-access; Ergebnis als
-- <Export-Ordner>/WMS_PortalFunctions.json. Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    W.intWMSContextID,
    W.strName,
    W.strMethod,
    W.dbStatus
FROM dbo.xst_WMSContext AS W
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY W.intWMSContextID;
