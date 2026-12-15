-- Export für «Helios.LegacyImport wms-check» (Entwurf WMS-Kern 7.6): Kopfzeilen der Dokumente der
-- WMS-Datenbank ohne Inhalt (binDocument bleibt in der Datenbank). Die Prüfung nennt Dokumente ohne
-- ERP-Gegenstück (intReferenceDocID = 0), damit sie mit der Übernahme der Dokumentablage nicht verloren gehen.
-- Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-check; Ergebnis als
-- <Export-Ordner>/WMS_tblDocument.json.
SELECT
    DB_NAME() AS strSourceDb,
    D.intDocID,
    D.intReferenceDocID,
    D.intSchemaTableID,
    D.intDataID,
    D.strTitle,
    D.strDocType,
    DATALENGTH(D.binDocument) AS intDocumentBytes,
    D.intCompDepID,
    D.intCompanyID,
    D.dbStatus,
    D.dtmCreatedDate
FROM dbo.tblDocument AS D
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY D.intDocID;
