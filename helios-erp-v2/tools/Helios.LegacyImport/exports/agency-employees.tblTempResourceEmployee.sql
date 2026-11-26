-- Export für «Helios.LegacyImport agency-employees»: Agenturmitarbeiter aus tblTempResource
-- (Maske «Agenturmitarbeiter»). Nur lesend.
-- Ergebnis als <Export-Ordner>/tblTempResourceEmployee.json speichern (Liste flacher Objekte).
--
-- tblTempResource führt Agenturmitarbeiter (intResourceType = 1) und Agenturfahrzeuge
-- (intResourceType = 2) in derselben Tabelle. Hier stehen nur die Mitarbeiter; die Fahrzeuge
-- exportiert der Befehl der Maske «Agenturfahrzeug» in eine eigene Datei.
--
-- strRemarks ist die Bemerkung; das Altsystem speichert sie als RTF. Die Übernahme wandelt sie in
-- reinen Text und nennt die betroffenen Zeilen.
-- Gelöschte Zeilen (dbStatus = 'D') und die aller Firmen und Bereiche sind enthalten; gelöschte
-- werden als gelöscht übernommen, die Firma wählt die Übernahme.
SELECT
    r.intTempResourceID,
    r.intTempResourceGroupID,
    r.intTempResourceNo,
    r.intResourceType,
    r.intFunctionID,
    r.strAgencyName,
    r.strName,
    r.strAddress1,
    r.intCountryID,
    r.strZip,
    r.strCity,
    r.strPhone1,
    r.strPhone2,
    r.strRemarks,
    r.intLicenseType,
    r.IsActive,
    r.IsIntern,
    r.intCompDepID,
    r.intCompanyID,
    r.dbStatus,
    r.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    r.dtmCreatedDate,
    r.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    r.dtmUpdatedDate
FROM tblTempResource AS r
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = r.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = r.intUpdatedBy
WHERE r.intResourceType = 1
ORDER BY r.intTempResourceID;
