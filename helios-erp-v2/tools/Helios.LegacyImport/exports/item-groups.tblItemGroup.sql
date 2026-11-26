-- Export für «Helios.LegacyImport item-groups»: Artikelgruppen aus tblItemGroup.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblItemGroup.json speichern (Liste flacher Objekte).
--
-- intType ist die Nummer (tblTypeMaster.intValue) eines Werts des Typs 1078 «Artikelgruppentyp»;
-- sie wird unverändert übernommen. Die Werte selbst liefert der Befehl «types».
-- Die Beschreibung liegt im Altsystem als mehrsprachiger Text in tblTextDetail (intText1_tx_key).
-- Geliefert wird der Text je Sprache (1 = en-US, 2 = de-DE, 3 = fr-FR, 4 = it-IT) und der Text in
-- der Standardsprache der Firma; die Übernahme wählt daraus wie udf_SYST_GetOneText mit
-- Arbeitssprache Deutsch. Gibt es zu einer Sprache mehrere Zeilen, zählt die jüngste.
-- Gelöschte Gruppen (dbStatus = 'D') sind enthalten; sie werden als gelöscht übernommen.
SELECT
    g.intItemGrpID,
    g.intType,
    g.strNo,
    g.intText1_tx_key,
    textDe.strText AS strTextDe,
    textDefault.strText AS strTextDefault,
    textEn.strText AS strTextEn,
    textFr.strText AS strTextFr,
    textIt.strText AS strTextIt,
    g.IsOrderable,
    g.IsAccessories,
    g.IsWarehouseRent,
    g.intSort,
    g.intCompanyID,
    g.dbStatus,
    g.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    g.dtmCreatedDate,
    g.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    g.dtmUpdatedDate
FROM tblItemGroup AS g
LEFT JOIN tblCompany AS company ON company.intCompanyID = g.intCompanyID
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = g.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = g.intUpdatedBy
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE g.intText1_tx_key > 0 AND t.intTxtID = g.intText1_tx_key AND t.intLanguageID = 2
    ORDER BY t.intTxtDID DESC
) AS textDe
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE g.intText1_tx_key > 0 AND t.intTxtID = g.intText1_tx_key AND t.intLanguageID = company.intLanguageID
    ORDER BY t.intTxtDID DESC
) AS textDefault
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE g.intText1_tx_key > 0 AND t.intTxtID = g.intText1_tx_key AND t.intLanguageID = 1
    ORDER BY t.intTxtDID DESC
) AS textEn
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE g.intText1_tx_key > 0 AND t.intTxtID = g.intText1_tx_key AND t.intLanguageID = 3
    ORDER BY t.intTxtDID DESC
) AS textFr
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE g.intText1_tx_key > 0 AND t.intTxtID = g.intText1_tx_key AND t.intLanguageID = 4
    ORDER BY t.intTxtDID DESC
) AS textIt
ORDER BY g.intItemGrpID;
