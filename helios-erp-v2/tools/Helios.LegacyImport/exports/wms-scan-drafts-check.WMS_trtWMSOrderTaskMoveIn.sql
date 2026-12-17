-- Export für «Helios.LegacyImport wms-scan-drafts-check» (Entwurf WMS-Scanner 7.1, 7.2; nur Bericht): Zwischenstände
-- der Handscanner beim Einlagern (xst_trtWMSOrderTaskMoveIn, 1 Zeile) je Etappe, mit Sperre der Etappe
-- (tblOrderTask.intStatusTransfer = Personal-Nr. des Annehmenden) und höchstem Zustand ihrer Positionen dieser
-- Richtung: nur Einlagern (intOrderTyp = 2) und nur Positionen mit nicht gelöschtem Artikel, unter 25 = offen; je
-- Richtung wie usp_WMS_SD_ORDE_GetOrderList.sql:56, :72-73 (eine Etappe kann in der einen Richtung abgeschlossen und
-- in der anderen offen sein). Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-scan-drafts-check;
-- Ergebnis als <Export-Ordner>/WMS_trtWMSOrderTaskMoveIn.json.
-- Grösse: tblOrderTask und tblItem über den Primärschlüssel; tblOrderDetail (23'927 Zeilen) einmal gruppiert, nur
-- Etappen mit Zwischenstand. Das Ergebnis hat höchstens eine Zeile je Etappe.
WITH Drafts AS (
    SELECT
        W.intOrderTaskID,
        COUNT(*) AS intLines,
        SUM(CASE WHEN ISNULL(W.IsDone, 0) = 0 THEN 1 ELSE 0 END) AS intOpenLines,
        MAX(ISNULL(W.dtmUpdatedDate, W.dtmCreatedDate)) AS dtmLast
    FROM dbo.xst_trtWMSOrderTaskMoveIn AS W
    WHERE ISNULL(W.dbStatus, 'A') <> 'D'
    GROUP BY W.intOrderTaskID
),
Details AS (
    SELECT OD.intOrderTaskID, MAX(OD.intStatus) AS intMaxStatus
    FROM dbo.tblOrderDetail AS OD
    INNER JOIN dbo.tblItem AS ITM ON ITM.intItemID = OD.intItemID AND ITM.dbStatus <> 'D'
    WHERE OD.dbStatus <> 'D'
      AND OD.intOrderTyp = 2
      AND OD.intOrderTaskID IN (SELECT D.intOrderTaskID FROM Drafts AS D)
    GROUP BY OD.intOrderTaskID
)
SELECT
    DB_NAME() AS strSourceDb,
    D.intOrderTaskID,
    D.intLines,
    D.intOpenLines,
    D.dtmLast,
    ISNULL(OT.intStatusTransfer, 0) AS intLockedBy,
    S.intMaxStatus
FROM Drafts AS D
LEFT JOIN dbo.tblOrderTask AS OT ON OT.intOrderTaskID = D.intOrderTaskID
LEFT JOIN Details AS S ON S.intOrderTaskID = D.intOrderTaskID
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY D.intOrderTaskID;
