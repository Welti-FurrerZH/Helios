-- Export für die Datenübernahme «Auftrag» (Helios.LegacyImport order-task-assignments): Zuteilungen
-- von Ressourcen an Etappen aus tblOrderTaskResource. Nur lesend. Ergebnis als
-- <Export-Ordner>/tblOrderTaskResource.json speichern (Liste flacher Objekte). Dieselbe Datei liest
-- der Befehl «order-links» nochmals (intOrderTaskResourceGroupID).
--
-- Eine Zeile je Zuteilung, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt die
-- Firma des Mandanten und übernimmt gelöschte Zeilen und Zeilen gelöschter Etappen oder Aufträge
-- nicht (IsTaskDeleted, IsOrderDeleted). Sortiert nach intTaskResourceID.
--
-- intResourceType 1 = Mitarbeiter, 2 = Fahrzeug; intResourceID über 100000 ist eine
-- Agentur-Ressource (intTempResourceID + 100000). dtmTaskDateFrom («Datum von» der Etappe) dient nur
-- als Ersatz, wenn die Zuteilung kein Datum trägt. Nicht exportiert (W-05): intCompDepID,
-- intCompDepBraID.
SELECT
    R.intTaskResourceID,
    R.intOrderID,
    R.intOrderTaskID,
    CASE WHEN O.dbStatus = 'D' THEN 1 ELSE 0 END AS IsOrderDeleted,
    CASE WHEN T.dbStatus = 'D' THEN 1 ELSE 0 END AS IsTaskDeleted,
    T.dtmDateFrom AS dtmTaskDateFrom,
    R.intResourceType,
    R.intResourceID,
    R.intFunctionID,
    R.dtmDateFrom,
    R.dtmDateTo,
    R.dtmTimeFrom,
    R.dtmTimeTo,
    R.dtmGrossTimeFrom,
    R.dtmGrossTimeTo,
    R.IsBroken,
    R.IsScheduled,
    R.IsWish,
    R.IsLeader,
    R.intTaskResourceAltID,
    R.intStatusSMS,
    R.intCompDepLocID,
    R.strSMSremarks,
    R.strMobile,
    R.intOrderTaskResourceGroupID,
    R.intCompanyID,
    R.dbStatus,
    R.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    R.dtmCreatedDate,
    R.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    R.dtmUpdatedDate
FROM dbo.tblOrderTaskResource AS R
LEFT OUTER JOIN dbo.tblOrderTask AS T ON T.intOrderTaskID = R.intOrderTaskID
LEFT OUTER JOIN dbo.tblOrder AS O ON O.intOrderID = R.intOrderID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = R.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = R.intUpdatedBy
ORDER BY R.intTaskResourceID;
