-- Export für die Datenübernahme «Auftrag» (Helios.LegacyImport order-task-addresses): Lade- und
-- Abladeadressen der Etappen aus tblOrderAddress. Nur lesend. Ergebnis als
-- <Export-Ordner>/tblOrderAddress.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Adresse, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt die
-- Firma des Mandanten und übernimmt gelöschte Adressen und Adressen gelöschter Etappen oder Aufträge
-- nicht (IsTaskDeleted, IsOrderDeleted). Sortiert nach intOrderAddressID.
--
-- Die Adresse ist eine Abschrift ohne Verweis auf den Adressstamm; intType ist die Art (Typ 1106:
-- 1 Ladeadresse, 2 Abladeadresse), intCountryID verweist auf tblCountry («countries»). strRemarks
-- wird reiner Text.
SELECT
    A.intOrderAddressID,
    A.intOrderID,
    A.intOrderTaskID,
    CASE WHEN O.dbStatus = 'D' THEN 1 ELSE 0 END AS IsOrderDeleted,
    CASE WHEN T.dbStatus = 'D' THEN 1 ELSE 0 END AS IsTaskDeleted,
    A.intReferenceOrderAddressID,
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
    A.IsOnDeliveryNote,
    A.intCompanyID,
    A.dbStatus,
    A.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    A.dtmCreatedDate,
    A.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    A.dtmUpdatedDate
FROM dbo.tblOrderAddress AS A
LEFT OUTER JOIN dbo.tblOrderTask AS T ON T.intOrderTaskID = A.intOrderTaskID
LEFT OUTER JOIN dbo.tblOrder AS O ON O.intOrderID = A.intOrderID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = A.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = A.intUpdatedBy
ORDER BY A.intOrderAddressID;
