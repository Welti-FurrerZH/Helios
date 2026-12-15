-- Export für «Helios.LegacyImport wms-orders» (Entwurf WMS-Kern 3.9, 7.2, 7.3): Positionen der WMS-Datenbank,
-- alle Spalten des Tabellenkopfs, dazu Art und Lagerkunde der Artikelgruppe und die Angaben des Artikels
-- (Lagerkunde, Seriennummern). Kundenartikel-Positionen (Gruppe der Art 1, intReferenceOrderDID = 0) werden
-- Zeilen des Lagerauftrags; die übrigen sind mit den ERP-Aufträgen übernommen. Nur lesend. Aufruf nur mit
-- --db XS_WMS_DATA_Welti --only wms-orders; Ergebnis als <Export-Ordner>/WMS_tblOrderDetail.json. Gelöschte
-- Zeilen sind enthalten. Sortiert nach Etappe und Position.
SELECT
    DB_NAME() AS strSourceDb,
    D.intOrderDID,
    D.intOrderID,
    D.intOrderTaskID,
    D.intReferenceOrderDID,
    D.intItemID,
    D.decGrossHRPeriod,
    D.decHRPeriod,
    D.decQty,
    D.decQtyDelivered,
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
    D.intInvoiceID,
    D.intOrderTyp,
    D.strRoom,
    D.intCompDepID,
    D.intCompDepBraID,
    D.intCompanyID,
    D.dbStatus,
    D.dtmCreatedDate,
    D.dtmUpdatedDate,
    IGR.intType AS intGroupType,
    IGR.intCompDepID AS intGroupCompDepID,
    ITM.intCompDepID AS intItemCompDepID,
    ITM.IsSerialNo AS IsItemSerialNo,
    ITM.strItemNo,
    CU.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblOrderDetail AS D
LEFT OUTER JOIN dbo.tblItem AS ITM ON ITM.intItemID = D.intItemID
LEFT OUTER JOIN dbo.tblItemGroup AS IGR ON IGR.intItemGrpID = ITM.intItemGrpID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = D.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = D.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY D.intOrderTaskID, D.intOrderDID;
