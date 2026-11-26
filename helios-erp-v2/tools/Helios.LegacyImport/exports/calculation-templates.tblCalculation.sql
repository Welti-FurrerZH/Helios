-- Export für die Datenübernahme «Kalkulationsschema» (Helios.LegacyImport calculation-templates).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblCalculation.json speichern.
--
-- Eine Zeile je Schema, auch gelöschte (dbStatus = 'D') und aller Firmen. Die Zeilen der
-- Schemas liefert calculation-templates.tblCalculationDetail.sql.
SELECT
    C.intCalculationID,
    C.intCarrierType,
    C.strDescription,
    C.intCompanyID,
    C.dbStatus,
    C.intCreatedBy,
    C.dtmCreatedDate,
    C.intUpdatedBy,
    C.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM tblCalculation C
LEFT JOIN tblUser UC
    ON UC.intUserID = C.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = C.intUpdatedBy
ORDER BY C.intCalculationID;
