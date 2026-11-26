-- Export für «Helios.LegacyImport items»: Artikel aus tblItem.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblItem.json speichern (Liste flacher Objekte).
--
-- Bezeichnung (intText1_tx_key) und Beschreibung (intText2_tx_key) liegen im Altsystem als
-- mehrsprachige Texte in tblTextDetail. Geliefert wird der Text je Sprache (1 = en-US, 2 = de-DE,
-- 3 = fr-FR, 4 = it-IT) und der Text in der Standardsprache der Firma. Für Deutsch wählt die
-- Übernahme daraus wie udf_SYST_GetOneText mit Arbeitssprache Deutsch; die Texte in Englisch,
-- Französisch und Italienisch übernimmt sie in die Felder der jeweiligen Sprache, wo sie vom
-- deutschen abweichen (Entscheid C-025). Gibt es zu einer Sprache mehrere Zeilen, zählt die jüngste.
-- Der Hersteller wird als Name geliefert (tblItemManufacturer.strCompany): Im neuen System ist er
-- ein Textfeld des Artikels.
-- Verweise (Gruppe, Kategorie, Buchungskonten, MwSt., Funktionen, Bereich) werden als Schlüssel des
-- Altsystems geliefert; die Übernahme löst sie über die bereits übernommenen Stammdaten auf.
-- Die Bestandsspalten (decQtyTotal, decQtyAtCustomer, decQtyReserved) und die im Altsystem nie
-- gepflegten Spalten sind enthalten, damit die Übernahme melden kann, wo sie Werte tragen.
-- Gelöschte Artikel (dbStatus = 'D') sind enthalten; sie werden als gelöscht übernommen.
SELECT
    i.intItemID,
    i.intItemGrpID,
    i.intItemCatID,
    i.strItemNo,
    i.strItemNo1,
    i.strItemNo2,
    i.strItemNo3,
    i.strItemNo4,
    i.intText1_tx_key,
    nameDe.strText AS strNameDe,
    nameDefault.strText AS strNameDefault,
    nameEn.strText AS strNameEn,
    nameFr.strText AS strNameFr,
    nameIt.strText AS strNameIt,
    i.intText2_tx_key,
    textDe.strText AS strTextDe,
    textDefault.strText AS strTextDefault,
    textEn.strText AS strTextEn,
    textFr.strText AS strTextFr,
    textIt.strText AS strTextIt,
    i.intUnit,
    i.intManufacturerID,
    manufacturer.strCompany AS strManufacturerName,
    i.intSupplierID,
    i.intModelID,
    i.decPurchasePrice,
    i.decValuePrice,
    i.decVolume,
    i.decWeight,
    i.decMinQty,
    i.decOrderPoint,
    i.decLotQty,
    i.decOptiOrderQty,
    i.decMaxOrderMinQty,
    i.decQtyTotal,
    i.decQtyAtCustomer,
    i.decQtyReserved,
    i.decQtyBackOrder,
    i.decQtyOnPalette,
    i.intReplacementTime,
    i.intLedgerID1,
    i.intLedgerID2,
    i.intVATID1,
    i.intVATID2,
    i.IsMultiQty,
    i.IsDiscountAllowed,
    i.IsDummyItem,
    i.IsSerialNo,
    i.intFunctionID1,
    i.intFunctionID2,
    i.IsActive,
    i.IsCalculateFlat,
    i.IsWarehouseBox,
    i.intCompDepID,
    i.intCompanyID,
    i.dbStatus,
    i.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    i.dtmCreatedDate,
    i.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    i.dtmUpdatedDate
FROM tblItem AS i
LEFT JOIN tblCompany AS company ON company.intCompanyID = i.intCompanyID
LEFT JOIN tblItemManufacturer AS manufacturer ON manufacturer.intManufacturerID = i.intManufacturerID
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = i.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = i.intUpdatedBy
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE i.intText1_tx_key > 0 AND t.intTxtID = i.intText1_tx_key AND t.intLanguageID = 2
    ORDER BY t.intTxtDID DESC
) AS nameDe
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE i.intText1_tx_key > 0 AND t.intTxtID = i.intText1_tx_key AND t.intLanguageID = company.intLanguageID
    ORDER BY t.intTxtDID DESC
) AS nameDefault
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE i.intText1_tx_key > 0 AND t.intTxtID = i.intText1_tx_key AND t.intLanguageID = 1
    ORDER BY t.intTxtDID DESC
) AS nameEn
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE i.intText1_tx_key > 0 AND t.intTxtID = i.intText1_tx_key AND t.intLanguageID = 3
    ORDER BY t.intTxtDID DESC
) AS nameFr
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE i.intText1_tx_key > 0 AND t.intTxtID = i.intText1_tx_key AND t.intLanguageID = 4
    ORDER BY t.intTxtDID DESC
) AS nameIt
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE i.intText2_tx_key > 0 AND t.intTxtID = i.intText2_tx_key AND t.intLanguageID = 2
    ORDER BY t.intTxtDID DESC
) AS textDe
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE i.intText2_tx_key > 0 AND t.intTxtID = i.intText2_tx_key AND t.intLanguageID = company.intLanguageID
    ORDER BY t.intTxtDID DESC
) AS textDefault
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE i.intText2_tx_key > 0 AND t.intTxtID = i.intText2_tx_key AND t.intLanguageID = 1
    ORDER BY t.intTxtDID DESC
) AS textEn
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE i.intText2_tx_key > 0 AND t.intTxtID = i.intText2_tx_key AND t.intLanguageID = 3
    ORDER BY t.intTxtDID DESC
) AS textFr
OUTER APPLY (
    SELECT TOP 1 t.strText
    FROM tblTextDetail AS t
    WHERE i.intText2_tx_key > 0 AND t.intTxtID = i.intText2_tx_key AND t.intLanguageID = 4
    ORDER BY t.intTxtDID DESC
) AS textIt
ORDER BY i.intItemID;
