-- Export für die Datenübernahme «Bereich» (Helios.LegacyImport departments).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblCompanyDepartment.json speichern.
--
-- Eine Zeile je Bereich, auch gelöschte (dbStatus = 'D') und aller Firmen. Die sechs Texte des
-- Bereichs liegen im Altsystem je Sprache in tblTextDetail (intText1_tx_key bis intText6_tx_key:
-- Dokumentenkopf, AGB, Fusszeile, Bereichsname, Ortschaft, Bemerkungen); sie werden hier je
-- Sprache als eigene Spalte geliefert, damit die 6,7 Mio. Zeilen von tblTextDetail nicht
-- exportiert werden müssen. Die Sprache wird über den Code in xst_Language bestimmt (de, fr,
-- it, en), nicht über eine feste Id. Gibt es zu einem Schlüssel in einer Sprache mehr als eine
-- Textzeile, liefert MAX den alphabetisch letzten Text; intTextNRows zählt die Textzeilen je
-- Schlüssel über alle Sprachen (mehr als vier heisst: im Altsystem nicht eindeutig).
-- strNotes («Text wenn Offerte > CHF 50000.00») und Text 6 sind im Altsystem RTF.
SELECT
    CD.intCompDepID,
    CD.intDepNumber,
    CD.strAbbr,
    CD.strName,
    CD.strNotes,
    CD.intPriceID,
    CD.strQuotationDocumentPath,
    CD.strQuotationTemplatePath,
    CD.strQuotationSavePath,
    CD.intText1_tx_key,
    CD.intText2_tx_key,
    CD.intText3_tx_key,
    CD.intText4_tx_key,
    CD.intText5_tx_key,
    CD.intText6_tx_key,
    CD.strFirstPageTray,
    CD.strOtherPagesTray,
    CD.IsForScheduling,
    CD.strEMail,
    CD.intCompanyID,
    CD.dbStatus,
    CD.intCreatedBy,
    CD.dtmCreatedDate,
    CD.intUpdatedBy,
    CD.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText1_tx_key > 0 AND TD.intTxtID = CD.intText1_tx_key AND L.strLangCode LIKE 'de%') AS strText1_de,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText1_tx_key > 0 AND TD.intTxtID = CD.intText1_tx_key AND L.strLangCode LIKE 'fr%') AS strText1_fr,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText1_tx_key > 0 AND TD.intTxtID = CD.intText1_tx_key AND L.strLangCode LIKE 'it%') AS strText1_it,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText1_tx_key > 0 AND TD.intTxtID = CD.intText1_tx_key AND L.strLangCode LIKE 'en%') AS strText1_en,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText2_tx_key > 0 AND TD.intTxtID = CD.intText2_tx_key AND L.strLangCode LIKE 'de%') AS strText2_de,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText2_tx_key > 0 AND TD.intTxtID = CD.intText2_tx_key AND L.strLangCode LIKE 'fr%') AS strText2_fr,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText2_tx_key > 0 AND TD.intTxtID = CD.intText2_tx_key AND L.strLangCode LIKE 'it%') AS strText2_it,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText2_tx_key > 0 AND TD.intTxtID = CD.intText2_tx_key AND L.strLangCode LIKE 'en%') AS strText2_en,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText3_tx_key > 0 AND TD.intTxtID = CD.intText3_tx_key AND L.strLangCode LIKE 'de%') AS strText3_de,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText3_tx_key > 0 AND TD.intTxtID = CD.intText3_tx_key AND L.strLangCode LIKE 'fr%') AS strText3_fr,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText3_tx_key > 0 AND TD.intTxtID = CD.intText3_tx_key AND L.strLangCode LIKE 'it%') AS strText3_it,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText3_tx_key > 0 AND TD.intTxtID = CD.intText3_tx_key AND L.strLangCode LIKE 'en%') AS strText3_en,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText4_tx_key > 0 AND TD.intTxtID = CD.intText4_tx_key AND L.strLangCode LIKE 'de%') AS strText4_de,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText4_tx_key > 0 AND TD.intTxtID = CD.intText4_tx_key AND L.strLangCode LIKE 'fr%') AS strText4_fr,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText4_tx_key > 0 AND TD.intTxtID = CD.intText4_tx_key AND L.strLangCode LIKE 'it%') AS strText4_it,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText4_tx_key > 0 AND TD.intTxtID = CD.intText4_tx_key AND L.strLangCode LIKE 'en%') AS strText4_en,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText5_tx_key > 0 AND TD.intTxtID = CD.intText5_tx_key AND L.strLangCode LIKE 'de%') AS strText5_de,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText5_tx_key > 0 AND TD.intTxtID = CD.intText5_tx_key AND L.strLangCode LIKE 'fr%') AS strText5_fr,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText5_tx_key > 0 AND TD.intTxtID = CD.intText5_tx_key AND L.strLangCode LIKE 'it%') AS strText5_it,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText5_tx_key > 0 AND TD.intTxtID = CD.intText5_tx_key AND L.strLangCode LIKE 'en%') AS strText5_en,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText6_tx_key > 0 AND TD.intTxtID = CD.intText6_tx_key AND L.strLangCode LIKE 'de%') AS strText6_de,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText6_tx_key > 0 AND TD.intTxtID = CD.intText6_tx_key AND L.strLangCode LIKE 'fr%') AS strText6_fr,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText6_tx_key > 0 AND TD.intTxtID = CD.intText6_tx_key AND L.strLangCode LIKE 'en%') AS strText6_en,
    (SELECT MAX(TD.strText) FROM tblTextDetail TD INNER JOIN xst_Language L ON L.intLanguageID = TD.intLanguageID WHERE CD.intText6_tx_key > 0 AND TD.intTxtID = CD.intText6_tx_key AND L.strLangCode LIKE 'it%') AS strText6_it,
    (SELECT COUNT(TD.intTxtDID) FROM tblTextDetail TD WHERE CD.intText1_tx_key > 0 AND TD.intTxtID = CD.intText1_tx_key) AS intText1Rows,
    (SELECT COUNT(TD.intTxtDID) FROM tblTextDetail TD WHERE CD.intText2_tx_key > 0 AND TD.intTxtID = CD.intText2_tx_key) AS intText2Rows,
    (SELECT COUNT(TD.intTxtDID) FROM tblTextDetail TD WHERE CD.intText3_tx_key > 0 AND TD.intTxtID = CD.intText3_tx_key) AS intText3Rows,
    (SELECT COUNT(TD.intTxtDID) FROM tblTextDetail TD WHERE CD.intText4_tx_key > 0 AND TD.intTxtID = CD.intText4_tx_key) AS intText4Rows,
    (SELECT COUNT(TD.intTxtDID) FROM tblTextDetail TD WHERE CD.intText5_tx_key > 0 AND TD.intTxtID = CD.intText5_tx_key) AS intText5Rows,
    (SELECT COUNT(TD.intTxtDID) FROM tblTextDetail TD WHERE CD.intText6_tx_key > 0 AND TD.intTxtID = CD.intText6_tx_key) AS intText6Rows
FROM tblCompanyDepartment CD
LEFT JOIN tblUser UC
    ON UC.intUserID = CD.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = CD.intUpdatedBy
ORDER BY CD.intCompDepID;
