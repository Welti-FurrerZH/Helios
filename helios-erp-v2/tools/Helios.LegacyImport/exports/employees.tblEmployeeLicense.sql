-- Export für «Helios.LegacyImport employees»: Führerscheine und Bewilligungen der Mitarbeiter aus tblEmployeeLicense.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblEmployeeLicense.json speichern (Liste flacher Objekte).
--
-- intType: 1 = Führerschein (intLicenseType ist eine Nummer des Typs 1031), 2 = Bewilligung (Typ 1047).
-- Gelöschte Zeilen (dbStatus = 'D') sind enthalten; die Übernahme lässt sie weg und zählt sie.
SELECT
    l.intEmplLicenseID,
    l.intEmployeeID,
    l.intType,
    l.intLicenseType,
    l.intCompanyID,
    l.dbStatus
FROM tblEmployeeLicense AS l
ORDER BY l.intEmplLicenseID;
