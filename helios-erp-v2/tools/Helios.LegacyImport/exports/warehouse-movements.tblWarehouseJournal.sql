-- Export für die Datenübernahme «Lager» (Helios.LegacyImport warehouse-movements; Entwurf Lager 7):
-- Lagerjournal aus tblWarehouseJournal (rund 1.95 Mio. Zeilen, 622 MB), alle Firmen, Jahre und auch
-- gelöschte. Nur lesend. Ergebnis als <Export-Ordner>/tblWarehouseJournal.json speichern (Liste
-- flacher Objekte).
--
-- Das Stichjahr (--from-year, Vorgabe 2020) wählt die Übernahme. Sortiert nach intJournalID (Schlüssel):
-- Die Übernahme liest die Datei als Strom und zählt die Zeilen eines Vorgangs (intQueueID) in dieser
-- Reihenfolge; eine andere Sortierung bricht sie vor dem Speichern ab. intOrderID und intOrderTaskID
-- der Auftragsposition stehen nur für den Bericht dabei. Nicht exportiert: intPurchaseID, intDetailID,
-- strSerialNo (Seriennummern gehören zum Scanner, Entwurf Lager 6.6), IsPrinted.
SELECT
    J.intJournalID,
    J.intItemID,
    J.intOrderDID,
    OD.intOrderID,
    OD.intOrderTaskID,
    J.intMoveType,
    J.decQty,
    J.intWarehouseIDFrom,
    J.intWFloorIDFrom,
    J.intWRackIDFrom,
    J.intWBinIDFrom,
    J.intWarehouseIDTo,
    J.intWFloorIDTo,
    J.intWRackIDTo,
    J.intWBinIDTo,
    J.strText,
    J.dtmMoveDate,
    J.dtmMoveTime,
    J.intUserID,
    U.strUserName,
    J.intCustomerID,
    J.intQueueID,
    J.intCompanyID,
    J.dbStatus,
    J.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    J.dtmCreatedDate,
    J.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    J.dtmUpdatedDate
FROM dbo.tblWarehouseJournal AS J
LEFT OUTER JOIN dbo.tblOrderDetail AS OD ON OD.intOrderDID = J.intOrderDID AND J.intOrderDID <> 0
LEFT OUTER JOIN dbo.tblUser AS U ON U.intUserID = J.intUserID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = J.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = J.intUpdatedBy
ORDER BY J.intJournalID;
