-- Export für «Helios.LegacyImport vehicles»: Ausfälle der Fahrzeuge aus tblVehicleLeaveDetail.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblVehicleLeaveDetail.json speichern (Liste flacher Objekte).
--
-- intVehicleLeave ist die Nummer eines Werts des Typs 1155 (Grund des Ausfalls) der Typenverwaltung.
-- dtmTimeFrom und dtmTimeTo tragen nur eine Uhrzeit; die Übernahme liest den Zeitanteil.
-- Gelöschte Zeilen (dbStatus = 'D') sind enthalten; sie werden als gelöscht übernommen.
SELECT
    d.intVehicleLeaveID,
    d.intVehicleID,
    d.intVehicleLeave,
    d.dtmLeaveDate,
    d.dtmTimeFrom,
    d.dtmTimeTo,
    d.intCompanyID,
    d.dbStatus,
    d.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    d.dtmCreatedDate,
    d.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    d.dtmUpdatedDate
FROM tblVehicleLeaveDetail AS d
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = d.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = d.intUpdatedBy
ORDER BY d.intVehicleLeaveID;
