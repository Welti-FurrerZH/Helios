-- Export für «Helios.LegacyImport portal-accounts» (Entwurf «Kundenportal» 7.2, 7.3): die Konten des Portals
-- (AspNetUsers, 126 Zeilen) mit dem WMS-Benutzer (tblUser über strUserId) und seinen Zuordnungen zu Lagerkunden
-- (tblUserCompany); eine Zeile je Konto und Zuordnung. Ohne Zugangsdaten: kein Hash, kein Sicherheitsstempel, keine
-- Telefonnummer der Identität; die Konten werden ohne Anmeldedaten übernommen und nach dem Stichtag eingeladen (W-P2).
-- Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only portal-accounts; Ergebnis als
-- <Export-Ordner>/WMS_PortalAccounts.json. Der Bericht der Übernahme nennt nur Schlüssel, keine Namen und Adressen.
SELECT
    DB_NAME() AS strSourceDb,
    A.Id AS strIdentityId,
    A.UserName,
    A.Email,
    A.EmailConfirmed,
    A.LockoutEndDateUtc,
    A.AccessFailedCount,
    (SELECT TOP 1 IR.Name
        FROM dbo.AspNetUserRoles AS UR
        INNER JOIN dbo.AspNetRoles AS IR ON IR.Id = UR.RoleId
        WHERE UR.UserId = A.Id
        ORDER BY IR.Name) AS strIdentityRole,
    (SELECT COUNT(*) FROM dbo.AspNetUserRoles AS UR WHERE UR.UserId = A.Id) AS intIdentityRoleCount,
    U.intUserID,
    U.strUserName,
    U.strUserFirstName,
    U.strUserLastName,
    U.strAddress1,
    U.strZip,
    U.strCity,
    U.strState,
    U.strPhone,
    U.strFax,
    U.strEMail,
    U.intLanguageID,
    U.IsUserLocked,
    U.IsUserOnline,
    U.dbStatus AS strUserDbStatus,
    U.dtmCreatedDate,
    U.dtmUpdatedDate,
    UC.intUserCompanyID,
    UC.intCompDepID,
    UC.intRoleID,
    UC.dbStatus AS strUserCompanyDbStatus
FROM dbo.AspNetUsers AS A
LEFT OUTER JOIN dbo.tblUser AS U ON U.strUserId = A.Id
LEFT OUTER JOIN dbo.tblUserCompany AS UC ON UC.intUserID = U.intUserID
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY A.Id, U.intUserID, UC.intUserCompanyID;
