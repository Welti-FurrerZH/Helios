-- Export für «Helios.LegacyImport wms-pictures» (Entwurf WMS-Kern 3.5, 7.2): Bilder der Artikel der
-- WMS-Datenbank (rund 1,2 GB; das Exportskript liefert picItem als Hex, die Datei wird rund 2,5 GB gross und
-- gestreamt gelesen). Nur lesend. Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-pictures; Ergebnis als
-- <Export-Ordner>/WMS_tblItemPicture.json. Gelöschte Zeilen sind enthalten (ohne Inhalt: die Übernahme legt
-- gelöschte Bilder nicht an). Sortiert nach Artikel und Bild.
SELECT
    DB_NAME() AS strSourceDb,
    P.intItemPictureID,
    P.intItemID,
    CASE WHEN P.dbStatus = 'D' THEN NULL ELSE P.picItem END AS picItem,
    DATALENGTH(P.picItem) AS intPictureBytes,
    P.strDataType,
    P.strDescription,
    P.strFileName,
    P.intPictureType,
    P.intCompDepID,
    P.intCompanyID,
    P.dbStatus,
    P.dtmCreatedDate,
    CU.strUserName AS strCreatedByName,
    P.dtmUpdatedDate,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblItemPicture AS P
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = P.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = P.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY P.intItemID, P.intItemPictureID;
