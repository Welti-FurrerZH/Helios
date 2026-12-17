# Übergabe für die nächste Session (Stand 17.12.2026, nach WMS-Welle W6)

Kurzfassung für den Neustart. Die Einzelheiten stehen im Bauauftrag (`docs/geschaeft/_auftrag-bau.md`,
Abschnitte «Stand nach Lager-Welle W1» bis «Stand nach WMS-Welle W6»), im Register
(`docs/abweichungen-vom-original.md`, A-109 bis A-163, C-078 bis C-097), in der WMS-Gliederung
(`docs/geschaeft/wms-gliederung.md`, besonders 7.3, 7.6 und **7.7**) und in den Entwürfen.

## Stand 17.12.2026, nach WMS-Welle W6 (gilt vor allem Folgenden)

- **WMS-Welle W6** fertig mit zwei Nachzügen (Lückenwelle WAP, WAZ, OWN; W6b FW, BRV, WPT, WAK, KLN, WUP): Masken,
  Druck, Lager-Auswertungen, Menü «WMS», Scanner-App, Kundenportal (ohne WP5), Portaldaten der übernommenen Aufträge.
  Migration `WarehouseWmsDevicesPortal` (in der Entwicklungsdatenbank). 12'914 Tests grün, PostgreSQL-Tests grün,
  Oberfläche grün, im Browser geprüft. Register A-148 bis A-163, D-035. Einzelheiten: Bauauftrag «Stand nach
  WMS-Welle W6».

### Für den Fachbereich (vor dem Go-live)

1. **Verkäufer je Lagerkunde:** Die 675 Lageraufträge, die nur im WMS stehen, legt `wms-orders --create-missing` erst
   an, wenn jeder der 11 Lagerkunden im Lagerkunden-Stamm einen auswählbaren Verkäufer hat (Benutzer einer Firma,
   nicht gesperrt). Der Verkäufer des Originals ist in Helios keiner Firma zugeordnet. Danach `wms-orders
   --create-missing` laufen lassen (Probelauf zuerst); Kontakt, Kostenstelle und Portaldaten kommen mit.
2. **Scanner-Benutzer:** 140 ohne Personal-Nr., 10 mehrdeutig (`wms-scanner-users`, Bericht unter `output/import/`).
3. **Offene Scanliste** im alten WMS vor dem Stichtag abschliessen (`wms-scan-drafts-check`: eine offen).
4. **Rechte XS:Lager:** 8 Benutzer ohne Helios-Konto (`xslager-desk-rights`).
5. **Portal:** 111 Konten übernommen, ohne Passwort; die Einladungen gehen erst beim Go-live hinaus (Versand heute
   ausgeschaltet). Nicht übernommen: 7 Identity-Konten ohne WMS-Benutzer, 8 Konten ohne Fachrolle, 2 Anmeldenamen ohne
   gültige E-Mail, Rechte einer Rolle ohne Portal-Kennzeichen (9 Zeilen) und ein Konto dieser Art; 381
   Adressnummern neu vergeben (fehlend oder doppelt).

### Betrieb

- Frist des Webservers (IIS bzw. ASP.NET Core Module `requestTimeout`) mindestens 10 min für den Excel-Export der
  Lager-Auswertungen (`ExportCommandTimeoutSeconds` = 600).
- Der vorgeschaltete Server des Portals muss den Host behalten (Location nach 201 nimmt den Host der Anfrage), sonst
  `X-Forwarded-Host` mit erlaubten Hosts freischalten (Entscheid beim Einrichten).

### Generalprobe

- Bestandsabweichungen aus `xslager-desk-check` (8) prüfen; alle WMS-Tabellen samt `WMS_tblOrderAddress` am selben Tag
  exportieren und die Übernahme in fester Reihenfolge laufen lassen, danach `portal-*` und `wms-barcode-rules`.

### Start der nächsten Session: WMS-Welle W7

