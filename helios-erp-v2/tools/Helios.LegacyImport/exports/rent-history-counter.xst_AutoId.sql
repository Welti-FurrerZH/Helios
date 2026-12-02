-- Export für die Datenübernahme «Mietkonto» (Helios.LegacyImport rent-history-counter; Entwurf
-- Mietkonto 7.3, R-54): Zähler des Mietverlaufs aus xst_AutoId. Nur lesend. Ergebnis als
-- <Export-Ordner>/xst_AutoId.json speichern (Liste flacher Objekte).
--
-- Bewusst alle Zeilen (rund 300, nur Name und Stand des Zählers): Die Datei heisst nach der Tabelle;
-- die Befehle «offers», «order-number-counters», «invoice-number-counter» und «customer-goods»
-- exportieren dieselbe Tabelle mit derselben Abfrage. Die Übernahme liest nur den Schlüssel
-- xst_trtCustRentHistoryDetail (Schlüssel xsdId der Projektbuchungen in der Abacus-Zwischendatenbank)
-- und setzt den Zähler «rent-export-key» des neuen Systems auf das Grösste aus diesem Stand, dem
-- höchsten Schlüssel im neuen System und dem bisherigen Stand. rowguid wird nicht gebraucht.
SELECT
    A.strTableName,
    A.intTableId
FROM dbo.xst_AutoId AS A
ORDER BY A.strTableName;
