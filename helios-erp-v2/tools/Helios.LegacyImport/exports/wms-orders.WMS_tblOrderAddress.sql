-- Export für «Helios.LegacyImport wms-orders» (Nachzug W6, Portaldaten übernommener Aufträge; Portal-Entwurf
-- WR-P28): Adressen der Aufträge der WMS-Datenbank, alle Spalten. Das Portal liest sie über
-- usp_WEBAPI_ORDE_GetOrder (Lade- und Abladeadressen nach intType und intSort). Nur lesend. Aufruf nur mit
-- --db XS_WMS_DATA_Welti --only wms-orders; Ergebnis als <Export-Ordner>/WMS_tblOrderAddress.json.
-- Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    A.intOrderAddressID,
    A.intOrderID,
    A.intOrderTaskID,
    A.intReferenceOrderAddressID,
    A.intType,
    A.intSort,
    A.strCompanyName,
    A.strName,
    A.strFirstName,
    A.strAddress1,
    A.strAddress2,
    A.strZip,
    A.strCity,
    A.intCountryID,
    A.strPhone1,
    A.strPhone2,
    A.strMobile,
    A.strFloor,
    A.strDistance,
    A.strElevator,
    A.strRemarks,
    A.IsOnDeliveryNote,
    A.intCompanyID,
    A.dbStatus,
    A.dtmCreatedDate,
    A.dtmUpdatedDate
FROM dbo.tblOrderAddress AS A
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY A.intOrderID, A.intType, A.intSort, A.intOrderAddressID;
