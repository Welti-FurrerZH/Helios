-- Export für die Datenübernahme «Vertrag» (Helios.LegacyImport contracts).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblContractDetail.json speichern.
--
-- Eine Zeile je Textblock, auch gelöschte (dbStatus = 'D') und aller Firmen. Titel und Text
-- liegen im Altsystem je Sprache in tblTextDetail (intText1_tx_key = Titel, intText2_tx_key =
-- Vertragstext, RTF); sie werden hier je Sprache als eigene Spalte geliefert, damit kein Export
-- der ganzen tblTextDetail nötig ist. Die Sprache wird über den Code in xst_Language bestimmt
-- (de-DE, fr-FR, it-IT, en-US), nicht über eine feste Id. Der Text wird unverändert geliefert;
-- die Umwandlung von RTF in reinen Text macht die Übernahme.
-- int...TextRows zählt die Textzeilen je Schlüssel: mehr als eine je Sprache heisst, dass das
-- Altsystem selbst nicht eindeutig ist (dann liefert MAX den alphabetisch letzten Text).
SELECT
    CD.intContractDetailID,
    CD.intContractID,
    CD.intSort,
    CD.intText1_tx_key,
    CD.intText2_tx_key,
    CD.intCompDepID,
    CD.intCompanyID,
    CD.dbStatus,
    CD.intCreatedBy,
    CD.dtmCreatedDate,
    CD.intUpdatedBy,
    CD.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName,
    MAX(CASE WHEN TD.intTxtID = CD.intText1_tx_key AND L.strLangCode LIKE 'de%' THEN TD.strText END) AS strTitle_de,
    MAX(CASE WHEN TD.intTxtID = CD.intText1_tx_key AND L.strLangCode LIKE 'fr%' THEN TD.strText END) AS strTitle_fr,
    MAX(CASE WHEN TD.intTxtID = CD.intText1_tx_key AND L.strLangCode LIKE 'it%' THEN TD.strText END) AS strTitle_it,
    MAX(CASE WHEN TD.intTxtID = CD.intText1_tx_key AND L.strLangCode LIKE 'en%' THEN TD.strText END) AS strTitle_en,
    MAX(CASE WHEN TD.intTxtID = CD.intText2_tx_key AND L.strLangCode LIKE 'de%' THEN TD.strText END) AS strText_de,
    MAX(CASE WHEN TD.intTxtID = CD.intText2_tx_key AND L.strLangCode LIKE 'fr%' THEN TD.strText END) AS strText_fr,
    MAX(CASE WHEN TD.intTxtID = CD.intText2_tx_key AND L.strLangCode LIKE 'it%' THEN TD.strText END) AS strText_it,
    MAX(CASE WHEN TD.intTxtID = CD.intText2_tx_key AND L.strLangCode LIKE 'en%' THEN TD.strText END) AS strText_en,
    COUNT(CASE WHEN TD.intTxtID = CD.intText1_tx_key THEN 1 END) AS intTitleTextRows,
    COUNT(CASE WHEN TD.intTxtID = CD.intText2_tx_key THEN 1 END) AS intTextTextRows
FROM tblContractDetail CD
LEFT JOIN tblUser UC
    ON UC.intUserID = CD.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = CD.intUpdatedBy
LEFT JOIN tblTextDetail TD
    ON TD.intTxtID > 0
    AND TD.intTxtID IN (CD.intText1_tx_key, CD.intText2_tx_key)
LEFT JOIN xst_Language L
    ON L.intLanguageID = TD.intLanguageID
GROUP BY
    CD.intContractDetailID,
    CD.intContractID,
    CD.intSort,
    CD.intText1_tx_key,
    CD.intText2_tx_key,
    CD.intCompDepID,
    CD.intCompanyID,
    CD.dbStatus,
    CD.intCreatedBy,
    CD.dtmCreatedDate,
    CD.intUpdatedBy,
    CD.dtmUpdatedDate,
    UC.strUserName,
    UU.strUserName
ORDER BY CD.intContractDetailID;
