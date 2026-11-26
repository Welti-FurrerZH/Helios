-- Export für «Helios.LegacyImport agency-vehicles»: Agenturfahrzeuge aus tblTempResource (Maske «Agenturfahrzeug»).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblTempResourceVehicle.json speichern (Liste flacher Objekte).
--
-- tblTempResource enthält Agenturmitarbeiter (intResourceType = 1) und Agenturfahrzeuge
-- (intResourceType = 2). Diese Datei liefert nur die Fahrzeuge; die Mitarbeiter exportiert der
-- Befehl der Maske «Agenturmitarbeiter» in eine eigene Datei.
-- intTempResourceGroupID verweist auf die Agentur (Befehl «agencies»), intFunctionID auf den
-- Fahrzeugtyp (Befehl «resource-functions»), intCompDepID auf den Bereich (Befehl «departments»).
-- intLicenseType ist die Nummer eines Werts des Typs 1031 (Führerschein) der Typenverwaltung.
-- Anschrift, Telefon und Bemerkungen zeigt die Maske «Agenturfahrzeug» nicht; sie werden nicht
-- übernommen. HasContactData meldet nur, ob eine Zeile dort trotzdem etwas trägt.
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
    r.intLicenseType,
    r.IsActive,
    r.IsIntern,
    r.intCompDepID,
    r.intCompanyID,
    CASE
        WHEN LEN(ISNULL(r.strAddress1, '')) > 0
          OR LEN(ISNULL(r.strZip, '')) > 0
          OR LEN(ISNULL(r.strCity, '')) > 0
          OR LEN(ISNULL(r.strPhone1, '')) > 0
          OR LEN(ISNULL(r.strPhone2, '')) > 0
          OR LEN(ISNULL(r.strRemarks, '')) > 0
          OR ISNULL(r.intCountryID, 0) <> 0
        THEN 1
        ELSE 0
    END AS HasContactData,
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
WHERE r.intResourceType = 2
ORDER BY r.intTempResourceID;
