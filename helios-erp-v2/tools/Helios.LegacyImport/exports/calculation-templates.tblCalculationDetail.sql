-- Export für die Datenübernahme «Kalkulationsschema» (Helios.LegacyImport calculation-templates).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblCalculationDetail.json speichern.
--
-- Eine Zeile je Zeile eines Schemas, auch gelöschte (dbStatus = 'D') und aller Firmen.
-- IsOption heisst in der Offerte «inkludiert»: die Zeile zählt zum Total.
SELECT
    CD.intCalculationDID,
    CD.intCalculationID,
    CD.intSort,
    CD.strDescription,
    CD.IsServiceItem,
    CD.IsSellItem,
    CD.IsOption,
    CD.decPrice,
    CD.decPriceSell,
    CD.strCalc,
    CD.intCompanyID,
    CD.dbStatus,
    CD.intCreatedBy,
    CD.dtmCreatedDate,
    CD.intUpdatedBy,
    CD.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM tblCalculationDetail CD
LEFT JOIN tblUser UC
    ON UC.intUserID = CD.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = CD.intUpdatedBy
ORDER BY CD.intCalculationDID;
