-- Export für die Datenübernahme «Projektcheckliste» (Helios.LegacyImport project-checklists): Checklisten aus tblProjectChecklist.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblProjectChecklist.json speichern (Liste flacher Objekte).
--
-- Eine Zeile je Checkliste, auch gelöschte (dbStatus = 'D') und aller Firmen.
-- IsProject: 1 = Checkliste des Dossiers selbst (tblProject.intChecklistID), sonst eine für
-- Offerte oder Auftrag (tblProjectDetail.intChecklistID).
-- IsSerialInvoice / IsPreliminaryPayment steuern die Serienrechnung (usp_INVOv4_InitNewInvoiceSeries).
-- intCompDepID / intCompDepBraID verweisen auf tblCompanyDepartment / tblCompanyDepartmentBranch;
-- die Übernahme ordnet sie dem Bereich und der Sparte des neuen Systems zu (vorher den Befehl
-- «departments» ausführen).
SELECT
    C.intChecklistID,
    C.strChecklistName,
    C.IsProject,
    C.IsSerialInvoice,
    C.IsPreliminaryPayment,
    C.intCompDepID,
    C.intCompDepBraID,
    C.intCompanyID,
    C.dbStatus,
    C.intCreatedBy,
    C.dtmCreatedDate,
    C.intUpdatedBy,
    C.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM tblProjectChecklist C
LEFT JOIN tblUser UC
    ON UC.intUserID = C.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = C.intUpdatedBy
ORDER BY C.intChecklistID;
