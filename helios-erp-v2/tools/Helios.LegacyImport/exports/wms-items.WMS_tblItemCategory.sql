-- Export für «Helios.LegacyImport wms-items» (Entwurf WMS-Kern 3.4, 7.2): Artikelkategorien der WMS-Datenbank
-- mit der Bezeichnung je Sprache (1 en, 2 de, 3 fr, 4 it; tblTextDetail, jüngste Zeile). Nur lesend. Aufruf nur
-- mit --db XS_WMS_DATA_Welti --only wms-items; Ergebnis als <Export-Ordner>/WMS_tblItemCategory.json. Gelöschte
-- Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    C.intItemCatID,
    C.strNo,
    C.intText1_tx_key,
    (SELECT TOP 1 T.strText FROM dbo.tblTextDetail AS T WHERE C.intText1_tx_key > 0 AND T.intTxtID = C.intText1_tx_key AND T.intLanguageID = 2 ORDER BY T.intTxtDID DESC) AS strNameDe,
    (SELECT TOP 1 T.strText FROM dbo.tblTextDetail AS T WHERE C.intText1_tx_key > 0 AND T.intTxtID = C.intText1_tx_key AND T.intLanguageID = 3 ORDER BY T.intTxtDID DESC) AS strNameFr,
    (SELECT TOP 1 T.strText FROM dbo.tblTextDetail AS T WHERE C.intText1_tx_key > 0 AND T.intTxtID = C.intText1_tx_key AND T.intLanguageID = 4 ORDER BY T.intTxtDID DESC) AS strNameIt,
    (SELECT TOP 1 T.strText FROM dbo.tblTextDetail AS T WHERE C.intText1_tx_key > 0 AND T.intTxtID = C.intText1_tx_key AND T.intLanguageID = 1 ORDER BY T.intTxtDID DESC) AS strNameEn,
    C.intCompDepID,
    C.intCompanyID,
    C.dbStatus,
    C.dtmCreatedDate,
    CU.strUserName AS strCreatedByName,
    C.dtmUpdatedDate,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblItemCategory AS C
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = C.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = C.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY C.intItemCatID;
