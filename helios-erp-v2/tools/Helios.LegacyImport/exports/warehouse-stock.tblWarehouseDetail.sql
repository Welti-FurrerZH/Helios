-- Export für die Datenübernahme «Lager» (Helios.LegacyImport warehouse-stock; Entwurf Lager 7):
-- Bestände aus tblWarehouseDetail mit ihrer Zuordnung im Baum (tblWarehouseMapping Typ 7; intParentID
-- ist die Zuordnung des Orts), alle Firmen und auch gelöschte (859). Nur lesend.
-- Ergebnis als <Export-Ordner>/tblWarehouseDetail.json speichern (Liste flacher Objekte).
--
-- (Gesamtplan G-W05) Kein eigener Export von tblItem: der Vergleich der Mengen je Artikel liest
-- tblItem.json der Übernahme items (exports/items.tblItem.sql führt decQtyTotal und
-- decQtyAtCustomer); ein eigener Export überschriebe diese Datei. Eine Bestandszeile mit zwei
-- Zuordnungen erscheint zweimal; die Übernahme wählt eine und nennt den Schlüssel im Bericht.
SELECT
    D.intDetailID,
    D.intItemID,
    D.decQty,
    D.decQtyReserved,
    D.intRentAcountID,
    D.intCompanyID,
    D.dbStatus,
    D.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    D.dtmCreatedDate,
    D.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    D.dtmUpdatedDate,
    M.intMappingID,
    M.intParentID,
    M.dbStatus AS strMappingStatus
FROM dbo.tblWarehouseDetail AS D
LEFT OUTER JOIN dbo.tblWarehouseMapping AS M ON M.intType = 7 AND M.intElementID = D.intDetailID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = D.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = D.intUpdatedBy
ORDER BY M.intParentID, D.intItemID, D.intDetailID;
