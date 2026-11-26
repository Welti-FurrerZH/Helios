-- Export für «Helios.LegacyImport agencies»: Agenturen aus tblTempResourceGroup (Maske «Agentur Kontakt»).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblTempResourceGroup.json speichern (Liste flacher Objekte).
--
-- strRemarks ist der Text der Bestell-Mail; das Altsystem speichert ihn als RTF. Die Übernahme
-- wandelt ihn in reinen Text und nennt die betroffenen Zeilen.
-- dtmTimeToSend ist die Versandzeit; nur die Uhrzeit zählt (das Datum ist 1900-01-01).
-- Gelöschte Agenturen (dbStatus = 'D') und die aller Firmen und Bereiche sind enthalten; gelöschte
-- werden als gelöscht übernommen, die Firma wählt die Übernahme.
SELECT
    g.intTempResourceGroupID,
    g.strAgencyName,
    g.strName,
    g.strAddress1,
    g.intCountryID,
    g.strZip,
    g.strCity,
    g.strPhone1,
    g.strPhone2,
    g.strRemarks,
    g.strEMail,
    g.dtmTimeToSend,
    g.IsActive,
    g.intCompDepID,
    g.intCompanyID,
    g.dbStatus,
    g.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    g.dtmCreatedDate,
    g.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    g.dtmUpdatedDate
FROM tblTempResourceGroup AS g
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = g.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = g.intUpdatedBy
ORDER BY g.intTempResourceGroupID;