1. WP5 und die Folgepakete aus W6b: Adressen der Etappe 1 aus der Maske «Auftrag» ins Portal (Port der Etappe und
   Befehl wie `ApplyOrderFields`), Leseseite von `IWmsDocumentArchive` für die Dokumente im Portal, «Verfügbar» ohne
   Reparaturlager auch in Artikelauswahl (`WmsItemHandlers`) und Portal-Katalog (`PortalItemHandlers`), Maske
   «Zugriffsberechtigung Web».
2. Wahlweise: `ScanVerdict.SourceRequired` (heute erkennt die App die Fachwahl an Regel und Fächern),
   `WmsOrderPortalData` in die Domäne verschieben (K9), Statusfilter des Portals über 10'000 Aufträge je Lagerkunde,
   gemeinsame Transaktion beim Nachführen der Portaldaten (Architekturentscheid).
3. Danach TRE, TRA, TRO, TRU nach dem Stichtag (C-097); TRB unabhängig vor dem Stichtag.

### Kleinigkeiten

- `WmsDeskPrintingHostTests` (viele Etiketten, 450 oder 451 Seiten) war in einem Lauf der Abgleiche einmal rot; im
  ganzen Lauf grün. Beobachten.
- Sprache 4 kommt in den Portaldaten nicht vor; der Nachbau nimmt sonst «de».
- `ListOpenRelocations` trägt noch den Filter `StartedByUserId` mit einem Kommentar zu WR-S43; die Route
  `transfers/open-count` ist entfallen. Filter und Kommentar bei Gelegenheit bereinigen.
- Der Arbeitsbaum `wt-w1` im Notizordner der Session vom 15.12.2026 kann mit `git worktree remove --force` weg.

## Stand 15.12.2026, nach WMS-Welle W5 (überholt, siehe oben)

- **WMS-Welle W5** fertig: WK, WS, WL, WB, WA, WH, WU (Teil 1 Kern), TRK (Tracking-Grundlage), OX (Strichcodes, QR,
  Bilder, Excel), S2 (Anmeldung der Handgeräte, Maske «Handgeräte»). Je Paket nachgeprüft und nachgebessert,
  zusammengeführt. Migrationen `WarehouseWms`, `OrderWarehouseRequests`, `DeviceSignIn` (in der
  Entwicklungsdatenbank). 11'552 Tests grün, Typprüfung grün, im Browser geprüft. Register A-138 bis A-147.
- **Alle Fragen an den Auftraggeber sind beantwortet** (C-096, C-097, 15.12.2026; dazu WR-M10: der Lagerkunde eines
  Kundenartikels bleibt fest, bestätigt 15.12.2026, A-139). Umgesetzt: PE (mehrdeutige
  Perioden gepaart, A-131), Absender der Mails ist der Sachbearbeiter (C-042, `SendAsClerk` = `true` für Rechnung und
  Offerte; in der Produktion muss `Helios:Mail:AllowedFrom` die Firmendomäne erlauben), Paletten «nur am neuen Fach»
  ab Stichtag (C-097). Die Liste für den Fachbereich (`output/analysis/fachbereich/listen-fachbereich-2026-12-15.xlsx`,
  nicht im Git) hat neu die Blätter 4 «Januar-Serien» und 5 «Entwürfe Januar-Positionen».

### Start der nächsten Session: WMS-Welle W6

1. **Vorarbeit:** WMS-Tabellen exportieren (die Historie hat zwei neue Spalten, siehe Bericht WU) und die Übernahme
   WU im Probelauf (`--dry-run`) laufen lassen: `wms-clients` → `wms-items` → `wms-pictures` → `wms-locations` →
   `wms-stock` → `serial-numbers` → `wms-serials` → `wms-orders` → `wms-pricing` → `wms-history` → `wms-check`.
   Befunde (doppelte Nummern, zweites Preismodell je Lagerkunde, fehlende Personal-Nr.) dem Fachbereich geben.
   In der Entwicklung den Nachtlauf mit `Helios:Warehouse:Wms:HistoryEnabled` = `false` ausschalten, solange keine
   WMS-Daten übernommen sind (Datei der Entwicklung, nicht im Git).
