-- Export für die Datenübernahme «Auftrag» (Helios.LegacyImport order-task-requirements): Bedarf der
-- Etappen an Fähigkeiten und Bewilligungen aus tblOrderTaskFunctionLicense. Nur lesend. Ergebnis als
-- <Export-Ordner>/tblOrderTaskFunctionLicense.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Bedarf, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt die
-- Firma des Mandanten und übernimmt gelöschte Zeilen und Zeilen gelöschter Etappen oder Aufträge
-- nicht (IsTaskDeleted, IsOrderDeleted). Sortiert nach intOrderTaskFuncLicID.
--
-- intFunctionID verweist auf tblEmpVehFunction («resource-functions»), intLicenseType ist eine
-- Bewilligung (Typ 1047). Nicht exportiert: intStatus (Entwurf Auftrag W-06), intCompDepID,
-- intCompDepBraID (W-05).
SELECT
    F.intOrderTaskFuncLicID,
    F.intOrderID,
    F.intOrderTaskID,
    CASE WHEN O.dbStatus = 'D' THEN 1 ELSE 0 END AS IsOrderDeleted,
    CASE WHEN T.dbStatus = 'D' THEN 1 ELSE 0 END AS IsTaskDeleted,
    F.intReferenceOrderTaskFuncLicID,
    F.intFunctionID,
    F.intLicenseType,
    F.decQty,
    F.intCompanyID,
    F.dbStatus,
    F.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    F.dtmCreatedDate,
    F.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    F.dtmUpdatedDate
FROM dbo.tblOrderTaskFunctionLicense AS F
LEFT OUTER JOIN dbo.tblOrderTask AS T ON T.intOrderTaskID = F.intOrderTaskID
LEFT OUTER JOIN dbo.tblOrder AS O ON O.intOrderID = F.intOrderID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = F.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = F.intUpdatedBy
ORDER BY F.intOrderTaskFuncLicID;
