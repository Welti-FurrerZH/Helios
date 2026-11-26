-- Export für «Helios.LegacyImport agency-vehicles»: Zeiträume der Agenturfahrzeuge aus tblTempResourceDetail
-- (Liste «Detail» der Maske «Agenturfahrzeug»).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblTempResourceDetailVehicle.json speichern (Liste flacher Objekte).
--
-- tblTempResourceDetail enthält die Zeiträume der Agenturmitarbeiter und der Agenturfahrzeuge.
-- Diese Datei liefert nur die Zeilen, deren Ressource ein Fahrzeug ist (intResourceType = 2).
-- dtmDateFrom und dtmDateTo: nur das Datum zählt; beide Tage gehören zum Zeitraum.
-- intFunctionID der Detailzeile wird nicht übernommen (die Funktion steht am Fahrzeug); die
-- Übernahme meldet nur, wo sie von der Funktion des Fahrzeugs abweicht.
-- Gelöschte Zeilen (dbStatus = 'D') sind enthalten; sie werden als gelöscht übernommen.
SELECT
    d.intTempResourceDID,
    d.intTempResourceID,
    d.intFunctionID,
    d.dtmDateFrom,
    d.dtmDateTo,
    d.intCompDepID,
    d.intCompanyID,
    d.dbStatus,
    d.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    d.dtmCreatedDate,
    d.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    d.dtmUpdatedDate
FROM tblTempResourceDetail AS d
INNER JOIN tblTempResource AS r ON r.intTempResourceID = d.intTempResourceID
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = d.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = d.intUpdatedBy
WHERE r.intResourceType = 2
ORDER BY d.intTempResourceDID;
