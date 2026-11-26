SELECT
    t.intTypeID,
    t.intParentID,
    t.intText1_tx_key,
    t.intValue,
    t.strAbbr,
    t.intCompanyID,
    t.dbStatus,
    t.intCreatedBy,
    t.dtmCreatedDate,
    t.intUpdatedBy,
    t.dtmUpdatedDate,
    cu.strUserName AS strCreatedByName,
    uu.strUserName AS strUpdatedByName
FROM tblTypeMaster AS t
LEFT JOIN tblUser AS cu ON cu.intUserID = t.intCreatedBy
LEFT JOIN tblUser AS uu ON uu.intUserID = t.intUpdatedBy
ORDER BY t.intTypeID
