-- Export für die Datenübernahme «Dossier» (Helios.LegacyImport dossier-steps): Schritte der Dossier-
-- und Auftrags-Checklisten aus tblProjectDetailStep. Nur lesend. Ergebnis als
-- <Export-Ordner>/tblProjectDetailStep.json speichern (Liste flacher Objekte).
--
-- Nur nicht gelöschte Schritte (rund 3,4 Mio. Zeilen insgesamt, 310 MB; Entwurf Dossier 7). Alle
-- Firmen; die Übernahme wählt die Firma des Mandanten. intProjectDID = 0 heisst Schritt der
-- Dossier-Checkliste, sonst Schritt der Auftrags-Checkliste dieser Verknüpfung (tblProjectDetail).
-- intChecklistDID ist der Punkt der Projektcheckliste (tblProjectChecklistDetail). intProjectDID2
-- (Bezugsdatensatz) wird nicht gebraucht, der Nachbau berechnet ihn (R-17).
--
-- Benutzer nur als alte Nummer (intCreatedBy, intUpdatedBy), ohne Namen: Die Übernahme setzt
-- «gekennzeichnet von» aus dem Anmeldenamen des bereits übernommenen Benutzers (Befehl «identity»)
-- und erkennt an den Prüfangaben «altsystem:<Nummer>», welche Schritte seit der Übernahme unberührt
-- sind. Das hält die Datei auch kleiner.
--
-- Sortierung: nach Dossier (intProjectID), dann intProjectStepID. Die Übernahme liest die Schritte
-- eines Dossiers zusammen und prüft die Sortierung; bitte unverändert lassen.
--
-- In Scheiben exportieren (empfohlen, die Datei wird sonst sehr gross): dieselbe Abfrage je Scheibe
-- mit der an WHERE angehängten Bedingung
--     AND ISNULL(S.intProjectID, 0) BETWEEN <von> AND <bis>
-- ausführen (erste Scheibe ab 0, die Bereiche dürfen sich nicht überschneiden und müssen zusammen
-- alle Dossiers abdecken) und als tblProjectDetailStep.1.json, tblProjectDetailStep.2.json usw. in
-- denselben Ordner legen. Geschnitten wird nach intProjectID, nicht nach intProjectStepID: Die Schritte
-- eines Dossiers müssen in derselben Datei stehen. Entweder die ganze Datei oder die Scheiben, nicht
-- beides. Die Übernahme bricht ab, bevor sie etwas speichert, wenn ein Dossier in zwei Scheiben steht.
SELECT
    S.intProjectStepID,
    ISNULL(S.intProjectID, 0) AS intProjectID,
    S.intProjectDID,
    S.intChecklistDID,
    S.IsDone,
    S.IsNotNeeded,
    S.intCompanyID,
    S.dbStatus,
    S.intCreatedBy,
    S.dtmCreatedDate,
    S.intUpdatedBy,
    S.dtmUpdatedDate
FROM dbo.tblProjectDetailStep AS S
WHERE ISNULL(S.dbStatus, '') <> 'D'
ORDER BY ISNULL(S.intProjectID, 0), S.intProjectStepID;
