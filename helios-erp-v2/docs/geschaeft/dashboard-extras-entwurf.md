# Entwurf «Dashboard» und Extras (Dashboard, Dashboard / Benutzer, Anpassen, Benutzerhilfe, Hilfe Editor, Info) – Bauplan

Stand: 26.11.2026. Grundlage: `docs/geschaeft/_auftrag-entwurf.md`. Dieser Entwurf ist der
verbindliche Bauplan für das neue Modul `Helios.Modules.Dashboard` (Schema `dashboard`), das
Kundenkontakt-Journal im Modul Adressen, die Hilfe und «Info» in der Systemverwaltung und die Maske
«Anpassen». Gebaut wird in den Paketen DB1 bis DB6 (Abschnitt 8) nach `docs/geschaeft/_auftrag-bau.md`
(sinngemäss: «der Entwurf deiner Maske» ist dieser Entwurf).

**Vertrag.** Die Mechanik zwischen Modulen folgt `docs/geschaeft/geschaeftskern-vertrag.md`
Abschnitte 1 bis 3 (kurz «V»); M-1 bis M-10, S-1 bis S-6 und K-1 bis K-6 gelten unverändert.

**Grundentscheid.** Das Dashboard speichert nur die Einstellungen je Benutzer und Kachel. Jede Liste
liest es über Ports aus dem Modul, dem die Daten gehören, und speichert davon nichts. Die einzige
schreibende Funktion der Maske, das Kundenkontakt-Journal, gehört der Adresse
(`T/tblAddressJournal.sql:7-26`, Spalte `intAddrID`) und wird im Modul Adressen gebaut. Hilfe und Info
gehören zur Systemverwaltung; «Anpassen» ist reine Oberfläche.

