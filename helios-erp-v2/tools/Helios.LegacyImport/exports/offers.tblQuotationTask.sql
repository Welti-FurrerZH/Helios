-- Export für die Datenübernahme «Offerte» (Helios.LegacyImport offers): Etappen («Bestellungen») aus tblQuotationTask.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblQuotationTask.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Etappe, auch gelöschte (dbStatus = 'D'); sortiert nach intQuotationID, dann
-- intQuotationTaskID (die Übernahme liest Offerte für Offerte). Bezeichnung (intText1_tx_key) und
-- «weitere Angaben» (intText2_tx_key) liefert offers.tblQuotationTaskText.sql.
-- Datum 01.01.1900 und Zeit 00:00 gelten als leer. intStatus (nur bei der Umwandlung gesetzt) und
-- dtmPlannedDate (ohne Feld in der Maske) werden nicht übernommen, nur gezählt.
SELECT
    T.intQuotationTaskID,
    T.intQuotationID,
    T.intStatus,
    T.intTaskNumber,
    T.dtmDateFrom,
    T.dtmDateTo,
    T.dtmTimeFrom,
    T.dtmTimeTo,
    T.strDateTimeDesc,
    T.dtmPlannedDate,
    T.IsOption,
    T.intCompanyID,
    T.dbStatus,
    T.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    T.dtmCreatedDate,
    T.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    T.dtmUpdatedDate
FROM tblQuotationTask AS T
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = T.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = T.intUpdatedBy
ORDER BY T.intQuotationID, T.intQuotationTaskID;
