-- Export für die Datenübernahme «Agentur Bestellung» (Helios.LegacyImport agency-orders):
-- Bestellungen aus tblOrderTaskResourceGroup. Nur lesend. Ergebnis als
-- <Export-Ordner>/tblOrderTaskResourceGroup.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Bestellung, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt
-- die Firma des Mandanten und übernimmt gelöschte Zeilen nicht. Sortiert nach
-- intOrderTaskResourceGroupID.
--
-- intTempResourceGroupID ist die Agentur (Befehl «agencies»), intCompDepID der Dispositionsbereich
-- (Befehl «departments»). intStatus: 1 bereit, 54 gesendet, 9 Fehler; leer gilt als 1. dtmDateFrom
-- ist der Tag der Bestellung (nur das Datum zählt). strDateSend ist der Versandvermerk im Wortlaut
-- («Versendet am …» oder «Fehler: …»). strRemarks sind die Bemerkungen; das Altsystem speichert sie
-- als RTF, die Übernahme wandelt sie in formatierten Text. Die Tabelle enthält keine Binärdaten.
SELECT
    G.intOrderTaskResourceGroupID,
    G.intTempResourceGroupID,
    G.intStatus,
    G.dtmDateFrom,
    G.strDateSend,
    G.strRemarks,
    G.intCompDepID,
    G.intCompanyID,
    G.dbStatus,
    G.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    G.dtmCreatedDate,
    G.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    G.dtmUpdatedDate
FROM dbo.tblOrderTaskResourceGroup AS G
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = G.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = G.intUpdatedBy
ORDER BY G.intOrderTaskResourceGroupID;
