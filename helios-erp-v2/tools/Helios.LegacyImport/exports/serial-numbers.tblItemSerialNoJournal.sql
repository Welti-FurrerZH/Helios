-- Export für «Helios.LegacyImport serial-numbers» (Entwurf WMS-Kern 7.2, 7.3, 7.5): Seriennummer-Journal der
-- ERP-Datenbank (rund 3,3 Mio. Zeilen, 782 MB), alle Jahre. Das Stichjahr (--from-year, Vorgabe 2020), die
-- Zeilen offener Mietzeilen und die letzte Zeile je Seriennummer wählt die Übernahme (Q-WK-3); dafür ist die
-- Datei nach Seriennummer und Zeile sortiert, und die Übernahme liest sie als Strom. Nur lesend. Aufruf mit der
-- Vorgabe --db XS_ERP_V250_Welti --only serial-numbers; Ergebnis als
-- <Export-Ordner>/tblItemSerialNoJournal.json. Gelöschte Zeilen sind enthalten.
SELECT
    DB_NAME() AS strSourceDb,
    J.intSerialJournalID,
    J.intSerialID,
    J.intItemID,
    J.intRentAccountDID,
    J.intOrderDID,
    J.intCustomerID,
    J.intMappingID,
    J.intMoveType,
    J.intStatus,
    J.strRemarks,
    J.intReadCount,
    J.intQueueID,
    J.dbStatus,
    J.dtmCreatedDate,
    CU.strUserName AS strCreatedByName
FROM dbo.tblItemSerialNoJournal AS J
LEFT OUTER JOIN dbo.tblUser AS CU ON CU.intUserID = J.intCreatedBy
WHERE DB_NAME() = N'XS_ERP_V250_Welti'
ORDER BY J.intSerialID, J.intSerialJournalID;
