-- Export für die Datenübernahme «Auftrag» (Helios.LegacyImport order-number-counters): Zähler der
-- Auftragsnummern aus xst_AutoId. Nur lesend. Ergebnis als <Export-Ordner>/xst_AutoId.json speichern
-- (Liste flacher Objekte).
--
-- Bewusst alle Zeilen (rund 300, nur Name und Stand des Zählers): Die Datei heisst nach der Tabelle;
-- exportiert ein anderer Befehl ebenfalls xst_AutoId, überschreibt er sie so mit denselben Zeilen.
-- Die Übernahme liest nur die Schlüssel ORDER_NO_<Bereichsnummer> (P/usp_ORDE_NO_GetOrderNo.sql:34)
-- und rechnet den Stand in die zuletzt vergebene Auftragsnummer um. rowguid wird nicht gebraucht.
SELECT
    A.strTableName,
    A.intTableId
FROM dbo.xst_AutoId AS A
ORDER BY A.strTableName;
