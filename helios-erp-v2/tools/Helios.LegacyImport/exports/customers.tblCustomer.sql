-- Export für die Datenübernahme «Kunde» (Helios.LegacyImport customers): Kunden aus tblCustomer.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblCustomer.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Kunde, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt die
-- Firma des Mandanten. Gelöschte Kunden gehören dazu, weil Dokumente weiterhin auf sie verweisen.
--
-- intSesamID ist die Kundennummer (Debitorennummer der Buchhaltung).
-- intAddrID, intInvoiceAddrID, intDeliveryAddrID (Lieferadresse) und intPickupAddrID (Abholadresse)
-- verweisen auf tblAddress, intCustomerGroupID auf tblCustomerGroup,
-- intCompDepID auf tblCompanyDepartment, intCurrencyID und intCurrencyID2 auf tblCurrency,
-- intBankID auf tblBank. Die Übernahme ordnet sie über die Schlüssel des Altsystems zu (vorher
-- «addresses», «customer-groups», «departments», «currencies» und «banks» ausführen).
-- intType (Kundentyp, Typ 1003), intAccountProposal (Kontierungsvorschlag, Typ 1206) und
-- intTermOfPaymentID (Zahlungskondition, Typ 1273) sind Nummern aus tblTypeMaster und werden
-- unverändert übernommen. intPriceID (Preisliste) wird als Schlüssel aufbewahrt.
-- strRemarks ist formatierter Text (RTF); die Übernahme macht daraus reinen Text.
--
-- Die folgenden Spalten haben in der Maske «Kunde» kein Feld und werden nicht übernommen. Sie sind
-- enthalten, damit der Bericht der Übernahme zählen kann, wie viele Zeilen einen Wert tragen:
-- intUserID, intBranch, intLanguageID, intCurrencyID3,
-- intClassification, IsSesamTransferred, intAlternateCompanyID sowie IsBusinessFilled und
-- IsContactPersonFilled (1, wenn strBusiness bzw. strContactPerson einen Text trägt; der Text
-- selbst wird nicht exportiert).
SELECT
    C.intCustomerID,
    C.intSesamID,
    C.intAddrID,
    C.intInvoiceAddrID,
    C.intPickupAddrID,
    C.intDeliveryAddrID,
    C.intCustomerGroupID,
    C.intPriority,
    C.intType,
    C.intUserID,
    C.intBranch,
    C.strCostCenter,
    CASE WHEN LEN(LTRIM(RTRIM(ISNULL(C.strBusiness, '')))) > 0 THEN 1 ELSE 0 END AS IsBusinessFilled,
    C.intWarehousePeriodOfInvoicing,
    C.intRMMPeriodOfInvoicing,
    C.intLanguageID,
    C.intCurrencyID,
    C.intCurrencyID2,
    C.intCurrencyID3,
    C.intTermOfPaymentID,
    C.intClassification,
    C.intAccountProposal,
    C.intPriceID,
    CASE WHEN LEN(LTRIM(RTRIM(ISNULL(C.strContactPerson, '')))) > 0 THEN 1 ELSE 0 END AS IsContactPersonFilled,
    C.strRemarks,
    C.IsSesamTransferred,
    C.IsActive,
    C.IsBalanceDueOverruled,
    C.dtmInactiveFrom,
    C.intAlternateCompanyID,
    C.decDiscount,
    C.intBankID,
    C.intCompDepID,
    C.intCompanyID,
    C.dbStatus,
    C.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    C.dtmCreatedDate,
    C.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    C.dtmUpdatedDate
FROM tblCustomer AS C
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = C.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = C.intUpdatedBy
ORDER BY C.intCustomerID;