2. **Welle W6** mit `scripts/workflows/wms-welle.js` (Konstante `SP` auf den Notizordner der neuen Session), Pakete
   nach wms-gliederung **7.7**: Teil 2 **OD, OL, OM, OA, OW** (`part: 2`), Teil 3 **S1, S3, S4, S5, S6** (`part: 3`),
   Teil 4 **WP1, WP2, WP3, WP4, WP6** (`part: 4`), Nachzug Teil 1 **WN** (`part: 1`). Grundsatz des Auftraggebers:
   nur bauen, was XS:Lager nachweislich nutzt, mit Fundstelle je Maske, Liste und Route. OW: eigener Menüpunkt
   «WMS» auf oberster Ebene (der Test der Oberpunkte zählt einen mehr); OM ohne Maske für Hersteller.
3. Für den Brief an S1/S6: Masken der Rechte `WmsScanner` (`warehouse.wms.scanner`) und `WmsTracking`
   (`warehouse.wms.tracking`) fehlen noch; die Gerätesitzung trägt nur Rechte dieser Bereiche
   (`Helios:Auth:DevicePermissionPrefixes`).
4. Danach W7 (WP5); TRE, TRA, TRO, TRU nach dem Stichtag (C-097); TRB unabhängig vor dem Stichtag.

### Weiterhin offen

- **Generalprobe der Übernahme** (alle Tabellen am selben Tag exportieren, feste Reihenfolge; dabei Logo,
  Bereichsfilter des Lagerjournals, Inventur-Zählungen und die WMS-Übernahme messen).
- **Nachtläufe Mietkonto** bleiben aus, bis der Auftraggeber freigibt.
- Kleinigkeiten aus W5 ohne Paket: Bauauftrag «Stand nach WMS-Welle W5», letzter Punkt.
- Der Arbeitsbaum `wt-w1` im Notizordner der Session vom 15.12.2026 hält nur einen älteren Entwurf von
  `rent-period-check --details` (in main weiterentwickelt); er kann mit `git worktree remove --force` weg. `wt-pe`
  und der Zweig `pe/verwaiste-perioden` sind entfernt (in main übernommen).

## Stand 08.12.2026, nach Lager-Welle W4 (überholt, siehe oben)

- **Lager-Welle W4** fertig: KO (Kundenlager, Güter, Korrektur der Güterbuchungen), LN (Lager-Inventur), PL und PO
  (Materialschein-Listen, Materialschein bearbeiten und drucken, leerer Materialschein, Auftragsscheine), NZ (Nachzug
  W3) und WD (WMS-Entwürfe nach den Entscheiden vom 08.12.2026). Je Paket nachgeprüft und nachgebessert,
  zusammengeführt. Migration `WarehouseStockSyncAttempts` (in der Entwicklungsdatenbank). 10'455 Tests grün,
  Postgres-Tests grün, Typprüfung grün, im Browser bei 1280 und 760 px geprüft. Register A-133 bis A-137.
  Einzelheiten und offene Kleinigkeiten: Bauauftrag «Stand nach Lager-Welle W4».
- **Damit sind die Lager-Wellen W1 bis W4 abgeschlossen.** Als Nächstes kommt das **WMS** als Bereich `Wms` im
  Lagermodul (Entscheid des Auftraggebers: Pause nach W4, WMS in der nächsten Session).

### Start WMS-Welle W5 (erledigt 15.12.2026)

1. **Vorarbeit des Koordinators (vor dem Start der Welle, wms-gliederung 7.3 «Vor W5»):**
   - **VW-6**: Maske der Rechte `WmsDeskBooking` mit Präfix `warehouse.wms.deskbookings` in `MenuCatalog.cs`
     (`PermissionPrefixes`) und unter `screens` in `menu.json`, ohne Menüknoten. Noch nicht eingetragen.
   - **VW-1** am gebauten LB bestätigen; Verweise des Testprojekts prüfen (`GP` G-W24).
   - **VW-5** ist auf der Seite von LN erfüllt (`InventoryCorrectionInput` öffentlich mit `ItemId`, Meldungen je Zeile);
     den Schritt `BookInventoryWmsItemGuard` baut WH.
   - **Entschieden** (Bauauftrag W4, letzter Punkt): Die vorgeschalteten Schritte `BookStockWmsItemGuard` und
     `BookInventoryWmsItemGuard` als geschlossen typisierte `IPipelineBehavior<…>` sind zulässig; WH meldet sie in
     `AddWmsDeskBookings()` an und prüft mit einem Test, dass sie vor dem Handler laufen.
   - Für WH im Brief nennen: `HasSerialNumbers` in `WmsItemSummary`, Buchungsart `AlignStock = 9`, Einstellung
     `Helios:Warehouse:Wms:JournalPalletsRelocationAtBothBins` (Vorgabe `false`).
