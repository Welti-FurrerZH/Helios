-- Export für die Datenübernahme «Auftrag» (Helios.LegacyImport order-claims): Schadenfälle aus
-- tblOrderClaim. Nur lesend. Ergebnis als <Export-Ordner>/tblOrderClaim.json speichern (Liste
-- flacher Objekte).
--
-- Eine Zeile je Schadenfall, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt
-- die Firma des Mandanten und übernimmt gelöschte Zeilen und Zeilen gelöschter Aufträge nicht
-- (IsOrderDeleted). Sortiert nach intOrderClaimID.
--
-- intClaimType (Typ 1335), intClaimOriginator (1338), intInsuranceType (1428), intFranchiseType
-- (1431), intCoverageType (1435) und intStatus (1342) sind Nummern aus tblTypeMaster. strClaimDescr
-- wird reiner Text. Nicht exportiert (W-05): intCompDepID, intCompDepBraID.
SELECT
    C.intOrderClaimID,
    C.intOrderID,
    CASE WHEN O.dbStatus = 'D' THEN 1 ELSE 0 END AS IsOrderDeleted,
    C.decInsuranceSum,
    C.intClaimType,
    C.intInsuranceType,
    C.intClaimOriginator,
    C.decClaimAmount,
    C.dtmPaymentDate,
    C.decClaimPayment,
    C.dtmClaimDate,
    C.dtmStatusDate,
    C.intStatus,
    C.strClaimDescr,
    C.intFranchiseType,
    C.intCoverageType,
    C.decCompensation,
    C.strInsuranceReferenceNo,
    C.intCompanyID,
    C.dbStatus,
    C.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    C.dtmCreatedDate,
    C.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    C.dtmUpdatedDate
FROM dbo.tblOrderClaim AS C
LEFT OUTER JOIN dbo.tblOrder AS O ON O.intOrderID = C.intOrderID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = C.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = C.intUpdatedBy
ORDER BY C.intOrderClaimID;
