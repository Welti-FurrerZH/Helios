-- Export für die Datenübernahme «Offerte» (Helios.LegacyImport offer-calculations): Verkehrsträger aus tblQuotationCarrier.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblQuotationCarrier.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Verkehrsträger, auch gelöschte (dbStatus = 'D'); sortiert nach intQuotationID, dann
-- Schlüssel. intCarrierType ist der Typ 1240, intShippingAddrID/intShippingAddrDID die Reederei
-- (tblAddress, tblAddressDetail). strPortOfDeparture ist in der Maske mit «Chargeable weight(lbs)»,
-- strPortOfArrival mit «Motor-Fahrzeug» beschriftet und wird nach diesem Inhalt übernommen.
-- Die Summen (decAmountFC, decAmount, decProfitPercent, decProfitAmount, decAmountSell) sind nur zum
-- Vergleich enthalten: Die Übernahme bildet die Summen aus den Kalkulationszeilen (F-13).
-- decPriceSell, intVATID, decQtyActual, decAmountActual und intCurrencyID haben kein Feld; der
-- Bericht zählt Verkehrsträger mit Wert.
SELECT
    C.intQuotCarrierID,
    C.intQuotationID,
    C.intCarrierType,
    C.intSort,
    C.intShippingAddrID,
    C.intShippingAddrDID,
    C.intNoOfLiftvan,
    C.strBLNo,
    C.strSealNo,
    C.strContainerNo,
    C.dtmETSDate,
    C.strETSCity,
    C.dtmETADate,
    C.strETACity,
    C.intNoOfSkybox,
    C.strAWB,
    C.strAirline,
    C.strShipName,
    C.strPortOfArrival,
    C.strPortOfDeparture,
    C.decVolumeM3,
    C.decVolumeCuft,
    C.decWeightCuft,
    C.decWeightKg,
    C.decWeightLbs,
    C.dtmPickupDate,
    C.dtmDeliveryDate,
    C.dtmPackingDate,
    C.intNoOfCollis,
    C.strDuration,
    C.decAmountFC,
    C.decAmount,
    C.decProfitPercent,
    C.decProfitAmount,
    C.decPriceSell,
    C.decAmountSell,
    C.intVATID,
    C.decQtyActual,
    C.decAmountActual,
    C.intCurrencyID,
    C.IsPrint,
    C.IsActive,
    C.IsApproved,
    C.strDescription,
    C.intCompanyID,
    C.dbStatus,
    C.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    C.dtmCreatedDate,
    C.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    C.dtmUpdatedDate
FROM tblQuotationCarrier AS C
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = C.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = C.intUpdatedBy
ORDER BY C.intQuotationID, C.intQuotCarrierID;
