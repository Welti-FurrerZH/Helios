-- Export für die Datenübernahme «Lager» (Helios.LegacyImport warehouse-locations; Entwurf Lager 7):
-- Freigaben der Orte für Bereiche aus tblWarehouseShare, alle Firmen und auch gelöschte (820). Nur
-- lesend. Ergebnis als <Export-Ordner>/tblWarehouseShare.json speichern (Liste flacher Objekte).
--
-- Die Übernahme nimmt nur nicht gelöschte Freigaben an Fächern, Containern und Liftvans (Arten 4 bis
-- 6); doppelte (Ort, Bereich) werden eine.
SELECT
    S.intWShareID,
    S.intMappingID,
    S.intCompDepID,
    S.intCompanyID,
    S.dbStatus,
    S.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    S.dtmCreatedDate,
    S.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    S.dtmUpdatedDate
FROM dbo.tblWarehouseShare AS S
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = S.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = S.intUpdatedBy
ORDER BY S.intWShareID;
