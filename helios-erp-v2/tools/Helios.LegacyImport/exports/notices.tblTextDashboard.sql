SELECT
    TDA.intTextDashboardID,
    TDA.dtmIssueDate,
    TDA.intSort,
    TDA.IsActive,
    TDA.intCompDepID,
    TDA.intCompanyID,
    TDA.dbStatus,
    TDA.intCreatedBy,
    TDA.dtmCreatedDate,
    TDA.intUpdatedBy,
    TDA.dtmUpdatedDate,
    U1.strUserName AS strCreatedByName,
    U2.strUserName AS strUpdatedByName,
    TD_1.intLanguageID,
    TD_1.strText AS strTitle,
    TD_1.dbStatus AS strTitleStatus,
    TD_2.strText AS strText,
    TD_2.dbStatus AS strTextStatus
FROM tblTextDashboard TDA
LEFT OUTER JOIN tblUser U1 ON U1.intUserID = TDA.intCreatedBy
LEFT OUTER JOIN tblUser U2 ON U2.intUserID = TDA.intUpdatedBy
LEFT OUTER JOIN tblTextDetail TD_1 ON TD_1.intTxtID = TDA.intText1_tx_key AND TDA.intText1_tx_key > 0
LEFT OUTER JOIN tblTextDetail TD_2 ON TD_2.intTxtID = TDA.intText2_tx_key AND TDA.intText2_tx_key > 0 AND TD_2.intLanguageID = TD_1.intLanguageID
ORDER BY TDA.intTextDashboardID, TD_1.intLanguageID
