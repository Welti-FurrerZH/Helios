-- Export für die Datenübernahme «Agentur Bestellung» (Helios.LegacyImport agency-orders):
-- Arbeitspapiere der Bestellungen aus tblOrderTaskResourceGroupDocument. Nur lesend. Ergebnis als
-- <Export-Ordner>/tblOrderTaskResourceGroupDocument.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Arbeitspapier, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme
-- wählt die Firma des Mandanten und übernimmt gelöschte Zeilen nicht. Sortiert nach
-- intOrderTaskResourceGroupDocumentID.
--
-- Die Tabelle enthält keine Dokumente (kein PDF, keine Binärdaten): Eine Zeile sagt nur, zu welcher
-- Etappe (intOrderTaskID, Befehl «order-tasks») einer Bestellung (intOrderTaskResourceGroupID)
-- Auftragsschein und Lieferschein mitgesendet werden (IsChecked). strOrderNo ist die Beschriftung
-- «Nr.-A-Etappe». Nicht exportiert: intCompDepID (der Bereich steht an der Bestellung).
SELECT
    D.intOrderTaskResourceGroupDocumentID,
    D.intOrderTaskResourceGroupID,
    D.intOrderID,
    D.intOrderTaskID,
    D.strOrderNo,
    D.IsChecked,
    D.intCompanyID,
    D.dbStatus,
    D.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    D.dtmCreatedDate,
    D.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    D.dtmUpdatedDate
FROM dbo.tblOrderTaskResourceGroupDocument AS D
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = D.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = D.intUpdatedBy
ORDER BY D.intOrderTaskResourceGroupDocumentID;
