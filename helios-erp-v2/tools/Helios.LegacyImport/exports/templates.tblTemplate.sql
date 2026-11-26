-- Export für die Datenübernahme «Druckvorlage» (Helios.LegacyImport templates).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblTemplate.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Druckvorlage, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme
-- wählt die Firma des Mandanten.
--
-- Die vier Texte der Vorlage liegen im Altsystem je Sprache in tblTextDetail
-- (intText1_tx_key = «Word Vorlage», intText2_tx_key = «Werbetext», intText3_tx_key =
-- «Fusstext Logos», intText4_tx_key = «Grussformel», alle RTF). Sie werden hier je Sprache als
-- eigene Spalte geliefert, damit tblTextDetail (mehrere Millionen Zeilen) nicht exportiert werden
-- muss. Die Sprache wird über den Code in xst_Language bestimmt (de-DE, fr-FR, it-IT, en-US),
-- nicht über eine feste Id. Je Sprache gilt der nicht gelöschte Text, ersatzweise ein gelöschter.
-- Der Text wird unverändert geliefert; die Umwandlung von RTF in reinen Text macht die Übernahme.
-- int...TextRows zählt die Textzeilen je Schlüssel: mehr als eine je Sprache heisst, dass das
-- Altsystem selbst nicht eindeutig ist (dann liefert MAX den alphabetisch letzten Text).
--
-- strSchemaTableName / strSchemaContextName: Name der «Anwendung» aus xst_SchemaTable; daran
-- erkennt die Übernahme die Verwendung (Offerte, Auftrag, Rechnung).
-- strDocumentFilename: Dateiname der Berichtsdatei aus dem verknüpften Dokument
-- (tblTextDocument.strFilename), wie ihn usp_COMM_LL_GetTemplate für den Druck liest.
-- Nicht geliefert: IsActive (keine Maske und keine Prozedur wertet es aus) und das Firmenlogo,
-- das usp_COMM_LL_GetTemplate aus tblCompany dazuliest (Bild, gehört zur Firma).
SELECT
    TP.intTemplateID,
    TP.intSchemaTableID,
    MAX(ST.strTableName) AS strSchemaTableName,
    MAX(ST.strContextName) AS strSchemaContextName,
    MAX(TP.strDescription) AS strDescription,
    TP.intContractID,
    TP.intContractDetailID,
    TP.intMailTextID,
    TP.intMailTextDetailID,
    TP.intTextDocumentID,
    MAX(DOC.strFilename) AS strDocumentFilename,
    TP.intText1_tx_key,
    TP.intText2_tx_key,
    TP.intText3_tx_key,
    TP.intText4_tx_key,
    TP.intCompDepID,
    TP.intCompanyID,
    TP.dbStatus,
    TP.intCreatedBy,
    TP.dtmCreatedDate,
    TP.intUpdatedBy,
    TP.dtmUpdatedDate,
    MAX(UC.strUserName) AS strCreatedByName,
    MAX(UU.strUserName) AS strUpdatedByName,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText1_tx_key AND L.strLangCode LIKE 'de%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText1_tx_key AND L.strLangCode LIKE 'de%' THEN TD.strText END)) AS strBody_de,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText1_tx_key AND L.strLangCode LIKE 'fr%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText1_tx_key AND L.strLangCode LIKE 'fr%' THEN TD.strText END)) AS strBody_fr,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText1_tx_key AND L.strLangCode LIKE 'it%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText1_tx_key AND L.strLangCode LIKE 'it%' THEN TD.strText END)) AS strBody_it,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText1_tx_key AND L.strLangCode LIKE 'en%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText1_tx_key AND L.strLangCode LIKE 'en%' THEN TD.strText END)) AS strBody_en,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText2_tx_key AND L.strLangCode LIKE 'de%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText2_tx_key AND L.strLangCode LIKE 'de%' THEN TD.strText END)) AS strAdvertisement_de,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText2_tx_key AND L.strLangCode LIKE 'fr%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText2_tx_key AND L.strLangCode LIKE 'fr%' THEN TD.strText END)) AS strAdvertisement_fr,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText2_tx_key AND L.strLangCode LIKE 'it%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText2_tx_key AND L.strLangCode LIKE 'it%' THEN TD.strText END)) AS strAdvertisement_it,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText2_tx_key AND L.strLangCode LIKE 'en%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText2_tx_key AND L.strLangCode LIKE 'en%' THEN TD.strText END)) AS strAdvertisement_en,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText3_tx_key AND L.strLangCode LIKE 'de%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText3_tx_key AND L.strLangCode LIKE 'de%' THEN TD.strText END)) AS strFooter_de,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText3_tx_key AND L.strLangCode LIKE 'fr%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText3_tx_key AND L.strLangCode LIKE 'fr%' THEN TD.strText END)) AS strFooter_fr,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText3_tx_key AND L.strLangCode LIKE 'it%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText3_tx_key AND L.strLangCode LIKE 'it%' THEN TD.strText END)) AS strFooter_it,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText3_tx_key AND L.strLangCode LIKE 'en%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText3_tx_key AND L.strLangCode LIKE 'en%' THEN TD.strText END)) AS strFooter_en,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText4_tx_key AND L.strLangCode LIKE 'de%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText4_tx_key AND L.strLangCode LIKE 'de%' THEN TD.strText END)) AS strClosing_de,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText4_tx_key AND L.strLangCode LIKE 'fr%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText4_tx_key AND L.strLangCode LIKE 'fr%' THEN TD.strText END)) AS strClosing_fr,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText4_tx_key AND L.strLangCode LIKE 'it%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText4_tx_key AND L.strLangCode LIKE 'it%' THEN TD.strText END)) AS strClosing_it,
    COALESCE(
        MAX(CASE WHEN TD.intTxtID = TP.intText4_tx_key AND L.strLangCode LIKE 'en%' AND ISNULL(TD.dbStatus, '') <> 'D' THEN TD.strText END),
        MAX(CASE WHEN TD.intTxtID = TP.intText4_tx_key AND L.strLangCode LIKE 'en%' THEN TD.strText END)) AS strClosing_en,
    COUNT(CASE WHEN TD.intTxtID = TP.intText1_tx_key THEN 1 END) AS intBodyTextRows,
    COUNT(CASE WHEN TD.intTxtID = TP.intText2_tx_key THEN 1 END) AS intAdvertisementTextRows,
    COUNT(CASE WHEN TD.intTxtID = TP.intText3_tx_key THEN 1 END) AS intFooterTextRows,
    COUNT(CASE WHEN TD.intTxtID = TP.intText4_tx_key THEN 1 END) AS intClosingTextRows
