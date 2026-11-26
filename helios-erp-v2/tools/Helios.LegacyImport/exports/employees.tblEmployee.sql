-- Export für «Helios.LegacyImport employees»: Mitarbeiter aus tblEmployee.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblEmployee.json speichern (Liste flacher Objekte).
--
-- Das Bild (picEmployee) wird nicht exportiert; geliefert wird nur, ob eines vorhanden ist
-- (HasPicture), damit der Bericht der Übernahme die betroffenen Mitarbeiter nennt.
-- IsGoodConductCertificate (Führungszeugnis) ist eine heikle Angabe: Im neuen System sehen und
-- ändern sie nur Administratoren. Die Übernahme trägt sie auch bei bereits übernommenen
-- Mitarbeitern nach; ihr Bericht nennt dazu nur Anzahlen.
-- Gelöschte Mitarbeiter (dbStatus = 'D') und die aller Firmen sind enthalten; gelöschte werden als
-- gelöscht übernommen, die Firma wählt die Übernahme.
SELECT
    e.intEmployeeID,
    e.intEmpAddrID,
    e.intType,
    e.IsActive,
    e.IsGoodConductCertificate,
    CASE WHEN DATALENGTH(e.picEmployee) > 0 THEN 1 ELSE 0 END AS HasPicture,
    e.intCompDepID,
    e.intCompanyID,
    e.dbStatus,
    e.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    e.dtmCreatedDate,
    e.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    e.dtmUpdatedDate
FROM tblEmployee AS e
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = e.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = e.intUpdatedBy
ORDER BY e.intEmployeeID;
