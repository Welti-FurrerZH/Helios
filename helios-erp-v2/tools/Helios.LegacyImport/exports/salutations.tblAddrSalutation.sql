-- Export für die Datenübernahme «Anrede» (Helios.LegacyImport salutations).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblAddrSalutation.json speichern.
--
-- Eine Zeile je Anrede, auch gelöschte (dbStatus = 'D') und aller Firmen. Die Texte liegen im
-- Altsystem je Sprache in tblTextDetail (intText1_tx_key = Anrede, intText2_tx_key = Briefanrede);
-- sie werden hier je Sprache als eigene Spalte geliefert, damit kein zweiter Export nötig ist.
-- Die Sprache wird über den Code in xst_Language bestimmt (de-DE, fr-FR, it-IT, en-US), nicht über
-- eine feste Id. intText3_tx_key («Titel») wird von keiner Maske und keinem Dokument gelesen und
-- nur als Schlüssel mitgegeben, damit der Bericht ausweisen kann, ob er belegt ist.
-- int...TextRows zählt die Textzeilen je Schlüssel: mehr als eine je Sprache heisst, dass das
-- Altsystem selbst nicht eindeutig ist (dann liefert MAX den alphabetisch letzten Text).
SELECT
    S.intSalutationID,
    S.intText1_tx_key,
    S.intText2_tx_key,
    S.intText3_tx_key,
    S.intCompanyID,
    S.dbStatus,
    S.intCreatedBy,
    S.dtmCreatedDate,
    S.intUpdatedBy,
    S.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName,
    MAX(CASE WHEN TD.intTxtID = S.intText1_tx_key AND L.strLangCode LIKE 'de%' THEN TD.strText END) AS strSalutation_de,
    MAX(CASE WHEN TD.intTxtID = S.intText1_tx_key AND L.strLangCode LIKE 'fr%' THEN TD.strText END) AS strSalutation_fr,
    MAX(CASE WHEN TD.intTxtID = S.intText1_tx_key AND L.strLangCode LIKE 'it%' THEN TD.strText END) AS strSalutation_it,
    MAX(CASE WHEN TD.intTxtID = S.intText1_tx_key AND L.strLangCode LIKE 'en%' THEN TD.strText END) AS strSalutation_en,
    MAX(CASE WHEN TD.intTxtID = S.intText2_tx_key AND L.strLangCode LIKE 'de%' THEN TD.strText END) AS strLetterSalutation_de,
    MAX(CASE WHEN TD.intTxtID = S.intText2_tx_key AND L.strLangCode LIKE 'fr%' THEN TD.strText END) AS strLetterSalutation_fr,
    MAX(CASE WHEN TD.intTxtID = S.intText2_tx_key AND L.strLangCode LIKE 'it%' THEN TD.strText END) AS strLetterSalutation_it,
    MAX(CASE WHEN TD.intTxtID = S.intText2_tx_key AND L.strLangCode LIKE 'en%' THEN TD.strText END) AS strLetterSalutation_en,
    COUNT(CASE WHEN TD.intTxtID = S.intText1_tx_key THEN 1 END) AS intSalutationTextRows,
    COUNT(CASE WHEN TD.intTxtID = S.intText2_tx_key THEN 1 END) AS intLetterSalutationTextRows
FROM tblAddrSalutation S
LEFT JOIN tblUser UC
    ON UC.intUserID = S.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = S.intUpdatedBy
LEFT JOIN tblTextDetail TD
    ON TD.intTxtID > 0
    AND TD.intTxtID IN (S.intText1_tx_key, S.intText2_tx_key)
LEFT JOIN xst_Language L
    ON L.intLanguageID = TD.intLanguageID
GROUP BY
    S.intSalutationID,
    S.intText1_tx_key,
    S.intText2_tx_key,
    S.intText3_tx_key,
    S.intCompanyID,
    S.dbStatus,
    S.intCreatedBy,
    S.dtmCreatedDate,
    S.intUpdatedBy,
    S.dtmUpdatedDate,
    UC.strUserName,
    UU.strUserName
ORDER BY S.intSalutationID;
