-- Export für die Datenübernahme «Dokumente» (Helios.LegacyImport text-documents).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblTextDocument.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Dokument, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt
-- die Firma des Mandanten. Ein Dokument ist der Verweis auf eine Word-Vorlage: Beschreibung,
-- Teilpfad unter dem Vorlagenpfad des Bereichs, Dateiname und Papierschächte. Die Vorlagendatei
-- selbst wird nicht geliefert.
-- Die Sprache wird als Id und als Code aus xst_Language geliefert (de-DE, fr-FR, it-IT, en-US);
-- die Übernahme richtet sich nach dem Code, nicht nach einer festen Id. intLanguageID = 0 heisst
-- «keine Sprache».
-- tblTextDocument.intCompDepID wird nicht geliefert: Die Maske zeigt und ändert nur den Bereich
-- der Gruppe, und usp_SYST_GetTextDocument beachtet den Bereich des Dokuments nicht.
SELECT
    D.intTextDocumentID,
    D.intTextDocGroupID,
    D.intLanguageID,
    L.strLangCode,
    D.intSort,
    D.strDescription,
    D.strPath,
    D.strPathPart,
    D.strFilename,
    D.strFirstPageTray,
    D.strOtherPagesTray,
    D.intCompanyID,
    D.dbStatus,
    D.intCreatedBy,
    D.dtmCreatedDate,
    D.intUpdatedBy,
    D.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM tblTextDocument D
LEFT JOIN xst_Language L
    ON L.intLanguageID = D.intLanguageID
LEFT JOIN tblUser UC
    ON UC.intUserID = D.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = D.intUpdatedBy
ORDER BY D.intTextDocumentID;
