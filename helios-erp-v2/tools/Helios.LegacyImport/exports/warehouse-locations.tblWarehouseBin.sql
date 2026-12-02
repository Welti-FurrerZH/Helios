-- Export für die Datenübernahme «Lager» (Helios.LegacyImport warehouse-locations; Entwurf Lager 7):
-- Fächer aus tblWarehouseBin (Art 4), alle Firmen und auch gelöschte (756). Nur lesend.
-- Ergebnis als <Export-Ordner>/tblWarehouseBin.json speichern (Liste flacher Objekte).
--
-- IsOZL, IsZFL, IsReserve werden die Kennzeichen OZL, ZFL und «Reservieren»; decVolumeOccupied zählt
-- die Übernahme nur (Werte ungleich 0 im Bericht).
SELECT
    B.intWBinID,
    B.strBinName,
    B.decVolume,
    B.decVolumeOccupied,
    B.IsOZL,
    B.IsZFL,
    B.IsReserve,
    B.intCompanyID,
    B.dbStatus,
    B.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    B.dtmCreatedDate,
    B.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    B.dtmUpdatedDate
FROM dbo.tblWarehouseBin AS B
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = B.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = B.intUpdatedBy
ORDER BY B.intWBinID;
