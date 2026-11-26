-- Export für die Datenübernahme «Offerte» (Helios.LegacyImport offer-positions): Positionen aus tblQuotationDetail.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblQuotationDetail.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Position, auch gelöschte (dbStatus = 'D'); sortiert nach intQuotationID, dann
-- Etappe (intQuotationTaskID) und Schlüssel. intItemID verweist auf tblItem (vorher «items»
-- ausführen); Art, Text, Einheit, Schalter und MwSt.-Code nimmt die Übernahme aus dem heutigen
-- Artikel. Die Beträge (Haus- und Fremdwährung) werden unverändert übernommen und nicht neu
-- gerechnet. Die Rabattbeträge 2 bis 4 und intStatus haben kein Feld; der Bericht zählt Werte ungleich 0.
SELECT
    D.intQuotationDID,
    D.intQuotationID,
    D.intQuotationTaskID,
    D.intItemID,
    D.decHRPeriod,
    D.decQty,
    D.decPrice,
    D.decPriceFC,
    D.decDiscount,
    D.decNetAmount,
    D.decDiscAmount,
    D.decDiscAmount2,
    D.decDiscAmount3,
    D.decDiscAmount4,
    D.decGrossAmount,
    D.decNetAmountFC,
    D.decDiscAmountFC,
    D.decDiscAmountFC2,
    D.decDiscAmountFC3,
    D.decDiscAmountFC4,
    D.decGrossAmountFC,
    D.intStatus,
    D.intCompanyID,
    D.dbStatus,
    D.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    D.dtmCreatedDate,
    D.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    D.dtmUpdatedDate
FROM tblQuotationDetail AS D
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = D.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = D.intUpdatedBy
ORDER BY D.intQuotationID, D.intQuotationTaskID, D.intQuotationDID;
