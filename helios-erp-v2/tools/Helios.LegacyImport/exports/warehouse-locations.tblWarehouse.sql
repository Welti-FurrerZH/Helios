-- Export für die Datenübernahme «Lager» (Helios.LegacyImport warehouse-locations; Entwurf Lager 7):
-- Lagerhäuser aus tblWarehouse (Art 1), alle Firmen und auch gelöschte (17). Nur lesend.
-- Ergebnis als <Export-Ordner>/tblWarehouse.json speichern (Liste flacher Objekte).
--
-- strState, intTotalRacks, intTotalBins und decTotalVolume zählt die Übernahme nur (Werte ungleich 0
-- im Bericht); das neue System berechnet Summen aus dem Baum. Nicht exportiert: decTotalAvailable,
-- decTotalOccupied (gespeicherte Summen ohne Leser).
SELECT
    W.intWarehouseID,
    W.strName,
    W.strAddress1,
    W.strAddress2,
    W.strCity,
    W.strState,
    W.strZip,
    W.intCountryID,
    W.strPhone,
    W.strFax,
    W.intTotalRacks,
    W.intTotalBins,
    W.decTotalVolume,
    W.IsRepair,
    W.intCustomerID,
    W.intCompDepID,
    W.intCompanyID,
    W.dbStatus,
    W.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    W.dtmCreatedDate,
    W.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    W.dtmUpdatedDate
FROM dbo.tblWarehouse AS W
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = W.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = W.intUpdatedBy
ORDER BY W.intWarehouseID;
