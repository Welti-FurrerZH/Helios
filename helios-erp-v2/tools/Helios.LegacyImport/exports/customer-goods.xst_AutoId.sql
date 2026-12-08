-- Export für die Datenübernahme «Kundenlager» (Helios.LegacyImport customer-goods; Entwurf Kundenlager
-- 7.1): Zähler der Güter-Nr. aus xst_AutoId. Nur lesend. Ergebnis als <Export-Ordner>/xst_AutoId.json
-- speichern (Liste flacher Objekte).
--
-- Bewusst alle Zeilen (rund 300, nur Name und Stand des Zählers): Die Datei heisst nach der Tabelle;
-- die Befehle «offers», «order-number-counters», «invoice-number-counter» und «rent-history-counter»
-- exportieren dieselbe Tabelle mit derselben Abfrage. Die Übernahme liest nur den Schlüssel GOODS_UNo
-- (usp_CUST_NewCustRentGoods.sql:125) und setzt den Zähler «goods-unique» des neuen Systems auf das
-- Grösste aus diesem Stand, der höchsten Nr. der Güter im neuen System und dem bisherigen Stand.
-- rowguid wird nicht gebraucht.
SELECT
    A.strTableName,
    A.intTableId
FROM dbo.xst_AutoId AS A
ORDER BY A.strTableName;
