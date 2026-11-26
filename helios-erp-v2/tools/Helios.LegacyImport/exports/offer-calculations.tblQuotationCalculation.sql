-- Export für die Datenübernahme «Offerte» (Helios.LegacyImport offer-calculations): Kalkulationszeilen aus tblQuotationCalculation.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblQuotationCalculation.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Kalkulationszeile, auch gelöschte (dbStatus = 'D'). intCarrierQuotationID ist die
-- Offerte des Verkehrsträgers (ersatzweise die der Zeile); nach ihr ist die Datei sortiert, damit die
-- Übernahme sie neben tblQuotationCarrier.json Offerte für Offerte liest.
-- intProfitOrTotal: 0 Kostenzeile, 1 «Profit», 2 «Total». IsOption ist in der Maske «inkludiert».
-- IsServiceItem/IsSellItem: Betrag aus den Positionen «Dienstleistung» bzw. «Verkauf»; strSupplier
-- enthält dann den Filter auf die Etappen (z. B. «intQuotationTaskID IN (…)»). intCalculationDID
-- (im Original die Nummer des Schemas statt der Schemazeile, A-039) wird nicht übernommen.
-- decRate ist im Altsystem auf zwei Stellen gekürzt (F-14) und kommt so. intCustomerID ist der
-- Agent (tblCustomer), intVATID der MwSt.-Code (tblVAT), intCurrencyID die Währung (tblCurrency).
SELECT
    QC.intQuotCalculationID,
    QC.intQuotationID,
    CASE WHEN C.intQuotationID > 0 THEN C.intQuotationID ELSE QC.intQuotationID END AS intCarrierQuotationID,
    QC.intQuotCarrierID,
    QC.intCalculationDID,
    QC.strDescription,
    QC.intCustomerID,
    QC.strSupplier,
    QC.intCurrencyID,
    QC.strCalc,
    QC.decQty,
    QC.decRate,
    QC.decPriceFC,
    QC.decAmountFC,
    QC.decPrice,
    QC.decAmount,
    QC.decProfitPercent,
    QC.IsProfitPercentEdited,
    QC.decProfitAmount,
    QC.IsProfitAmountEdited,
    QC.decPriceSell,
    QC.decAmountSell,
    QC.intVATID,
    QC.decVATAmount,
    QC.decQtyActual,
    QC.decAmountActual,
    QC.intProfitOrTotal,
    QC.IsOption,
    QC.IsServiceItem,
    QC.IsSellItem,
    QC.intSort,
    QC.intCompanyID,
    QC.dbStatus,
    QC.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    QC.dtmCreatedDate,
    QC.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    QC.dtmUpdatedDate
FROM tblQuotationCalculation AS QC
LEFT JOIN tblQuotationCarrier AS C ON C.intQuotCarrierID = QC.intQuotCarrierID
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = QC.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = QC.intUpdatedBy
ORDER BY intCarrierQuotationID, QC.intQuotCarrierID, QC.intSort, QC.intQuotCalculationID;
