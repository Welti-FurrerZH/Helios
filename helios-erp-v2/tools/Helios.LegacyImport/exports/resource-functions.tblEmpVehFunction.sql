-- Export für «Helios.LegacyImport resource-functions»: Funktionen der Ressourcen aus tblEmpVehFunction.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblEmpVehFunction.json speichern (Liste flacher Objekte).
--
-- Der Name liegt im Altsystem als mehrsprachiger Text in tblTextDetail (intText1_tx_key).
-- Geliefert wird der Text je Sprache (1 = en-US, 2 = de-DE, 3 = fr-FR, 4 = it-IT) und der Text in
-- der Standardsprache der Firma. Die Übernahme nimmt den deutschen Text, sonst den der
-- Standardsprache, sonst strGradeDescription (wie usp_EMPL_GetEmpVehFunction). Gibt es zu einer
-- Sprache mehrere Zeilen, zählt die jüngste.
-- Gelöschte Funktionen (dbStatus = 'D') und die aller Firmen sind enthalten; gelöschte werden als
-- gelöscht übernommen, die Firma wählt die Übernahme.
-- Die Tabelle tblEmpVehFunction_save ist eine liegengebliebene Kopie ohne Leser und wird nicht exportiert.
SELECT
    f.intFunctionID,
    f.intAltFunctionID,
    f.intText1_tx_key,
    textDe.strText AS strTextDe,
    textDefault.strText AS strTextDefault,
    textEn.strText AS strTextEn,
    textFr.strText AS strTextFr,
    textIt.strText AS strTextIt,
    f.strGradeDescription,
    f.intType,
    f.intSpecification,
    f.intSort,
    f.IsActive,
    f.intCompanyID,
    f.dbStatus,
    f.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    f.dtmCreatedDate,
    f.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    f.dtmUpdatedDate
FROM tblEmpVehFunction AS f
LEFT JOIN tblCompany AS company ON company.intCompanyID = f.intCompanyID
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = f.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = f.intUpdatedBy
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE f.intText1_tx_key > 0 AND t.intTxtID = f.intText1_tx_key AND t.intLanguageID = 2
    ORDER BY t.intTxtDID DESC
) AS textDe
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE f.intText1_tx_key > 0 AND t.intTxtID = f.intText1_tx_key AND t.intLanguageID = company.intLanguageID
    ORDER BY t.intTxtDID DESC
) AS textDefault
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE f.intText1_tx_key > 0 AND t.intTxtID = f.intText1_tx_key AND t.intLanguageID = 1
    ORDER BY t.intTxtDID DESC
) AS textEn
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE f.intText1_tx_key > 0 AND t.intTxtID = f.intText1_tx_key AND t.intLanguageID = 3
    ORDER BY t.intTxtDID DESC
) AS textFr
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE f.intText1_tx_key > 0 AND t.intTxtID = f.intText1_tx_key AND t.intLanguageID = 4
    ORDER BY t.intTxtDID DESC
) AS textIt
ORDER BY f.intFunctionID;