2. **Welle starten** mit `scripts/workflows/wms-welle.js` (Bauen, Nachprüfen, Nachbessern je Paket), Argumente:
   `wave: 'W5'`, Pakete (wms-gliederung 7.6):
   - Teil 1 Kern: **WK, WS, WL, WB, WA, WH, WU** (`part: 1`)
   - Teil 5 Tracking: **TRK** (`part: 5`)
   - Teil 2 Masken: **OX** (`part: 2`)
   - Teil 3 Scanner: **S2** (`part: 3`)
   Die Konstante `SP` im Skript zeigt auf den Notizordner dieser Session; für eine neue Session anpassen.
3. **Zusammenführen** in der Reihenfolge WK, WB, WA, WS, WL, WH, WU, danach TRK, OX, S2. Koordinatorzeilen nach
   wms-gliederung 7.3 «Nach W5»: Migrationen `WarehouseWms` (mit `wms_tracking_entries` von TRK),
   `OrderWarehouseRequests` (WA) und `DeviceSignIn` (S2, `SystemAdminDbContext`); `AddWms…`-Registrierungen
   (`AddWmsDeskBookings()` nach Buchungen und Inventur); `AddWarehouseWmsIntegration()` am Ende von
   `AddHeliosWarehouseIntegration`; `AddOrderWms()`; `ISpreadsheetWriter` (OX); elf Übernahmebefehle in
   `tools/Helios.LegacyImport/Program.cs` (WU); `appsettings.json` `Helios:Warehouse:Wms` und `Helios:Auth`; Maske
   `SignInDevices` (S2) in Masken-Katalog, Menü und `screens.tsx`.
4. Danach W6 (OD, OL, OM, OA, OW, S1 bis S6, WP1 bis WP4, WP6) und W7 (TRE, TRA, TRO, TRU, WP5); TRB unabhängig
   vor dem Stichtag.

### Weiterhin offen

