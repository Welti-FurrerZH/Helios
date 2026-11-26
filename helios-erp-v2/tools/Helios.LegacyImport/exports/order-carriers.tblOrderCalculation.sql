-- Export für die Datenübernahme «Auftrag» (Helios.LegacyImport order-carriers): Kalkulationszeilen
-- der Verkehrsträger aus tblOrderCalculation (nur lesbare Abschrift aus der Offerte). Nur lesend.
-- Ergebnis als <Export-Ordner>/tblOrderCalculation.json speichern (Liste flacher Objekte). Dieselbe
-- Datei liest der Befehl «order-links» nochmals (intCalculationDID).
--
-- Eine Zeile je Kalkulationszeile, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme
-- wählt die Firma des Mandanten und übernimmt gelöschte Zeilen und Zeilen gelöschter Verkehrsträger
-- nicht (IsCarrierDeleted). Sortiert nach intOrderCarrierID und intOrderCalculationID.
--
-- intCalculationDID verweist auf tblCalculationDetail («calculation-templates»), intCustomerID auf
-- tblCustomer (Agent), intCurrencyID auf tblCurrency, intVATID auf tblVAT. intProfitOrTotal ist die
-- Art (0 Kosten, 1 Profit, 2 Total). Nicht exportiert (Vertrag 2.6): strSupplier, strCurrency;
-- (W-05) intCompDepID, intCompDepBraID.
SELECT
    K.intOrderCalculationID,
    K.intOrderID,
    K.intOrderCarrierID,
    CASE WHEN C.dbStatus = 'D' THEN 1 ELSE 0 END AS IsCarrierDeleted,
    K.intCalculationDID,
    K.strDescription,
    K.intCustomerID,
    K.intCurrencyID,
    K.strCalc,
    K.decQty,
    K.decRate,
    K.decPriceFC,
    K.decAmountFC,
    K.decPrice,
    K.decAmount,
    K.decProfitPercent,
    K.IsProfitPercentEdited,
    K.decProfitAmount,
    K.IsProfitAmountEdited,
    K.decPriceSell,
    K.decAmountSell,
    K.intVATID,
    K.decVATAmount,
    K.decQtyActual,
    K.decAmountActual,
    K.intProfitOrTotal,
    K.IsOption,
    K.IsServiceItem,
    K.IsSellItem,
    K.intSort,
    K.intCompanyID,
    K.dbStatus,
    K.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    K.dtmCreatedDate,
    K.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    K.dtmUpdatedDate
FROM dbo.tblOrderCalculation AS K
LEFT OUTER JOIN dbo.tblOrderCarrier AS C ON C.intOrderCarrierID = K.intOrderCarrierID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = K.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = K.intUpdatedBy
ORDER BY K.intOrderCarrierID, K.intOrderCalculationID;
