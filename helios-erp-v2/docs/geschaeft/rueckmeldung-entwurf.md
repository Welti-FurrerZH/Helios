# Entwurf Geschäftsmaske «Auftragsdetail rückmelden» (Rückmeldung) – Bauplan

Stand: 26.11.2026. Grundlage: `docs/geschaeft/_auftrag-entwurf.md`, `geschaeftskern-vertrag.md`
(kurz «Vertrag», Abschnitte 1 bis 4), `_auftrag-bau.md` und `auftrag-entwurf.md` (kurz «AE»).
Dieser Entwurf ist der Bauplan für die Rückmeldung. Gebaut wird in den Paketen aus Abschnitt 8.

Festlegungen, die durchgehend gelten:

- Zielmodul ist **`Helios.Modules.Order`**, Schema **`orders`**, eigener Ordner **`Feedback`** in
  jeder Schicht (Begründung in 3.1). Im Modul `Helios.Modules.Disposition` entsteht nichts.
- Schlüssel der Maske: **`PostOrderDetail`** (`menu.json`), Berechtigungs-Präfix **`order.feedback`**.
- Die Mechanik zwischen Modulen (Ports, Ersatz-Umsetzung, Adapter, Reihenfolge der Schreibaufrufe)
  folgt dem Vertrag, Abschnitt 1. Geld ist `decimal` und wird kaufmännisch gerundet.

Kürzel der Fundstellen (alle Pfade unter `C:/Users/M Konrad/Desktop/Development/XS Analyzer/`):