- **Fragen an den Auftraggeber**: Q-WK-7, Q-WK-8, F-WM-4 (WMS); C-092 (genügt «unveränderte Abschrift» als Merkmal
  eines Stornos); C-093 (Bestätigung der Vorausfakturierung im Rechnungsjournal); mehrdeutige verwaiste Perioden
  (1'492 + 241); Serien Januar 2026; 77 Lücken in Mietperioden an 45 Positionen (Bauauftrag W3); WMS-Fragen der Gruppen B (vor dem Stichtag) und C (Abnahme).
- **Generalprobe der Übernahme** steht aus (gemischter Stand der Entwicklungsdatenbank, siehe unten); dabei auch
  Logo, Bereichsfilter des Lagerjournals und Inventur-Zählungen messen (Bauauftrag W4, «Offen»).
- **Nachtläufe Mietkonto** bleiben aus, bis der Auftraggeber freigibt.
- Den Bericht `output/analysis/mietperioden/bericht-mietperioden.md` (nicht im Git) mit den neuen Zahlen nachführen.

## Stand 08.12.2026, abends vor W4 (überholt, siehe oben)

- **Lager-Welle W3** (LB, LD, KV, KS, KG, PZ) fertig: gebaut, je Paket nachgeprüft und nachgebessert,
  zusammengeführt. Migration `WarehouseRentFixedPriceAndGoodsSearch`. 10'031 Tests grün, Typprüfung grün.
  Register A-124 bis A-129.
- **Mietkorrekturen** fertig: Übernahmefehler A–D, verwaiste Perioden (PE, A-131), C-091 Festpreis je Periode,
  C-092 Storno gibt Perioden frei (ST), C-093 Vorausfakturierung mit Rückfrage über 12 Monaten (VF), R-86 der Serie
  wie die Sperre (A-130). Daten neu übernommen und geprüft; Zahlen im Bauauftrag.
- **Browser** geprüft: «Lager» mit «Artikel-Lagerung» und «Drucken», Mietkonto mit «Festpreis», Serienfakturierung
  mit Rückfrage. Dabei drei Kleinigkeiten der Serienmaske behoben (A-132, Dialogbreite).
- **Mietperioden**: neuer Prüflauf, 900 von 8'490 Perioden weichen ab; Regel C-078 +188'615.52 CHF (bestätigt,
  bleibt). Der Bericht `output/analysis/mietperioden/bericht-mietperioden.md` (nicht im Git) ist mit den neuen
  Zahlen nachzuführen. Listen für den Fachbereich: 183 Entwurfsperioden «Zeit nicht gesperrt», 19 Entwurfsperioden
  über einer verbuchten Periode, 128 Güter am Lager ohne gültige Lagermiet-Position.
- **Als Nächstes**: W3-Nachzug (Liste im Bauauftrag), dann Lager-Welle W4 (KO, LN, PL, PO nach Gesamtplan 4.5,
  `scripts/workflows/lager-welle.js`), davor im WMS-Entwurf F-14 (Handbuchung am Desktop mit Seriennummern, VW-4
  entfällt) und Q-WK-2 (Paletten wie bisher zählen) nachführen; danach das WMS als Bereich `Wms` im Lagermodul.
- **Generalprobe der Übernahme** steht aus: Die Entwicklungsdatenbank ist ein gemischter Stand (Stammdaten 12.11.,
  Dossiers und Aufträge 25./26.11., Rechnungen 26.11., Lager, Mietkonti, Mietjournal, Güter 08.12.2026). Vor der
  Abnahme alle Tabellen am selben Tag exportieren und in der festen Reihenfolge übernehmen.
- **Nachtläufe Mietkonto**: «automatisch schliessen» und «Mietverlauf» bleiben aus, bis der Auftraggeber freigibt.
- **Entscheide 08.12.2026**: C-078 bestätigt, C-090 bis C-095 (gleicher Tag, Pauschalen als Festpreis, Storno gibt
  Perioden frei, Vorausfakturierung bis 12 Monate, negative Salden im Altsystem korrigieren, WMS-Gruppe A).
- **Offene Fragen an den Auftraggeber**: C-092 – genügt «unveränderte Abschrift» als Merkmal eines Stornos, oder
  braucht es ein Kennzeichen «Storno»; C-093 – soll die Bestätigung der Vorausfakturierung im Rechnungsjournal
  stehen (heute nur im Protokoll); mehrdeutige verwaiste Perioden (1'492 + 241) paaren; Serien Januar 2026;
  WMS-Fragen der Gruppen B und C.
- Tests gegen die lokale PostgreSQL: `scripts/test-postgres.ps1` (im normalen Lauf übersprungen).

## Stand 08.12.2026, mittags (überholt, siehe oben)

- **Lager-Welle W2** (KK, LZ, LS, LU, MM, MT) fertig: aus dem unterbrochenen Stand fortgesetzt, je Paket
  nachgeprüft und nachgebessert, zusammengeführt, 9'331 Tests grün, Migrationen `WarehouseCustomerStorage` und
  `OrderWarehouse`. Lagerdaten übernommen (Orte, Bestand, Journal ab 2020, Inventuren; Zahlen im Bauauftrag).
  Masken «Lager», «Mietartikelverwaltung (Mietkonto)» und «Transfer Mietartikel» im Browser geprüft; dabei den
  Klick im Lagerbaum behoben (Zieh-Helfer bindet den Zeiger erst beim Ziehen). Register A-115 bis A-120.
- **Mietperioden**: Die Ursachenauswertung ist fertig (`output/analysis/mietperioden/bericht-mietperioden.md`, nicht
  im Git). Dem Auftraggeber vorzulegen: C-078 beibehalten (bereinigt etwa +0.9 %), dazu sieben Einzelentscheide
  (Lieferung und Rücknahme am selben Tag, Vorausfakturierung, Pauschalen, Serienläufe Januar 2026, negative Salden,
  Mindestmenge, lange Vorausrechnungen). Vor dem ersten Versand die Übernahmefehler A–D beheben (Perioden ohne
  Datum, «fakturiert bis» mitten in der Zelle, Entwürfe in «fakturiert bis», Periodenzahl aus dem Faktor), danach
  Export, Übernahme und Periodenprüfung neu.
- **Als Nächstes**: Entscheid zu den Mietperioden, dann Lager-Welle W3 (LB, LD, KV, KS, KG, PZ; Zusammenführen LB,
  LD, KS, KG, KV, PZ, danach die Einfügestellen in `WarehousePage.tsx`) und W4 nach Gesamtplan 4.5, mit
  `scripts/workflows/lager-welle.js`. Hinweise an W3 im Bauauftrag («Für W3»).
- Der Zweig `wip/lager-w2` ist gelöscht (08.12.2026, mit Zustimmung des Auftraggebers).
- **Nachtläufe Mietkonto**: «automatisch schliessen» und «Mietverlauf» bleiben aus, bis der Auftraggeber freigibt.
- **Entscheide 08.12.2026**: C-078 bestätigt, C-090 bis C-095 (gleicher Tag, Pauschalen als Festpreis, Storno gibt
  Perioden frei, Vorausfakturierung bis 12 Monate, negative Salden im Altsystem korrigieren, WMS-Gruppe A).
  Zu bauen: C-091 (läuft), C-092, C-093; im WMS-Entwurf vor W4 nachzuführen: F-14 (Handbuchung am Desktop mit
  Seriennummern, VW-4 entfällt) und Q-WK-2 (Paletten wie bisher zählen).
- **Offene Fragen**: Januar-Serien 2026 (nach dem neuen Prüflauf); WMS-Fragen der Gruppen B und C.

## Stand 02.12.2026: Pause wegen Wochenlimit (überholt, siehe oben)

- **Lager-Welle W1** fertig, zusammengeführt und gepusht (`8055112`), 8'934 Tests grün, Migration
  `WarehouseFoundation`. Mietkonto übernommen; Zahlen im Bauauftrag, Abschnitt «Stand nach Lager-Welle W1».
- **Periodenprüfung** (`rent-period-check`): 7'650 Perioden 2025/26 verglichen, 585 weichen ab. Summe Altsystem
  138'711.20, Nachbau 143'878.95 Einheiten (Menge × Faktor, **keine Franken**); netto +5'167.75, ohne Vorzeichen
  13'432.75. Je Position über den ganzen Zeitraum: 438 von 1'155 weichen ab (Monat 324 von 1'027, Halbmonat 114 von
  128), netto +4'840.75 (3.5 %). Grobe Schätzung in Franken (Abweichung × Einzelpreis): netto etwa +138'500 bei
  3.37 Mio. fakturiert, stark verzerrt durch Ausreisser (Menge 1 × Faktor 30, «bis» im Jahr 2042, Entwürfe im
  Status 35 mit späteren Bewegungen). Nach Rechnungsart: Halbmonat abgeschlossen −953, Monat Serie abgeschlossen
  +2'898.75, Monat Serie Entwurf +1'931, Monat Einzelrechnung +1'320 Einheiten.
- Die **Ursachenauswertung** dazu (Workflow `mietperioden-pruefung`) wurde wegen des Limits abgebrochen. Daten
  (nur Schlüssel, Daten, Mengen) und Zwischenstand in `output/analysis/mietperioden/` (nicht im Git); neu
  erzeugbar mit `rent-period-check --details <datei.csv>` und `q-enrich.sql`. Zu tun: Ursachen einordnen
  (Regeländerung C-078, Handarbeit im Altsystem, Vergleichsartefakt, Übernahme, Fehler im Nachbau), Verdachtsfälle
  gegenprüfen, dem Auftraggeber das bereinigte Ergebnis vorlegen und entscheiden lassen, ob C-078 so bleibt und wie
  Pauschalen und Handkorrekturen vor dem ersten Versand zu behandeln sind. Erst danach Mietrechnungen aus Helios.
- **Lager-Welle W2** (KK, LZ, LU, LS, MM, MT) war im Bau und wurde abgebrochen. Der unfertige Stand liegt auf dem
  Zweig `wip/lager-w2` (nicht gebaut, nicht geprüft) und unversioniert im Arbeitsordner. Nächste Session: W2 mit
  `scripts/workflows/lager-welle.js` (wave W2, dieselben Pakete) neu starten und den Paketen den Zwischenstand als
  Ausgangslage nennen; dann zusammenführen (KK und LZ zuerst wegen der Migrationen Warehouse und Order, danach LS,
  LU, MM, MT), Build, Tests, Exporte und Übernahme LU (`warehouse-locations` → `warehouse-stock` →
  `warehouse-movements --from-year 2020` → `warehouse-inventories`), Browserprüfung. Danach W3 und W4 (Auftraggeber,
  02.12.2026: in der nächsten Session).
- **Nachtläufe Mietkonto**: «automatisch schliessen» und «Mietverlauf» bleiben aus. R-46: 2 Kandidaten, keiner ohne
  Journal; Freigabe des Auftraggebers offen.
- **Offene Fragen**: Gibt eine Storno-Gutschrift Mietperioden frei (A-108)? C-013; WMS-Fragen der Gruppe A.

## Was steht (Stand 26.11.2026)

- Gebaut und geprüft: Stammdaten, Offerte, Dossier, Auftrag, Disposition, Rückmeldung, Rechnung mit
  Serienfakturierung, Tablet-Schnittstelle «XOR Mobile» (Welle 8, standardmässig aus und im Probelauf).
- Gesamtbuild ohne Fehler, 8'334 Tests grün (26.11.2026).
- Übernommen in die lokale Datenbank: Offerten ab 2020, alle Dossiers, alle Aufträge, Agenturaufträge,
  Rückmeldungen, Rechnungen ab 2020 (117'160, Summen gleich der Quelle); danach `order-links` und
  `order-report-links` erneut gelaufen.
- Logo und Firmenfarben sind eingebaut, das Drucklayout «Welti-Furrer (Vorgabe)» ist angelegt.
- Git: Der ganze Ordner `XS Analyzer` liegt seit 26.11.2026 auf GitHub (vom Auftraggeber eingerichtet).

## Nächster Schritt (entschieden 26.11.2026: Lager zuerst)

Der Auftraggeber hat entschieden: Die nächste Session macht mit dem Lagermodul weiter, Welle W1.
Das WMS folgt danach, verzahnt ab W4.

1. **Lagermodul, Welle W1** (Gesamtplan `docs/geschaeft/warehouse-gesamtplan.md`): Pakete LK Lagerkern,
   MK Mietkonto-Kern, MA Mietkonto-Angebote und -Läufe, MV Mietkonto-Verbund, MU Mietkonto-Übernahme und
   Projektbuchungen, PS Materialschein-Papier. Vorbereitet: Testprojekt Warehouse mit Bezug auf die
   Übernahme; Ablauf wie bei den Wellen 5 bis 8 (bauen, je Paket nachprüfen, nachbessern, zusammenführen).
   Workflow-Skript: `scripts/workflows/lager-welle.js` (Argumente `wave`, `packages`, `note`; den Pfad des
   Notizordners in `SP` auf den der neuen Session anpassen).
2. **danach WMS (XS:Lager)**: Plan fertig, siehe unten. Der WMS-Kern baut auf Lager W1 bis W3 auf
   (Lagerorte, Bestand, Buchungsdienst, Mietkonto), darum beginnt der WMS-Bau sinnvollerweise mit W4.

## WMS-Plan (fertig, gegengeprüft)

Dokumente in `docs/geschaeft/`: `wms-gliederung.md` (Übersicht, §7 Bauwellen, §8 Fragen, §9 Abgleich),
`wms-kern-entwurf.md`, `wms-masken-entwurf.md`, `wms-scanner-entwurf.md`, `wms-portal-entwurf.md`,
`wms-tracking-entwurf.md`.

- Bauwellen: verzahnt mit dem Lager ab W4 (Kern, Stammdaten, Lagerorte/Seriennummern, Buchungsdienst,
  Lageraufträge, Übernahme, Tracking-Kern), W5 (Masken, Druck, Listen, Scanner, Portal), W6 (Tracking-Rest).
  Vorarbeiten vor W4: V-P1 (Passwort- und Token-Hilfen in `Helios.Shared`), VW-1 (Buchungsdienst speichert nicht selbst).
- 36 Fragen an den Auftraggeber, davon vor dem Bau von W5 zu klären (Gruppe A):
  - F-1 Kundenportal: Wer betreibt das Frontend, muss es unverändert weiterlaufen, gibt es einen Webshop?
  - F-2 Zugang zu Helios aus dem Internet, Name des Portal-Hosts
  - F-3 Scanner als Web-App im Browser des Handgeräts statt der heutigen Android-App
  - F-4 Geräte, Geräteverwaltung, Windows CE/RFID, Etikettendrucker
  - F-5 Anmeldung am Scanner mit Personal-Nr. und PIN, nur auf eingerichteten Geräten
  - F-8 Abrechnung der Lagerkunden; Schrittkosten je Gebäude und Institut
  - F-11 Wird im ERP-Lager noch mit Handscannern gebucht?
  - F-13 Konten für WMS-Benutzer ohne ERP-Konto von Hand anlegen?
  - F-14 Kundenartikel im Desktop von Hand buchen oder nur am Scanner?
  - Q-WK-2 Zählweise der «Paletten» und ihre Verwendung für die Lagergebühren
  - Q-WK-4 Bereich und Sparte der WMS-Lagerhäuser und Monatsdossiers (vorläufig 301/3)
  Gruppe B (vor dem Stichtag) und C (bei der Abnahme) stehen in `wms-gliederung.md` §8.

## Offene Fragen aus der Rechnung

- Storno-Gutschrift und Mietperioden: entschieden und gebaut (C-092, 08.12.2026); offen ist nur das Merkmal
  «Storno» (siehe oben).
- C-013: Ersatz durch die QR-IBAN der Firma nur bei CHF-Rechnungen über eine CHF-Bank (bitte bestätigen).

## Offen, keinem Paket zugeteilt

- Rechnung: Markierung der Zeile aus den Metadaten einer Meldung in der Maske, Zeilensperre für das Fenster
  «Abschliessen, Speichern, dritte Rechnung», Band auf Seite 2, Dokumentablage, «Debitor» bei 1280 px,
  Bankfilter nach Währung, Feld zu C-068.
- Später: Dashboard/Extras mit neuem Helios-Tutorial (C-083), Abacus-Schreiber, SMS (WebSMS),
  Dokumentablage, IntelliDispo.

## Hinweise für den Betrieb

- Vor dem Bauen den Server `helios-api` stoppen; Build und Tests mit den Skripten im Notizordner oder mit
  `--disable-build-servers -p:UseSharedCompilation=false -p:NuGetAudit=false`.
- Ein erneutes `order-positions` oder `order-task-reports` setzt freigegebene Positionen bzw. Rückmeldungen
  wieder auf 35; danach `order-links` und `order-report-links` erneut laufen lassen.
- Exportskript: Eine andere Datenbank (`--db`) nur zusammen mit `--only`.
- Übernahme 26.11.2026 abends: `order-links` 4'821 Verweise nachgeführt, `order-report-links` 479. 307 Rückmeldezeilen
  verweisen auf Rechnungen (ab intInvoiceID 188463), die im Rechnungsexport noch fehlen, weil er älter ist als der
  Rückmeldeexport; ein frischer Export beider vor dem Stichtag schliesst die Lücke.
- Tablet-Schnittstelle: einschalten erst mit `Helios:Tablet:TenantId` und den Zugangsdaten der Freigabe im
  Geheimnisspeicher; bis zum Stichtag läuft sie im Probelauf.
