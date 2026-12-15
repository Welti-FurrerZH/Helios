-- Export für «Helios.LegacyImport wms-clients» (Entwurf WMS-Kern 7.2): Lagerkunden aus tblCompanyDepartment
-- der WMS-Datenbank. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-clients; Ergebnis als
-- <Export-Ordner>/WMS_tblCompanyDepartment.json.
--
-- strSourceDb und der Filter auf DB_NAME() schützen vor der falschen Datenbank: gegen die ERP-Datenbank liefert
-- die Abfrage keine Zeile, und die Übernahme bricht ab. Die Texte (intText1 bis intText6) liefert
-- wms-clients.WMS_tblTextDetail.sql. Ohne strToken und ohne Druckerangaben ausser strOtherPagesTray (Teil 4).
-- Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    D.intCompDepID,
    D.intDepNumber,
    D.strAbbr,
    D.strName,
    D.strNotes,
    D.intPriceID,
    D.strOtherPagesTray,
    D.strEMail,
    D.intCustomerID,
    D.intText1_tx_key,
    D.intText2_tx_key,
    D.intText3_tx_key,
    D.intText4_tx_key,
    D.intText5_tx_key,
    D.intText6_tx_key,
    D.intCompanyID,
    D.dbStatus,
    D.dtmCreatedDate,
    CU.strUserName AS strCreatedByName,
    D.dtmUpdatedDate,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblCompanyDepartment AS D
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = D.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = D.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY D.intCompDepID;
