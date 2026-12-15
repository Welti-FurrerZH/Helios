-- Export für «Helios.LegacyImport wms-orders» (Entwurf WMS-Kern 3.9, 7.3): Etappen der WMS-Datenbank, alle
-- Spalten des Tabellenkopfs. intReferenceOrderTaskID nennt die Etappe im ERP; intStatusTransfer <> 0 ist eine
-- offene Sperre am Gerät (die Übernahme setzt sie über die Personal-Nr. und nennt sie im Bericht). Nur lesend.
-- Aufruf nur mit --db XS_WMS_DATA_Welti --only wms-orders; Ergebnis als <Export-Ordner>/WMS_tblOrderTask.json.
-- Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    T.intOrderTaskID,
    T.intOrderID,
    T.intReferenceOrderTaskID,
    T.intStatus,
    T.intTaskNumber,
    T.intText1_tx_key,
    T.intText2_tx_key,
    T.intText3_tx_key,
    T.strVolume,
    T.dtmDateFrom,
    T.dtmDateTo,
    T.dtmTimeFrom,
    T.dtmTimeTo,
    T.dtmGrossTimeFrom,
    T.dtmGrossTimeTo,
    T.strDateTimeDesc,
    T.dtmPlannedDate,
    T.IsOption,
    T.strAuxMaterial,
    T.strInstruction,
    T.strColis,
    T.strAssemble,
    T.strPacking,
    T.strRemarks,
    T.IsShowInScheduling,
    T.IsLocked,
    T.IsTemporaryScheduled,
    T.IsReadyForScheduling,
    T.decBreak,
    T.intSchedulingCompDepID,
    T.intStatusTransfer,
    T.intCompDepLocID,
    T.intDispoCompDepLocID,
    T.intInsurance,
    T.IsOpportunitySlip,
    T.intCompDepID,
    T.intCompDepBraID,
    T.intCompanyID,
    T.dbStatus,
    T.dtmCreatedDate,
    T.dtmUpdatedDate,
    CU.strUserName AS strCreatedByName,
    UU.strUserName AS strUpdatedByName
FROM dbo.tblOrderTask AS T
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = T.intCreatedBy
LEFT OUTER JOIN dbo.tblUser AS UU ON UU.intUserID = T.intUpdatedBy
WHERE DB_NAME() = N'XS_WMS_DATA_Welti'
ORDER BY T.intOrderTaskID;
