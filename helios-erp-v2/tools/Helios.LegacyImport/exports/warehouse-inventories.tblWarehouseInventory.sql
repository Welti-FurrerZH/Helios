-- Export für die Datenübernahme «Lager» (Helios.LegacyImport warehouse-inventories; Entwurf Lager 7):
-- Inventurläufe aus tblWarehouseInventory, alle Firmen und auch gelöschte (6). Nur lesend.
-- Ergebnis als <Export-Ordner>/tblWarehouseInventory.json speichern (Liste flacher Objekte).
--
-- Die Nummer eines Laufs ist sein alter Schlüssel; der Zähler inventory-number wird auf den höchsten
-- Wert gehoben. Status 0 wird 1, ein leeres Datum (1.1.1900) das Datum der Anlage.
SELECT
    I.intWarehouseInventoryID,
    I.strInventoryName,
    I.dtmInventoryDate,
    I.intStatus,
    I.intUserID,
    I.intCompDepID,
    I.intCompanyID,
    I.dbStatus,
    I.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    I.dtmCreatedDate,
    I.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    I.dtmUpdatedDate
FROM dbo.tblWarehouseInventory AS I
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = I.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = I.intUpdatedBy
ORDER BY I.intWarehouseInventoryID;
