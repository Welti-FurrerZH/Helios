-- Export für die Datenübernahme «Lager» (Helios.LegacyImport warehouse-locations; Entwurf Lager 7):
-- Container und Liftvans aus tblContainerLiftvan (intType 1 = Container, 2 = Liftvan; Arten 5 und 6),
-- alle Firmen und auch gelöschte (46). Nur lesend.
-- Ergebnis als <Export-Ordner>/tblContainerLiftvan.json speichern (Liste flacher Objekte).
--
-- IsCraneTransfer und intCompDepID zählt die Übernahme nur (Werte ungleich 0 im Bericht); nicht
-- exportiert: dtmCraneTransfer.
SELECT
    C.intContainerID,
    C.intType,
    C.strNumber,
    C.strText,
    C.decLength,
    C.decBreadth,
    C.decHeight,
    C.decVolume,
    C.IsRented,
    C.IsCraneTransfer,
    C.intCompDepID,
    C.intCompanyID,
    C.dbStatus,
    C.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    C.dtmCreatedDate,
    C.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    C.dtmUpdatedDate
FROM dbo.tblContainerLiftvan AS C
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = C.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = C.intUpdatedBy
ORDER BY C.intContainerID;
