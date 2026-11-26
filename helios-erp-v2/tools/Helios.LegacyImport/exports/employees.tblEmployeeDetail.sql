-- Export für «Helios.LegacyImport employees»: Qualifikationen der Mitarbeiter aus tblEmployeeDetail.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblEmployeeDetail.json speichern (Liste flacher Objekte).
--
-- intFunctionID verweist auf tblEmpVehFunction; intType wiederholt deren Art (1 = Funktion,
-- 2 = Fähigkeit, 3 = Beurteilung); intPoints sind die Punkte von 0 bis 10.
-- Gelöschte Zeilen (dbStatus = 'D') sind enthalten; die Übernahme lässt sie weg und zählt sie.
SELECT
    d.intEmployeeDID,
    d.intEmployeeID,
    d.intType,
    d.intFunctionID,
    d.intPoints,
    d.intCompanyID,
    d.dbStatus
FROM tblEmployeeDetail AS d
ORDER BY d.intEmployeeDID;
