-- Export für die Datenübernahme «Auftrag» (Helios.LegacyImport orders): Köpfe der Aufträge aus
-- tblOrder mit ihren sieben Texten. Nur lesend. Ergebnis als <Export-Ordner>/tblOrder.json speichern
-- (Liste flacher Objekte). Dieselbe Datei liest der Befehl «order-links» nochmals.
--
-- Eine Zeile je Auftrag, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt die
-- Firma des Mandanten und übernimmt gelöschte Aufträge nicht. Sortiert nach intOrderID.
--
-- Texte: Die sieben Kopftexte liegen je Sprache in tblTextDetail (intText1_tx_key bis
-- intText7_tx_key). Über CROSS APPLY (VALUES ...) wird je Text-Schlüssel genau ein Text gelesen,
-- damit nicht die ganze tblTextDetail exportiert werden muss: der deutsche (Sprachcode de...), sonst
-- der erste nicht leere nach intLanguageID. strText1 bis strText7 gehören zu den Schlüsseln 1 bis 7
-- (1 Unsere Leistungen, 2 Ihre Leistungen, 3 Spezielles, 4 Bemerkungen, 5 Einleitung, 6 Schluss,
-- 7 Transportgut). intTextsNotGerman zählt die Texte ohne deutsche Fassung. Die Texte sind RTF und
-- werden unverändert geliefert; die Umwandlung macht die Übernahme.
--
-- Nicht exportiert (Entwurf Auftrag W-04): IsExport, intCarrierType, strWordPath, IsShowInScheduling.
-- decNetFlatRate, decDiscAmount, decGrossFlatRate (und FC) sind ohne Pauschal-Modus die Summen des
-- Auftrags, im Pauschal-Modus ist decGrossFlatRate(FC) der Pauschalbetrag.
SELECT
    O.intOrderID,
    O.intProjectID,
    O.intReferenceOrderID,
    O.intParentID,
    O.intQuotationID,
    O.intOrderNo,
    O.intOrderTyp,
    O.intOrderStatus,
    O.intCustomerID,
    O.intAddrID,
    O.intAddrDID,
    O.intAcountAddrID,
    O.intAcountAddrDID,
    O.intAgentAddrID,
    O.intAgentAddrDID,
    O.intOriginAgentAddrID,
    O.intOriginAgentAddrDID,
    O.intDestinationAgentAddrID,
    O.intDestinationAgentAddrDID,
    O.intVersion,
    O.strOrderTitle,
    O.dtmOrderDate,
    O.dtmFirstContactDate,
    O.dtmSurveyDate,
    O.strCustomerOrderNo1,
    O.intOrderUserID,
    O.intExternalUserID,
    O.intAccountManagerUserID,
    O.strResponsiblePerson,
    O.IsCashInvoice,
    O.intCurrencyID,
    O.IsFlatRate,
    O.decNetFlatRate,
    O.decDiscAmount,
    O.decGrossFlatRate,
    O.decNetFlatRateFC,
    O.decDiscAmountFC,
    O.decGrossFlatRateFC,
    O.decDiscount,
    O.decDiscount2,
    O.decDiscount3,
    O.decDiscount4,
    O.strContacPerson1,
    O.strContacPerson2,
    O.strContacTel1,
    O.strContacTel2,
    O.strContactMobile,
    O.strContactFax,
    O.strContactEMail,
    O.dtmContactTime1,
    O.dtmContactTime2,
    O.IsVisitRequired,
    O.intContactType,
    O.intDeliveryType,
    TX.strText1,
    TX.strText2,
    TX.strText3,
    TX.strText4,
    TX.strText5,
    TX.strText6,
    TX.strText7,
    ISNULL(TX.intTextsNotGerman, 0) AS intTextsNotGerman,
    O.strNotes,
    O.intPriceID,
    O.intCleaningOfferStatus,
    O.intCleaningOfferAddrID,
    O.strVolume,
    O.intPaymentType,
    O.strValue,
    O.intCompDepID,
    O.intCompDepBraID,
    O.intCompanyID,
    O.dbStatus,
    O.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    O.dtmCreatedDate,
    O.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    O.dtmUpdatedDate
FROM dbo.tblOrder AS O
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = O.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = O.intUpdatedBy
OUTER APPLY (
    SELECT
        MAX(CASE WHEN K.intSlot = 1 THEN T.strText END) AS strText1,
        MAX(CASE WHEN K.intSlot = 2 THEN T.strText END) AS strText2,
        MAX(CASE WHEN K.intSlot = 3 THEN T.strText END) AS strText3,
        MAX(CASE WHEN K.intSlot = 4 THEN T.strText END) AS strText4,
        MAX(CASE WHEN K.intSlot = 5 THEN T.strText END) AS strText5,
        MAX(CASE WHEN K.intSlot = 6 THEN T.strText END) AS strText6,
        MAX(CASE WHEN K.intSlot = 7 THEN T.strText END) AS strText7,
        SUM(CASE WHEN T.IsGerman = 0 THEN 1 ELSE 0 END) AS intTextsNotGerman
    FROM (VALUES
        (1, O.intText1_tx_key),
        (2, O.intText2_tx_key),
        (3, O.intText3_tx_key),
        (4, O.intText4_tx_key),
        (5, O.intText5_tx_key),
        (6, O.intText6_tx_key),
        (7, O.intText7_tx_key)
    ) AS K (intSlot, intTxtID)
    CROSS APPLY (
        SELECT TOP (1)
            TD.strText,
            CASE WHEN L.strLangCode LIKE 'de%' THEN 1 ELSE 0 END AS IsGerman
        FROM dbo.tblTextDetail AS TD
        LEFT OUTER JOIN dbo.xst_Language AS L ON L.intLanguageID = TD.intLanguageID
        WHERE TD.intTxtID = K.intTxtID
            AND LEN(LTRIM(RTRIM(ISNULL(TD.strText, N'')))) > 0
        ORDER BY CASE WHEN L.strLangCode LIKE 'de%' THEN 0 ELSE 1 END, TD.intLanguageID, TD.intTxtDID
    ) AS T
    WHERE K.intTxtID > 0
) AS TX
ORDER BY O.intOrderID;
