-- Export für die Datenübernahme «Dossier» (Helios.LegacyImport dossiers): Verknüpfungen der Dossiers
-- aus tblProjectDetail. Nur lesend. Ergebnis als <Export-Ordner>/tblProjectDetail.json speichern
-- (Liste flacher Objekte).
--
-- Eine Zeile je Verknüpfung, auch gelöschte (dbStatus = 'D') und aller Firmen; sortiert nach
-- intProjectDID. intContextType 15 = Auftrag (intDataID = tblOrder.intOrderID) wird zur Verknüpfung
-- «Auftrag im Dossier» mit ihrer Auftrags-Checkliste (intChecklistID). intContextType 10 = Offerte
-- (intDataID = tblQuotation.intQuotationID) wird nicht übernommen, nur mit tblProject.intQuotationID
-- verglichen (D-Dos-03). Gelöschte Zeilen übernimmt die Übernahme nicht; sind sie bereits übernommen
-- und im neuen System unberührt, kennzeichnet sie sie als gelöscht.
SELECT
    D.intProjectDID,
    D.intProjectID,
    D.intChecklistID,
    D.intContextType,
    D.intDataID,
    D.intCompanyID,
    D.dbStatus,
    D.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    D.dtmCreatedDate,
    D.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    D.dtmUpdatedDate
FROM dbo.tblProjectDetail AS D
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = D.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = D.intUpdatedBy
ORDER BY D.intProjectDID;
