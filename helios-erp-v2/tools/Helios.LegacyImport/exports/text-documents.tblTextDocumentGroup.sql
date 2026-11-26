-- Export für die Datenübernahme «Dokumente» (Helios.LegacyImport text-documents).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblTextDocumentGroup.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Gruppe, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt
-- die Firma des Mandanten. Der Name der Gruppe (strDescription) ist ein einfacher Text, kein
-- Textschlüssel je Sprache.
SELECT
    G.intTextDocGroupID,
    G.intSort,
    G.strDescription,
    G.intCompDepID,
    G.intCompanyID,
    G.dbStatus,
    G.intCreatedBy,
    G.dtmCreatedDate,
    G.intUpdatedBy,
    G.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM tblTextDocumentGroup G
LEFT JOIN tblUser UC
    ON UC.intUserID = G.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = G.intUpdatedBy
ORDER BY G.intTextDocGroupID;
