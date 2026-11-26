-- Export für die Datenübernahme «Offerte» (Helios.LegacyImport offers): die sieben Texte der Offerten aus tblTextDetail.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblQuotationText.json speichern (Liste flacher Objekte).
--
-- tblTextDetail ist im Altsystem 4.9 GB gross; geliefert werden nur die Zeilen der sieben
-- Textschlüssel nicht gelöschter Offerten mit Inhalt, eine Zeile je Text und Sprache.
-- intTextNo nennt den Schlüssel: 1 = intText1_tx_key («Unsere Leistungen»), 2 = «Ihre Leistungen»,
-- 3 = «Spezielles», 4 = «Bemerkungen», 5 = «Einleitung», 6 = «Abschluss», 7 = «Transportgut»
-- (Zuordnung wie usp_QUOT_GetQuotation). Die Sprache kommt als Code aus xst_Language (de-DE,
-- fr-FR, it-IT, en-US); die Übernahme wählt je Feld die Sprache der Offerte, ersatzweise Deutsch,
-- ersatzweise den ersten nicht leeren Text, bei mehreren Zeilen einer Sprache die jüngste
-- (intTxtDID). Der Text ist meist RTF und wird unverändert geliefert; gewandelt wird bei der Übernahme.
-- Sortiert nach intQuotationID: Die Übernahme liest die Datei Zeile für Zeile neben tblQuotation.json.
SELECT
    Q.intQuotationID,
    K.intTextNo,
    TD.intTxtID,
    TD.intTxtDID,
    TD.intLanguageID,
    L.strLangCode,
    TD.strText
FROM tblQuotation AS Q
CROSS APPLY (VALUES
    (1, Q.intText1_tx_key),
    (2, Q.intText2_tx_key),
    (3, Q.intText3_tx_key),
    (4, Q.intText4_tx_key),
    (5, Q.intText5_tx_key),
    (6, Q.intText6_tx_key),
    (7, Q.intText7_tx_key)
) AS K (intTextNo, intTxtID)
INNER JOIN tblTextDetail AS TD
    ON TD.intTxtID = K.intTxtID
LEFT JOIN xst_Language AS L
    ON L.intLanguageID = TD.intLanguageID
WHERE K.intTxtID > 0
    AND ISNULL(Q.dbStatus, '') <> 'D'
    AND DATALENGTH(TD.strText) > 0
ORDER BY Q.intQuotationID, K.intTextNo, TD.intLanguageID, TD.intTxtDID;
