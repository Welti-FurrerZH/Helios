-- Export für die Datenübernahme «Adresse» (Helios.LegacyImport addresses): Kontaktpersonen aus
-- tblAddressContact. Nur lesend. Ergebnis als <Export-Ordner>/tblAddressContact.json speichern
-- (Liste flacher Objekte).
--
-- Eine Zeile je Kontaktperson, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme
-- wählt die Firma des Mandanten. Gelöschte Kontaktpersonen gehören dazu, weil Offerten und
-- Rechnungen weiterhin auf sie verweisen.
--
-- strInitials trägt die Ids der Filterbegriffe der Gruppe «Kategorie» in der Form ;12;34;
-- (die Maske bindet das Feld «Kategorie» der Kontaktperson an diese Spalte).
-- strRemarks beschriftet die Maske mit «Funktion», strPhone2 mit «Mobil».
-- intCompDepID der Kontaktperson wird nicht exportiert: Die Maske hat dafür kein Feld, und der
-- Bereich steht an der Adresse.
SELECT
    C.intAddrDID,
    C.intAddrID,
    C.intContactNo,
    C.intSalutationID,
    C.strName,
    C.strFirstName,
    C.strTitle,
    C.strPhone1,
    C.strPhone2,
    C.strFax,
    C.strEMail,
    C.strDepartment,
    C.strInitials,
    C.strRemarks,
    C.IsActive,
    C.IsMainContactPerson,
    C.intCompanyID,
    C.dbStatus,
    C.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    C.dtmCreatedDate,
    C.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    C.dtmUpdatedDate
FROM dbo.tblAddressContact AS C
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = C.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = C.intUpdatedBy
ORDER BY C.intAddrDID;
