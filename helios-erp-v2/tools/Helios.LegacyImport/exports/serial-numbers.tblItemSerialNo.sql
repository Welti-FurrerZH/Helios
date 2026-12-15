-- Export für «Helios.LegacyImport serial-numbers» (Entwurf WMS-Kern 3.6, 7.1, 7.3): Seriennummern der
-- ERP-Datenbank (rund 105'000 Zeilen) mit der Angabe, ob ihr Artikel Seriennummern führt (tblItem.IsSerialNo;
-- ohne: Artikelcode). intMappingID ist im ERP die Zuordnung des Fachs. Nur lesend. Aufruf mit der Vorgabe
-- --db XS_ERP_V250_Welti --only serial-numbers; Ergebnis als <Export-Ordner>/tblItemSerialNo.json. Gelöschte
-- Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    S.intSerialID,
    S.intItemID,
    I.IsSerialNo AS IsItemSerialNo,
    S.strSerialNo,
    S.intStatus,
    S.IsPrinted,
    S.intMappingID,
    S.intCompanyID,
    S.dbStatus,
    S.dtmCreatedDate,
    CU.strUserName AS strCreatedByName,
    S.dtmUpdatedDate,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblItemSerialNo AS S
LEFT OUTER JOIN dbo.tblItem AS I ON I.intItemID = S.intItemID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = S.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = S.intUpdatedBy
WHERE DB_NAME() = N'XS_ERP_V250_Welti'
ORDER BY S.intSerialID;
