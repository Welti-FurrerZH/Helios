-- Export für «Helios.LegacyImport item-categories»: Artikelkategorien aus tblItemCategory.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblItemCategory.json speichern (Liste flacher Objekte).
--
-- Die Bezeichnung liegt im Altsystem als mehrsprachiger Text in tblTextDetail (intText1_tx_key).
-- Geliefert wird der Text je Sprache (1 = en-US, 2 = de-DE, 3 = fr-FR, 4 = it-IT) und der Text in
-- der Standardsprache der Firma; die Übernahme wählt daraus wie udf_SYST_GetOneText mit
-- Arbeitssprache Deutsch. Gibt es zu einer Sprache mehrere Zeilen, zählt die jüngste.
-- Gelöschte Kategorien (dbStatus = 'D') sind enthalten; sie werden als gelöscht übernommen.
SELECT
    c.intItemCatID,
    c.strNo,
    c.intText1_tx_key,
    textDe.strText AS strTextDe,
    textDefault.strText AS strTextDefault,
    textEn.strText AS strTextEn,
    textFr.strText AS strTextFr,
    textIt.strText AS strTextIt,
    c.intCompanyID,
    c.dbStatus,
    c.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    c.dtmCreatedDate,
    c.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    c.dtmUpdatedDate
FROM tblItemCategory AS c
LEFT JOIN tblCompany AS company ON company.intCompanyID = c.intCompanyID
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = c.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = c.intUpdatedBy
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE c.intText1_tx_key > 0 AND t.intTxtID = c.intText1_tx_key AND t.intLanguageID = 2
    ORDER BY t.intTxtDID DESC
) AS textDe
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE c.intText1_tx_key > 0 AND t.intTxtID = c.intText1_tx_key AND t.intLanguageID = company.intLanguageID
    ORDER BY t.intTxtDID DESC
) AS textDefault
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE c.intText1_tx_key > 0 AND t.intTxtID = c.intText1_tx_key AND t.intLanguageID = 1
    ORDER BY t.intTxtDID DESC
) AS textEn
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE c.intText1_tx_key > 0 AND t.intTxtID = c.intText1_tx_key AND t.intLanguageID = 3
    ORDER BY t.intTxtDID DESC
) AS textFr
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE c.intText1_tx_key > 0 AND t.intTxtID = c.intText1_tx_key AND t.intLanguageID = 4
    ORDER BY t.intTxtDID DESC
) AS textIt
ORDER BY c.intItemCatID;
