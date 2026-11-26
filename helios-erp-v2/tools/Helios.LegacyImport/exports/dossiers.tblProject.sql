-- Export für die Datenübernahme «Dossier» (Helios.LegacyImport dossiers): Köpfe der Dossiers aus
-- tblProject. Nur lesend. Ergebnis als <Export-Ordner>/tblProject.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Dossier, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt die
-- Firma des Mandanten und übernimmt gelöschte Dossiers nicht (Bericht). Sortiert nach intProjectID.
--
-- Verweise als Schlüssel des Altsystems: intCustomerID (tblCustomer), intCompDepID und
-- intCompDepBraID (Bereich, Sparte), intChecklistID (tblProjectChecklist), intQuotationID
-- (tblQuotation). Die drei Zuständigen intProjectUserID (Sachbearbeiter), intExternalUserID
-- (Berater/Vermittler) und intAccountManagerUserID (Verkäufer) kommen als alte Benutzernummer, nicht
-- als Name (Entwurf Dossier 8.4). intrProjectNo ist bigint (zehnstellig, 2JJMMSSLLL).
--
-- dtmDateFrom = Erstellungsdatum, dtmDateTo = Bestelldatum, dtmFirstWorkingDate = Abschlussdatum
-- (01.01.1900 = leer). intOrderStatus und intClosingType werden nicht übernommen (D-Dos-01, D-Dos-02);
-- die Übernahme zählt sie nur für den Bericht. Für die Prüfangaben werden die Benutzernamen gelesen.
SELECT
    P.intProjectID,
    P.intrProjectNo,
    P.intQuotationID,
    P.intChecklistID,
    P.intCustomerID,
    P.strProjectName,
    P.strProjectName2,
    P.strProjectName3,
    P.dtmDateFrom,
    P.dtmDateTo,
    P.dtmFirstWorkingDate,
    P.intProjectUserID,
    P.intExternalUserID,
    P.intAccountManagerUserID,
    P.intOrderStatus,
    P.IsActive,
    P.IsTransfered,
    P.intClosingType,
    P.IsWMS,
    P.intCompDepID,
    P.intCompDepBraID,
    P.intCompanyID,
    P.dbStatus,
    P.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    P.dtmCreatedDate,
    P.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    P.dtmUpdatedDate
FROM dbo.tblProject AS P
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = P.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = P.intUpdatedBy
ORDER BY P.intProjectID;
