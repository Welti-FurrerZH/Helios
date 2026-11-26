-- Export für «Helios.LegacyImport employees»: Angaben zur Person aus tblEmployeeAddress.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblEmployeeAddress.json speichern (Liste flacher Objekte).
--
-- Exportiert werden nur Personen, auf die ein Mitarbeiter (tblEmployee.intEmpAddrID) verweist, und
-- nur die Felder, die die Maske «Mitarbeiter» führt.
-- intSaleryTyp (Lohnart: 1 = Monatslohn, 2 = Stundenlohn) und decHolidayBalance (Feriensaldo) sind
-- heikle Angaben: Im neuen System sehen und ändern sie nur Administratoren. Die Übernahme trägt sie
-- auch bei bereits übernommenen Mitarbeitern nach; ihr Bericht nennt dazu nur Anzahlen.
-- Nicht exportiert wird strWeb: Die Maske zeigt es nicht.
-- strLangCode ist der Sprachcode aus xst_Language (de-DE, fr-FR, it-IT, en-US); die Übernahme
-- nimmt die ersten zwei Zeichen.
-- strRemarks ist formatierter Text (RTF); die Übernahme wandelt ihn in reinen Text.
SELECT
    a.intEmpAddrID,
    a.intAbacusID,
    a.strBatchID,
    a.intSalutationID,
    a.intLanguageID,
    L.strLangCode,
    a.strShortName,
    a.strName,
    a.strFirstName,
    a.strTitle,
    a.strAddress1,
    a.strAddress2,
    a.strAddress3,
    a.strAddress4,
    a.strAddress5,
    a.intCountryID,
    a.strZip,
    a.strCity,
    a.strPhone1,
    a.strPhone2,
    a.strFax,
    a.strMobile,
    a.strEMail,
    a.strRemarks,
    a.dtmDateOfBirth,
    a.dtmDateOfJoining,
    a.dtmDateOfLeaving,
    a.intSaleryTyp,
    a.decHolidayBalance,
    a.strDesignation,
    a.intCompanyID,
    a.dbStatus
FROM tblEmployeeAddress AS a
LEFT JOIN xst_Language AS L ON L.intLanguageID = a.intLanguageID
WHERE EXISTS (SELECT 1 FROM tblEmployee AS e WHERE e.intEmpAddrID = a.intEmpAddrID)
ORDER BY a.intEmpAddrID;
