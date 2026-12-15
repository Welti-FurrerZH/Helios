-- Export für «Helios.LegacyImport wms-clients» (Entwurf WMS-Kern 7.2): die Texte der Lagerkunden
-- (intText1_tx_key bis intText6_tx_key aus tblCompanyDepartment) in allen Sprachen (1 en, 2 de, 3 fr, 4 it).
-- Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-clients; Ergebnis als
-- <Export-Ordner>/WMS_tblTextDetail.json. Gibt es zu einer Sprache mehrere Zeilen, zählt die jüngste (grösste
-- intTxtDID); die Übernahme wählt sie.
SELECT
    DB_NAME() AS strSourceDb,
    T.intTxtDID,
    T.intTxtID,
    T.intLanguageID,
    T.strText
FROM dbo.tblTextDetail AS T
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
    AND T.intTxtID IN (
        SELECT K.k
        FROM dbo.tblCompanyDepartment AS D
        CROSS APPLY (VALUES (D.intText1_tx_key), (D.intText2_tx_key), (D.intText3_tx_key), (D.intText4_tx_key), (D.intText5_tx_key), (D.intText6_tx_key)) AS K(k)
        WHERE K.k > 0)
ORDER BY T.intTxtID, T.intLanguageID, T.intTxtDID;
