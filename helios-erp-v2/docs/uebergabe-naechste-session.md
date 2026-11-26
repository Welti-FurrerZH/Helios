# Übergabe für die nächste Session (Stand 26.11.2026, abends)

Kurzfassung für den Neustart nach der Pause. Die Einzelheiten stehen im Bauauftrag
(`docs/geschaeft/_auftrag-bau.md`, Abschnitt «Stand nach Welle 7 und Welle 8»), im Register
(`docs/abweichungen-vom-original.md`, A-096 bis A-108, C-078 bis C-089) und in den Entwürfen.

## Was steht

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

- Gibt eine Storno-Gutschrift die Mietperioden ihrer Rechnung wieder frei? Heute nicht (Serie und
  Einzelrechnung gleich); wirkt erst mit dem Mietkonto.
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
