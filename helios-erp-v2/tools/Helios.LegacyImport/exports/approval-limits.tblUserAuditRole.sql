-- Export fuer die Datenuebernahme «approval-limits» (Maske «Benutzerautorisierung»).
-- Quelle: XS_ERP_V250_Welti, Tabelle tblUserAuditRole (8 Zeilen). Nur lesend ausfuehren.
-- Ergebnis als <Export-Ordner>/tblUserAuditRole.json speichern (Array flacher Objekte).
-- Alle Zeilen aller Firmen, auch dbStatus = 'D': die Uebernahme zaehlt sie im Bericht als
-- uebersprungen. Die Tabelle enthaelt keine Passwoerter und keine Bilder; strDescription ist
-- eine freie Beschreibung der Zeile.
SELECT
    UAR.intUserAuditRoleID,
    UAR.intSchemaTableID,
    UAR.strDescription,
    UAR.intUserID,
    UAR.decAmount,
    UAR.intCompDepID,
    UAR.intCompanyID,
    UAR.dbStatus,
    UAR.intCreatedBy,
    UAR.dtmCreatedDate,
    UAR.intUpdatedBy,
    UAR.dtmUpdatedDate
FROM dbo.tblUserAuditRole AS UAR
ORDER BY UAR.intUserAuditRoleID
