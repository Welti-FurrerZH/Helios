-- Export für die Datenübernahme «Kundenlager» (Helios.LegacyImport customer-goods; Entwurf Kundenlager
-- 7.1 bis 7.3): Kundengüter aus tblCustRentGoods (rund 126'000 Zeilen, 42 MB), alle Spalten, alle
-- Firmen und auch gelöschte. Nur lesend. Ergebnis als <Export-Ordner>/tblCustRentGoods.json speichern
-- (Liste flacher Objekte).
--
-- Einzige Quelle dieser Datei (Gesamtplan G-W04: der Export von «warehouse-occupancy» entfällt). Die
-- Übernahme prüft beim Lesen, ob alle Spalten vorhanden sind, und bricht sonst ab. Sortiert nach
-- Schlüssel: bei doppelter intUniqueNo behält die erste Zeile die Nummer.
SELECT
    G.intCustGoodsID,
    G.intRentAccountDID,
    G.intMappingID,
    G.intStatus,
    G.intCustomerID,
    G.intCustomsID,
    G.intUniqueNo,
    G.intLabelNo,
    G.strDescription,
    G.strRemarks,
    G.decQty,
    G.decQtyReturned,
    G.strOwner,
    G.strArtist,
    G.strObjectTitle,
    G.intObjectType,
    G.intFinishingType,
    G.decValue,
    G.decValueCustom,
    G.intCurrencyID,
    G.IsInsuranceInternal,
    G.decHeight,
    G.decWidth,
    G.decDepth,
    G.strCustomerRef,
    G.strTransportRef,
    G.strOldStockNo,
    G.strOldLabelNo,
    G.strPackageType,
    G.strCreationYear,
    G.strOldMeasure,
    G.strFinishingType,
    G.dtmDateEntered,
    G.strCustomsNoIN,
    G.strCustomsNoOUT,
    G.decWeight,
    G.intCountryIDIN,
    G.intCountryIDOUT,
    G.intOrderTaskID,
    G.strCustomOfficeIN,
    G.strCustomOfficeOUT,
    G.dtmCustomsNoIN,
    G.dtmCustomsNoOUT,
    G.IsSwissExportGoods,
    G.decWeightNet,
    G.strReserve1,
    G.strReserve2,
    G.strReserve3,
    G.strReserve4,
    G.strReserve5,
    G.intOZLorZFL,
    G.dtmOZLZFLvalDate,
    G.intCompanyID,
    G.dbStatus,
    G.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    G.dtmCreatedDate,
    G.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    G.dtmUpdatedDate
FROM dbo.tblCustRentGoods AS G
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = G.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = G.intUpdatedBy
ORDER BY G.intCustGoodsID;
