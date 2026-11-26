-- Export für die Datenübernahme «Rückmeldung» (Helios.LegacyImport order-position-reports):
-- Amortisationszeilen («Menge Amort.», interner Preis) aus tblPostOrderDetail. Nur lesend. Ergebnis
-- als <Export-Ordner>/tblPostOrderDetail.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Amortisationszeile (rund 124'000), auch gelöschte (dbStatus = 'D') und aller
-- Firmen; die Übernahme wählt die Firma des Mandanten und übernimmt gelöschte Zeilen und Zeilen
-- gelöschter Etappen oder Aufträge nicht (IsTaskDeleted, IsOrderDeleted). Trägt eine Position
-- mehrere Zeilen, gilt die mit dem höchsten Schlüssel. Sortiert nach intPostOrderDID.
--
-- Massgebend ist die Etappe der Zeile (intOrderTaskID) und deren Auftrag, wie im Druck
-- «Amortisation Packmaterial» des Originals. intOrderDID = 0 ist eine Zusatzposition ohne
-- Position des Auftrags. Nummer, Bezeichnung und Art des Artikels nimmt die Übernahme aus dem
-- heutigen Artikelstamm (intItemID); den Betrag rechnet sie neu (Menge mal Preis) und zählt, wie
-- oft decGrossAmount davon abweicht. Nicht exportiert (Entwurf Rückmeldung 3.5): decQty,
-- decQtyDelivered, decHRPeriod, decPriceFC, decGrossAmountFC, intStatus, intCompDepID,
-- intCompDepBraID.
SELECT
    D.intPostOrderDID,
    D.intOrderDID,
    D.intOrderID,
    D.intOrderTaskID,
    CASE WHEN O.dbStatus = 'D' THEN 1 ELSE 0 END AS IsOrderDeleted,
    CASE WHEN T.dbStatus = 'D' THEN 1 ELSE 0 END AS IsTaskDeleted,
    CASE WHEN OD.dbStatus = 'D' THEN 1 ELSE 0 END AS IsPositionDeleted,
    D.intItemID,
    D.decQtyPost,
    D.decPrice,
    D.decGrossAmount,
    D.intCompanyID,
    D.dbStatus,
    D.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    D.dtmCreatedDate,
    D.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    D.dtmUpdatedDate
FROM dbo.tblPostOrderDetail AS D
LEFT OUTER JOIN dbo.tblOrderTask AS T ON T.intOrderTaskID = D.intOrderTaskID
LEFT OUTER JOIN dbo.tblOrder AS O ON O.intOrderID = T.intOrderID
LEFT OUTER JOIN dbo.tblOrderDetail AS OD ON OD.intOrderDID = D.intOrderDID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = D.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = D.intUpdatedBy
ORDER BY D.intPostOrderDID;
