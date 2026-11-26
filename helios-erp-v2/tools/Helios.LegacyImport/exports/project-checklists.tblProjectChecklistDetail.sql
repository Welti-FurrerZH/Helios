-- Export für die Datenübernahme «Projektcheckliste» (Helios.LegacyImport project-checklists): Punkte aus tblProjectChecklistDetail.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblProjectChecklistDetail.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Punkt, auch gelöschte (dbStatus = 'D') und aller Firmen. Gelöschte Punkte werden
-- gebraucht: Schritte bestehender Dossiers (tblProjectDetailStep.intChecklistDID) verweisen darauf.
-- intChecklistStepName ist trotz des Namens die Bezeichnung des Punktes (nvarchar).
-- intOrderStatus: Wert des Typs 1092 (tblTypeMaster). intContextType / intContextType2: Nummern
-- aus xst_ContextTypeMapping (Anwendung / Referenz; 10 = Offerte, 15 = Auftrag).
-- intTextDocumentID verweist auf tblTextDocument (Word-Vorlage des Punktes).
SELECT
    D.intChecklistDID,
    D.intChecklistID,
    D.intChecklistStepName,
    D.intSort,
    D.IsUserInput,
    D.IsRequired,
    D.IsMultipleUse,
    D.intOrderStatus,
    D.intContextType,
    D.intContextType2,
    D.intTextDocumentID,
    D.intCompanyID,
    D.dbStatus,
    D.intCreatedBy,
    D.dtmCreatedDate,
    D.intUpdatedBy,
    D.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM tblProjectChecklistDetail D
LEFT JOIN tblUser UC
    ON UC.intUserID = D.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = D.intUpdatedBy
ORDER BY D.intChecklistDID;
