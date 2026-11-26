-- Export für die Datenübernahme «Adressen Filterbegriffe» (Helios.LegacyImport filter-terms).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblTextFilterGroup.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Gruppe, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme wählt
-- die Firma des Mandanten. Die Id der Gruppe wird im neuen System ihre feste Nummer: Die Maske
-- «Adresse» bezieht sich auf die Gruppen 1 («Kategorie») und 2 («Branche»).
SELECT
    g.intTextFilterGroupID,
    g.strText,
    g.intCompanyID,
    g.dbStatus,
    g.intCreatedBy,
    g.dtmCreatedDate,
    g.intUpdatedBy,
    g.dtmUpdatedDate,
    cu.strUserName AS strCreatedByName,
    uu.strUserName AS strUpdatedByName
FROM tblTextFilterGroup AS g
LEFT JOIN tblUser AS cu ON cu.intUserID = g.intCreatedBy
LEFT JOIN tblUser AS uu ON uu.intUserID = g.intUpdatedBy
ORDER BY g.intTextFilterGroupID;
