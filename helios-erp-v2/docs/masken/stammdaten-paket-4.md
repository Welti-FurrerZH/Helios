# Stammdaten, Paket 4: Adresse, Artikel, Fahrzeug, Agentur Kontakt, Dokumente, Druckvorlage, Kalkulationsschema, Projektcheckliste

Stand: 12.11.2026 · Auftragsvorlage für die Agenten: [`_auftrag-maske.md`](_auftrag-maske.md)

## Übersicht

| Maske | Menü | Original | Modul, Pfad der API | Übernommen |
|---|---|---|---|---|
| Adresse | Stammdaten | `Address`, `tblAddress`, `tblAddressContact` | Adressen, `api/v1/address/addresses` | 74'340 Adressen (19 gelöscht), 14'821 Kontaktpersonen (200 gelöscht) |
| Artikel | Stammdaten › Artikel | `Item`, `tblItem` | Artikel, `api/v1/item/items` | 840 (71 gelöscht) |
| Fahrzeug | Stammdaten › Ressource | `Vehicle`, drei Tabellen | Ressourcen, `api/v1/employee/vehicles` | 244 Fahrzeuge (86 gelöscht), 93 Führerschein-Kategorien, 22'966 Ausfälle |
| Agentur Kontakt | Stammdaten › Ressource › Agentur | `TmpResourceGroup`, `tblTempResourceGroup` | Ressourcen, `api/v1/employee/agencies` | 206 (25 gelöscht) |
| Dokumente | Stammdaten | `TextDocument`, zwei Tabellen | Dokumente, `api/v1/document/text-documents` | 16 Gruppen, 161 Dokumente |
| Druckvorlage | Stammdaten › Offerte Einstellungen | `Template`, `tblTemplate` | Dokumente, `api/v1/document/templates` | 3 |
| Kalkulationsschema | Stammdaten › Offerte Einstellungen | `CalculationTemplate`, zwei Tabellen | Offerten, `api/v1/quotation/calculation-templates` | 18 Schemas, 299 Zeilen |
| Projektcheckliste | Stammdaten | `ProjectChecklist`, zwei Tabellen | Dossiers, `api/v1/project/checklists` | 280 Checklisten (97 gelöscht), 4'050 Punkte (1'951 gelöscht) |

Damit sind 32 der 67 Menüpunkte gebaut. Das Modul Dossiers hat seine erste Maske und ein eigenes
Schema in der Datenbank.

## Entscheide je Maske

**Adresse.** Gebaut ist der Kern: Adresse mit allen Feldern und Kennzeichen, Kontaktpersonen,
Kategorie und Branche (Filterbegriffe). Die Liste sucht und blättert auf dem Server; das
Original lädt alle Adressen der Firma in den Client. Die Adressnummer vergibt der Server
(höchste + 1) und sie ist unter den nicht gelöschten Adressen eindeutig. Pflicht ist nur der
Name. Für Kunde, Offerte, Auftrag und Rechnung gibt es eine Suche, die nur eine Anmeldung
verlangt (`…/addresses/options`), auch nach Rolle (Agent, Reederei, Reinigungsfirma, Fluglinie,
Kreditor).

