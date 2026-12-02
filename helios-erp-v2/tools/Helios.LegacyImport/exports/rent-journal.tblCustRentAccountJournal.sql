-- Export für die Datenübernahme «Mietkonto» (Helios.LegacyImport rent-journal; Entwurf Mietkonto 7.3):
-- Journal aus tblCustRentAccountJournal (rund 1.6 Mio. Zeilen, 376 MB), alle Firmen und auch
-- gelöschte. Nur lesend. Ergebnis als <Export-Ordner>/tblCustRentAccountJournal.json speichern (Liste
-- flacher Objekte).
--
-- Sortiert nach Position und Schlüssel: Die Übernahme liest die Datei als Strom und hält die Zeilen
-- einer Position im selben Block; eine andere Sortierung bricht sie ab. Nicht exportiert (Entwurf
-- W-Mk-04): intPostOrderTaskID, intUserID, intCustomerID, intCompDepID, intCompDepBraID.
SELECT
    J.intRAJournalID,
    J.intRentAccountDID,
    J.intOrderID,
    J.intOrderDID,
    J.intItemID,
    J.intMoveType,
    J.decQty,
    J.strText,
    J.dtmValDate,
    J.dtmMoveDate,
    J.dtmMoveTime,
    J.intInvoiceItemPeriodID,
    J.intCompanyID,
    J.dbStatus,
    J.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    J.dtmCreatedDate,
    J.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    J.dtmUpdatedDate
FROM dbo.tblCustRentAccountJournal AS J
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = J.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = J.intUpdatedBy
ORDER BY J.intRentAccountDID, J.intRAJournalID;
