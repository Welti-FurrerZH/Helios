-- Export für «Helios.LegacyImport portal-settings» (Entwurf «Kundenportal» 7.2): Text 6 der Lagerkunden («Text für
-- E-Mail Bestätigung») in allen Sprachen aus tblTextDetail. Übernommen wird Deutsch (Sprache 2); andere Sprachen nennt
-- der Bericht. Gibt es zu einer Sprache mehrere Zeilen, zählt die jüngste (grösste intTxtDID). tblTextDetail hat
-- 222'013 Zeilen; die Abfrage liest nur die Texte der höchstens 11 Lagerkunden. Nur lesend. Aufruf nur mit
-- --db XS_WMS_DATA_Welti --only portal-settings; Ergebnis als <Export-Ordner>/WMS_PortalClientTexts.json.
SELECT
    DB_NAME() AS strSourceDb,
    TD.intTxtDID,
    TD.intTxtID,
    TD.intLanguageID,
    TD.strText,
    TD.dbStatus
FROM dbo.tblTextDetail AS TD
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
    AND TD.intTxtID IN (
        SELECT CD.intText6_tx_key
        FROM dbo.tblCompanyDepartment AS CD
        WHERE CD.intText6_tx_key > 0)
ORDER BY TD.intTxtID, TD.intLanguageID, TD.intTxtDID;
