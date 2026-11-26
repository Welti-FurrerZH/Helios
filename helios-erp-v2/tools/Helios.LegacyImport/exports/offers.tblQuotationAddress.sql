-- Export für die Datenübernahme «Offerte» (Helios.LegacyImport offers): Lade- und Abladeadressen der Etappen aus tblQuotationAddress.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblQuotationAddress.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Etappenadresse, auch gelöschte (dbStatus = 'D'); sortiert nach intQuotationID,
-- dann Etappe, Sortierung und Schlüssel. Die Adresse ist eine Abschrift, kein Verweis; intType ist
-- der Adresstyp (Typgruppe 1106: 1 Ladeadresse, 2 Abladeadresse), intCountryID verweist auf
-- tblCountry (vorher «countries» ausführen). strRemarks kann RTF sein; die Übernahme macht daraus
-- reinen Text.
SELECT
    A.intQuotAddressID,
    A.intQuotationID,
    A.intQuotationTaskID,
    A.intType,
    A.intSort,
    A.strCompanyName,
    A.strName,
    A.strFirstName,
    A.strAddress1,
    A.strAddress2,
    A.strZip,
    A.strCity,
    A.intCountryID,
    A.strPhone1,
    A.strPhone2,
    A.strMobile,
    A.strFloor,
    A.strDistance,
    A.strElevator,
    A.strRemarks,
    A.intCompanyID,
    A.dbStatus,
    A.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    A.dtmCreatedDate,
    A.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    A.dtmUpdatedDate
FROM tblQuotationAddress AS A
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = A.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = A.intUpdatedBy
ORDER BY A.intQuotationID, A.intQuotationTaskID, A.intSort, A.intQuotAddressID;
