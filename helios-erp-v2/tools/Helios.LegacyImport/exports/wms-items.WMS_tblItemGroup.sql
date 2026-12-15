-- Export für «Helios.LegacyImport wms-items» (Entwurf WMS-Kern 3.4, 7.2): Artikelgruppen der WMS-Datenbank mit
-- der Bezeichnung je Sprache (1 en, 2 de, 3 fr, 4 it; tblTextDetail, jüngste Zeile wie
-- exports/items.tblItem.sql). Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-items; Ergebnis als
-- <Export-Ordner>/WMS_tblItemGroup.json. Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    G.intItemGrpID,
    G.intType,
    G.strNo,
    G.intText1_tx_key,
    (SELECT TOP 1 T.strText FROM dbo.tblTextDetail AS T WHERE G.intText1_tx_key > 0 AND T.intTxtID = G.intText1_tx_key AND T.intLanguageID = 2 ORDER BY T.intTxtDID DESC) AS strNameDe,
    (SELECT TOP 1 T.strText FROM dbo.tblTextDetail AS T WHERE G.intText1_tx_key > 0 AND T.intTxtID = G.intText1_tx_key AND T.intLanguageID = 3 ORDER BY T.intTxtDID DESC) AS strNameFr,
    (SELECT TOP 1 T.strText FROM dbo.tblTextDetail AS T WHERE G.intText1_tx_key > 0 AND T.intTxtID = G.intText1_tx_key AND T.intLanguageID = 4 ORDER BY T.intTxtDID DESC) AS strNameIt,
    (SELECT TOP 1 T.strText FROM dbo.tblTextDetail AS T WHERE G.intText1_tx_key > 0 AND T.intTxtID = G.intText1_tx_key AND T.intLanguageID = 1 ORDER BY T.intTxtDID DESC) AS strNameEn,
    G.IsOrderable,
    G.IsAccessories,
    G.IsWarehouseRent,
    G.intSort,
    G.intCompDepID,
    G.intCompanyID,
    G.dbStatus,
    G.dtmCreatedDate,
    CU.strUserName AS strCreatedByName,
    G.dtmUpdatedDate,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblItemGroup AS G
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = G.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = G.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY G.intItemGrpID;