Noch nicht gebaut: Reiter «Kundenkontakt Aktivitäten» (Journal, 116'986 Zeilen im Altsystem),
Dokumente, Cockpit und Umsatz, Drucken, Mail senden, PLZ-Vorschlag, Feld «Verantwortlich» in
der Oberfläche (im Modell und in den Daten vorhanden), Kunden-Nr. und Filter «nur Kunden»
(kommt mit der Maske Kunde), Löschsperre bei Verwendung.

**Artikel.** Alle pflegbaren Felder mit Gruppe, Kategorie, Einheit, Konten und MwSt. je Inland
und Export, Funktionen und Schaltern. Die Liste wird seitenweise geladen. Weggelassen sind
Lieferant und Modell (gesperrt, Tabellen leer) und sieben Bestell- und Gewichtsfelder ohne
Pflege; Bestände gehören zum Lager. Der Hersteller ist ein Textfeld. Die Bezeichnung ist
einsprachig (offen: C-025). Die Artikelnummer ist nicht eindeutig: 13 Nummern kommen im
Altsystem mehrfach vor (27 aktive Artikel).

**Fahrzeug.** Fahrzeug mit technischen Angaben, Führerschein-Kategorien und Ausfällen (Tag
oder Zeitraum). Fahrer und Stellvertreter fehlen in der Oberfläche, bis «Mitarbeiter» gebaut
ist; die Übernahme hält die alten Schlüssel fest (44 Fahrzeuge). Die Fahrzeugnummer ist neu
eindeutig. Nicht gebaut: Bilder, Dokumentenablage, Auslastungskalender, Druck.

**Agentur Kontakt.** Agentur mit Kontakt, Adresse, E-Mail-Empfängern, Mail-Text und
Versandzeit. Der Bereich ist ein sichtbares Pflichtfeld; der Name ist je Bereich eindeutig.
Die Versandzeit 00:00 des Originals wird als «keine» übernommen (Annahme).

**Dokumente.** Ein Dokument ist der Verweis auf eine Word-Vorlage (`*.dot`): Gruppe je Bereich,
darin Dokumente mit Sprache, Beschreibung, Teilpfad, Dateiname und Papierschächten. Die
Vorlagendateien selbst werden nicht übernommen. Teilpfade dürfen nicht aus dem Vorlagenpfad
hinausführen.

**Druckvorlage.** Bezeichnung, Verwendung (alle Dokumente, Offerte, Auftrag, Rechnung),
Bereich, Vertrag und Mailtext mit Textblock, Dateiname und vier Texte je Sprache (Haupttext,
Werbetext, Fusstext, Grussformel). Für den Druck gibt es eine Abfrage, die die Texte in einer
Sprache liefert, ersatzweise deutsch.

**Kalkulationsschema.** Schema mit Verkehrsträger und Zeilen (Sortierung, Bezeichnung,
Dienstleistung, Verkauf, inkludiert, Preis, Preis VK, Calc). Wie die Offerte das Schema liest,
ist als getestete Funktion vorhanden (`QuotationCalculationPlan`): zuerst die inkludierten
Zeilen, dann «Profit» (998) und «Total» (999), dann die übrigen.

**Projektcheckliste.** Checkliste mit Punkten. Dossier, Offerte und Auftrag verweisen auf die
Checkliste (keine Kopie): Eine Änderung wirkt auf alle, die sie verwenden; entfernte Punkte
und gelöschte Checklisten bleiben lesbar. «Serienrechnung» und «Vorauszahlung» sind neu in der
Maske änderbar.

## Beim Zusammenführen ergänzt

- Löschsperren: Artikelgruppe und Artikelkategorie mit zugeordneten Artikeln, Funktion mit
  zugeordneten Fahrzeugen.
- Übernahme «Dokumente»: 14 Dokumente, deren Teilpfad mit `\..\` aus dem Vorlagenpfad
  hinausführt, werden ohne Teilpfad übernommen und im Bericht genannt (sonst liefen Verweise
  aus Aufträgen ins Leere).
- Übernahme allgemein: Nullzeichen in Texten des Altsystems werden beim Lesen entfernt
  (PostgreSQL speichert sie nicht; betraf eine Adresse).

## Befunde aus der Übernahme

- Artikel: 330 Artikel tragen in Englisch, Französisch oder Italienisch einen abweichenden
  Text, der nicht übernommen ist (C-025). 318 Artikel tragen einen Bestand (kommt mit dem Lager).
- Fahrzeug: 36 Fahrzeuge teilen ihre Nummer mit einem anderen; 5 ohne Bezeichnung; 137 Ausfälle
  mit ungültigen Zeiten gelten ganztägig; 1'147 Ausfälle gehören zu Fahrzeugen, die nicht im
  Export sind.
- Adresse: 114 Adressen und 36 Kontaktpersonen tragen in Branche bzw. Kategorie Einträge, die
  keine Filterbegriffe sind (entfallen); je eine Adresse mit unbekanntem Land und Bereich.
- Projektcheckliste: «Anwendung» trägt neben 10 (Offerte) die Nummern 1000, 1001 und 1002
  (C-027); mehrere Checklisten mit Sparte ohne Bereich oder doppelter Bezeichnung.
- Druckvorlage: alle drei Vorlagen verlieren Formatierung und Bilder (Logos im Fusstext).
- Formatierte Texte: 21 Mail-Texte der Agenturen, 84 Bemerkungen der Fahrzeuge.

## Geprüft

- Build ohne Fehler; 2'497 Tests bestehen.
- Migrationen für sechs Module erzeugt und auf die lokale Datenbank angewendet.
- Übernahme: Probelauf, echter Lauf, Wiederholung (zweiter Lauf übernimmt nichts doppelt).
- Alle acht Masken im Browser geöffnet; sie zeigen die übernommenen Daten.
- Schreibwege gegen PostgreSQL (anlegen, ändern, veraltete Version → 409, löschen): Adresse mit
  Kontaktperson, Artikel, Kalkulationsschema mit neuer Zeile, Projektcheckliste mit neuem Punkt,
  Agentur, Fahrzeug mit Führerschein-Kategorie und Ausfällen.
- Löschsperre der Artikelgruppe gegen PostgreSQL.

Nicht geprüft: Schreibwege von «Dokumente» und «Druckvorlage» gegen die Datenbank (nur durch
Tests mit Speicher-Attrappen gedeckt); die Löschsperren für Artikelkategorie und Funktion
(gleiches Muster, ohne eigene Tests); die Bedienung der Formulare von Hand; die Suche der
Adressen unter Last (freie Suche über 74'000 Adressen: rund 0,6 Sekunden, ohne Textindex).

## Offen für später

- «Dokument» an Druckvorlage und Projektcheckliste anschliessen (beide führen vorerst die alte
  Nummer des Dokuments; die Auswahl fehlt in der Oberfläche).
- Fahrer am Fahrzeug nach der Übernahme der Mitarbeiter nachtragen.
- Adress-Journal, Dokumentenablage, Benutzer-Auswahl für «Verantwortlich».
- Textindex (pg_trgm) für die Adresssuche, falls sie im Betrieb zu langsam ist.
- Löschsperre «wird verwendet» für Adresse, Artikel, Agentur, Druckvorlage, sobald die
  verweisenden Masken stehen; Filterbegriffe, die an Adressen hängen.
- Die von den Agenten vermuteten Fehler in der Kalkulation der Offerte (MwSt. mehrfach
  aufgeschlagen, Total ohne MwSt., Kurs auf zwei Stellen gekürzt) sind aus dem Code gelesen und
  werden beim Bau der Offerte an Daten geprüft.
