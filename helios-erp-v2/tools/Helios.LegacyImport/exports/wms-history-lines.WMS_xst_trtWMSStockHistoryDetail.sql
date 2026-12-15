-- Export für «Helios.LegacyImport wms-history --with-lines» (Entwurf WMS-Kern 3.11, 7.1, Q-WK-1): Detailzeilen
-- der Bestandshistorie der WMS-Datenbank (rund 2,5 Mio. Zeilen, 524 MB), alle Spalten des Tabellenkopfs. Eigener
-- Befehlsname, damit «--only wms-history» die grosse Datei nicht zieht. Nur lesend. Aufruf nur mit
-- --db XS_WMS_DATA_Welti --only wms-history-lines; Ergebnis als
-- <Export-Ordner>/WMS_xst_trtWMSStockHistoryDetail.json. Sortiert nach Lauf und Zeile; die Übernahme liest die
-- Datei als Strom. intMappingID ist die Zuordnung der Seriennummern (Art 7, Bestandszeile;
-- usp_WMS_WARE_SaveInventoryHistory, #T2 aus tblItemSerialNo.intMappingID), nicht des Fachs: Art und übergeordnete
-- Zuordnung (das Fach) kommen aus dem Baum, für inzwischen gelöschte Zuordnungen aus dem Löschprotokoll
-- xst_trtWarehouseMappingDelete (jüngster Eintrag), wie im Export des Seriennummer-Journals.
SELECT
    DB_NAME() AS strSourceDb,
    H.intWMSStockHistoryDetailID,
    H.intWMSStockHistoryQueueID,
    H.intItemID,
    H.strItemDesc,
    H.strItemNo,
    H.intMappingID,
    COALESCE(M.intType, XD.intType) AS intMappingType,
    COALESCE(M.intParentID, XD.intParentID) AS intMappingParentID,
    H.strWarehouseLocation,
    H.decQty,
    H.intCompDepID,
    H.intCompanyID,
    H.dbStatus,
    H.dtmCreatedDate,
    H.dtmUpdatedDate
FROM dbo.xst_trtWMSStockHistoryDetail AS H
LEFT OUTER JOIN dbo.tblWarehouseMapping AS M ON M.intMappingID = H.intMappingID AND H.intMappingID <> 0
LEFT OUTER JOIN (
    SELECT X.intMappingID, MAX(X.intWarehouseMappingDeleteID) AS intLastID
    FROM dbo.xst_trtWarehouseMappingDelete AS X
    GROUP BY X.intMappingID) AS XL ON XL.intMappingID = H.intMappingID AND H.intMappingID <> 0
LEFT OUTER JOIN dbo.xst_trtWarehouseMappingDelete AS XD ON XD.intWarehouseMappingDeleteID = XL.intLastID
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY H.intWMSStockHistoryQueueID, H.intWMSStockHistoryDetailID;
