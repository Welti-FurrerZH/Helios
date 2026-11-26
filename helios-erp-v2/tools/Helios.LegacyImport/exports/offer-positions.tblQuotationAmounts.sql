-- Export für die Datenübernahme «Offerte» (Helios.LegacyImport offer-positions): Kopfbeträge der Offerten aus tblQuotation.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblQuotationAmounts.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Offerte mit Nettobetrag (decNetFlatRate), Rabattbetrag (decDiscAmount) und
-- Gesamtbetrag (decGrossFlatRate), je in Haus- und Fremdwährung. Sie werden unverändert als Summen
-- der Offerte übernommen (offer_totals, gekennzeichnet als Stand der Übernahme, MwSt. leer). Eigene
-- Datei statt tblQuotation.json, weil alle Exporte im selben Ordner liegen und der Befehl «offers»
-- eine andere Spaltenliste von tblQuotation liefert. Sortiert nach intQuotationID.
SELECT
    Q.intQuotationID,
    Q.IsFlatRate,
    Q.decNetFlatRate,
    Q.decDiscAmount,
    Q.decGrossFlatRate,
    Q.decNetFlatRateFC,
    Q.decDiscAmountFC,
    Q.decGrossFlatRateFC,
    Q.intCompanyID,
    Q.dbStatus
FROM tblQuotation AS Q
ORDER BY Q.intQuotationID;
