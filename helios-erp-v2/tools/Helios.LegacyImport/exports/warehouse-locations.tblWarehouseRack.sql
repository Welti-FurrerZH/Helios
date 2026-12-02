-- Export für die Datenübernahme «Lager» (Helios.LegacyImport warehouse-locations; Entwurf Lager 7):
-- Gestelle aus tblWarehouseRack (Art 3), alle Firmen und auch gelöschte (114). Nur lesend.
-- Ergebnis als <Export-Ordner>/tblWarehouseRack.json speichern (Liste flacher Objekte).
SELECT
    R.intWRackID,
    R.strRackName,
    R.decVolume,
    R.intCompanyID,
    R.dbStatus,
    R.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    R.dtmCreatedDate,
    R.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    R.dtmUpdatedDate
FROM dbo.tblWarehouseRack AS R
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = R.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = R.intUpdatedBy
ORDER BY R.intWRackID;
