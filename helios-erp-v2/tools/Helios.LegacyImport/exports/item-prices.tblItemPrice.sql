-- Export für «Helios.LegacyImport item-prices»: Preislisten und ihre Gültigkeitsperioden aus tblItemPrice.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblItemPrice.json speichern (Liste flacher Objekte).
--
-- Zeilen mit intParentID = -1 (auch 0 oder leer) sind Preislisten, Zeilen mit intParentID = Preisliste
-- sind deren Gültigkeitsperioden (dtmDateFrom bis dtmDateTo); an den Perioden hängen die Preise
-- (tblItemPriceDetail.intPriceID).
-- Die Bezeichnung liegt im Altsystem als mehrsprachiger Text in tblTextDetail (intText1_tx_key).
-- Geliefert wird der Text je Sprache (1 = en-US, 2 = de-DE, 3 = fr-FR, 4 = it-IT) und der Text in
-- der Standardsprache der Firma; die Übernahme wählt daraus wie udf_SYST_GetOneText mit
-- Arbeitssprache Deutsch. Gibt es zu einer Sprache mehrere Zeilen, zählt die jüngste.
-- Der Bereich (intCompDepID) wird als Schlüssel des Altsystems geliefert; die Übernahme löst ihn
-- über die bereits übernommenen Bereiche auf.
-- Gelöschte Zeilen (dbStatus = 'D') sind enthalten; sie werden als gelöscht übernommen.
SELECT
    p.intPriceID,
    p.intParentID,
    p.intText1_tx_key,
    textDe.strText AS strTextDe,
    textDefault.strText AS strTextDefault,
    textEn.strText AS strTextEn,
    textFr.strText AS strTextFr,
    textIt.strText AS strTextIt,
    p.dtmDateFrom,
    p.dtmDateTo,
    p.intCompDepID,
    p.intCompanyID,
    p.dbStatus,
    p.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    p.dtmCreatedDate,
    p.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    p.dtmUpdatedDate
FROM tblItemPrice AS p
LEFT JOIN tblCompany AS company ON company.intCompanyID = p.intCompanyID
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = p.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = p.intUpdatedBy
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE p.intText1_tx_key > 0 AND t.intTxtID = p.intText1_tx_key AND t.intLanguageID = 2
    ORDER BY t.intTxtDID DESC
) AS textDe
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE p.intText1_tx_key > 0 AND t.intTxtID = p.intText1_tx_key AND t.intLanguageID = company.intLanguageID
    ORDER BY t.intTxtDID DESC
) AS textDefault
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE p.intText1_tx_key > 0 AND t.intTxtID = p.intText1_tx_key AND t.intLanguageID = 1
    ORDER BY t.intTxtDID DESC
) AS textEn
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE p.intText1_tx_key > 0 AND t.intTxtID = p.intText1_tx_key AND t.intLanguageID = 3
    ORDER BY t.intTxtDID DESC
) AS textFr
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE p.intText1_tx_key > 0 AND t.intTxtID = p.intText1_tx_key AND t.intLanguageID = 4
    ORDER BY t.intTxtDID DESC
) AS textIt
ORDER BY p.intPriceID;