| Kürzel | Pfad |
|---|---|
| `XD:` | `output/sys/XS_SYS_V250_Welti/contexts/PostOrderDetail.resolved.xml` (Maske «Auftragsdetail rückmelden») |
| `XR:` | `output/sys/XS_SYS_V250_Welti/contexts/PostOrder.resolved.xml` (Maske «Auftragsrückmeldung») |
| `XM:` | `output/sys/XS_SYS_V250_Welti/contexts/Dispo.resolved.xml` (Hauptmenü) |
| `T/`, `P/`, `FN/` | `output/db/XS_ERP_V250_Welti/sql/tables/`, `…/procedures/`, `…/functions/` |
| `DM:`, `RM:`, `WM:` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsPostOrderDetailManager.cs`, `xsPostOrderManager.cs`, `xsPostOrderWorkingHoursManager.cs` |
| `B/` | `decompiled/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/` |
| `RP/` | `decompiled/XS2.App.ReportingCS/XS2/App/ReportingCS/` |
| `A06`, `A10`, `A13` | `output/analysis/framework/06-logic-order-project.md`, `10-integrations.md`, `13-manager-order-address.md` (unbestätigte Analysen) |
| `H/` | `helios-erp-v2/` |
| `O/` | `helios-erp-v2/src/Modules/Helios.Modules.Order/Helios.Modules.Order.` – danach folgt die Schicht, z. B. `O/Domain/Orders/OrderTask.cs` |
| `MJ` | `helios-erp-v2/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Navigation/menu.json` |
| `Reg.` | `helios-erp-v2/docs/abweichungen-vom-original.md` |

Kennzeichnung: «Annahme» = von mir nach den Grundsätzen entschieden, nicht belegt. «Vermutet» = aus
dem Code gelesen, nicht an Daten geprüft. «laut A06/A10/A13» = nur aus der Analyse, nicht selbst
nachgelesen. Eine Fundstelle ohne Zusatz ist für diesen Entwurf gelesen.

Begriffe: Die **Etappe** heisst in den Masken «Bestellung», «Rapport» oder «Arbeitsschritt», im Code
`OrderTask`. **Menge Amort.** ist die Menge an Verkaufs- und Mietmaterial, die einem Auftrag zum
internen Preis belastet wird (Druck «Amortisation Packmaterial»). Eine Etappe schreibt sich
«Auftragsnummer-M-Etappennummer», z. B. «300-00001-M2» (`XD:410`;
`P/usp_ORDE_LL_GetPostOrderDetail.sql:172`).

**Befundlage vorweg.** Der Auftrag an diesen Entwurf nennt eine Maske mit Arbeitszeiten, Ist-Mengen,
Spesen/Zuschlägen, Abschluss und Freigabe zur Fakturierung. Im Original sind das drei getrennte
Wege, und zwei der genannten Dinge gibt es nicht:

| Was | Im Original | Stand |
|---|---|---|
| Material («Menge Amort.», interner Preis) | Maske «Auftragsdetail rückmelden» (`PostOrderDetail`), Tabelle `tblPostOrderDetail` | im Menü (`XM:164`); 123'665 Zeilen (`T/tblPostOrderDetail.sql:2`) |
| Stunden und Kilometer je Ressource | Maske «Auftragsrückmeldung» (`PostOrder`), Tabellen `tblPostOrderTask`, `tblPostOrderTaskResource` | Context vorhanden, aber **kein Eintrag im Hauptmenü** (`XM:159-168`; `MJ:176-212` kennt nur `PostOrderDetail`). Ob es einen anderen Einstieg gibt, ist nicht geprüft |
| dieselben Stunden, Kilometer, dazu Pausen und Liefermengen | Schnittstelle zum Tablet («mobileObjects»), `P/xsp_MOBJ_SetPostOrder.sql` | aktiv laut A10 K02; Prozedur zuletzt 2024 geändert (`P/xsp_MOBJ_SetPostOrder.sql:2`) |
| Zuschläge («Extra») | Unterliste der Maske `PostOrder`, Tabelle `tblPostOrderTaskExtra` | **0 Zeilen** (`T/tblPostOrderTaskExtra.sql:2`) |
| Spesen | Spalte `tblPostOrderTaskResource.decExpenses` | in den gelesenen Prozeduren nur mit 0 geschrieben (`P/usp_ORDE_SavePostOrder.sql:618`, `:652`; `P/xsp_MOBJ_SetPostOrder.sql:279`, `:316`, `:361`, `:442`) |
| «Rückmeldung abschliessen» | keine eigene Aktion: der Status 30 entsteht beim Speichern (`P/usp_ORDE_SavePostOrder.sql:493-506`) | – |
| «Freigabe zur Fakturierung» | gibt es nicht: die Rechnung legt für jede Etappe ohne Rückmeldung selbst eine an, Text «automatisch rückgemeldet» (`P/usp_INVOv2_InitNewInvoice.sql:292-320`) | – |
| Zeiterfassung mit Visum (Woche, Tag, Detail) | nur Client-Code `WM`; kein Context, keine Tabelle, keine Prozedur in dieser Installation (2.4) | tot |

Der Nachbau fasst die beiden Masken zu **einer** Maske `PostOrderDetail` mit zwei Reitern zusammen
(2.5): «Auftragsdetail» (Material, wie die Maske im Menü) und «Arbeitszeiten» (Inhalt der Maske
«Auftragsrückmeldung»). Die Rückmeldung vom Tablet ist nur als Schnittstelle beschrieben (6.4).

---

## 1. Zweck und Ablauf

1. Nach der Ausführung einer Etappe hält die Rückmeldung fest, was geleistet wurde: Stunden und
   Kilometer je Mitarbeiter und Fahrzeug sowie die verbrauchte Menge an Verkaufs- und Mietmaterial
   zum internen Preis.
2. Im Reiter «Auftragsdetail» gibt der Benutzer Dossier- und/oder Auftragsnummer (und auf Wunsch die
   Etappe) ein und drückt «Anzeigen»; die Maske listet die Positionen der Arten Verkauf und Miete
   ohne Lagermiete, mit Vorschlag für «Menge Amort.» und internem Preis
   (`XD:52-65`, `XD:406-412`; `P/usp_ORDE_GetPostOrderDetail.sql:111-160`).
3. Er hakt die Zeilen an, die gelten sollen, passt Menge und Preis an, fügt bei Bedarf einen Artikel
   hinzu, der nicht bestellt war, und speichert; die betroffenen Positionen des Auftrags steigen auf
   den Status 30 «rückgemeldet» (`XD:122-157`; `P/usp_ORDE_SavePostOrderDetail.sql:108-166`).
4. «Drucken» erzeugt die Liste «Amortisation Packmaterial»: Summen je Dossier, Auftrag, Etappe und
   Art, dazu der Betrag zu einem Prozentsatz (Vorgabe 75)
   (`B/clsOrder.cs:2621-2752`; `P/usp_ORDE_LL_GetPostOrderDetail.sql:80-213`).
5. Im Reiter «Arbeitszeiten» sucht er Etappen nach Auftrag, Dossier, Datum und Stand (disponiert,
   rückgemeldet, nicht disponiert), wählt eine und erhält alle offenen Etappen dieses Auftrags mit
   den disponierten Mitarbeitern und Fahrzeugen als Vorschlag
   (`XR:64-82`, `XR:130-152`; `P/usp_ORDE_GetPostOrderList.sql`, `P/usp_ORDE_InitPostOrder.sql`).
6. Er trägt je Ressource Stunden, bei Fahrzeugen auch Kilometer, ein und speichert; damit sind
   Etappe und Auftrag «rückgemeldet» (Status 30), und eine Ressource, die nicht disponiert war,
   wird der Etappe nachträglich zugeteilt (`P/usp_ORDE_SavePostOrder.sql:426-858`).
7. Einen eigenen Schritt «abschliessen» oder «zur Fakturierung freigeben» gibt es nicht: der Status
   entsteht beim Speichern, und die Rechnung setzt keine Rückmeldung voraus
   (`P/usp_INVOv2_InitNewInvoiceDetail.sql:804`; `P/usp_INVOv2_InitNewInvoice.sql:292-320`).
8. Die Rechnung liest später die Stunden und Kilometer je Funktion und bildet daraus
   Dienstleistungsartikel; Material rechnet sie aus den Positionen des Auftrags (Liefermenge vor
   Menge), nicht aus der Amortisation (6.6).
9. Dieselben Tabellen füllt heute die Schnittstelle zum Tablet; sie ist nicht Teil dieses Entwurfs,
   der Nachbau hält aber die Stelle frei, an der sie später andockt (6.4).
10. Im Nachbau prüft, rechnet und speichert der Server; ein Speichern ist ein Befehl und setzt
    Ist-Werte und Status gemeinsam. Weiter geht es mit der Rechnung (eigener Entwurf).

---

## 2. Aufbau der Maske

### 2.1 Einstieg

Menü «Geschäft → Auftragsdetail rückmelden» (`XM:164`; `MJ:195-198`, Maskenschlüssel
`PostOrderDetail` `MJ:583-588`). Kein anderer Context öffnet die Maske (Suche nach ihrer Kennung in
`contexts/*.resolved.xml`: nur `Dispo`). Fenstertitel «Auftragsdetail rückmelden» (`XD:178`).

### 2.2 Original «Auftragsdetail rückmelden» (`PostOrderDetail`)

| Teil | Inhalt | Tabelle / Prozedur | Fundstelle |
|---|---|---|---|
| Menü und Leiste | Neu, Speichern (Ctrl+S), Drucken (Ctrl+P), Aktualisieren, Suchen (F3), Bearbeiten-Menü | – | `XD:340-388` |
| Kopf | Dossier, Auftrags-Nr., «-M» Etappennummer, Knopf «Anzeigen» | `usp_ORDE_GetPostOrderDetail` | `XD:406-412`, `XD:52-65` |
| Gruppe «Bestellung», Leiste «Auftragsdetail» | «Hinzufügen» | Dialog `dlgInvoiceDetail` | `XD:437-441`, `XD:131-157` |
| Raster | Häkchen, Auftrag, Arbeitsschrittnr., Bestelldatum, Artikel, Menge, Liefermenge, **Menge Amort.** (änderbar), **Preis** (änderbar), Gesamt, Status, ID (Breite 0); Löschen erlaubt | `tblPostOrderDetail` | `XD:422-435` |
| Dialog «Neue Rechnungsposition erstellen» | Auftr.-Nr. (gesperrt), Artikel (Pflicht; nur Artikel der Arten 1 und 3), Preis (Vorgabe: Preis des Artikels in der Liste) | Zeile mit `intOrderDID = 0`, Status 30 | `XD:270-312`, `XD:184`, `XD:140`, `XD:155` |
| Speichern | alle Zeilen als XML an die Prozedur | `clsOrder.SavePostOrderDetail` → `usp_ORDE_SavePostOrderDetail` | `XD:122-130`; `B/clsOrder.cs:2372-2440` |
| Drucken | Liste «Amortisation Packmaterial» (`AmortisationPackmaterial.lst`); ohne Dossier- und Auftragsnummer vorher der Dialog «Amortisation Packmaterial drucken» (Bereich, Datum von/bis, Projekt-Nr., Auftrag-Nr/Schein, Prozentsatz) | `clsOrder.PrintPostOrderDetail` → `usp_ORDE_LL_GetPostOrderDetail` | `XD:9-20`; `B/clsOrder.cs:2621-2752`; `RP/dlgPostOrderDetail.cs:183-221`, `:303-393` |
| Logik im Client | `xsPostOrderDetailManager`: Gesamt = Preis × Menge Amort. nach Ändern der Menge; Preis FW = Preis bei jedem Zeilenwechsel | – | `XD:318`; `DM:57-111` |

### 2.3 Original «Auftragsrückmeldung» (`PostOrder`)

| Teil | Inhalt | Tabelle / Prozedur | Fundstelle |
|---|---|---|---|
| Suchdialog | Dossier, Auftr.-Nr., Datum von – bis, «Rückgemeldet», «nicht disponiert», Knopf «Suchen»; Treffer mit Einfachauswahl: Auftrags-Nr., Rapport, Referenz Auftrags-Nr., Status, Kunde, Datum von, Datum bis, Zeit von, Zeit bis | `usp_ORDE_GetPostOrderList` | `XR:305-377`, `XR:64-82` |
| Laden («Ok») | Auftrag der gewählten Etappe mit Etappen, Ressourcen, Zuschlägen | `usp_ORDE_InitPostOrder(@intOrderTaskID)` | `XR:373`, `XR:136-149` |
| Raster «Auftrag» | Auftrags-Nr., Rapport, Referenz Auftrags-Nr., Status, Kunde, Datum, Zeit (eine Zeile, gesperrt) | erstes Ergebnis | `XR:593-603` |
| Raster «Details» | Etappen: Nr., Status, Datum von/bis, Zeit von/bis, **Beschreibung** (änderbar) | `tblPostOrderTask` | `XR:626-634` |
| Reiter «Mitarbeiter» | links: Mitarbeiter, Funktion (nur Art 1), **Stunden**, Datum von/bis, Zeit von/bis, «Neu»; rechts «Extra»: Buchungskonto (Kontoart 2), Betrag | `tblPostOrderTaskResource` (Art 1), `tblPostOrderTaskExtra` | `XR:641-727`, `XR:296`, `XR:26-32` |
| Reiter «Fahrzeug» | Fahrzeug, Funktion (nur Art 4), **Stunden**, **Km**, Datum von/bis, Zeit von/bis, «Neu» | `tblPostOrderTaskResource` (Art 2) | `XR:728-762`, `XR:299` |
| Reitertitel | mit Anzahl der Zeilen | – | `XR:270-279` |
| Speichern | vier Tabellen als XML; danach wird die Trefferliste neu gelesen | `clsOrder.SavePostOrderTaskResource` → `usp_ORDE_SavePostOrder` | `XR:531`, `XR:102-128`; `B/clsOrder.cs:2310-2370` |
| Logik im Client | keine: der Abschnitt `Others` ist leer, `xsPostOrderManager` ist nicht eingebunden | – | `XR:492`; laut A13 1.2 |

Auswahllisten der Maske: Mitarbeiter samt Agenturmitarbeitern
(`usp_EMPL_GetEmployeeAndTempresourceList`, `XR:37-44`), Fahrzeuge (`usp_VEHI_GetVehicleList`,
`XR:55-62`), Funktionen (`usp_EMPL_GetEmpVehFunction`, `XR:19-25`), Buchungskonten der Art 2
(`XR:26-32`), Status aus der Typgruppe 1092 (`XR:11-18`).

### 2.4 Kern, Zusatz, tot

| Einstufung | Was | Begründung / Fundstelle |
|---|---|---|
| Kern | Reiter «Auftragsdetail» ganz: Anzeigen, Anhaken, Menge Amort., Preis, Hinzufügen, Speichern, Drucken | 2.2 |
| Kern | Reiter «Arbeitszeiten»: Suchen, Laden mit Vorschlag aus der Disposition, Stunden und Kilometer je Ressource, Speichern mit Statuswechsel | 2.3; die Rechnung bildet Dienstleistungen aus diesen Stunden (6.6) |
| Zusatz | «Beschreibung» der Etappe in der Rückmeldung; Filter des Druckdialogs | `XR:633`; `RP/dlgPostOrderDetail.cs:195-221` |
| tot | `PostOrderDetail`: Suchdialog (F3) und alle Mietkonto-Aufgaben der Aktion «Request». Der Dialog bindet Datenquellen, die es in der Maske nicht gibt (`bndCustomerList`, `bndTypeSaldoStatus`, `bndRentAccountSelectList`, `bndRentBalance`), und ruft Kommandos, die nicht in der Kommandoliste stehen (`InitRentAccount`, `GetCustomerList`) | `XD:66-115`, `XD:189-269` gegenüber `XD:180-187`, `XD:159-169` |
| tot | `PostOrderDetail`: «Neu» in Menü und Leiste (Kennung `AddNewRentAccount` ohne Aufgabe) | `XD:342`, `XD:376`, `XD:131-157` |
| tot | `PostOrder`: Dialoge «Neue Resourcen hinzufügen» (`dlgEmployee`, `dlgVehicle`): kein Steuerelement löst die Aktion «Request» mit ihrer Kennung aus; «Neu» legt die Zeile direkt an | `XR:83-101`, `XR:378-487`, `XR:670`, `XR:748` |
| tot | `PostOrder`: Aktion «Save» (kein Ereignis; «Speichern» ruft «Request»), «Drucken» (die Aktion `Print` fehlt), Kommandos, die nur in der Kommandoliste stehen oder nur den toten Dialogen dienen (`GetOrderListPostOrder`, `GetCustRentAccountDetail`, `GetWarehouseMappingParentElement`, `GetItemList`, `GetVehicle`, `GetLedgerAccount`, `GetTimeList`); Titel der Leiste «Mietkonto» | `XR:217-233`, `XR:531-533`, `XR:3-234`, `XR:236-253`, `XR:562` |
| tot | `xsPostOrderManager` (Stunden = Zeit bis − Zeit von): in keinem Context eingebunden | `RM:51-90`; `XR:492` |
| tot | `xsPostOrderWorkingHoursManager` (Zeiterfassung mit Überlappungsprüfung und Visum): kein Context nennt seine Steuerelemente (Suche nach `WorkingHours` in `contexts/`: kein Treffer); keine Tabelle mit `WorkingHours` in `T/`; `tblLedgerAccount` hat die Spalten `IsAmount`, `IsDateTo`, `IsVehicle`, `IsRemarks` nicht, die der Code liest | `WM:130-232`, `WM:305-331`; `T/tblLedgerAccount.sql:7-18` |
| tot | Prozeduren ohne Aufrufer (Kopfzeilen: weder Prozedur, Context noch Client-Code): `usp_ORDE_SavePostOrderTaskResource`, `usp_ORDE_CheckforExistingPOTR`, `usp_COMM_GetVATtaxPerPostOrderTask` | Kopf der Dateien in `P/` |
| nicht benutzt | Zuschläge «Extra» und Spesen (Befundlage oben) | `T/tblPostOrderTaskExtra.sql:2` |
| nicht im Menü | Maske `AbacusTransfer` (Lohnarten-Export, 6.5) | `XM:159-168`; laut A10 K16 «nicht erreichbar» |

### 2.5 Aufbau im Nachbau

Eine Maske `PostOrderDetailPage`, Titel «Auftragsdetail rückmelden». Anordnung, Beschriftungen und
Reihenfolge der Spalten bleiben; die beiden Originalmasken liegen als Reiter nebeneinander.

**Werkzeugleiste:** Speichern (Ctrl+S, nur wenn `active`), Drucken, Aktualisieren, Suchen (F3; öffnet
im Reiter «Arbeitszeiten» den Suchdialog, im Reiter «Auftragsdetail» setzt es den Zeiger in das Feld
«Dossier»). «Neu» entfällt (im Original ohne Wirkung).

**Reiter «Auftragsdetail»** (Vorgabe beim Öffnen):

- Kopfzeile: «Dossier» (`w-32`), «Auftrags-Nr.» (`w-32`), «-M» (`w-14`), «Anzeigen». Enter in einem
  der Felder löst «Anzeigen» aus.
- Gruppe «Bestellung» mit Leiste «Auftragsdetail»: «Hinzufügen», «Löschen» (gewählte gespeicherte
  Zeile).
- Eingabetabelle, eine Zeile je Eintrag: Häkchen (`w-10`), Auftrag (`w-24`), Arbeitsschrittnr.
  (`w-14`), Bestelldatum (`w-24`), Artikel (Rest, mit Zusatz «(V)» bzw. «(M)»), Menge (`w-20`),
  Liefermenge (`w-20`), Menge Amort. (Eingabe `w-24`), Preis (Eingabe `w-24`), Gesamt (`w-24`),
  Status (`w-36`). Feste Breiten zusammen 880 px; bei 1280 px bleiben dem Artikel rund 340 px.
- Dialog «Neue Position erstellen»: Auftr.-Nr. (gesperrt), Etappe (Auswahl, Vorgabe nach RF-08),
  Artikel (Picker mit Suche auf dem Server), Preis.
- Dialog «Amortisation Packmaterial drucken»: Bereich, Datum von, bis, Projekt-Nr., Auftrag-Nr/Schein
  (zwei Felder mit «/»), Prozentsatz.

**Reiter «Arbeitszeiten»:**

- Suchdialog wie im Original: Dossier, Auftr.-Nr., Datum von – bis, Rückgemeldet, nicht disponiert,
  «Suchen»; Trefferliste `Table singleLine` mit Blättern: Auftrags-Nr. (`w-24`), Rapport (`w-14`),
  Referenz Auftrags-Nr. (`w-24`), Status (`w-36`), Kunde (Rest), Datum von (`w-24`), Datum bis
  (`w-24`), Zeit von (`w-16`), Zeit bis (`w-16`). «Ok» lädt den Auftrag der gewählten Etappe.
- Gruppe «Auftrag»: eine Textzeile (Auftrags-Nr., Referenz Auftrags-Nr., Status, Kunde, Dossier) statt
  eines Rasters mit immer genau einer Zeile.
- Gruppe «Details»: Etappen des Auftrags: Nr. (`w-14`), Status (`w-36`), Datum von (`w-24`), Datum
  bis (`w-24`), Zeit von (`w-16`), Zeit bis (`w-16`), Beschreibung (Eingabe, Rest). Die gewählte
  Etappe bestimmt die Unterreiter.
- Unterreiter «Mitarbeiter (n)»: Mitarbeiter (Picker, mindestens `w-56`), Funktion (`w-44`), Stunden
  (`w-20`), Pause (`w-16`, nur Anzeige), Datum von (`w-28`), Datum bis (`w-28`), Zeit von (`w-20`),
  Zeit bis (`w-20`); «Neu», «Löschen». Zusammen 928 px.
- Unterreiter «Fahrzeug (n)»: Fahrzeug (`w-56`), Funktion (`w-44`), Stunden (`w-20`), Km (`w-20`),
  Datum von/bis (`w-28`), Zeit von/bis (`w-20`); «Neu», «Löschen». Zusammen 944 px.
- Die Unterliste «Extra» entfällt (9.1, W-Rm-04); die Tabelle der Mitarbeiter nimmt die ganze Breite.
- Gesperrte Zeilen (verrechnet oder an den Lohn übertragen, RF-45) sind grau und tragen ein
  Kennzeichen; eine verrechnete Etappe ist als Ganzes nur lesbar.

Ungespeicherte Eingaben meldet die Maske dem Rahmen (`onDirtyChange`); ein Wechsel des Reiters, ein
neues «Anzeigen» oder ein neues Laden fragt vorher nach. Konflikt (409): «Aktuellen Stand laden».
Die Maske nimmt eine Anfrage des Rahmens an (`useScreenRequest`): Auftragsnummer, auf Wunsch
Etappennummer und Reiter, damit Auftrag und Dossier später hierher springen können.

---

## 3. Datenmodell für den Nachbau

### 3.1 Zielmodul: Entscheid

Die Rückmeldung liegt ganz im Modul **`Helios.Modules.Order`** (Ordner `Feedback`), nichts davon im
Modul `Helios.Modules.Disposition`. Die Annahme des Koordinators trifft zu. Gründe:

1. **Ein Speichern, eine Klammer.** Das Speichern der Arbeitszeiten schreibt in einem Zug die
   Ist-Zeilen, den Status von Etappe, Auftrag und Positionen und allenfalls eine neue Zuteilung
   (`P/usp_ORDE_SavePostOrder.sql:460-858`, eine Transaktion). Zwischen Modulen gibt es keine
   gemeinsame Transaktion (Vertrag 1.2); nur im selben `OrderDbContext` bleibt das unteilbar.
2. **Die Ist-Werte hängen an Schlüsseln des Auftrags:** Etappe, Position, Zuteilung
   (`T/tblPostOrderTask.sql:8-9`, `T/tblPostOrderTaskResource.sql:9`, `T/tblPostOrderDetail.sql:8-10`).
   Die Prozeduren heissen `usp_ORDE_…`.
3. **Die Disposition plant, sie führt keine Ist-Werte.** Ihr Ergebnis, die Zuteilungen, liegt bereits
   im Auftrag (`orders.order_task_assignments`); die Rückmeldung liest sie dort als Vorschlag.
   Das Modul Disposition ist heute ein leeres Gerüst und erhält seinen eigenen Entwurf.
4. **Abnehmer** der Ist-Werte sind Rechnung, Auswertungen und die Tablet-Schnittstelle; sie finden
   alles, was eine Etappe betrifft, in einem Modul (6.4 bis 6.7).

Die Maske ist damit eine zweite Sicht auf denselben Auftrag, mit eigenem Recht (`order.feedback.*`),
eigenem Controller und eigenem Ordner in der Oberfläche.

### 3.2 Aggregate

```
OrderTaskReport (orders.order_task_reports)                      Rückmeldung einer Etappe, 1:1; eigene Versionsmarke
 └─ OrderTaskReportResource (orders.order_task_report_resources) Ist-Zeile je Ressource (Stunden, Km, Pause)

OrderPositionReport (orders.order_position_reports)              Amortisationszeile; eigenes Aggregat, eigene Versionsmarke
```

Alle Entitäten sind mandantengebundene `AuditableEntity` mit `LegacyId`, weichem Löschen und
Versionsmarke (`xmin`). Mengen, Stunden und Kilometer `decimal(10,2)`, Geld `decimal(18,2)`. Datum
ohne Wert ist `null` (Original 01.01.1900), Zeit ohne Wert ist `null`.

Die Ist-Zeilen einer Etappe werden **gemeinsam** gespeichert (ein Befehl je Etappe), weil das
Speichern den Status setzt und das Original die Zeilen als Satz ersetzt
(`P/usp_ORDE_SavePostOrder.sql:597-666`). Damit jede Änderung an den Zeilen die Versionsmarke der
Rückmeldung ändert, führt `OrderTaskReport` einen Zähler `Revision`, den jedes Speichern erhöht.

### 3.3 `OrderTaskReport` (Rückmeldung einer Etappe)

| Feld | Typ | Pflicht | Herkunft (`tblPostOrderTask`) / Bemerkung |
|---|---|---|---|
| `TaskId` | `OrderTaskId` | ja | `intOrderTaskID`; je Etappe höchstens eine nicht gelöschte Rückmeldung |
| `OrderId` | `OrderEntryId` | ja | `intOrderID` |
| `Status` | `int` | ja | `intStatus`: 30 rückgemeldet; 35, 40, 45 setzt später die Rechnung (`P/usp_INVO_SaveInvoice.sql:897-925`), das Löschen einer Rechnung setzt 30 (`P/usp_INVO_DeleteInvoice.sql:122-126`). Der Wert 25 kommt nur im Vorschlag vor (`P/usp_ORDE_InitPostOrder.sql:355`); gespeichert wird 30 (`P/usp_ORDE_SavePostOrder.sql:575`) |
| `IsAutomatic` | `bool` | ja | neu: von der Rechnung ohne Eingabe angelegt (Original: Text «automatisch rückgemeldet», `P/usp_INVOv2_InitNewInvoice.sql:300`). Wird `false`, sobald jemand Ist-Zeilen speichert |
| `Description` | `string(4000)`, reiner Text | nein | `strDescription`; Vorgabe ist die Bezeichnung der Etappe (`P/usp_ORDE_InitPostOrder.sql:358`) |
| `DateFrom`, `DateTo` | `DateOnly`, `DateOnly?` | ja, nein | `dtmDateFrom`, `dtmDateTo`: Abschrift der Etappe beim Anlegen. Die Rechnung überschreibt `DateFrom` mit ihrem Leistungsdatum (`P/usp_INVO_SaveInvoice.sql:933-940`) |
| `TimeFrom`, `TimeTo` | `TimeOnly?` | nein | `dtmTimeFrom`, `dtmTimeTo`: Abschrift der Kunden-Zeiten der Etappe (`P/usp_ORDE_InitPostOrder.sql:361-362`) |
| `Revision` | `int` | ja | neu: Zähler der Speicherungen (3.2) |
| `Resources` | Liste `OrderTaskReportResource` | – | 3.4 |
| `LegacyId` | `int?` | nein | `intPostOrderTaskID` |

Nicht geführt: `intOrderDocID` (Rapportnummer, seit 2015 stillgelegt: `P/usp_ORDE_SavePostOrder.sql:514-559`
auskommentiert; alle Schreiber setzen 0 oder reichen den Wert durch), `intRentAccountDID` (alle
Schreiber setzen 0: `P/usp_ORDE_SavePostOrder.sql:574`, `P/usp_INVOv2_InitNewInvoice.sql:297`,
`P/xsp_MOBJ_SetPostOrder.sql:230`), `intTaskNumber`, `intCompDepID`, `intCompDepBraID` (doppelt zu
Etappe und Auftrag).

### 3.4 `OrderTaskReportResource` (Ist-Zeile je Ressource)

| Feld | Typ | Pflicht | Herkunft (`tblPostOrderTaskResource`) / Bemerkung |
|---|---|---|---|
| `ReportId` | `OrderTaskReportId` | ja | `intPostOrderTaskID` |
| `TaskId` | `OrderTaskId` | ja | neu, doppelt zur Rückmeldung; für Abfragen der Abnehmer |
| `AssignmentId` | `OrderTaskAssignmentId?` | nein | `intTaskResourceID` (0 → leer): die Zuteilung, aus der die Zeile vorgeschlagen wurde |
| `ResourceKind` | `int` 1 bis 4 | ja | wie `OrderTaskAssignment.ResourceKind` (AE 3.5): aus `intResourceType` und `intResourceID` über `LegacyResourceKey.Map` (Agentur-Ressourcen = Schlüssel + 100'000) |
| `ResourceId` | `Guid` | ja | Mitarbeiter, Fahrzeug, Agenturmitarbeiter oder Agenturfahrzeug (Modul Mitarbeiter) |
| `FunctionId` | `Guid?` | nein | `intFunctionID`; ohne Funktion kann die Rechnung keinen Artikel ableiten (6.6) |
| `DateFrom`, `DateTo` | `DateOnly` | ja | `dtmDateFrom`, `dtmDateTo`; `DateTo` nie vor `DateFrom` |
| `TimeFrom`, `TimeTo` | `TimeOnly?` | nein | `dtmTimeFrom`, `dtmTimeTo` |
| `HoursWorked` | `decimal(10,2)` ≥ 0 | ja | `decHoursWorked` |
| `Kilometres` | `decimal(10,2)` ≥ 0 | ja | `decKm`; in der Maske nur bei Fahrzeugen (`XR:740`) |
| `BreakHours` | `decimal(10,2)` ≥ 0 | ja | `decBreak`; schreibt nur die Tablet-Schnittstelle (`P/xsp_MOBJ_SetPostOrder.sql:278`, `:482`) |
| `InvoiceId` | `Guid?` | nein | `intInvoiceID`; 0 und der Platzhalter 999'999 (`XR:175`; `P/usp_ORDE_InitPostOrder.sql:430`) → leer. Setzt später die Rechnung |
| `IsPayrollTransferred`, `PayrollTransferredAt` | `bool`, `DateTime?` | ja, nein | `IsTransferred`, `dtmAbacusTransferDate` (`P/usp_EMPL_SaveAbacusTransfer.sql:55-61`); ohne Oberfläche aufbewahrt (6.5) |
| `Origin` | `int`: 0 Übernahme, 1 Maske, 2 Schnittstelle | ja | neu |
| `LegacyId` | `int?` | nein | `intPostTaskResourceID` |

Nicht geführt: `decExpenses`, `decAmount` (Befundlage: nur 0), `intCompDepID`, `intCompDepBraID`.

### 3.5 `OrderPositionReport` (Amortisationszeile)

| Feld | Typ | Pflicht | Herkunft (`tblPostOrderDetail`) / Bemerkung |
|---|---|---|---|
| `OrderId`, `TaskId` | Ids | ja | `intOrderID`, `intOrderTaskID` |
| `PositionId` | `OrderPositionId?` | nein | `intOrderDID`; 0 → leer = Zusatzposition aus «Hinzufügen» (`XD:140`) |
| `ItemId` | `Guid` | ja | `intItemID` |
| `ItemNumber`, `ItemName`, `GroupTypeNumber` | `string(50)`, `string(500)`, `int` | ja | Momentaufnahme des Artikels, wie bei `OrderPosition` (AE 3.4); das Original liest den Text bei jedem Laden und hängt « (V)» bzw. « (M)» an (`P/usp_ORDE_GetPostOrderDetail.sql:121-126`) |
| `AmortizedQuantity` | `decimal(10,2)` | ja | `decQtyPost` |
| `UnitPrice` | `decimal(18,2)` | ja | `decPrice` (interner Preis) |
| `Amount` | `decimal(18,2)` | ja | `decGrossAmount`; im Nachbau immer nach RF-10 gerechnet |
| `LegacyId` | `int?` | nein | `intPostOrderDID` |

Nicht geführt: `decQty`, `decQtyDelivered`, `decHRPeriod` (Abschriften der Position; die Maske zeigt
Menge und Liefermenge neu aus der Position, bei einer Zusatzposition 0), `decPriceFC`,
`decGrossAmountFC` (0 bzw. Kopie des Preises: `P/usp_ORDE_GetPostOrderDetail.sql:132-134`,
`DM:63-81`; kein Leser), `intStatus` (immer 30: `P/usp_ORDE_SavePostOrderDetail.sql:143`),
Bereich und Sparte.

### 3.6 Eindeutige Regeln und Indizes

- `order_task_reports`: `(tenant_id, task_id)` eindeutig unter nicht gelöschten Zeilen; Index auf
  `order_id`.
- `order_task_report_resources`: Indizes auf `report_id`, `task_id`, `invoice_id` und
  `(tenant_id, resource_kind, resource_id, date_from)` (Stunden je Ressource und Monat,
  `FN/udf_EMPL_HoursWorkedPerMonth.sql:19-25`). Je Rückmeldung ist `(resource_kind, resource_id,
  date_from)` unter nicht gelöschten Zeilen eindeutig (RF-36).
- `order_position_reports`: `(tenant_id, position_id)` eindeutig unter nicht gelöschten Zeilen mit
  `position_id`; Indizes auf `task_id` und `order_id`.
- Jede Tabelle: `(tenant_id, legacy_id)` eindeutig.

### 3.7 Nummernvergabe

Keine. Die Rapportnummer (`tblOrderDocument`, Art 1) ist stillgelegt (3.3). Schlüssel sind `Guid`;
das Original reserviert schon beim Laden Schlüssel und zählt `xst_AutoId` hoch
(`P/usp_ORDE_InitPostOrder.sql:346-391`, `P/usp_ORDE_GetPostOrderDetail.sql:76`, `:320-327`).

### 3.8 Verweise über Modulgrenzen (nur Ids)

| Feld | Zielmodul |
|---|---|
| `ResourceId`, `FunctionId` | Mitarbeiter (Mitarbeiter, Fahrzeug, Agentur-Ressourcen, Funktion) |
| `ItemId` | Artikel |
| `InvoiceId` | Rechnung |

`TaskId`, `OrderId`, `PositionId`, `AssignmentId` bleiben im Modul.

### 3.9 Statusmodell

Die Rückmeldung führt keinen neuen Statuswert ein. Sie hebt die vorhandenen Felder von Auftrag,
Etappe und Position (AE 3.9) auf 30 und führt an der Rückmeldung selbst den Stand gegenüber der
Rechnung. Entscheidungstabelle (Original; die Spalte «Nachbau» nennt nur die Abweichung):

| Auslöser | Auftrag (Kopf) | Etappe | Positionen | Rückmeldung der Etappe | Fundstelle | Nachbau |
|---|---|---|---|---|---|---|
| Arbeitszeiten speichern, mindestens eine Zeile mit Stunden ≠ 0 | max(alt, 30) | max(alt, 30) | alle Positionen der Art 2 (Dienstleistung) des **ganzen Auftrags** = 30, ohne Vergleich | neu oder ersetzt, Status 30 | `P/usp_ORDE_SavePostOrder.sql:493-506`, `:567-591`, `:851-858` | Positionen der Art 2 **dieser Etappe**, nur anheben (F-Rm-01); Zeile zählt auch mit Km > 0 (RF-33) |
| Arbeitszeiten speichern, keine Zeile mit Stunden ≠ 0 | – | – | – | unverändert; alte Zeilen bleiben stehen | `P/usp_ORDE_SavePostOrder.sql:426-430`, `:473-482` | Zeilen werden gelöscht, Status bleibt (F-Rm-04) |
| Auftragsdetail speichern (angehakte Zeile mit Position) | – | – | diese Position: 30, wenn kleiner | – | `P/usp_ORDE_SavePostOrderDetail.sql:108-112` | gleich |
| Auftragsdetail speichern (Zusatzposition) | – | – | – | – | `P/usp_ORDE_SavePostOrderDetail.sql:126-154` | gleich |
| Rückmeldung vom Tablet | – | – | neue Position: 30; Liefermenge bestehender Positionen wird erhöht | fehlt sie: neu mit 30 | `P/xsp_MOBJ_SetPostOrder.sql:222-249`, `:508-512`, `:541-583`; kein `UPDATE tblOrderTask` und kein `UPDATE tblOrder` in der Datei | 6.4 |
| Rechnung anlegen (Dossier) | – | – | – | für jede Etappe des Dossiers ohne Rückmeldung: neu mit 30, «automatisch rückgemeldet» | `P/usp_INVOv2_InitNewInvoice.sql:292-320` | Angebot `EnsureTaskReports` (6.6) |
| Rechnung speichern | Status der Rechnung | – | 35, 40 oder 45, Rechnungsbezug | Status der Rechnung; Ist-Zeilen erhalten den Rechnungsbezug | `P/usp_INVO_SaveInvoice.sql:897-959` | Entwurf der Rechnung; im Auftrag gebaut: `MarkInvoiced` |
| Rechnung löschen | 30 | – | 30, ohne Rechnungsbezug | 30; Ist-Zeilen ohne Rechnungsbezug | `P/usp_INVO_DeleteInvoice.sql:102-131` | im Auftrag gebaut: `ResetInvoiced` (Reg. A-067) |
| Disposition hebt die Sperre auf | 15 (ohne Vergleich) | 15 | – | – | AE 3.9 | nicht ab 30 (`O/Domain/Calculation/OrderStatusRules.cs:103`) |

Folgen im Nachbau:

- Der Status sinkt durch die Rückmeldung nie (`OrderStatusRules.Raise`,
  `O/Domain/Calculation/OrderStatusRules.cs:66`).
- Eine rückgemeldete Etappe (30) bleibt im Auftrag gesperrt (bearbeitbar ist sie nur von 15 bis 24,
  AE R-36) und lässt sich von der Disposition nicht mehr zurücksetzen. Ein «Zurücknehmen» der
  Rückmeldung gibt es wie im Original nicht (Annahme: wird nicht gebraucht; Korrekturen geschehen an
  den Ist-Zeilen).
- Eine Rückmeldung mit `Status` ≥ 35 ist verrechnet und nur noch lesbar (RF-45).

### 3.10 Was die Rückmeldung vom Auftrag nutzt und was ihm fehlt

**Vorhanden und genutzt** (nichts davon wird geändert):

| Was | Wo | Wozu |
|---|---|---|
| `OrderTask.Status`, `RaiseStatus(int)`; `Number`, `Name`, `DateFrom`, `DateTo`, `CustomerTimeFrom/To`, `DepotTimeFrom/To`, `OrderId` | `O/Domain/Orders/OrderTask.cs:54-70`, `:207` | Suche, Vorschlag, Status 30 |
| `OrderEntry.Status`, `RaiseStatus(int)`; `Number`, `Title`, `CustomerId`, `DossierId`, `DepartmentId`, `SourceOrderId` | `O/Domain/Orders/OrderEntry.cs` | Kopfzeile, Status 30, «Referenz Auftrags-Nr.» |
| `OrderPosition.Status`, `RaiseStatus(int)`; `Quantity`, `DeliveredQuantity`, `ItemId`, `ItemNumber`, `ItemName`, `GroupTypeNumber`, `IsWarehouseRent`, `TaskId`, `OrderId` | `O/Domain/Orders/OrderPosition.cs:41-66`, `:211` | Vorschlag der Amortisation, Status 30 |
| `OrderTaskAssignment`: `ResourceKind`, `ResourceId`, `FunctionId`, `DateFrom`, `DateTo`, `DepotTimeFrom/To`; `Create(…)`, `OrderTaskAssignment.ScheduledState` | `O/Domain/Orders/OrderTaskAssignment.cs:103`, `:118-128`, `:150` | Vorgaben aus der Disposition; nachträgliche Zuteilung (RF-38) |
| `OrderStatusRules.Reported` (30), `Raise`, `InvoiceCaptured` (35) | `O/Domain/Calculation/OrderStatusRules.cs:37-46`, `:66` | Statusregeln |
| Repositories `IOrderEntryRepository` (`GetByIdAsync`, `ListByIdsAsync`), `IOrderTaskRepository` (`GetByIdAsync`, `ListByOrderAsync`), `IOrderPositionRepository` (`GetByIdAsync`, `ListByTaskAsync`), `IOrderTaskAssignmentRepository` (`ListByTasksAsync`, `Add`) | `O/Domain/Orders/IOrderEntryRepository.cs`, `IOrderRepositories.cs:6-95` | Laden und Ändern in den Befehlen |
| Ports `IDossierDirectory.GetManyAsync` (Dossiernummern), `ICustomerDirectory.GetAsync` (Kundenname im Druck), `IDepartmentDirectory.GetAsync`, `IItemCatalog.GetAsync` (Momentaufnahme eines Artikels), `IOrderResourceDirectory.FindAsync` (Ressource vorhanden und aktiv), `IOrderPrintLayoutSource.GetAsync` (Drucklayout) | `O/Application/Common/Ports/*.cs`, `O/Application/Assignments/OrderResourceDirectory.cs:23-45`, `O/Application/Papers/OrderPrintLayoutSource.cs:17-32` | Namen, Prüfungen, Druck |
| Befehle `MarkTaskReported(TaskId)`, `MarkPositionReported(PositionId)`, `SetDeliveredQuantity(PositionId, Quantity)` | `O/Application/Integration/OrderFollowUpOffers.cs:252`, `:299`, `:483` | bleiben für die Tablet-Schnittstelle. Die Befehle der Rückmeldung rufen im selben Modul direkt `RaiseStatus` auf und schicken keinen zweiten Befehl (sonst speichert die Klammer mitten im Ablauf, Vertrag 1.2) |
| Befehle `MarkInvoiced`, `ResetInvoiced`, `MarkPositionsAsInvoiced` | `O/Application/Integration/OrderFollowUpOffers.cs:342`, `:404`, `:444` | Rechnung; unverändert |

**Fehlt und entsteht in diesem Entwurf:**

| Was fehlt | Lösung |
|---|---|
| Ist-Zeiten, Kilometer, Pause je Ressource | `OrderTaskReportResource` (3.4) |
| Rückmelde-Kopf je Etappe mit Stand gegenüber der Rechnung | `OrderTaskReport` (3.3) |
| Amortisationsmenge und interner Preis je Position, auch ohne Position | `OrderPositionReport` (3.5) |
| Suche über Etappen nach Statusfenster, Datum, Auftragsnummer, Dossier; Positionen der Arten 1 und 3 eines Dossiers oder Auftrags; Auftrag nach Nummer | neue Lesesicht `IOrderFeedbackReader` in eigenen Dateien (8.2); die bestehenden Repositories bleiben, wie sie sind |
| Interner Preis eines Artikels (feste Preisliste) | Port `IAmortizationPriceSource` (6.2) |
| Ist-Menge einer Position | fehlt **nicht**: `OrderPosition.DeliveredQuantity` («Liefermenge») ist vorhanden; sie wird von Lager und Tablet geschrieben und in der Rückmeldung nur gezeigt (`XD:429` gesperrt) |
| Status «Rückmeldung abgeschlossen» oder «freigegeben» je Etappe | fehlt mit Absicht: das Original kennt ihn nicht (Befundlage); Frage 4 |

---

## 4. Regeln und Rechnungen

Schreibweise: `R2(x)` = kaufmännisch auf zwei Stellen (`MidpointRounding.AwayFromZero`). `GPD` =
`P/usp_ORDE_GetPostOrderDetail.sql`, `SPD` = `P/usp_ORDE_SavePostOrderDetail.sql`, `LPD` =
`P/usp_ORDE_LL_GetPostOrderDetail.sql`, `GPL` = `P/usp_ORDE_GetPostOrderList.sql`, `IPO` =
`P/usp_ORDE_InitPostOrder.sql`, `SPO` = `P/usp_ORDE_SavePostOrder.sql`.

### 4.1 Reiter «Auftragsdetail»: Auswahl, Vorgaben, Rechnung

| Nr. | Regel | Fundstelle |
|---|---|---|
| RF-01 | Mindestens Dossier- oder Auftragsnummer ist nötig; ohne beide erscheint nichts. Eine unbekannte Nummer ergibt eine leere Liste. Die Etappennummer wirkt nur zusammen mit der Auftragsnummer. Kein Filter auf Status, Bereich oder Datum | `GPD:49-67` |
| RF-02 | Vorschlagszeilen: nicht gelöschte Positionen nicht gelöschter Etappen, deren Artikelgruppe die Art 1 (Verkauf) oder 3 (Miete) hat und nicht Lagermiete ist, und für die es noch keine Amortisationszeile gibt. Im Nachbau entscheiden die Momentaufnahmen `GroupTypeNumber` und `IsWarehouseRent` der Position | `GPD:146-159` |
| RF-03 | Vorgabe «Menge Amort.»: Art 3 → 0; sonst die Liefermenge, wenn sie > 0 ist, sonst die Menge | `GPD:130` |
| RF-04 | Vorgabe «Preis»: Preis des Artikels in der **internen Preisliste** am heutigen Tag; die Preisliste ist fest die Nummer 83 («always internal price list»). Ohne Preis 0. Nachbau: Port `IAmortizationPriceSource`, Einstellung `Helios:Order:Feedback:InternalPriceListLegacyId` (Vorgabe 83), Stichtag heute | `GPD:42-46`, `GPD:131`; `XD:47` |
| RF-05 | Gespeicherte Zeilen erscheinen mit ihrer Menge, ihrem Preis und ihrem Betrag und sind angehakt; auch Zusatzpositionen und Artikel mit Lagermiete (der Filter ist dort auskommentiert) | `GPD:215-263`, `GPD:175`, `GPD:259` |
| RF-06 | Sortierung: Auftragsnummer, Etappennummer, Artikeltext | `GPD:330-333` |
| RF-07 | Das Häkchen bestimmt, was gespeichert wird: nicht angehakte Zeilen werden übergangen. Vorschläge kommen ohne, gespeicherte Zeilen mit Häkchen. Nachbau: gespeicherte Zeilen bleiben angehakt (nicht abwählbar); entfernt wird mit «Löschen» (RF-13) | `SPD:88-89`; `GPD:145`, `GPD:249` |
| RF-08 | Zusatzposition («Hinzufügen»): Auftrag und Etappe der markierten Zeile, Artikel aus der Liste der Arten 1 und 3, Preis nach RF-04 (änderbar), Menge Amort. 0, Status 30. Nachbau: Etappe = die der markierten Zeile, sonst die Etappe aus dem Kopf, sonst die Etappe mit der kleinsten Nummer; ohne Auftragsnummer ist «Hinzufügen» gesperrt. Der Server holt Nummer, Bezeichnung und Art des Artikels über `IItemCatalog` und lehnt andere Arten als 1 und 3 ab | `XD:131-157`, `XD:184`; `SPD:114-124` |
| RF-09 | Speichern einer Zeile mit Position hebt den Status der Position auf 30, wenn er kleiner ist. Auftrag und Etappe bleiben unberührt | `SPD:108-112` |
| RF-10 | **Gesamt** = `R2(Menge Amort. × Preis)`. Der Server rechnet bei jedem Speichern; die Oberfläche rechnet beim Ändern von Menge **oder** Preis mit | `DM:96-103`; `LPD:91` |
| RF-11 | Druck: Zeilenbetrag = Menge Amort. × Preis; Summen je Dossier, je Auftrag, je Etappe und je Etappe und Art («Verkauf» für Art 1, sonst «Miete»); neben jeder Summe der **Betrag zum Prozentsatz** = `R2(Summe × Prozent / 100)`. Prozent 0 oder leer gilt als 100. Die Etappe trägt den Namen ihres Dispositionsbereichs, das Dossier den Kunden | `LPD:60-61`, `LPD:91`, `LPD:110-137`, `LPD:145-213` |
| RF-12 | Druckfilter: «Datum von» der Etappe im Zeitraum (Vorgabe 01.01.2000 bis heute), Bereich des Auftrags, Dossier, Auftrag, Etappe; nur Arten 1 und 3 ohne Lagermiete. Prozentsatz Vorgabe 75 | `LPD:74-78`, `LPD:99-107`; `B/clsOrder.cs:2641-2646`; `RP/dlgPostOrderDetail.cs:189-190` |
| RF-13 | Löschen einer gespeicherten Zeile entfernt die Amortisationszeile; der Status der Position bleibt. Im Original ohne Wirkung (F-Rm-13) | – |
| RF-14 | Höchstens 2'000 Zeilen je «Anzeigen»; sind es mehr, meldet die Maske «Bitte Auftrag oder Etappe angeben» (Annahme; das Original liefert alles) | – |

### 4.2 Reiter «Arbeitszeiten»: Welche Etappen erscheinen

| Nr. | Regel | Fundstelle |
|---|---|---|
| RF-20 | **Statusfenster** der Etappe (Tabelle unten) | `GPL:76-92`, `GPL:225` |
| RF-21 | Weitere Filter: Auftragsnummer (genau), Dossiernummer (genau), Datum: «von» und «bis» gesetzt → `Datum von` der Etappe ≥ von **und** `Datum bis` der Etappe ≤ bis (eine Etappe ohne `Datum bis` gilt als erfüllt); nur «von» → `Datum von` der Etappe = dieser Tag. Nachbau zusätzlich: nur «bis» → `Datum von` ≤ bis (im Original ein Fehler, F-Rm-09) | `GPL:209-217`, `GPL:242-259` |
| RF-22 | **Kein Filter auf den Bereich**: die Maske übergibt den Bereich des Benutzers, die Prozedur wertet ihn seit 2015 nicht mehr aus («select overall departments»). Der Nachbau zeigt ebenfalls alle Bereiche | `XR:78`; `GPL:188-197` |
| RF-23 | Spalten: Auftragsnummer, Etappennummer, Nummer des Auftrags, auf den `intReferenceOrderID` zeigt (im Nachbau `SourceOrderId`), Status der Etappe, Kunde, Datum von/bis, Kunden-Zeit von/bis. Sortiert nach Auftragsnummer, im Nachbau dann nach Etappennummer | `GPL:155-183`, `GPL:260` |
| RF-24 | **Laden** einer gewählten Etappe lädt den ganzen Auftrag: (a) jede nicht gelöschte Etappe, deren Status zwischen dem Status der gewählten Etappe und 34 liegt und die noch keine Rückmeldung hat, als neue Rückmeldung im Vorschlag; (b) alle vorhandenen Rückmeldungen des Auftrags | `IPO:249-252`, `IPO:340-383`, `IPO:418` |
| RF-25 | **Vorschlag je Etappe**: jede nicht gelöschte Zuteilung, zu der es noch keine Ist-Zeile gibt, wird eine Zeile mit Ressource, Funktion, Datum von/bis der Zuteilung, Zeit = **Depot-Zeit** der Zuteilung, Stunden 0, Kilometer 0. Je Etappe und Ressource bleibt eine Zeile (F-Rm-07) | `IPO:426-470`, `IPO:663-669` |

Statusfenster (RF-20):

| «Rückgemeldet» | «nicht disponiert» | Etappen mit Status |
|---|---|---|
| nein | nein | 25 bis 29 (disponiert, noch nicht rückgemeldet) |
| ja | nein | 30 bis 40 (rückgemeldet, auch verrechnet) |
| beliebig | ja | 15 bis 29 (auch nie disponierte) |

Etappen über 40 erscheinen nie. Etappen tragen die Werte der Rechnung (35 bis 45) nach AE 3.9 nicht;
das Fenster «30 bis 40» trifft also praktisch die Etappen mit 30.

### 4.3 Reiter «Arbeitszeiten»: Erfassen und Speichern

| Nr. | Regel | Fundstelle |
|---|---|---|
| RF-30 | Neue Zeile von Hand («Neu»): Ressource und Funktion leer, Datum von/bis und Zeit von/bis der Etappe (Kunden-Zeit), Stunden 0, Kilometer 0; Art nach dem Unterreiter (Mitarbeiter oder Fahrzeug) | `XR:154-176`, `XR:193-215` |
| RF-31 | Pflicht und Grenzen (neu; das Original prüft nichts): Ressource, Datum von; `Datum bis` leer oder vor `Datum von` → `Datum von` (wie AE R-41); Stunden und Kilometer 0 bis 99'999'999.99; Kilometer nur bei Fahrzeugen und Agenturfahrzeugen; die Funktion ist frei, ohne sie warnt die Maske «ohne Funktion nicht verrechenbar» (6.6). Die Ressource muss es geben (`IOrderResourceDirectory.FindAsync`); eine inaktive ist erlaubt, wenn sie der Etappe zugeteilt ist |  – |
| RF-32 | **Stunden** sind eine freie Eingabe mit zwei Stellen, ohne Raster und ohne Abzug. Vorschlag der Oberfläche, wenn «Zeit bis» geändert wird und die Stunden 0 sind: `Stunden = (Zeit bis − Zeit von)` in Stunden; liegt «bis» vor «von», + 24 (Mitternacht). Funktion `FeedbackHours.Between`. Das 15-Minuten-Raster des Originals gilt nur für die toten Dialoge | `RM:71-81` (nicht eingebunden); `WM:399-402`; `XR:35`; `T/tblPostOrderTaskResource.sql:18` |
| RF-33 | Eine Zeile wird gespeichert, wenn Stunden > 0 **oder** Kilometer > 0; andere Zeilen verwirft der Server stillschweigend (das Original verlangt Stunden ≠ 0 und verliert so Fahrzeuge mit Kilometern ohne Stunden) | `SPO:426-430` |
| RF-34 | **Pause** kommt nur von der Schnittstelle (`BreakHours`); die Maske zeigt sie und lässt sie beim Speichern stehen. Ob `HoursWorked` die Pause schon abgezogen hat, ist im aktiven Code nicht belegt (auskommentiert steht «Netto Stunden», `P/xsp_MOBJ_SetPostOrder.sql:622`); Annahme: Stunden sind netto, die Pause ist eine Angabe daneben | `P/xsp_MOBJ_SetPostOrder.sql:79`, `:278`; `SPO:617` |
| RF-35 | **Zuschläge und Spesen** werden nicht erfasst (Befundlage; W-Rm-04, Frage 3). Die Regel des Originals, falls sie doch gebraucht werden: je Ist-Zeile eines Mitarbeiters Zeilen mit Buchungskonto der Kontoart 2 und Betrag; Betrag 0 wird verworfen; die Rechnung bildet je Etappe und Konto eine Position mit Menge = Anzahl und Preis = Summe ÷ Anzahl | `XR:26-32`, `XR:177-192`; `SPO:432-433`, `SPO:821-846`; `P/usp_INVOv2_InitNewInvoiceDetail.sql:431-442` |
| RF-36 | Je Etappe ist dieselbe Ressource (Art und Id) am selben `Datum von` nur einmal erlaubt (Annahme; das Original bereinigt beim Laden auf eine Zeile je Ressource, RF-25) | `IPO:663-669` |
| RF-37 | **Statuswechsel beim Speichern**, sobald nach RF-33 mindestens eine Zeile bleibt: Etappe und Auftrag auf mindestens 30; Positionen der Etappe mit Art 2 (Dienstleistung) auf mindestens 30; Rückmeldung `Status` 30, falls kleiner, `IsAutomatic = false`. Bleibt keine Zeile, werden vorhandene Ist-Zeilen gelöscht und kein Status ändert sich (3.9) | `SPO:473-506`, `SPO:567-591`, `SPO:851-858` |
| RF-38 | **Zuteilung nachführen:** Ist eine rückgemeldete Ressource der Etappe nicht zugeteilt, legt der Server eine Zuteilung an (Art, Ressource, Funktion, Datum, Zeiten der Ist-Zeile als Depot- und Kunden-Zeit, `ScheduleState = 1`, kein Wunsch) und trägt sie in `AssignmentId` ein, damit Belegung und Auswertungen die Ressource sehen. Eine **bestehende** Zuteilung bleibt unverändert; das Original überschreibt deren Datum, Kunden-Zeit und Funktion mit den Ist-Werten (A-Rm-06) | `SPO:678-709`, `SPO:722-736`, `SPO:753-811` |
| RF-39 | Speichern gleicht die Zeilen einzeln ab (ändern, anlegen, löschen nach Id) statt alle zu löschen und neu zu schreiben; `BreakHours`, `InvoiceId`, `IsPayrollTransferred`, `PayrollTransferredAt` und `Origin` einer bestehenden Zeile bleiben dabei erhalten (F-Rm-05) | `SPO:597-666` |
| RF-40 | Die «Beschreibung» der Rückmeldung ist frei; Vorgabe ist die Bezeichnung der Etappe. Datum und Zeit der Rückmeldung sind Abschriften der Etappe und in der Maske gesperrt | `XR:627-633`; `IPO:357-362` |

### 4.4 Sperren und Rechte

| Nr. | Regel | Fundstelle |
|---|---|---|
| RF-45 | Eine Ist-Zeile mit `InvoiceId` oder mit `IsPayrollTransferred` ist nicht änderbar und nicht löschbar; eine Rückmeldung mit `Status` ≥ 35 ist als Ganzes gesperrt. Das Original kennt keine solche Sperre: ein erneutes Speichern setzt die Rückmeldung auf 30 und leert das Übertragungsdatum (F-Rm-05). Annahme | `SPO:567-575`, `SPO:621-622` |
| RF-46 | Die Sperren des Auftrags aus Dossier (abgeschlossen, nicht aktiv) und Kunde (gesperrt), AE R-33 und R-34, gelten für die Rückmeldung **nicht**: geleistete Arbeit muss sich auch dann festhalten lassen. Das Original prüft hier ebenfalls nichts | `SPO`, `SPD` (keine Prüfung) |
| RF-47 | Rückmelden ist bei jedem Etappenstatus von 15 bis 34 möglich, also auch ohne Disposition (Fenster «nicht disponiert»). Amortisationszeilen sind vom Status unabhängig und bleiben auch nach der Rechnung änderbar (interne Kostensicht) | `GPL:88-92`; `IPO:381`; `GPD` (kein Statusfilter) |
| RF-48 | Rechte: lesen `order.feedback.view`, anhaken/ändern/speichern/hinzufügen `order.feedback.edit`, löschen `order.feedback.delete`; drucken mit `view`. Geprüft in jedem Handler. Die Rechte der Maske «Auftrag» sind nicht nötig | Muster `O/Application/Common/OrderPermissions.cs` |

### 4.5 Vermutete Fehler des Originals (aus dem Code gelesen, nicht an Daten geprüft)

| Nr. | Befund | Fundstelle | Nachbau |
|---|---|---|---|
| F-Rm-01 | Beim Speichern der Arbeitszeiten werden **alle** Dienstleistungspositionen des Auftrags ohne Vergleich auf 30 gesetzt, auch solche anderer Etappen und solche, die schon verrechnet (35, 45) oder als fakturiert markiert (99) sind; sie gelten danach wieder als offen | `SPO:851-858` | nur Positionen der Etappe, nur anheben (RF-37) |
| F-Rm-02 | Nach dem Anlegen einer fehlenden Zuteilung erhält **jede** Ist-Zeile dieser Ressource, in allen Aufträgen, den Schlüssel der neuen Zuteilung und den Benutzer als Ersteller (die Bedingung nennt die Etappe nicht) | `SPO:711-718`, `SPO:786-793` | nur die eine Zeile (RF-38) |
| F-Rm-03 | Das Anlegen der fehlenden Zuteilung fügt 24 Werte ohne Spaltenliste in `tblOrderTaskResource` ein; die Tabelle hat 30 Spalten. Die Anweisung scheitert, sobald eine nicht disponierte Ressource rückgemeldet wird | `SPO:680-709`, `SPO:755-784`; `T/tblOrderTaskResource.sql:8-37` | RF-38 |
| F-Rm-04 | Zeilen mit 0 Stunden werden verworfen; bleibt für eine Etappe keine Zeile, geschieht für sie gar nichts: die letzte Zeile lässt sich nicht entfernen, und ein Fahrzeug mit Kilometern ohne Stunden geht verloren | `SPO:426-430`, `SPO:473-482` | RF-33, RF-37 |
| F-Rm-05 | Speichern ersetzt alle Zeilen der Etappe: die Pause des Tablets wird 0, das Übertragungsdatum an den Lohn wird geleert, während das Kennzeichen «übertragen» bleibt; die Rückmeldung wird mit Status 30 neu geschrieben, auch wenn sie verrechnet war | `SPO:567-575`, `SPO:597-666` (`:617`, `:621-622`) | RF-39, RF-45 |
| F-Rm-06 | Kein Fehlerpfad: die Marke `Failure` mit dem Zurückrollen wird nirgends angesprungen; beim Lesen der Etappen landet die Firmennummer in der Variablen der Sparte (ohne Wirkung, die Variable dient nur auskommentiertem Code) | `SPO:486`, `SPO:1477-1483` | ein Befehl, eine Klammer |
| F-Rm-07 | Beim Laden bleibt je Etappe und **Ressourcennummer** eine Zeile, ohne Rücksicht auf die Art: ein Mitarbeiter und ein Fahrzeug mit gleicher Nummer in derselben Etappe verdrängen sich | `IPO:663-669` | Art und Id (RF-25, RF-36) |
| F-Rm-08 | Schon das Laden reserviert Schlüssel und setzt die Zähler in `xst_AutoId` hoch, auch wenn nichts gespeichert wird | `IPO:346-391`, `IPO:423-478`; `GPD:76`, `GPD:320-327` | `Guid` (3.7) |
| F-Rm-09 | Suche nur mit «Datum bis»: die Anweisung erhält eine schliessende Klammer ohne öffnende und scheitert | `GPL:242-259` | RF-21 |
| F-Rm-10 | «Anzeigen» baut eine **globale** temporäre Tabelle mit festem Namen und löscht eine vorhandene zuerst: zwei Benutzer, die gleichzeitig anzeigen, stören sich | `GPD:70-107`, `GPD:335` | entfällt |
| F-Rm-11 | Gespeicherte Amortisationszeilen werden mit der festen Firma 1 gelesen, Vorschläge mit der Firma des Benutzers | `GPD:173`, `GPD:257` gegenüber `GPD:153` | Mandant |
| F-Rm-12 | Gibt es nichts anzuzeigen, liefert die Prozedur eine Scheinzeile «nicht speichern» (Artikel 0, Status 30), damit «Hinzufügen» einen Auftrag hat. Wird sie angehakt, speichert die Prozedur sie; mit Artikel 0 erscheint sie nie wieder | `GPD:269-315`; `SPD:126-154` | keine Scheinzeile (RF-08); die Übernahme zählt solche Zeilen |
| F-Rm-13 | Löschen ist ohne Wirkung: der Client kennzeichnet die Zeile mit «D», die Prozedur wertet das Kennzeichen nicht aus und schreibt die Zeile als geändert zurück (ebenso laut A06 3.5) | `B/clsOrder.cs:2404-2417`; `SPD:88-166` | RF-13 |
| F-Rm-14 | Ändern schreibt Menge und Preis, aber nicht den Betrag; die Maske rechnet den Betrag nur beim Ändern der Menge, nicht des Preises. Maske und Tabelle zeigen danach einen alten Betrag, der Druck rechnet neu | `SPD:157-162`; `DM:96-103`; `LPD:91` | RF-10 |
| F-Rm-15 | Druck: der im Dialog gewählte Bereich wird verworfen; nach «Abbrechen» wird trotzdem gedruckt, über alle Bereiche und Jahre | `B/clsOrder.cs:2673-2689` (`:2683`) | Bereich wirkt; Abbrechen bricht ab |
| F-Rm-16 | Bei jedem Zeilenwechsel setzt der Client in **allen** Zeilen «Preis FW = Preis»; jede Zeile gilt damit als geändert | `DM:63-81` | entfällt (keine Fremdwährung, 3.5) |

Kein Fehler, aber wichtig für die Abnahme: Die Rechnung nimmt Positionen mit Status 15 bis 34
(`P/usp_INVOv2_InitNewInvoiceDetail.sql:804`); «rückgemeldet» ist dafür keine Bedingung. Im Bereich
mit dem festen Schlüssel 1 gilt für Verkaufsartikel die Untergrenze 21 statt 15: dort macht erst der
Lagerausgang oder die Rückmeldung (30) einen Verkaufsartikel verrechenbar.

### 4.6 Reine, getestete Funktionen (Paket R1)

`FeedbackStatusWindow` (RF-20), `FeedbackHours` (RF-32), `AmortizationRules` (RF-02, RF-03, RF-10),
`AmortizationSummary` (RF-11), `TaskReportProposal` (RF-24, RF-25), `TaskReportRules` (RF-31, RF-33,
RF-36, RF-45). Signaturen in 8.2. Pflicht-Testfälle:

| Funktion | Fall | Erwartung |
|---|---|---|
| `FeedbackStatusWindow.For` | (false, false); (true, false); (false, true); (true, true) | 25–29; 30–40; 15–29; 15–29 |
| `FeedbackHours.Between` | 07:00–16:30; 22:00–02:00; 08:00–08:00 | 9.50; 4.00; 0.00 |
| `AmortizationRules.DefaultQuantity` | Art 3, Menge 5, Liefermenge 5; Art 1, Menge 10, Liefermenge 0; Art 1, Menge 10, Liefermenge 8 | 0; 10; 8 |
| `AmortizationRules.Amount` | 1.5 × 2.35; 2.5 × 4.10; 0 × 9.90 | 3.53; 10.25; 0.00 |
| `AmortizationSummary.Build` | zwei Etappen, Arten 1 und 3, Prozent 75 und Prozent 0 | Summen je Stufe; 75 %-Betrag je Stufe gerundet; Prozent 0 wie 100 |
| `TaskReportProposal.Build` | Zuteilung mit und ohne Ist-Zeile; Mitarbeiter 12 und Fahrzeug 12 in derselben Etappe; gelöschte Zuteilung | Vorschlag nur ohne Ist-Zeile; beide Ressourcen bleiben; gelöschte fehlt |
| `TaskReportRules.CountsAsReported` | Stunden 0, Km 12; Stunden 0, Km 0; Stunden 0.25, Km 0 | ja; nein; ja |

---

## 5. Abläufe und Aktionen

Jede Aktion ist ein Befehl oder eine Abfrage der Anwendungsschicht (Signaturen in 8.3). Ein Befehl
läuft in einer Klammer des `OrderDbContext`. Keine Aktion ruft ein anderes Modul schreibend auf; die
Regeln S-1 bis S-6 des Vertrags sind damit nicht berührt. Neu anlegen, Kopieren, Umwandeln und
Mailen gibt es in dieser Maske nicht; ein Journal, eine Dokumentablage oder einen Zähler führt sie
nicht.

### 5.1 Auftragsdetail anzeigen

| | |
|---|---|
| Auslöser | «Anzeigen», Enter, Aktualisieren |
| Vorbedingung | `order.feedback.view`; RF-01. Die Dossiernummer löst die Oberfläche über die API des Dossiers in eine Id auf (6.2) |
| Wirkung | Abfrage `ListPositionReports`: gespeicherte Zeilen (RF-05) und Vorschläge (RF-02 bis RF-04) in einer Liste, sortiert nach RF-06; nichts wird gespeichert |
| Nebenwirkung | keine (das Original reserviert Schlüssel, F-Rm-08) |

### 5.2 Position hinzufügen

| | |
|---|---|
| Auslöser | «Hinzufügen» → Dialog «Neue Position erstellen» |
| Vorbedingung | `order.feedback.edit`; ein Auftrag ist bestimmt (RF-08) |
| Wirkung | Die Oberfläche holt den Preis (`GetAmortizationPrice`) und fügt eine angehakte, noch nicht gespeicherte Zeile ohne `PositionId` an; gespeichert wird sie mit 5.3 |

### 5.3 Auftragsdetail speichern

| | |
|---|---|
| Auslöser | Speichern, Ctrl+S |
| Vorbedingung | `order.feedback.edit`; mindestens eine angehakte Zeile, die neu ist oder geändert wurde; Menge und Preis von 0 bis 99'999'999.99 |
| Wirkung | Befehl `SavePositionReports` mit allen solchen Zeilen: neue Zeile → `OrderPositionReport` anlegen (mit Position: höchstens eine je Position, sonst Ablehnung «bereits rückgemeldet»); bestehende → Menge und Preis ändern (Versionsmarke je Zeile); Betrag nach RF-10; Status der Position nach RF-09 |
| Nebenwirkung | keine Wirkung auf Auftragssumme, Etappe oder Kopf: die Amortisation ist eine interne Kostensicht, die Beträge des Auftrags bleiben |
| Fehler | Alles oder nichts: scheitert eine Zeile, wird keine gespeichert; die Meldung nennt Auftrag, Etappe und Artikel |

### 5.4 Amortisationszeile löschen

`DeletePositionReport(Id, ExpectedVersion)`, Recht `order.feedback.delete`; weiches Löschen. Die
Position erscheint danach wieder als Vorschlag (RF-02), ihr Status bleibt (RF-13).

### 5.5 «Amortisation Packmaterial» drucken

| | |
|---|---|
| Auslöser | Drucken im Reiter «Auftragsdetail» → Dialog (2.5), vorbelegt mit Dossier, Auftrag und Etappe des Kopfs, Datum 01.01.2000 bis heute, Prozentsatz 75 |
| Vorbedingung | `order.feedback.view`; Prozentsatz 0 bis 100; höchstens 5'000 Zeilen, sonst «Bitte eingrenzen» (Annahme) |
| Wirkung | Abfrage `BuildAmortizationReport` → PDF über die Kette der Druckgrundlage (`H/docs/druck/druckgrundlage.md`): Daten lesen → `PrintDocument` → Drucklayout des Bereichs (`IOrderPrintLayoutSource`) → `IPdfRenderer`. Inhalt nach RF-11 und RF-12: je Dossier (Nummer, Kunde, Summe, Prozent, Betrag), je Auftrag, je Etappe («Auftrag-M-Etappe», Dispositionsbereich), je Art, darunter die Zeilen (Artikel, Menge Amort., Preis, Betrag) |
| Hinweis | Die Vorlage `AmortisationPackmaterial.lst` liegt nicht vor; die Anordnung folgt dem Datensatz und seinen Beziehungen (`B/clsOrder.cs:2708-2718`). Annahme, an einem alten Ausdruck abzunehmen |

### 5.6 Arbeitszeiten suchen und laden

| | |
|---|---|
| Auslöser | Suchen (F3) → «Suchen» im Dialog; «Ok» mit gewählter Zeile |
| Vorbedingung | `order.feedback.view` |
| Wirkung | `SearchFeedbackTasks` (RF-20 bis RF-23), auf dem Server geblättert. `GetOrderFeedback(TaskId)` lädt den Auftrag nach RF-24 und RF-25: je Etappe die gespeicherte Rückmeldung mit ihren Zeilen und dahinter die Vorschläge aus den Zuteilungen (ohne Id); nichts wird gespeichert |

### 5.7 Arbeitszeiten speichern (= rückmelden)

| | |
|---|---|
| Auslöser | Speichern, Ctrl+S: je geänderter Etappe ein Befehl `SaveTaskReport`, nacheinander |
| Vorbedingung | `order.feedback.edit`; Etappe nicht gelöscht, Status 15 bis 34; Rückmeldung nicht gesperrt (RF-45); Zeilen nach RF-31 und RF-36; Versionsmarke der Rückmeldung, falls es sie gibt |
| Wirkung | 1. Zeilen nach RF-33 filtern. 2. Rückmeldung anlegen (Abschrift von Datum, Kunden-Zeit; Beschreibung) oder laden. 3. Zeilen abgleichen (RF-39), `Origin = 1` für neue. 4. fehlende Zuteilungen anlegen (RF-38). 5. Status nach RF-37. 6. `Revision` erhöhen |
| Nebenwirkung | Die Etappe ist ab 30 im Auftrag gesperrt (AE R-36) und für die Disposition nicht mehr rücksetzbar. Auftragssumme und Positionsbeträge ändern sich nicht |
| Rückgabe | Id der Rückmeldung; die Oberfläche lädt den Auftrag neu |
| Gleichzeitigkeit | Hat inzwischen jemand anderes oder die Schnittstelle dieselbe Etappe rückgemeldet: 409 |

### 5.8 Abschliessen und Freigabe zur Fakturierung

Im Original gibt es beides nicht als Schritt (Befundlage). Der Nachbau bildet es so ab:

| Begriff | Bedeutung im Nachbau | Wer |
|---|---|---|
| «rückgemeldet» | Etappe und Auftrag mit Status ≥ 30; entsteht mit dem ersten Speichern von Ist-Zeilen (5.7) | Rückmeldung |
| «zur Fakturierung frei» | keine eigene Stufe: die Rechnung darf wie heute jede Etappe ihres Dossiers nehmen und legt fehlende Rückmeldungen selbst an (`EnsureTaskReports`, 6.6). Soll die Rechnung eine Rückmeldung voraussetzen, ist das eine Regel der Rechnung über `OrderTaskReport.IsAutomatic` bzw. den Status der Etappe (Frage 4) | Rechnung |
| «verrechnet» | Rückmeldung `Status` 35 bis 45, Ist-Zeilen mit `InvoiceId`; danach gesperrt (RF-45) | Rechnung |


---

## 6. Schnittstellen

### 6.1 Im Modul Auftrag

Siehe 3.10. Die Rückmeldung ändert keine bestehende Datei des Moduls; sie legt eigene Dateien in den
Ordnern `Feedback` an und benutzt Entitäten, Repositories und Ports des Auftrags, wie sie sind.

### 6.2 Genutzte Abfragen gebauter Module und was dort fehlt

| Modul | Abfrage (Signatur im Code nachlesen) | Wer ruft | Wozu |
|---|---|---|---|
| Dossier | `SearchDossierOptions(Search, DepartmentId, OnlyOpen, Page, PageSize)` | Oberfläche | Dossiernummer → Id für «Anzeigen», Suche und Druck. Ohne Treffer: leere Liste (RF-01) |
| Dossier | `GetDossierSummaries` über den Port `IDossierDirectory.GetManyAsync` | Server | Dossiernummer in Trefferliste, Kopfzeile, Druck |
| Kunde | `ListCustomerOptionsByIds(Ids)` | Oberfläche | Kundenname in Trefferliste und Kopfzeile (der Server liefert nur `CustomerId`, Vertrag K-1) |
| Kunde | Port `ICustomerDirectory.GetAsync` | Server | Kundenname im Druck (je Dossier ein Aufruf) |
| Mitarbeiter | `ListStaffMemberOptions(IncludeInactive: true)`, `ListAgencyEmployeeOptions`, `ListVehicleOptions`, `ListAgencyVehicleOptions` | Oberfläche | Auswahl und Beschriftung der Ressourcen; neue Zeilen bieten nur aktive an |
| Mitarbeiter | `ListResourceFunctionOptions(Kind: 1)` für Mitarbeiter, `(Kind: 4)` für Fahrzeuge | Oberfläche | Funktion (`XR:296`, `XR:299`) |
| Mitarbeiter | Port `IOrderResourceDirectory.FindAsync(kind, id)` | Server | Ressource vorhanden (RF-31) |
| Artikel | `SearchItemOptions(Search, GroupTypeNumber, …)` | Oberfläche | Artikel im Dialog «Neue Position erstellen»: zwei Abfragen (Art 1 und Art 3) oder ein Umschalter «Verkauf / Miete» im Dialog |
| Artikel | Port `IItemCatalog.GetAsync(itemId, "de")` | Server | Momentaufnahme der Zusatzposition (RF-08) |
| Artikel | `FindItemPrice(ItemId, Date, PriceListLegacyId: …)` über den neuen Port `IAmortizationPriceSource` | Server | interner Preis (RF-04) |
| SystemAdmin | Auswahl der Bereiche; Texte der Typgruppe 1092 | Oberfläche | Druckdialog; Statustext (wie in der Maske «Auftrag») |
| Dokumente, Druck | `IOrderPrintLayoutSource.GetAsync(departmentId)`, `IPdfRenderer` | Server | Druck 5.5 |
| Finanzen | `ListLedgerAccountOptions(TypeNumber: 2)` | – | nur falls Zuschläge doch gebaut werden (Frage 3) |

Was fehlt:

| Wo | Was | Bis dahin |
|---|---|---|
| Artikel | Preisabfrage für mehrere Artikel in einem Aufruf (`FindItemPrices(ItemIds, Date, PriceListLegacyId)`) | Der Adapter ruft `FindItemPrice` je verschiedenem Artikel einer Anzeige (höchstens 200 verschiedene; darüber Preis 0 mit Hinweis) |
| Artikel | Filter auf mehrere Arten in `SearchItemOptions` | zwei Abfragen (oben) |
| Bereich | Name des Bereichs im Port `IDepartmentDirectory` (liefert Nummer und Kürzel) | Der Druck zeigt das Kürzel des Dispositionsbereichs statt des Namens (A-Rm-09) |

Neuer Port (Paket R2; Muster nach `_auftrag-bau.md`, Abschnitt «Muster für Ports»):

```csharp
// O/Application/Common/Ports/AmortizationPriceSource.cs   (gehört Paket R2)
namespace Helios.Modules.Order.Application.Common.Ports;

public interface IAmortizationPriceSource
{
    bool IsAvailable { get; }
    /// Interner Preis je Artikel am Stichtag; Artikel ohne Preis fehlen im Ergebnis (gilt als 0).
    Task<IReadOnlyDictionary<Guid, decimal>> FindAsync(IReadOnlyCollection<Guid> itemIds, DateOnly date, CancellationToken cancellationToken);
}
public sealed class UnavailableAmortizationPriceSource : IAmortizationPriceSource   // IsAvailable = false; leeres Ergebnis
```

Adapter `H/src/Helios.Api/Integration/Order/Feedback/AmortizationPriceSourceAdapter.cs`
(`internal sealed class …(ISender sender, IOptions<OrderFeedbackOptions> options)`): ruft
`FindItemPrice(itemId, date, PriceListLegacyId: options.InternalPriceListLegacyId)`; Fehler gelten
als «kein Preis». `OrderFeedbackOptions { int InternalPriceListLegacyId = 83; decimal
DefaultAmortizationPercent = 75; }` aus dem Abschnitt `Helios:Order:Feedback` (Muster
`H/src/Helios.Api/Integration/Order/Tasks/OrderTaskTimeConfiguration.cs`). Ohne Adapter zeigt die
Maske Preis 0, und der Benutzer tippt den Preis.

### 6.3 Was die Rückmeldung anderen anbietet

Über die API nur der eigenen Oberfläche (8.3). Für andere Module ohne Route, über `ISender`,
vorgemerkt in 6.4 und 6.6; gebaut wird davon erst, was der Entwurf des Abnehmers festschreibt.

### 6.4 Rückmeldung vom Tablet (nur Beschreibung; nicht Teil dieses Entwurfs)

Es gibt sie, und sie ist nach den Quellen der Hauptweg der Stunden.

| Thema | Befund | Fundstelle |
|---|---|---|
| Weg | Disponierte Etappen gehen an «mobileObjects»; die Rückmeldung kommt als Datensatz mit Auftrag, Positionen, Infos und Unterschriften in die Tabellen `xst_trtMOExport…`; danach ruft der Dienst je Etappe `xsp_MOBJ_SetPostOrder` auf | laut A06 5.2, A10 K02; `P/xsp_MOBJ_SetPostOrder.sql:17-20`, `:64-67` |
| Schlüssel | `ORDER_ID` = Auftragsnummer, Buchstabe «A», Etappennummer | `P/xsp_MOBJ_SetPostOrder.sql:157-162` |
| Positionstyp 1 (Artikel) | Liefermenge der Position wird zuerst auf 0 gesetzt und dann um die gemeldete Menge erhöht; ein Artikel, der in der Etappe fehlt, wird als neue Position mit Status 30 angelegt (Preis aus der Preisliste des Kunden, sonst der Firma; Beträge = Menge × Preis) | `:107-114`, `:500-512`, `:516-519`, `:541-589` |
| Positionstyp 2 (Stunden), 3 (Kilometer) | je Zuteilung eine Ist-Zeile: Stunden bzw. Kilometer aus `QUANTITY_REAL`, Pause aus `QUANTITY_GET`, Zeit von/bis aus `FREE1`/`FREE2`; die Zuteilung steht in `ITEM_ID` nach dem Bindestrich, bei Kilometern die Ressource in `DESCRIPTION2`; ein zweiter Import derselben Meldung ändert die Zeile | `:78-79`, `:164-188`, `:254-361`, `:470-485` |
| Rückmeldung der Etappe | fehlt sie, wird sie mit Status 30 angelegt; Etappe und Auftrag werden **nicht** auf 30 gehoben | `:222-249`; kein `UPDATE tblOrderTask`/`tblOrder` in der Datei |
| Stammdaten ans Tablet | Maske «Export Stammdaten für Tablet» (Mitarbeiter, Fahrzeug, Artikel, Gebäude) | `XM:198`; `contexts/ExportMaster.resolved.xml:17`, `:93-101` |
| Mengen | `xst_trtMOExportOrder` 141'257 Zeilen (950 MB), `…Position` 628'894, `…Info` 2'637'108 (3.4 GB), `xst_trtMOLog` 110'467, `…LogDetail` 210'918 | Zeile 2 der Dateien in `T/` |
| Zweite, neuere App («Rapport») | Prozeduren `usp_RAPAPI_*` und `usp_ORDE_Save_Rapport` fehlen in dieser Datenbank | laut A06 5.1, A10 K14 |

Andockstelle im Nachbau (Vorschlag für den Entwurf der Schnittstelle, nicht zu bauen): ein Befehl
`ApplyExternalTaskReport(Guid TaskId, IReadOnlyList<ExternalResourceReport> Rows) : ICommand` im
Ordner `O/Application/Feedback/Integration/`, der dieselbe Domänenlogik wie 5.7 benutzt
(`Origin = 2`, wiederholbar über `AssignmentId`), dazu die gebauten Befehle `SetDeliveredQuantity`
und `MarkPositionReported`. Ob die Schnittstelle Etappe und Auftrag wie die Maske auf 30 hebt, legt
jener Entwurf fest; heute tut sie es nicht.

### 6.5 Lohn- und Zeitdaten: Gehen Arbeitszeiten an ein anderes System?

Nur was im Code steht:

| Weg | Befund | Fundstelle |
|---|---|---|
| Lohnarten-Export nach Abacus (Datei) | Maske `AbacusTransfer`: liest je Mitarbeiter (Art 1, mit Abacus-Personalnummer) die noch nicht übertragenen Ist-Zeilen eines Zeitraums, Betrag = Stunden, Konto fest der Schlüssel 42, dazu die Zuschläge je Buchungskonto; der Client schreibt daraus eine CSV-Datei mit Satzart «L001» und kennzeichnet die Zeilen als übertragen (`IsTransferred = 1`, Datum) | `P/usp_EMPL_GetAbacusTransfer.sql:14`, `:96-126`, `:174-197`; `P/usp_EMPL_SaveAbacusTransfer.sql:55-69`; Dateiformat laut A06 7 |
| Stand dieses Wegs | Die Maske steht nicht im Hauptmenü; laut A10 K16 «nicht erreichbar». Ob Zeilen als übertragen gekennzeichnet sind, ist nicht an Daten geprüft | `XM:159-198` |
| Zwischendatenbank zu Abacus (Finanzen) | Die Übergabe der Projektbuchungen liest die Mietkonto-Historie, nicht die Ist-Stunden | `P/usp_PROJ_TransferProjectCosts.sql:3-4`, `:98` |
| Zeiterfassungssystem | Keine Schnittstelle in dieser Datenbank: Prozeduren für «Staffcloud» und die Rapport-App fehlen | laut A10 K14, K15 |
| Absenzen-Schnittstelle | `usp_WEBAPI_EMPL_GetEmployeeLeaveDetail` liest die Ist-Zeilen (Kopf der Tabelle); Inhalt nicht gelesen | `T/tblPostOrderTaskResource.sql:4` |

Folge für den Nachbau: kein Export. Die beiden Spalten `IsPayrollTransferred` und
`PayrollTransferredAt` werden übernommen und sperren eine übertragene Zeile (RF-45); mehr nicht.
Ist-Stunden je Person sind Personendaten: die API der Rückmeldung liefert sie nur mit
`order.feedback.view`, die Übernahme nennt in Berichten nur alte Schlüssel.

### 6.6 Was eine spätere Rechnung liest (Vormerkung für den Entwurf der Rechnung)

| Was | Regel des Originals | Fundstelle |
|---|---|---|
| Anker je Etappe | Die Rechnung führt ihre Auftragsliste und ihre Positionen über den Schlüssel der Rückmeldung (`intPostOrderTaskID`); fehlende Rückmeldungen legt sie für alle Etappen des Dossiers an | `contexts/Invoice.resolved.xml:614-617`; `P/usp_INVOv2_InitNewInvoice.sql:292-320` |
| Dienstleistungen | entstehen **aus den Ist-Zeilen**, nicht aus den Positionen des Auftrags: je Etappe werden die Funktionen der Ist-Zeilen gezählt (eine Fähigkeit zählt als ihre Ersatzfunktion), dazu passende Artikel über `tblItem.intFunctionID1/2` gesucht; Faktor = Stunden, dazu Kilometer. Positionen der Arten 2, 3 und 9 des Auftrags lässt die Rechnung aus | `P/usp_INVOv2_InitNewInvoiceDetail.sql:304-306`, `:347`, `:401`, `:810`; `P/usp_INVOv2_InitInvoiceMakeServiceItem.sql:17-22`, `:127-133`, `:165-181` |
| Material (Arten ausser 2, 3, 9) | aus den Positionen mit Status 15 bis 34 (Bereich 1, Verkauf: 21 bis 34). Menge = Liefermenge, wenn ≠ 0; sonst bei Verkauf 0 und bei allen anderen die Menge. Preis der Position, sonst Preisliste | `P/usp_INVOv2_InitNewInvoiceDetail.sql:730-733`, `:799-810` |
| Amortisation | wird von der Rechnung **nicht** gelesen (`tblPostOrderDetail`: nur drei Prozeduren der Rückmeldung) | `T/tblPostOrderDetail.sql:4-5` |
| Rückschreiben | Rechnungsbezug auf Ist-Zeilen und Positionen, Status der Rückmeldung und des Auftrags; beim Löschen zurück auf 30 | `P/usp_INVO_SaveInvoice.sql:430-489`, `:897-959`; `P/usp_INVO_DeleteInvoice.sql:102-131` |

Vorgemerkte Angebote der Rückmeldung (Ordner `O/Application/Feedback/Integration/`, ohne Route, nur
Anmeldung, wiederholbar nach Vertrag S-3); Signaturen als Vorschlag, festgeschrieben im Entwurf der
Rechnung:

```csharp
public sealed record EnsureTaskReports(IReadOnlyList<Guid> TaskIds) : ICommand<IReadOnlyList<TaskReportRef>>;    // fehlende mit IsAutomatic = true, Status 30
public sealed record TaskReportRef(Guid TaskId, Guid ReportId, int Status, bool IsAutomatic);
public sealed record ListReportedResources(IReadOnlyList<Guid> TaskIds, bool OnlyUninvoiced) : IQuery<IReadOnlyList<ReportedResourceDto>>;
public sealed record ReportedResourceDto(Guid Id, Guid TaskId, Guid ReportId, int ResourceKind, Guid ResourceId, Guid? FunctionId,
    DateOnly DateFrom, DateOnly DateTo, decimal HoursWorked, decimal Kilometres, Guid? InvoiceId);
public sealed record MarkReportInvoiced(Guid ReportId, IReadOnlyList<Guid> ResourceIds, Guid InvoiceId, int Status, DateOnly? ServiceDate) : ICommand;
public sealed record ResetReportInvoiced(Guid InvoiceId) : ICommand;                                              // Zeilen ohne Bezug, Status 30
```

### 6.7 Auswertungen

Die Ist-Zeilen lesen die Listen `usp_RPLL_1502` (Stunden je Kunde), `1508` (Arbeitsdetails je
Mitarbeiter), `1509` (Fahrzeuge, Kilometer), `1510` (verrechnete Arbeitspapiere), die Absenzlisten
von Mitarbeiter und Fahrzeug und `udf_EMPL_HoursWorkedPerMonth` (`T/tblPostOrderTaskResource.sql:4`;
`FN/udf_EMPL_HoursWorkedPerMonth.sql:19-25`). Sie gehören zum Entwurf der Auswertungen; der Index
aus 3.6 ist dafür angelegt.

---

## 7. Übernahme der Altdaten

Die Aufträge samt Etappen, Positionen und Zuteilungen sind übernommen (AE 7); die Rückmeldung hängt
sich über deren `LegacyId` an. Mengen aus den Tabellenköpfen (Zeile 2 der Dateien in `T/`):

| Alt-Tabelle | Zeilen | Ziel | Befehl | Export |
|---|---|---|---|---|
| `tblPostOrderTask` | 417'118 | `order_task_reports` | `order-task-reports` | `order-task-reports.tblPostOrderTask.sql` |
| `tblPostOrderTaskResource` | 424'897 | `order_task_report_resources` | `order-task-reports` (zweiter Durchgang) | `order-task-reports.tblPostOrderTaskResource.sql` |
| `tblPostOrderDetail` | 123'665 | `order_position_reports` | `order-position-reports` | `order-position-reports.tblPostOrderDetail.sql` |
| `tblPostOrderTaskExtra` | 0 | – | – | – |

Zum Vergleich: `tblOrderTask` 444'405, `tblOrderDetail` 1'389'213, `tblOrderTaskResource` 860'656.

**Reihenfolge:** nach `orders`, `order-tasks`, `order-positions`, `order-task-assignments` (AE 7) und
nach Funktionen, Mitarbeitern, Fahrzeugen, Agentur-Ressourcen und Artikeln. Zuerst
`order-task-reports`, dann `order-position-reports`. Zuletzt, sobald die Rechnungen übernommen sind,
`order-report-links`: liest den Export der Ist-Zeilen nochmals und füllt nur leere `InvoiceId`.

**Zuordnung der alten Schlüssel** (je über `LegacyId` des Ziels, Muster
`H/tools/Helios.LegacyImport/OrderTaskAssignmentImport.cs`):

| Alt | Neu |
|---|---|
| `intPostOrderTaskID` | `OrderTaskReport.LegacyId` |
| `intOrderTaskID`, `intOrderID` | `OrderTask.LegacyId`, `OrderEntry.LegacyId` |
| `intPostTaskResourceID` | `OrderTaskReportResource.LegacyId` |
| `intTaskResourceID` | `OrderTaskAssignment.LegacyId`; 0 oder unbekannt → leer |
| `intResourceType`, `intResourceID` | `LegacyResourceKey.Map` → Art 1 bis 4 und alter Schlüssel im Modul Mitarbeiter (AE 3.5) |
| `intFunctionID` | Funktion (`LegacyId`); 0 → leer |
| `intInvoiceID` | 0 und 999'999 → leer; sonst später über `order-report-links` |
| `intPostOrderDID` | `OrderPositionReport.LegacyId` |
| `intOrderDID` | `OrderPosition.LegacyId`; 0 → leer (Zusatzposition) |
| `intItemID` | Artikel (`LegacyId`); Nummer, Bezeichnung und Art aus dem heutigen Artikelstamm |

**Umsetzungen:**

- Gelöschte Zeilen (`dbStatus = 'D'`) und Zeilen zu nicht übernommenen Aufträgen oder Etappen werden
  nicht übernommen (Reg. A-078); der Bericht zählt sie.
- Mehrere Rückmeldungen je Etappe (das Original verhindert sie nicht durchgehend: die Schnittstelle
  nimmt die höchste, `P/xsp_MOBJ_SetPostOrder.sql:118`): die mit dem höchsten Schlüssel wird
  übernommen, die Ist-Zeilen der übrigen werden an sie gehängt; der Bericht nennt die alten
  Schlüssel. Die spätere Übernahme der Rechnungen ordnet `intPostOrderTaskID` über denselben Export
  der Etappe zu.
- `Status`: 30, 35, 40, 45 unverändert; jeder andere Wert → 30, im Bericht gezählt (in altem Code
  stehen Reste eines früheren Schemas mit Werten 1 bis 7, laut A06 11.1).
- `IsAutomatic` = die Beschreibung lautet «automatisch rückgemeldet» **und** die Rückmeldung hat
  keine Ist-Zeile.
- Datum 01.01.1900 → leer (`DateFrom` leer → «Datum von» der Etappe); Zeit: der Uhrzeitteil, 00:00:00
  für «von» und «bis» zugleich → beide leer.
- Ist-Zeilen: `decHoursWorked`, `decKm`, `decBreak` leer → 0; `DateTo` vor `DateFrom` → `DateFrom`;
  `IsTransferred`, `dtmAbacusTransferDate` (01.01.1900 → leer); `Origin = 0`. Eine Zeile ohne
  zuordenbare Ressource (Schlüssel 0, genau 100'000 oder unbekannt) wird nicht übernommen und im
  Bericht mit altem Schlüssel und Stunden genannt, damit keine Stunden unbemerkt fehlen. Verletzt
  eine Zeile die Eindeutigkeit aus 3.6, bleibt die mit dem höchsten Schlüssel; die anderen meldet
  der Bericht.
- Amortisationszeilen: Artikel 0 (Scheinzeilen, F-Rm-12) oder unbekannter Artikel → nicht
  übernommen, gezählt. Mehrere Zeilen je Position → die mit dem höchsten Schlüssel. `Amount` wird
  nach RF-10 neu gerechnet; der Bericht zählt, wie oft der alte Betrag abweicht (F-Rm-14).
- Berichte nennen nur alte Schlüssel, keine Namen.

**Nicht übernommen:**

| Was | Grund |
|---|---|
| `tblPostOrderTaskExtra` | 0 Zeilen |
| Spalten `intOrderDocID`, `intRentAccountDID`, `decExpenses`, `decAmount`, `decPriceFC`, `decGrossAmountFC`, Abschriften von Menge, Liefermenge und Faktor, Bereich und Sparte | 3.3 bis 3.5 |
| `xst_trtMOExport…`, `xst_trtMOLog…`, `xst_trtMOImportResult`, `xst_trtMOError` | Protokolle der Tablet-Schnittstelle (6.4); ihre fachliche Wirkung steckt bereits in den drei Tabellen oben. Unterschriften und erzeugte PDF gehören zur Dokumentablage |

---

## 8. Baupakete

### 8.1 Übersicht

Fünf Pakete; alle fünf können gleichzeitig beginnen, weil 8.2 und 8.3 die Signaturen festlegen (wer
etwas aus einem gleichzeitig gebauten Paket braucht, programmiert gegen die Signatur und legt es
nicht selbst an). `O/X/` = `src/Modules/Helios.Modules.Order/Helios.Modules.Order.X/`.

| Nr. | Paket | Eigene Ordner und Dateien | Voraussetzung |
|---|---|---|---|
| R1 | **Fundament:** Domäne (drei Entitäten, Ids, reine Regeln aus 4.6), Datenzugriff (Konfigurationen, Repositories, Lesesicht), Rechte, Registrierung | `O/Domain/Feedback/**`, `O/Infrastructure/Persistence/Feedback/**`, `O/Application/Feedback/Common/**`, `tests/Helios.Modules.Order.Tests/Feedback/Domain/**` | – |
| R2 | **Auftragsdetail (Server):** Anzeigen, Speichern, Löschen, Preis, Druck «Amortisation Packmaterial»; Port und Adapter für den internen Preis | `O/Application/Feedback/Positions/**`, `O/Application/Common/Ports/AmortizationPriceSource.cs`, `O/Api/OrderPositionReportsController.cs`, `src/Helios.Api/Integration/Order/Feedback/**`, `tests/Helios.Modules.Order.Tests/Feedback/Positions/**`, `tests/Helios.Api.Tests/Integration/Order/Feedback/**` | Signaturen R1 |
| R3 | **Arbeitszeiten (Server):** Suchen, Laden mit Vorschlag, Speichern mit Status und Zuteilung | `O/Application/Feedback/Tasks/**`, `O/Api/OrderTaskReportsController.cs`, `tests/Helios.Modules.Order.Tests/Feedback/Tasks/**` | Signaturen R1 |
| R4 | **Oberfläche:** Maske mit beiden Reitern, Dialogen, Druck | `web/src/features/order/feedback/**` | Signaturen R2, R3 (Routen und Datensätze in 8.3) |
| R5 | **Übernahme:** drei Befehle und drei Exporte aus Abschnitt 7 | `tools/Helios.LegacyImport/OrderTaskReportImport.cs`, `OrderPositionReportImport.cs`, `OrderReportLinkImport.cs`, `OrderReportImportSupport.cs`, `tools/Helios.LegacyImport/exports/order-task-reports.*.sql`, `exports/order-position-reports.*.sql` | Signaturen R1 |

R4 lässt sich auf zwei Agenten teilen: R4a Rahmen und Reiter «Auftragsdetail»
(`web/src/features/order/feedback/*.tsx|ts` ohne Unterordner, `…/feedback/positions/**`), R4b Reiter
«Arbeitszeiten» (`…/feedback/hours/**`). Der Rahmen bindet den Reiter über
`…/feedback/hours/HoursTab.tsx` (`export function HoursTab(props: FeedbackTabProps)`) ein; bis R4b
liefert, zeigt er dort «folgt».

**Zuerst** zusammengeführt wird R1. **Erster nutzbarer Stand:** R1 + R2 + R4a = die Maske des
Originals im Menü (Material anzeigen, speichern, drucken). **Zweiter Stand:** + R3 + R4b = Stunden
und Kilometer rückmelden, Status 30. R5 ist unabhängig von der Oberfläche.

**Gemeinsame Dateien** ändert kein Paket; die Zeilen stehen im Bericht des Pakets:

| Datei | Zeile | Paket |
|---|---|---|
| `O/Infrastructure/DependencyInjection.cs` | `services.AddOrderFeedbackFoundation();` | R1 |
| | `services.AddOrderPositionReports();` | R2 |
| | `services.AddOrderTaskReports();` | R3 |
| `src/Helios.Api/Integration/IntegrationRegistration.cs` | `services.Replace(ServiceDescriptor.Scoped<IAmortizationPriceSource, AmortizationPriceSourceAdapter>());` und das Binden von `OrderFeedbackOptions` an `Helios:Order:Feedback` | R2 |
| `…SystemAdmin.Application/Navigation/MenuCatalog.cs` | `["PostOrderDetail"] = "order.feedback",` | R1 |
| `web/src/app/screens.tsx` | `['PostOrderDetail', { component: PostOrderDetailPage }],` | R4 |
| `tools/Helios.LegacyImport/Program.cs` | Befehle `order-task-reports`, `order-position-reports`, `order-report-links` | R5 |
| Migration des Schemas `orders` | drei Tabellen mit den Indizes aus 3.6 | R1 (nennt Tabellen, Spalten, Indizes) |

### 8.2 Signaturen des Fundaments (Paket R1)

Namensraum `Helios.Modules.Order.Domain.Feedback`. Stil der Entitäten wie
`O/Domain/Orders/OrderTaskRequirement.cs` (privater Konstruktor, `Create`, Regeln als
`BusinessRuleViolationException` mit Regelname `order.feedback.…`), Ids wie
`O/Domain/Orders/OrderIds.cs`.

```csharp
// FeedbackIds.cs
public readonly record struct OrderTaskReportId(Guid Value) : IGuidStronglyTypedId<OrderTaskReportId>;
public readonly record struct OrderTaskReportResourceId(Guid Value) : IGuidStronglyTypedId<OrderTaskReportResourceId>;
public readonly record struct OrderPositionReportId(Guid Value) : IGuidStronglyTypedId<OrderPositionReportId>;

// OrderTaskReport.cs
public sealed record TaskReportResourceData   // eine Ist-Zeile, wie sie die Maske oder eine Schnittstelle liefert
{
    public OrderTaskReportResourceId? Id { get; init; }           // leer = neu
    public OrderTaskAssignmentId? AssignmentId { get; init; }
    public int ResourceKind { get; init; }                        // OrderResourceKinds
    public Guid ResourceId { get; init; }
    public Guid? FunctionId { get; init; }
    public DateOnly DateFrom { get; init; }
    public DateOnly? DateTo { get; init; }
    public TimeOnly? TimeFrom { get; init; }
    public TimeOnly? TimeTo { get; init; }
    public decimal HoursWorked { get; init; }
    public decimal Kilometres { get; init; }
}

public sealed class OrderTaskReport : AuditableEntity<OrderTaskReportId>
{
    // Eigenschaften nach 3.3; Resources als IReadOnlyCollection<OrderTaskReportResource>
    public static OrderTaskReport Create(OrderTaskReportId id, OrderTask task, string? description, bool isAutomatic, int? legacyId = null);
    public bool IsLocked { get; }                                 // Status >= OrderStatusRules.InvoiceCaptured
    public void SetDescription(string? description);
    /// Gleicht die Zeilen ab (RF-33, RF-36, RF-39, RF-45), erhöht Revision, setzt IsAutomatic = false.
    /// Liefert die neu angelegten Zeilen (für RF-38).
    public IReadOnlyList<OrderTaskReportResource> ApplyResources(IReadOnlyList<TaskReportResourceData> rows, int origin);
    public void RaiseStatus(int status);                          // max(alt, neu)
    public void ResetToReported();                                // Rechnung gelöscht
    public void SetServiceDate(DateOnly date);                    // Rechnung
    public bool HasReportedRows { get; }                          // mindestens eine nicht gelöschte Zeile
}

public sealed class OrderTaskReportResource : AuditableEntity<OrderTaskReportResourceId>
{
    // Eigenschaften nach 3.4
    public bool IsLocked { get; }                                 // InvoiceId gesetzt oder IsPayrollTransferred
    public void LinkAssignment(OrderTaskAssignmentId assignmentId);
    public void SetInvoice(Guid? invoiceId);
    public static OrderTaskReportResource CreateImported(…);      // Übernahme: alle Felder samt BreakHours, Kennzeichen, LegacyId
}

// OrderPositionReport.cs
public sealed class OrderPositionReport : AuditableEntity<OrderPositionReportId>
{
    // Eigenschaften nach 3.5
    public static OrderPositionReport Create(OrderPositionReportId id, OrderEntryId orderId, OrderTaskId taskId, OrderPositionId? positionId,
        OrderPositionItem item, decimal amortizedQuantity, decimal unitPrice, int? legacyId = null);   // OrderPositionItem: O/Domain/Orders/OrderPositionData.cs
    public void Change(decimal amortizedQuantity, decimal unitPrice);                                 // rechnet Amount (RF-10)
}
```

Reine Regeln (`O/Domain/Feedback/`, ohne Datenbank, Uhr und Benutzer):

```csharp
public static class FeedbackStatusWindow
{
    public const int MaxReportableTaskStatus = 34;                                  // IPO:381
    public static (int From, int To) For(bool reported, bool notScheduled);          // RF-20
    public static bool IsReportable(int taskStatus);                                 // 15..34 (RF-47)
}
public static class FeedbackHours
{
    public static decimal Between(TimeOnly from, TimeOnly to);                       // RF-32; bis < von: + 24; auf 2 Stellen
}
public static class TaskReportRules
{
    public static bool CountsAsReported(decimal hoursWorked, decimal kilometres);    // RF-33
    public static bool AllowsKilometres(int resourceKind);                           // Fahrzeug, Agenturfahrzeug
}
public static class AmortizationRules
{
    public static bool IsMaterial(int groupTypeNumber, bool isWarehouseRent);        // RF-02: Art 1 oder 3, keine Lagermiete
    public static bool IsSelectableItem(int groupTypeNumber);                        // RF-08: Art 1 oder 3
    public static decimal DefaultQuantity(int groupTypeNumber, decimal quantity, decimal deliveredQuantity);   // RF-03
    public static decimal Amount(decimal amortizedQuantity, decimal unitPrice);      // RF-10
    public static string TypeSuffix(int groupTypeNumber);                            // "(V)", "(M)", ""
}
public sealed record AmortizationLine(Guid? DossierId, Guid OrderId, int OrderNumber, Guid TaskId, int TaskNumber,
    Guid? SchedulingDepartmentId, int GroupTypeNumber, string ItemNumber, string ItemName, decimal AmortizedQuantity, decimal UnitPrice);
public sealed record AmortizationSum(decimal Total, decimal Percent, decimal PercentAmount);
public sealed record AmortizationTotals(/* Bäume je Dossier → Auftrag → Etappe → Art → Zeilen, je Stufe eine AmortizationSum */);
public static class AmortizationSummary
{
    public static AmortizationTotals Build(IEnumerable<AmortizationLine> lines, decimal percent);   // RF-11
}
public sealed record ProposedResource(OrderTaskAssignmentId AssignmentId, int ResourceKind, Guid ResourceId, Guid? FunctionId,
    DateOnly DateFrom, DateOnly DateTo, TimeOnly? TimeFrom, TimeOnly? TimeTo);
