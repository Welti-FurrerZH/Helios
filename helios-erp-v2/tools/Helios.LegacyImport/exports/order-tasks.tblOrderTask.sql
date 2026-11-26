-- Export für die Datenübernahme «Auftrag» (Helios.LegacyImport order-tasks): Etappen (in der Maske
-- «Bestellung») aus tblOrderTask mit ihren drei Texten. Nur lesend. Ergebnis als
-- <Export-Ordner>/tblOrderTask.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Etappe, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt die
-- Firma des Mandanten und übernimmt gelöschte Etappen und Etappen gelöschter Aufträge nicht
-- (IsOrderDeleted). Sortiert nach intOrderID und intOrderTaskID: Die Übernahme verarbeitet die
-- Etappen eines Auftrags zusammen (Nummer je Auftrag eindeutig).
--
-- Texte: intText1_tx_key (Bezeichnung), intText2_tx_key (Beschreibung), intText3_tx_key
-- (Transportgut) je Text-Schlüssel genau ein Text aus tblTextDetail über CROSS APPLY (VALUES ...):
-- der deutsche (Sprachcode de...), sonst der erste nicht leere nach intLanguageID.
-- intTextsNotGerman zählt die Texte ohne deutsche Fassung. RTF wird unverändert geliefert.
-- dtmOrderDate (Auftragsdatum) dient nur als Ersatz, wenn die Etappe kein Datum trägt.
--
-- Nicht exportiert (Entwurf Auftrag W-05): intCompDepID, intCompDepBraID (die des Auftrags gelten).
SELECT
    T.intOrderTaskID,
    T.intOrderID,
    CASE WHEN O.dbStatus = 'D' THEN 1 ELSE 0 END AS IsOrderDeleted,
    O.dtmOrderDate,
    T.intReferenceOrderTaskID,
    T.intStatus,
    T.intTaskNumber,
    TX.strText1,
    TX.strText2,
    TX.strText3,
    ISNULL(TX.intTextsNotGerman, 0) AS intTextsNotGerman,
    T.strVolume,
    T.dtmDateFrom,
    T.dtmDateTo,
    T.dtmTimeFrom,
    T.dtmTimeTo,
    T.dtmGrossTimeFrom,
    T.dtmGrossTimeTo,
    T.strDateTimeDesc,
    T.dtmPlannedDate,
    T.IsOption,
    T.strAuxMaterial,
    T.strInstruction,
    T.strColis,
    T.strAssemble,
    T.strPacking,
    T.strRemarks,
    T.IsShowInScheduling,
    T.IsLocked,
    T.IsTemporaryScheduled,
    T.IsReadyForScheduling,
    T.decBreak,
    T.intSchedulingCompDepID,
    T.intStatusTransfer,
    T.intCompDepLocID,
    T.intDispoCompDepLocID,
    T.intInsurance,
    T.IsOpportunitySlip,
    T.intCompanyID,
    T.dbStatus,
    T.intCreatedBy,
    CU.strUserName AS strCreatedByName,
    T.dtmCreatedDate,
    T.intUpdatedBy,
    UU.strUserName AS strUpdatedByName,
    T.dtmUpdatedDate
FROM dbo.tblOrderTask AS T
LEFT OUTER JOIN dbo.tblOrder AS O ON O.intOrderID = T.intOrderID
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = T.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = T.intUpdatedBy
OUTER APPLY (
    SELECT
        MAX(CASE WHEN K.intSlot = 1 THEN X.strText END) AS strText1,
        MAX(CASE WHEN K.intSlot = 2 THEN X.strText END) AS strText2,
        MAX(CASE WHEN K.intSlot = 3 THEN X.strText END) AS strText3,
        SUM(CASE WHEN X.IsGerman = 0 THEN 1 ELSE 0 END) AS intTextsNotGerman
    FROM (VALUES
        (1, T.intText1_tx_key),
        (2, T.intText2_tx_key),
        (3, T.intText3_tx_key)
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
    ) AS X
    WHERE K.intTxtID > 0
) AS TX
ORDER BY T.intOrderID, T.intOrderTaskID;
