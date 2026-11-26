-- Export für «Helios.LegacyImport item-prices»: Artikelpreise aus tblItemPriceDetail.
-- Nur lesend. Ergebnis als <Export-Ordner>/tblItemPriceDetail.json speichern (Liste flacher Objekte).
--
-- Jede Zeile ist der Preis eines Artikels (intItemID) in einer Gültigkeitsperiode einer Preisliste
-- (intPriceID zeigt auf die Kindzeile in tblItemPrice). Der Preis gilt in Hauswährung je Einheit.
-- Periode und Artikel werden als Schlüssel des Altsystems geliefert; die Übernahme löst sie über
-- die Perioden desselben Laufs und die bereits übernommenen Artikel auf.
-- intCompDepID und intCompanyID der Preiszeile sind enthalten, werden aber nicht ausgewertet: Der
-- Preis folgt seiner Periode (wie usp_ITEM_GetItemPriceDetail, das beide Spalten nicht beachtet).
-- Gelöschte Zeilen (dbStatus = 'D') sind enthalten; sie werden als gelöscht übernommen.
SELECT
    d.intPriceDID,
    d.intPriceID,
    d.intItemID,
    d.decPrice,
    d.intCompDepID,
    d.intCompanyID,
    d.dbStatus,
    d.intCreatedBy,
    createdBy.strUserName AS strCreatedByName,
    d.dtmCreatedDate,
    d.intUpdatedBy,
    updatedBy.strUserName AS strUpdatedByName,
    d.dtmUpdatedDate
FROM tblItemPriceDetail AS d
LEFT JOIN tblUser AS createdBy ON createdBy.intUserID = d.intCreatedBy
LEFT JOIN tblUser AS updatedBy ON updatedBy.intUserID = d.intUpdatedBy
ORDER BY d.intPriceDID;