public static class TaskReportProposal
{
    /// RF-25: Zuteilungen ohne Ist-Zeile (verglichen über AssignmentId, sonst Art + Ressource); Zeit = Depot-Zeit.
    public static IReadOnlyList<ProposedResource> Build(IReadOnlyList<OrderTaskAssignment> assignments, IReadOnlyCollection<OrderTaskReportResource> saved);
}
```

Datenzugriff (`O/Domain/Feedback/IFeedbackRepositories.cs`; Umsetzung in
`O/Infrastructure/Persistence/Feedback/`; nur Zeilen des Mandanten, nur nicht gelöschte):

```csharp
public interface IOrderTaskReportRepository : IRepository<OrderTaskReport, OrderTaskReportId>
{
    Task<OrderTaskReport?> FindByTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken = default);                       // mit Zeilen, zum Ändern
    Task<IReadOnlyList<OrderTaskReport>> ListByOrderAsync(OrderEntryId orderId, CancellationToken cancellationToken = default);       // mit Zeilen, nur lesen
}
public interface IOrderPositionReportRepository : IRepository<OrderPositionReport, OrderPositionReportId>
{
    Task<OrderPositionReport?> FindByPositionAsync(OrderPositionId positionId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OrderPositionReport>> ListAsync(FeedbackPositionCriteria criteria, int take, CancellationToken cancellationToken = default);
}
/// Lesesicht über Auftrag, Etappe und Position für die Rückmeldung; ändert nichts.
public interface IOrderFeedbackReader
{
    Task<OrderEntry?> FindOrderByNumberAsync(int orderNumber, CancellationToken cancellationToken = default);
    Task<FeedbackTaskPage> SearchTasksAsync(FeedbackTaskCriteria criteria, int skip, int take, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<FeedbackPositionRow>> ListMaterialPositionsAsync(FeedbackPositionCriteria criteria, int take, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AmortizationLine>> ListAmortizationLinesAsync(AmortizationFilter filter, int take, CancellationToken cancellationToken = default);
}
public sealed record FeedbackTaskCriteria(int StatusFrom, int StatusTo, int? OrderNumber, Guid? DossierId, DateOnly? DateFrom, DateOnly? DateTo);
public sealed record FeedbackTaskRow(Guid TaskId, int TaskNumber, int TaskStatus, DateOnly DateFrom, DateOnly? DateTo, TimeOnly? TimeFrom, TimeOnly? TimeTo,
    Guid OrderId, int OrderNumber, int? SourceOrderNumber, Guid? CustomerId, Guid? DossierId, bool HasReport);
public sealed record FeedbackTaskPage(IReadOnlyList<FeedbackTaskRow> Items, int TotalCount);
/// DossierId und/oder OrderId; TaskId nur mit OrderId (RF-01).
public sealed record FeedbackPositionCriteria(Guid? DossierId, Guid? OrderId, Guid? TaskId);
/// Position der Arten 1/3 ohne Lagermiete und ohne Amortisationszeile, mit Auftrag und Etappe (RF-02).
public sealed record FeedbackPositionRow(OrderPosition Position, int OrderNumber, int TaskNumber, DateOnly TaskDateFrom);
public sealed record AmortizationFilter(Guid? DepartmentId, DateOnly DateFrom, DateOnly DateTo, Guid? DossierId, Guid? OrderId, Guid? TaskId);   // RF-12
```

Anwendung, gemeinsam (`O/Application/Feedback/Common/`):

```csharp
public static class FeedbackPermissions      // FeedbackPermissions.cs
{
    public const string View = "order.feedback.view";
    public const string Edit = "order.feedback.edit";
    public const string Delete = "order.feedback.delete";
}
public sealed record FeedbackPdf(byte[] Content, string FileName, int PageCount);   // FeedbackPdf.cs
internal static class FeedbackErrors          // Regelnamen order.feedback.*, deutsche Meldungen; NotFound für Etappe, Auftrag, Zeile
```

Registrierung: `internal static class OrderFeedbackRegistration` in
`O/Infrastructure/Persistence/Feedback/` mit `AddOrderFeedbackFoundation()` (drei Repositories bzw.
die Lesesicht). Die Konfigurationen findet der `OrderDbContext` von selbst
(`O/Infrastructure/Persistence/OrderDbContext.cs:8-11`).

### 8.3 Signaturen der übrigen Pakete

**Paket R2**, Namensraum `Helios.Modules.Order.Application.Feedback.Positions`, Controller
`OrderPositionReportsController` mit `[Route("api/v1/order/feedback/positions")]`:

```csharp
public sealed record PositionReportRowDto
{
    public Guid? Id { get; init; }                 // leer = Vorschlag oder noch nicht gespeicherte Zusatzposition
    public uint Version { get; init; }
    public required Guid OrderId { get; init; }  public required int OrderNumber { get; init; }
    public required Guid TaskId { get; init; }   public required int TaskNumber { get; init; }
    public required DateOnly TaskDateFrom { get; init; }
    public Guid? PositionId { get; init; }
    public required Guid ItemId { get; init; }   public required string ItemNumber { get; init; }
    public required string ItemName { get; init; }  public required int GroupTypeNumber { get; init; }
    public decimal Quantity { get; init; }  public decimal DeliveredQuantity { get; init; }     // aus der Position; Zusatzposition 0
    public decimal AmortizedQuantity { get; init; }  public decimal UnitPrice { get; init; }  public decimal Amount { get; init; }
    public int Status { get; init; }               // Status der Position; Zusatzposition 30
}
public sealed record PositionReportTaskDto(Guid TaskId, int TaskNumber, DateOnly DateFrom);
public sealed record PositionReportSheetDto(Guid? OrderId, int? OrderNumber, IReadOnlyList<PositionReportTaskDto> Tasks,
    IReadOnlyList<PositionReportRowDto> Rows, bool IsTruncated, bool PriceSourceAvailable);

public sealed record ListPositionReports(Guid? DossierId, int? OrderNumber, int? TaskNumber) : IQuery<PositionReportSheetDto>;      // GET ""          view
public sealed record GetAmortizationPrice(Guid ItemId) : IQuery<decimal>;                                                          // GET "price"     view
public sealed record PositionReportInput(Guid? Id, uint? ExpectedVersion, Guid TaskId, Guid? PositionId, Guid ItemId,
    decimal AmortizedQuantity, decimal UnitPrice);
public sealed record SavePositionReports(IReadOnlyList<PositionReportInput> Rows) : ICommand<IReadOnlyList<Guid>>;                  // PUT ""          edit; 1..500 Zeilen
public sealed record DeletePositionReport(Guid Id, uint ExpectedVersion) : ICommand;                                               // DELETE "{id}"   delete
public sealed record BuildAmortizationReport(Guid? DepartmentId, DateOnly DateFrom, DateOnly DateTo, Guid? DossierId,
    int? OrderNumber, int? TaskNumber, decimal Percent) : IQuery<FeedbackPdf>;                                                     // POST "print"    view
```

`Tasks` der Antwort nennt die Etappen des Auftrags für den Dialog «Neue Position erstellen» (leer,
wenn nur ein Dossier gewählt ist). Registrierung `AddOrderPositionReports()` in
`O/Application/Feedback/Positions/PositionReportRegistration.cs`, darin die Ersatz-Umsetzung des
Ports mit `TryAddScoped`. Tests: jede Regel RF-01 bis RF-14 mit Repositories im Speicher;
Adapter-Test nach dem Muster des Vertrags.

**Paket R3**, Namensraum `Helios.Modules.Order.Application.Feedback.Tasks`, Controller
`OrderTaskReportsController` mit `[Route("api/v1/order/feedback/tasks")]`:

```csharp
public sealed record FeedbackTaskListItemDto(Guid TaskId, Guid OrderId, int OrderNumber, int TaskNumber, int? SourceOrderNumber,
    int Status, Guid? CustomerId, Guid? DossierId, long? DossierNumber, DateOnly DateFrom, DateOnly? DateTo,
    TimeOnly? TimeFrom, TimeOnly? TimeTo, bool HasReport);
public sealed record SearchFeedbackTasks(int? OrderNumber, Guid? DossierId, DateOnly? DateFrom, DateOnly? DateTo,
    bool Reported, bool NotScheduled, int Page, int PageSize) : IQuery<PagedResult<FeedbackTaskListItemDto>>;                      // GET ""            view

public sealed record TaskReportResourceDto
{
    public Guid? Id { get; init; }                 // leer = Vorschlag aus der Zuteilung
    public Guid? AssignmentId { get; init; }
    public required int ResourceKind { get; init; }  public required Guid ResourceId { get; init; }  public Guid? FunctionId { get; init; }
    public required DateOnly DateFrom { get; init; }  public required DateOnly DateTo { get; init; }
    public TimeOnly? TimeFrom { get; init; }  public TimeOnly? TimeTo { get; init; }
    public decimal HoursWorked { get; init; }  public decimal Kilometres { get; init; }  public decimal BreakHours { get; init; }
    public bool IsInvoiced { get; init; }  public bool IsPayrollTransferred { get; init; }  public int Origin { get; init; }
}
public sealed record TaskFeedbackDto
{
    public required Guid TaskId { get; init; }  public required int TaskNumber { get; init; }  public required string TaskName { get; init; }
    public required int TaskStatus { get; init; }  public required bool IsReportable { get; init; }
    public Guid? ReportId { get; init; }  public uint ReportVersion { get; init; }  public int? ReportStatus { get; init; }
    public bool IsAutomatic { get; init; }  public bool IsLocked { get; init; }  public required string Description { get; init; }
    public required DateOnly DateFrom { get; init; }  public DateOnly? DateTo { get; init; }
    public TimeOnly? TimeFrom { get; init; }  public TimeOnly? TimeTo { get; init; }
    public required IReadOnlyList<TaskReportResourceDto> Resources { get; init; }   // gespeicherte zuerst, dann Vorschläge
}
public sealed record OrderFeedbackDto(Guid OrderId, int OrderNumber, int? SourceOrderNumber, string OrderTitle, int OrderStatus,
    Guid? CustomerId, Guid? DossierId, long? DossierNumber, Guid DepartmentId, Guid SelectedTaskId, IReadOnlyList<TaskFeedbackDto> Tasks);
public sealed record GetOrderFeedback(Guid TaskId) : IQuery<OrderFeedbackDto>;                                                     // GET "{taskId}"    view

public sealed record TaskReportResourceInput(Guid? Id, Guid? AssignmentId, int ResourceKind, Guid ResourceId, Guid? FunctionId,
    DateOnly DateFrom, DateOnly? DateTo, TimeOnly? TimeFrom, TimeOnly? TimeTo, decimal HoursWorked, decimal Kilometres);
public sealed record SaveTaskReport(Guid TaskId, uint? ExpectedVersion, string? Description,
    IReadOnlyList<TaskReportResourceInput> Rows) : ICommand<Guid>;                                                                // PUT "{taskId}"    edit; höchstens 200 Zeilen
```

`ExpectedVersion` ist leer, solange die Etappe keine Rückmeldung hat; gibt es beim Speichern doch
eine: 409. Registrierung `AddOrderTaskReports()` in
`O/Application/Feedback/Tasks/TaskReportRegistration.cs`. Tests: Statusfenster und Filter (RF-20 bis
RF-23), Laden mit Vorschlag (RF-24, RF-25), Speichern mit jedem Fall der Tabelle in 3.9, RF-33 bis
RF-39, Sperren RF-45, Rechte RF-48; dazu F-Rm-01 (Position einer anderen Etappe und Position mit 45
bleiben), F-Rm-04 (Fahrzeug nur mit Kilometern), F-Rm-07.

**Paket R4**, `web/src/features/order/feedback/`:

| Datei | Inhalt |
|---|---|
| `PostOrderDetailPage.tsx` | `export function PostOrderDetailPage({ active, onDirtyChange, request }: ScreenProps)`; Werkzeugleiste, Reiter, Nachfrage bei ungespeicherten Eingaben |
| `feedbackApi.ts` | Aufrufe und Typen zu den Routen oben; `FeedbackTabProps { active: boolean; readOnly: boolean; onDirtyChange(dirty: boolean): void; registerSave(save: () => Promise<boolean>): void; registerPrint?(print: () => void): void }` |
| `positions/PositionReportTab.tsx`, `positions/AddPositionDialog.tsx`, `positions/AmortizationPrintDialog.tsx` | Reiter «Auftragsdetail» (2.5); der Betrag rechnet mit (RF-10); der Druck öffnet das PDF wie die Auftragspapiere (`web/src/features/order/orders/papers/`) |
| `hours/HoursTab.tsx`, `hours/FeedbackSearchDialog.tsx`, `hours/ResourceTable.tsx`, `hours/feedbackHours.ts` | Reiter «Arbeitszeiten» (2.5); Stundenvorschlag (RF-32) |

Bausteine nur aus `web/src/components/ui/`; Auftragsnummer mit `formatOrderNumber`
(`web/src/lib/orderNumber.ts`); Namen von Kunde und Ressourcen lädt die Oberfläche gebündelt (6.2).
Typprüfung mit `npx --no-install tsc --noEmit`.

**Paket R5**, `tools/Helios.LegacyImport/`: `OrderTaskReportImport` (`Command = "order-task-reports"`),
`OrderPositionReportImport` (`"order-position-reports"`), `OrderReportLinkImport`
(`"order-report-links"`), je mit `RunAsync(IServiceProvider services, string exportDirectory, Guid
tenantId, bool dryRun, string? reportPath, CancellationToken cancellationToken)`; eigene Helfer in
`OrderReportImportSupport.cs` (vorhandene Helfer wie `OrderJson`, `LegacyJson`, `LegacyResourceKey`
werden benutzt, nicht geändert). Exporte: je Tabelle ein `SELECT` mit fester Spaltenliste; zu
`tblPostOrderTask` zusätzlich die Löschkennzeichen von Etappe und Auftrag, zu `tblPostOrderDetail`
die Auftragsnummer. Wiederholbar über `LegacyId`, mit `--dry-run`, Bericht nach Abschnitt 7.

---

## 9. Weggelassen und Abweichungen

### 9.1 Weggelassen, weil unnötig (Stil Register Abschnitt D)

| Nr. | Bereich | Was | Begründung |
|---|---|---|---|
| W-Rm-01 | Rückmeldung | Suchdialog und Mietkonto-Aufgaben der Maske «Auftragsdetail rückmelden»; «Neu» in Menü und Leiste | Überbleibsel der Maske Mietkonto, ohne Datenquellen und Kommandos (2.4) |
| W-Rm-02 | Rückmeldung | Dialoge «Neue Resourcen hinzufügen», Aktion «Save», «Drucken» und unbenutzte Kommandos der Maske «Auftragsrückmeldung» | kein Auslöser bzw. keine Aktion (2.4) |
| W-Rm-03 | Rückmeldung | `xsPostOrderManager`, `xsPostOrderWorkingHoursManager` (Zeiterfassung mit Visum) | in keiner Maske eingebunden; Tabellen und Prozeduren fehlen (2.4) |
| W-Rm-04 | Rückmeldung | Zuschläge «Extra» (`tblPostOrderTaskExtra`) und Spesen (`decExpenses`, `decAmount`) | Tabelle leer; Spalten nur mit 0 geschrieben (Befundlage). Regel für einen späteren Bau: RF-35. Frage 3 |
| W-Rm-05 | Rückmeldung | Rapportnummer (`intOrderDocID`), `intRentAccountDID`, Bereich und Sparte je Zeile | stillgelegt bzw. immer 0 bzw. doppelt (3.3 bis 3.5) |
| W-Rm-06 | Rückmeldung | Fremdwährungsspalten und Abschriften von Menge, Liefermenge, Faktor in der Amortisationszeile; ihr Status | ohne Leser bzw. immer 30 (3.5) |
| W-Rm-07 | Rückmeldung | Scheinzeile «nicht speichern» | Hilfsmittel des Clients (F-Rm-12) |
| W-Rm-08 | Rückmeldung | Prozeduren ohne Aufrufer: `usp_ORDE_SavePostOrderTaskResource`, `usp_ORDE_CheckforExistingPOTR`, `usp_COMM_GetVATtaxPerPostOrderTask`; dazu `usp_ORDE_GetOrderListPostOrder` (steht nur in der Kommandoliste, `XR:242`) | Reg. D-002 |
| W-Rm-09 | Rückmeldung | Lohnarten-Export nach Abacus (Maske `AbacusTransfer`, Datei «L001») | nicht im Menü (6.5); die Kennzeichen der Zeilen werden aufbewahrt. Frage 5 |
| W-Rm-10 | Rückmeldung | Protokolltabellen der Tablet-Schnittstelle (`xst_trtMO…`) | technische Protokolle (7) |
| W-Rm-11 | Rückmeldung | Menü Bearbeiten und Ansicht | Funktion des Browsers (Reg. D-020) |


### 9.2 Abweichungen und Berichtigungen (Stil Register Abschnitt A)

| Nr. | Bereich | Original | Nachbau |
|---|---|---|---|
| A-Rm-01 | Rückmeldung, Maske | Zwei Masken: «Auftragsdetail rückmelden» (im Menü) und «Auftragsrückmeldung» (ohne Menüeintrag) | Eine Maske mit den Reitern «Auftragsdetail» und «Arbeitszeiten»; Zielmodul Auftrag |
| A-Rm-02 | Rückmeldung, Statuswechsel | Speichern der Arbeitszeiten setzt alle Dienstleistungspositionen des Auftrags ohne Vergleich auf 30 (F-Rm-01) | nur die Positionen der Etappe, nur anheben |
| A-Rm-03 | Rückmeldung, Speichern | Ist-Zeilen werden gelöscht und neu geschrieben; Pause, Übertragungsdatum und der Stand gegenüber der Rechnung gehen verloren (F-Rm-05); kein Schutz vor gleichzeitigem Ändern | Abgleich je Zeile, Versionsmarke je Etappe, verrechnete und übertragene Zeilen gesperrt |
| A-Rm-04 | Rückmeldung, Zeilen ohne Stunden | Zeile mit 0 Stunden wird verworfen; die letzte Zeile lässt sich nicht entfernen (F-Rm-04) | Zeile zählt mit Stunden oder Kilometern; Entfernen aller Zeilen ist möglich, der Status bleibt |
| A-Rm-05 | Rückmeldung, Pflichtfelder | keine Prüfung: Zeilen ohne Ressource und doppelte Ressourcen werden gespeichert | Ressource und Datum sind Pflicht; je Etappe, Ressource und Tag eine Zeile |
| A-Rm-06 | Rückmeldung, Zuteilung | Eine bestehende Zuteilung erhält Datum, Kunden-Zeit und Funktion der Rückmeldung; das Anlegen einer fehlenden scheitert vermutlich (F-Rm-03) und verändert fremde Ist-Zeilen (F-Rm-02) | Fehlende Zuteilung wird angelegt; bestehende bleiben, wie die Disposition sie gesetzt hat (so verhält sich auch der Tablet-Weg, der Zuteilungen nicht schreibt). Bei der Abnahme zu bestätigen |
| A-Rm-07 | Rückmeldung, Suche | Suche nur mit «Datum bis» scheitert (F-Rm-09); beim Laden verdrängen sich Mitarbeiter und Fahrzeug gleicher Nummer (F-Rm-07) | Filter «bis» allein wirkt; Ressourcen werden nach Art und Nummer unterschieden |
| A-Rm-08 | Auftragsdetail | Betrag veraltet nach Preisänderung (F-Rm-14); Löschen ohne Wirkung (F-Rm-13); Scheinzeile speicherbar (F-Rm-12); gespeicherte Zeilen mit fester Firma 1 (F-Rm-11); gleichzeitiges «Anzeigen» stört sich (F-Rm-10) | Betrag immer Menge × Preis, auf dem Server; Löschen wirkt; keine Scheinzeile; Mandant; keine gemeinsame Zwischentabelle |
| A-Rm-09 | Auftragsdetail, Druck | List & Label-Vorlage; der Bereich des Dialogs wird verworfen, «Abbrechen» druckt trotzdem (F-Rm-15); bei gewähltem Auftrag kein Dialog, Prozentsatz fest 75 | PDF nach der Druckgrundlage; der Dialog erscheint immer, vorbelegt; Bereich wirkt; Abbrechen bricht ab; der Dispositionsbereich erscheint mit Kürzel; höchstens 5'000 Zeilen |
| A-Rm-10 | Auftragsdetail, Dialog | Titel «Neue Rechnungsposition erstellen»; die Zusatzposition hängt an der gerade markierten Zeile | Titel «Neue Position erstellen» (es entsteht keine Rechnungsposition); die Etappe ist wählbar |
| A-Rm-11 | Auftragsdetail, interner Preis | Preisliste mit der festen Nummer 83, Prozentsatz 75 im Code | Einstellung `Helios:Order:Feedback` mit denselben Vorgaben (Frage 6) |
| A-Rm-12 | Rückmeldung, Sperren | keine | Verrechnete Rückmeldung und übertragene Zeilen sind nur lesbar (RF-45); Sperren aus Dossier und Kunde gelten hier bewusst nicht (RF-46) |
| A-Rm-13 | Arbeitszeiten, Maske | Raster «Auftrag» mit einer Zeile; Unterliste «Extra»; keine Spalte für die Pause | Kopfzeile als Text; «Extra» entfällt (W-Rm-04); Spalte «Pause» als Anzeige, damit der Wert des Tablets sichtbar ist und nicht überschrieben wird |
| A-Rm-14 | Rückmeldung, Rechte | Zugriff nur über die Maske; Prüfung im Client | `order.feedback.view/edit/delete`, auf dem Server geprüft |
| A-Rm-15 | Rückmeldung, Übernahme | – | Doppelte Rückmeldungen je Etappe werden zusammengelegt; Zeilen ohne zuordenbare Ressource und Scheinzeilen werden nicht übernommen und im Bericht genannt (7) |

---

## 10. Fragen an den Auftraggeber

Nur was er entscheiden muss. Keine der Fragen hält den Bau von R1, R2, R4a und R5 auf; die Fragen 1
und 2 entscheiden, ob R3 und R4b gebraucht werden.

1. **Stunden von Hand.** Die Maske «Auftragsrückmeldung» (Stunden und Kilometer je Mitarbeiter und
   Fahrzeug) hat im heutigen Menü keinen Eintrag; die Stunden kommen nach den Quellen vom Tablet.
   Wird die Erfassung von Hand gebraucht (etwa für Etappen ohne Tablet oder für Korrekturen)?
   **Vorläufig:** Der Reiter «Arbeitszeiten» wird gebaut, weil es im neuen System noch keine
   Tablet-Schnittstelle gibt und die Rechnung Dienstleistungen aus diesen Stunden bildet.
2. **Tablet.** Bleibt die heutige Tablet-Lösung im Einsatz, und soll das neue System dieselbe
   Schnittstelle bedienen oder eine neue erhalten? Bis dahin gibt es Stunden nur über den Reiter
   aus Frage 1.
3. **Zuschläge und Spesen.** Die Tabelle der Zuschläge ist leer, Spesen werden nie gefüllt.
   **Vorläufig:** beides entfällt. Werden Zuschläge oder Spesen je Mitarbeiter und Etappe künftig
   gebraucht (für Rechnung oder Lohn)?
4. **Freigabe zur Fakturierung.** Heute darf die Rechnung jede Etappe nehmen; fehlt die
   Rückmeldung, gilt die Etappe als «automatisch rückgemeldet». Soll das so bleiben, oder soll eine
   Etappe erst verrechenbar sein, wenn jemand sie rückgemeldet hat? **Vorläufig:** wie heute; die
   Regel gehört dann zur Rechnung.
5. **Lohn.** Der Export der Stunden an Abacus als Datei («L001») ist nicht im Menü. Wie kommen die
   Arbeitszeiten heute in die Lohnabrechnung, und soll das neue System dafür etwas liefern?
   **Vorläufig:** kein Export; die Kennzeichen «übertragen» werden aufbewahrt.
6. **Interne Preisliste und Prozentsatz.** Die Amortisation rechnet mit der fest eingebauten
   Preisliste Nummer 83 und druckt 75 Prozent. Gelten beide weiter, und sind sie je Firma oder je
   Bereich verschieden? **Vorläufig:** dieselben Werte als Einstellung.

**Annahmen, die bei der Abnahme zu bestätigen sind** (kein Entscheid nötig, um zu bauen):

| Nr. | Annahme | Stelle |
|---|---|---|
| An-1 | Eine bestehende Zuteilung wird durch die Rückmeldung nicht überschrieben | RF-38, A-Rm-06 |
| An-2 | Stunden sind netto; die Pause des Tablets ist eine Angabe daneben | RF-34 |
| An-3 | Verrechnete Rückmeldungen und an den Lohn übertragene Zeilen sind gesperrt | RF-45 |
| An-4 | Sperren aus Dossier und Kunde gelten für die Rückmeldung nicht | RF-46 |
| An-5 | Je Etappe, Ressource und Tag eine Ist-Zeile | RF-36 |
| An-6 | Ein Zurücknehmen der Rückmeldung (Status unter 30) wird nicht gebraucht | 3.9 |
| An-7 | Aufbau des Drucks «Amortisation Packmaterial» nach dem Datensatz; Beträge je Stufe auf zwei Stellen gerundet; höchstens 5'000 Zeilen | RF-11, 5.5 |
| An-8 | Höchstens 2'000 Zeilen je «Anzeigen» | RF-14 |

**Nicht gelesen bzw. offen:** die Druckvorlage `AmortisationPackmaterial.lst`; die Prozeduren
`usp_ORDE_GetPostOrderTask`, `…GetPostOrderTaskResource`, `…GetPostOrderTaskExtra` und
`usp_ORDE_LL_InitOrderTaskPDF` (nur Köpfe und Stichproben); der Dienst hinter der
Tablet-Schnittstelle (liegt nicht vor); ob die Maske «Auftragsrückmeldung» über einen anderen Weg
als das Hauptmenü erreichbar ist (`applications.json` und das Verzeichnis der Contexts durften nicht
gelesen werden); wie viele Ist-Zeilen von Hand, vom Tablet oder gar nicht mit einer Zuteilung
verbunden sind (keine Datenbank).
