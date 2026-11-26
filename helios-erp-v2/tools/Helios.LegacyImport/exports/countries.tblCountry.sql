-- Export für die Datenübernahme «Länder» (Helios.LegacyImport countries).
-- Nur lesend. Ergebnis als <Export-Ordner>/tblCountry.json speichern.
--
-- Eine Zeile je Land, auch gelöschte (dbStatus = 'D'). tblCountry hat keine Firmenspalte und
-- keine Textschlüssel: Die Länder gelten für die ganze Datenbank, der Name ist einsprachig.
-- strCurrency und strCurrencySymbol werden nicht exportiert: Keine Prozedur und keine Maske
-- liest sie, und die Währungen haben eigene Stammdaten.
SELECT
    C.intCountryID,
    C.strCountryName,
    C.strISOCode,
    C.strISOCode2,
    C.strAddrCode,
    C.intISONo,
    C.strCountryCode,
    C.dbStatus,
    C.intCreatedBy,
    C.dtmCreatedDate,
    C.intUpdatedBy,
    C.dtmUpdatedDate,
    UC.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM tblCountry C
LEFT JOIN tblUser UC
    ON UC.intUserID = C.intCreatedBy
LEFT JOIN tblUser UU
    ON UU.intUserID = C.intUpdatedBy
ORDER BY C.intCountryID;