FROM tblTemplate TP
LEFT JOIN xst_SchemaTable ST
    ON ST.intSchemaTableID = TP.intSchemaTableID
LEFT JOIN tblTextDocument DOC
    ON DOC.intTextDocumentID = TP.intTextDocumentID
LEFT JOIN tblUser UC
    ON UC.intUserID = TP.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = TP.intUpdatedBy
LEFT JOIN tblTextDetail TD
    ON TD.intTxtID > 0
    AND TD.intTxtID IN (TP.intText1_tx_key, TP.intText2_tx_key, TP.intText3_tx_key, TP.intText4_tx_key)
LEFT JOIN xst_Language L
    ON L.intLanguageID = TD.intLanguageID
GROUP BY
    TP.intTemplateID,
    TP.intSchemaTableID,
    TP.intContractID,
    TP.intContractDetailID,
    TP.intMailTextID,
    TP.intMailTextDetailID,
    TP.intTextDocumentID,
    TP.intText1_tx_key,
    TP.intText2_tx_key,
    TP.intText3_tx_key,
    TP.intText4_tx_key,
    TP.intCompDepID,
    TP.intCompanyID,
    TP.dbStatus,
    TP.intCreatedBy,
    TP.dtmCreatedDate,
    TP.intUpdatedBy,
    TP.dtmUpdatedDate
ORDER BY TP.intTemplateID;
