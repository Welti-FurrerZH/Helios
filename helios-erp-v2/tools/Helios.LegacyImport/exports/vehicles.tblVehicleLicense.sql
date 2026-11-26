-- Export für «Helios.LegacyImport vehicles»: Führerschein-Kategorien der Fahrzeuge aus tblVehicleLicense.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblVehicleLicense.json speichern (Liste flacher Objekte).
--
-- intType ist die Nummer eines Werts des Typs 1031 (Führerschein) der Typenverwaltung.
-- Gelöschte Zeilen (dbStatus = 'D') sind enthalten; die Übernahme lässt sie weg und zählt sie.
SELECT
    l.intVehicleDID,
    l.intVehicleID,
    l.intType,
    l.intCompanyID,
    l.dbStatus
FROM tblVehicleLicense AS l
ORDER BY l.intVehicleDID;
