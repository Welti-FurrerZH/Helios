-- Export für «Helios.LegacyImport wms-serials» (Entwurf WMS-Kern 3.6, 7.2, 7.3): Seriennummern der
-- WMS-Datenbank mit Art und übergeordneter Zuordnung ihrer Bestandszeile (Art 7: intMappingParentID ist das
-- Fach). Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-serials; Ergebnis als
-- <Export-Ordner>/WMS_tblItemSerialNo.json. Gelöschte Zeilen sind enthalten. intStatusTracking wird nicht
-- übernommen (A-WK-13; das Tracking übernimmt Teil 5).
SELECT
    DB_NAME() AS strSourceDb,
    S.intSerialID,
    S.intItemID,
    S.strSerialNo,
    S.intStatus,
    S.IsPrinted,
    S.intMappingID,
    M.intType AS intMappingType,
    M.intParentID AS intMappingParentID,
    M.dbStatus AS strMappingStatus,
    S.intOrderDID,
    S.intStatusTracking,
    S.intCompanyID,
    S.dbStatus,
    S.dtmCreatedDate,
    CU.strUserName AS strCreatedByName,
    S.dtmUpdatedDate,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblItemSerialNo AS S
LEFT OUTER JOIN dbo.tblWarehouseMapping AS M ON M.intMappingID = S.intMappingID AND S.intMappingID <> 0
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = S.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = S.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY S.intSerialID;
