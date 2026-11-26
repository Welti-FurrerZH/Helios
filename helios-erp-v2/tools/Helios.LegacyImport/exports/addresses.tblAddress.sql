-- Export für die Datenübernahme «Adresse» (Helios.LegacyImport addresses): Adressen aus tblAddress.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblAddress.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Adresse, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt
-- die Firma des Mandanten. Gelöschte Adressen gehören dazu, weil Kunden und Dokumente weiterhin
-- auf sie verweisen.
--
-- strLangCode ist der Sprachcode aus xst_Language (de-DE, fr-FR, it-IT, en-US); die Übernahme
-- bestimmt die Sprache über den Code, nicht über eine feste Id.
-- strCategory und strLineOfBusiness tragen die Ids der Filterbegriffe (tblTextFilter) in der Form
-- ;12;34; – die Begriffe selbst liefert der Befehl «filter-terms».
-- strAddress2 ist die frühere, zusammengeschriebene Strasse; massgebend sind strStreet und
-- strHouseNumber (usp_COMM_GetAddressFormated). Beide werden übernommen.
-- intSalutationID, intCountryID, intCompDepID und intUser werden über die Schlüssel des
-- Altsystems zugeordnet (vorher «salutations», «countries», «departments», «identity» ausführen).
SELECT
    A.intAddrID,
    A.intAddrNo,
    A.intSalutationID,
    A.intLanguageID,
    L.strLangCode,
    A.strShortName,
    A.strName,
    A.strFirstName,
    A.strTitle,
    A.strAddress1,
    A.strAddress2,
    A.strAddress3,
    A.strAddress4,
    A.strAddress5,
    A.strStreet,
    A.strHouseNumber,
    A.intCountryID,
    A.strZip,
    A.strCity,
    A.strPhone1,
    A.strPhone2,
    A.strFax,
    A.strTelex,
    A.strEMail,
    A.strWeb,
    A.strRemarks,
    A.IsTransfer,
    A.IsAgent,
    A.IsCleaning,
    A.IsShipper,
    A.IsAirline,
    A.IsActive,
    A.IsBusiness,
    A.IsCreditor,
    A.IsAddressCorrected,
    A.strCategory,
    A.strLineOfBusiness,
    A.intUser,
    A.intCompDepID,
    A.intCompanyID,
    A.dbStatus,
    A.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    A.dtmCreatedDate,
    A.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    A.dtmUpdatedDate
FROM dbo.tblAddress AS A
LEFT OUTER JOIN dbo.xst_Language AS L ON L.intLanguageID = A.intLanguageID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = A.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = A.intUpdatedBy
ORDER BY A.intAddrID;
