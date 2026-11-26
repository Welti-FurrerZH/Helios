-- Export für die Datenübernahme «Auftrag» (Helios.LegacyImport order-carriers): Verkehrsträger
-- (Reiter «International») aus tblOrderCarrier. Nur lesend. Ergebnis als
-- <Export-Ordner>/tblOrderCarrier.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Verkehrsträger, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme
-- wählt die Firma des Mandanten und übernimmt gelöschte Zeilen und Zeilen gelöschter Aufträge nicht
-- (IsOrderDeleted). Sortiert nach intOrderCarrierID.
--
-- strPortOfDeparture beschriftet die Maske mit «Chargeable weight(lbs)», strPortOfArrival mit
-- «Motor-Fahrzeug». decAmountFC bis IsApproved und strDescription stammen aus der Offerte und sind
-- in der Maske gesperrt. intShippingAddrID/DID verweisen auf tblAddress/tblAddressContact,
-- intCurrencyID auf tblCurrency, intVATID auf tblVAT. Nicht exportiert (W-05): intCompDepID,
-- intCompDepBraID.
SELECT
    C.intOrderCarrierID,
    C.intOrderID,
    CASE WHEN O.dbStatus = 'D' THEN 1 ELSE 0 END AS IsOrderDeleted,
    C.intReferenceOrderCarrierID,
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
    CU.strUserName AS strCreatedByName,
    C.dtmCreatedDate,
    C.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    C.dtmUpdatedDate
FROM dbo.tblOrderCarrier AS C
LEFT OUTER JOIN dbo.tblOrder AS O ON O.intOrderID = C.intOrderID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = C.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = C.intUpdatedBy
ORDER BY C.intOrderCarrierID;
