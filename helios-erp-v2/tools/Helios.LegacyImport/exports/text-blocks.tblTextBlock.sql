-- Export für die Datenübernahme «Textblock» (Helios.LegacyImport text-blocks).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblTextBlock.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Textblock, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt
-- die Firma des Mandanten. Titel (intText1_tx_key) und Text (intText2_tx_key) liegen im Altsystem
-- je Sprache in tblTextDetail; sie werden hier je Sprache als eigene Spalte geliefert. Die Sprache
-- wird über den Code in xst_Language bestimmt (de-DE, fr-FR, it-IT, en-US), nicht über eine feste
-- Id. Je Sprache gilt der nicht gelöschte Text, ersatzweise ein gelöschter. Der Text ist RTF und
-- wird unverändert geliefert; die Übernahme wandelt ihn in reinen Text.
-- int...TextRows zählt die Textzeilen je Schlüssel: mehr als eine je Sprache heisst, dass das
-- Altsystem selbst nicht eindeutig ist (dann liefert MAX den alphabetisch letzten Text).
-- tblTextBlock.intCompDepID wird nicht geliefert: Die Maske zeigt und ändert nur den Bereich der
-- Gruppe, und keine Prozedur liest den Bereich des Textblocks.
SELECT
    B.intTextBlockID,
    B.intTextBlockGroupID,
    B.intSort,
    B.intText1_tx_key,
    B.intText2_tx_key,
    B.intCompanyID,
    B.dbStatus,
    B.intCreatedBy,
    B.dtmCreatedDate,
    B.intUpdatedBy,
    B.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName,
    COALESCE(
        MAX(CASE WHEN L1.strLangCode LIKE 'de%' AND ISNULL(T1.dbStatus, '') <> 'D' THEN T1.strText END),
        MAX(CASE WHEN L1.strLangCode LIKE 'de%' THEN T1.strText END)) AS strTitle_de,
    COALESCE(
        MAX(CASE WHEN L1.strLangCode LIKE 'fr%' AND ISNULL(T1.dbStatus, '') <> 'D' THEN T1.strText END),
        MAX(CASE WHEN L1.strLangCode LIKE 'fr%' THEN T1.strText END)) AS strTitle_fr,
    COALESCE(
        MAX(CASE WHEN L1.strLangCode LIKE 'it%' AND ISNULL(T1.dbStatus, '') <> 'D' THEN T1.strText END),
        MAX(CASE WHEN L1.strLangCode LIKE 'it%' THEN T1.strText END)) AS strTitle_it,
    COALESCE(
        MAX(CASE WHEN L1.strLangCode LIKE 'en%' AND ISNULL(T1.dbStatus, '') <> 'D' THEN T1.strText END),
        MAX(CASE WHEN L1.strLangCode LIKE 'en%' THEN T1.strText END)) AS strTitle_en,
    COALESCE(
        MAX(CASE WHEN L2.strLangCode LIKE 'de%' AND ISNULL(T2.dbStatus, '') <> 'D' THEN T2.strText END),
        MAX(CASE WHEN L2.strLangCode LIKE 'de%' THEN T2.strText END)) AS strText_de,
    COALESCE(
        MAX(CASE WHEN L2.strLangCode LIKE 'fr%' AND ISNULL(T2.dbStatus, '') <> 'D' THEN T2.strText END),
        MAX(CASE WHEN L2.strLangCode LIKE 'fr%' THEN T2.strText END)) AS strText_fr,
    COALESCE(
        MAX(CASE WHEN L2.strLangCode LIKE 'it%' AND ISNULL(T2.dbStatus, '') <> 'D' THEN T2.strText END),
        MAX(CASE WHEN L2.strLangCode LIKE 'it%' THEN T2.strText END)) AS strText_it,
    COALESCE(
        MAX(CASE WHEN L2.strLangCode LIKE 'en%' AND ISNULL(T2.dbStatus, '') <> 'D' THEN T2.strText END),
        MAX(CASE WHEN L2.strLangCode LIKE 'en%' THEN T2.strText END)) AS strText_en,
    COUNT(DISTINCT T1.intTxtDID) AS intTitleTextRows,
    COUNT(DISTINCT T2.intTxtDID) AS intTextTextRows
FROM tblTextBlock B
LEFT JOIN tblUser UC
    ON UC.intUserID = B.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = B.intUpdatedBy
LEFT JOIN tblTextDetail T1
    ON B.intText1_tx_key > 0
    AND T1.intTxtID = B.intText1_tx_key
LEFT JOIN xst_Language L1
    ON L1.intLanguageID = T1.intLanguageID
LEFT JOIN tblTextDetail T2
    ON B.intText2_tx_key > 0
    AND T2.intTxtID = B.intText2_tx_key
LEFT JOIN xst_Language L2
    ON L2.intLanguageID = T2.intLanguageID
GROUP BY
    B.intTextBlockID,
    B.intTextBlockGroupID,
    B.intSort,
    B.intText1_tx_key,
    B.intText2_tx_key,
    B.intCompanyID,
    B.dbStatus,
    B.intCreatedBy,
    B.dtmCreatedDate,
    B.intUpdatedBy,
    B.dtmUpdatedDate,
    UC.strUserName,
    UU.strUserName
ORDER BY B.intTextBlockID;
