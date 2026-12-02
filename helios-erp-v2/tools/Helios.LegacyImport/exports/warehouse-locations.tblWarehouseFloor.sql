-- Export für die Datenübernahme «Lager» (Helios.LegacyImport warehouse-locations; Entwurf Lager 7):
-- Stockwerke aus tblWarehouseFloor (Art 2), alle Firmen und auch gelöschte (41). Nur lesend.
-- Ergebnis als <Export-Ordner>/tblWarehouseFloor.json speichern (Liste flacher Objekte).
SELECT
    F.intWFloorID,
    F.strFloorName,
    F.decVolume,
    F.intCompanyID,
    F.dbStatus,
    F.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    F.dtmCreatedDate,
    F.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    F.dtmUpdatedDate
FROM dbo.tblWarehouseFloor AS F
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = F.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = F.intUpdatedBy
ORDER BY F.intWFloorID;
