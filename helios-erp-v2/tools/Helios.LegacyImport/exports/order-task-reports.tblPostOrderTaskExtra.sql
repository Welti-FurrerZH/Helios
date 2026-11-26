-- Export für die Datenübernahme «Rückmeldung» (Helios.LegacyImport order-task-reports): Zuschläge
-- aus tblPostOrderTaskExtra. Nur lesend. Ergebnis als <Export-Ordner>/tblPostOrderTaskExtra.json
-- speichern (Liste flacher Objekte). Die Datei ist freiwillig.
--
-- Zuschläge werden nicht übernommen (Reg. C-060); die Tabelle war bei der Analyse leer (0 Zeilen).
-- Der Export dient nur dem Nachweis im Bericht: Enthält die Tabelle am Tag der Übernahme doch
-- Zeilen, nennt der Bericht ihre alten Schlüssel. Sortiert nach intPostExtraID.
SELECT
    E.intPostExtraID,
    E.intPostTaskResourceID,
    E.intType,
    E.decAmount,
    E.intCompanyID,
    E.dbStatus
FROM dbo.tblPostOrderTaskExtra AS E
ORDER BY E.intPostExtraID;
