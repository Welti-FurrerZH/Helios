-- Export für «Helios.LegacyImport wms-serials» (Entwurf WMS-Kern 7.2, 8.8): Zähler der Etikettennummern je
-- Lagerkunde aus xst_AutoId der WMS-Datenbank, nur die Schlüssel ITEMSERIAL_<Nummer des Lagerkunden>
-- (usp_ITEM_MakeItemSerialNo). Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-serials; Ergebnis
-- als <Export-Ordner>/WMS_xst_AutoId.json (nicht xst_AutoId.json der ERP-Übernahmen).
SELECT
    DB_NAME() AS strSourceDb,
    A.strTableName,
    A.intTableId
FROM dbo.xst_AutoId AS A
WHERE DB_NAME() = N'XS_WMS_DATA_Welti' AND A.strTableName LIKE N'ITEMSERIAL[_]%'
ORDER BY A.strTableName;
