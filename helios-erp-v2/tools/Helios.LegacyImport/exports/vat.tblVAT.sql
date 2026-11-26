-- Export für den Befehl «vat» der Datenübernahme (Helios.LegacyImport).
-- Quelle: XS_ERP_V250_Welti, Tabelle tblVAT (MwSt.-Codes und ihre Sätze), nur lesend.
-- Ergebnis speichern als <Export-Ordner>/tblVAT.json (Liste flacher Objekte).
-- Gelöschte Zeilen (dbStatus = 'D') gehören dazu: sie werden als Historie übernommen.
-- Die Benutzernamen dienen nur den Audit-Angaben (erstellt von / geändert von).
SELECT
    V.intVATID,
    V.intParentID,
    V.strText,
    V.decTax,
    V.strVATKey,
    V.dtmDateFrom,
    V.dtmDateTo,
    V.intCompanyID,
    V.dbStatus,
    V.intCreatedBy,
    V.dtmCreatedDate,
    V.intUpdatedBy,
    V.dtmUpdatedDate,
    CU.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM tblVAT AS V
LEFT OUTER JOIN tblUser AS CU ON CU.intUserID = V.intCreatedBy
LEFT OUTER JOIN tblUser AS UU ON UU.intUserID = V.intUpdatedBy
ORDER BY V.intVATID;
