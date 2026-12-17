-- Export für «Helios.LegacyImport portal-addresses» (Entwurf «Kundenportal» 7.2, 3.2): das Adressbuch der
-- Lagerkunden (tblAddress der WMS-Datenbank mit intCompDepID > 0; 811 Zeilen insgesamt). Zeilen ohne Lagerkunde sind
-- Kopien aus dem ERP-Schema und bleiben draussen. Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only
-- portal-addresses; Ergebnis als <Export-Ordner>/WMS_PortalAddresses.json. Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    A.intAddrID,
    A.intAddrNo,
    A.intBuildingNo,
    A.strShortName,
    A.strName,
    A.strFirstName,
    A.strAddress1,
    A.strAddress2,
    A.strAddress3,
    A.strAddress4,
    A.intCountryID,
    A.strZip,
    A.strCity,
    A.strPhone1,
    A.strPhone2,
    A.strEMail,
    A.strWeb,
    A.IsActive,
    A.intCompDepID,
    A.dbStatus,
    A.dtmCreatedDate,
    A.dtmUpdatedDate
FROM dbo.tblAddress AS A
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
    AND ISNULL(A.intCompDepID, 0) > 0
ORDER BY A.intCompDepID, A.intAddrID;
