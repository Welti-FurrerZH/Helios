-- Export für die Datenübernahme «Rückmeldung» (Helios.LegacyImport order-task-reports):
-- Rückmeldungen der Etappen aus tblPostOrderTask. Nur lesend. Ergebnis als
-- <Export-Ordner>/tblPostOrderTask.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Rückmeldung (rund 417'000), auch gelöschte (dbStatus = 'D') und aller Firmen; die
-- Übernahme wählt die Firma des Mandanten und übernimmt gelöschte Zeilen und Zeilen gelöschter
-- Etappen oder Aufträge nicht (IsTaskDeleted, IsOrderDeleted). Trägt eine Etappe mehrere
-- Rückmeldungen, gilt die mit dem höchsten Schlüssel. Sortiert nach intPostOrderTaskID.
--
-- Massgebend ist der Auftrag der Etappe (intTaskOrderID); intOrderID der Rückmeldung dient nur dem
-- Vergleich. dtmTaskDateFrom («Datum von» der Etappe) ersetzt ein leeres Datum der Rückmeldung.
-- Nicht exportiert (Entwurf Rückmeldung 3.3): intOrderDocID, intRentAccountDID, intTaskNumber,
-- intCompDepID, intCompDepBraID.
SELECT
    P.intPostOrderTaskID,
    P.intOrderTaskID,
    P.intOrderID,
    T.intOrderID AS intTaskOrderID,
    CASE WHEN O.dbStatus = 'D' THEN 1 ELSE 0 END AS IsOrderDeleted,
    CASE WHEN T.dbStatus = 'D' THEN 1 ELSE 0 END AS IsTaskDeleted,
    T.dtmDateFrom AS dtmTaskDateFrom,
    P.intStatus,
    P.strDescription,
    P.dtmDateFrom,
    P.dtmDateTo,
    P.dtmTimeFrom,
    P.dtmTimeTo,
    P.intCompanyID,
    P.dbStatus,
    P.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    P.dtmCreatedDate,
    P.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    P.dtmUpdatedDate
FROM dbo.tblPostOrderTask AS P
LEFT OUTER JOIN dbo.tblOrderTask AS T ON T.intOrderTaskID = P.intOrderTaskID
LEFT OUTER JOIN dbo.tblOrder AS O ON O.intOrderID = T.intOrderID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = P.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = P.intUpdatedBy
ORDER BY P.intPostOrderTaskID;
