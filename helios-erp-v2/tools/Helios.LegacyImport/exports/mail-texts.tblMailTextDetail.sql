-- Export für die Datenübernahme «Mailtext» (Helios.LegacyImport mail-texts): Textblöcke aus tblMailTextDetail.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblMailTextDetail.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Textblock, auch gelöschte (dbStatus = 'D') und aller Firmen. Die Texte liegen im
-- Altsystem je Sprache in tblTextDetail (intText1_tx_key = Titel, intText2_tx_key = Text der Mail
-- als RTF); sie werden hier je Sprache als eigene Spalte geliefert, damit tblTextDetail (mehrere
-- Millionen Zeilen) nicht exportiert werden muss. Die Sprache wird über den Code in xst_Language
-- bestimmt (de-DE, fr-FR, it-IT, en-US), nicht über eine feste Id.
-- int...TextRows zählt die Textzeilen je Schlüssel: mehr als eine je Sprache heisst, dass das
-- Altsystem selbst nicht eindeutig ist (dann liefert MAX den alphabetisch letzten Text).
SELECT
    D.intMailTextDetailID,
    D.intMailTextID,
    D.intSort,
    D.intText1_tx_key,
    D.intText2_tx_key,
    D.intCompDepID,
    D.intCompanyID,
    D.dbStatus,
    D.intCreatedBy,
    D.dtmCreatedDate,
    D.intUpdatedBy,
    D.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName,
    MAX(CASE WHEN TD.intTxtID = D.intText1_tx_key AND L.strLangCode LIKE 'de%' THEN TD.strText END) AS strTitle_de,
    MAX(CASE WHEN TD.intTxtID = D.intText1_tx_key AND L.strLangCode LIKE 'fr%' THEN TD.strText END) AS strTitle_fr,
    MAX(CASE WHEN TD.intTxtID = D.intText1_tx_key AND L.strLangCode LIKE 'it%' THEN TD.strText END) AS strTitle_it,
    MAX(CASE WHEN TD.intTxtID = D.intText1_tx_key AND L.strLangCode LIKE 'en%' THEN TD.strText END) AS strTitle_en,
    MAX(CASE WHEN TD.intTxtID = D.intText2_tx_key AND L.strLangCode LIKE 'de%' THEN TD.strText END) AS strText_de,
    MAX(CASE WHEN TD.intTxtID = D.intText2_tx_key AND L.strLangCode LIKE 'fr%' THEN TD.strText END) AS strText_fr,
    MAX(CASE WHEN TD.intTxtID = D.intText2_tx_key AND L.strLangCode LIKE 'it%' THEN TD.strText END) AS strText_it,
    MAX(CASE WHEN TD.intTxtID = D.intText2_tx_key AND L.strLangCode LIKE 'en%' THEN TD.strText END) AS strText_en,
    COUNT(CASE WHEN TD.intTxtID = D.intText1_tx_key THEN 1 END) AS intTitleTextRows,
    COUNT(CASE WHEN TD.intTxtID = D.intText2_tx_key THEN 1 END) AS intTextTextRows
FROM tblMailTextDetail D
LEFT JOIN tblUser UC
    ON UC.intUserID = D.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = D.intUpdatedBy
LEFT JOIN tblTextDetail TD
    ON TD.intTxtID > 0
    AND TD.intTxtID IN (D.intText1_tx_key, D.intText2_tx_key)
LEFT JOIN xst_Language L
    ON L.intLanguageID = TD.intLanguageID
GROUP BY
    D.intMailTextDetailID,
    D.intMailTextID,
    D.intSort,
    D.intText1_tx_key,
    D.intText2_tx_key,
    D.intCompDepID,
    D.intCompanyID,
    D.dbStatus,
    D.intCreatedBy,
    D.dtmCreatedDate,
    D.intUpdatedBy,
    D.dtmUpdatedDate,
    UC.strUserName,
    UU.strUserName
ORDER BY D.intMailTextDetailID;
