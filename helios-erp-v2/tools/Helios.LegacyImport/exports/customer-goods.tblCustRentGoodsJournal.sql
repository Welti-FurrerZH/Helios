-- Export für die Datenübernahme «Kundenlager» (Helios.LegacyImport customer-goods; Entwurf Kundenlager
-- 7.1 bis 7.3): Güterjournal aus tblCustRentGoodsJournal (rund 118'000 Zeilen, 35 MB), alle Spalten,
-- alle Firmen und auch gelöschte. Nur lesend. Ergebnis als <Export-Ordner>/tblCustRentGoodsJournal.json
-- speichern (Liste flacher Objekte).
--
-- Sortiert nach Gut und Schlüssel: Die Übernahme liest die Datei als Strom und hält die Zeilen eines
-- Guts im selben Block; eine andere Sortierung bricht sie ab.
SELECT
    J.intGoodsJournalID,
    J.intCustGoodsID,
    J.intOrderID,
    J.intOrderTaskID,
    J.intMoveType,
    J.intStatus,
    J.decQty,
    J.strText,
    J.dtmValDate,
    J.dtmMoveDate,
    J.dtmMoveTime,
    J.intMappingIDFrom,
    J.intMappingIDTo,
    J.intUserID,
    J.intCustomerID,
    J.strCustomsNo,
    J.decValueCustom,
    J.strCustomRemark,
    J.decWeight,
    J.intCountryID,
    J.strPackageType,
    J.strCustomOffice,
    J.dtmCustomsNo,
    J.decWeightNet,
    J.intOZLorZFLIN,
    J.intOZLorZFLOUT,
    J.intCompanyID,
    J.dbStatus,
    J.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    J.dtmCreatedDate,
    J.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    J.dtmUpdatedDate
FROM dbo.tblCustRentGoodsJournal AS J
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = J.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = J.intUpdatedBy
ORDER BY J.intCustGoodsID, J.intGoodsJournalID;
