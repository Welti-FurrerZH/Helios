SELECT
    d.intTxtDID,
    d.intTxtID,
    d.intLanguageID,
    l.strLangCode,
    d.strText,
    d.intCompanyID,
    d.dbStatus,
    CASE WHEN d.intLanguageID = c.intLanguageID THEN 1 ELSE 0 END AS IsCompanyLanguage
FROM tblTypeMasterTextDetail AS d
LEFT JOIN xst_Language AS l ON l.intLanguageID = d.intLanguageID
LEFT JOIN tblCompany AS c ON c.intCompanyID = d.intCompanyID
ORDER BY d.intTxtDID
