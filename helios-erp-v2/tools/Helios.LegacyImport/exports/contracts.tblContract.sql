-- Export für die Datenübernahme «Vertrag» (Helios.LegacyImport contracts).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblContract.json speichern.
--
-- Eine Zeile je Vertrag (im Altsystem «Gruppe»), auch gelöschte (dbStatus = 'D') und aller
-- Firmen. Die Textblöcke liefert contracts.tblContractDetail.sql.
SELECT
    C.intContractID,
    C.intSort,
    C.strDescription,
    C.intCompDepID,
    C.intCompanyID,
    C.dbStatus,
    C.intCreatedBy,
    C.dtmCreatedDate,
    C.intUpdatedBy,
    C.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM tblContract C
LEFT JOIN tblUser UC
    ON UC.intUserID = C.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = C.intUpdatedBy
ORDER BY C.intContractID;
