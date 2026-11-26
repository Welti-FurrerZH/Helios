-- Export für «Helios.LegacyImport customer-groups»: Kundengruppen aus tblCustomerGroup.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblCustomerGroup.json speichern (Liste flacher Objekte).
--
-- intType wird unverändert als Nummer übernommen. Welcher Typ aus tblTypeMaster gemeint ist, ist
-- offen (die Maske lädt die Typ-Gruppe 1, die es nicht gibt); der Bericht der Übernahme nennt jede
-- gespeicherte Nummer mit der Anzahl Zeilen.
-- intCompDepID verweist auf tblCompanyDepartment; die Übernahme ordnet ihn dem Bereich des neuen
-- Systems zu (vorher den Befehl «departments» ausführen).
-- Der Name liegt im Altsystem als mehrsprachiger Text in tblTextDetail (intText1_tx_Key).
-- Geliefert wird der Text je Sprache (1 = en-US, 2 = de-DE, 3 = fr-FR, 4 = it-IT) und der Text in
-- der Standardsprache der Firma; die Übernahme wählt daraus wie udf_SYST_GetOneText mit
-- Arbeitssprache Deutsch. Gibt es zu einer Sprache mehrere Zeilen, zählt die jüngste.
-- Gelöschte Gruppen (dbStatus = 'D') sind enthalten; sie werden als gelöscht übernommen.
SELECT
    g.intCustomerGroupID,
    g.intType,
    g.intText1_tx_Key,
    textDe.strText AS strTextDe,
    textDefault.strText AS strTextDefault,
    textEn.strText AS strTextEn,
    textFr.strText AS strTextFr,
    textIt.strText AS strTextIt,
    g.strGroupGrade,
    g.intCompDepID,
    g.intCompanyID,
    g.dbStatus,
    g.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    g.dtmCreatedDate,
    g.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    g.dtmUpdatedDate
FROM tblCustomerGroup AS g
LEFT JOIN tblCompany AS company ON company.intCompanyID = g.intCompanyID
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = g.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = g.intUpdatedBy
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE g.intText1_tx_Key > 0 AND t.intTxtID = g.intText1_tx_Key AND t.intLanguageID = 2
    ORDER BY t.intTxtDID DESC
) AS textDe
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE g.intText1_tx_Key > 0 AND t.intTxtID = g.intText1_tx_Key AND t.intLanguageID = company.intLanguageID
    ORDER BY t.intTxtDID DESC
) AS textDefault
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE g.intText1_tx_Key > 0 AND t.intTxtID = g.intText1_tx_Key AND t.intLanguageID = 1
    ORDER BY t.intTxtDID DESC
) AS textEn
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE g.intText1_tx_Key > 0 AND t.intTxtID = g.intText1_tx_Key AND t.intLanguageID = 3
    ORDER BY t.intTxtDID DESC
) AS textFr
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE g.intText1_tx_Key > 0 AND t.intTxtID = g.intText1_tx_Key AND t.intLanguageID = 4
    ORDER BY t.intTxtDID DESC
) AS textIt
ORDER BY g.intCustomerGroupID;
