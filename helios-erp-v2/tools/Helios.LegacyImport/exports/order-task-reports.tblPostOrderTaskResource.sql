-- Export für die Datenübernahme «Rückmeldung» (Helios.LegacyImport order-task-reports, zweiter
-- Durchgang): Ist-Zeilen je Ressource (Stunden, Kilometer, Pause) aus tblPostOrderTaskResource.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblPostOrderTaskResource.json speichern (Liste flacher
-- Objekte). Dieselbe Datei liest der Befehl «order-report-links» nochmals (intInvoiceID).
--
-- Eine Zeile je Ist-Zeile (rund 425'000), auch gelöschte (dbStatus = 'D') und aller Firmen; die
-- Übernahme wählt die Firma des Mandanten und übernimmt gelöschte Zeilen und Zeilen gelöschter
-- Rückmeldungen, Etappen oder Aufträge nicht (IsReportDeleted, IsTaskDeleted, IsOrderDeleted).
-- Sortiert nach intPostTaskResourceID.
--
-- Die Etappe (intOrderTaskID) kommt aus der Rückmeldung der Zeile; fehlt die Rückmeldung, bleibt
-- sie leer und die Zeile wird nicht übernommen. intResourceType 1 = Mitarbeiter, 2 = Fahrzeug;
-- intResourceID über 100000 ist eine Agentur-Ressource (intTempResourceID + 100000).
-- dtmTaskDateFrom («Datum von» der Etappe) ersetzt ein leeres Datum der Zeile. decExpenses und
-- decAmount (Spesen, Betrag) werden nicht übernommen (Reg. C-060); exportiert werden sie nur, damit
-- der Bericht Zeilen mit einem Wert ungleich 0 nennt. Nicht exportiert (Entwurf Rückmeldung 3.4):
-- intCompDepID, intCompDepBraID.
SELECT
    R.intPostTaskResourceID,
    R.intPostOrderTaskID,
    P.intOrderTaskID,
    CASE WHEN P.dbStatus = 'D' THEN 1 ELSE 0 END AS IsReportDeleted,
    CASE WHEN O.dbStatus = 'D' THEN 1 ELSE 0 END AS IsOrderDeleted,
    CASE WHEN T.dbStatus = 'D' THEN 1 ELSE 0 END AS IsTaskDeleted,
    T.dtmDateFrom AS dtmTaskDateFrom,
    R.intTaskResourceID,
    R.intInvoiceID,
    R.intResourceType,
    R.intResourceID,
    R.intFunctionID,
    R.dtmDateFrom,
    R.dtmDateTo,
    R.dtmTimeFrom,
    R.dtmTimeTo,
    R.decHoursWorked,
    R.decKm,
    R.decBreak,
    R.decExpenses,
    R.decAmount,
    R.dtmAbacusTransferDate,
    R.IsTransferred,
    R.intCompanyID,
    R.dbStatus,
    R.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    R.dtmCreatedDate,
    R.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    R.dtmUpdatedDate
FROM dbo.tblPostOrderTaskResource AS R
LEFT OUTER JOIN dbo.tblPostOrderTask AS P ON P.intPostOrderTaskID = R.intPostOrderTaskID
LEFT OUTER JOIN dbo.tblOrderTask AS T ON T.intOrderTaskID = P.intOrderTaskID
LEFT OUTER JOIN dbo.tblOrder AS O ON O.intOrderID = T.intOrderID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = R.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = R.intUpdatedBy
ORDER BY R.intPostTaskResourceID;
