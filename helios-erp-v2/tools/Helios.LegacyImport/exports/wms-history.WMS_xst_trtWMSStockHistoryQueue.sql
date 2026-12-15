-- Export für «Helios.LegacyImport wms-history» (Entwurf WMS-Kern 3.11, 7.1, 7.3): Läufe der Bestandshistorie
-- der WMS-Datenbank (Lagerkunde, Tag) mit den Summen aus xst_trtWMSStockHistoryTotal (jüngste Zeile des Laufs)
-- und der Zahl der verschiedenen Lagerorte der Detailzeilen (WR-82; leer, wenn der Lauf keine Detailzeilen hat).
-- Die Detailzeilen selbst liefert wms-history-lines. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti
-- --only wms-history; Ergebnis als <Export-Ordner>/WMS_xst_trtWMSStockHistoryQueue.json. Gelöschte Zeilen sind
-- enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    Q.intWMSStockHistoryQueueID,
    Q.dtmDate,
    Q.intCompDepID,
    Q.intCompanyID,
    Q.dbStatus,
    Q.dtmCreatedDate,
    Q.dtmUpdatedDate,
    TT.intWMSStockHistoryTotalID,
    TT.decTotalPalette,
    TT.decTotalQty,
    TC.intTotalRows,
    DC.intDetailRows,
    DC.intLocationCount
FROM dbo.xst_trtWMSStockHistoryQueue AS Q
OUTER APPLY (
    SELECT TOP 1 T.intWMSStockHistoryTotalID, T.decTotalPalette, T.decTotalQty
    FROM dbo.xst_trtWMSStockHistoryTotal AS T
    WHERE T.intWMSStockHistoryQueueID = Q.intWMSStockHistoryQueueID
    ORDER BY T.intWMSStockHistoryTotalID DESC) AS TT
LEFT OUTER JOIN (
    SELECT T.intWMSStockHistoryQueueID, COUNT(*) AS intTotalRows
    FROM dbo.xst_trtWMSStockHistoryTotal AS T
    GROUP BY T.intWMSStockHistoryQueueID) AS TC ON TC.intWMSStockHistoryQueueID = Q.intWMSStockHistoryQueueID
LEFT OUTER JOIN (
    SELECT
        H.intWMSStockHistoryQueueID,
        COUNT(*) AS intDetailRows,
        COUNT(DISTINCT NULLIF(LTRIM(RTRIM(CAST(H.strWarehouseLocation AS nvarchar(4000)))), N'')) AS intLocationCount
    FROM dbo.xst_trtWMSStockHistoryDetail AS H
    GROUP BY H.intWMSStockHistoryQueueID) AS DC ON DC.intWMSStockHistoryQueueID = Q.intWMSStockHistoryQueueID
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY Q.intWMSStockHistoryQueueID;
