-- Export für die Datenübernahme «Lager» (Helios.LegacyImport warehouse-locations; Entwurf Lager 7):
-- Zuordnungen des Lagerbaums aus tblWarehouseMapping, nur die Typen 1 bis 6 (Orte; Typ 7 ist der
-- Bestand und kommt mit warehouse-stock), alle Firmen und auch gelöschte (rund 1'000). Nur lesend.
-- Ergebnis als <Export-Ordner>/tblWarehouseMapping.json speichern (Liste flacher Objekte).
--
-- intParentID: −1 = zuoberst (Lagerhaus), −9 = «nicht im Lager» (Container, Liftvan), sonst die
-- Zuordnung des übergeordneten Orts. intElementID ist der Schlüssel der Stammtabelle der Art
-- (tblWarehouse, tblWarehouseFloor, tblWarehouseRack, tblWarehouseBin, tblContainerLiftvan).
SELECT
    M.intMappingID,
    M.intParentID,
    M.intElementID,
    M.intType,
    M.intCompanyID,
    M.dbStatus,
    M.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    M.dtmCreatedDate,
    M.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    M.dtmUpdatedDate
FROM dbo.tblWarehouseMapping AS M
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = M.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = M.intUpdatedBy
WHERE M.intType BETWEEN 1 AND 6
ORDER BY M.intType, M.intMappingID;
