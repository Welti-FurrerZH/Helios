-- Export fuer die Datenuebernahme «replacements» (Maske «Benutzer Stellvertreter / Gruppenleiter»).
-- Quelle: XS_ERP_V250_Welti, Tabelle tblUserReplacement (729 Zeilen). Nur lesend ausfuehren.
-- Ergebnis als <Export-Ordner>/tblUserReplacement.json speichern (Array flacher Objekte).
-- Alle Zeilen, auch dbStatus = 'D': die Uebernahme zaehlt sie im Bericht als uebersprungen.
-- Die Tabelle enthaelt keine Namen und keine Passwoerter, nur Schluessel und Zeitstempel.
SELECT
    UR.intUserReplacementID,
    UR.intUserID,
    UR.intReplacementUserID,
    UR.dbStatus,
    UR.intCreatedBy,
    UR.dtmCreatedDate,
    UR.intUpdatedBy,
    UR.dtmUpdatedDate
FROM dbo.tblUserReplacement AS UR
ORDER BY UR.intUserReplacementID
