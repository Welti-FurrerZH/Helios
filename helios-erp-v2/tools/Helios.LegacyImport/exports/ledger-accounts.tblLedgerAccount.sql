-- Export für «Helios.LegacyImport ledger-accounts»: Buchungskonten aus tblLedgerAccount.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblLedgerAccount.json speichern (Liste flacher Objekte).
--
-- intType ist die Nummer (tblTypeMaster.intValue) eines Werts des Typs 1152 «Kontoart»; sie wird
-- unverändert übernommen. Die Werte selbst liefert der Befehl «types».
-- intCompDepID verweist auf tblCompanyDepartment; die Übernahme ordnet den Bereich über dessen
-- Schlüssel des Altsystems zu (vorher den Befehl «departments» ausführen). 0 oder leer = kein Bereich.
-- Gelöschte Konten (dbStatus = 'D') sind enthalten; sie werden als gelöscht übernommen.
SELECT
    L.intLedgerID,
    L.strAccountNo,
    L.strDescription,
    L.intType,
    L.intCompDepID,
    L.intCompanyID,
    L.dbStatus,
    L.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    L.dtmCreatedDate,
    L.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    L.dtmUpdatedDate
FROM dbo.tblLedgerAccount AS L
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = L.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = L.intUpdatedBy
ORDER BY L.intLedgerID
