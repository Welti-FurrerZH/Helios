-- Export für die Datenübernahme «Auftrag» (Helios.LegacyImport order-claims): Journal der
-- Schadenfälle aus tblOrderClaimJournal. Nur lesend. Ergebnis als
-- <Export-Ordner>/tblOrderClaimJournal.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Journaleintrag, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme
-- wählt die Firma des Mandanten und übernimmt gelöschte Einträge nicht. Sortiert nach
-- intOrderClaimJournalID (Reihenfolge der Entstehung). Nicht exportiert (W-05): intCompDepID,
-- intCompDepBraID.
SELECT
    J.intOrderClaimJournalID,
    J.intOrderClaimID,
    J.intOrderID,
    J.dtmStatusDate,
    J.intStatus,
    J.dtmPaymentDate,
    J.decClaimPayment,
    J.intCompanyID,
    J.dbStatus,
    J.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    J.dtmCreatedDate,
    J.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    J.dtmUpdatedDate
FROM dbo.tblOrderClaimJournal AS J
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = J.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = J.intUpdatedBy
ORDER BY J.intOrderClaimJournalID;
