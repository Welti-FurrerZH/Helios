-- Export für «Helios.LegacyImport agency-employees»: Zeiträume der Agenturmitarbeiter aus
-- tblTempResourceDetail (Liste «Detail» der Maske «Agenturmitarbeiter»). Nur lesend.
-- Ergebnis als <Export-Ordner>/tblTempResourceEmployeeDetail.json speichern (Liste flacher Objekte).
--
-- Nur die Zeiträume der Agenturmitarbeiter (tblTempResource.intResourceType = 1); die der
-- Agenturfahrzeuge exportiert der Befehl der Maske «Agenturfahrzeug».
-- Gelöschte Zeilen (dbStatus = 'D') sind enthalten; die Übernahme lässt sie weg und zählt sie.
-- intFunctionID, intCompDepID und intCompDepBraID der Zeiträume setzt die Maske nicht; sie werden
-- nur zur Auswertung im Bericht der Übernahme mitgeliefert.
SELECT
    d.intTempResourceDID,
    d.intTempResourceID,
    d.intFunctionID,
    d.dtmDateFrom,
    d.dtmDateTo,
    d.intCompDepID,
    d.intCompDepBraID,
    d.intCompanyID,
    d.dbStatus
FROM tblTempResourceDetail AS d
INNER JOIN tblTempResource AS r ON r.intTempResourceID = d.intTempResourceID
WHERE r.intResourceType = 1
ORDER BY d.intTempResourceDID;
