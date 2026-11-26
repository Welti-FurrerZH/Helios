-- Export für die Datenübernahme «Textblock» (Helios.LegacyImport text-blocks).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblTextBlockGroup.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Gruppe, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt
-- die Firma des Mandanten. Der Name liegt im Altsystem je Sprache in tblTextDetail
-- (intText1_tx_key); er wird hier je Sprache als eigene Spalte geliefert. Die Sprache wird über
-- den Code in xst_Language bestimmt (de-DE, fr-FR, it-IT, en-US), nicht über eine feste Id.
-- Je Sprache gilt der nicht gelöschte Text, ersatzweise ein gelöschter (usp_SYST_GetTextBlockGroup
-- achtet nicht auf dbStatus des Textes). intNameTextRows zählt die Textzeilen des Schlüssels: mehr
-- als eine je Sprache heisst, dass das Altsystem selbst nicht eindeutig ist (dann liefert MAX den
-- alphabetisch letzten Text).
SELECT
    G.intTextBlockGroupID,
    G.intSort,
    G.intText1_tx_key,
    G.intCompDepID,
    G.intCompanyID,
    G.dbStatus,
    G.intCreatedBy,
    G.dtmCreatedDate,
    G.intUpdatedBy,
    G.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName,
    COALESCE(
        MAX(CASE WHEN L.strLangCode LIKE 'de%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN L.strLangCode LIKE 'de%' THEN TD.strText END)) AS strName_de,
    COALESCE(
        MAX(CASE WHEN L.strLangCode LIKE 'fr%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN L.strLangCode LIKE 'fr%' THEN TD.strText END)) AS strName_fr,
    COALESCE(
        MAX(CASE WHEN L.strLangCode LIKE 'it%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN L.strLangCode LIKE 'it%' THEN TD.strText END)) AS strName_it,
    COALESCE(
        MAX(CASE WHEN L.strLangCode LIKE 'en%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN L.strLangCode LIKE 'en%' THEN TD.strText END)) AS strName_en,
    COUNT(TD.intTxtDID) AS intNameTextRows
FROM tblTextBlockGroup G
LEFT JOIN tblUser UC
    ON UC.intUserID = G.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = G.intUpdatedBy
LEFT JOIN tblTextDetail TD
    ON G.intText1_tx_key > 0
    AND TD.intTxtID = G.intText1_tx_key
LEFT JOIN xst_Language L
    ON L.intLanguageID = TD.intLanguageID
GROUP BY
    G.intTextBlockGroupID,
    G.intSort,
    G.intText1_tx_key,
    G.intCompDepID,
    G.intCompanyID,
    G.dbStatus,
    G.intCreatedBy,
    G.dtmCreatedDate,
    G.intUpdatedBy,
    G.dtmUpdatedDate,
    UC.strUserName,
    UU.strUserName
ORDER BY G.intTextBlockGroupID;
