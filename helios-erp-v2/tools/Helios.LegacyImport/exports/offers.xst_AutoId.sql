-- Liest wie order-number-counters.xst_AutoId.sql alle Zeilen (gleiche Datei xst_AutoId.json, gleiche
-- Spalten): So spielt die Reihenfolge der Exporte keine Rolle; die Übernahme filtert die Offertzähler selbst.
-- Export für die Datenübernahme «Offerte» (Helios.LegacyImport offers): Zählerstände der Offertnummern aus xst_AutoId.
-- Nur lesend. Ergebnis als <Export-Ordner>/xst_AutoId.json speichern (Liste flacher Objekte).
--
-- Die Offertnummer ist Abkürzung des Bereichs + Jahr + «-» + laufende Nummer (usp_QUOT_NO_GetQuotationNo);
-- der Zähler heisst wie Abkürzung + Jahr, intTableId ist die zuletzt vergebene laufende Nummer
-- (usp_SYST_GetNextID). Geliefert werden die Zeilen, deren Name auf vier Ziffern endet und nicht
-- mit «tbl» beginnt (Zähler der Tabellen); die Übernahme prüft dasselbe noch einmal.
SELECT
    A.strTableName,
    A.intTableId
FROM dbo.xst_AutoId AS A
ORDER BY A.strTableName;
