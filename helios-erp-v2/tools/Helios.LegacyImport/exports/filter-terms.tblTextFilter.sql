-- Export für die Datenübernahme «Adressen Filterbegriffe» (Helios.LegacyImport filter-terms).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblTextFilter.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Filterbegriff, auch gelöschte (dbStatus = 'D') und aller Firmen; die Übernahme
-- wählt die Firma des Mandanten. Gelöschte Begriffe gehören dazu, weil Adressen weiterhin auf sie
-- verweisen (tblAddress.strCategory und strLineOfBusiness in der Form ;12;34;) und
-- usp_ADDR_GetAddress ihren Text ohne Rücksicht auf dbStatus anzeigt.
SELECT
    f.intTextFilterID,
    f.intTextFilterGroupID,
    f.strText,
    f.intCompanyID,
    f.dbStatus,
    f.intCreatedBy,
    f.dtmCreatedDate,
    f.intUpdatedBy,
    f.dtmUpdatedDate,
    cu.strUserName AS strCreatedByName,
    uu.strUserName AS strUpdatedByName
FROM tblTextFilter AS f
LEFT JOIN tblUser AS cu ON cu.intUserID = f.intCreatedBy
LEFT JOIN tblUser AS uu ON uu.intUserID = f.intUpdatedBy
ORDER BY f.intTextFilterID;
