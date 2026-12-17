-- Export für «Helios.LegacyImport wms-scanner-users» (Entwurf WMS-Scanner 7.1, 7.2; nur Bericht): Buchungen der
-- Handscanner je Benutzer. Die Scanner-Prozeduren (usp_WMS_SD_WARE_*) schreiben «… von Scanner …» in strRemarks
-- des Seriennummern-Journals; gezählt wird je intCreatedBy mit dem letzten Datum. Nur lesend. Aufruf nur mit
-- --db XS_WMS_DATA_Welti --only wms-scanner-users; Ergebnis als <Export-Ordner>/WMS_ScannerUsage.json.
-- Grösse: tblItemSerialNoJournal 80'382 Zeilen (16.5 MB). LIKE mit führendem Platzhalter kann keinen Index nutzen;
-- die Abfrage liest die Tabelle einmal ganz. Das Ergebnis hat höchstens eine Zeile je Benutzer (184).
SELECT
    DB_NAME() AS strSourceDb,
    J.intCreatedBy AS intUserID,
    COUNT(*) AS intRows,
    MAX(J.dtmCreatedDate) AS dtmLast
FROM dbo.tblItemSerialNoJournal AS J
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
  AND J.strRemarks LIKE N'%von Scanner%'
GROUP BY J.intCreatedBy
ORDER BY J.intCreatedBy;
