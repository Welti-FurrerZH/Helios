-- Export für die Datenübernahme «Offerte» (Helios.LegacyImport offers): Kopf der Offerten aus tblQuotation.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblQuotation.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Offerte, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt die
-- Firma des Mandanten, übergeht gelöschte Offerten und kennzeichnet bereits übernommene, im
-- Altsystem gelöschte Offerten als gelöscht. Sortiert nach intQuotationID: Die Übernahme liest diese
-- Datei und die übrigen Dateien des Befehls nebeneinander, Offerte für Offerte.
--
-- Verweise als Schlüssel des Altsystems: intCustomerID (tblCustomer), intAddrID/intAddrDID,
-- intAcountAddrID/DID, intAgentAddrID/DID, intOriginAgentAddrID/DID, intDestinationAgentAddrID/DID,
-- intCleaningOfferAddrID (tblAddress bzw. tblAddressDetail), intQuotationUserID, intExternalUserID,
-- intAccountManagerUserID (tblUser), intCurrencyID (tblCurrency), intPriceID (tblItemPrice),
-- intCompDepID, intCompDepBraID (Bereich, Sparte). Typwerte (intOrderStatus, intNotAcceptType,
-- intContactType, intDeliveryType, intPaymentType, intCleaningOfferStatus) werden als Nummern
-- übernommen. Die sieben Texte (intText1_tx_key bis intText7_tx_key) liefert offers.tblQuotationText.sql.
-- strNotes kann RTF sein; die Übernahme macht daraus reinen Text.
--
-- Nicht geliefert: strWordPath (Pfade auf Netzlaufwerke, entfällt mit C-029). Spalten ohne Feld in
-- der Maske (Entwurf Offerte 2.5) sind enthalten, damit der Bericht zählen kann, wie viele Offerten
-- einen Wert tragen; von strResponsiblePerson und strDuration nur, ob sie gefüllt sind.
SELECT
    Q.intQuotationID,
    Q.strQuotationNo,
    Q.intOrderTyp,
    Q.intOrderStatus,
    Q.intCustomerID,
    Q.intAddrID,
    Q.intAddrDID,
    Q.intAcountAddrID,
    Q.intAcountAddrDID,
    Q.intAgentAddrID,
    Q.intAgentAddrDID,
    Q.intOriginAgentAddrID,
    Q.intOriginAgentAddrDID,
    Q.intDestinationAgentAddrID,
    Q.intDestinationAgentAddrDID,
    Q.intVersion,
    Q.strQuotationTitle,
    Q.dtmQuotationDate,
    Q.dtmFirstContactDate,
    Q.dtmSurveyDate,
    Q.strCustomerOrderNo1,
    Q.intQuotationUserID,
    Q.intExternalUserID,
    Q.intAccountManagerUserID,
    CASE WHEN LEN(LTRIM(RTRIM(ISNULL(Q.strResponsiblePerson, '')))) > 0 THEN 1 ELSE 0 END AS IsResponsiblePersonFilled,
    Q.IsExport,
    Q.IsCashInvoice,
    Q.intCurrencyID,
    Q.IsFlatRate,
    Q.decNetFlatRate,
    Q.decDiscAmount,
    Q.decGrossFlatRate,
    Q.decNetFlatRateFC,
    Q.decDiscAmountFC,
    Q.decGrossFlatRateFC,
    Q.decDiscount,
    Q.strContacPerson1,
    Q.strContacPerson2,
    Q.strContacTel1,
    Q.strContacTel2,
    Q.strContactMobile,
    Q.strContactFax,
    Q.strContactEMail,
    Q.dtmContactTime1,
    Q.dtmContactTime2,
    Q.IsVisitRequired,
    Q.intContactType,
    Q.intDeliveryType,
    Q.strNotes,
    Q.IsNotAccepted,
    Q.intNotAcceptType,
    Q.strNotAcceptText,
    Q.intCarrierType,
    Q.intPriceID,
    Q.intCleaningOfferStatus,
    Q.intCleaningOfferAddrID,
    Q.decDiscount2,
    Q.decDiscount3,
    Q.decDiscount4,
    Q.decWeightKg,
    Q.decWeightLbs,
    Q.dtmPickupDate,
    Q.dtmDeliveryDate,
    Q.dtmPackingDate,
    Q.intNoOfCollis,
    CASE WHEN LEN(LTRIM(RTRIM(ISNULL(Q.strDuration, '')))) > 0 THEN 1 ELSE 0 END AS IsDurationFilled,
    Q.strVolume,
    Q.intPaymentType,
    Q.strValue,
    Q.intQuotationSuccessType,
    Q.intCompDepID,
    Q.intCompDepBraID,
    Q.intCompanyID,
    Q.dbStatus,
    Q.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    Q.dtmCreatedDate,
    Q.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    Q.dtmUpdatedDate
FROM tblQuotation AS Q
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = Q.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = Q.intUpdatedBy
ORDER BY Q.intQuotationID;
