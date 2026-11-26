-- Export für «Helios.LegacyImport employees»: Absenzen der Mitarbeiter aus tblEmployeeLeaveDetail.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblEmployeeLeaveDetail.json speichern (Liste flacher Objekte).
--
-- intEmployeeLeave (Grund der Absenz, Typ 1024: z. B. Ferien, Militär, Krankheit, Unfall) enthält
-- Angaben zur Gesundheit: Im neuen System sehen und ändern ihn nur Administratoren. Die Übernahme
-- trägt ihn auch bei bereits übernommenen Absenzen nach; ihr Bericht nennt dazu nur Anzahlen.
-- Nicht exportiert wird IsMobaFlag (Kennung der mobilen Erfassung).
-- dtmTimeFrom und dtmTimeTo tragen nur eine Uhrzeit; die Übernahme liest den Zeitanteil.
-- Gelöschte Zeilen (dbStatus = 'D') sind enthalten; sie werden als gelöscht übernommen.
SELECT
    d.intEmpLeaveID,
    d.intEmployeeID,
    d.intEmployeeLeave,
    d.dtmLeaveDate,
    d.dtmTimeFrom,
    d.dtmTimeTo,
    d.intCompanyID,
    d.dbStatus,
    d.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    d.dtmCreatedDate,
    d.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    d.dtmUpdatedDate
FROM tblEmployeeLeaveDetail AS d
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = d.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = d.intUpdatedBy
ORDER BY d.intEmpLeaveID;
