-- Export für die Datenübernahme «Auftrag» (Helios.LegacyImport order-positions): Positionen aus
-- tblOrderDetail. Nur lesend. Ergebnis als <Export-Ordner>/tblOrderDetail.json speichern (Liste
-- flacher Objekte). Dieselbe Datei liest der Befehl «order-links» nochmals (intInvoiceID).
--
-- Eine Zeile je Position (rund 1.39 Mio.), auch gelöschte (dbStatus = 'D') und aller Firmen; die
-- Übernahme wählt die Firma des Mandanten und übernimmt gelöschte Positionen und Positionen
-- gelöschter Etappen oder Aufträge nicht (IsTaskDeleted, IsOrderDeleted); solche mit Rechnung
-- nennt sie im Bericht. Sortiert nach intOrderID, intOrderTaskID und intOrderDID: Die Übernahme
-- verarbeitet die Positionen eines Auftrags zusammen (Summen, Vergleich der Neuberechnung).
--
-- Die Beträge (decNetAmount, decDiscAmount bis decDiscAmount4, decGrossAmount und die FC-Spalten)
-- werden unverändert übernommen. Bezeichnung, Art und Kennzeichen des Artikels nimmt die Übernahme
-- aus dem heutigen Artikelstamm (intItemID). Nicht exportiert (Entwurf Auftrag W-05):
-- intCompDepID, intCompDepBraID.
SELECT
    D.intOrderDID,
    D.intOrderID,
    D.intOrderTaskID,
    CASE WHEN O.dbStatus = 'D' THEN 1 ELSE 0 END AS IsOrderDeleted,
    CASE WHEN T.dbStatus = 'D' THEN 1 ELSE 0 END AS IsTaskDeleted,
    D.intReferenceOrderDID,
    D.intItemID,
    D.decGrossHRPeriod,
    D.decHRPeriod,
    D.decQty,
    D.decQtyDelivered,
    D.decPrice,
    D.decPriceFC,
    D.decDiscount,
    D.decNetAmount,
    D.decDiscAmount,
    D.decDiscAmount2,
    D.decDiscAmount3,
    D.decDiscAmount4,
    D.decGrossAmount,
    D.decNetAmountFC,
    D.decDiscAmountFC,
    D.decDiscAmountFC2,
    D.decDiscAmountFC3,
    D.decDiscAmountFC4,
    D.decGrossAmountFC,
    D.intStatus,
    D.intInvoiceID,
    D.intOrderTyp,
    D.strRoom,
    D.intCompanyID,
    D.dbStatus,
    D.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    D.dtmCreatedDate,
    D.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    D.dtmUpdatedDate
FROM dbo.tblOrderDetail AS D
LEFT OUTER JOIN dbo.tblOrderTask AS T ON T.intOrderTaskID = D.intOrderTaskID
LEFT OUTER JOIN dbo.tblOrder AS O ON O.intOrderID = D.intOrderID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = D.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = D.intUpdatedBy
ORDER BY D.intOrderID, D.intOrderTaskID, D.intOrderDID;
