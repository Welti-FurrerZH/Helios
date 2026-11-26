-- Export für die Datenübernahme «Mailtext» (Helios.LegacyImport mail-texts): Gruppen aus tblMailText.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblMailText.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Gruppe, auch gelöschte (dbStatus = 'D') und aller Firmen. Die Tabelle enthält
-- keine Zugangsdaten zu einem Mailkonto.
-- intContextType: 10 = Nachfass-Mail zur Offerte (usp_QUOT_RECA_GetQuotation4Recalculation),
-- intDaysBack / decDiscountNew gehören dazu.
SELECT
    M.intMailTextID,
    M.intSort,
    M.strDescription,
    M.intDaysBack,
    M.decDiscountNew,
    M.intContextType,
    M.intCompDepID,
    M.intCompanyID,
    M.dbStatus,
    M.intCreatedBy,
    M.dtmCreatedDate,
    M.intUpdatedBy,
    M.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM tblMailText M
LEFT JOIN tblUser UC
    ON UC.intUserID = M.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = M.intUpdatedBy
ORDER BY M.intMailTextID;
