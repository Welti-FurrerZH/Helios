-- Export für die Datenübernahme «Bereich» (Helios.LegacyImport departments): Standorte.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblCompanyDepartmentLocation.json speichern.
--
-- Eine Zeile je Standort, auch gelöschte (dbStatus = 'D') und aller Firmen.
SELECT
    L.intCompDepLocID,
    L.intCompDepID,
    L.intLocationNumber,
    L.strAbbr,
    L.strName,
    L.strNotes,
    L.intCompanyID,
    L.dbStatus,
    L.intCreatedBy,
    L.dtmCreatedDate,
    L.intUpdatedBy,
    L.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM tblCompanyDepartmentLocation L
LEFT JOIN tblUser UC
    ON UC.intUserID = L.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = L.intUpdatedBy
ORDER BY L.intCompDepLocID;
