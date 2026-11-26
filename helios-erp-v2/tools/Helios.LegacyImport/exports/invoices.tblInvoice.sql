-- Export für die Datenübernahme «Rechnung» (Helios.LegacyImport invoices): Kopf der Rechnungen und
-- Gutschriften aus tblInvoice. Nur lesend. Ergebnis als <Export-Ordner>/tblInvoice.json speichern
-- (Liste flacher Objekte).
--
-- Eine Zeile je Rechnung (rund 262'000, 484 MB mit den Kopf- und Fusstexten), auch gelöschte
-- (dbStatus = 'D'), aller Firmen und aller Jahre. Die Übernahme wählt die Firma des Mandanten,
-- übergeht gelöschte Rechnungen und wendet das Stichjahr selbst an (--from-year, Vorgabe 2020,
-- Register C-067): massgebend ist das Jahr von dtmInvoiceDate, ohne Rechnungsdatum das Jahr von
-- dtmCreatedDate. Der Export filtert das Jahr bewusst nicht, damit der Bericht zählen kann, was
-- im Altsystem bleibt, und damit der Zähler der Rechnungsnummern die höchste je vergebene Nummer
-- kennt. Sortiert nach intInvoiceID.
--
-- Verweise als Schlüssel des Altsystems: intProjectID, intTargetProjectID (tblProject),
-- intCustomerID (tblCustomer), intInvoiceAddrID (tblAddress), intInvoiceAddrDID
-- (tblAddressContact), intInvoiceUserID (tblUser), intCurrencyID (tblCurrency), intVATID (tblVAT),
-- intBankID (tblBank), intCompDepID, intCompDepBraID (Bereich, Sparte). intConditionID,
-- intPaymentType, intStatus und IsISR sind Typwerte und werden als Nummern übernommen.
-- strHeader und strFooter sind RTF, strAddressText ist reiner Text (allenfalls RTF); alle drei
-- können in einer CDATA-Hülle stehen, die Übernahme entfernt sie. Beträge werden unverändert
-- übernommen und nie neu gerechnet.
--
-- Spalten ohne Feld im neuen System (Entwurf Rechnung 7.5) sind enthalten, damit der Bericht zählen
-- kann, wie viele Rechnungen einen Wert tragen: intTargetCompDepID, intTargetCompDepBraID,
-- IsCashInvoice, IsExport, intAlternateCompanyID, IsReadyForTransfer; von dtmSesamTransferDate und
-- dtmPrintedDate nur, ob sie gefüllt sind.
SELECT
    IV.intInvoiceID,
    IV.intInvoiceNo,
    IV.intProjectID,
    IV.intTargetProjectID,
    IV.intTargetCompDepID,
    IV.intTargetCompDepBraID,
    IV.dtmInvoiceDate,
    IV.dtmValueDate,
    IV.dtmPeriodEndDate,
    IV.intInvoiceUserID,
    IV.intCustomerID,
    IV.intSesamID,
    IV.intConditionID,
    IV.intCurrencyID,
    IV.intInvoiceAddrID,
    IV.intInvoiceAddrDID,
    IV.strAddressText,
    IV.decDiscount,
    IV.decDiscount2,
    IV.decDiscount3,
    IV.decDiscount4,
    IV.strHeader,
    IV.strFooter,
    IV.decNetAmount,
    IV.decDisAmount,
    IV.decVATAmount,
    IV.decGrossAmount,
    IV.decAkonto,
    IV.decRoundingDifference,
    IV.decNetAmountFC,
    IV.decDisAmountFC,
    IV.decVATAmountFC,
    IV.decGrossAmountFC,
    IV.decAkontoFC,
    IV.intPaymentType,
    IV.IsReadyForTransfer,
    CASE WHEN IV.dtmSesamTransferDate IS NOT NULL AND IV.dtmSesamTransferDate > '19000101' THEN 1 ELSE 0 END AS IsSesamTransferDateFilled,
    CASE WHEN IV.dtmPrintedDate IS NOT NULL AND IV.dtmPrintedDate > '19000101' THEN 1 ELSE 0 END AS IsPrintedDateFilled,
    IV.intStatus,
    IV.IsISR,
    IV.strISRNumber,
    IV.IsCashInvoice,
    IV.intVATID,
    IV.intBankID,
    IV.intConversionRate,
    IV.IsExport,
    IV.intAlternateCompanyID,
    IV.IsInvoiceSeries,
    IV.intCompDepID,
    IV.intCompDepBraID,
    IV.intCompanyID,
    IV.dbStatus,
    IV.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    IV.dtmCreatedDate,
    IV.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    IV.dtmUpdatedDate
FROM dbo.tblInvoice AS IV
LEFT OUTER JOIN dbo.tblUser AS createdBy ON createdBy.intUserID = IV.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS updatedBy ON updatedBy.intUserID = IV.intUpdatedBy
ORDER BY IV.intInvoiceID;
