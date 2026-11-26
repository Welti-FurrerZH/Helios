-- Export für die Datenübernahme «Kunde» (Helios.LegacyImport customers): Bewilligungen der Kunden
-- aus tblCustomerLicense.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblCustomerLicense.json speichern (Liste flacher
-- Objekte; ohne Zeilen eine leere Liste).
--
-- Eine Zeile je Bewilligung eines Kunden, auch gelöschte (dbStatus = 'D'); die Übernahme übergeht
-- gelöschte. intLicenseType ist die Nummer eines Werts des Typs 1047 in tblTypeMaster und wird
-- unverändert übernommen. intType trägt in der Maske «Kunde» fest den Wert 2.
-- Die Tabelle war bei der Analyse leer.
SELECT
    L.intCustLicenseID,
    L.intCustomerID,
    L.intType,
    L.intLicenseType,
    L.intCompanyID,
    L.dbStatus
FROM tblCustomerLicense AS L
ORDER BY L.intCustLicenseID;
