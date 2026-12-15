-- Export für «Helios.LegacyImport wms-check» (Entwurf WMS-Kern 7.5): Freigaben je Lagerkunde der WMS-Datenbank
-- (rund 3 Zeilen). Nicht übernommen, nur gezählt (keine Prüfung des Scanners liest sie). Nur lesend. Aufruf nur
-- mit --db XS_WMS_DATA_Welti --only wms-check; Ergebnis als <Export-Ordner>/WMS_tblWarehouseShare.json.
SELECT
    DB_NAME() AS strSourceDb,
    S.intWShareID,
    S.intMappingID,
    S.intCompDepID,
    S.intCompanyID,
    S.dbStatus
FROM dbo.tblWarehouseShare AS S
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY S.intWShareID;
