-- Export für die Datenübernahme «Mietkonto» (Helios.LegacyImport rent-accounts; Entwurf Mietkonto 7.3):
-- Konten aus tblCustRentAccount, alle Firmen, Arten und auch gelöschte (rund 16'000). Nur lesend.
-- Ergebnis als <Export-Ordner>/tblCustRentAccount.json speichern (Liste flacher Objekte).
--
-- Nicht exportiert (Entwurf Mietkonto W-Mk-03): decInsurance, decComission, decPercentageRate,
-- strResponsiblePerson. Die Übernahme nimmt nur die Firma des Mandanten und die Arten 1 und 2; ein
-- zweites Konto desselben Kunden und derselben Art wird mit dem Konto mit dem kleinsten Schlüssel
-- zusammengelegt (Entwurf 7.4).
SELECT
    A.intRentAccountID,
    A.intCustomerID,
    A.intType,
    A.intCompDepID,
    A.intCompanyID,
    A.dbStatus,
    A.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    A.dtmCreatedDate,
    A.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    A.dtmUpdatedDate
FROM dbo.tblCustRentAccount AS A
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = A.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = A.intUpdatedBy
ORDER BY A.intRentAccountID;
