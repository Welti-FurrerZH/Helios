SELECT
    CD.intCompanyDID,
    CD.intCompanyID,
    CD.intType,
    CD.strAddress1,
    CD.strAddress2,
    CD.strCity,
    CD.strState,
    CD.strZip,
    CD.intCountryID,
    CD.strPhone1,
    CD.strPhone2,
    CD.strFax,
    CD.strEmail,
    CD.strURL,
    CD.strContactPerson,
    CD.strMobile,
    CD.dbStatus,
    CD.intCreatedBy,
    CD.dtmCreatedDate,
    CD.intUpdatedBy,
    CD.dtmUpdatedDate
FROM dbo.tblCompanyDetail AS CD
ORDER BY CD.intCompanyID, CD.intCompanyDID
