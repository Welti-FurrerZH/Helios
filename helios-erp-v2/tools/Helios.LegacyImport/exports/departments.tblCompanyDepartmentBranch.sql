-- Export für die Datenübernahme «Bereich» (Helios.LegacyImport departments): Sparten.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblCompanyDepartmentBranch.json speichern.
--
-- Eine Zeile je Sparte, auch gelöschte (dbStatus = 'D') und aller Firmen. strAbbr zeigt weder
-- die Maske, noch liest es eine Prozedur; die Spalte wird nur mitgegeben, damit der Bericht
-- ausweisen kann, ob sie belegt ist.
SELECT
    B.intCompDepBraID,
    B.intCompDepID,
    B.intDepBraNumber,
    B.strAbbr,
    B.strName,
    B.strNotes,
    B.intCompanyID,
    B.dbStatus,
    B.intCreatedBy,
    B.dtmCreatedDate,
    B.intUpdatedBy,
    B.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM tblCompanyDepartmentBranch B
LEFT JOIN tblUser UC
    ON UC.intUserID = B.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = B.intUpdatedBy
ORDER BY B.intCompDepBraID;
