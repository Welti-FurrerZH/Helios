-- Export für die Datenübernahme «Rechnung» (Helios.LegacyImport invoices): Positionen der
-- Rechnungen aus tblInvoiceDetail. Nur lesend. Ergebnis als <Export-Ordner>/tblInvoiceDetail.json
-- speichern (Liste flacher Objekte). Der Befehl «invoices» liest diese Datei zusammen mit
-- tblInvoice.json und tblInvoiceItemPeriod.json und legt jede Rechnung als Ganzes an.
--
-- Eine Zeile je Position (rund 823'000, 657 MB mit den Positionstexten), auch gelöschte
-- (dbStatus = 'D'), aller Firmen und aller Jahre. Die Übernahme übernimmt nur Positionen, deren
-- Rechnung sie übernimmt; die übrigen zählt sie je Grund: Rechnung im
-- Altsystem gelöscht (IsInvoiceDeleted), Rechnung vor dem Stichjahr (dtmHeadInvoiceDate, ersatzweise
-- dtmHeadCreatedDate; --from-year, Vorgabe 2020), Rechnung fehlt (IsInvoiceMissing). Der Export
-- filtert das Jahr bewusst nicht. Sortiert nach intInvoiceID, dann intInvoiceDID: Die Positionen
-- einer Rechnung stehen beisammen und in der Reihenfolge ihres Schlüssels; daraus entstehen die
-- Reihenfolge der Zeilen und je Rechnung die Summen je MwSt.-Code und Satz.
--
-- Aus tblPostOrderTask (Rückmeldung, 1 : 1 über intPostOrderTaskID) kommen nur die Etappe
-- (intPostTaskOrderTaskID) und das Datum der Rückmeldung (dtmPostTaskDateFrom): Die Position
-- verweist neu auf die Etappe, das Datum ist der Stichtag des MwSt.-Satzes. Verweise als Schlüssel
-- des Altsystems: intOrderID (tblOrder), intOrderDID (tblOrderDetail), intItemID (tblItem),
-- intVATID (tblVAT). strTextBlock ist RTF, strDummyItemDesc reiner Text (allenfalls in einer
-- CDATA-Hülle). Beträge und der Satz decTax werden unverändert übernommen und nie neu gerechnet.
--
-- Spalten ohne Feld im neuen System (Entwurf Rechnung 7.5) sind enthalten, damit der Bericht zählen
-- kann, wie viele Positionen einen Wert tragen: decKm, decRate, intCompDepID, intCompDepBraID.
SELECT
    ID.intInvoiceDID,
    ID.intInvoiceID,
    CASE WHEN IV.intInvoiceID IS NULL THEN 1 ELSE 0 END AS IsInvoiceMissing,
    CASE WHEN IV.dbStatus = 'D' THEN 1 ELSE 0 END AS IsInvoiceDeleted,
    IV.dtmInvoiceDate AS dtmHeadInvoiceDate,
    IV.dtmCreatedDate AS dtmHeadCreatedDate,
    ID.intOrderID,
    ID.intOrderDID,
    ID.intPostOrderTaskID,
    POT.intOrderTaskID AS intPostTaskOrderTaskID,
    POT.dtmDateFrom AS dtmPostTaskDateFrom,
    ID.intDocumentNo,
    ID.intItemID,
    ID.strAccountNo,
    ID.decHRPeriod,
    ID.strDummyItemDesc,
    ID.strTextBlock,
    ID.decQty,
    ID.decPrice,
    ID.decPriceFC,
    ID.decDiscount,
    ID.intVATID,
    ID.decTax,
    ID.decRate,
    ID.decItemNetAmount,
    ID.decItemDiscAmount,
    ID.decItemDiscAmount2,
    ID.decItemDiscAmount3,
    ID.decItemDiscAmount4,
    ID.decItemVATAmount,
    ID.deItemGrossAmount,
    ID.decItemNetAmountFC,
    ID.decItemDiscAmountFC,
    ID.decItemDiscAmountFC2,
    ID.decItemDiscAmountFC3,
    ID.decItemDiscAmountFC4,
    ID.decItemVATAmountFC,
    ID.deItemGrossAmountFC,
    ID.dtmDateFrom,
    ID.dtmDateTo,
    ID.strReturnDeliveries,
    ID.IsLastInvoice,
    ID.decKm,
    ID.intCompDepID,
    ID.intCompDepBraID,
    ID.intCompanyID,
    ID.dbStatus,
    ID.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    ID.dtmCreatedDate,
    ID.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    ID.dtmUpdatedDate
FROM dbo.tblInvoiceDetail AS ID
LEFT OUTER JOIN dbo.tblInvoice AS IV ON IV.intInvoiceID = ID.intInvoiceID
LEFT OUTER JOIN dbo.tblPostOrderTask AS POT ON POT.intPostOrderTaskID = ID.intPostOrderTaskID AND ID.intPostOrderTaskID > 0
LEFT OUTER JOIN dbo.tblUser AS createdBy ON createdBy.intUserID = ID.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS updatedBy ON updatedBy.intUserID = ID.intUpdatedBy
ORDER BY ID.intInvoiceID, ID.intInvoiceDID;
