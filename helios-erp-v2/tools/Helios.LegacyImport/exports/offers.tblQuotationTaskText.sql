-- Export für die Datenübernahme «Offerte» (Helios.LegacyImport offers): Texte der Etappen aus tblTextDetail.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblQuotationTaskText.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Text und Sprache der nicht gelöschten Etappen nicht gelöschter Offerten, nur mit
-- Inhalt. intTextNo: 1 = intText1_tx_key (Bezeichnung, reiner Text), 2 = intText2_tx_key («weitere
-- Angaben», meist RTF). Sprache als Code aus xst_Language; Auswahl der Sprache wie bei den Texten
-- der Offerte. Sortiert nach intQuotationID, dann Etappe.
SELECT
    T.intQuotationID,
    T.intQuotationTaskID,
    K.intTextNo,
    TD.intTxtID,
    TD.intTxtDID,
    TD.intLanguageID,
    L.strLangCode,
    TD.strText
FROM tblQuotationTask AS T
INNER JOIN tblQuotation AS Q
    ON Q.intQuotationID = T.intQuotationID
CROSS APPLY (VALUES
    (1, T.intText1_tx_key),
    (2, T.intText2_tx_key)
) AS K (intTextNo, intTxtID)
INNER JOIN tblTextDetail AS TD
    ON TD.intTxtID = K.intTxtID
LEFT JOIN xst_Language AS L
    ON L.intLanguageID = TD.intLanguageID
WHERE K.intTxtID > 0
    AND ISNULL(T.dbStatus, '') <> 'D'
    AND ISNULL(Q.dbStatus, '') <> 'D'
    AND DATALENGTH(TD.strText) > 0
ORDER BY T.intQuotationID, T.intQuotationTaskID, K.intTextNo, TD.intLanguageID, TD.intTxtDID;
