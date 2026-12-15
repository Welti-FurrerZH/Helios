-- Export für «Helios.LegacyImport wms-serials» (Entwurf WMS-Kern 3.6, 7.3): Seriennummer-Journal der
-- WMS-Datenbank (rund 80'000 Zeilen). intMappingID ist die Zuordnung der Bestandszeile (Art 7); ihr Fach ist die
-- übergeordnete Zuordnung. Wird die Bestandszeile geleert, löscht das Original die Zuordnung und schreibt sie in
-- xst_trtWarehouseMappingDelete; das Fach älterer Zeilen kommt dann aus diesem Protokoll (jüngster Eintrag).
-- Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-serials; Ergebnis als
-- <Export-Ordner>/WMS_tblItemSerialNoJournal.json. Gelöschte Zeilen sind enthalten. Sortiert nach Seriennummer
-- und Zeile. intStatusTracking wird nicht übernommen (A-WK-13).
SELECT
    DB_NAME() AS strSourceDb,
    J.intSerialJournalID,
    J.intSerialID,
    J.intItemID,
    J.intRentAccountDID,
    J.intOrderDID,
    J.intCustomerID,
    J.intMappingID,
    COALESCE(M.intType, XD.intType) AS intMappingType,
    COALESCE(M.intParentID, XD.intParentID) AS intMappingParentID,
    J.intMoveType,
    J.intStatus,
    J.strRemarks,
    J.intReadCount,
    J.strAssetNo,
    J.intStatusTracking,
    J.intQueueID,
    J.intCompanyID,
    J.dbStatus,
    J.dtmCreatedDate,
    CU.strUserName AS strCreatedByName
FROM dbo.tblItemSerialNoJournal AS J
LEFT OUTER JOIN dbo.tblWarehouseMapping AS M ON M.intMappingID = J.intMappingID AND J.intMappingID <> 0
LEFT OUTER JOIN (
    SELECT X.intMappingID, MAX(X.intWarehouseMappingDeleteID) AS intLastID
    FROM dbo.xst_trtWarehouseMappingDelete AS X
    GROUP BY X.intMappingID) AS XL ON XL.intMappingID = J.intMappingID AND J.intMappingID <> 0
LEFT OUTER JOIN dbo.xst_trtWarehouseMappingDelete AS XD ON XD.intWarehouseMappingDeleteID = XL.intLastID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = J.intCreatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY J.intSerialID, J.intSerialJournalID;
