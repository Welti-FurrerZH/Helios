-- Export für «Helios.LegacyImport wms-clients» (Entwurf WMS-Kern 3.9, 7.1): Positionsarten der Lageraufträge,
-- Liste 1087 aus tblTypeMaster der WMS-Datenbank (die Werte können von der ERP-Liste abweichen). Die Bezeichnung
-- je Sprache (1 en, 2 de, 3 fr, 4 it) aus tblTypeMasterTextDetail, jüngste Zeile. Nur lesend. Aufruf nur mit
-- --db XS_WMS_DATA_Welti --only wms-clients; Ergebnis als <Export-Ordner>/WMS_tblTypeMaster.json.
SELECT
    DB_NAME() AS strSourceDb,
    T.intTypeID,
    T.intParentID,
    T.intValue,
    T.strAbbr,
    T.intText1_tx_key,
    (SELECT TOP 1 X.strText FROM dbo.tblTypeMasterTextDetail AS X WHERE T.intText1_tx_key > 0 AND X.intTxtID = T.intText1_tx_key AND X.intLanguageID = 2 ORDER BY X.intTxtDID DESC) AS strNameDe,
    (SELECT TOP 1 X.strText FROM dbo.tblTypeMasterTextDetail AS X WHERE T.intText1_tx_key > 0 AND X.intTxtID = T.intText1_tx_key AND X.intLanguageID = 3 ORDER BY X.intTxtDID DESC) AS strNameFr,
    (SELECT TOP 1 X.strText FROM dbo.tblTypeMasterTextDetail AS X WHERE T.intText1_tx_key > 0 AND X.intTxtID = T.intText1_tx_key AND X.intLanguageID = 4 ORDER BY X.intTxtDID DESC) AS strNameIt,
    (SELECT TOP 1 X.strText FROM dbo.tblTypeMasterTextDetail AS X WHERE T.intText1_tx_key > 0 AND X.intTxtID = T.intText1_tx_key AND X.intLanguageID = 1 ORDER BY X.intTxtDID DESC) AS strNameEn,
    T.intCompanyID,
    T.dbStatus,
    T.dtmCreatedDate,
    T.dtmUpdatedDate
FROM dbo.tblTypeMaster AS T
WHERE DB_NAME() = N'XS_WMS_DATA_Welti' AND T.intParentID = 1087
ORDER BY T.intTypeID;
