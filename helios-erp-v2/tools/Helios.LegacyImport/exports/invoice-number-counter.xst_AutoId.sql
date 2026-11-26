-- Export für die Datenübernahme «Rechnung» (Helios.LegacyImport invoice-number-counter): Zähler der
-- Rechnungsnummern aus xst_AutoId. Nur lesend. Ergebnis als <Export-Ordner>/xst_AutoId.json
-- speichern (Liste flacher Objekte).
--
-- Bewusst alle Zeilen (rund 300, nur Name und Stand des Zählers): Die Datei heisst nach der Tabelle;
-- die Befehle «offers» und «order-number-counters» exportieren dieselbe Tabelle mit denselben
-- Zeilen. Die Übernahme liest nur den Schlüssel INVOICE_NO (Register C-019: ein fortlaufender
-- Zähler über alle Bereiche) und setzt den neuen Zähler auf das Grösste aus diesem Stand, der
-- höchsten Rechnungsnummer in tblInvoice.json (alle Jahre, auch vor dem Stichjahr und gelöschte)
-- und der höchsten Nummer im neuen System, damit keine Nummer zweimal vergeben wird. rowguid wird
-- nicht gebraucht.
SELECT
    A.strTableName,
    A.intTableId
FROM dbo.xst_AutoId AS A
ORDER BY A.strTableName;