Kürzel der Fundstellen (alle Pfade unter `C:\Users\M Konrad\Desktop\Development\XS Analyzer\`):

| Kürzel | Pfad |
|---|---|
| `XD:` | `output/sys/XS_SYS_V250_Welti/contexts/Dashboard.resolved.xml` |
| `XU:` | `…/contexts/DashboardUser.resolved.xml` |
| `XC:` | `…/contexts/Customize.resolved.xml` |
| `XH:` | `…/contexts/XSHelp.resolved.xml` |
| `XE:` | `…/contexts/XSHelpEditor.resolved.xml` |
| `XI:` | `…/contexts/Info.resolved.xml` |
| `XM:` | `…/contexts/Dispo.resolved.xml` (Hauptmenü) |
| `XA:` | `…/contexts/Address.resolved.xml` |
| `ID:` | `output/db/XS_ERP_V250_Welti/sql/procedures/usp_DASH_InitDashboard.sql` |
| `QL:` | `…/procedures/usp_DASH_GetQuotationList.sql` |
| `UD:` | `…/procedures/usp_DASH_GetUserDashboard.sql` |
| `RL:` | `…/procedures/usp_DASH_GetResourceLeave.sql` |
| `RA:` | `…/procedures/usp_RPLL_1526_GetRentItemAvailability.sql` |
| `AJ:` | `…/procedures/usp_ADDR_GetAddressJournal.sql` |
| `OP:` | `…/procedures/usp_ORDE_Planning.sql` |
| `TR:` | `…/triggers/utr_ADDR_InsUpdAddressJournal.sql` |
| `T/`, `P/`, `FN/` | `…/sql/tables/`, `…/sql/procedures/`, `…/sql/functions/` |
| `DB:` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsDashboard.cs` |
| `PD:` | `…/Forms/xsPlanningDashboardManager.cs` |
| `CM:`, `CT:`, `MM:`, `HM:` | `…/Forms/xsCustomizeManager.cs`, `xsController.cs`, `xsMenuManager.cs`, `xsHelpManager.cs` |
| `DT:`, `NS:`, `IM:` | `output/sys/XS_SYS_V250_Welti/datatables.json`, `namespace.json`, `images.json` |
| `EX/` | `output/export/masterdata/` (lokale Exporte, nur gezählt) |
| `A12`, `A05`, `A08` | `output/analysis/framework/12-planning-dashboard.md`, `05-data-layer-generic-save.md`, `08-logic-warehouse-wms.md` (unbestätigte Analysen) |
| `H/` | `helios-erp-v2/` |
| `Reg.`, `DE5` | `H/docs/abweichungen-vom-original.md`, `H/docs/geschaeft/disposition-entwurf.md` |
| `OE`, `AE`, `DO`, `LE` | `H/docs/geschaeft/offerte-entwurf.md`, `auftrag-entwurf.md`, `dossier-entwurf.md`, `lager-entwurf.md` |
| `TM:` | `output/analysis/type_master.json` (Typen 1342, 1410, 1418, 1422) |

Kennzeichnung: «Annahme» = nach den Grundsätzen entschieden, nicht belegt. «Vermutet» = aus dem Code
gelesen, nicht an Daten geprüft. «laut A12» = aus der Analyse übernommen und nicht selbst
nachgelesen. Eine Fundstelle ohne Zusatz ist für diesen Entwurf gelesen.

Begriffe: «Kachel» = eines der neun Fenster des Dashboards (im Original `ToolWindow`). «Karenz» = Zahl
Tage je Benutzer und Kachel (`intDayGracePeriod`). «Benutzerkreis» = der angemeldete Benutzer und die
Benutzer, die er vertritt. «Etappe» = `OrderTask`.

Inhalt: 1 Zweck · 2 Aufbau · 3 Datenmodell · 4 Regeln · 5 Abläufe · 6 Schnittstellen · 7 Übernahme ·
8 Baupakete · 9 Weggelassen und Abweichungen · 10 Fragen.

---

## 1. Zweck und Ablauf

1. Nach der Anmeldung öffnet das Original das «Dashboard» von selbst als erste Maske (`XM:19`,
   `XM:187`); es zeigt dem Benutzer die Arbeit seines Bereichs, die ihn oder die von ihm vertretenen
   Benutzer betrifft, und darunter die internen Mitteilungen.
2. Neun Kacheln stehen in drei Reihen: Pendente Offerten, Pendente Aufträge, Disponierte Aufträge ·
   Dispoauslastung, Geburtstage, Mietmaterialbestände · Pendente Schadenfälle, Absenzen MA/Fahrzeuge,
   Dossier / Rechnung (`DB:1591-1601`, Titel `DB:1620`, `:1650`, `:1699`, `:1730`, `:1783`, `:1809`,
   `:1872`, `:1905`, `:1956`; Reihen `radSplitContainer4` bis `6`, `DB:1621-1640`, `:1744-1770`,
   `:1845-1860`).
3. Die Listen reichen ab heute eine einstellbare Zahl Tage zurück (Karenz, `ID:72`, `:109`, `:512`,
   `:620`, `:662`); die Dispoauslastung reicht so viele Tage voraus (`OP:62-70`), die Geburtstage so
   viele Tage vor und nach heute (`ID:560-563`).
4. Ein Doppelklick öffnet Offerte, Auftrag oder Dossier in seiner Maske (`DB:843-933`).
5. Ein Rechtsklick auf eine pendente Offerte öffnet sofort (ohne Menü) den Dialog «Kundenkontakt
   Aktivitäten» (`DB:778-785`, `XD:252-353`): Der Benutzer erfasst eine Aktivität und kann mit «Erinnerungsdatum /
   wieder anzeigen am» die Offerte bis zu diesem Tag aus der Kachel nehmen (`ID:96-101`).
6. Pendente Aufträge, deren Personalbedarf nicht zu den Positionen passt oder deren Mietartikel nicht
   gescannt sind, erscheinen rot (`ID:111-220`, `DB:787-803`).
7. Welche Kacheln ein Benutzer sieht und mit welcher Karenz, legt ein Berechtigter in der Maske
   «Dashboard / Benutzer» fest (Spalten «Berechtigt» und «Karenz», `XU:123-173`).
8. Ausser dem Journal schreibt das Dashboard nichts; gelesen wird beim Öffnen und auf «Aktualisieren»,
   ohne Zeitgeber (`xsDashboard.cs` enthält keinen; `DB:1421-1431`). Die Anordnung der Fenster speichert
   der Client beim Schliessen in eine lokale Datei (`DB:611-620`).
9. «Anpassen» bietet Arbeits-Sprache, «Passwort ändern» und «Öffnen-Liste zurücksetzen» (`XC:104-111`);
   «Benutzerhilfe» zeigt 13 Hilfeseiten, die zuletzt 2010 bearbeitet wurden (`NS:`, Namensraum
   `XS.Solution.Application.Dispo`); «Hilfe Editor» ist deren HTML-Editor, sichtbar nur für
   Administratoren (`XM:5`).
10. «Info» zeigt Benutzer, Firma, Bereich, Rolle, Administrator, Sprache, Arbeits-Sprache, Server und
    Version (`XI:110-126`); im Nachbau führt jede dieser Masken an ihren Platz im Menü, nichts wandert.

---

## 2. Aufbau der Masken

### 2.1 «Dashboard» (Context `Dashboard`, maximiert, `XD:225`; Menü Geschäft › Dashboard)

Der Context beschreibt die Listen als unsichtbare `DataGrid` (`XD:464-577`, `visible="false"`, `tag` =
Schlüssel des Sprungs); sichtbar ist nur das fest programmierte Steuerelement `<Dashboard>` (`XD:578`),
das die Spalten übernimmt (laut A12 3.1). Unten links «Zurücksetzen», daneben «Aktualisieren»
(`DB:2036-2047`). Der Bereich «Interne Mitteilungen» füllt den Rest unter den Kacheln
(`DB:1972-1995`), ein Reiter je Mitteilung (`DB:1008-1039`).

| Nr. | Kachel (Entity) | Spalten (Breite im Original) | Quelle | Bedienelement |
|---|---|---|---|---|
| 1 | Pendente Offerten | Offertennr. (80), Datum (62), Kunde (210), Betrag (65), SB, BR, VK (je 30) (`XD:464-474`) | `ID:72-103`; `QL:61-124` | Kästchen «alle offenen Offerten anzeigen» (`DB:1662-1665`, lädt nur Kachel 1 neu, `DB:1433-1450`); Rechtsklick öffnet «Kundenkontakt Aktivitäten» |
| 2 | Pendente Aufträge | Auftr.-Nr. (80), Nr. (Etappe), Datum (90), Kunde (200), SB, BR, VK (`XD:475-485`) | `ID:109-242` | Zeile rot bei `IsHasErrors` |
| 3 | Disponierte Aufträge | Auftr.-Nr. (80), Nr., Datum/Zeit (80), Kunde (160), SB, BR, VK (`XD:486-497`) | `ID:246-554` | Hinweis «Bestellung» je Zelle (`DB:805-840`) |
| 4 | Dispoauslastung | je Tag: Personen, Fahrzeuge, Funktion mit altem Schlüssel 9, je vier Tagesabschnitte (`XD:498-521`, Einträge 999, 998, 1009 `:517-519`) | `OP:` (Disposition, gebaut) | – |
| 5 | Geburtstage | Name, Geburtstag (`DB:1073-1090`); heute fett (`DB:1091-1104`) | `ID:557-610` | – |
| 6 | Mietmaterialbestände | Nr. (80), Artikel, Menge (90, rechtsbündig) (`DB:1209-1235`) | `RA:200-224` | «Datum bis» (`DB:1823-1835`) |
| 7 | Pendente Schadenfälle | Auftr.-Nr. (65), Datum (65), Schadenshöhe (60), Kunde (140), Status (100), SB, BR, VK (`XD:528-538`) | `ID:620-651` | – |
| 8 | Absenzen MA/Fahrzeuge | Name (150), Abwesenheit (100), Datum (70), Zeit von, bis (von 00:00 → «ganzer Tag», bis 00:00 → leer) (`DB:1248-1305`) | `RL:30-82` | «Datum» (`DB:1919-1931`) |
| 9 | Dossier / Rechnung | Dossier-Nr. (80), Bezeichnung (150), Kunde (100), SB, BR, VK (`XD:539-547`) | `ID:662-697` | – |
| 11, 12 | temporäre Güterbuchungen, fehlerhafte OZL-Buchungen (statt 5 bzw. 8) | `XD:548-577` | `ID:750-1099` | Fine Art (9.1, W-03) |
| 13 | Aufträge nicht in Disposition (statt 6) | im Welti-Context ohne Quelle: der Client kennt die Liste (`DB:1175-1180`), der Context liefert keine Tabelle dafür (`XD:63-77`, `:376-401`) | – | tot (W-04) |

«SB», «BR», «VK» sind die Kürzel (`tblUser.strState`, im Nachbau `UserOptionDto.Initials`) von
Sachbearbeiter, Berater/Vermittler und Verkäufer (`ID:81-83`, `:221-223`).

Kern: die Kacheln 1 bis 9, Mitteilungen, Aktualisieren, Zurücksetzen, Sprünge, Dialog «Kundenkontakt
Aktivitäten». Zusatz: Karenz und Freigabe je Benutzer (2.3). Tot: Menüs Datei/Bearbeiten/Ansicht und
Banner-Schaltflächen (`XD:413-462`; «Ansicht» ist eine Kopie aus der Planung ohne Wirkung, laut A12 3.4),
Klick auf den Banner (`ClearProfile`, `XD:451`) und Fusszeile «Abbrechen» (schliesst die Maske,
`XD:580-582`; beides in allen sechs Masken gleich, im Nachbau Reiter schliessen), Legende der
Planung mit Farbstufen (`XD:499-521`; nur die Farben der drei Spalten der Dispoauslastung wirken,
`PD:467-580`), Aktion `Print` (leer, `XD:59`), Aufgaben `ShowScheduleOverlappedDialog` und `ShowScheduleTaskTimeDialog`
(Dialoge fehlen, `XD:163-164`, `:251-354`), `GetContextTypeMappingList` (`XD:101-107`; im Dashboard nur
deklariert, `DB:52`), Kachel 13, «Datum bis» der Kachel 6 (4.6 F-10), der Bedarfstext im Hinweis der
Kachel 3 (F-05).

Beim Öffnen lädt der Context ausserdem die Funktionsliste für die dritte Spalte der Dispoauslastung
(`usp_EMPL_GetEmpVehFunction`, gefiltert auf Art 1 «Funktion» und 4 «Fahrzeugtyp», `XD:26-34`, `:235`),
die Typen 1410 und 1422 und die Benutzerliste für den Dialog (`XD:35-55`). Die Zeile 1009 der Legende
nennt die Funktion mit altem Schlüssel 9 (`XD:519`; `PD:540-578`: Wert − 1000 = Schlüssel der Funktion);
im Export ist das eine Funktion der Art 1 (`EX/tblEmpVehFunction.json`).

### 2.2 Dialog «Kundenkontakt Aktivitäten» (`XD:252-353`, 960 × 820)

Kopf: «Offerte» mit Nummer, «Name/Firma» (`XD:301-304`). Oben die Einzelheiten: Aktivität (Typ 1410),
Sachbearbeiter, Ausführungsdatum, Nächster Kontakt, «Erinnerungsdatum / wieder anzeigen am» (beide
ohne Vorgabe), Titel, Beschreibung (formatiert) (`XD:306-319`). Darunter die Leiste «Hinzufügen»,
«Speichern», Suchfeld, «Finde Nächstes» (`XD:322-330`), dann die Liste der Einträge zur Offerte:
Aktivität, Anwendung (Typ 1422), Nr., Ausführungsdatum, Nächster Kontakt, Erinnerungsdatum, Status,
Titel (`XD:331-344`). Unten «Aktualisieren» (lädt das ganze Dashboard neu, `XD:349`) und «Schliessen».
Neu angelegt wird mit Anwendung 10, Sachbearbeiter = Benutzer, Ausführung = jetzt, Belegnummer als Text
(`XD:4-21`); eine Adresse setzt der Dialog nicht (F-12). Gelesen wird mit `usp_ADDR_GetAddressJournal`
(Anwendung 10, Beleg = Offerte, `XD:169-179`); die Spalte «Nr.» ist keine Spalte der Tabelle, die Prozedur
berechnet sie beim Lesen aus dem Beleg (`AJ:62-71`).

Weiter im Context: Die Einzelheiten sind nur bearbeitbar, solange die Liste einen Eintrag hat
(`XD:214-216`); beim Öffnen ist das Kästchen «Erinnerungsdatum» leer (`XD:167`). «Speichern» speichert nur
den Eintrag, die Kachel bleibt bis «Aktualisieren» unverändert (`XD:139-147`, `:324`). Entf in der Liste
löscht die Zeile und speichert sofort (`XD:183-185`, `:331`; wirkungslos nach F-13). «Aktualisieren» ist
die Standardschaltfläche des Dialogs (Enter, `XD:252`).

### 2.3 «Dashboard / Benutzer» (Context `DashboardUser`, 700 × 700; Menü Extra)

Zwei Reiter (`XU:123-174`): «Anwendung» – links die Kacheln, rechts deren Benutzer mit «Berechtigt»
(Kästchen) und «Karenz» (Zahl); «Benutzer» – links die Benutzer, rechts deren Kacheln mit denselben
Spalten. Speichern über die Leiste und beim Schliessen mit Rückfrage (`XU:4-12`, `:41-49`). Geladen
wird mit `usp_DASH_GetDashboardEntity`, `usp_COMM_GetUser`, `usp_DASH_GetUserDashboard` (`XU:16-40`).
Der Banner heisst fälschlich «Zugriffsberechtigungsverwaltung» (`XU:113`, F-17). Die linken Listen sind
nach Name sortiert (`XU:64-65`); der Kopf rechts zeigt die gewählte Kachel bzw. den gewählten Benutzer
(`XU:140`, `:165`). Die Liste «Anwendung» führt auch die Kacheln 11 bis 13 (Fine Art bzw. ohne Quelle; alle nicht
gelöschten Zeilen von `xst_DashboardEntity` der Firma, `usp_DASH_GetDashboardEntity`); rechts erscheinen
nur nicht gesperrte Benutzer (`UD:70-71`). Fusszeile «Abbrechen» (`XU:175-177`).

### 2.4 «Anpassen» (Context `Customize`, 380 × 310; Menü Extra und Schaltfläche der Hauptleiste `XM:241`)

Banner «Benutzeranpassung» (`XC:78`). Zeilen: Arbeits-Sprache (Auswahl; Wechsel nach Rückfrage über
`ChangeWorkingLanguage`, `CM:109-168`), «Passwort ändern» `[…]` (`CM:170-182`), «Öffnen-Liste
zurücksetzen» `[…]` (`XC:110-111`; leert die in der Sitzung gezählte Liste «Datei › Öffnen»,
`CT:1680-1687`, `MM:472-479`, `XM:72`).

### 2.5 «Benutzerhilfe» (Context `XSHelp`, eigenes Fenster 800 × 600; Menü Hilfe)

Banner mit Drucken, Druckvorschau, Seitenlayout, Sprache, Anfangsseite, Vorherige/Nächste Seite,
Seitenanfang, Indexseite, Aktualisieren (`XH:163-179`). Links Reiter «Inhalt» (Baum) und
«Suche/Schlüsselwörter» (Suchfeld, «Nur ganze Wörter», «Gross-/Kleinschreibung beachten», «finde
Seiten», «finde auf aktueller Seite», Schlüsselwörter; `XH:185-226`); rechts die Seite im Browser
(`XH:227-236`); darunter eine Trefferliste (Titel, Adresse) für «finde Seiten» und die Schlüsselwörter
(`pnlLinks`, `XH:238`; `HM:387-389`, `:1149-1183`, `:1985-1989`). Fenstertitel «Hilfe», Banner
«Benutzerhilfe» (`XH:93`, `:163`). Die Suchknöpfe sind nur mit Suchtext wählbar (`XH:81-85`); Meldungen
«Seite wurde nicht gefunden!», «Es wurden keine Einträge gefunden!», «Es wurden keine weiteren Einträge
gefunden!» (`XH:107-113`). Inhalt: Namensraum der Anwendung in `xst_Namespace.xmlHelp`, umgewandelt mit
XSLT (`XH:14-41`, `:75-79`); Seiten werden lokal zwischengespeichert (`HM:420-428`). Die Schlüsselwörter
pflegt niemand von Hand: der Hilfe-Manager bildet sie aus den Texten der Verweise in den Seiten
(`HM:1116-1147`, `:547-552`).

Bestand (`NS:`, gezählt): 13 Seiten in `XS.Solution.Application.Dispo` (7 «Help», 6 «Info»), Stand
16.04. bis 25.05.2010, zusammen rund 30'000 Zeichen sichtbarer deutscher Text (ohne Auszeichnung
gezählt), französische Fassung 98 Zeichen, englische leer, 102 Bildverweise, 94 Verweise zwischen den
Seiten und 52 Sprungmarken, keine Schlüsselwort-Einträge. Dazu fünf Kleinstseiten (13 bis 887 Zeichen)
in `XS.Solution.Application.XSConfig`, `XS.Solution.Context.Dispo`, `XS.Solution.Context.XSConfig` und
zwölf Seiten des Herstellers von 2009 über die Hilfe selbst (`XS.Solution.Context.XSHelp`,
`…Context.XSHelpEditor`, `…Context.XSImages`, je vier Seiten, rund 26'000 Zeichen).
Bilder: 138 nicht gelöschte Einträge in `xst_Images`, rund 20 MB, letzte Änderung 2015 (`IM:`; nur
Kennzahlen exportiert).

### 2.6 «Hilfe Editor» (Context `XSHelpEditor`, 1000 × 800; Menü Extra, nur Administratoren `XM:5`)

HTML-Editor über dieselben Seiten: neue Seite (Name, Kategorie «HelpCategory»), Titel, Bilder
(`xst_Images`), Tabellen mit Zeilen- und Spalteneigenschaften, Verweise, Schriftgrösse, Ausrichtung
(`XE:4-38`, `:52-111`, `:133-140`, `:288-359`); Speichern schreibt `xst_Namespace` (`XE:123-131`). Banner
«Hilfe editieren» (`XE:689`). Weiter: Leiste mit Schriftart, Schriftgrösse, fett, kursiv, unterstrichen,
Vorder- und Hintergrundfarbe, vier Ausrichtungen, Aufzählung, Nummerierung, Ein-/Ausrücken, Absatz,
Verweis, Bild, Tabelle (`XE:766-839`); Seitenwahl «Seite …» und Sprache im Banner (`XE:700-706`); Menüs
«Ansicht» (Symbolgrössen, `XE:674-679`), «Eigenschaften» (`XE:672`) und «Stammdaten › Bilder» (eigene
Maske der Bildverwaltung, `XE:681-682`); dieselbe Suche wie die Benutzerhilfe (`XE:734-765`).

### 2.7 «Info» (Context `Info`, 380 × 360; Menü Hilfe)

Nur Anzeige (`XI:110-126`): Benutzer, Firma, Bereich, Rolle, Kästchen «Administrator», Sprache,
Arbeits-Sprache, Server (Wahl beim Start), Version – gefüllt aus den Sitzungswerten (`XI:32-40`).

### 2.8 Entscheid je Maske

| Maske | Entscheid | Grund |
|---|---|---|
| Dashboard | **gebaut**, Kacheln 1 bis 9 und Mitteilungen | Startmaske der täglichen Arbeit; Kachel 6 folgt mit dem Lager (WMS gehört zum Umfang), Port mit Ersatz-Umsetzung |
| Dashboard / Benutzer | **gebaut** | steuert, welche Kacheln ein Benutzer sieht; ohne sie bleibt das Dashboard leer (4.1 R-05) |
| Anpassen | **gebaut, verkleinert**: nur «Passwort ändern» | Arbeits-Sprache entfällt (Reg. C-010), Öffnen-Liste gibt es nicht (Reg. D-007); der Menüpunkt bleibt am Ort |
| Benutzerhilfe | **gebaut, vereinfacht**: Seiten mit formatiertem Text, Inhalt, Suche, Drucken | Funktion bleibt; Inhalt aus 2010 (Frage 1). Formatierter Text nach `formatierte-texte.md` auch für die Hilfe: Annahme, Ausweitung von Reg. C-018 (dort Textblock, Vertrag, Mailtext, Druckvorlage) auf reinen Lesetext ohne Druck |
| Hilfe Editor | **entfällt als eigenes Werkzeug**; der Menüpunkt öffnet die Benutzerhilfe zum Bearbeiten | HTML-Editor mit Tabellen und Bildern ist unnötig (seit 2010 keine Änderung); formatierter Text nach `H/docs/druck/formatierte-texte.md` genügt |
| Info | **gebaut** | Auskunft über Sitzung und Version; «Server» wird «Umgebung» |

---

## 3. Datenmodell für den Nachbau

### 3.1 Was wo liegt

| Daten | Modul, Schema | Tabelle | Paket |
|---|---|---|---|
| Kachelkatalog | `Helios.Modules.Dashboard` (Code) | – | DB1 |
| Titel und Vorgabe-Karenz je Kachel | `dashboard` | `tile_definitions` | DB1 |
| Freigabe und Karenz je Benutzer und Kachel | `dashboard` | `user_tile_settings` | DB1 |
| Einstellung der Firma (Funktion der Dispoauslastung) | `dashboard` | `settings` | DB1 |
| Kundenkontakt-Journal | `Helios.Modules.Address`, `address` | `journal_entries` | DB4 |
| Hilfeseiten | `Helios.Modules.SystemAdmin`, `system_admin` | `help_pages` | DB6 |
| Lesemodelle der Kacheln | `Helios.Modules.Dashboard.Application/Tiles/` | keine | DB3 |
| Anordnung der Kacheln je Benutzer (geschlossen, vergrössert, Mitteilungen eingeklappt) | Browser (`localStorage`, Schlüssel `helios.dashboard:<Firma>:<Benutzer>`) | – | DB5 |

### 3.2 Kachelkatalog (Code, `…Dashboard.Domain/Tiles/`)

```csharp
public enum DashboardTile { PendingOffers = 1, PendingTasks = 2, ScheduledTasks = 3, Utilisation = 4, Birthdays = 5,
    RentStock = 6, PendingClaims = 7, Absences = 8, OpenDossiers = 9 }          // Nummer = intDashboardEntityID
public enum GraceMeaning { None = 0, DaysBack = 1, DaysAround = 2, DaysAhead = 3 }
public sealed record DashboardTileInfo(DashboardTile Tile, string DefaultTitle, int DefaultGraceDays, GraceMeaning Meaning,
    int MaxGraceDays, string LegacyToolWindow);
public static class DashboardTiles { public static IReadOnlyList<DashboardTileInfo> All { get; } public static DashboardTileInfo Get(DashboardTile tile); }
```

| Kachel | Vorgabe-Titel | Bedeutung der Karenz | Vorgabe | Höchstwert | Herkunft der Nummer |
|---|---|---|---|---|---|
| 1 | Pendente Offerten | Tage zurück | 30 | 3650 | `ID:72` |
| 2 | Pendente Aufträge | Tage zurück | 30 | 3650 | `ID:109` |
| 3 | Disponierte Aufträge | Tage zurück | 30 | 3650 | `ID:512` |
| 4 | Dispoauslastung | Tage voraus | 5 | 92 | `OP:69`, `PD:326-334` |
| 5 | Geburtstage | Tage vor und nach | 5 | 180 | `ID:560` |
| 6 | Mietmaterialbestände | ohne Wirkung | 0 | 0 | `DB:1166-1182` |
| 7 | Pendente Schadenfälle | Tage zurück | 30 | 3650 | `ID:620` |
| 8 | Absenzen MA/Fahrzeuge | ohne Wirkung | 0 | 0 | `DB:1149-1165` |
| 9 | Dossier / Rechnung | Tage zurück | 30 | 3650 | `ID:662` |

Vorgaben 30 (Annahme: Vorgabe der Spalte im Client, `DT:` `DashboardUser.intDayGracePeriod`
`defaultvalue 30`) und 5 (`ID:560`, `PD:326`). Die Übernahme ersetzt Titel und Vorgabe aus
`xst_DashboardEntity` (`strDescr`, `intDayGracePeriod`), deren Inhalt nicht vorliegt (7). Höchstwert
der Kachel 4: Grenze von `GetPlanningDayParts` (Ende höchstens 92 Tage nach Beginn,
`H/src/Modules/Helios.Modules.Disposition/Helios.Modules.Disposition.Domain/Rules/CapacityCalculator.cs:189`,
`:207`; DE5 8.5). Den Titel der Kachel setzt das Original aus `strDescr` (`DB:1121-1125`).

### 3.3 `TileDefinition` (Tabelle `dashboard.tile_definitions`)

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `TenantId`, `Tile` | Mandant, `int` | Schlüssel | `xst_DashboardEntity.intDashboardEntityID` |
| `Title` | `string` (100) | ja | `strDescr`; ohne Zeile der Vorgabe-Titel |
| `DefaultGraceDays` | `int?` | nein | `intDayGracePeriod`; leer = Vorgabe des Katalogs |
| `LegacyToolWindow` | `string` (50) | nein | `strToolWindow` (nur zur Kontrolle der Übernahme) |

Kein Pflegebefehl: das Original hat keinen Schreiber (`T/xst_DashboardEntity.sql:5`).

### 3.4 `UserTileSetting` (Aggregat, Tabelle `dashboard.user_tile_settings`)

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `Id` | `Guid` | ja | neu |
| `UserId` | `Guid` | ja | `intUserID` (Benutzer über `LegacyId`) |
| `Tile` | `DashboardTile` (`int`) | ja | `intDashboardEntityID` (1 bis 9) |
| `IsShown` | `bool` | ja | `IsShow` («Berechtigt») |
| `GraceDays` | `int?` | nein | `intDayGracePeriod`; leer = Vorgabe (3.3) |
| `LegacyId` | `Guid?` | nein | `intUserDashboardID` (`uniqueidentifier`) |
| Änderungsangaben, Versionsmarke | | | |

Eindeutig: `(TenantId, UserId, Tile)`. Fehlt eine Zeile, gilt «nicht berechtigt» mit Vorgabe-Karenz
(R-05). Methoden: `Create(Guid userId, DashboardTile tile, bool isShown, int? graceDays)`,
`Change(bool isShown, int? graceDays)`; beide prüfen 0 ≤ Karenz ≤ Höchstwert (3.2).

### 3.5 `DashboardSettings` (Tabelle `dashboard.settings`, eine Zeile je Mandant)

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `UtilisationFunctionId` | `Guid?` | nein | dritte Spalte der Dispoauslastung; Übernahme: Funktion mit altem Schlüssel 9 (`XD:519`, Legendenname `legGeneral.Legend.Packer`); leer = nur Personen und Fahrzeuge |

### 3.6 `AddressJournalEntry` (Aggregat, Tabelle `address.journal_entries`, Paket DB4)

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `Id` | `Guid` | ja | neu |
| `AddressId` | `Guid` | ja | `intAddrID`; im Dashboard die Adresse der Offerte (F-12) |
| `ActivityNumber` | `int?` | nein | `intJournalTyp` (Typ 1410: 1 Protokoll, 2 Termin vereinbaren, 3 Termin verschieben, 4 Gespräch mit Kunde, 5 Korrespondenz mit Kunde, 6 Aktivität erledigt, 7 Reserve; `TM:`); 0 → leer |
| `ContextKind` | `int?` | nein | `intContextTyp` (Typ 1422: 1 Dossier, 10 Offerte, 15 Auftrag, 25 Disposition, 35 Rechnung); bei `intDataID` 0 → leer (N-11) |
| `RecordId` | `Guid?` | nein | `intDataID` → Beleg über dessen `LegacyId`; nicht übernommen → leer |
| `ContextNumber` | `string` (30) | nein | Belegnummer als Text. Im Original keine Spalte: `usp_ADDR_GetAddressJournal` berechnet sie beim Lesen aus dem Beleg (`AJ:62-71`). Der Nachbau speichert sie (Annahme), weil Offerten und Rechnungen vor 2020 nicht übernommen sind (Reg. C-044, C-067) und ihre Nummer sonst verloren ginge; setzt der Aufrufer beim Anlegen |
| `ResponsibleUserId` | `Guid?` | nein | `intResponsibleUserID` («Sachbearbeiter») |
| `EntryDate` | `DateOnly` | ja | `dtmEntryDate` («Ausführungsdatum») |
| `NextContactDate`, `ReminderDate` | `DateOnly?` | nein | `dtmNextContactDate`, `dtmReminderDate`; 01.01.1900 → leer |
| `MeetingTimeFrom`, `MeetingTimeTo` | `TimeOnly?` | nein | `dtmMeetingTime(End)` («Zeitraum» der Adressmaske, `XA:1173-1175`); 00:00 → leer |
| `StatusNumber` | `int?` | nein | `intStatus` (Typ 1418: erfasst, in Bearbeitung, abgeschlossen) |
| `Title` | `string` (200) | nein | `strTitle` |
| `Description` | `string` (4000) | nein | `strDescription` (RTF) als reiner Text |
| `LegacyId` | `int?` | nein | `intAddrJournalID` |
| Änderungsangaben (mit Name des Erfassers), Versionsmarke | | | `intCreatedBy` usw. |

Angezeigter Titel: `Title`, sonst je Anwendung «Offerte», «Auftrag», «Disposition», «Rechnung», sonst
leer (`AJ:82-92`). Indizes: `(tenant_id, address_id, created_at desc)`, `(tenant_id, context_kind,
record_id)`.

### 3.7 `HelpPage` (Aggregat, Tabelle `system_admin.help_pages`, Paket DB6)

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `Id` | `Guid` | ja | neu |
| `Title` | `string` (200) | ja, je Mandant eindeutig unter nicht gelöschten | `Page/@name` |
| `Category` | `int` | ja | 1 «Info», 2 «Hilfe» (`Page/@category`: Info, Help) |
| `SortOrder` | `int` | ja | Reihenfolge im Namensraum × 10 |
| `IsStartPage` | `bool` | ja | Seite «Index»; höchstens eine |
| `Body` | `string` (RichText, 200'000) | nein | `Html[@lang='de-DE']/@content` über `RichText.Sanitize` |
| `PlainText` | `string` | abgeleitet | für die Suche, beim Speichern gebildet |
| `LegacyName` | `string?` | nein | Name im Altsystem |

Je Mandant (Annahme; das Original teilt die Hilfe über die gemeinsame SYS-Datenbank mit Fine Art).

### 3.8 Verweise über Modulgrenzen (nur Ids)

Benutzer (`UserId`, Kürzel), Bereich (`DepartmentId`), Offerte, Auftrag, Etappe, Schadenfall, Dossier,
Kunde, Adresse, Mitarbeiter, Fahrzeug, Funktion, Artikel: nur als `Guid`. Gespeichert werden davon im
Dashboard nur `UserId` und `UtilisationFunctionId`, im Journal `AddressId`, `RecordId`,
`ResponsibleUserId`.

---

## 4. Regeln und Rechnungen

### 4.1 Gemeinsame Regeln aller Kacheln

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-01 | **Bereich** ist der Bereich des angemeldeten Benutzers in der Firma (`UserOptionDto.DepartmentId`). Ohne Bereich zeigen die Kacheln 1 bis 9 den Hinweis «Ihnen ist kein Bereich zugeordnet». | `XD:78`, `:97`, `:119` (`%COMPANYDEPARTMENT%`) |
| R-02 | **Benutzerkreis** = der Benutzer und alle Benutzer, die er vertritt (`GetRepresentedUserIds`; gelöschte Zuordnungen zählen nicht, Reg. A-025). Ein Beleg gehört dazu, wenn Sachbearbeiter, Berater oder Verkäufer im Kreis liegt. | `ID:45-54`, `:93-95` |
| R-03 | **Leere Rolle:** Das Original nimmt `0` in den Kreis auf; ein Beleg mit leerer Rolle erscheint deshalb bei allen Benutzern des Bereichs. Übernommen wie im Original (Annahme; kein Entscheid nötig, weil das Verhalten absichtlich aussieht und abschaltbar bleibt): Einstellung `IncludeUnassignedResponsibles`, Vorgabe `true`; leer heisst im Nachbau `null`. Gezählt: alle 9'808 offenen Offerten tragen alle drei Rollen und eine Adresse (`EX/tblQuotation.json`); bei den 73'639 nicht gelöschten Dossiers tragen 341 beim Verkäufer, 65 beim Berater und 13 beim Sachbearbeiter `0` (wirkt im Original), 7 beim Berater und 25 beim Sachbearbeiter `NULL` (wirkt im Original nicht; im Nachbau ebenfalls leer, also neu mitgezählt) (`EX/tblProject.json`). | `ID:46`, `QL:39` |
| R-04 | **Karenz** gilt nach 3.2: Beginn = heute − Karenz (Tage zurück), Fenster heute ± Karenz (Geburtstage), Ende = heute + Karenz (Dispoauslastung). «Heute» ist das Datum des Servers. | `ID:72`, `:560-563`, `OP:69` |
| R-05 | **Freigabe:** Eine Kachel erscheint nur mit `IsShown`. Ohne Zeile gilt «nicht berechtigt», Karenz = Vorgabe (3.3; Abweichung N-20: im Original bleibt die Kachel ohne Zeile sichtbar, `DB:1121-1129` schliesst nur bei `IsShow = 0`). Abfragen einer nicht freigegebenen Kachel lehnt der Server ab (`dashboard.tile.not_released`). Ausnahme Kachel 4: ihre Zahlen liefert die Disposition (`GET api/v1/disposition/planning/day-parts`, nur Anmeldung); dort prüft niemand die Freigabe (`PlanningQueries.cs:24-32` der Disposition, Angebot DE5 6.4); die Oberfläche fragt sie nur ab, wenn `GetDashboard` die Kachel freigibt. | `DB:1121-1129`; `UD:32-49` (F-11) |
| R-06 | **Rechte:** Maske `dashboard.board.view`. Zusätzlich verlangen die Daten der Kacheln 1 das Leserecht der Offerte (`quotation.offers.view`), 2, 3 und 7 das des Auftrags (`order.orders.view`), 9 das des Dossiers (`project.dossiers.view`); fehlt es, zeigt die Kachel «Keine Berechtigung». Kacheln 4, 5, 6, 8 verlangen nur das Recht der Maske (Annahme, Frage 2). | neu (N-03) |
| R-07 | **Grenze:** höchstens 500 Zeilen je Kachel (`DashboardOptions.MaxRows`); mehr meldet die Kachel mit «Mehr als 500 Einträge – Karenz verkleinern». Die Module liefern `Limit + 1`. | neu |
| R-08 | **Kunde** einer Zeile: Name, Vorname, PLZ und Ort der Hauptadresse des Kunden, wenn deren Name nicht leer ist, sonst der Adresse des Belegs; ohne Sesam-Nummer (Reg. D-029); Leerstellen zusammengefasst. Das Original lässt bei der Offerte die PLZ der Kundenadresse weg (`ID:78`). | `ID:78`, `:219`, `:522`, `:629`, `:669` (N-09) |
| R-09 | **Reihenfolge** je Kachel nach 4.2; bei Gleichstand Nummer des Belegs, dann Etappe. | |

### 4.2 Auswahl je Kachel (Entscheidungstabelle)

| Kachel | Auswahl | Sortierung | Fundstelle |
|---|---|---|---|
| 1 Pendente Offerten | nicht gelöscht; Bereich; Status < 11; Benutzerkreis (Sachbearbeiter, Berater, Verkäufer); `OfferDate` ≥ Beginn; **ohne** Offerten mit einem nicht gelöschten Journaleintrag der Anwendung 10 und «wieder anzeigen am» nach heute – ausser «alle offenen Offerten anzeigen» ist angekreuzt. Betrag = `OfferTotals.TotalExclVat` (alt `decGrossFlatRate`, OE 3.4) | Offertdatum | `ID:39`, `:85-103`; `QL:39`, `:63-124` |
| 2 Pendente Aufträge | Auftrag nicht gelöscht, Bereich des Auftrags; Etappe nicht gelöscht, Status 15 bis 24, «In Disposition anzeigen»; Benutzerkreis über den Auftrag; Etappe `DateFrom` ≥ Beginn (ohne obere Grenze). Hinweis nach R-20 | Datum, Auftrag, Etappe | `ID:211-242` |
| 3 Disponierte Aufträge | wie 2, aber Status 25 bis 29, Auftrag mit Dossier, höchster Status der nicht gelöschten Positionen < 30 oder keine Position (F-03) | Datum, Etappe | `ID:300-355`, `:514-554` |
| 4 Dispoauslastung | `GetPlanningDayParts(heute, heute + Karenz, Bereich)`; gezeigt die Spalten `persons`, `vehicles` und die Funktion aus 3.5; 0 bleibt leer | Tag | `XD:85-100`; `PD:316-334`; DE5 6.4 |
| 5 Geburtstage | aktive, nicht gelöschte Mitarbeiter des Bereichs mit Geburtsdatum; Geburtstag im Fenster heute ± Karenz (R-21); Name «Vorname Name» | Datum im Fenster, Name | `ID:570-608` |
| 6 Mietmaterialbestände | aktive Artikel der Artikelgruppen Art 3 und 9 ohne «Lagermiete» der Firma, Menge = Bestand in den Lagern des Bereichs (`FN/udf_ITEM_GetItemStockQty.sql:19-28`), auch 0 | Artikelnummer | `RA:200-224` |
| 7 Pendente Schadenfälle | Auftrag nicht gelöscht (F-06), Bereich des Auftrags (N-15); Status < 3; Benutzerkreis über den Auftrag; Schadendatum ≥ Beginn (ohne Datum: nicht) | Schadendatum | `ID:623-651` |
| 8 Absenzen MA/Fahrzeuge | Tag = gewählter Tag (Vorgabe heute); Absenzen aktiver, nicht gelöschter Mitarbeiter bzw. Fahrzeuge des Bereichs an diesem Tag; Art nach R-23 | Mitarbeiter vor Fahrzeugen, Name | `RL:30-82` |
| 9 Dossier / Rechnung | nicht gelöscht, aktiv, Bereich, Nummer > 20'000'000, ohne nicht gelöschte Rechnung mit Nummer > 0 (F-07), Benutzerkreis, `CreatedOn` ≥ Beginn (alt `dtmDateFrom`, `ID:691`), `ClosingDate` leer oder ≥ heute (alt `dtmFirstWorkingDate`, DO 3.2, `ID:694-695`); Kunde nur aus der Kundenadresse (`ID:669`). Gezählt: 73'432 von 73'639 nicht gelöschten Dossiers tragen eine Nummer > 20'000'000 (`EX/tblProject.json`) | Dossiernummer | `ID:665-697` |

### 4.3 Rechnungen und Hinweise

**R-20 Unstimmigkeit einer pendenten Etappe** (`ID:111-220`):

```
S  = Σ Menge der nicht gelöschten Positionen der Etappe, deren Artikel eine Funktion des Mitarbeiters
     der Art 1 nennt (ItemFunctionsDto.EmployeeFunctionId, Funktion mit Kind = 1)     – null ohne solche Position
B  = Σ Menge der nicht gelöschten Bedarfszeilen der Etappe                             – null ohne Bedarf
M  = Anzahl Positionen mit Artikelgruppe Art 3 oder 9 ohne «Lagermiete» und ohne Buchung im Lagerjournal,
     nur für Etappen mit DateFrom ≤ morgen                                               – 0 ohne Lager
Hinweise:  S = null → «keine Personal-Positionen»;  B = null → «kein Bedarf»;  S ≠ B → «Bedarf ≠ Positionen»;
           M > 0 → «M Mietartikel nicht gescannt»
Rot, sobald ein Hinweis besteht.
```

Das Original rechnet `T3 = S − B + M` und prüft nur `T3 = 0` (F-01). Ohne Lager (Port
`IDashboardWarehouse` nicht verfügbar) entfällt der Mietartikel-Hinweis; die Kachel zeigt das im Kopf
(«Mietartikel-Prüfung folgt mit dem Lager»).

**R-21 Geburtstag im Fenster** (`ID:605-608`): Für `from = heute − k`, `to = heute + k`: der Geburtstag
im Jahr von `from`, sonst im Jahr von `to`, sofern er in `[from, to]` liegt. 29. Februar in einem
Jahr ohne Schalttag: 28. Februar (Verhalten von `DATEADD`, Annahme). Gezeigt wird dieses Datum
(F-08), fett, wenn es heute ist (`DB:1091-1104`). Ein Mitarbeiter ohne Geburtsdatum erscheint nicht (im
Original gilt dann 01.01.1900, `ID:583`, und er erscheint, wenn das Fenster einen 1. Januar enthält;
vermutet, Teil von F-08).

**R-22 Hinweis «Bestellung» der disponierten Etappe** (`ID:529-536`): Zeile 1 «TT.MM.JJJJ[ – TT.MM.JJJJ],
Depot: hh:mm – hh:mm, Kunde: hh:mm – hh:mm»; dann je Etappenadresse «Ladeadresse:» (Art 1) bzw.
«Abladeadresse:» mit Strasse, PLZ Ort, Stockwerk, Distanz, Lift, Bemerkung (`ID:460-479`); dann je
Zuteilung «Funktion: Name», bei keiner «keine Ressourcen» (`ID:378-400`, `:483-486`). Nicht gelöschte
Zuteilungen aller Ressourcenarten (F-04), geordnet nach der Art der Funktion absteigend (Fahrzeugtypen
vor Funktionen), dann nach deren Sortierung, dann Name (`ID:368-373`). Der Server liefert die Teile
strukturiert, die Oberfläche setzt den Text. Abgefragt wird nur eine Etappe, die nach Bereich und
Benutzerkreis in Kachel 3 stehen darf; sonst «nicht gefunden» (`dashboard.tip.not_found`, neu).

**R-23 Art einer Absenz:** Mitarbeiter: Typ 1024 nur für Benutzer mit `disposition.board.view` oder
Administratoren, sonst «Absenz» (Reg. C-032, C-053; gebaut in `ListBoardStaffLeaves`); Fahrzeuge:
Typ 1155 für alle. Bemerkungen nie. Zeit leer → «ganzer Tag».

**R-24 «Wieder anzeigen am»:** Eine Offerte fehlt in Kachel 1, solange es zu ihr einen nicht gelöschten
Journaleintrag mit `ContextKind = 10`, `RecordId = Offerte` und `ReminderDate > heute` gibt
(`ID:96-101`). Das Kästchen «alle offenen Offerten anzeigen» hebt nur diese Regel auf (`QL:98-124`).

### 4.4 Kundenkontakt-Journal (Paket DB4)

| Nr. | Regel |
|---|---|
| R-30 | Anlegen aus Kachel 1: `ContextKind` 10, `RecordId` = Offerte, `ContextNumber` = Offertnummer, `AddressId` = Adresse der Offerte (sonst Hauptadresse des Kunden; ohne beide: abgelehnt `address.journal.address_required`), Sachbearbeiter = Benutzer, `EntryDate` = heute, übrige Daten leer (`XD:4-21`). |
| R-31 | Pflicht: `AddressId`, `EntryDate`. «Nächster Kontakt» und «wieder anzeigen am» sind frei wählbar, auch vor dem Ausführungsdatum (das Original prüft nichts, Annahme). `MeetingTimeTo` ≥ `MeetingTimeFrom`, wenn beide gesetzt. Titel höchstens 200, Beschreibung höchstens 4'000 Zeichen. |
| R-32 | Rechte: Lesen mit `address.addresses.view` **oder** dem Leserecht der Anwendung (1 `project.dossiers`, 10 `quotation.offers`, 15 `order.orders`, 25 `disposition.board`, 35 `invoice.invoices`, je `.view`); Anlegen und Ändern entsprechend `.edit`; Löschen `.delete` (Annahme; im Original genügt die Maske). |
| R-33 | Liste zu einem Beleg: alle nicht gelöschten Einträge mit dieser Anwendung und diesem Beleg; zu einer Adresse: alle ihre Einträge, auch ohne Sachbearbeiter oder Beleg (F-19); jüngste zuerst (`AJ:112`). |
| R-34 | Löschen wirkt (F-13); weich gelöscht, mit Änderungsangaben. |

### 4.5 Dashboard / Benutzer, Hilfe, Info, Anpassen

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-40 | Benutzerliste: nicht gesperrte Benutzer der Firma, nach Name; Suche und Blättern auf dem Server (50 je Seite). | `UD:52-74` (`IsUserLocked = 0`) |
| R-41 | Speichern nimmt eine Liste von Änderungen; jede ist wiederholbar und trägt die Versionsmarke der Zeile (leer = neu). Eine veraltete Marke lehnt die ganze Liste ab. Karenz 0 bis Höchstwert, leer = Vorgabe. | neu |
| R-42 | «Funktion (Dispoauslastung)»: wählbar sind aktive Funktionen der Art 1 «Funktion» und 4 «Fahrzeugtyp» (`ListResourceFunctionOptions(IncludeInactive: false)`, gefiltert auf `Kind` 1 oder 4, wie die Auswahl des Originals `[intVariety] IN (1,4)`, `XD:235`); leer erlaubt. Nur mit `dashboard.users.edit`. | `XD:26-34`, `:235`; Einstellung neu (3.5) |
| R-43 | Hilfe lesen: jede Anmeldung (Original: Menüpunkt ohne Rechte, `H/docs/masken/anmeldung-und-menue.md` «Übernahme»). Bearbeiten: `system.administrator`; der Menüpunkt «Hilfe Editor» ist nur für Administratoren sichtbar (`XM:5`). | |
| R-44 | Suche der Hilfe: Teilwort in Titel und Text, ohne Gross-/Kleinschreibung, auf dem Server; höchstens 50 Treffer mit Ausschnitt (60 Zeichen um den ersten Treffer). | `XH:213-218` |
| R-45 | Info: Benutzer (Anzeigename und Anmeldename), Firma, Bereich, Rolle, Administrator, Sprache «Deutsch», Umgebung (`environmentLabel`, leer → «Produktion»), Version des Servers (`AssemblyInformationalVersion` der Startassembly). | `XI:32-40` |
| R-46 | Anpassen: «Passwort ändern» öffnet den vorhandenen Dialog (`H/web/src/features/auth/ChangePasswordDialog.tsx`). | `CM:170-182` |

### 4.6 Vermutete Fehler des Originals (aus dem Code gelesen, nicht an Daten geprüft)

| Nr. | Befund | Fundstelle | Nachbau |
|---|---|---|---|
| F-01 | Nicht gescannte Mietartikel werden zur Differenz Positionen − Bedarf addiert; ein Fehlbestand an Personal kann sie aufheben (`T3 = 0`), die Etappe gilt dann als richtig. | `ID:186-208`, `:220` | getrennte Hinweise (R-20) |
| F-02 | Disponierte Aufträge: gelöschte Etappen werden nicht ausgeschlossen. | `ID:343-355` | nur nicht gelöschte |
| F-03 | Disponierte Aufträge: der höchste Positionsstatus zählt gelöschte Positionen mit; Etappen ohne Position erscheinen nie (`MAX` = NULL). | `ID:350` | nur nicht gelöschte; ohne Position gilt «< 30» |
| F-04 | Hinweis: gelöschte Fahrzeug-Zuteilungen erscheinen (Löschfilter nur bei Mitarbeitern), Agentur-Ressourcen fehlen. | `ID:388-400` | alle nicht gelöschten Zuteilungen, alle Arten |
| F-05 | Hinweis: der Bedarfstext wird gerechnet, aber nie gezeigt; die Liste wird vorab auf «Datum bis − 1 Monat» begrenzt, eine Karenz über einen Monat wirkt nicht. «Datum bis» ist das Datumsfeld der Kachel 6 (`XD:81`, `:524`): wer es dort verstellt, verschiebt nach dem nächsten «Aktualisieren» auch die untere Grenze der Kachel 3. | `ID:413-439`, `:498-536`; `:354` | Bedarfstext weggelassen (W-06); nur die Karenz begrenzt |
| F-06 | Schadenfälle gelöschter Aufträge erscheinen. | `ID:637-643` | nur nicht gelöschte Aufträge |
| F-07 | Gelöschte Rechnungen zählen als «fakturiert». | `ID:677-682` | nur nicht gelöschte |
| F-08 | Geburtstage: angezeigt wird immer das laufende Jahr; die Bedingung für den Jahreswechsel ist nie wahr. Mitarbeiter ohne Geburtsdatum (`ISNULL(…, '')` = 01.01.1900) erscheinen, sobald das Fenster einen 1. Januar enthält. | `DB:1041-1071`, `:1054`; `ID:583`, `:605-606` | Datum im Fenster (R-21); nur mit Geburtsdatum |
| F-09 | Absenzen: Schlüssel der Fahrzeuge = Absenz + 10'000, kollidiert mit Schlüsseln der Mitarbeiter-Absenzen (284'020 Zeilen, Reg. C-032). | `RL:61` | Art + Id |
| F-10 | «Datum bis» der Mietmaterialbestände wirkt seit 09.01.2024 nicht mehr; die Berechnung je Auftrag läuft und wird verworfen. | `RA:62-191`, `:216-218` | Feld weggelassen (W-05) |
| F-11 | Ohne Zeile in `tblUserDashboard` ergibt die Karenz NULL: die Kacheln 1, 2, 3, 7 und 9 bleiben leer, die Dispoauslastung erhält kein Ende (`OP:69`); Geburtstage gelten mit 5 Tagen (`ID:560`), Mietmaterial und Absenzen hängen nicht an der Karenz. Die Kachel selbst bleibt sichtbar (`DB:1121-1129` schliesst nur bei `IsShow = 0`). `usp_DASH_GetUserDashboard` fügt beim Lesen Zeilen für alle Benutzer aller Firmen ein (auch gesperrte und gelöschte), mit «Berechtigt» 0, Karenz 0 (nicht NULL, die Vorgabe der Kachel greift danach nie) und der Firma des Lesenden, aber nur für ganz neue Benutzer oder ganz neue Kacheln; Lücken dazwischen bleiben. | `ID:56-72`, `:560`; `UD:32-49`; `DB:1121-1129` | R-05 (N-20); kein Schreiben beim Lesen |
| F-12 | Ein Journaleintrag aus dem Dashboard erhält keine Adresse; `usp_ADDR_GetAddressJournal` zeigt nur Einträge mit Adresse – der Eintrag ist danach unsichtbar, wirkt aber auf «wieder anzeigen am». | `XD:5-21`; `AJ:107` | Adresse der Offerte (R-30) |
| F-13 | Löschen eines Journaleintrags (weiches Löschen) setzt der Trigger sofort auf `U` zurück; der Eintrag bleibt. | `TR:11`, `:20-21`; A05 6 | Löschen wirkt (R-34) |
| F-14 | `IF @intDataID = 0 SET @intDataID = 0` statt `NULL`. | `AJ:47-48` | ohne Belang |
| F-15 | Ohne Mitteilung bleiben nach «Aktualisieren» die alten Reiter stehen. | `DB:1015-1036` | Liste immer neu |
| F-16 | Dispoauslastung: Beginn = Zeitpunkt, zu dem das Programm die Klasse zum ersten Mal lädt (statisches Feld; bleibt bis zum Neustart), Ende rechnet der Server mit `TOP 1` ohne Löschfilter; die Zahl der angezeigten Tage nimmt der Client aus der Karenz ohne Vorgabe (`ISNULL(…, 0)`, `ID:739`). | `PD:151-153`, `:299`, `:326-334`; `OP:69` | heute bis heute + Karenz bei jedem Laden |
| F-17 | Banner «Zugriffsberechtigungsverwaltung» in «Dashboard / Benutzer». | `XU:113` | «Dashboard / Benutzer» |
| F-18 | Nach «alle offenen Offerten anzeigen» zählen gelöschte Stellvertretungen. | `QL:41-47` | bereits berichtigt (Reg. A-025) |
| F-19 | `usp_ADDR_GetAddressJournal` vergleicht ohne Parameter jede Spalte mit sich selbst (`x = ISNULL(@p, x)`); Einträge mit leerem Sachbearbeiter, leerem Beleg oder leerer Anwendung (NULL) erscheinen deshalb nie, auch nicht in der Adressmaske. | `AJ:109-111` | R-33: alle nicht gelöschten Einträge |

### 4.7 Reine, getestete Funktionen (`…Dashboard.Domain/Rules/`, Paket DB3)

```csharp
public static class GraceWindow
{
    public static DateOnly Back(DateOnly today, int days);                       // today − days
    public static (DateOnly From, DateOnly To) Around(DateOnly today, int days);
    public static DateOnly Ahead(DateOnly today, int days);
}
public static class BirthdayWindow
{
    public static DateOnly? Occurrence(DateOnly birthDate, DateOnly from, DateOnly to);   // R-21
}
[Flags] public enum PendingTaskIssues { None = 0, NoStaffPositions = 1, NoRequirements = 2, StaffMismatch = 4, UnscannedRentItems = 8 }
public static class PendingTaskCheck
{
    public static PendingTaskIssues Evaluate(decimal? staffFromPositions, decimal? requiredStaff, int unscannedRentItems);   // R-20
}
public static class ResponsibleCircle
{
    public static bool Matches(IReadOnlySet<Guid> circle, bool includeUnassigned, Guid? clerk, Guid? consultant, Guid? sales);   // R-02, R-03
}
public static class CustomerLabel
{
    public static string Format(string name, string firstName, string zip, string city);                  // R-08
    public static string Choose(string? customerAddressLabel, string? recordAddressLabel);
}
```

Pflichtfälle der Tests: `Back(26.11., 0)` = 26.11.; Fenster 28.12.–07.01. mit Geburtstag 02.01. →
02.01. des Folgejahrs; 29.02. im Jahr ohne Schalttag → 28.02.; Fenster ±0 nur heute;
`Evaluate(5, 5, 0)` = keine, `(5, 4, 0)` = StaffMismatch, `(null, 3, 0)` = NoStaffPositions,
`(5, null, 0)` = NoRequirements, `(null, null, 0)` = beides, `(5, 5, 2)` = UnscannedRentItems,
`(3, 5, 2)` = StaffMismatch | UnscannedRentItems (Original: keine, F-01); `Matches` für jede Rolle,
mit einer leeren Rolle bei `includeUnassigned` true und false, ohne Treffer.

---

## 5. Abläufe und Aktionen

### 5.1 Dashboard

| Aktion | Vorbedingung | Wirkung | Nebenwirkung |
|---|---|---|---|
| Öffnen nach der Anmeldung | neue Sitzung (keine gespeicherten Reiter), Menü gibt `Dashboard` frei | der Rahmen öffnet den Reiter «Dashboard» einmal (N-01); ohne Recht bleibt die Startseite | – |
| Öffnen über Geschäft › Dashboard | `dashboard.board.view` | `GET api/v1/dashboard` (Einstellungen, Zeiträume, Verfügbarkeit), danach jede freigegebene, nicht geschlossene Kachel für sich | – |
| Aktualisieren | – | alle Kacheln und Mitteilungen neu | – |
| Zurücksetzen | – | lokale Anordnung löschen (geschlossene Kacheln, vergrösserte Kachel, eingeklappte Mitteilungen), Datum der Absenzen auf heute, alle Kacheln neu laden (Original: Layoutdateien löschen, Daten neu, «Datum bis» und «Datum» auf heute, `DB:661-742`) | – |
| Kachel schliessen (×) | – | Kachel bis «Zurücksetzen» ausgeblendet, nur in diesem Browser | – |
| Kachel vergrössern | – | Kachel füllt die Maske; Escape oder erneuter Klick stellt zurück (ersetzt Andocken) | – |
| Doppelklick oder Enter auf Zeile | Recht der Zielmaske (prüft deren Server) | `openScreen('Quotation' / 'Order' / 'Project', { recordId })`; Schadenfall öffnet den Auftrag (`DB:853-882`) | – |
| «alle offenen Offerten anzeigen» | – | Kachel 1 neu mit `showAll=true` (R-24) | – |
| Datum der Absenzen | – | Kachel 8 für diesen Tag neu | – |
| Hinweis «Bestellung» | Zeiger oder Fokus auf Zeile der Kachel 3 | `GET …/scheduled-tasks/{taskId}/tip`, im Speicher der Sitzung behalten | – |
| Rechtsklick, Kontextmenü-Taste oder Leistenknopf «Aktivitäten …» auf Offerte | Zeile gewählt | Dialog «Kundenkontakt Aktivitäten» (5.2) mit `addressId = row.addressId ?? row.customerAddressId`; ohne beide ist «Hinzufügen» gesperrt mit dem Hinweis «Die Offerte hat keine Adresse.» | nach dem Schliessen Kachel 1 neu, wenn `onChanged` kam |

### 5.2 Dialog «Kundenkontakt Aktivitäten» (DB4 baut, DB5 öffnet)

| Aktion | Vorbedingung | Wirkung |
|---|---|---|
| Öffnen | Offerte gewählt | `GET api/v1/address/journal?context=10&recordId={offerId}`; Kopf: Offertnummer, Name/Firma |
| Hinzufügen | Recht nach R-32 | neuer Entwurf nach R-30 in den Einzelheiten |
| Speichern (Ctrl+S) | Pflichtfelder | `POST` bzw. `PUT {id}` mit Versionsmarke |
| Löschen | Recht `.delete` | Rückfrage, `DELETE {id}?version=` |
| Suchfeld / Finde Nächstes | – | wählt den nächsten Eintrag, dessen Titel oder Beschreibung den Text enthält (in der geladenen Liste) |
| Aktualisieren | – | Liste neu |
| Schliessen | ungespeicherte Änderung → Rückfrage | `onChanged()`, wenn etwas gespeichert oder gelöscht wurde |

### 5.3 Dashboard / Benutzer

Reiter «Anwendung»: Kachel wählen → `GET api/v1/dashboard/settings/by-tile/{tile}?search=&page=`;
Kästchen «Berechtigt» und Feld «Karenz» ändern, die Änderungen sammeln sich über alle Seiten; bei
Kachel 4 zusätzlich «Funktion (dritte Spalte)». Reiter «Benutzer»: Benutzer suchen und wählen →
`GET …/by-user/{userId}`. «Speichern» (Ctrl+S) → `PUT api/v1/dashboard/settings` mit allen
Änderungen; Wechsel von Reiter, Kachel oder Benutzer mit offenen Änderungen fragt nach;
`onDirtyChange` meldet sie dem Rahmen. «Aktualisieren» verwirft nach Rückfrage.

### 5.4 Benutzerhilfe und Hilfe Editor

`XSHelp`: links Reiter «Inhalt» (Liste nach Kategorie «Info», «Hilfe» und `SortOrder`) und «Suche»
(Suchfeld; «Suchen» erst mit Text wählbar wie `XH:81-85`; Treffer mit Ausschnitt; ohne Treffer «Es
wurden keine Einträge gefunden.» wie `XH:110`); rechts Titel und Text (`RichTextView`); eine gelöschte
oder unbekannte Seite meldet «Seite wurde nicht gefunden.» (`XH:109`). Leiste: Drucken (Druck des
Browsers, nur der Seitentext), Anfangsseite, Zurück, Vor (Verlauf innerhalb der Maske), Seitenanfang,
Aktualisieren. `XSHelpEditor` öffnet dieselbe Maske im Bearbeitungsmodus (nur Administratoren):
zusätzlich Neu (Dialog Titel, Kategorie), Speichern, Löschen (Rückfrage), Nach oben/Nach unten,
Kästchen «Startseite», Text mit `RichTextEditor`.

### 5.5 Info und Anpassen

Info: lädt `GET api/v1/system/info` und zeigt die Sitzung; nichts ist änderbar. Anpassen: Schaltfläche
«…» bei «Passwort ändern» öffnet den vorhandenen Dialog; nach dem Wechsel bleibt die Maske offen.

---

## 6. Schnittstellen zu gebauten Modulen

### 6.1 Was das Dashboard nutzt (gebaut, Signaturen im Code gelesen)

| Modul | Abfrage | Für |
|---|---|---|
| Systemverwaltung | `GetUserOption(Guid Id)`, `ListUserOptions(bool IncludeInactive = false, bool IncludeDeleted = false)`, `ListUserOptionsByIds(IReadOnlyList<Guid> Ids)` (`UserOptionDto` mit `Initials`, `DepartmentId`, `IsLocked`, `LegacyId`) | Bereich, Kürzel, Benutzerliste |
| Systemverwaltung | `GetRepresentedUserIds(UserId UserId)` (eigener Benutzer ohne Recht) | Benutzerkreis |
| Systemverwaltung (Oberfläche) | `GET api/v1/system/notices/current` (`noticesApi.current`), `typesApi.lookup(group, options)` | Mitteilungen; Texte der Typen 1024, 1155, 1342, 1410, 1418, 1422 |
| Kunde, Adresse | `ListCustomerOptionsByIds`, `ListAddressOptionsByIds` (je höchstens 200) | Kunde der Zeile (R-08) |
| Mitarbeiter | `ListBoardStaff(IReadOnlyList<Guid> DepartmentIds)`, `ListBoardStaffLeaves(DateOnly From, DateOnly To, IReadOnlyList<Guid> DepartmentIds)`, `ListBoardVehicleLeaves(…)`, `ListVehicleOptions(bool IncludeInactive, Guid? DepartmentId, Guid? FunctionId)`, `ListStaffMemberOptions(…)`, `ListAgencyEmployeeOptions(…)`, `ListAgencyVehicleOptions(…)`, `ListResourceFunctionOptions(int? Kind, ResourceFunctionTarget? Target, bool IncludeInactive)` | Absenzen, Namen der Zuteilungen, Funktionen |
| Artikel | `ListItemFunctionsByIds(IReadOnlyList<Guid> Ids)` (`ItemFunctionsDto.EmployeeFunctionId`) | R-20 |
| Disposition (Oberfläche) | `planningApi.dayParts({ from, to, departmentId })` → `GET api/v1/disposition/planning/day-parts` (nur Anmeldung) | Kachel 4 |
| Rahmen | `openScreen`, `ScreenProps`, Schlüssel `Quotation`, `Order`, `Project` | Sprünge |
| Anmeldung | `ChangePasswordDialog`, Sitzung (`SessionInfo`) | Anpassen, Info |

### 6.2 Was den Modulen noch fehlt (Paket DB2, je ein neuer Ordner, ohne Route, nur `ISender`, nur Anmeldung)

| Modul | Neu | Inhalt |
|---|---|---|
| Offerte | `ListDashboardOffers` | 4.2 Kachel 1 ohne Journal-Regel |
| Auftrag | `ListDashboardTasks`, `GetDashboardTaskTips`, `ListDashboardClaims` | Kacheln 2, 3, 7; Hinweis R-22 |
| Dossier | `ListDashboardDossiers` | Kachel 9 ohne Rechnungs-Regel |
| Rechnung | `ListInvoicedDossierIds` | Dossiers mit nicht gelöschter Rechnung mit Nummer > 0 |
| Mitarbeiter | `ListDashboardBirthdays` | aktive Mitarbeiter des Bereichs mit Geburtsdatum (das Fenster rechnet das Dashboard) |
| Adressen (DB4) | `ListSnoozedRecordIds`, Journal-API | R-24; Dialog |
| Lager | – (Modul ohne Inhalt; Entwurf `LE` liegt vor) | Kachel 6 und M aus R-20: Port mit Ersatz-Umsetzung, Kachel zeigt «folgt mit dem Lager». Späterer Adapter (nicht in dieser Welle): Bestand nach LE R-L51 über `GetItemStock(ItemIds, DepartmentId).AvailableInDepartment` (LE 6.5) für die aktiven Mietartikel aus dem Modul Artikel; «gescannt» = es gibt eine Lagerbewegung mit dieser `PositionId` (LE 3.3, Index `position_id`), dafür braucht das Lager dann eine neue Abfrage nach Positions-Ids |

Indizes, die DB2 prüft und im Bericht nennt, falls sie fehlen: Offerten `(tenant_id, department_id,
offer_date)` mit Status; Etappen `(tenant_id, status, date_from)` und Aufträge `(tenant_id,
department_id)`; Schadenfälle `(tenant_id, claim_date)`; Dossiers `(tenant_id, department_id,
created_on)`; Rechnungen `(tenant_id, dossier_id)`. Jede Abfrage ist auf Bereich, Benutzerkreis und
Zeitraum begrenzt (Auftrag: 422'000 Etappen, 1,25 Mio. Positionen in der lokalen Datenbank).

---

## 7. Übernahme der Altdaten

| Alt-Tabelle | Zeilen (Tabellenkopf) | Ziel | Befehl | Export |
|---|---|---|---|---|
| `xst_DashboardEntity` | 12 | `dashboard.tile_definitions` | `dashboard-tiles` | `dashboard-tiles.xst_DashboardEntity.sql` |
| `tblUserDashboard` | 8'508 | `dashboard.user_tile_settings` | `dashboard-tiles` (zweiter Teil) | `dashboard-tiles.tblUserDashboard.sql` |
| `tblAddressJournal` | 116'986 (20.32 MB) | `address.journal_entries` | `address-journal` | `address-journal.tblAddressJournal.sql` |
| `xst_Namespace.xmlHelp` (SYS) | 1 Namensraum, 13 Seiten | `system_admin.help_pages` | `help-pages` | vorhanden: `output/sys/XS_SYS_V250_Welti/namespace.json` |
| `tblTextDashboard` | 3 | bereits übernommen (`notices`) | – | – |

Export-Abfragen (nur lesend, Muster `H/tools/Helios.LegacyImport/exports/replacements.tblUserReplacement.sql`;
der Koordinator führt sie mit den Lese-Skripten aus und legt `<Tabelle>.json` in den Export-Ordner):

```sql
-- dashboard-tiles.xst_DashboardEntity.sql  (12 Zeilen; keine Personendaten)
SELECT XD.intDashboardEntityID, XD.strToolWindow, XD.strDescr, XD.intDayGracePeriod, XD.intCompanyID, XD.dbStatus
FROM dbo.xst_DashboardEntity AS XD
ORDER BY XD.intDashboardEntityID;

-- dashboard-tiles.tblUserDashboard.sql  (8'508 Zeilen; nur Schlüssel, Schalter, Zahlen)
SELECT UD.intUserDashboardID, UD.intUserID, UD.intDashboardEntityID, UD.IsShow, UD.intDayGracePeriod,
       UD.intCompanyID, UD.dbStatus, UD.dtmCreatedDate, UD.dtmUpdatedDate
FROM dbo.tblUserDashboard AS UD
ORDER BY UD.intUserID, UD.intDashboardEntityID, UD.dtmUpdatedDate;

-- address-journal.tblAddressJournal.sql  (116'986 Zeilen; Inhalte nie in den Bericht)
SELECT AJ.intAddrJournalID, AJ.intAddrID, AJ.intJournalTyp, AJ.intContextTyp, AJ.intDataID, AJ.intResponsibleUserID,
       AJ.dtmEntryDate, AJ.dtmNextContactDate, AJ.dtmReminderDate, AJ.dtmMeetingTime, AJ.dtmMeetingTimeEnd, AJ.intStatus,
       AJ.strTitle, AJ.strDescription, AJ.intCompanyID, AJ.dbStatus, AJ.intCreatedBy, AJ.dtmCreatedDate, AJ.intUpdatedBy, AJ.dtmUpdatedDate,
       CASE AJ.intContextTyp WHEN 10 THEN Q.strQuotationNo
                             WHEN 15 THEN CONVERT(varchar(20), O.intOrderNo)
                             WHEN 35 THEN CONVERT(varchar(20), IV.intInvoiceNo)
                             WHEN 1  THEN CONVERT(varchar(20), P.intrProjectNo) END AS strContextNumber,
       Q.intAddrID AS intQuotationAddrID
FROM dbo.tblAddressJournal AS AJ
LEFT JOIN dbo.tblQuotation AS Q ON AJ.intContextTyp = 10 AND Q.intQuotationID = AJ.intDataID
LEFT JOIN dbo.tblOrder     AS O ON AJ.intContextTyp = 15 AND O.intOrderID     = AJ.intDataID
LEFT JOIN dbo.tblInvoice   AS IV ON AJ.intContextTyp = 35 AND IV.intInvoiceID = AJ.intDataID
LEFT JOIN dbo.tblProject   AS P ON AJ.intContextTyp = 1  AND P.intProjectID   = AJ.intDataID
ORDER BY AJ.intAddrJournalID;
```

Befehle (Muster `H/tools/Helios.LegacyImport/NoticeImport.cs`, `ReplacementImport.cs`):

```
Helios.LegacyImport dashboard-tiles --dir <Export-Ordner> --tenant <guid> [--report] [--dry-run]
Helios.LegacyImport address-journal --dir <Export-Ordner> --tenant <guid> [--report] [--dry-run]
Helios.LegacyImport help-pages --dir "C:\Users\M Konrad\Desktop\Development\XS Analyzer\output\sys\XS_SYS_V250_Welti" --tenant <guid> [--report] [--dry-run]
```

**Reihenfolge:** `identity`, `departments`, `resource-functions`, `addresses`, `offers`, `orders`,
`dossiers`, `invoices` (alle gebaut bzw. in Welle 7) → `dashboard-tiles` → `address-journal` →
`help-pages`. Jeder Befehl ist wiederholbar (alter Schlüssel), ein zweiter Lauf ändert nichts.

**Zuordnung und Umsetzung:**

| Alt | Neu | Regel |
|---|---|---|
| `xst_DashboardEntity` 1 bis 9 | `TileDefinition` | `strDescr` leer → Vorgabe-Titel; `intDayGracePeriod` NULL → leer; Zeilen mit `dbStatus = 'D'` → Vorgabe; 11, 12, 13 nicht übernommen (W-03, W-04), gezählt |
| `intUserID` | `UserId` über `UserOptionDto.LegacyId` (`ListUserOptions(IncludeInactive: true, IncludeDeleted: true)`) | unbekannt (27 gelöschte Benutzer, Reg. D-008) → übersprungen, gezählt |
| `intDashboardEntityID` | `Tile` | 11, 12, 13 und unbekannte → übersprungen, gezählt |
| `IsShow`, `intDayGracePeriod` | `IsShown`, `GraceDays` | NULL bleibt leer; negativ → 0, über Höchstwert → Höchstwert, je gezählt; Karenz bei 6 und 8 → leer |
| doppelte Zeile je Benutzer und Kachel | eine | die mit dem jüngsten `dtmUpdatedDate`, übrige gezählt |
| Funktion mit `LegacyId` 9 | `DashboardSettings.UtilisationFunctionId` | fehlt → leer, gemeldet |
| `intAddrID` | `AddressId` über `LegacyId` der Adresse | 0/NULL bei Anwendung 10 → Adresse der Offerte (`intQuotationAddrID`); sonst übersprungen, gezählt (F-12) |
| `intContextTyp`, `intDataID` | `ContextKind`, `RecordId` | 10 → Offerte, 15 → Auftrag, 35 → Rechnung, 1 → Dossier über `LegacyId` (Annahme für 1: `intDataID` = `intProjectID`); nicht übernommen (Offerten und Rechnungen vor 2020, Reg. C-044, C-067) → `RecordId` leer, Nummer bleibt; `intDataID` 0 → `ContextKind` leer; 25 → `RecordId` leer, gezählt |
| `strContextNumber` | `ContextNumber` | roh (Ziffern bzw. Offertnummer); die Oberfläche formatiert je Anwendung |
| `strDescription` (RTF) | `Description` reiner Text | `RichText.ToPlainText(LegacyRtf.ToRichText(strDescription).RichText)` aus `H/src/Helios.Shared/Helios.Shared.Domain/Text/` (modulneutral; `NoticeImport.cs` nutzt das gleichwertige `LegacyNoticeText.ToPlainText` der Systemverwaltung); `LostFormatting` und `HadPictures` gezählt; länger als 4'000 Zeichen → gekürzt, gezählt |
| Datumsfelder 01.01.1900, Zeiten 00:00 | leer | |
| `intResponsibleUserID`, `intCreatedBy` | Benutzer über `LegacyId` | unbekannt → leer |
| `dbStatus = 'D'` | nicht übernommen | wegen F-13 vermutlich keine; gezählt |
| Hilfe: Seiten von `XS.Solution.Application.Dispo` | `HelpPage` | deutscher Text über `RichText.Sanitize` (Bilder, Verweise, Tabellen, Schriften entfallen nach `formatierte-texte.md` 2); «Index» → Startseite; Kategorie Info → 1, Help → 2; Reihenfolge der Datei × 10; Bildverweise je Seite gezählt |

**Nicht übernommen:** Hilfe der Namensräume `XS.Solution.Application.XSConfig` (Konfigurationsprogramm
des Herstellers, nicht Teil von Helios), `XS.Solution.Context.Dispo` und `…Context.XSConfig`
(Platzhalter von 13 bis 59 Zeichen sichtbarem Text), `…Context.XSHelp`, `…Context.XSHelpEditor`,
`…Context.XSImages` (je vier Seiten des Herstellers von 2009 über Hilfe, HTML-Editor und Bildverwaltung,
die es im Nachbau nicht gibt); englische und französische Fassungen (Reg. C-010); Bilder der
Hilfe (`xst_Images`, 138 Einträge, rund 20 MB; formatierter Text kennt keine Bilder); lokale
Layoutdateien des Dashboards (nicht in der Datenbank); `xst_ContextTypeMapping` (10 Zeilen, im
Dashboard ohne Leser, W-07).

Der Bericht nennt Zählungen und alte Schlüssel, nie Namen, Titel oder Texte.

---

## 8. Baupakete

### 8.1 Übersicht

Sechs Pakete, die gleichzeitig beginnen; jedes baut gegen die Signaturen in 8.3 bis 8.8 und legt
nichts an, was einem anderen Paket gehört. Abkürzungen: `…Dashboard.X` =
`H/src/Modules/Helios.Modules.Dashboard/Helios.Modules.Dashboard.X`, entsprechend für die anderen
Module; `HI/` = `H/src/Helios.Api/Integration/`; `HT/` = `H/tests/`.

| Paket | Aufgabe | Eigene Ordner und Dateien |
|---|---|---|
| **DB1 Fundament und Einstellungen** | Kachelkatalog, Einstellungen je Benutzer und Firma, alle Ports des Dashboards mit Ersatz-Umsetzung, Rechte, Optionen, Lesedienst der Einstellungen, Datenbank, API «Dashboard / Benutzer», Adapter für bestehende Abfragen, Übernahme `dashboard-tiles` | `…Dashboard.Domain/Tiles/`, `…Dashboard.Domain/Settings/` · `…Dashboard.Application/Common/` (mit `Ports/`), `…Dashboard.Application/Settings/` · `…Dashboard.Infrastructure/` (ganz) · `…Dashboard.Api/DashboardSettingsController.cs` · `HI/Dashboard/Core/` · `HT/Helios.Modules.Dashboard.Tests/Settings/` · `HT/Helios.Api.Tests/Integration/Dashboard/Core/` · `H/tools/Helios.LegacyImport/DashboardTileImport.cs`, `…/exports/dashboard-tiles.*.sql` |
| **DB2 Zulieferungen der Module** | neue Abfragen in Offerte, Auftrag, Dossier, Rechnung, Mitarbeiter (6.2) mit Lesediensten und Tests; deren Adapter | `…Quotation.Application/Integration/Dashboard/`, `…Quotation.Infrastructure/Persistence/Dashboard/` · `…Order.Application/Integration/Dashboard/`, `…Order.Infrastructure/Persistence/Dashboard/` · `…Project.Application/Integration/Dashboard/`, `…Project.Infrastructure/Persistence/Dashboard/` · `…Invoice.Application/Integration/Dashboard/`, `…Invoice.Infrastructure/Persistence/Dashboard/` · `…Employee.Application/Dashboard/`, `…Employee.Infrastructure/Persistence/Dashboard/` · Tests je Modul unter `HT/Helios.Modules.<Modul>.Tests/Integration/Dashboard/` (Mitarbeiter: `…/Dashboard/`) · `HI/Dashboard/Business/` · `HT/Helios.Api.Tests/Integration/Dashboard/Business/` |
| **DB3 Kacheln-Server** | reine Regeln (4.7), `GetDashboard` (Einstellungen und Zeiträume aller neun Kacheln), Abfragen der acht Listen-Kacheln (Kachel 4 liefert die Disposition, R-05) und des Hinweises «Bestellung», Controller | `…Dashboard.Domain/Rules/` · `…Dashboard.Application/Tiles/` · `…Dashboard.Api/DashboardController.cs` · `HT/Helios.Modules.Dashboard.Tests/Rules/`, `…/Tiles/` |
| **DB4 Kundenkontakt-Journal** | Aggregat, Tabelle, Befehle, Abfragen, API, Dialog «Kundenkontakt Aktivitäten», Adapter für R-24, Übernahme `address-journal` | `…Address.Domain/Journal/` · `…Address.Application/Journal/` · `…Address.Infrastructure/Persistence/Journal/` · `…Address.Api/AddressJournalController.cs` · `HT/Helios.Modules.Address.Tests/Journal/` · `HI/Dashboard/Journal/` · `HT/Helios.Api.Tests/Integration/Dashboard/Journal/` · `H/web/src/features/address/journal/` · `H/tools/Helios.LegacyImport/AddressJournalImport.cs`, `…/exports/address-journal.tblAddressJournal.sql` |
| **DB5 Oberfläche Dashboard** | Masken «Dashboard» und «Dashboard / Benutzer», Kacheln, Mitteilungen, Hinweis, lokale Anordnung; Öffnen nach der Anmeldung | `H/web/src/features/dashboard/` (ganz) · benannte Änderung in `H/web/src/app/Shell.tsx` (G-W1, 8.7) |
| **DB6 Hilfe, Info, Anpassen** | Hilfeseiten (Domäne bis Oberfläche), Abfrage `GetSystemInfo`, Masken «Benutzerhilfe», «Hilfe Editor», «Info», «Anpassen»; Menüpunkt «Hilfe Editor» nur für Administratoren; neues Tutorial als mitgelieferter Grundbestand (Reg. C-083, Abschnitt 10 Frage 1; keine Übernahme `help-pages`) | `…SystemAdmin.Domain/Help/` · `…SystemAdmin.Application/Help/`, `…SystemAdmin.Application/SystemInfo/` · `…SystemAdmin.Infrastructure/Persistence/Help/` · `…SystemAdmin.Api/HelpController.cs`, `SystemInfoController.cs` · benannte Änderung `…SystemAdmin.Application/Navigation/GetMenu.cs` (G-S1) · `HT/Helios.Modules.SystemAdmin.Tests/Help/`, `…/SystemInfo/` · `H/web/src/features/systemadmin/help/`, `…/info/`, `…/customize/` · `H/tools/Helios.LegacyImport/HelpPageImport.cs` |

**Zuerst fertig** sein müssen die Ports (DB1) und die Zulieferungen (DB2); bis dahin bauen DB3 gegen
8.3/8.4, DB5 gegen 8.5, DB4 und DB6 sind unabhängig. **Erster nutzbarer Stand:** DB1 + DB2 + DB3 + DB5
– Dashboard mit den Kacheln 1 bis 5, 7 bis 9 und den Mitteilungen, ohne Kundenkontakt-Dialog (die
Kachel 1 blendet dann keine Offerte aus). DB5 importiert `JournalDialog` aus
`H/web/src/features/address/journal/JournalDialog.tsx` (DB4, Signatur 8.5); ist DB4 beim Zusammenführen
nicht fertig, legt der Koordinator an diesem Pfad
einen Platzhalter mit derselben Signatur ab, der «Kundenkontakt folgt» meldet. **Zweiter Stand:** DB4 (Dialog, «wieder anzeigen am»), DB6.
Kachel 6 und der Mietartikel-Hinweis folgen mit dem Lager.

### 8.2 Vorarbeit des Koordinators (vor der Welle)

Modulgerüst `Helios.Modules.Dashboard` wie beim Modul Lager: Projekte `…Dashboard.Domain`,
`…Application` (mit `AssemblyMarker.cs`), `…Infrastructure` (leere `DependencyInjection.cs` mit
`public static IServiceCollection AddDashboardInfrastructure(this IServiceCollection services, string
connectionString)`), `…Api`; Testprojekt `HT/Helios.Modules.Dashboard.Tests`; Einträge in `Helios.sln`,
Verweise in `Helios.Api.csproj` (auf `…Dashboard.Infrastructure` und `…Dashboard.Api`, wie beim Lager
`Helios.Api.csproj:32-33`) und `Helios.LegacyImport.csproj` (auf `…Dashboard.Infrastructure`), zwei
Zeilen in `Program.cs`: `typeof(Helios.Modules.Dashboard.Application.AssemblyMarker).Assembly` in der
Liste von `AddSharedApplication` (sonst findet MediatR die Abfragen nicht, `Program.cs:38-51`) und
`builder.Services.AddDashboardInfrastructure(postgres);` (`Program.cs:61-73`). DB1 füllt die
Infrastruktur danach ganz.

### 8.3 Signaturen DB1 (Fundament)

Rechte (`…Application/Common/DashboardPermissions.cs`): `BoardView = "dashboard.board.view"`,
`UsersView = "dashboard.users.view"`, `UsersEdit = "dashboard.users.edit"`; dazu als Text (das Modul
verweist auf kein anderes): `OffersView = "quotation.offers.view"`, `OrdersView = "order.orders.view"`,
`DossiersView = "project.dossiers.view"`, `Administrator = "system.administrator"`.

Optionen (`…Application/Common/DashboardOptions.cs`, Abschnitt `Helios:Dashboard`, gelesen von
`HI/Dashboard/Core/DashboardConfiguration.cs`, Muster `HI/Disposition/DispositionConfiguration.cs`):
`bool IncludeUnassignedResponsibles = true`, `int MaxRows = 500`, `long DossierNumberAbove = 20_000_000`.
Ohne Eintrag: `services.TryAddSingleton(new DashboardOptions())` im Modul.

Ports (`…Application/Common/Ports/`, je Datei Schnittstelle, Datensätze, `Unavailable…`; Kurzname nach
`_auftrag-bau.md` «Muster» 2):

```csharp
// DashboardUserContext.cs – Adapter DB1 (GetUserOption, GetRepresentedUserIds, ListUserOptions, ListUserOptionsByIds)
public sealed record DashboardUser(Guid Id, string DisplayName, string Initials, bool IsLocked, Guid? DepartmentId);
public interface IDashboardUserContext
{
    bool IsAvailable { get; }
    Task<DashboardUser?> GetAsync(Guid userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Guid>> GetRepresentedUserIdsAsync(Guid userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<DashboardUser>> ListUsersAsync(CancellationToken cancellationToken);                       // nicht gesperrte der Firma
    Task<IReadOnlyList<DashboardUser>> GetManyAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}   // Ersatz: null bzw. leere Listen → Kacheln «Kein Bereich», Maske ohne Benutzer

// DashboardNames.cs – Adapter DB1 (ListCustomerOptionsByIds, ListAddressOptionsByIds; je 200)
public sealed record DashboardCustomer(Guid Id, string Name, Guid? AddressId);
public sealed record DashboardAddress(Guid Id, string Name, string FirstName, string Zip, string City);
public interface IDashboardNames
{
    bool IsAvailable { get; }
    Task<IReadOnlyList<DashboardCustomer>> GetCustomersAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
    Task<IReadOnlyList<DashboardAddress>> GetAddressesAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
}   // Ersatz: leere Listen → Spalte «Kunde» leer

// DashboardResources.cs – Adapter DB1 (ListResourceFunctionOptions(IncludeInactive: true), ListItemFunctionsByIds,
//                          ListStaffMemberOptions/ListVehicleOptions/ListAgencyEmployeeOptions/ListAgencyVehicleOptions mit IncludeInactive)
public sealed record DashboardFunction(Guid Id, string Name, int Kind, int SortOrder, bool IsForVehicles, bool IsActive);   // aus ResourceFunctionOptionDto
public sealed record DashboardItemFunction(Guid ItemId, Guid? EmployeeFunctionId);
public sealed record DashboardResourceKey(int ResourceKind, Guid ResourceId);           // Art 1 bis 4 wie AE 3.5
public sealed record DashboardResourceName(int ResourceKind, Guid ResourceId, string Name);
public interface IDashboardResources
{
    bool IsAvailable { get; }
    Task<IReadOnlyList<DashboardFunction>> ListFunctionsAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<DashboardItemFunction>> GetItemFunctionsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);
    Task<IReadOnlyList<DashboardResourceName>> GetResourceNamesAsync(IReadOnlyCollection<DashboardResourceKey> keys, CancellationToken cancellationToken);
}   // Ersatz: leere Listen → R-20 meldet «keine Personal-Positionen», Hinweis ohne Namen

// DashboardOfferSource.cs – Adapter DB2
public sealed record DashboardOfferFilter(Guid DepartmentId, IReadOnlyList<Guid> UserIds, bool IncludeUnassigned, DateOnly OfferDateFrom, int Limit);
public sealed record DashboardOffer(Guid OfferId, string Number, DateOnly OfferDate, Guid? CustomerId, Guid? AddressId, decimal TotalExclVat,
    Guid? ClerkUserId, Guid? ConsultantUserId, Guid? SalesUserId);
public interface IDashboardOfferSource
{
    bool IsAvailable { get; }
    Task<Result<IReadOnlyList<DashboardOffer>>> ListPendingAsync(DashboardOfferFilter filter, CancellationToken cancellationToken);
}   // Ersatz: Fehler integration.dashboard_offer_source.unavailable

// DashboardOrderSource.cs – Adapter DB2
public sealed record DashboardTaskFilter(Guid DepartmentId, IReadOnlyList<Guid> UserIds, bool IncludeUnassigned, DateOnly DateFrom,
    int StatusFrom, int StatusTo, bool RequireDossier, bool RequireOpenPositions, bool WithDemand, int Limit);
public sealed record DashboardPositionDemand(Guid ItemId, decimal Quantity);
public sealed record DashboardTask(Guid TaskId, Guid OrderId, int OrderNumber, int TaskNumber, int Status,
    DateOnly DateFrom, DateOnly? DateTo, TimeOnly? DepotTimeFrom, TimeOnly? DepotTimeTo, TimeOnly? CustomerTimeFrom, TimeOnly? CustomerTimeTo,
    Guid? CustomerId, Guid? CustomerAddressId, Guid? DossierId, Guid? ResponsibleUserId, Guid? ExternalUserId, Guid? AccountManagerUserId,
    IReadOnlyList<DashboardPositionDemand> Demand, decimal? RequiredStaff, IReadOnlyList<Guid> RentPositionIds);
public sealed record DashboardTipAddress(int SortOrder, int Kind, string Street, string Zip, string City, string Floor, string Distance, string Elevator, string Remarks);
public sealed record DashboardTipAssignment(int ResourceKind, Guid ResourceId, Guid? FunctionId);
public sealed record DashboardTaskTip(Guid TaskId, Guid OrderId, Guid DepartmentId, int Status,
    DateOnly DateFrom, DateOnly? DateTo, TimeOnly? DepotTimeFrom, TimeOnly? DepotTimeTo, TimeOnly? CustomerTimeFrom, TimeOnly? CustomerTimeTo,
    Guid? ResponsibleUserId, Guid? ExternalUserId, Guid? AccountManagerUserId,
    IReadOnlyList<DashboardTipAddress> Addresses, IReadOnlyList<DashboardTipAssignment> Assignments);
    // Kopf und Rollen für die Prüfung R-22 (Bereich des Auftrags, Benutzerkreis, Status 25 bis 29) und die erste Zeile des Hinweises;
    // Adressen nicht gelöscht, nach SortOrder; Zuteilungen nicht gelöscht, alle Arten (F-04); unbekannte oder gelöschte Etappe fehlt
public sealed record DashboardClaimFilter(Guid DepartmentId, IReadOnlyList<Guid> UserIds, bool IncludeUnassigned, DateOnly ClaimDateFrom, int Limit);
public sealed record DashboardClaim(Guid ClaimId, Guid OrderId, int OrderNumber, DateOnly ClaimDate, decimal ClaimAmount, int StatusNumber,
    Guid? CustomerId, Guid? CustomerAddressId, Guid? ResponsibleUserId, Guid? ExternalUserId, Guid? AccountManagerUserId);
public interface IDashboardOrderSource
{
    bool IsAvailable { get; }
    Task<Result<IReadOnlyList<DashboardTask>>> ListTasksAsync(DashboardTaskFilter filter, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<DashboardTaskTip>>> GetTipsAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<DashboardClaim>>> ListClaimsAsync(DashboardClaimFilter filter, CancellationToken cancellationToken);
}   // Ersatz: Fehler integration.dashboard_order_source.unavailable

// DashboardDossierSource.cs – Adapter DB2
public sealed record DashboardDossierFilter(Guid DepartmentId, IReadOnlyList<Guid> UserIds, bool IncludeUnassigned, DateOnly CreatedFrom,
    DateOnly OpenOn, long NumberAbove, int Limit);
public sealed record DashboardDossier(Guid DossierId, long Number, string Name, Guid? CustomerId, Guid? ResponsibleUserId, Guid? ConsultantUserId, Guid? SalesUserId);
public interface IDashboardDossierSource
{
    bool IsAvailable { get; }
    Task<Result<IReadOnlyList<DashboardDossier>>> ListOpenAsync(DashboardDossierFilter filter, CancellationToken cancellationToken);
}

// DashboardInvoiceFacts.cs – Adapter DB2 (teilt über 200 Ids auf)
public interface IDashboardInvoiceFacts
{
    bool IsAvailable { get; }
    Task<Result<IReadOnlyList<Guid>>> FindInvoicedDossierIdsAsync(IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken);
}   // Ersatz: Fehler → Kachel 9 «Rechnungen nicht verfügbar»

// DashboardStaff.cs – Adapter DB2 (ListDashboardBirthdays neu; Absenzen über ListBoardStaff, ListBoardStaffLeaves,
//                      ListBoardVehicleLeaves, ListVehicleOptions – alle gebaut)
public sealed record DashboardStaffBirthday(Guid StaffMemberId, string DisplayName, DateOnly DateOfBirth);
public sealed record DashboardAbsence(int ResourceKind /* 1 Mitarbeiter, 2 Fahrzeug */, Guid ResourceId, string Name, int? LeaveTypeNumber,
    TimeOnly? TimeFrom, TimeOnly? TimeTo);
public interface IDashboardStaff
{
    bool IsAvailable { get; }
    Task<Result<IReadOnlyList<DashboardStaffBirthday>>> ListBirthdaysAsync(Guid departmentId, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<DashboardAbsence>>> ListAbsencesAsync(Guid departmentId, DateOnly day, CancellationToken cancellationToken);
}

// DashboardJournal.cs – Adapter DB4 (ListSnoozedRecordIds)
public interface IDashboardJournal
{
    bool IsAvailable { get; }
    Task<Result<IReadOnlyList<Guid>>> FindSnoozedOfferIdsAsync(IReadOnlyCollection<Guid> offerIds, DateOnly today, CancellationToken cancellationToken);
}   // Ersatz: leere Liste (keine Offerte ausgeblendet)

// DashboardWarehouse.cs – nur Ersatz-Umsetzung in dieser Welle
public sealed record DashboardRentStock(string ItemNumber, string ItemName, decimal Quantity);
public interface IDashboardWarehouse
{
    bool IsAvailable { get; }
    Task<Result<IReadOnlyList<DashboardRentStock>>> ListRentStockAsync(Guid departmentId, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<Guid, bool>> FindScannedPositionsAsync(IReadOnlyCollection<Guid> orderPositionIds, CancellationToken cancellationToken);
}   // Ersatz: IsAvailable false; ListRentStock Fehler integration.dashboard_warehouse.unavailable; FindScanned leer
```

Einstellungen (`…Application/Settings/`, Routen `api/v1/dashboard/settings`):

| Name und Signatur | Recht | Route |
|---|---|---|
| `ListTileDefinitions : IQuery<IReadOnlyList<TileDefinitionDto>>` mit `TileDefinitionDto(int Tile, string Title, int DefaultGraceDays, int GraceMeaning, int MaxGraceDays)` | `dashboard.users.view` | `GET tiles` |
| `ListTileSettingsByTile(int Tile, string? Search, int Page, int PageSize) : IQuery<PagedResult<UserTileSettingRowDto>>` | `…view` | `GET by-tile/{tile}?search=&page=&pageSize=` |
| `ListDashboardUsers(string? Search, int Page, int PageSize) : IQuery<PagedResult<DashboardUserRowDto>>` mit `(Guid Id, string DisplayName, string Initials)` | `…view` | `GET users?search=&page=&pageSize=` |
| `ListTileSettingsByUser(Guid UserId) : IQuery<IReadOnlyList<UserTileSettingRowDto>>` | `…view` | `GET by-user/{userId}` |
| `SaveTileSettings(IReadOnlyList<TileSettingChange> Changes) : ICommand` mit `TileSettingChange(Guid UserId, int Tile, bool IsShown, int? GraceDays, uint? ExpectedVersion)` | `dashboard.users.edit` | `PUT` |
| `GetDashboardSettings : IQuery<DashboardSettingsDto>` mit `(Guid? UtilisationFunctionId, string? UtilisationFunctionName, uint? Version)` | `…view` | `GET company` |
| `SetUtilisationFunction(Guid? FunctionId, uint? ExpectedVersion) : ICommand` | `…edit` | `PUT company` |

`UserTileSettingRowDto(Guid UserId, string UserName, int Tile, string TileTitle, bool IsShown, int? GraceDays, int EffectiveGraceDays, uint? Version)`;
Zeilen ohne Einstellung kommen mit `IsShown = false`, `Version = null`.

Lesedienst für DB3 (`…Application/Settings/DashboardSettingsReader.cs`, registriert von DB1):

```csharp
public sealed record ResolvedTile(DashboardTile Tile, string Title, bool IsShown, int GraceDays, GraceMeaning Meaning);
public interface IDashboardSettingsReader
{
    Task<IReadOnlyList<ResolvedTile>> ResolveAllAsync(Guid userId, CancellationToken cancellationToken);   // alle neun, Katalogreihenfolge
    Task<ResolvedTile> ResolveAsync(Guid userId, DashboardTile tile, CancellationToken cancellationToken);
    Task<Guid?> GetUtilisationFunctionIdAsync(CancellationToken cancellationToken);
}
```

Domäne: `TileDefinition`, `UserTileSetting`, `DashboardSettings` nach 3.3 bis 3.5; Repositories
`ITileDefinitionRepository.ListAsync`, `IUserTileSettingRepository` (`ListForUserAsync(Guid userId)`,
`ListForTileAsync(DashboardTile tile, IReadOnlyCollection<Guid> userIds)`, `FindAsync(Guid userId,
DashboardTile tile)`, `Add`), `IDashboardSettingsRepository` (`GetAsync`, `Add`). Datenbank:
`DashboardDbContext`, Schema `dashboard`, drei Tabellen (3.1). Übernahme: `DashboardTileImport.Command =
"dashboard-tiles"`.

### 8.4 Signaturen DB2 (Zulieferungen) und DB3 (Kacheln-Server)

DB2 – je Ordner eine Abfrage-Datei, ein Lesedienst (`I<Modul>DashboardReader` im Anwendungsordner,
Umsetzung in `Persistence/Dashboard/`, Registrierung `services.Add<Modul>Dashboard();` in einer Datei
`<Modul>DashboardRegistration.cs`, Muster `…Order.Infrastructure/Persistence/Invoicing/OrderInvoicingRegistration.cs`).
Alle: ohne Route, nur Anmeldung, keine fremden Namen, `UserIds` höchstens 200, Ergebnis höchstens
`Limit + 1` Zeilen, eine Datenbankabfrage über einen Index.

```csharp
// Offerte – …Quotation.Application/Integration/Dashboard/DashboardOfferQueries.cs
public sealed record ListDashboardOffers(Guid DepartmentId, IReadOnlyList<Guid> UserIds, bool IncludeUnassigned, DateOnly OfferDateFrom,
    int StatusBelow, int Limit) : IQuery<IReadOnlyList<DashboardOfferDto>>;              // Limit 1 bis 2000
public sealed record DashboardOfferDto(Guid OfferId, string Number, DateOnly OfferDate, Guid? CustomerId, Guid? AddressId, decimal TotalExclVat,
    Guid? ClerkUserId, Guid? ConsultantUserId, Guid? SalesUserId);                       // TotalExclVat aus OfferTotals, ohne Zeile 0

// Auftrag – …Order.Application/Integration/Dashboard/DashboardOrderQueries.cs
public sealed record ListDashboardTasks(Guid DepartmentId, IReadOnlyList<Guid> UserIds, bool IncludeUnassigned, DateOnly DateFrom,
    int StatusFrom, int StatusTo, bool RequireDossier, bool RequireOpenPositions, bool WithDemand, int Limit) : IQuery<IReadOnlyList<DashboardTaskDto>>;
public sealed record DashboardTaskDemandDto(Guid ItemId, decimal Quantity);
public sealed record DashboardTaskDto(Guid TaskId, Guid OrderId, int OrderNumber, int TaskNumber, int Status,
    DateOnly DateFrom, DateOnly? DateTo, TimeOnly? DepotTimeFrom, TimeOnly? DepotTimeTo, TimeOnly? CustomerTimeFrom, TimeOnly? CustomerTimeTo,
    Guid? CustomerId, Guid? CustomerAddressId, Guid? DossierId, Guid? ResponsibleUserId, Guid? ExternalUserId, Guid? AccountManagerUserId,
    IReadOnlyList<DashboardTaskDemandDto> Demand, decimal? RequiredStaff, IReadOnlyList<Guid> RentPositionIds);
    // Felder 1:1 wie DashboardTask (8.3). Nur mit WithDemand gefüllt, sonst leer/null: Demand = nicht gelöschte Positionen je Artikel summiert
    // (OrderPosition.ItemId, Quantity); RequiredStaff = Σ Quantity der nicht gelöschten OrderTaskRequirement, null ohne;
    // RentPositionIds = nicht gelöschte Positionen mit GroupTypeNumber 3 oder 9 und ohne IsWarehouseRent.
    // Auswahl: OrderEntry.DepartmentId, Status der Etappe StatusFrom..StatusTo, OrderTask.ShowInScheduling, DateFrom ≥ Filter;
    // RequireDossier: OrderEntry.DossierId gesetzt; RequireOpenPositions: höchster Status der nicht gelöschten Positionen < 30 oder keine (F-03)
public sealed record GetDashboardTaskTips(IReadOnlyList<Guid> TaskIds) : IQuery<IReadOnlyList<DashboardTaskTipDto>>;   // höchstens 200
public sealed record DashboardTaskTipDto(Guid TaskId, Guid OrderId, Guid DepartmentId, int Status,
    DateOnly DateFrom, DateOnly? DateTo, TimeOnly? DepotTimeFrom, TimeOnly? DepotTimeTo, TimeOnly? CustomerTimeFrom, TimeOnly? CustomerTimeTo,
    Guid? ResponsibleUserId, Guid? ExternalUserId, Guid? AccountManagerUserId,
    IReadOnlyList<DashboardTaskTipAddressDto> Addresses, IReadOnlyList<DashboardTaskTipAssignmentDto> Assignments);   // wie DashboardTaskTip (8.3)
public sealed record DashboardTaskTipAddressDto(int SortOrder, int Kind, string Street, string Zip, string City, string Floor, string Distance, string Elevator, string Remarks);
public sealed record DashboardTaskTipAssignmentDto(int ResourceKind, Guid ResourceId, Guid? FunctionId);
public sealed record ListDashboardClaims(Guid DepartmentId, IReadOnlyList<Guid> UserIds, bool IncludeUnassigned, DateOnly ClaimDateFrom,
    int StatusBelow, int Limit) : IQuery<IReadOnlyList<DashboardClaimDto>>;          // nicht gelöschter Auftrag (F-06), Bereich des Auftrags (N-15), ClaimDate gesetzt und ≥ Filter
public sealed record DashboardClaimDto(Guid ClaimId, Guid OrderId, int OrderNumber, DateOnly ClaimDate, decimal ClaimAmount, int StatusNumber,
    Guid? CustomerId, Guid? CustomerAddressId, Guid? ResponsibleUserId, Guid? ExternalUserId, Guid? AccountManagerUserId);   // wie DashboardClaim (8.3)

// Dossier – …Project.Application/Integration/Dashboard/DashboardDossierQueries.cs
public sealed record ListDashboardDossiers(Guid DepartmentId, IReadOnlyList<Guid> UserIds, bool IncludeUnassigned, DateOnly CreatedFrom,
    DateOnly OpenOn, long NumberAbove, int Limit) : IQuery<IReadOnlyList<DashboardDossierDto>>;   // Limit 1 bis 2000; Name = Name1
public sealed record DashboardDossierDto(Guid DossierId, long Number, string Name, Guid? CustomerId, Guid? ResponsibleUserId, Guid? ConsultantUserId, Guid? SalesUserId);

// Rechnung – …Invoice.Application/Integration/Dashboard/DashboardInvoiceQueries.cs
public sealed record ListInvoicedDossierIds(IReadOnlyList<Guid> DossierIds) : IQuery<IReadOnlyList<Guid>>;   // höchstens 200; nicht gelöschte Rechnung mit Number > 0

// Mitarbeiter – …Employee.Application/Dashboard/DashboardStaffQueries.cs
public sealed record ListDashboardBirthdays(Guid DepartmentId) : IQuery<IReadOnlyList<DashboardBirthdayDto>>;   // aktiv, nicht gelöscht, mit Geburtsdatum
public sealed record DashboardBirthdayDto(Guid StaffMemberId, string DisplayName, DateOnly DateOfBirth);   // «Vorname Name» (ID:574)
```

Adapter DB2 (`HI/Dashboard/Business/`): `DashboardOfferSourceAdapter`, `DashboardOrderSourceAdapter`,
`DashboardDossierSourceAdapter`, `DashboardInvoiceFactsAdapter`, `DashboardStaffAdapter`. Der
Absenzen-Teil von `DashboardStaffAdapter` filtert aktive Mitarbeiter über `BoardStaffDto.IsActive`,
übernimmt `LeaveReason` unverändert (R-23 liefert `ListBoardStaffLeaves` schon) und holt die
Fahrzeugnamen mit `ListVehicleOptions(IncludeInactive: false, DepartmentId)`.

DB3 – Abfragen (`…Application/Tiles/`, Routen `api/v1/dashboard`, alle verlangen `dashboard.board.view`
und die Freigabe R-05, die Kacheln 1, 2, 3, 7, 9 zusätzlich R-06):

```csharp
public sealed record GetDashboard : IQuery<DashboardDto>;                                                   // GET
public sealed record DashboardDto(DateOnly Today, Guid? DepartmentId, IReadOnlyList<DashboardTileDto> Tiles, DashboardFunctionDto? UtilisationFunction);
public sealed record DashboardTileDto(int Tile, string Title, bool IsShown, int GraceDays, bool IsAvailable, bool IsPermitted, DateOnly? From, DateOnly? To);
public sealed record DashboardFunctionDto(Guid Id, string Name);
public sealed record DashboardListDto<T>(IReadOnlyList<T> Rows, bool HasMore, string? Notice);
public sealed record DashboardResponsiblesDto(string Clerk, string Consultant, string Sales);               // Kürzel SB, BR, VK

public sealed record ListPendingOffers(bool ShowAll) : IQuery<DashboardListDto<PendingOfferRowDto>>;        // GET offers?showAll=
public sealed record PendingOfferRowDto(Guid OfferId, string Number, DateOnly OfferDate, string Customer, decimal Amount, Guid? AddressId,
    Guid? CustomerId, Guid? CustomerAddressId, DashboardResponsiblesDto Responsibles);   // CustomerAddressId aus DashboardCustomer.AddressId (für R-30)
public sealed record ListPendingTasks : IQuery<DashboardListDto<PendingTaskRowDto>>;                       // GET pending-tasks
public sealed record PendingTaskRowDto(Guid OrderId, int OrderNumber, Guid TaskId, int TaskNumber, DateOnly DateFrom, string Customer,
    PendingTaskIssues Issues, DashboardResponsiblesDto Responsibles);
public sealed record ListScheduledTasks : IQuery<DashboardListDto<ScheduledTaskRowDto>>;                   // GET scheduled-tasks
public sealed record ScheduledTaskRowDto(Guid OrderId, int OrderNumber, Guid TaskId, int TaskNumber, DateOnly DateFrom, TimeOnly? CustomerTimeFrom,
    string Customer, DashboardResponsiblesDto Responsibles);
public sealed record GetScheduledTaskTip(Guid TaskId) : IQuery<ScheduledTaskTipDto>;                       // GET scheduled-tasks/{taskId}/tip
public sealed record ScheduledTaskTipDto(Guid TaskId, DateOnly DateFrom, DateOnly? DateTo, TimeOnly? DepotFrom, TimeOnly? DepotTo,
    TimeOnly? CustomerFrom, TimeOnly? CustomerTo, IReadOnlyList<TaskTipAddressDto> Addresses, IReadOnlyList<TaskTipResourceDto> Resources);
public sealed record TaskTipAddressDto(bool IsLoading, string Street, string Zip, string City, string Floor, string Distance, string Elevator, string Remarks);
public sealed record TaskTipResourceDto(int ResourceKind, string FunctionName, string ResourceName);
public sealed record ListBirthdays : IQuery<DashboardListDto<BirthdayRowDto>>;                             // GET birthdays
public sealed record BirthdayRowDto(Guid StaffMemberId, string Name, DateOnly Birthday, bool IsToday);
public sealed record ListRentStock : IQuery<DashboardListDto<RentStockRowDto>>;                            // GET rent-stock
public sealed record RentStockRowDto(string ItemNumber, string ItemName, decimal Quantity);
public sealed record ListPendingClaims : IQuery<DashboardListDto<PendingClaimRowDto>>;                     // GET claims
public sealed record PendingClaimRowDto(Guid ClaimId, Guid OrderId, int OrderNumber, DateOnly ClaimDate, decimal ClaimAmount, string Customer,
    int StatusNumber, DashboardResponsiblesDto Responsibles);
public sealed record ListAbsences(DateOnly? Date) : IQuery<DashboardListDto<AbsenceRowDto>>;               // GET absences?date=
public sealed record AbsenceRowDto(int ResourceKind, Guid ResourceId, string Name, int? LeaveTypeNumber, TimeOnly? TimeFrom, TimeOnly? TimeTo);
public sealed record ListOpenDossiers : IQuery<DashboardListDto<OpenDossierRowDto>>;                       // GET dossiers
public sealed record OpenDossierRowDto(Guid DossierId, long Number, string Name, string Customer, DashboardResponsiblesDto Responsibles);
```

Ablauf jeder Listen-Kachel: Freigabe und Karenz (`IDashboardSettingsReader`), Bereich und Kreis
(`IDashboardUserContext`), Quelle über den Port mit `Limit = MaxRows` (Kacheln 1 und 9: 2'000, weil
danach ausgeschlossen wird), danach R-24 bzw. Rechnungs-Ausschluss in Teilen zu 200, Namen
(`IDashboardNames`, `GetManyAsync` für Kürzel) gebündelt, Kürzung auf `MaxRows` mit `HasMore`.
Kachel 2: Artikelfunktionen und Funktionsarten über `IDashboardResources`, Scan über
`IDashboardWarehouse` (nur Etappen mit `DateFrom` ≤ morgen), dann `PendingTaskCheck`. `GetDashboard`
setzt `IsAvailable` aus den Ports (1: Offerte, 2/3/7: Auftrag, 5/8: Mitarbeiter, 6: Lager, 9:
Dossier und Rechnung, 4: immer) und `IsPermitted` nach R-06; `From`/`To` nach R-04 (für Kachel 4 sind
das die Parameter, mit denen die Oberfläche `planningApi.dayParts` ruft; einen Endpunkt für Kachel 4
baut DB3 nicht, R-05). `GetScheduledTaskTip`: Freigabe und Recht der Kachel 3, dann
`IDashboardOrderSource.GetTipsAsync([taskId])`; fehlt die Etappe, liegt ihr Auftrag in einem anderen
Bereich, ist ihr Status nicht 25 bis 29 oder trifft `ResponsibleCircle.Matches` nicht zu →
`dashboard.tip.not_found` (NotFound); Funktionsnamen und Reihenfolge über `ListFunctionsAsync`
(`Kind` absteigend, `SortOrder`, Name), Ressourcennamen über `GetResourceNamesAsync`. Aufzählungen
(`PendingTaskIssues`, `GraceMeaning`) gehen als Zahl über die Leitung (das Projekt hat keinen
`JsonStringEnumConverter`), `PendingTaskIssues` als Bitmaske.

### 8.5 Signaturen DB4 (Kundenkontakt-Journal)

```csharp
// …Address.Domain/Journal/
public sealed class AddressJournalEntry : AuditableEntity<AddressJournalEntryId>   // Felder 3.6
public static class JournalContexts { public const int Dossier = 1, Offer = 10, Order = 15, Disposition = 25, Invoice = 35; }

// …Address.Application/Journal/   Routen api/v1/address/journal
public sealed record JournalEntryData(Guid AddressId, int? ActivityNumber, int? ContextKind, Guid? RecordId, string ContextNumber,
    Guid? ResponsibleUserId, DateOnly EntryDate, DateOnly? NextContactDate, DateOnly? ReminderDate, TimeOnly? MeetingTimeFrom,
    TimeOnly? MeetingTimeTo, int? StatusNumber, string Title, string Description);
public sealed record JournalEntryDto(Guid Id, Guid AddressId, int? ActivityNumber, int? ContextKind, Guid? RecordId, string ContextNumber,
    Guid? ResponsibleUserId, DateOnly EntryDate, DateOnly? NextContactDate, DateOnly? ReminderDate, TimeOnly? MeetingTimeFrom,
    TimeOnly? MeetingTimeTo, int? StatusNumber, string Title, string DisplayTitle, string Description, string CreatedByName, uint Version);
public sealed record ListJournalEntries(Guid? AddressId, int? ContextKind, Guid? RecordId) : IQuery<IReadOnlyList<JournalEntryDto>>;   // GET ?addressId= | ?context=&recordId=   R-32
public sealed record CreateJournalEntry(JournalEntryData Data) : ICommand<Guid>;                                  // POST
public sealed record UpdateJournalEntry(Guid Id, uint ExpectedVersion, JournalEntryData Data) : ICommand;         // PUT {id}
public sealed record DeleteJournalEntry(Guid Id, uint ExpectedVersion) : ICommand;                                // DELETE {id}?version=
public sealed record ListSnoozedRecordIds(int ContextKind, IReadOnlyList<Guid> RecordIds, DateOnly Today) : IQuery<IReadOnlyList<Guid>>;   // ohne Route, ≤ 200, nur Anmeldung
```

Adapter `HI/Dashboard/Journal/DashboardJournalAdapter.cs` (`FindSnoozedOfferIdsAsync` → je 200
`ListSnoozedRecordIds(10, …)`). Oberfläche `H/web/src/features/address/journal/`:

```ts
// journalApi.ts
export interface JournalEntry { id: string; addressId: string; activityNumber: number | null; contextKind: number | null; recordId: string | null;
  contextNumber: string; responsibleUserId: string | null; entryDate: string; nextContactDate: string | null; reminderDate: string | null;
  meetingTimeFrom: string | null; meetingTimeTo: string | null; statusNumber: number | null; title: string; displayTitle: string;
  description: string; createdByName: string; version: number }
export const journalApi: { list(q: { addressId: string } | { contextKind: number; recordId: string }): Promise<JournalEntry[]>;
  create(data: JournalEntryInput): Promise<string>; update(id: string, version: number, data: JournalEntryInput): Promise<void>;
  remove(id: string, version: number): Promise<void> }
// JournalDialog.tsx – Dialog «Kundenkontakt Aktivitäten» (2.2, 5.2)
export interface JournalDialogProps { contextKind: number; recordId: string; contextNumber: string; contextLabel: string /* «Offerte» */;
  addressId: string | null; partyName: string; onClose: () => void; onChanged?: () => void }
// addressId: die Adresse für neue Einträge (R-30, der Aufrufer wählt «Adresse der Offerte, sonst Kundenadresse»);
// null → Liste lesbar, «Hinzufügen» gesperrt mit Hinweis. Einzelheiten nur bearbeitbar, solange ein Eintrag gewählt
// oder neu ist (wie XD:214-216).
export function JournalDialog(props: JournalDialogProps): JSX.Element
```

Übernahme: `AddressJournalImport.Command = "address-journal"`. Der Reiter «Kundenkontakt Aktivitäten»
der Maske «Adresse» (`XA:1105-1175`) ist nicht Teil dieses Pakets; er kann `journalApi` und die
Einzelheiten des Dialogs später übernehmen (Abschnitt 10, offen).

### 8.6 Signaturen DB5 (Oberfläche Dashboard)

Dateien: `api/dashboardApi.ts`, `api/dashboardSettingsApi.ts` (Typen spiegeln 8.3/8.4 in camelCase),
`board/DashboardPage.tsx` (`export function DashboardPage(props: ScreenProps)`, Schlüssel `Dashboard`),
`board/DashboardTile.tsx` (Rahmen: Titel, Bedienelemente, Vergrössern, Schliessen, rollender Inhalt),
`board/tiles/*.tsx` (je Kachel), `board/NoticeTabs.tsx` (Reiter je Mitteilung aus `noticesApi.current`,
reiner Text, einklappbar), `board/TaskTip.tsx`, `board/dashboardLayout.ts` (lokale Anordnung, jeder
Zugriff in `try/catch`, fehlt der Speicher, gilt die Vorgabe), `users/DashboardUsersPage.tsx`
(Schlüssel `DashboardUser`).

Darstellung (geprüft für 1280 × 760 und 1440 × 900; Kopfleiste 48 px, Reiter 36 px):

- Raster mit `@container`: drei Spalten, wenn jede Kachel mindestens 30rem (480 px) erhält (ab rund
  1'520 px Inhaltsbreite), sonst zwei Spalten in derselben Reihenfolge (1, 2 / 3, 4 / … / 9); die Maske
  rollt senkrecht. Kachelhöhe fest `h-60`, Inhalt rollt in der Kachel; eine vergrösserte Kachel füllt
  die Maske. Unten links die Leiste «Zurücksetzen», «Aktualisieren» (Reihenfolge des Originals),
  darüber die Mitteilungen (`TabBar`, eingeklappt 2rem hoch).
- Listen `Table dense singleLine`; feste Spalten: Nr. der Offerte `w-24`, Auftr.-Nr. `w-24`
  (`formatOrderNumber`), Etappe `w-10`, Datum `w-24` (`formatDate`), Datum/Zeit `w-32`, Betrag und
  Schadenshöhe `w-24 numeric`, Status `w-28`, SB/BR/VK je `w-12`, Dossier-Nr. `w-28`
  (`formatDossierNumber`), Menge `w-20 numeric`; Kunde, Bezeichnung und Name erhalten den Rest
  (bei 1280 px in zwei Spalten rund 300 px). Pendente Aufträge mit Hinweis: `Tr tone="invalid"` und
  in einer schmalen ersten Spalte ein Warnzeichen mit dem Text der Hinweise (Farbe nie allein).
- Dispoauslastung: Spalte Tag `w-24`, je Gruppe vier Spalten `w-9` (Nacht, Morgen, Nachmittag, Abend;
  Kürzel na, vm, nm, ab aus `planningModel.dayParts`), Gruppenkopf «Personen», «Fahrzeuge», Name der
  Funktion; 0 leer; Daten über `planningApi.dayParts` mit `from`/`to` der Kachel und
  `DashboardDto.departmentId`, nur wenn die Kachel freigegeben ist (R-05); dritte Spalte = Spalte mit
  `key` = `utilisationFunction.id`, fehlt sie, bleibt die Gruppe leer.
- Pendente Offerten: Rechtsklick, Kontextmenü-Taste und Leistenknopf «Aktivitäten …» öffnen
  `JournalDialog` (8.5) mit `contextKind` 10, `recordId` = Offerte, `contextNumber` = Offertnummer,
  `contextLabel` «Offerte», `partyName` = Spalte «Kunde», `addressId` = `addressId ?? customerAddressId`.
- Hinweis «Bestellung»: schwebende Fläche am Zeilenende, öffnet bei Zeiger oder Fokus nach 300 ms,
  schliesst mit Escape; Inhalt nach R-22.
- Texte der Typen über `typesApi.lookup` (1342 Schadenstatus, 1024/1155 Absenz, 1410/1418/1422 im
  Journal).
- «Dashboard / Benutzer»: Reiter «Anwendung» und «Benutzer» (`TabBar`), links Liste (`SidePane`; die
  neun Kacheln nach Titel wie im Original, `XU:65`; die Benutzer nach Name mit `SearchInput` und `Pager`,
  neu wegen mehrerer hundert Benutzer, `H/docs/masken/anmeldung-und-menue.md` «Ergebnis der
  Übernahme»), rechts Kopf mit Name und Tabelle: Benutzer bzw.
  Anwendung (Rest), «Berechtigt» (`w-24`, Kästchen mittig), «Karenz» (`w-24`, `NumberInput`,
  Platzhalter = Vorgabe); bei Kachel 4 darüber «Funktion (dritte Spalte)» (`Select`, `w-72`). Leiste:
  Speichern, Aktualisieren.

Benannte Änderung **G-W1** in `H/web/src/app/Shell.tsx`: Wenn beim ersten Aufbau einer Sitzung keine
Reiter gespeichert waren (`readTabs` liefert den leeren Zustand) und das geladene Menü den Schlüssel
`Dashboard` wählbar führt, ruft der Rahmen einmal `openScreen('Dashboard')`; ein Merker in
`sessionStorage` (`helios.dashboard-opened:<Firma>:<Benutzer>`) verhindert ein zweites Öffnen nach dem
Schliessen. Sonst ändert DB5 nichts am Rahmen; die Startseite bleibt unverändert.

### 8.7 Signaturen DB6 (Hilfe, Info, Anpassen)

```csharp
// …SystemAdmin.Domain/Help/HelpPage.cs  (3.7)
// …SystemAdmin.Application/Help/   Routen api/v1/system/help
public sealed record ListHelpPages : IQuery<IReadOnlyList<HelpPageSummaryDto>>;                                   // GET            Anmeldung
public sealed record HelpPageSummaryDto(Guid Id, string Title, int Category, int SortOrder, bool IsStartPage);
public sealed record GetHelpPage(Guid Id) : IQuery<HelpPageDto>;                                                  // GET {id}
public sealed record HelpPageDto(Guid Id, string Title, int Category, int SortOrder, bool IsStartPage, string Body, uint Version);
public sealed record SearchHelpPages(string Text) : IQuery<IReadOnlyList<HelpPageHitDto>>;                        // GET search?text=
public sealed record HelpPageHitDto(Guid Id, string Title, string Excerpt);
public sealed record CreateHelpPage(string Title, int Category) : ICommand<Guid>;                                 // POST           system.administrator
public sealed record UpdateHelpPage(Guid Id, uint ExpectedVersion, string Title, int Category, bool IsStartPage, string Body) : ICommand;   // PUT {id}
public sealed record MoveHelpPage(Guid Id, int Direction /* −1 oder +1 */) : ICommand;                           // POST {id}/move
public sealed record DeleteHelpPage(Guid Id, uint ExpectedVersion) : ICommand;                                    // DELETE {id}?version=
// …SystemAdmin.Application/SystemInfo/   Route api/v1/system/info
public sealed record GetSystemInfo : IQuery<SystemInfoDto>;                                                       // GET            Anmeldung
public sealed record SystemInfoDto(string Version);
```

Benannte Änderung **G-S1** in `…SystemAdmin.Application/Navigation/GetMenu.cs`: neue Überladung
`MenuBuilder.Build(IReadOnlyList<MenuNode> nodes, IReadOnlyDictionary<string, AccessRights> access, bool
isAdministrator)`; der Schlüssel `XSHelpEditor` ist sichtbar und wählbar genau für Administratoren,
unabhängig von der Rolle (`XM:5`); `GetMenuHandler` ruft sie mit `principal.IsAdministrator`
(`SessionPrincipal`, `…Application/Identity/Abstractions.cs:123-138`). Die neue Überladung reicht das
Kennzeichen an die rekursiven Aufrufe der Untermenüs weiter; die bestehende Überladung bleibt
unverändert (Tests `MenuCatalogTests.cs`). Nötig, weil die
Übernahme der Rechte allen Rollen für die beiden Hilfe-Menüpunkte Vollzugriff gab (das Original steuert
sie nicht über Rechte; `H/docs/masken/anmeldung-und-menue.md` «Ergebnis der Übernahme»).

Oberfläche: `help/helpApi.ts`, `help/HelpScreen.tsx` mit `export function HelpScreen(props: ScreenProps)`
(Schlüssel `XSHelp`) und `export function HelpEditorScreen(props: ScreenProps)` (Schlüssel
`XSHelpEditor`, gleicher Baustein mit `editable`); `info/InfoPage.tsx`, `info/systemInfoApi.ts`
(Schlüssel `Info`; `FormGrid` nur lesend, `max-w-xl`); `customize/CustomizePage.tsx` (Schlüssel
`Customize`; Karte «Benutzeranpassung» mit einer Zeile «Passwort ändern» und Schaltfläche «…», die
`ChangePasswordDialog` öffnet). Übernahme: `HelpPageImport.Command = "help-pages"`.

### 8.8 Zeilen für die gemeinsamen Dateien (trägt der Koordinator ein)

| Datei | Zeilen |
|---|---|
| `MenuCatalog.cs` (`PermissionPrefixes`) | `["Dashboard"] = "dashboard.board",` · `["DashboardUser"] = "dashboard.users",` (die Masken stehen in `menu.json` schon) |
| `web/src/app/screens.tsx` | `['Dashboard', { component: DashboardPage }]`, `['DashboardUser', { component: DashboardUsersPage }]`, `['Customize', { component: CustomizePage }]`, `['XSHelp', { component: HelpScreen }]`, `['XSHelpEditor', { component: HelpEditorScreen }]`, `['Info', { component: InfoPage }]` |
| `IntegrationRegistration.cs` (Block «Dashboard») | `services.Replace(ServiceDescriptor.Singleton(DashboardConfiguration.Read(configuration)));` und je Adapter `services.Replace(ServiceDescriptor.Scoped<IDashboard…, Dashboard…Adapter>());` für UserContext, Names, Resources (DB1), OfferSource, OrderSource, DossierSource, InvoiceFacts, Staff (DB2), Journal (DB4); `IDashboardWarehouse` bleibt bei der Ersatz-Umsetzung |
| `DependencyInjection.cs` der Module | Offerte, Auftrag, Dossier, Rechnung, Mitarbeiter: `services.Add<Modul>Dashboard();` (DB2); Adressen: `services.AddAddressJournal();` (DB4); Systemverwaltung: `services.AddSystemAdminHelp();` (DB6); Dashboard: ganz DB1 |
| DbContexts | `AddressDbContext`: `DbSet<AddressJournalEntry>` und Konfiguration (DB4); `SystemAdminDbContext`: `DbSet<HelpPage>` (DB6) |
| Migrationen | `dashboard`: Anfang mit drei Tabellen; `address`: `journal_entries`; `system_admin`: `help_pages` |
| `tools/Helios.LegacyImport/Program.cs` | `[DashboardTileImport.Command] = ("dashboard-tiles-report.json", DashboardTileImport.RunAsync)`, `[AddressJournalImport.Command] = ("address-journal-report.json", AddressJournalImport.RunAsync)`, `[HelpPageImport.Command] = ("help-pages-report.json", HelpPageImport.RunAsync)`; Hilfetext ergänzen |
| `appsettings.json` | Abschnitt `Helios:Dashboard` mit den Vorgaben aus 8.3 (nur, wenn abweichend) |

Testprojekte: `HT/Helios.Modules.Dashboard.Tests` (Vorarbeit), übrige bestehen.

---

## 9. Weggelassen und Abweichungen

### 9.1 Weggelassen, weil unnötig (Stil Register Abschnitt D)

| Nr. | Bereich | Was das Original hat | Grund |
|---|---|---|---|
| W-01 | Dashboard (und alle sechs Masken) | Menüs Datei/Bearbeiten/Ansicht, Banner-Schaltflächen, Aktion `Print`, `Save` der Maske (`XD:413-462`, `:59`, `:186-196`); Fusszeile «Abbrechen» (`XD:580-582`, `XU:175-177`, `XC:114-116`, `XI:128-130`, `XH:240-242`) | ohne Wirkung bzw. Kopie aus der Planung (A12 3.4); Speichern gehört zum Dialog; «Abbrechen» schliesst das Fenster, im Nachbau das × des Reiters (Reg. D-007) |
| W-02 | Dashboard (und alle sechs Masken) | Andocken, Verschieben, Schwebenlassen der Kacheln; Spaltenlayout je Kachel in lokalen Dateien; `DashboardDefaultSettings.xml`, `DashboardColor.txt` (`DB:491-560`, `:611-620`, `:661-742`); Klick auf den Banner setzt das Profil zurück (`ClearProfile`, `XD:451`) | Technik der Windows-Komponente; ersetzt durch festes Raster, Schliessen und Vergrössern, Anordnung im Browser (wie Reg. N-13 der Disposition) |
| W-03 | Dashboard | Kacheln 11 «temporäre Güterbuchungen» und 12 «fehlerhafte OZL-Buchungen» (`ID:750-1099`, `XD:548-577`) | Kundenlager und Zoll der Fine Art (Güterstatus 1/3/5 und OZL/ZFL nur Mandant 2, A08 Kurzfassung); Fine Art ist vorerst ausserhalb des Umfangs |
| W-04 | Dashboard | Kachel 13 «Aufträge nicht in Disposition» | im Welti-Context ohne Quelle (A12 3.2) |
| W-05 | Mietmaterialbestände | Feld «Datum bis» und die Berechnung je Auftrag (`RA:62-191`) | seit 09.01.2024 ohne Wirkung (F-10) |
| W-06 | Disponierte Aufträge | Bedarfstext im Hinweis (`ID:413-439`) | berechnet, nie gezeigt (F-05) |
| W-07 | Dashboard | Aufgaben `ShowScheduleOverlappedDialog`, `ShowScheduleTaskTimeDialog`, Abfrage `GetContextTypeMappingList` (`XD:101-107`, `:163-164`) | Dialoge fehlen; die Liste wird im Dashboard nicht gelesen (`DB:52`) |
| W-08 | Dashboard / Benutzer | Zeilen beim Lesen anlegen (`UD:32-49`) | fehlende Zeile = nicht berechtigt mit Vorgabe (R-05, F-11) |
| W-09 | Anpassen, Info | Arbeits-Sprache (`XC:104-105`, `CM:109-168`, `XI:121-122`) | nur Deutsch (Reg. C-010) |
| W-10 | Anpassen | «Öffnen-Liste zurücksetzen» (`XC:110-111`, `CT:1680-1687`, `MM:472-479`) | die Liste «Datei › Öffnen» (`XM:72`) gibt es nicht (Reg. D-007); sie lebte nur in der Sitzung |
| W-11 | Anpassen | Schaltfläche «Anpassen» der Hauptleiste (`XM:241`), Fortschrittsbalken (`CM:79-107`) | der Menüpunkt bleibt; Technik |
| W-12 | Benutzerhilfe | Sprachwahl, Druckvorschau, Seitenlayout, Indexseite, «finde auf aktueller Seite», «Nur ganze Wörter», «Gross-/Kleinschreibung», Schlüsselwörter, lokale Kopie mit Versionen (`XH:162-179`, `:213-220`, `HM:420-428`) | nur Deutsch; Suchen in der Seite und Drucken kann der Browser; die Indexseite ist die Startseite; die Schlüsselwörter bildet das Original aus den Texten der 94 Verweise zwischen den Seiten (`HM:1116-1147`), die mit dem formatierten Text entfallen (`formatierte-texte.md` 1, Regel 1) |
| W-13 | Hilfe Editor | HTML-Editor mit Tabellen, Bildern, Verweisen, Schriftart und -grösse, Farben, Ausrichtung, Einzug, Bildverwaltung («Stammdaten › Bilder»), Ansicht, Eigenschaften (`XE:4-140`, `:288-359`, `:672-682`, `:766-839`) | formatierter Text nach `formatierte-texte.md` genügt (fett, kursiv, unterstrichen, Aufzählung, Nummerierung bleiben); seit 2010 keine Änderung; Bearbeiten in der Benutzerhilfe (N-13) |
| W-14 | Hilfe | Namensräume `…XSConfig`, `…Context.Dispo`, `…Context.XSConfig`, `…Context.XSHelp`, `…Context.XSHelpEditor`, `…Context.XSImages`; englische und französische Fassung; Bilder (`xst_Images`) | Programm des Herstellers, Platzhalter bzw. Hilfe zu Werkzeugen, die es nicht mehr gibt; C-010; formatierter Text ohne Bilder |

### 9.2 Abweichungen und Berichtigungen (Stil Register Abschnitt A)

| Nr. | Bereich | Original | Nachbau |
|---|---|---|---|
| N-01 | Dashboard, Öffnen | immer erste Maske nach dem Start (`XM:19`) | Reiter öffnet sich einmal je neuer Sitzung, wenn freigegeben (G-W1); ohne Recht oder nach dem Schliessen die Startseite |
| N-02 | Dashboard, Anordnung | 3 × 3, Kacheln rollen waagrecht | drei Spalten ab 480 px je Kachel, sonst zwei in gleicher Reihenfolge; Vergrössern; nichts überlappt, lange Texte enden mit «…» |
| N-03 | Dashboard, Rechte | Kacheln ohne Rechteprüfung | zusätzlich Leserecht der zuständigen Maske (R-06, Frage 2); Freigabe auf dem Server geprüft |
| N-04 | Absenzen | Art für alle sichtbar (`RL:47`, `:63`) | Art nur mit `disposition.board.view` oder als Administrator, sonst «Absenz» (Reg. C-032, C-053) |
| N-05 | Pendente Aufträge | nur rote Zeile, Mietartikel-Scan aufgerechnet (F-01) | Hinweis mit Grund neben der Farbe; Scan-Prüfung erst mit dem Lager |
| N-06 | Disponierte Aufträge | gelöschte Etappen, gelöschte Positionen und Fahrzeug-Zuteilungen zählen; ohne Position nie; Karenz höchstens ein Monat (F-02 bis F-05) | berichtigt; Hinweis mit allen Ressourcenarten |
| N-07 | Schadenfälle, Dossier / Rechnung | gelöschte Aufträge bzw. Rechnungen zählen (F-06, F-07) | berichtigt |
| N-08 | Geburtstage | Jahr immer das laufende (F-08) | Datum im Fenster |
| N-09 | alle Listen | Kunde mit Sesam-Nummer; bei der Offerte ohne PLZ der Kundenadresse | «Name Vorname PLZ Ort» einheitlich (R-08) |
| N-10 | Absenzen | Schlüssel + 10'000 (F-09); Datum je Zeile | Art + Id; der Tag steht im Datumsfeld der Kachel |
| N-11 | Journal | Eintrag aus dem Dashboard ohne Adresse (F-12); Löschen wirkungslos (F-13); Einträge mit leeren Feldern unsichtbar (F-19); Eintrag der Adressmaske trägt «Offerte» mit Nr. 0 (`XA:38-48`); Beschreibung formatiert; Belegnummer beim Lesen berechnet (`AJ:62-71`) | Adresse der Offerte; Löschen wirkt; alle Einträge sichtbar; ohne Beleg keine Anwendung; Beschreibung reiner Text (wie Reg. A-026, A-030); Belegnummer gespeichert (3.6) |
| N-12 | Journal, Rechte | Maske genügt | Recht der Adresse oder der Anwendung (R-32) |
| N-13 | Hilfe | eigener HTML-Editor, nur für Administratoren | Bearbeiten in der Benutzerhilfe; Menüpunkt «Hilfe Editor» öffnet sie im Bearbeitungsmodus, nur für Administratoren (G-S1) |
| N-14 | Info | «Server» = Wahl beim Start (Reg. D-005) | «Umgebung» (Kennzeichen der Sitzung, sonst «Produktion»); Version des Servers |
| N-15 | Schadenfälle | Bereich des Schadenfalls (`ID:645`) | Bereich des Auftrags; der Schadenfall führt im Nachbau keinen Bereich (Übernahme `order-claims`) |
| N-16 | Dispoauslastung | Zeitraum ab dem Öffnen der Maske (F-16) | heute bis heute + Karenz bei jedem Laden; dritte Spalte als Einstellung der Firma statt fester Funktion 9 (`XD:519`), wählbar Art 1 oder 4 wie die Auswahl des Originals (R-42) |
| N-17 | Dashboard / Benutzer | Banner «Zugriffsberechtigungsverwaltung»; Karenz als freier Text (`XU:144`) | Titel der Maske; Karenz geprüft 0 bis Höchstwert, bei 6 und 8 gesperrt |
| N-18 | Mitteilungen | alte Reiter bleiben ohne Mitteilung (F-15); nur aktive in der Arbeits-Sprache; Text formatiert (RTF als HTML, `DB:1008-1039`) | Liste immer neu; Regeln der gebauten Mitteilungen, reiner Text (Reg. A-026) |
| N-19 | Pendente Offerten | Benutzerkreis mit «0» (R-03), Betrag `decGrossFlatRate` | Kreis wie Original (Einstellung); Betrag = `OfferTotals.TotalExclVat` (bei der Übernahme aus `decGrossFlatRate`, OE 3.4) |
| N-20 | Dashboard / Benutzer, Freigabe | ohne Zeile in `tblUserDashboard` bleibt die Kachel sichtbar, die meisten Listen leer (F-11); Zeilen, die das Original beim Lesen anlegt, tragen «Berechtigt» 0 | ohne Einstellung ist die Kachel nicht freigegeben (R-05) – das entspricht dem Zustand, den das Original nach dem ersten Öffnen von «Dashboard / Benutzer» herstellt |

---

## 10. Fragen an den Auftraggeber

1. **Benutzerhilfe.** Die Hilfe des Originals umfasst 13 Seiten von 2010 (rund 30'000 Zeichen, 102
   Bildschirmbilder des alten Programms, die beim Übernehmen als Text entfallen). Sollen sie als Text
   übernommen und von Administratoren in der Benutzerhilfe weitergepflegt werden, oder startet die
   Hilfe leer und wird für Helios neu geschrieben? **Entschieden 26.11.2026 (Reg. C-083):** Die alten
   Seiten werden nicht übernommen. Es wird ein neues, auf Helios zugeschnittenes Tutorial geschrieben
   (Inhalt: Anmeldung und Rahmen, dann je Maske der Ablauf in der Reihenfolge der Arbeit – Offerte,
   Dossier, Auftrag, Disposition, Rückmeldung, Rechnung, Stammdaten). Der «Hilfe Editor» bleibt der
   Bearbeitungsmodus der Benutzerhilfe (N-13); die Seiten des Tutorials liefert Paket DB6 als
   mitgelieferten Grundbestand (Seed), nicht als Übernahme. Der Befehl `help-pages` entfällt.
2. **Rechte der Kacheln.** Heute sieht jeder, dem eine Kachel freigegeben ist, deren Daten (auch
   Offertbeträge), ohne Recht auf die Maske Offerte, Auftrag oder Dossier. Sollen die Kacheln 1, 2, 3,
   7 und 9 zusätzlich das Leserecht dieser Maske verlangen? **Vorläufig:** ja (R-06); ohne Recht zeigt
   die Kachel «Keine Berechtigung».

Keine Frage mehr (Prüfung 26.11.2026): Belege mit leerer Rolle erscheinen wie im Original bei allen
Benutzern des Bereichs; das wirkt absichtlich und bleibt über
`Helios:Dashboard:IncludeUnassignedResponsibles` abschaltbar (R-03, Annahme).

**Offen geblieben (kein Entscheid nötig, beim Bau nachzulesen):** Inhalt der 12 Zeilen von
`xst_DashboardEntity` (Titel, Vorgabe-Karenz; liefert die Übernahme); Verteilung der Journaleinträge
auf die Anwendungen und Bedeutung von `intDataID` bei Anwendung 1 und 25; von `xsDashboard.cs` gelesen
sind die Zeilen 240–310, 460–760, 760–1310, 1421–1450, 1586–1640, 1744–1860, 1972–2060 (der Rest ist
Entwurfscode der Fenster); die OZL-Abfrage `ID:842-1099` nicht gelesen (Fine Art);
`xsHelpEditorManager.cs` nur über Suchtreffer, `xsHelpManager.cs` auszugsweise (Zeilen 380–460,
1110–1190, 1975–2000); Reiter «Kundenkontakt Aktivitäten» der Maske «Adresse» (Daten und
Dialog liefert DB4, der Reiter folgt mit einer Überarbeitung der Adressmaske); Schnellsuche nach
Dokumentnummer der Hauptleiste (`XM:20-30`, `usp_PROJ_SearchContextDocument`) gehört nicht zu diesen
Masken und ist weiterhin nicht gebaut.
