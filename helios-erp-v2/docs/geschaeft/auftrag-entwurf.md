# Entwurf Geschäftsmaske «Auftrag» (Bauplan)

Stand: 25.11.2026. Grundlage: `docs/geschaeft/_auftrag-entwurf.md`. Dieser Entwurf ist der
verbindliche Bauplan für das Modul `Helios.Modules.Order`. Gebaut wird danach in den Paketen
aus Abschnitt 8.

**Vertrag.** Für alles, was Offerte oder Dossier betrifft (Schnittstellen, gemeinsame Datentypen,
Rechenkern, Vorarbeiten, Reihenfolge des Baus), gilt `docs/geschaeft/geschaeftskern-vertrag.md`
(kurz «Vertrag»); er geht diesem Entwurf vor. Die betroffenen Stellen sind angepasst und verweisen
dorthin.

Festlegungen des Koordinators, die durchgehend gelten:

- Schema des Moduls: **`orders`** (`OrderDbContext.SchemaName`), nicht `order`.
- `Order` ist der Namensraum des Moduls. Die Entität des Auftrags heisst deshalb
  **`OrderEntry`** (Id-Typ `OrderEntryId`), in Anlehnung an `AddressEntry` und `CustomerEntry`.
  Tabelle `orders.orders`.

Kürzel der Fundstellen (alle Pfade unter `C:\Users\M Konrad\Desktop\Development\XS Analyzer\`):

| Kürzel | Pfad |
|---|---|
| `X:` | `output/sys/XS_SYS_V250_Welti/contexts/Order.resolved.xml` |
| `XP:` | `output/sys/XS_SYS_V250_Welti/contexts/Project.resolved.xml` |
| `T/` | `output/db/XS_ERP_V250_Welti/sql/tables/` |
| `P/` | `output/db/XS_ERP_V250_Welti/sql/procedures/` |
| `TR/` | `output/db/XS_ERP_V250_Welti/sql/triggers/` |
| `M:` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsOrderManager.cs` |
| `B/` | `decompiled/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/` |
| `TM` | `output/analysis/type_master.json` (Typenlisten, Auszug aus den Daten) |
| `A06`, `A09`, `A11`, `A13` | `output/analysis/framework/06-…`, `09-…`, `11-…`, `13-…` (unbestätigte Analysen) |
| `Reg.` | `helios-erp-v2/docs/abweichungen-vom-original.md` |

Kennzeichnung: «Annahme» = von mir nach den Grundsätzen entschieden, nicht belegt.
«Vermutet» = aus dem Code gelesen, nicht an Daten geprüft. Wo eine Aussage nur aus einer der
Analysen stammt und nicht selbst nachgelesen wurde, steht «laut A06/A09/A11/A13».

Begriffe: Das Original nennt die Unterebene des Auftrags in der Maske «Bestellung»
(`X:1951`), im Druckdialog «Etappe» (laut A09 4.1), im Code `OrderTask`. Im Entwurf heisst
sie **Etappe**, im Code `OrderTask`; die Oberfläche beschriftet wie das Original «Bestellung».
Das Original nennt den Betrag vor Rabatt «Netto» (`decNetAmount`) und den Betrag nach Rabatt
«Gesamt» (`decGrossAmount`); der Nachbau nennt sie `NetAmount` und `TotalAmount`.

---

## 1. Zweck und Ablauf

1. Ein Auftrag hält fest, was für einen Kunden ausgeführt wird: einen Kopf (Bereich, Kunde,
   Währung, Rabatt, Beträge, Texte) und beliebig viele Etappen mit Termin, Lade- und
   Abladeadressen, Positionen, Bedarf an Funktionen und Bewilligungen und zugeteilten
   Ressourcen (`X:1593-1628`).
2. Ein Auftrag entsteht nicht in der Auftragsmaske, sondern im Dossier: leer mit einer ersten
   Etappe (`P/usp_ORDE_NewOrder.sql:228-313`, `:453-538`) oder als Abschrift der Offerte des
   Dossiers (`P/usp_ORDE_CopyQuotationToOrder.sql:387-473`); beide ruft
   `P/usp_PROJ_InitNewProjectDetailStep.sql:115-125` auf, ausgelöst von `XP:78-90`.
3. Der Benutzer öffnet den Auftrag aus dem Dossier, dem Adress-Cockpit, der Planung, der
   Disposition oder dem Dashboard (Treffer der Suche nach `mnuOrder` in
   `decompiled/XS2.Controller/XS2/Controller/Forms/`: `xsProjectManager.cs:1138`,
   `xsAddressCRMManager.cs:1086`, `xsPlanningManager.cs:1052`, `xsSchedulingManager.cs:2690`,
   `xsDashboard.cs:1310`); die eigene Suche und «Neu» der Maske sind abgeschaltet
   (`X:1646`, `X:1673`, `X:1688`).
4. Er ergänzt Kopfangaben und Etappen, wählt je Positionsart Artikel aus der Preisliste des
   Auftrags (`X:735-802`, `X:1418-1473`); die Maske rechnet Zeilen und Auftragssumme
   (`M:1444-1600`, `M:1168-1437`).
5. Mit «In Disposition anzeigen» meldet er die Etappe der Disposition; dann sind mindestens
   ein Bedarf (Fähigkeit oder Bewilligung) und ein Dispositionsbereich Pflicht (`M:964-1024`).
   Wunsch-Mitarbeiter und -Fahrzeuge teilt er über einen Dialog mit Verfügbarkeitsprüfung zu
   (`X:222-247`, `X:262-286`, `X:818-847`).
6. Die Disposition disponiert die Etappe (Status 25, gesperrt); berechtigte Benutzer können
   eine Etappe auch direkt in der Auftragsmaske disponieren (`M:420-482`,
   `P/usp_ORDE_SaveOrderScheduling.sql:157-166`).
7. Die Auftragspapiere (Auftragsschein, Material-/Rüst-/Lieferschein, Dokumente je
   Checklistenschritt) werden aus dem Dossier und aus eigenen Druckmasken erzeugt, nicht aus
   der Auftragsmaske (laut A09 4.1, 4.3, 5.2).
8. Nach der Ausführung folgt die Rückmeldung (Status 30) und danach die Rechnung (Status 35
   bzw. 45); beide schreiben in die Auftragstabellen zurück (Kopf von `T/tblOrder.sql:5`,
   `T/tblOrderTask.sql`, `T/tblOrderDetail.sql`: «geschrieben von»).
9. Wiederkehrende Arbeiten entstehen durch Serienkopie einer Etappe (wöchentlich oder
   monatlich, `M:774-910`); ganze Aufträge kopiert, verschiebt und löscht das Dossier
   (`XP:429-441`, `XP:343-349`, `XP:443-449`).
10. Der Nachbau behält diese Abläufe; gerechnet, nummeriert, geprüft und gesperrt wird auf dem
    Server, und die Auftragsmaske erhält zusätzlich eine eigene Liste mit Suche.

---

## 2. Aufbau der Maske

### 2.1 Einstieg, Menü, Laden und Speichern

| Element | Original | Fundstelle | Nachbau |
|---|---|---|---|
| Menü «Neu» (Offerte / Neue Kopie anlegen) | abgeschaltet (`enabled="false"`) | `X:1646-1649` | «Neu» verlangt ein Dossier, siehe 5.1 |
| «Speichern» | prüft `OrderManager`, dann generisches Speichern von 15 Tabellen, dann Neuladen | `X:1017-1081` | Speichern je Datensatz (Reg. A-009) |
| «Drucken» | abgeschaltet; der Befehl `PrintOrder` hat im Client keine Methode | `X:1653`, `X:576-592`, `X:1158`; `B/clsOrder.cs` enthält keine Methode `PrintOrder` (Liste der `Print…`-Methoden: Zeilen 50, 190, 555, 813, 970, 1068, 1231, 2621, 2754, 2883, 3028) | entfällt in dieser Form; Papiere siehe 5.9 |
| «Suchen» | abgeschaltet; ein Dialog `dlgSearch` ist nicht definiert (einzige Dialoge: `X:1354`, `X:1474`) | `X:1673`, `X:1688` | Liste mit Suche auf dem Server |
| «Erweitert kopieren» | kopiert gewählte Etappen mit Untereinträgen, Status 15 | `X:1668`, `X:2416` | Aktion «Etappe kopieren» |
| Laden | `usp_ORDE_InitGetOrder` liefert Kopf, Etappen, sechs Positionslisten, Adressen, Verkehrsträger, Ressourcen, Bedarf, Schadenfälle, Journal, Kennzeichen «hat Güter», Dokumente, Dossier, Kalkulation | `P/usp_ORDE_InitGetOrder.sql:178-405` | Abfragen je Teil |
| Auftragsnummer beim Speichern | Ausdruck `getOrderNumber`, wenn `intOrderNo = 0` | `X:8`, `X:332`, `X:906`, `X:1020` | Server vergibt bei der Anlage |

Vermutet: Der Ausdruck `getOrderNumber` ist im dekompilierten Client nicht vorhanden.
`B/clsExpression.cs:16-27` kennt nur `getquotationnumber`, `getdossiernumber` und
`getdossiernumberspecial`; die Volltextsuche nach «getordernumber» über `decompiled/` liefert
keinen Treffer. Weil jeder Auftrag seine Nummer schon bei der Anlage in der Prozedur erhält
(3.10), wird der Ausdruck im Betrieb nie gebraucht.

### 2.2 Reiter, Listen und Dialoge

| Bereich | Inhalt (Felder des Originals) | Tabelle / Prozedur | Fundstelle |
|---|---|---|---|
| **Allgemein → Auftrag → «Auftrag»** | Bereich/Sparte (gesperrt), Dossier- und Auftrags-Nr. (gesperrt), Referenz-Auftrags-Nr. (gesperrt), Titel, Status (gesperrt)/Datum, Sachbearbeiter, Berater/Vermittler, Verkäufer, Auftragstyp | `tblOrder`; `usp_ORDE_GetOrder` | `X:1706-1754`; `P/usp_ORDE_GetOrder.sql:118-228` |
| … → «Reinigungsauftrag/Relocation» | Reinigungsfirma (Adresse mit Kennzeichen Reinigung), Status (Liste 1244) | `tblOrder.intCleaningOfferAddrID`, `intCleaningOfferStatus` | `X:1755-1777`, `X:1284` |
| … → «Objekt/Volumen» | Objekt, Volumen (Text) | `tblOrder.strValue`, `strVolume` | `X:1778-1798` |
| **Allgemein → Kunde → «Allgemein»** | Kundenadresse, Kontakt, Kontaktart, Kontakt Datum, Versand, Zahlungskondition, Besichtigung (ja/nein, Datum), Preisliste | `tblOrder` | `X:1799-1836` |
| … → «Debitor» | Kunde (Debitor), Absprung in die Maske Kunde; gesperrt, sobald der Auftrag Güter im Mietkonto hat | `tblOrder.intCustomerID`; `tblOrderHasGoods` | `X:1837-1855`, `X:1199-1201`; `P/usp_ORDE_InitGetOrder.sql:332-344` |
| … → «weitere Angaben» | Referenz, 2. Kontakt, Telefon 1/2, Mobile, «Int. KST» (Feld `strContactFax`, `X:1882-1884`), E-Mail, Zeiten der Erreichbarkeit | `tblOrder` | `X:1856-1894` |
| **Allgemein → Währung und Beträge** | Fremdwährung, Pauschal, Barrechnung (unsichtbar), Nettobetrag, Rabattbetrag (gesperrt), Gesamtbetrag (je auch in Fremdwährung), Gesamtrabatt %, Projektrabatt/Skonto/Allg. Abzug (unsichtbar) | `tblOrder` | `X:1895-1942` (`X:1920`, `X:1921`, `X:1934-1940`) |
| **Allgemein → Bestellung** (Etappenliste) | Nr., Dispo, Datum (Von), Bezeichnung; Neu, Kopieren mit Untereinträgen, Serie | `tblOrderTask`; `usp_ORDE_GetOrderTask` | `X:1951-1963`, `X:2415-2423` |
| Etappe → «Allgemein» | In Disposition anzeigen, Rücknahme (unsichtbar), Nr., Optionen, Bezeichnung, Datum/Zeit-Text, Datum von/bis, Depot-Zeit von/bis, Kunden-Zeit von/bis, Pause, Versicherung (nur Firma 2), Dispositionsbereich, Knopf «Disponieren» | `tblOrderTask` | `X:1964-2030`, `X:1692`, `X:573-574` |
| Etappe → Details/Adressen → Positionen | sechs Listen: Dienstleistung, Verkauf, Miete, Gebühren, Pauschal (National), Pauschal (International); Knöpfe «Auswahl», «Fremdwährung», «berechnen» | `tblOrderDetail`; `usp_ORDE_GetOrderDetail`, `usp_ITEM_GetItemList` | `X:2031-2118` |
| Etappe → Details/Adressen → Adressen | Liste und Detail: Nr., Typ (Lade-/Abladeadresse), Firma, Name, Vorname, Strasse 1/2, PLZ, Ort, Land, Telefon 1/2, Mobil, Stockwerk, Distanz, Lift, Bemerkung, «Materialschein»; «Übernehmen» aus dem Adressstamm | `tblOrderAddress`; `usp_ORDE_GetOrderAddress` | `X:2119-2261`; `M:2454-2506` |
| Etappe → «Fähigkeit/Bewilligung» | Fähigkeit, Bewilligung, Menge | `tblOrderTaskFunctionLicense` | `X:2262-2283` |
| Etappe → «Ressource» | Mitarbeiter (Name, Fähigkeit änderbar, Datum, vier Zeiten), Fahrzeug (ohne Fähigkeit); Neu über Dialog, «Bearbeiten» unsichtbar | `tblOrderTaskResource`; `usp_ORDE_GetOrderTaskResource` | `X:2284-2329`, `X:2312` |
| Etappe → «Transportgut/Volumen» | Transportgut (formatiert), Volumen | `tblOrderTask.intText3_tx_key`, `strVolume` | `X:2330-2340`; `P/usp_ORDE_GetOrderTask.sql:86-89` |
| Etappe → «weitere Angaben» | Beschreibung (formatiert), Bemerkung Dispo, Schwercolis, Hilfsmaterial, De-/Montage, Verpackung, Anweisungen (Feldnamen aus den Steuerelementen) | `tblOrderTask` | `X:2341-2387` |
| Etappe → «Dokumente» | zugriffsbeschränkte Dokumente der Etappe | `tblDocument`, Schema 64, `IsAccessLimited = 1` | `X:2388-2410`, `X:876-891`; `P/usp_ORDE_InitGetOrder.sql:374-397` |
| **Textinhalte** | Einleitung, Unsere Leistungen, Ihre Leistungen, Spezielles, Bemerkungen, Abschluss, Transportgut, Interne Notizen (alle formatiert) | `tblOrder.intText1…7_tx_key` → `tblTextDetail`, `strNotes` | `X:2439-2466`; `P/usp_ORDE_GetOrder.sql:186-207` |
| **Dokumente** | Dokumente des Auftrags | `tblDocument`, Schema 57 | `X:2467-2485`, `X:860-875`; `P/usp_ORDE_InitGetOrder.sql:349-372` |
| **Schadenfall** | Liste (Nr., Eingang, Referenz); Referenz, Schadenart, Verursacher, Versicherungsart, Selbstbehalt, Deckung, Eingangsdatum, Versicherungssumme, Schadenbetrag, Entschädigung, Auszahlungsdatum/-betrag, Statusdatum, Status, Beschreibung; Journal | `tblOrderClaim`, `tblOrderClaimJournal` | `X:2486-2595`; `TR/utr_ORDE_UpdOrderClaim.sql:74-81` |
| **International** | Buchungs-, Absender-, Empfänger-Agent (je mit Kontakt); Frachtinformationen je Verkehrsträger | `tblOrder`, `tblOrderCarrier` | `X:2596-2764` |
| **International Kalkulation** | Liste der Verkehrsträger (alles gesperrt), Kalkulationszeilen | `tblOrderCarrier`, `tblOrderCalculation` | `X:2765-2860` |
| Dialog Ressource | Datum von/bis, Depot- und Kunden-Zeit, Fähigkeit, verfügbare Mitarbeiter bzw. Fahrzeuge | `usp_EMPL_GetEmployeeAvailable`, `usp_VEHI_GetVehicleAvailable` | `X:1354-1417`, `X:818-847` |
| Dialog Serie | Datumsbereich, Wochentage, Intervall, wöchentlich/monatlich, «sofort disponieren» | – (Client) | `X:1474-1538`; `M:774-910` |
| Dialoge Artikelauswahl | je Positionsart Mehrfachauswahl; übertragen werden Artikel, Text, Preis, Rabattfähigkeit, Pauschal-Kennzeichen, bei Verkauf und Miete der Bestand | `usp_ITEM_GetItemList` | `X:1418-1473` |

Die sechs Positionslisten sind eine Tabelle. Die Art einer Position ist nicht gespeichert,
sondern der Typ der Artikelgruppe ihres Artikels (`P/usp_ORDE_GetOrderDetail.sql:72`,
`:119-120`; `P/usp_ORDE_InitGetOrder.sql:241-252`). Der Parameter `intGroupType` der
Neu-Aufgaben (`X:111`, `X:187`) hat keine Spalte in `T/tblOrderDetail.sql`. Arten laut
Liste 1078 (TM): 1 Verkauf, 2 Dienstleistung, 3 Miete, 4 Gebühren, 6 Pauschalen CH,
7 Pauschalen International; für 5 (Lohnart), 8 und 9 gibt es in der Maske keine Liste.

### 2.3 Kern, Zusatz, tot

**Kern:** Kopf (Auftrag, Kunde, Debitor, Währung und Beträge), Etappen, Positionen aller
sechs Arten, Adressen, Bedarf, Ressourcen, Textinhalte.

**Zusatz:** Reinigungsauftrag, Objekt/Volumen, International, Kalkulation (nur Anzeige),
Schadenfall, Dokumente (Auftrag und Etappe), Serienkopie, «Disponieren» in der Maske.

**Tot oder ohne Wirkung (wird nicht nachgebaut, siehe 9.1):**

| Was | Beleg |
|---|---|
| Aktion «Print» | `X:1653` (abgeschaltet), kein Ziel im Client (2.1) |
| «Neu» und «Neue Kopie anlegen» in der Maske | `X:1646-1649`; die Kopie ruft `usp_ORDE_CopyOrder` ohne Bereich auf (`X:46-65`), die Prozedur braucht ihn (`P/usp_ORDE_CopyOrder.sql:111`, `:135`, `:246`) |
| Suche der Maske | `X:1673`, kein `dlgSearch` |
| Tabelle `tblOrderDocument` samt Neu-Aufgabe und Kontextmenü `dgrOrderDocument` | 0 Zeilen (`T/tblOrderDocument.sql:2`); `X:207-221`, `X:1227`, `X:2467`; ein Gitter dieses Namens gibt es nicht |
| Tabelle `tblOrderWorkingPaper` | 0 Zeilen (`T/tblOrderWorkingPaper.sql:2`) |
| Rabatt 2–4 («Projektrabatt», «Skonto», «Allg. Abzug») | unsichtbar (`X:1935-1940`) |
| «Barrechnung», «Rücknahme» in der Maske | unsichtbar (`X:1921`, `X:1966`); die Felder werden anderswo gelesen und bleiben im Modell |
| Knopf «Bearbeiten» der Ressourcen | unsichtbar und abgeschaltet (`X:2312`) |
| Werkzeugleiste der Kalkulation | verweist auf `bndQuotationCarrier`, `tblQuotationCarrier`, `bndVATList`, die es im Context nicht gibt (`X:2778-2781`, `X:1271-1352`) |
| Bearbeiten der Kalkulationszeilen | `tblOrderCalculation` wird geladen (`X:974`, `X:1004`), aber von keiner Speicher-Aufgabe geschrieben (`X:1021-1041`); einziger Schreiber ist die Übernahme aus der Offerte (`T/tblOrderCalculation.sql:5`) |
| Zweige des Managers ohne Steuerelement (Entsperren, Stunden neu rechnen, Planungsdatum, Summen je Art, Ablehnungsgrund) | laut A13 3.12 |
| Prozeduren ohne Aufrufer (Kopfzeilen der Dateien: weder Prozedur, Context noch Client-Code): `usp_ORDE_UpdReferenceOrder`, `usp_ORDE_ResetScheduling`, `usp_ORDE_InitOrderTask`, `usp_ORDE_CheckforExistingPOTR`, `usp_ORDE_SavePostOrderTaskResource`, `usp_ORDE_Scheduling_NEW`, `_OrigWF`, `_TransLog`, `usp_ORDE_LL_InitOrderTaskDeliveryNote_NEW`, `usp_ORDE_LL_InitOrderTaskResourceListOLD`, `usp_ORDE_LL_SchedulingDoneSimple` | Kopf der jeweiligen Datei unter `P/` |
| Zweig «nicht Lager» von `usp_ORDE_TransferOrder` | der einzige Aufruf übergibt `@IsWarehouse` nicht, es gilt die Vorgabe 1 (`XP:343-349`, `P/usp_ORDE_TransferOrder.sql:25`, `:110-217`) |

Achtung: Die Kopfzeile «aufgerufen von Prozeduren» ist bei `usp_ORDE_NewOrder` und
`usp_ORDE_CopyQuotationToOrder` leer, obwohl `P/usp_PROJ_InitNewProjectDetailStep.sql:120`
und `:124` sie aufrufen. Vor dem Weglassen der obigen Prozeduren prüft das Baupaket deshalb
nochmals mit einer Volltextsuche (Reg. D-002).

### 2.4 Auftrag und Offerte: gleich und anders

Vergleich der Spalten (Tabellendateien unter `T/`):

| Paar | Nur Offerte | Nur Auftrag |
|---|---|---|
| `tblQuotation` (86) ↔ `tblOrder` (80) | `strOrderNo`, `IsNotAccepted`, `intNotAcceptType`, `strNotAcceptText`, `intOrderSuccessType`, `decWeightKg`, `decWeightLbs`, `dtmPickupDate`, `dtmDeliveryDate`, `dtmPackingDate`, `intNoOfCollis`, `strDuration` | `intOrderNo`, `intProjectID`, `intQuotationID`, `intParentID`, `intReferenceOrderID`, `IsShowInScheduling` |
| `tblQuotationTask` (21) ↔ `tblOrderTask` (43) | – | Disposition (`IsShowInScheduling`, `IsLocked`, `IsTemporaryScheduled`, `IsReadyForScheduling`, `intSchedulingCompDepID`, `intStatusTransfer`, `intCompDepLocID`, `intDispoCompDepLocID`, `IsOpportunitySlip`), Depot-Zeiten, Pause, Versicherung, dritter Text, sieben Textfelder, `intReferenceOrderTaskID` |
| `tblQuotationDetail` (30) ↔ `tblOrderDetail` (36) | – | `decGrossHRPeriod`, `decQtyDelivered`, `intInvoiceID`, `intOrderTyp`, `strRoom`, `intReferenceOrderDID` |
| `tblQuotationAddress` ↔ `tblOrderAddress` | – | `IsOnDeliveryNote`, `intReferenceOrderAddressID` |
| `tblQuotationCarrier` ↔ `tblOrderCarrier` | – | `intReferenceOrderCarrierID` |
| `tblQuotationCalculation` ↔ `tblOrderCalculation` | – | – (gleich) |

Gleich sind damit: Aufbau Kopf → Etappe → Positionen und Adressen, Kopf → Verkehrsträger →
Kalkulation, die sieben mehrsprachigen Kopftexte, Rabattstufen, Pauschal-Modus, Fremdwährung
und die Betragsspalten der Position. Auch die Druckdaten des Auftrags tragen die Namen der
Offerte (`B/clsOrder.cs:586-627`: `tblQuotation`, `tblQuotationTask`, `tblQuotationDetailService` …).

Anders ist: Der Auftrag kennt keine Ablehnung, keine Nachfass-Mail und keine eigene
Kalkulation (nur die mitgenommene). Er hat dafür Bedarf, Ressourcen, Disposition, Liefermenge,
Rechnungsbezug, Status je Etappe und Position, Schadenfälle, Unter- und Referenzaufträge und
die laufende Nummer je Bereich.

Folge für den Bau: Zeilen- und Summenrechnung von Offerte und Auftrag sind formelgleich
(gleiche Spalten; die Umwandlung übernimmt die Beträge der Offerte unverändert,
`P/usp_ORDE_CopyQuotationToOrder.sql:827-846`). Beide Module müssen deshalb gleich rechnen,
sonst ändert die erste Neuberechnung im Auftrag die Beträge der Offerte. Der Rechenkern des
Auftrags (Paket 2) arbeitet nur mit neutralen Eingaben und lässt sich unverändert nach
`Helios.Shared.Domain` verschieben. Entschieden: Zeile, Summe, Fremdwährung und MwSt. rechnet
für Offerte und Auftrag einmal der gemeinsame Rechenkern `Helios.Shared.Domain.Pricing`
(Vertrag 4); Paket 2 baut nur, was allein den Auftrag betrifft (4.13).

---

## 3. Datenmodell für den Nachbau

Alle Entitäten sind mandantengebundene `AuditableEntity` mit `LegacyId` und Versionsmarke
(`xmin`), wie in `docs/masken/_auftrag-maske.md`. Geld `decimal(18,2)`, Mengen und Faktoren
`decimal(10,2)`, Prozent `decimal(10,2)`, Kurs `decimal(18,6)`. Datum ohne Wert ist `null`
(Original: 01.01.1900, `X:76`), Zeit ohne Wert ist `null` (Original: 00:00:00, `M:2508-2528`
laut A13 3.4).

### 3.1 Aggregate

```
OrderEntry (orders.orders)                          Kopf; eigene Versionsmarke
 ├─ OrderCarrier (orders.order_carriers)            Verkehrsträger
 │    └─ OrderCarrierCalculationLine (…_calculation_lines)   nur lesbar
 ├─ OrderClaim (orders.order_claims)                Schadenfall
 │    └─ OrderClaimJournalEntry (orders.order_claim_journal)
 └─ OrderTotals (orders.order_totals)               abgeleitete Summen, 1:1

OrderTask (orders.order_tasks)                      Etappe; eigenes Aggregat, eigene Versionsmarke
 ├─ OrderPosition (orders.order_positions)
 ├─ OrderTaskAddress (orders.order_task_addresses)
 ├─ OrderTaskRequirement (orders.order_task_requirements)
 └─ OrderTaskAssignment (orders.order_task_assignments)

OrderNumberCounter (orders.order_number_counters)   Zähler je Bereichsnummer
```

Begründung der Schnitte: Die Disposition ändert Etappen (Status, Sperre, Ressourcen), während
jemand den Kopf bearbeitet; die Etappe ist deshalb ein eigenes Aggregat mit eigener
Versionsmarke. Zeilen der Unterlisten werden einzeln gespeichert und tragen je eine eigene
Versionsmarke (Reg. A-009). Die abgeleiteten Summen liegen in einer eigenen Zeile, damit das
Speichern einer Position die Versionsmarke des Kopfs nicht ändert.

### 3.2 `OrderEntry` (Kopf)

| Feld | Typ | Pflicht | Herkunft (`tblOrder`) / Bemerkung |
|---|---|---|---|
| `Number` | `int` | ja | `intOrderNo`; siehe 3.10 |
| `DossierId` | `Guid?` | nein¹ | `intProjectID` → Modul Dossier |
| `QuotationId` | `Guid?` | nein | `intQuotationID` → Modul Offerte |
| `ParentOrderId` | `OrderEntryId?` | nein | `intParentID`: Unterauftrag (`P/usp_ORDE_CopyOrder.sql:374`); die Rechnung fasst Unteraufträge zum Hauptauftrag (`P/usp_INVOv2_InitNewInvoice.sql:571`) |
| `SourceOrderId` | `OrderEntryId?` | nein | `intReferenceOrderID`: Auftrag des auftraggebenden Bereichs, siehe 4.11 |
| `DepartmentId`, `BranchId` | `Guid`, `Guid?` | ja, nein | `intCompDepID`, `intCompDepBraID`; nach der Anlage nicht änderbar (`X:1733-1734` gesperrt) |
| `OrderTypeNumber` | `int` | nein | `intOrderTyp`, Liste 1087 |
| `Status` | `int` | ja | `intOrderStatus`, siehe 3.9; nie von Hand (`X:1743` gesperrt) |
| `CustomerId` | `Guid?` | ja² | `intCustomerID` («Debitor») |
| `CustomerAddressId`, `CustomerContactId` | `Guid?` | nein | `intAddrID`, `intAddrDID`; fehlt die Adresse, zeigt das Original jene des Kunden (`P/usp_ORDE_GetOrder.sql:136`) |
| `AccountAddressId`, `AccountContactId` | `Guid?` | nein | `intAcountAddrID`, `intAcountAddrDID`; nicht in der Maske, gelesen von Papieren und Auswertungen (u. a. `usp_ORDE_WORD_InitOrder`, `usp_ORDE_LL_InitOrderDestinationAgentLabel`); ohne Oberfläche aufbewahrt |
| `BookingAgentAddressId`/`…ContactId`, `OriginAgent…`, `DestinationAgent…` | `Guid?` | nein | `intAgentAddrID/DID`, `intOriginAgentAddrID/DID`, `intDestinationAgentAddrID/DID` |
| `Title` | `string(500)` | nein | `strOrderTitle` |
| `OrderDate` | `DateOnly` | ja | `dtmOrderDate`; Stichtag für Preis und Kurs (Reg. C-037) |
| `FirstContactDate`, `SurveyDate` | `DateOnly?` | nein | `dtmFirstContactDate`, `dtmSurveyDate` |
| `IsVisitRequired` | `bool` | ja | `IsVisitRequired`; ohne Haken ist das Besichtigungsdatum gesperrt (`X:1187-1189`) und wird geleert (laut A13 3.2, `M:2359-2365`) |
| `CustomerReference` | `string(100)` | nein | `strCustomerOrderNo1` |
| `ResponsibleUserId`, `ExternalUserId`, `AccountManagerUserId` | `Guid?` | nein | `intOrderUserID` (Sachbearbeiter), `intExternalUserID` (Berater/Vermittler), `intAccountManagerUserID` (Verkäufer) |
| `ResponsiblePerson` | `string(255)` | nein | `strResponsiblePerson`; nicht in der Maske, gedruckt (u. a. `usp_ORDE_LL_InitOrderTask`); ohne Oberfläche aufbewahrt |
| `Contact1`, `Contact2`, `Phone1`, `Phone2`, `Mobile`, `InternalCostCenter`, `Email` | `string` | nein | `strContacPerson1/2`, `strContacTel1/2`, `strContactMobile`, `strContactFax` (beschriftet «Mobile/Int. KST», `X:1882-1884`), `strContactEMail` |
| `ReachableFrom`, `ReachableTo` | `TimeOnly?` | nein | `dtmContactTime1/2` |
| `ContactTypeNumber`, `DeliveryTypeNumber`, `PaymentTermNumber` | `int` | nein | `intContactType` (1226), `intDeliveryType` (1217), `intPaymentType` (1273) |
| `PriceListId` | `Guid?` | nein | `intPriceID`; leer = Standardpreisliste der Firma (`P/usp_ORDE_GetOrder.sql:211`) |
| `CurrencyId` | `Guid?` | nein | `intCurrencyID`; leer = Hauswährung |
| `ExchangeRate` | `decimal(18,6)` | ja | neu, siehe 4.3; Vorgabe 1 |
| `IsFlatRate` | `bool` | ja | `IsFlatRate` |
| `FlatTotal`, `FlatTotalForeign` | `decimal` | ja | `decGrossFlatRate(FC)`, wenn `IsFlatRate = 1` |
| `DiscountPercent`, `Discount2Percent`, `Discount3Percent`, `Discount4Percent` | `decimal` | ja | `decDiscount`, `decDiscount2..4`; Stufen 2–4 ohne Oberfläche |
| `IsCashInvoice` | `bool` | ja | `IsCashInvoice`; in der Maske unsichtbar, gelesen von Rechnung und Auftragsscheinen; ohne Oberfläche aufbewahrt |
| `TextIntroduction`, `TextOurServices`, `TextYourServices`, `TextSpecial`, `TextRemarks`, `TextClosing`, `TextFreight` | formatierter Text | nein | Text-Schlüssel 5, 1, 2, 3, 4, 6, 7 (`P/usp_ORDE_GetOrder.sql:186-205`); siehe 3.12 |
| `InternalNotes` | reiner Text | nein | `strNotes` |
| `ObjectDescription`, `Volume` | `string` | nein | `strValue`, `strVolume` |
| `CleaningCompanyAddressId`, `CleaningStatusNumber` | `Guid?`, `int` | nein | `intCleaningOfferAddrID`, `intCleaningOfferStatus` (1244) |
| `QuotationVersion` | `int` | ja | `intVersion` (aus der Offerte, sonst 1) |
| `Language` | `string(2)`: de, fr, it, en | ja | neu: Sprache der Texte und der Papiere; aus der Offerte, sonst Deutsch (Vertrag 2.7) |

¹ Im Original immer gesetzt. Im Nachbau Pflicht, sobald der Port `IDossierDirectory` verfügbar ist (5.1; Vertrag 2.4).
Die drei Zuständigen heissen zwischen den Modulen `ResponsibleUserId`, `ConsultantUserId` (hier `ExternalUserId`) und `SalesUserId` (hier `AccountManagerUserId`): Datensatz `BusinessResponsibles` (Vertrag 2.1, K-5).
² Pflicht beim Anlegen und Ändern; Altdaten ohne Kunde werden unverändert übernommen.

Nicht übernommene Spalten des Kopfs stehen in 9.1.

### 3.3 `OrderTask` (Etappe)

| Feld | Typ | Pflicht | Herkunft (`tblOrderTask`) |
|---|---|---|---|
| `OrderId` | `OrderEntryId` | ja | `intOrderID` |
| `Number` | `int` | ja | `intTaskNumber`; höchste des Auftrags + 1 (`X:73`) |
| `Status` | `int` | ja | `intStatus`, Vorgabe 15 |
| `Name` | `string(255)` | nein | Text 1 (`P/usp_ORDE_GetOrderTask.sql:80-81`) |
| `IsOption` | `bool` | ja | `IsOption` |
| `DateFrom`, `DateTo` | `DateOnly`, `DateOnly?` | ja, nein | `dtmDateFrom`, `dtmDateTo` |
| `DateTimeText` | `string` | nein | `strDateTimeDesc` |
| `DepotTimeFrom`, `DepotTimeTo`, `CustomerTimeFrom`, `CustomerTimeTo` | `TimeOnly?` | nein | `dtmGrossTimeFrom/To`, `dtmTimeFrom/To` |
| `BreakHours` | `decimal(10,5)` | ja | `decBreak` |
| `InsuranceNumber` | `int` | nein | `intInsurance`, Liste 1545; im Original nur für Firma 2 sichtbar (`X:573-574`) |
| `ShowInScheduling` | `bool` | ja | `IsShowInScheduling`, Vorgabe ja |
| `SchedulingDepartmentId` | `Guid?` | bedingt | `intSchedulingCompDepID`; nur Bereiche mit Kennzeichen Dispositionsbereich (`X:1274`) |
| `IsLocked`, `IsTemporarilyScheduled` | `bool` | ja | `IsLocked`, `IsTemporaryScheduled`; setzt nur die Disposition |
| `IsReturn` | `bool` | ja | `IsReadyForScheduling` («Rücknahme»); ohne Oberfläche, gelesen von Material- und Auftragsscheinen |
| `TransferStatus` | `int` | ja | `intStatusTransfer` (Übertragung an Mobile, laut A06 11.2) |
| `LocationId`, `DispoLocationId` | `Guid?` | nein | `intCompDepLocID`, `intDispoCompDepLocID` (Standorte des Bereichs) |
| `IsOpportunitySlip` | `bool` | ja | `IsOpportunitySlip`; setzt die Disposition |
| `PlannedDate` | `DateOnly?` | nein | `dtmPlannedDate`; ohne Oberfläche (gelesen von `usp_ORDE_WORD_InitOrder`, `usp_WMS_ORDE_SaveOrder`) |
| `Description`, `Freight` | formatierter Text | nein | Text 2, Text 3 (als RTF gebunden: `X:2355`, `X:2334`) |
| `Volume`, `DispoRemarks`, `HeavyItems`, `AuxiliaryMaterial`, `Assembly`, `Packing`, `Instructions` | `string` | nein | `strVolume`, `strRemarks`, `strColis`, `strAuxMaterial`, `strAssemble`, `strPacking`, `strInstruction` |
| `SourceTaskId` | `OrderTaskId?` | nein | `intReferenceOrderTaskID` |

Bereich und Sparte je Etappe (`intCompDepID`, `intCompDepBraID`) werden nicht geführt; sie
sind die des Auftrags (`X:80-81`).

### 3.4 `OrderPosition`

| Feld | Typ | Pflicht | Herkunft (`tblOrderDetail`) |
|---|---|---|---|
| `OrderId`, `TaskId` | Ids | ja | `intOrderID`, `intOrderTaskID` |
| `Sequence` | `int` | ja | neu: Reihenfolge der Erfassung (Original sortiert nach Schlüssel, `P/usp_ORDE_GetOrderDetail.sql:179`) |
| `ItemId` | `Guid` | ja | `intItemID` |
| `ItemName` | `string(500)` | ja | Momentaufnahme der Artikelbezeichnung; Original liest sie bei jedem Laden (`P/usp_ORDE_GetOrderDetail.sql:70`) |
| `GroupTypeNumber` | `int` | ja | Momentaufnahme von `tblItemGroup.intType` |
| `IsWarehouseRent`, `IsDiscountAllowed`, `IsFlatPrice` | `bool` | ja | Momentaufnahmen von `tblItemGroup.IsWarehouseRent`, `tblItem.IsDiscountAllowed`, `tblItem.IsCalculateFlat` (`P/usp_ORDE_GetOrderDetail.sql:114-115`) |
| `Quantity` | `decimal` | ja | `decQty`, Vorgabe 1 |
| `Factor` | `decimal` | ja | `decHRPeriod` (Stunden bzw. Periode) |
| `GrossFactor` | `decimal` | ja | `decGrossHRPeriod`; ohne Oberfläche (gelesen von Druck, Mobile, WMS) |
| `DeliveredQuantity` | `decimal` | ja | `decQtyDelivered`; schreibt das Lager |
| `UnitPrice`, `UnitPriceForeign` | `decimal` | ja | `decPrice`, `decPriceFC` |
| `DiscountPercent` | `decimal` | ja | `decDiscount` |
| `NetAmount`, `Discount1Amount`…`Discount4Amount`, `TotalAmount` | `decimal` | ja | `decNetAmount`, `decDiscAmount`, `decDiscAmount2..4`, `decGrossAmount` |
| dieselben mit `…Foreign` | `decimal` | ja | `…FC`-Spalten |
| `Status` | `int` | ja | `intStatus`, Vorgabe 15 (`T/tblOrderDetail.sql`, DEFAULT 15) |
| `InvoiceId` | `Guid?` | nein | `intInvoiceID` (0 = keine) |
| `OrderTypeNumber`, `Room` | `int`, `string` | nein | `intOrderTyp`, `strRoom`; ohne Oberfläche (geschrieben von Mietkonto, WMS, Mobile) |
| `SourcePositionId` | `OrderPositionId?` | nein | `intReferenceOrderDID` |
| `VatCodeId` | `Guid?` | nein | neu: Momentaufnahme des Inland-MwSt.-Codes des Artikels; der Rechenkern bildet daraus beim Druck die MwSt. (4.6; Vertrag 4.4). Bei der Umwandlung aus der Offerte übernommen |

Die Momentaufnahmen sind nötig, weil das Modul Auftrag die Tabellen des Artikels nicht lesen
darf und der Server ohne sie nicht rechnen kann (Abweichung N-07).

### 3.5 Adresse, Bedarf, Zuteilung

**`OrderTaskAddress`** (`tblOrderAddress`): `TaskId`, `SortOrder` (`intSort`, Anzahl + 1,
`X:202`), `Kind` (`intType`, Liste 1106: 1 Ladeadresse, 2 Abladeadresse, 0 offen),
`Company`, `Name`, `FirstName`, `Street`, `AddressLine2`, `Zip`, `City`, `CountryId`
(`Guid?`), `Phone1`, `Phone2`, `Mobile`, `Floor`, `Distance`, `Elevator`, `Remarks`,
`PrintOnMaterialSlip` (`IsOnDeliveryNote`), `SourceAddressId`
(`intReferenceOrderAddressID`). Die Adresse ist eine Abschrift ohne Verweis auf den
Adressstamm (`M:2454-2506`).

**`OrderTaskRequirement`** (`tblOrderTaskFunctionLicense`): `TaskId`, `FunctionId` (`Guid?`,
im Original nur aktive Funktionen der Art 2, `X:1278`), `LicenseTypeNumber` (`int`, Liste
1047), `Quantity`. Mindestens Funktion oder Bewilligung ist gesetzt (Annahme). Die Spalte
`intStatus` liest ausser der eigenen Leseprozedur niemand
(`P/usp_ORDE_GetOrderTaskFunctionLicense.sql:64`; Suche über `P/`): sie entfällt.

**`OrderTaskAssignment`** (`tblOrderTaskResource`):

| Feld | Typ | Herkunft |
|---|---|---|
| `TaskId` | Id | `intOrderTaskID` |
| `ResourceKind` | `int`: 1 Mitarbeiter, 2 Fahrzeug, 3 Agenturmitarbeiter, 4 Agenturfahrzeug | aus `intResourceType` und `intResourceID`, siehe unten |
| `ResourceId` | `Guid` | Verweis in das Modul Mitarbeiter (je nach Art) |
| `FunctionId` | `Guid?` | `intFunctionID` |
| `DateFrom`, `DateTo` | `DateOnly` | `dtmDateFrom`, `dtmDateTo`; `DateTo` nie vor `DateFrom` (`TR/utr_ORDE_UpdOrderTaskResource.sql:18-28`) |
| `DepotTimeFrom/To`, `CustomerTimeFrom/To` | `TimeOnly?` | `dtmGrossTimeFrom/To`, `dtmTimeFrom/To` |
| `IsWish`, `IsLeader`, `IsBroken` | `bool` | `IsWish`, `IsLeader`, `IsBroken` (laut A11 2.3 als «benachrichtigt» zweckentfremdet) |
| `ScheduleState` | `int` | `IsScheduled` (0 nein, 1 disponiert, ≥ 2 vor Löschen geschützt, laut A06 11.2) |
| `SmsStatus`, `SmsRemarks`, `Mobile` | `int`, `string`, `string` | `intStatusSMS`, `strSMSremarks`, `strMobile` |
| `LocationId` | `Guid?` | `intCompDepLocID` |
| `AlternateAssignmentId` | Id? | `intTaskResourceAltID` |
| `AgencyOrderId` | `Guid?` | `intOrderTaskResourceGroupID` → Maske «Agentur Bestellung» |

Zuordnung der alten Schlüssel: Agentur-Ressourcen stehen in derselben Spalte wie eigene, mit
`intResourceID = intTempResourceID + 100000`
(`P/usp_ORDE_GetTempResourceForTempGroup.sql:78`, `P/usp_ORDE_LL_InitOrderTaskAll.sql:447`,
`:455`, `:482`). `intResourceType` 1 und `intResourceID` < 100'000 → Mitarbeiter; 1 und
> 100'000 → Agenturmitarbeiter mit altem Schlüssel `intResourceID − 100000`; 2 entsprechend
Fahrzeug bzw. Agenturfahrzeug. Der Wert genau 100'000 fällt im Original in keinen der beiden
Fälle; die Übernahme meldet solche Zeilen.

### 3.6 Verkehrsträger, Kalkulation, Schadenfall

**`OrderCarrier`** (`tblOrderCarrier`, `T/tblOrderCarrier.sql`): `SortOrder`,
`CarrierTypeNumber` (Liste 1240), `ShippingAddressId`/`ShippingContactId` (Reederei, Adresse
mit Kennzeichen Reederei, `X:1283`), `Duration`, `VolumeM3`, `VolumeCuft`, `WeightKg`,
`WeightLbs`, `WeightCuft`, `PieceCount`, `PickupDate`, `DeliveryDate`, `PackingDate`,
`Airline`, `ShipName`, `Awb`, `BillOfLadingNo`, `SealNo`, `ContainerNo`, `EtsDate`,
`EtsCity`, `EtaDate`, `EtaCity`, `ChargeableWeightText`, `MotorVehicleText` (alt
`strPortOfDeparture`, `strPortOfArrival`; in der Maske «Chargeable weight(lbs)» und
«Motor-Fahrzeug», `X:2724`, `X:2726`; Namen wie in der Offerte, Vertrag 2.9), `LiftvanCount`,
`SkyboxCount`, dazu die aus der Offerte mitgenommenen, in der Maske gesperrten Werte
`Description`, `CurrencyId`, `AmountForeign`, `Amount`, `ProfitPercent`, `ProfitAmount`,
`SellPrice`, `SellAmount`, `VatCodeId`, `ActualQuantity`, `ActualAmount`, `IsPrint`,
`IsActive`, `IsApproved` (`X:2795-2812`), `SourceCarrierId`.

**`OrderCarrierCalculationLine`** (`tblOrderCalculation`; Feldnamen wie `OfferCalculationLine` im
Entwurf der Offerte 3.5, Vertrag 2.7): alle Spalten von
`T/tblOrderCalculation.sql` als nur lesbare Abschrift; `TemplateLineId` (`Guid?`) statt
`intCalculationDID` (Reg. A-039).

**`OrderClaim`** (`tblOrderClaim`): `InsuranceReferenceNo`, `ClaimTypeNumber` (1335),
`OriginatorNumber` (1338), `InsuranceTypeNumber` (1428), `FranchiseTypeNumber` (1431),
`CoverageTypeNumber` (1435), `ClaimDate`, `InsuranceSum`, `ClaimAmount`, `Compensation`,
`PaymentDate`, `ClaimPayment`, `StatusDate`, `StatusNumber` (1342), `Description` (reiner
Text). **`OrderClaimJournalEntry`**: `StatusDate`, `StatusNumber`, `PaymentDate`,
`ClaimPayment`; entsteht nach Regel R-40.

### 3.7 Summen und Zähler

**`OrderTotals`** (Schlüssel `OrderId`): `NetAmount`, `Discount1Amount`…`Discount4Amount`,
`DiscountAmount` (Summe der vier), `TotalAmount`, alle auch `…Foreign`, `CalculatedAt`. Bei
`IsFlatRate` gilt für Abnehmer `FlatTotal` statt `TotalAmount` (4.4). Herkunft:
`decNetFlatRate`, `decDiscAmount`, `decGrossFlatRate` und die `FC`-Spalten von `tblOrder`,
wenn `IsFlatRate = 0`.

**`OrderNumberCounter`**: `TenantId`, `DepartmentNumber`, `LastNumber`; eindeutig je Mandant
und Bereichsnummer.

### 3.8 Eindeutige Regeln und Indizes

- `orders`: `(tenant_id, number)` eindeutig unter nicht gelöschten Zeilen; `(tenant_id,
  legacy_id)` eindeutig; Indizes auf `dossier_id`, `customer_id`, `quotation_id`,
  `(tenant_id, department_id, order_date)`.
- `order_tasks`: `(order_id, number)` eindeutig unter nicht gelöschten; Indizes auf
  `(tenant_id, date_from)` und `(scheduling_department_id, date_from)` für die Disposition.
- `order_positions`: Indizes auf `task_id`, `order_id`, `invoice_id`.
- `order_task_assignments`: Indizes auf `task_id` und `(resource_kind, resource_id,
  date_from)` für die Verfügbarkeit.
- Jede Tabelle: `(tenant_id, legacy_id)` eindeutig. Gelöscht wird weich.

### 3.9 Statusmodell

Die Zahlenwerte bleiben, weil Listen, Papiere und Schnittstellen auf Bereiche vergleichen
(z. B. «neu zu drucken» = genau 25, laut A06 11.1). Drei Felder werden getrennt geführt:
Kopf, Etappe, Position.

| Wert | Bedeutung (Liste 1092, TM) | Wo | Wer setzt ihn | Fundstelle |
|---|---|---|---|---|
| 15 | Auftrag erfasst | Kopf, Etappe, Position | Anlage, Übernahme, Kopie | `P/usp_ORDE_NewOrder.sql:241`, `:499`; `P/usp_ORDE_CopyQuotationToOrder.sql:400`, `:639`, `:847`; `P/usp_ORDE_CopyOrder.sql:376`, `:487`, `:625` |
| 15 | zurückgesetzt | Kopf, Etappe | Disposition (nicht mehr gesperrt) | `P/usp_ORDE_SaveScheduling.sql:556` (Kopf); Etappe laut A06 3.1 |
| 20 | bereitgestellt bzw. Rüstschein gedruckt | Etappe bzw. Position | «Materialschein bearbeiten»; Druck des Rüstscheins | laut A06 3.6, 4.5 |
| 21 | Lagerausgang gebucht | Position, Etappe | Lager | laut A06 11.1 |
| 22 | Lieferschein gedruckt | Position, Etappe | Druck «Materialschein drucken» | laut A06 4.5 |
| 25 | disponiert | Etappe, Kopf | Disposition; «Disponieren» in der Maske (nur Etappe) | `P/usp_ORDE_SaveOrderScheduling.sql:157-166`; `P/usp_ORDE_SaveScheduling.sql:549` |
| 26 | Auftragsschein gedruckt | Etappe | Druck «Auftragsscheine drucken» | laut A06 4.5 |
| 30 | rückgemeldet | Kopf, Etappe, Position | Rückmeldung; Löschen einer Rechnung; Position eines Referenzauftrags der Arten Verkauf und Miete | `P/usp_ORDE_SavePostOrder.sql:503`; `P/usp_INVO_DeleteInvoice.sql:103`; `P/usp_ORDE_CopyOrder.sql:659-668` |
| 35, 45 | Rechnung erfasst, transferiert | Kopf, Position | Rechnung | `P/usp_INVO_SaveInvoice.sql:953` |
| 99 | als fakturiert markiert | Position | Dossier «als fakturiert markieren» | laut A06 11.1 |

Die Werte 14 und 21 («Auftrag bestätigt») der Liste 1092 setzt im Kopf keine Prozedur mit
festem Wert (Suche nach `intOrderStatus =` über `P/` und `TR/`); 35, 40 und 45 kommen als
Status der Rechnung über eine Variable (`P/usp_INVO_SaveInvoice.sql:953`).

Regeln im Nachbau (Domäne, `OrderStatusRules`):

- `RaiseTo(n)`: der Status steigt nie durch Anheben (`neu = max(alt, n)`), wie
  `P/usp_ORDE_SaveOrderScheduling.sql:158`.
- Ausdrückliche Rücksetzungen sind eigene Methoden: `ResetToCaptured()` (Disposition hebt die
  Sperre auf), `ResetToReported()` (Rechnung gelöscht).
- Eine Etappe ist **bearbeitbar** bei 15 ≤ Status ≤ 24 (`X:1193-1198`); das gilt auch für ihre
  Positionen, Adressen, Bedarfe und Zuteilungen (dieselbe Bedingung sperrt deren Leisten und
  Listen). Ab 25 ist sie **nicht löschbar** (`M:574-584`).
- Der Kopf ist statusunabhängig bearbeitbar; gesperrt wird er nur nach R-33 und R-34.

### 3.10 Nummernvergabe

Original (`P/usp_ORDE_NO_GetOrderNo.sql:33-45`): Zähler `xst_AutoId` mit dem Schlüssel
`ORDER_NO_<Nummer des Bereichs>` (nicht das Kürzel; `intDepNumber`, höchstens drei Zeichen);
liegt der Zählerstand unter `Bereichsnummer × 100'000`, ist die Auftragsnummer
`Bereichsnummer × 100'000 + Zählerstand`, sonst der Zählerstand selbst. Bereiche mit gleicher
Nummer teilen den Zähler. Aufrufer: `usp_ORDE_NewOrder`, `usp_ORDE_CopyQuotationToOrder`,
`usp_ORDE_CopyOrder`, `usp_WMS_ORDE_SaveOrder`.

Nachbau: `IOrderNumberAllocator.NextAsync(int departmentNumber, CancellationToken)` nach dem
Muster `AgencyResourceNumberAllocator` (eine Anweisung, die den Zähler sperrt und erhöht).
Neue Nummer = das Grössere aus «Zähler + 1» und «höchste vorhandene Nummer im Block + 1»,
mindestens `Bereichsnummer × 100'000 + 1`. Der Block eines Bereichs ist
`[Nummer × 100'000 + 1, (Nummer + 1) × 100'000 − 1]`. Ist er erschöpft, lehnt der Server mit
Meldung ab, statt wie das Original in den Block des nächsten Bereichs zu laufen (vermutet,
F-11). Die Nummer wird bei der Anlage vergeben und ist danach fest. Die reine Regel steht
als `OrderNumbering` im Rechenkern.

### 3.11 Verweise über Modulgrenzen (nur Ids)

| Feld | Zielmodul |
|---|---|
| `DossierId` | Dossier (`Helios.Modules.Project`) |
| `QuotationId`, `TemplateLineId` | Offerte |
| `CustomerId` | Kunde |
| alle `…AddressId`, `…ContactId`, `CountryId` | Adresse |
| `DepartmentId`, `BranchId`, `SchedulingDepartmentId`, `LocationId`, `…UserId`, Typnummern | SystemAdmin |
| `ItemId`, `PriceListId` | Artikel |
| `CurrencyId`, `VatCodeId` | Finanzen |
| `FunctionId`, `ResourceId` | Mitarbeiter (Funktion, Mitarbeiter, Fahrzeug, Agentur-Ressourcen) |
| `InvoiceId` | Rechnung |
| `AgencyOrderId` | Maske «Agentur Bestellung» |

### 3.12 Texte

Das Original führt die sieben Kopftexte und drei Etappentexte je Sprache in `tblTextDetail`
und zeigt sie in der Arbeitssprache des Benutzers (`P/usp_ORDE_GetOrder.sql:186-205`,
`P/usp_ORDE_GetOrderTask.sql:80-87`); sie sind formatiert (RTF, `X:2442-2463`). Der Nachbau
führt je Text **einen** Wert (Reg. C-010: nur Deutsch als Arbeitssprache).

- Die sieben Kopftexte und die Beschreibung der Etappe stammen aus der Offerte und aus
  Textblöcken und erscheinen auf den Dokumenten: Sie sind **formatierter Text** nach
  `docs/druck/formatierte-texte.md`, ebenso das Transportgut der Etappe. So gehen Texte der
  Offerte ohne Verlust über; der Entwurf der Offerte (`offerte-entwurf.md`, Stand 25.11.2026)
  führt dieselben Felder formatiert. Das erweitert den Geltungsbereich von Reg. C-018 um
  den Auftrag (Annahme).
- `InternalNotes`, die Bemerkung der Etappenadresse und die Beschreibung des Schadenfalls
  sind **reiner Text**; die Übernahme meldet die betroffenen alten Nummern.

---

## 4. Regeln und Rechnungen

Die Abschnitte 4.1 bis 4.4 und 4.6 setzt der gemeinsame Rechenkern `Helios.Shared.Domain.Pricing`
um (Vertrag 4; Formeln RK-1 bis RK-13, Testfälle T-01 bis T-30). Sie beschreiben ihn hier aus Sicht
des Auftrags; bei Abweichung gilt der Vertrag. Geändert gegenüber der ersten Fassung: Jeder
Zeilenwert wird auf zwei Stellen gerundet, und Summen sind Summen der gerundeten Zeilenwerte
(R-04, R-06, R-10).

### 4.1 Zeilenrechnung

Eingaben je Position: Menge `q`, Faktor `h`, Preis `p`, Fremdwährungspreis `pf`,
Zeilenrabatt `d`, Art `G`, Kennzeichen `E` (rabattfähig), `F` (Pauschalpreis). Vom Kopf:
Gesamtrabatt `D1`, Stufen `D2`, `D3`, `D4`.

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-01 | Faktor zählt nur bei Dienstleistung und Miete und nur ohne Pauschalpreis: `f = (G ∈ {2, 3} und nicht F) ? h : 1` | `M:1539-1553` |
| R-02 | `Netto = q × f × p`; `NettoFW = q × f × pf` | `M:1539-1553` |
| R-03 | Wirksamer Rabatt Stufe 1: `d' = 0`, wenn nicht `E`; sonst `D1`, wenn `D1 ≠ 0` (jede Art, auch Gebühren); sonst bei Gebühren (`G = 4`) 0; sonst `d`. Dieselbe Tabelle wie im Entwurf der Offerte (dort 4.2) | `M:1249-1263` (zuletzt schreibende Routine), `M:1496-1514`; siehe F-05 |
| R-04 | `R1 = Netto × d' / 100`; `R2 = (Netto − R1) × D2 / 100`, wenn `D2 > 0`; `R3 = (Netto − R1 − R2) × D3 / 100`, wenn `D3 > 0`; `R4` entsprechend; jede Stufe wird auf zwei Stellen gerundet und von den gerundeten Werten weitergerechnet (Vertrag RK-5). Stufen 2–4 wirken auf jede Zeile | `M:1554-1573` |
| R-05 | `Gesamt = Netto − R1 − R2 − R3 − R4`; dasselbe mit den FW-Werten | `M:1574-1575` |
| R-06 | Gespeichert werden `Netto`, `R1`…`R4`, `Gesamt` und die FW-Werte, je kaufmännisch auf zwei Stellen gerundet. Die Zeile wird **nicht** auf 5 Rappen gerundet | berichtigt, siehe F-01 |
| R-07 | Ein Gesamtrabatt ≠ 0 wird als Zeilenrabatt in jede rabattfähige Zeile geschrieben; wird er auf 0 geändert, werden die Zeilenrabatte dieser Zeilen 0 | `M:1249-1255`, `M:1500-1503` |
| R-08 | «berechnen»: setzt den eingegebenen Rabatt in alle Zeilen der gezeigten Art (nicht Gebühren); ist der Gesamtrabatt ≠ 0, gewinnt dieser | laut A13 3.2 (`M:2253-2271`) |
| R-09 | Neue Zeile aus der Auswahl: Menge 1; bei Dienstleistung Faktor = Dauer des Depot-Fensters in Stunden (`(Stunden × 60 + Minuten) / 60`), 0 ohne Zeit oder wenn bis ≤ von | laut A13 3.3 und 3.4 (`M:2308-2335`) |

### 4.2 Auftragssumme (nicht pauschal)

Summiert wird über **alle** Positionen **aller** Etappen des Auftrags, auch der Etappen mit
«Optionen» (`M:1232-1243`; siehe Frage 2).

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-10 | `Netto = Σ Netto(Zeile)`; `Rabatt k = Σ Rk(Zeile)` für k = 1…4, als Summe der auf zwei Stellen gerundeten Zeilenwerte (Vertrag RK-8; das Original summiert in der Maske ungerundet und speichert gerundet) | `M:1244-1316`, `M:1346-1373` |
| R-11 | `Gesamt = Netto − Rabatt 1 − Rabatt 2 − Rabatt 3 − Rabatt 4`, kaufmännisch auf zwei Stellen; ist die Hauswährung CHF, danach kaufmännisch auf 5 Rappen | `M:1374-1379`; Rundungsart berichtigt, siehe F-02 |
| R-12 | Die FW-Summen werden gleich gebildet, aber nie auf 5 Rappen gerundet | `M:1374-1379` |
| R-13 | `DiscountAmount` = Summe der vier Stufen | berichtigt, siehe F-04 |
| R-14 | Gibt es keine Position, sind alle Summen 0 | berichtigt: das Original lässt den letzten Stand stehen (`M:1321`, `M:1384`) |

Die Stufen 2–4 auf Auftragsebene (`M:1359-1373`) ergeben dasselbe wie die Summe der
Zeilenwerte (die Formel ist linear); gerechnet wird deshalb nur einmal, je Zeile.

### 4.3 Fremdwährung

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-15 | Kurs `k` = Kurs der Auftragswährung am Auftragsdatum aus der Maske «Währung» (Periode mit ab ≤ Stichtag **und** bis ≥ Stichtag). Er wird am Kopf gespeichert (`ExchangeRate`) und gilt, bis Währung oder Auftragsdatum ändern oder der Benutzer «Kurs aktualisieren» wählt. Ohne gültige Periode gilt 1 (Reg. A-047); die Summenabfrage meldet das. Gelesen wird über `GetExchangeRate` (Vertrag 5, VA-2); bei der Umwandlung übernimmt der Auftrag den Kurs der Offerte (Vertrag 2.7) | Original liest den heutigen Kurs aus der Währungsliste (`M:1793-1796`); Abweichung N-05; Reg. A-005 |
| R-16 | `pf = p / k`, kaufmännisch auf zwei Stellen | `M:1486-1490`; `decompiled/XS2/XS2/Utility/FinanceUtil.cs:12-27` |
| R-17 | Gibt der Benutzer `pf` ein: `p = pf × k`, auf zwei Stellen | `M:1491-1495` |
| R-18 | FW-Beträge der Zeile entstehen aus `pf` (R-02), nicht aus dem Betrag geteilt durch den Kurs | `M:1542`, `M:1547` |
| R-19 | Wechsel der Währung oder des Kurses: `pf` und alle Beträge aller Positionen werden nach R-01 bis R-06 neu gerechnet | berichtigt, siehe F-03 |
| R-20 | Fremdwährungsfelder und der Umschalter «Fremdwährung» der Positionslisten erscheinen nur mit gewählter Währung | `M:1780-1782`, `M:1805` |

### 4.4 Pauschal-Modus (`IsFlatRate`)

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-21 | Der Benutzer gibt den Gesamtbetrag ein (`FlatTotal`); Netto- und Rabattbetrag des Kopfs sind 0 und gesperrt; die Positionen werden weiter nach 4.1 gerechnet | laut A13 3.3 (`M:2163-2187`) |
| R-22 | Eingabe in Hauswährung: `FlatTotalForeign = FlatTotal / k`, zwei Stellen | laut A13 3.3 (`M:2612-2628`) |
| R-23 | Eingabe in Fremdwährung: `FlatTotal = FlatTotalForeign × k`, zwei Stellen, bei Hauswährung CHF auf 5 Rappen | laut A13 3.3 (`M:2630-2644`) |
| R-24 | Der Gesamtrabatt wirkt im Pauschal-Modus nicht auf den Gesamtbetrag (im Original rechnet die Routine ihn, schreibt aber nichts zurück: `M:1331-1343`, `M:1384`) | Annahme: bleibt so |

### 4.5 Preis einer Position

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-25 | Der Preisvorschlag kommt aus der Preisfindung des Moduls Artikel (`PriceFinder`): Preisliste des Auftrags, sonst Standardpreisliste der Firma; Stichtag = Auftragsdatum | Original: `usp_ITEM_GetItemList` mit `@intPriceID` des Auftrags (`X:735-802`); Regeln in `src/Modules/Helios.Modules.Item/Helios.Modules.Item.Domain/Prices/PriceFinder.cs:144-181`; Reg. A-046, C-037 |
| R-26 | Der Preis ist danach frei änderbar (Spalte «Preis» ist nicht gesperrt, z. B. `X:2040`); ein Preis 0 ist zulässig | `X:2035-2105` |
| R-27 | Überall, wo der Server selbst einen Preis einsetzt (Kopie in einen anderen Bereich, Lager legt eine Position an), gilt dieselbe Preisfindung | Reg. A-048; ersetzt die Stellen in F-06 |
| R-28 | Beim Wechsel der Preisliste bleiben vorhandene Preise unverändert; neu gewählte Artikel erhalten Preise der neuen Liste | Original lädt die Artikelliste je Auswahl neu (`X:735-802`); keine Neuberechnung im Context gefunden |
| R-29 | Mengenbegrenzung Verkauf auf den Bestand | zurückgestellt bis zum Modul Lager (im Original nur mit sichtbarer Bestandsspalte, `M:1474-1481`) |

### 4.6 MwSt.

Der Auftrag speichert keine MwSt.: `T/tblOrder.sql` und `T/tblOrderDetail.sql` haben weder
Code, Satz noch Betrag. MwSt. tragen nur die mitgenommenen Kalkulationszeilen (`intVATID`,
`decVATAmount`, `T/tblOrderCalculation.sql`). Für die Dokumente rechnet die Druckprozedur
die MwSt. zur Laufzeit aus dem MwSt.-Code des Artikels
(`P/usp_ORDE_WORD_InitOrder.sql:1299-1300`) und rundet Summen auf 5 Rappen (`:1497`).
Nachbau: gleich. Alle Beträge des Auftrags sind ohne MwSt.; der Zusammenzug mit MwSt.
entsteht beim Druck (5.9) über `VatCalculator` des Rechenkerns (Vertrag RK-12) mit dem `VatCodeId`
der Position und den am Auftragsdatum gültigen Sätzen (`ListVatRatesOn`); gespeichert wird er nicht.

### 4.7 Zeiten und Datum

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-30 | Vier Zeiten im 15-Minuten-Raster; Reihenfolge Depot von ≤ Kunde von ≤ Kunde bis ≤ Depot bis; eine Eingabe ausserhalb wird auf die nächste Grenze gesetzt | `X:356`, `X:1223`; Wirkung laut A13 3.4 |
| R-31 | «Depot» einschalten setzt alle vier Zeiten auf die Vorgabe 06:30 und 18:00 (einstellbar, `Helios:Order:DefaultStartTime`/`DefaultStopTime`); ausschalten leert alle vier | `X:1548`; laut A13 3.4 |
| R-32 | Neue Etappe: Datum von = heute, Datum bis leer, «In Disposition anzeigen» ja, Status 15, nächste Nummer | `X:66-83` |

### 4.8 Pflichten und Sperren (alle auf dem Server)

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-33 | Dossier gesperrt, das heisst nicht aktiv oder Abschlussdatum vor heute (Zustand über `IDossierDirectory`: `IsActive`, `IsOpen`, `ClosingDate`; eine Abschlussart kennt der Nachbau nicht, Vertrag 2.9): keine neue Etappe, kein Kopieren, keine Serie, kein Löschen, kein Speichern. Ein Etappendatum nach dem Abschlussdatum wird abgelehnt (Original: Meldung und Zurücksetzen auf das Abschlussdatum, `M:735-753`) | `M:589-611` (Original: nur bei Abschlusstyp 3, Liste 1540, TM) |
| R-34 | Kunde gesperrt (`IsBalanceDueOverruled`, im Nachbau `IsBlocked`): dieselben Sperren | `M:613-637` |
| R-35 | Etappe mit «In Disposition anzeigen»: mindestens ein Bedarf und ein Dispositionsbereich; sonst Ablehnung mit Meldung | `M:964-1024` |
| R-36 | Etappe mit Status < 15 oder > 24: Etappe und ihre Unterlisten sind gesperrt; der Server lehnt Änderungen mit Meldung ab (das Original verwirft sie stillschweigend, `M:1060-1070`) | `X:1193-1198` |
| R-37 | Etappe ab Status 25 ist nicht löschbar | `M:574-584` |
| R-38 | Auftrag löschen nur, wenn alle Etappen Status < 17 haben | `P/usp_ORDE_DeleteOrder.sql:35` |
| R-39 | Der Debitor ist gesperrt, sobald der Auftrag offene Güter im Mietkonto hat | `X:1199-1201`; `P/usp_ORDE_InitGetOrder.sql:332-344`; zurückgestellt bis zum Mietkonto |
| R-40 | Schadenfall: Ändern sich Auszahlungsdatum, Auszahlung, Statusdatum oder Status gegenüber dem letzten Journaleintrag und ist ein Statusdatum gesetzt, entsteht ein Journaleintrag | `TR/utr_ORDE_UpdOrderClaim.sql:74-81` |
| R-41 | Zuteilung: `DateTo` vor `DateFrom` wird auf `DateFrom` gesetzt; gespeichert wird nur das Datum | `TR/utr_ORDE_UpdOrderTaskResource.sql:18-28` |
| R-42 | Ändert das Datum einer Etappe, wandern ihre noch nicht disponierten Zuteilungen mit | Annahme; im Original ist das Datum Teil der Beziehung (`X:1615`) |

### 4.9 Serienkopie

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-43 | Ohne Intervall (leer oder 0), bei Start ≥ Ende oder ohne gewählten Wochentag im Bereich nach dem Start entsteht nichts | `M:797-800`, `M:852`, `M:918-939` |
| R-44 | Wöchentlich: je gewähltem Wochentag das erste Vorkommen ab Start (der Start zählt), dann alle n Wochen, solange ≤ Ende | `M:854-881` |
| R-45 | Monatlich: für jeden Tag nach dem Start bis Ende, der auf einen gewählten Wochentag fällt, der n-te dieser Wochentage seines Monats; Doppelte entfallen; nur Daten ab diesem Tag **und bis zum Ende** | `M:882-901`; die Grenze «bis Ende» ist berichtigt, siehe F-09 |
| R-46 | Je Datum entsteht eine Abschrift der Etappe mit Positionen, Adressen, Bedarf und Zuteilungen; Datum von = bis = Datum; Status 15 | laut A13 3.6 (`decompiled/XS2.Controller/XS2/Controller/Forms/xsController.cs:5694-5856`) |
| R-47 | «sofort disponieren»: jede Abschrift durchläuft «Disponieren» (5.6) mit denselben Prüfungen | Original setzt Status 25 direkt im Client; ob solche Zeilen das Speichern überstehen, ist laut A13 3.7 offen |

### 4.10 Frachteinheiten (Verkehrsträger)

`cu.ft. = m³ / 0.0283`; `m³ = cu.ft. × 0.0283`; `Gewicht (cu.ft.) = cu.ft. × 6.5`;
`lbs = kg / 0.4536`; `kg = lbs × 0.4536`; Gewichte auf ganze Zahlen, m³ auf eine Stelle
(laut A13 3.9, `M:2668-2960`; Formate `X:2669-2677`). Die Rundung von m³ auf ganze Zahlen
bei Eingabe von cu.ft. (laut A13: `M:2754`) wird nicht übernommen. Gerechnet wird in der
Oberfläche mit der gemeinsamen Funktion `web/src/lib/freightUnits.ts`, die auch die Offerte
benutzt (Vertrag 5, V-07); der Server rechnet nicht nach, `FreightUnits` in Paket 2 entfällt.

### 4.11 Was die Trigger tun, und wie der Nachbau es löst

`utr_ORDE_UpdOrderDetail` und `utr_ORDE_UpdOrderTask` rechnen **nicht** den Auftrag, den der
Benutzer bearbeitet. Sie führen einen **Referenzauftrag** nach: Kopiert das Dossier einen
Auftrag in einen anderen Bereich, entsteht dort ein neues Dossier «generiert duch Auftrag
kopieren» mit dem auftraggebenden Bereich als Kunden und ein Auftrag, der über
`intReferenceOrderID` auf das Original zeigt (`P/usp_ORDE_CopyOrder.sql:111-124`,
`:183-224`, `:373`).

| Trigger | Wirkung | Fundstelle |
|---|---|---|
| beide | laufen nur, wenn ein Auftrag mit `intReferenceOrderID = dieser Auftrag` existiert; lassen sich je Benutzer über `xst_TriggerExecution` abschalten | `TR/utr_ORDE_UpdOrderDetail.sql:60-86`; `TR/utr_ORDE_UpdOrderTask.sql:51-114` |
| `utr_ORDE_UpdOrderTask` | Etappe gelöscht → Etappe, Adressen, Positionen, Bedarf, Ressourcen und Texte im Referenzauftrag als gelöscht markiert | `TR/utr_ORDE_UpdOrderTask.sql:149-221` |
| | sonst: Texte kopieren; fehlende Etappe im Referenzauftrag anlegen (Status 15, Dispositionsbereich 0) oder vorhandene nachführen (Datum, Zeiten, Texte, Kennzeichen; Dispositionsbereich 0, Übertragungsstatus 0) | `:227-386` |
| | fehlende Positionen, Adressen und Bedarfe im Referenzauftrag anlegen | `:397-640` |
| `utr_ORDE_UpdOrderDetail` | fehlende Position im Referenzauftrag anlegen, sonst Artikel, Faktoren, Menge, Liefermenge, Status und Löschkennzeichen nachführen (Preise und Beträge nicht) | `TR/utr_ORDE_UpdOrderDetail.sql:158-307` |
| beide, neue Position | Preis aus `tblItemPriceDetail` mit `intPriceID` = Preisliste des Referenzauftrags; FW-Preis = Preis / Kurs, Kursperiode mit «ab ≤ heute **oder** bis ≥ heute»; Rabatte 0; Netto = Faktor × Menge × Preis für Gruppentyp 2 und 3, sonst Menge × Preis, beides nur wenn die Gruppe keine Lagermiete ist; Gesamt = Netto; Status 15, bei Verkauf und Miete 30 | `TR/utr_ORDE_UpdOrderDetail.sql:174-234`; `TR/utr_ORDE_UpdOrderTask.sql:431-490` |
| `utr_ORDE_UpdOrder` | Kopffelder und Texte in den Referenzauftrag nachführen | `TR/utr_ORDE_UpdOrder.sql:48-117` |

Vermutet fehlerhaft: Die Trigger lesen je Anweisung nur **eine** Zeile aus `inserted`
(`SELECT @x = … FROM inserted`); bei Änderungen mehrerer Zeilen in einer Anweisung wird nur
eine nachgeführt. Preis und Kurs der neuen Position: siehe F-06 und F-07.

Nachbau ohne Trigger: Die Nachführung ist eine Regel der Domäne, `ReferenceOrderSync`, die
nach jedem Befehl an Etappe, Position, Adresse oder Bedarf im selben Speichervorgang den
Auftrag mit `SourceOrderId = dieser Auftrag` nachführt (gleiche Felder wie oben; Preis über
R-27, Kurs über R-15). Sie ist erst nötig, wenn das Kopieren in einen anderen Bereich gebaut
wird; ob es gebraucht wird, ist Frage 1. Bis dahin werden `SourceOrderId` und die
`Source…Id` nur übernommen und angezeigt.

### 4.12 Vermutete Fehler des Originals (aus dem Code gelesen, nicht an Daten geprüft)

| Nr. | Befund | Fundstelle | Nachbau |
|---|---|---|---|
| F-01 | Die Zeile wird auf 5 Rappen gerundet, die folgende Summenroutine überschreibt den Zeilenbetrag wieder ungerundet; im Pauschal-Modus bleibt der gerundete Wert stehen (Reg. B-003) | `M:1576-1579`, `M:1595`, `M:1317` | Zeile nie auf 5 Rappen, nur kaufmännisch auf zwei Stellen (R-06); stimmt mit der Rechnung überein (`PriceFinder.cs:20-27`) |
| F-02 | 5-Rappen-Rundung mit `decimal.Round(x × 2, 1) / 2`: rundet Mittelwerte zur geraden Ziffer und hängt an der festen Währungsnummer 1 | `M:1378`, `M:1578`; Reg. C-005 | `PriceRounding.RoundToFiveCentimes` (kaufmännisch); gilt, wenn die Hauswährung CHF ist |
| F-03 | Neuberechnung der FW-Preise verwendet den Faktor umgekehrt zur Zeilenrechnung (ohne Pauschalpreis nie, mit Pauschalpreis bei Dienstleistung und Miete doch) (Reg. B-003) | `M:1652-1659` gegenüber `M:1539-1553` | eine Formel (R-19) |
| F-04 | Der Kopf zeigt als Rabattbetrag nur Stufe 1, zieht im Gesamtbetrag aber alle vier Stufen ab; der Rückfallwert von Rabatt 4 liest Rabatt 3; der Betrag der Stufe 4 wird je Zeile nicht zurückgeschrieben, dafür der alte Zeilenwert addiert | `M:1388` (laut A13), `M:1374`; `M:1226`; `M:1305-1310` | Stufen 2–4 werden gerechnet und ausgewiesen (R-13); in der Maske bleiben sie wie im Original unsichtbar |
| F-05 | Gebühren: Die Zeilenroutine nimmt sie vom Rabatt Stufe 1 aus, die Summenroutine schreibt den Gesamtrabatt trotzdem in rabattfähige Gebührenzeilen und rechnet ihn; welche Routine zuletzt lief, bestimmt den Betrag | `M:1496`, `M:1554` gegenüber `M:1249-1263` | Eine Regel (R-03): massgebend ist die Summenroutine, die zuletzt schreibt; ein Gesamtrabatt wirkt also auch auf rabattfähige Gebühren, ein Zeilenrabatt nie (keine Rabattspalte, `X:2074-2083`). Gleich entschieden im Entwurf der Offerte; Reg. B-001 nennt es dort als Unstimmigkeit: Frage 3 |
| F-06 | Preis am falschen Ort: gesucht wird `tblItemPriceDetail.intPriceID = Preisliste`, obwohl Preise seit 2015 an Perioden hängen; Ergebnis 0 (Reg. A-048) | `TR/utr_ORDE_UpdOrderDetail.sql:174`; `TR/utr_ORDE_UpdOrderTask.sql:431`; `P/usp_ORDE_CopyOrder.sql:614`; `P/usp_WARE_SaveNewOrderDetail.sql:89`, `:172` | R-27 |
| F-07 | Kursperiode mit «ab ≤ heute **oder** bis ≥ heute»; im Lager zusätzlich Kurs als ganze Zahl und Preis **mal** Kurs (Reg. A-005, A-047) | `TR/utr_ORDE_UpdOrderDetail.sql:175`; `TR/utr_ORDE_UpdOrderTask.sql:432`; `P/usp_WARE_SaveNewOrderDetail.sql:48`, `:64`, `:90` | R-15, R-16 |
| F-08 | Änderungen an einer disponierten Etappe werden beim Speichern stillschweigend verworfen | `M:1060-1070` | Ablehnung mit Meldung (R-36) |
| F-09 | Serienkopie monatlich prüft das Ende nicht; das Datum kann nach dem Enddatum liegen | `M:895` | R-45 |
| F-10 | Löschen: Wird die Bedingung nicht erfüllt, geschieht nichts, ohne Meldung; ein Auftrag ohne Etappe ist nicht löschbar (`MAX` ist dann leer); Bedarf, Schadenfälle und Kalkulation bleiben stehen | `P/usp_ORDE_DeleteOrder.sql:35`, `:103-201` | Meldung; Auftrag ohne Etappe ist löschbar; alle Unterzeilen werden mit gelöscht |
| F-11 | Nummernblock: Übersteigt der Zähler eines Bereichs 99'999, läuft die Nummer in den Block des nächsten Bereichs | `P/usp_ORDE_NO_GetOrderNo.sql:38-44` | Ablehnung mit Meldung (3.10); die Übernahme meldet den höchsten Stand je Block |
| F-12 | Neuer Auftrag: als Verkäufer wird ersatzweise eine feste Benutzernummer je Firma eingesetzt | `P/usp_ORDE_NewOrder.sql:261` | Verkäufer bleibt leer, wenn das Dossier keinen nennt |
| F-13 | Auftragssumme enthält Etappen mit «Optionen», der Druck führt sie getrennt | `M:1232-1243`; `P/usp_ORDE_WORD_InitOrder.sql:869`, `:902`, `:1107` | wie Original, bis Frage 2 entschieden ist |

### 4.13 Reine, getestete Funktionen (Paket 2)

Im gemeinsamen Rechenkern (Vertrag 4.2; Vorarbeit V-01, nicht Paket 2): `PriceLineCalculator`,
`PriceCalculator`, `MoneyRounding`, `CurrencyConversion`, `VatCalculator` (R-01 bis R-24, 4.6).
In Paket 4 (Anwendungsschicht): `OrderPricingMapping` (Abbildung von Kopf und Position auf
`PriceHeader` und `PriceLine`). In Paket 2: `TaskTimeWindow` (R-30, R-31, R-09), `SeriesDates` (R-43 bis R-45),
`OrderNumbering` (3.10), `OrderStatusRules` (3.9), `LegacyResourceKey` (3.5). Signaturen in 8.3.

---

## 5. Abläufe und Aktionen

Journal: Die Auftragsmaske schreibt im Original kein fachliches Journal; die Prozeduren
schreiben nur das technische `xst_TransactionLog` (z. B. `P/usp_ORDE_CopyOrder.sql:39`). Im
Nachbau genügen die Prüffelder der Entitäten (wer, wann); ein Zähler wird nur bei der Anlage
berührt.

### 5.1 Neu

| | |
|---|---|
| Original | Dossier «Neuer Auftrag»: wählt eine Checkliste; ohne Offerte des Dossiers `usp_ORDE_NewOrder`, sonst 5.2 (`XP:78-90`, `P/usp_PROJ_InitNewProjectDetailStep.sql:96-151`) |
| Vorbedingung | Recht `order.orders.edit`; R-33, R-34 |
| Wirkung | Kopf: Dossier, Bereich und Sparte des Dossiers, Debitor des Dossiers, Kundenadresse des Debitors, Währung und Preisliste des Debitors (sonst der Firma), Sachbearbeiter, Berater und Verkäufer des Dossiers, Auftragsdatum heute, Status 15, Version 1 (`P/usp_ORDE_NewOrder.sql:203-313`). Eine erste Etappe: Nr. 1, Status 15, Datum = «Datum bis» des Dossiers, in Disposition anzeigen (`:453-538`) |
| Nebenwirkung | Auftragsnummer (3.10). Den Eintrag des Auftrags im Dossier mit den Checklistenschritten legt das Dossier an (`P/usp_PROJ_InitNewProjectDetailStep.sql:133-149`) |
| Nachbau | Befehl `CreateOrder(DossierId?, QuotationId?, CustomerId?, DepartmentId?, BranchId?)`. Mit `DossierId` kommen die Vorgaben über `IDossierDirectory` (6.1). Solange der Port `IDossierDirectory` nicht verfügbar ist, lässt sich ein Auftrag mit Kunde und Bereich direkt anlegen (`DossierId` leer); sobald er verfügbar ist, ist `DossierId` Pflicht (kein Schalter; Vertrag 2.4). Die Maske «Auftrag» bietet «Neu» mit Auswahl des Dossiers und der Auftrags-Checkliste und ruft dafür den Befehl des Dossiers (`POST api/v1/project/dossiers/{id}/orders`): es gibt nur einen Weg zu einem Auftrag im Dossier (Vertrag 2.8; Abweichung N-02) |

### 5.2 Umwandeln: Offerte in Auftrag

Im Original ausgelöst im Dossier (5.1), ausgeführt von `usp_ORDE_CopyQuotationToOrder`:

| Schritt | Fundstelle |
|---|---|
| Kopf: alle gemeinsamen Felder der Offerte; Debitor aus dem Dossier; Auftragsdatum heute; Status 15; `intQuotationID` | `P/usp_ORDE_CopyQuotationToOrder.sql:383-473` |
| Die Offerte erhält Status 15, ebenso ihre Etappen und Positionen | `:476-479`, `:683-686`, `:865-868` |
| Sieben Kopftexte je Sprache | `:484-611` |
| Je nicht gelöschter Etappe (auch Optionen): Nr., Text 1 und 2, Datum, Kunden-Zeiten, Datum/Zeit-Text, Option; Depot-Zeiten leer, in Disposition anzeigen ja, Status 15 | `:619-741` |
| Je Etappe: Adressen (ohne «Materialschein») und Positionen mit Artikel, Faktor, Menge, Preisen, Rabatt und **allen Beträgen unverändert**; Liefermenge 0, Status 15 | `:746-874` |
| Verkehrsträger und ihre Kalkulationszeilen | `:934-1109` |
| Die Dokumente der Offerte werden dem Auftrag **umgehängt** (Schema 78 → 57) | `:1126-1131` |
| Nicht übernommen: Bedarf und Ressourcen (die Offerte hat keine) | – |

Nachbau: `CreateOrder` mit `QuotationId` liest die neutrale Übergabe `QuotationHandover`
(6.1), legt Kopf, Etappen, Adressen, Positionen, Verkehrsträger und Kalkulationszeilen an,
übernimmt die Beträge der Positionen wie das Original unverändert, übernimmt auch die
Momentaufnahmen der Positionen (Bezeichnung, Art, Kennzeichen, `VatCodeId`), die Sprache und den
Kurs aus der Übergabe statt aus `IItemCatalog` (Vertrag 2.7), bildet die Auftragssumme mit
`PriceCalculator.Summarize`, ohne eine Zeile neu zu rechnen, und ruft zuletzt
`IQuotationHandoverSource.MarkOrderedAsync` (Nachmeldung, Vertrag 1.2 S-2). Dass Offerte und
Auftrag dieselben Zeilen gleich rechnen, belegt der Test T-30 des Vertrags.

Über Modulgrenzen gibt es keine gemeinsame Transaktion: die Befehlsklammer speichert die
Kontexte nacheinander
(`src/Helios.Shared/Helios.Shared.Application/Behaviors/UnitOfWorkBehavior.cs:63-66`).
Deshalb gilt:

- `MarkOrderedAsync` ist der letzte Schritt und wiederholbar (der Entwurf der Offerte sieht
  `MarkOfferOrdered(OfferId, OrderId)` «mehrfach ohne weitere Wirkung» vor).
- Der Befehl `ReconcileQuotationLinks` meldet der Offerte alle Aufträge mit `QuotationId`
  nochmals und für kürzlich gelöschte Aufträge die Freigabe (`ReleaseOrderedAsync`,
  Vertrag 2.4); er ersetzt die Prozedur des Originals, die Offerten mit Auftrag von Status 1 auf
  15 nachzieht (`P/usp_SYST_JOB_UpdQuationStatusAfterTransfer.sql:21-25`; laut Kommentar
  `:13-14` als Tagesjob gedacht, ob er läuft, ist nicht geprüft). Er läuft täglich im Host
  und auf Verlangen.
- Mehrere Aufträge zur selben Offerte sind wie im Original möglich (keine Sperre in
  `P/usp_PROJ_InitNewProjectDetailStep.sql:113-125`) und zulässig: jeder weitere Auftrag eines
  Dossiers mit Offerte ist wieder eine Abschrift dieser Offerte (Vertrag 2.9).

Dokumente: Der Auftrag zeigt die Dokumente der Offerte zusätzlich an, statt sie ihr
wegzunehmen (Abweichung N-09; wirksam mit der Dokumentablage).

### 5.3 Speichern

Kopf: `UpdateOrder` mit `ExpectedVersion`. Ändern Währung, Kurs, Gesamtrabatt, Stufen 2–4
oder der Pauschal-Modus, rechnet der Server alle Positionen und die Summen neu (R-07, R-19).
Etappe und Unterzeilen: je eigener Befehl mit eigener Versionsmarke; nach jeder Änderung an
Positionen rechnet der Server Zeile und Summen. Befehle geben nur die Id zurück; die
Oberfläche liest Summen und Zeilen danach neu.

### 5.4 Etappe: neu, kopieren, löschen

- Neu: R-32. Kopieren («erweitert»): Abschrift mit Positionen, Adressen, Bedarf und
  Zuteilungen, Status 15, neue Nummer (`X:1668`). Löschen: nur bei Status < 25 (R-37);
  Unterzeilen werden mit gelöscht; Summen neu.

### 5.5 Ressource zuteilen

| | |
|---|---|
| Original | Dialog: Zeitraum und Zeiten aus der Etappe; «Mitarbeiter» bzw. «Fahrzeug» lädt die Verfügbaren des Dispositionsbereichs; OK legt eine Wunsch-Zuteilung an (`IsWish = 1`) und speichert sofort (`X:222-247`, `X:262-286`, `X:803-809`, `X:818-847`; Ablauf laut A13 3.5) |
| Verfügbar (Mitarbeiter) | aktiv, im Bereich, ohne ganztägige Absenz im Zeitraum und ohne Absenz, die das Zeitfenster schneidet, und ohne andere Zuteilung (Wunsch oder disponiert), die Zeitraum und Zeitfenster schneidet (`P/usp_EMPL_GetEmployeeAvailable.sql`, vollständig gelesen) |
| Nachbau | Die Oberfläche lädt Mitarbeiter bzw. Fahrzeuge mit Absenzen über die API des Moduls Mitarbeiter und die belegten Ressourcen über `GET api/v1/order/assignments/busy` (8.3) und zeigt die Schnittmenge. Der Server prüft beim Anlegen nur die eigene Regel (keine überschneidende Zuteilung derselben Ressource): als Warnung, nicht als Sperre (Annahme; die Disposition des Originals blockiert Doppelbelegungen laut A11 nicht). Änderbar ist nur die Fähigkeit (`X:2289`); sonst löschen und neu anlegen |

### 5.6 «Disponieren» in der Maske

| | |
|---|---|
| Vorbedingung | «In Disposition anzeigen» gesetzt, Depot-Zeit vorhanden, mindestens ein Mitarbeiter oder Fahrzeug zugeteilt (`M:431-445`); R-35; Recht siehe Frage 4 (im Original nur Rolle 1 oder 37, `X:1208-1210`) |
| Wirkung | Erste Mitarbeiter-Zuteilung wird Leiter; Mitarbeiter: disponiert, SMS-Status 1; Fahrzeuge: disponiert, SMS-Status 0 (`M:446-465`). Etappe: Status mindestens 25, gesperrt, Übertragungsstatus 1 (`P/usp_ORDE_SaveOrderScheduling.sql:157-166`). Der Kopfstatus bleibt (die Prozedur schreibt `tblOrder` nicht) |
| Rückweg | nur über die Disposition (Sperre aufheben → 15) |

### 5.7 Serie

Dialog wie Original (`X:1474-1538`); Befehl `CreateTaskSeries(TaskId, From, To, Weekdays,
Interval, Mode, ScheduleImmediately)`; Regeln R-43 bis R-47. Daueraufträge im Sinn eines
eigenen Belegs gibt es im Original nicht: die Serie ist eine Folge gewöhnlicher Etappen
desselben Auftrags.

### 5.8 Kopieren, Verschieben, Löschen (ausgelöst im Dossier)

| Aktion | Original | Nachbau |
|---|---|---|
| Kopieren, gleicher Bereich | neuer Auftrag im selben Dossier: Kopf mit Texten, Etappen, Adressen, Bedarf, Verkehrsträger; Status 15, neue Nummer; Währung, Preisliste und Zahlungskondition des Debitors. Positionen werden mit **neu gesuchtem Preis**, Rabatt 0 und Gesamt = Netto angelegt (`P/usp_ORDE_CopyOrder.sql:239-404`, `:483-520`, `:585-690`, `:748-797`) | `CopyOrder(OrderId, TargetDepartmentId, TargetBranchId, AsSubOrder)`; Preis nach R-27 (im Original 0, F-06) |
| Kopieren als Unterauftrag | wie oben, `intParentID` = Quelle, **ohne Positionen** (`:374`, `:585`) | gleich |
| Kopieren in anderen Bereich | neues Dossier, Referenzauftrag (4.11); nicht erlaubt, wenn die Quelle selbst Referenz hat oder keine Etappe in der Disposition zeigt (`:111-124`) | erst nach Frage 1 |
| Verschieben in anderes Dossier | setzt `intProjectID` des Auftrags und seiner Unteraufträge (`P/usp_ORDE_TransferOrder.sql:76-108`) | `MoveOrderToDossier(OrderId, DossierId)`; nimmt Unteraufträge aller Ebenen mit und meldet ihre Ids zurück (Vertrag 2.4, Entscheid 3) |
| Löschen | R-38; markiert Auftrag, Etappen, Ressourcen, Adressen, Positionen, Verkehrsträger und Texte als gelöscht, dazu den Eintrag im Dossier (`P/usp_ORDE_DeleteOrder.sql:41-201`) | `DeleteOrder`; das Dossier entfernt seinen Eintrag selbst; trägt der Auftrag eine Offerte, meldet er ihr als letzten Schritt die Freigabe (`ReleaseOrderedAsync`, Vertrag 2.2); F-10 |

### 5.9 Drucken und Mailen

Die Auftragsmaske druckt und mailt im Original nichts (2.1). Papiere entstehen an anderer
Stelle; der Auftrag liefert ihre Daten. Layouts werden hier nicht ausgearbeitet.

| Papier | Auslöser im Original | Inhalt | Nebenwirkung | Fundstelle |
|---|---|---|---|---|
| Auftragsschein (Varianten Standard, Firma 2, Projekt, Einlagerung, Auslagerung, Besichtigung, Logo, mit Detail, PDF, Anhang) | Dossier (Checklistenschritt), Maske «Auftragsscheine drucken», Agenturbestellung | Kopf: Dossier-, Auftrags- und Referenznummer, Kunde, Kontakt, Sachbearbeiter, Berater; Etappe: Datum, Zeiten, Texte, Versicherung; Lade- und Abladeadressen; Fahrzeuge und Mitarbeiter mit Funktion; Zusammenzug der bestellten Fahrzeuge und Mitarbeiter aus den Positionen; Volumen der Verkehrsträger | Etappe → 26 (nur Listen-Druck) | laut A09 4.1, 4.3; `P/usp_ORDE_LL_InitOrderTask.sql:42-69`, `:82-233`, `:267-313`, `:335`, `:358-413` |
| Material-, Rüst-, Lieferschein | Dossier, Masken «Materialschein drucken», «…(leer) drucken» | Positionen der Arten Verkauf und Miete, Adressen mit Kennzeichen «Materialschein» | Position → 20 (Rüstschein) bzw. Position und Etappe → 22 | laut A09 4.1, 4.3; A06 4.5 |
| Dokumente je Checklistenschritt (z. B. Bestätigung) | Dossier | wie die Offerte: Kopf, Etappen, Positionen je Art, Adressen, Verkehrsträger, Optionen getrennt, Zusammenzug mit MwSt. | Ablage als PDF am Dossier | laut A09 5.2; `B/clsOrder.cs:567-627` |
| Etiketten | Dossier | – | – | nicht in dieser Fassung (`docs/druck/druckgrundlage.md` Abschnitt 5) |

Nachbau über die Druckgrundlage: Das Modul Auftrag stellt je Papier ein `PrintDocument`
zusammen (`OrderPaperFactory`, Paket 7) und lässt es von `IPdfRenderer` darstellen:
`PrintInfoLine` für Nummern und Datum, `PrintKeyValues` für Etappe und Adressen,
`PrintTable` für Positionen und Ressourcen, `PrintRichText` für die Kopftexte. Briefkopf und
Texte kommen aus der Druckvorlage (Modul Dokumente), Platzhalter über
`RichTextPlaceholders`. Die Statuswirkung (26, 22, 20) löst der Server aus, wenn das PDF mit
`markPrinted = true` erzeugt wird; eine Vorschau ändert nichts (Original: Parameter
`@IsPreview`, laut A09 4.1). Mailen aus dem Auftrag gibt es nicht; die Agenturbestellung
mailt Auftrags- und Materialscheine als Anhang und holt sie über dieselbe Abfrage (6.3).

---

## 6. Schnittstellen

### 6.1 Neutrale Verträge zwischen Modulen

Module kennen einander nicht; bisher verweist kein Modul auf ein anderes (Prüfung der
`ProjectReference` aller Module). Der gleichzeitig entstandene Entwurf der Offerte
(`offerte-entwurf.md` 6.1, Stand 25.11.2026) legt dafür eine Regel fest und bittet, sie in
Auftrag und Dossier gleich zu verwenden. Dieser Entwurf übernimmt sie:

- **Port:** Was der Auftrag von einem anderen Modul braucht, beschreibt er selbst als
  Schnittstelle mit eigenen, neutralen Datensätzen (nur einfache Typen und `Guid`) in seiner
  Anwendungsschicht: Ordner
  `src/Modules/Helios.Modules.Order/Helios.Modules.Order.Application/Common/Ports/`,
  Namensraum `Helios.Modules.Order.Application.Common.Ports`.
- **Adapter:** Die Umsetzung liegt im Host unter
  `src/Helios.Api/Integration/Order/<Paket>/` und ruft die Abfragen und Befehle des anderen
  Moduls über MediatR (`ISender`) auf. Nur der Host kennt beide Seiten.
- **Angebot:** Was der Auftrag anderen bietet (6.3), sind gewöhnliche Abfragen und Befehle
  seiner Anwendungsschicht; die Adapter der anderen Module rufen sie auf.
- Bis ein Adapter registriert ist (Modul noch nicht gebaut), gilt eine Ersatz-Umsetzung des
  Pakets 1 (`Unavailable…`, registriert mit `TryAdd`); ihr Verhalten steht unten. Jeder Port zu
  Offerte und Dossier trägt `IsAvailable`; die Adapter trägt `AddHeliosIntegration` im Host ein
  (Vertrag 1.1, M-5 und M-6). Für Schreibaufrufe über Modulgrenzen gilt Vertrag 1.2.
- Auswahllisten lädt weiterhin die Oberfläche über die API der anderen Maske.

Geprüfte Alternative: die Verträge in `Helios.Shared` ablegen und vom Besitzer der Daten
umsetzen lassen. Sie spart die Adapter, verlangt aber Änderungen in jedem gebauten Modul
und füllt die gemeinsame Grundlage mit Fachlichem. Entscheidend ist, dass Offerte, Dossier
und Auftrag **dieselbe** Regel verwenden; das stellt der Koordinator sicher.

**Die Übergabe Offerte → Auftrag heisst `QuotationHandover`.** Sie ist der Port des
Auftrags (Datei `Common/Ports/QuotationHandover.cs`); der Adapter
`src/Helios.Api/Integration/Order/Orders/QuotationHandoverSourceAdapter.cs` (gebaut in Welle 3,
Paket V3-A; Zuordnung der Felder: Vertrag 2.7) füllt sie aus der
Abfrage `GetOfferSnapshot(Guid)` der Offerte und meldet mit `MarkOfferOrdered(OfferId,
OrderId)` zurück (beide laut `offerte-entwurf.md` 5.10):

```csharp
public interface IQuotationHandoverSource
{
    /// Die Offerte in der Form, die ein Auftrag braucht; Fehler, wenn es sie nicht (mehr) gibt
    /// oder der Benutzer sie nicht lesen darf.
    Task<Result<QuotationHandover>> GetAsync(Guid quotationId, CancellationToken cancellationToken);

    /// Meldet der Offerte, dass aus ihr ein Auftrag wurde (Status 15). Wiederholbar.
    Task<Result> MarkOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken);

    /// Meldet der Offerte, dass ein Auftrag aus ihr gelöscht wurde (Vertrag 2.2). Wiederholbar.
    Task<Result> ReleaseOrderedAsync(Guid quotationId, Guid orderId, CancellationToken cancellationToken);

    /// false, solange nur die Ersatz-Umsetzung registriert ist (Vertrag 1.1, M-5).
    bool IsAvailable { get; }
}

public sealed record QuotationHandover
{
    public required Guid QuotationId { get; init; }
    public required string QuotationNumber { get; init; }
    public required int Version { get; init; }
    public required Guid DepartmentId { get; init; }
    public Guid? BranchId { get; init; }
    public int OrderTypeNumber { get; init; }
    public string Title { get; init; } = "";
    public Guid? CustomerAddressId { get; init; }      public Guid? CustomerContactId { get; init; }
    public Guid? AccountAddressId { get; init; }       public Guid? AccountContactId { get; init; }
    public Guid? BookingAgentAddressId { get; init; }  public Guid? BookingAgentContactId { get; init; }
    public Guid? OriginAgentAddressId { get; init; }   public Guid? OriginAgentContactId { get; init; }
    public Guid? DestinationAgentAddressId { get; init; } public Guid? DestinationAgentContactId { get; init; }
    public DateOnly? FirstContactDate { get; init; }   public DateOnly? SurveyDate { get; init; }
    public bool IsVisitRequired { get; init; }
    public string CustomerReference { get; init; } = "";
    public Guid? ResponsibleUserId { get; init; }      public Guid? ExternalUserId { get; init; }
    public Guid? AccountManagerUserId { get; init; }   public string ResponsiblePerson { get; init; } = "";
    public string Contact1 { get; init; } = "";        public string Contact2 { get; init; } = "";
    public string Phone1 { get; init; } = "";          public string Phone2 { get; init; } = "";
    public string Mobile { get; init; } = "";          public string InternalCostCenter { get; init; } = "";
    public string Email { get; init; } = "";
    public TimeOnly? ReachableFrom { get; init; }      public TimeOnly? ReachableTo { get; init; }
    public int ContactTypeNumber { get; init; }        public int DeliveryTypeNumber { get; init; }
    public int PaymentTermNumber { get; init; }
    public Guid? PriceListId { get; init; }            public Guid? CurrencyId { get; init; }
    public decimal ExchangeRate { get; init; } = 1m;
    public bool IsFlatRate { get; init; }              public bool IsCashInvoice { get; init; }
    public decimal FlatTotal { get; init; }            public decimal FlatTotalForeign { get; init; }
    public decimal DiscountPercent { get; init; }      public decimal Discount2Percent { get; init; }
    public decimal Discount3Percent { get; init; }     public decimal Discount4Percent { get; init; }
    public string TextIntroduction { get; init; } = "";  public string TextOurServices { get; init; } = "";
    public string TextYourServices { get; init; } = "";  public string TextSpecial { get; init; } = "";
    public string TextRemarks { get; init; } = "";       public string TextClosing { get; init; } = "";
    public string TextFreight { get; init; } = "";       public string InternalNotes { get; init; } = "";
    public string ObjectDescription { get; init; } = ""; public string Volume { get; init; } = "";
    public Guid? CleaningCompanyAddressId { get; init; } public int CleaningStatusNumber { get; init; }
    public string Language { get; init; } = "de";         // Sprache der Texte, aus der Offerte (Vertrag 2.7)
    public IReadOnlyList<QuotationHandoverTask> Tasks { get; init; } = [];
    public IReadOnlyList<QuotationHandoverCarrier> Carriers { get; init; } = [];
}

public sealed record QuotationHandoverTask(
    int Number, string Name, string Description, bool IsOption,
    DateOnly? DateFrom, DateOnly? DateTo, TimeOnly? CustomerTimeFrom, TimeOnly? CustomerTimeTo,
    string DateTimeText,
    IReadOnlyList<QuotationHandoverAddress> Addresses,
    IReadOnlyList<QuotationHandoverPosition> Positions);

public sealed record QuotationHandoverPosition(
    Guid ItemId, string ItemNumber, string ItemName, int UnitNumber, int GroupTypeNumber, bool IsWarehouseRent,
    bool IsDiscountAllowed, bool IsFlatPrice, Guid? VatCodeId,          // Momentaufnahmen der Offerte (Vertrag 2.7)
    decimal Quantity, decimal Factor,
    decimal UnitPrice, decimal UnitPriceForeign, decimal DiscountPercent,
    decimal NetAmount, decimal Discount1Amount, decimal Discount2Amount, decimal Discount3Amount,
    decimal Discount4Amount, decimal TotalAmount,
    decimal NetAmountForeign, decimal Discount1AmountForeign, decimal Discount2AmountForeign,
    decimal Discount3AmountForeign, decimal Discount4AmountForeign, decimal TotalAmountForeign);

public sealed record QuotationHandoverAddress(
    int SortOrder, int Kind, string Company, string Name, string FirstName, string Street,
    string AddressLine2, string Zip, string City, Guid? CountryId, string Phone1, string Phone2,
    string Mobile, string Floor, string Distance, string Elevator, string Remarks);
```

`QuotationHandoverCarrier` trägt die Felder von `OrderCarrier` (3.6) und eine Liste
`QuotationHandoverCalculationLine` mit den Feldern von `OrderCarrierCalculationLine`.
Die Beträge der Positionen gehören zur Übergabe, weil das Original sie unverändert
übernimmt (`P/usp_ORDE_CopyQuotationToOrder.sql:827-846`). Die Offerte unterscheidet die Art
«Lagermiete» (dort `OfferPositionKind` 31); der Adapter übersetzt sie in Art 3 mit
`IsWarehouseRent`. Texte kommen formatiert und in einer Sprache (3.12).

Weitere Ports des Auftrags (Dateien im selben Ordner) und die Abfragen, die ihr Adapter
aufruft:

| Port | Adapter ruft auf |
|---|---|
| `IDossierDirectory` | `GetDossierSummaries` des Dossiers (Vertrag 2.3, 2.5 P-2) |
| `IItemCatalog` | `GetItemOption(id, language)`, `FindItemPrice(…)` (Modul Artikel; beide verlangen nur eine Anmeldung) |
| `ICurrencyRates` | `ListCurrencyOptions` (Hauswährung, ISO-Code); Kurs über `GetExchangeRate` (zentrale Vorarbeit, Vertrag 5 VA-2) |
| `IDepartmentDirectory` | `ListDepartmentOptions(IncludeDeleted: true)` (liefert Nummer, Abkürzung, Dispositionsbereich, Sparten, Standorte) |
| `ICustomerDirectory` | `GetCustomerOption(id)` |

```csharp
// DossierDirectory.cs
// Nach Vertrag 2.5 (P-2), 2.6 und 2.9: der Zustand des Dossiers statt einer Abschlussart (Entscheid 2).
public interface IDossierDirectory
{
    bool IsAvailable { get; }
    Task<DossierReference?> GetAsync(Guid dossierId, CancellationToken cancellationToken);
    Task<IReadOnlyList<DossierReference>> GetManyAsync(IReadOnlyCollection<Guid> dossierIds, CancellationToken cancellationToken);
}
public sealed record DossierReference(
    Guid Id, long? Number, Guid? CustomerId, Guid DepartmentId, Guid? BranchId,
    BusinessResponsibles Responsibles,          // Helios.Shared.Application.Business
    DateOnly? OrderDate,                        // Bestelldatum des Dossiers (alt dtmDateTo)
    Guid? QuotationId, bool IsActive, bool IsOpen, DateOnly? ClosingDate, bool IsDeleted)
{
    public bool IsLocked => !IsActive || !IsOpen;
}

// ItemCatalog.cs
public interface IItemCatalog
{
    Task<ItemSnapshot?> GetAsync(Guid itemId, CancellationToken cancellationToken);
    Task<decimal> FindUnitPriceAsync(Guid itemId, DateOnly date, Guid? priceListId, CancellationToken cancellationToken);
}
public sealed record ItemSnapshot(
    Guid Id, string Number, string Name, int GroupTypeNumber, bool IsWarehouseRent,
    bool IsDiscountAllowed, bool IsFlatPrice, bool IsActive);

// CurrencyRates.cs
public interface ICurrencyRates
{
    Task<CurrencyRate> GetRateAsync(Guid currencyId, DateOnly date, CancellationToken cancellationToken);
    Task<BaseCurrency> GetBaseCurrencyAsync(CancellationToken cancellationToken);
}
public sealed record CurrencyRate(Guid CurrencyId, string IsoCode, decimal Rate, bool HasValidPeriod);
public sealed record BaseCurrency(Guid CurrencyId, string IsoCode);

// DepartmentDirectory.cs
public interface IDepartmentDirectory
{
    Task<DepartmentReference?> GetAsync(Guid departmentId, CancellationToken cancellationToken);
}
public sealed record DepartmentReference(Guid Id, int Number, string Abbreviation, bool IsSchedulingDepartment);

// CustomerDirectory.cs
public interface ICustomerDirectory
{
    Task<CustomerReference?> GetAsync(Guid customerId, CancellationToken cancellationToken);
}
public sealed record CustomerReference(
    Guid Id, int Number, string Name, Guid? AddressId, Guid? CurrencyId, Guid? PriceListId,   // Preisliste als Verweis (Vertrag 5, VA-3)
    int PaymentTermNumber, bool IsBlocked, bool IsActive);
```

Verhalten der Ersatz-Umsetzungen (kein Adapter registriert): ohne `IItemCatalog` nimmt
`AddOrderPositions` die Momentaufnahme und den Preis aus der Anfrage der Oberfläche (die sie
über die API des Artikels lädt); ohne `ICurrencyRates` gilt Kurs 1, und die Hauswährung gilt
als CHF (die 5-Rappen-Rundung bleibt); ohne `IDepartmentDirectory` lässt sich kein Auftrag
anlegen (die Nummer braucht die Bereichsnummer); ohne `ICustomerDirectory` entfällt R-34;
ohne `IDossierDirectory` entfällt R-33 und ein Auftrag lässt sich nur ohne Dossier anlegen;
ohne `IQuotationHandoverSource` lehnt `CreateOrder` mit `QuotationId` ab.

### 6.2 Genutzte Abfragen gebauter Module und was dort fehlt

| Zweck | Vorhanden (Oberfläche lädt über die API) | Fehlt |
|---|---|---|
| Bereich, Sparte, Dispositionsbereich, Standort | `GET api/v1/system/departments/options` (`ListDepartmentOptions`, mit `SchedulingOnly`) | – |
| Benutzer (Sachbearbeiter, Berater, Verkäufer) | `ListUsers` verlangt das Leserecht der Maske «Benutzer» (`…SystemAdmin.Application/Users/UserQueries.cs:23`); sonst nur Listen einzelner Verwaltungsmasken | `ListUserOptions` (zentrale Vorarbeit, Vertrag 5 VA-1) mit den Kennzeichen «Vermittler» (`IsMiddleman`) und «Aussendienst» (`IsFieldStaff`, im Original irreführend `IsUserAway`); das Original filtert danach (`X:1303-1305`): Sachbearbeiter = kein Vermittler; Berater = Aussendienst oder Vermittler; Verkäufer = Aussendienst und kein Vermittler. Gebaut: `ListUserOptions`, `ListUserOptionsByIds`, `GetUserOption` |
| Typenlisten 1087, 1092, 1106, 1047, 1226, 1217, 1273, 1240, 1244, 1335, 1338, 1342, 1428, 1431, 1435, 1545 | `GET api/v1/system/types/lookup/{groupKey}` | – |
| Kunde (Debitor), gesperrt | `GET api/v1/customer/customers/options`, `…/options/{id}` (`GetCustomerOption`) | – (`CustomerOptionDto.IsBlocked` ist vorhanden); für Namen in Listen `ListCustomerOptionsByIds` (Vertrag 5, V-05) |
| Adresse, Kontaktperson; Kennzeichen Agent, Reederei, Reinigung | `GET api/v1/address/addresses/options?role=` (Agent, ShippingCompany, CleaningCompany), `…/options/{id}` | – |
| Land | `GET api/v1/address/countries` | – |
| Artikel je Art mit Kennzeichen | `GET api/v1/item/items/options?groupTypeNumber=` (liefert `GroupTypeNumber`, `IsWarehouseRent`, `IsDiscountAllowed`, `IsFlatPrice`) | – |
| Preisvorschlag | `GET api/v1/item/prices/lookup` (`FindItemPrice`) | `GetCompanyPricingDefaults` und Preisliste als Verweis (zentrale Vorarbeit, Vertrag 5 VA-3) |
| Preislisten | `GET api/v1/item/prices/lists/options` | – |
| Währung | `GET api/v1/finance/currencies/options` (ohne Kurs) | `GetExchangeRate` (zentrale Vorarbeit, Vertrag 5 VA-2); Paket 4 legt im Modul Finanzen nichts an |
| MwSt.-Satz am Stichtag (nur Druck) | `GET api/v1/finance/vat/{id}/valid` | – |
| Funktion, Bewilligung | `GET api/v1/employee/functions/options` | – |
| Mitarbeiter, Fahrzeug, Absenzen | `GET api/v1/employee/employees/options`, `…/employees/leaves`, `…/vehicles/options`, `…/vehicles/leaves` | – |
| Agentur-Ressourcen (nur Anzeige zugeteilter) | `GET api/v1/employee/agency-employees/options`, `…/agency-vehicles/options` | – |
| Textblock (Kopftexte einfügen) | `GET api/v1/document/text-blocks/options` | – |
| Druckvorlage, Briefkopf | `GET api/v1/document/templates/options` | Drucklayout (`druckgrundlage.md` Abschnitt 4) |
| Checkliste | gehört zum Dossier; der Auftrag braucht sie nicht | – |
| Dokumentablage (Dokumente an Auftrag und Etappe, zugriffsbeschränkt) | – | ganze Ablage: `IFileStorage` hat keine Umsetzung; bis dahin fehlen die beiden Reiter «Dokumente» |
| Bestand, «hat Güter» | – | Module Lager und Mietkonto (R-29, R-39) |
| Offerte | nach Vertrag 2.2: `GetOfferSnapshot`, `MarkOfferOrdered`, `ReleaseOfferOrder` | Adapter in Welle 3 (Vertrag 6, Paket V3-A) |
| Dossier | nach Vertrag 2.3: `GetDossierSummaries`; für «Neu» in der Maske die Routen des Dossiers (Vertrag 2.8) | Adapter in Welle 3 (Paket V3-A) |

### 6.3 Was der Auftrag anderen anbietet

Über die API (für Oberflächen) und als Abfragen und Befehle der Anwendungsschicht, die die
Adapter der anderen Module über `ISender` aufrufen (6.1).

| Abnehmer | Abfrage / Befehl | Inhalt | Vorlage im Original |
|---|---|---|---|
| Dossier | `CreateOrder(DossierId, QuotationId?, …)` → Id | Auftrag anlegen (5.1, 5.2) | `usp_ORDE_NewOrder`, `usp_ORDE_CopyQuotationToOrder` |
| Dossier | `ListOrdersOfDossier(DossierId)` → `OrderSummaryDto` | nach Vertrag 2.6: Id, Nummer, Titel, Status, Datum, Bereich, Sparte, Kunde (nur Id), Dossier, Offerte, Unterauftrag von, Anzahl Etappen, Versionsmarke, gelöscht; keine Summe und keine fremden Namen (Vertrag 2.1) | `tblProjectDetail` mit `intContextType = 15`; `usp_PROJ_GetProjectDetail` |
| Offerte (Oberfläche) | `ListOrdersOfQuotation(QuotationId)`; `ReconcileQuotationLinks` | Aufträge einer Offerte zur Anzeige (das Löschverbot der Offerte hängt an ihrer eigenen Verknüpfung, Vertrag 2.2); Nachmelden von Status und Freigabe (5.2) | `P/usp_SYST_JOB_UpdQuationStatusAfterTransfer.sql:21-25` |
| Dossier | `FindDossierIdsByOrderCriteria(OrderDossierCriteria, Limit)`; `GetDossierOrderFacts(DossierId)` | Suche des Dossiers nach Angaben des Auftrags; Anzahl Aufträge und spätester Etappentermin für das Abschlussdatum (neu, Vertrag 2.4) | `P/usp_PROJ_GetProjectList.sql`; `P/usp_PROJ_GetMaxDateForClosing.sql` (beide laut Entwurf des Dossiers) |
| Finanzen | `IsCurrencyUsed(CurrencyId)` | ob Aufträge die Währung verwenden (Reg. C-004; neu, Vertrag 5 V-14) | – |
| Dossier | Befehle `CopyOrder`, `MoveOrderToDossier` (liefert die mitverschobenen Unteraufträge), `DeleteOrder` | 5.8; Signaturen im Vertrag 2.4 | `XP:343-349`, `XP:429-449` |
| Dossier, Adresse, Dashboard | `GET api/v1/order/orders?dossierId=&customerId=&addressId=&…` | Liste mit Suche und Blättern | `P/usp_ORDE_GetOrderList.sql` |
| alle | `GET api/v1/order/orders/options`, `…/options/{id}` | Nummer, Titel, Kunde (nur Anmeldung) | – |
| Disposition | `ListSchedulableTasks(date, schedulingDepartmentId)` | Etappen mit Termin, Zeiten, Status, Sperre, Kunde, Bedarf (Funktion, Bewilligung, Menge), Zuteilungen | `usp_ORDE_Scheduling` (nur Datenbedarf; laut A11 2.2) |
| Disposition | `ApplyScheduling(taskId, …)`: sperren (Status ≥ 25), vorläufig, zurücksetzen (15), Zeiten und Standort setzen, Zuteilungen ersetzen | Regeln aus 3.9 | `usp_ORDE_SaveScheduling` (laut A06 3.1) |
| Disposition | `ListBusyResources(from, to, timeFrom, timeTo)` | belegte Ressourcen | `usp_EMPL_GetEmployeeAvailable`, `usp_VEHI_GetVehicleAvailable` |
| Agentur Bestellung | `ListAgencyAssignments(date, schedulingDepartmentId)`; `LinkAssignmentsToAgencyOrder(assignmentIds, agencyOrderId)`; Papiere je Etappe als PDF | Zuteilungen der Arten 3 und 4 mit Etappe, Auftragsnummer, Adressen | `P/usp_ORDE_GetTempResourceForTempGroup.sql:78`; laut A06 3.8, 4.4 |
| Rückmeldung | `GetTaskForFeedback(taskId)`; `MarkTaskReported(taskId)` (Etappe und Kopf → 30); `MarkPositionReported(positionId, …)` | Etappe, Zuteilungen, Positionen | `usp_ORDE_InitPostOrder`, `usp_ORDE_SavePostOrder`, `usp_ORDE_SavePostOrderDetail` (laut A06 3.4, 3.5) |
| Rechnung | `ListBillablePositions(orderId)` (mit Unteraufträgen); `MarkInvoiced(positionIds, invoiceId, status)`; `ResetInvoiced(invoiceId)` (→ 30); `MarkPositionsAsInvoiced(positionIds)` (→ 99) | Positionen mit Beträgen, Status, Rechnungsbezug; Kopf mit Barrechnung, Währung, Rabatten | `usp_INVO_SaveInvoice`, `usp_INVO_DeleteInvoice`, `usp_INVOv2_MarkeOrderAsInvoiced` (laut A06 11.1) |
| Lager | `ListWarehouseOrders(…)`: Aufträge mit mindestens einer Position der Art Miete und Lagermiete; `AddPositionFromWarehouse(sourcePositionId, itemId, quantity)` (Status 20, Preis nach R-27); `SetDeliveredQuantity(positionId, …)` | – | `P/usp_ORDE_GetOrderListWarehouse.sql:125-159`; `P/usp_WARE_SaveNewOrderDetail.sql:77-145` |
| Druckmasken | `BuildOrderPaper(taskId, kind, markPrinted)` → PDF | 5.9 | `usp_ORDE_LL_InitOrderTask…` |

Die genauen Signaturen für Disposition, Agentur, Rückmeldung, Rechnung und Lager werden beim
Entwurf jener Masken festgeschrieben; Paket 6 baut die Abfragen und Befehle im Modul so,
dass die Adapter jener Module sie nur noch aufrufen. Die Tabellen `tblPostOrder*`
(Rückmeldung) und `tblOrderTaskResourceGroup*` (Agenturbestellung) gehören nicht zu diesem
Entwurf.

---

## 7. Übernahme der Altdaten

Mengen aus den Tabellenköpfen (`T/<Tabelle>.sql:2`):

| Alt-Tabelle | Zeilen | Ziel | Befehl |
|---|---|---|---|
| `tblOrder` | 165'552 | `orders` + `order_totals` | `orders` |
| `tblTextDetail` (nur Texte von Auftrag und Etappe; gesamt 6'674'372 Zeilen, 4.9 GB) | – | Textfelder von Kopf und Etappe | `orders`, `order-tasks` |
| `tblOrderTask` | 444'405 | `order_tasks` | `order-tasks` |
| `tblOrderDetail` | 1'389'213 | `order_positions` | `order-positions` |
| `tblOrderAddress` | 834'845 | `order_task_addresses` | `order-task-addresses` |
| `tblOrderTaskFunctionLicense` | 594'806 | `order_task_requirements` | `order-task-requirements` |
| `tblOrderTaskResource` | 860'656 | `order_task_assignments` | `order-task-assignments` |
| `tblOrderCarrier` | 24'562 | `order_carriers` | `order-carriers` |
| `tblOrderCalculation` | 97'929 | `order_carrier_calculation_lines` | `order-carriers` |
| `tblOrderClaim`, `tblOrderClaimJournal` | 953, 976 | `order_claims`, `order_claim_journal` | `order-claims` |
| `xst_AutoId` (Schlüssel `ORDER_NO_%`) | 305 Zeilen gesamt | `order_number_counters` | `order-number-counters` |

Reihenfolge: nach den Stammdaten (Bereiche, Benutzer, Adressen, Kunden, Artikel, Preislisten,
Währungen, Funktionen, Mitarbeiter, Fahrzeuge, Agentur-Ressourcen) in der Folge der Tabelle
oben. Zuletzt `order-links`: trägt `DossierId`, `QuotationId`, `InvoiceId`, `AgencyOrderId`
und `TemplateLineId` nach, sobald Dossier, Offerte, Rechnung und Agenturbestellung
übernommen sind (liest dieselben Exporte nochmals und füllt nur leere Verweise).

Zuordnung der alten Schlüssel: je Zielmodul über dessen `LegacyId` (Muster
`tools/Helios.LegacyImport/CustomerImport.cs:324-332`): `intOrderID` → `OrderEntry.LegacyId`,
`intOrderTaskID`, `intOrderDID`, `intOrderAddressID`, `intOrderTaskFuncLicID`,
`intTaskResourceID`, `intOrderCarrierID`, `intOrderCalculationID`, `intOrderClaimID`,
`intOrderClaimJournalID` entsprechend; `intParentID`, `intReferenceOrderID`,
`intReferenceOrder…ID` in einem zweiten Durchgang innerhalb des Befehls. Ressourcen nach 3.5.

Umsetzungen: 0 als Schlüssel → leer; Datum 01.01.1900 → leer; Zeit 00:00:00 für beide
Depot-Zeiten → alle vier Zeiten leer; `IsFlatRate = 1` → `FlatTotal(Foreign)` aus
`decGrossFlatRate(FC)`, sonst `order_totals`; `ExchangeRate` = `decGrossFlatRate /
decGrossFlatRateFC`, wenn beide ≠ 0 und eine Währung gesetzt ist, sonst der Kurs am
Auftragsdatum, sonst 1 (Bericht nennt die alten Nummern mit Ersatzwert); Momentaufnahmen der
Positionen aus dem heutigen Artikelstamm; Beträge der Positionen und Summen werden
**unverändert** übernommen und nicht neu gerechnet (der Bericht zählt, bei wie vielen
Aufträgen die Neuberechnung nach Abschnitt 4 um mehr als 0.05 abweicht). Texte: je Text der
deutsche (Sprache 2), sonst der erste nicht leere; RTF wird formatierter bzw. reiner Text
(3.12), der Bericht nennt die alten Nummern. Für den Export der Texte genügt je Befehl eine
Anweisung mit `CROSS APPLY (VALUES …)` über die Text-Schlüssel, damit nicht die ganze
Tabelle `tblTextDetail` gelesen wird.

Nicht übernommen:

| Was | Grund |
|---|---|
| gelöschte Zeilen (`dbStatus = 'D'`) | im Altsystem ohne Wirkung; Ausnahme: gelöschte Positionen und Etappen mit Rechnungsbezug werden gemeldet |
| `tblOrderDocument`, `tblOrderWorkingPaper` | 0 Zeilen |
| `xst_trtOrder` (146'483), `xst_trtOrderTaskResource` (441'926), `xst_TransactionLog`, `xst_TriggerExecution` | technische Protokolle der Disposition und der Trigger |
| `tblDocument` zu Auftrag (Schema 57) und Etappe (Schema 64) | folgt mit der Dokumentablage |
| `tblPostOrder*`, `tblOrderTaskResourceGroup*`, `tblOrderTaskResourceSMS*` | gehören zu Rückmeldung, Agenturbestellung, Disposition |
| Spalten aus 9.1 | siehe dort |

Der Bericht der Übernahme nennt je Bereichsnummer die höchste Auftragsnummer und den freien
Rest des Blocks (F-11), Aufträge mit doppelter Nummer und Verweise ohne Ziel (nur alte
Nummern, keine Namen).

---

## 8. Baupakete

### 8.1 Übersicht

| Nr. | Paket | Eigene Ordner | Voraussetzung |
|---|---|---|---|
| 1 | **Fundament:** Domäne, Datenzugriff, gemeinsame Signaturen, Ports mit Ersatz-Umsetzungen | `…Order.Domain/Orders/**`, `…Order.Infrastructure/Persistence/Orders/**`, `…Order.Application/Common/**` (mit `Common/Ports/**`), `tests/…Order.Tests/Domain/**` | – (zuerst) |
| 2 | **Rechenkern-Rest:** reine Funktionen aus 4.13, die nur den Auftrag betreffen (Zeiten, Serie, Nummer, Status); Zeile, Summe, Fremdwährung und MwSt. sind die Vorarbeit V-01 (Vertrag 4, 5) | `…Order.Domain/Calculation/**`, `tests/…Order.Tests/Calculation/**` | – (gleichzeitig mit 1) |
| 3 | **Kopf:** Liste, Anlegen (leer, aus Offerte), Ändern, Sperren, Kopieren, Verschieben, Löschen, Nummer; Angebote für Dossier und Offerte nach Vertrag 2.4; Adapter für Bereich und Kunde (die Adapter zu Offerte und Dossier baut das Verbund-Paket V3-A in Welle 3, Vertrag 6) | `…Order.Application/Orders/**`, `…Order.Api/OrdersController.cs`, `src/Helios.Api/Integration/Order/Orders/**`, `tests/…Order.Tests/Orders/**`, `tests/Helios.Api.Tests/Integration/Order/Orders/**` | 1 |
| 4 | **Etappe:** Etappen, Positionen, Adressen, Bedarf, Neuberechnung; Adapter für Artikel und Währung (Kurs über `GetExchangeRate`, Vertrag 5 VA-2) | `…Order.Application/Tasks/**`, `…Order.Application/Calculation/**`, `…Order.Api/OrderTasksController.cs`, `…Order.Api/OrderPositionsController.cs`, `src/Helios.Api/Integration/Order/Tasks/**`, `tests/…Order.Tests/Tasks/**`, `tests/Helios.Api.Tests/Integration/Order/Tasks/**` | 1, 2 |
| 5 | **Oberfläche Kern:** Liste, Kopf, Summen, Etappen, Positionen, Adressen, Bedarf, Textinhalte | `web/src/features/order/orders/*` (ohne Unterordner der Pakete 6 und 7), `web/src/features/order/orders/tasks/**` | Signaturen aus 8.3 (kann mit 3 und 4 beginnen) |
| 6 | **Ressourcen und Disposition:** Zuteilung, Belegung, Disponieren, Serie, Abfragen und Befehle für Disposition, Agentur, Rückmeldung, Rechnung, Lager | `…Order.Application/Assignments/**`, `…Order.Application/Scheduling/**`, `…Order.Application/Integration/**`, `…Order.Api/OrderAssignmentsController.cs`, `web/src/features/order/orders/resources/**`, `tests/…Order.Tests/Assignments/**` | 1, 2; für die Oberfläche 5 |
| 7 | **Zusatzreiter und Papiere:** International, Kalkulation (Anzeige), Schadenfall, Auftragspapiere | `…Order.Application/Carriers/**`, `…/Claims/**`, `…/Papers/**`, `…Order.Api/OrderCarriersController.cs`, `…/OrderClaimsController.cs`, `…/OrderPapersController.cs`, `web/src/features/order/orders/international/**`, `…/claims/**`, `…/papers/**`, `tests/…Order.Tests/Extras/**` | 1; Papiere: 4 und 6 |
| 8 | **Übernahme:** Importe und Exporte aus Abschnitt 7 | `tools/Helios.LegacyImport/Order*Import.cs`, `tools/Helios.LegacyImport/exports/order*.sql` | 1 |

`…Order.X` steht für `src/Modules/Helios.Modules.Order/Helios.Modules.Order.X`, andere Module
entsprechend. Paket 7 lässt sich in zwei Agenten teilen (International/Schadenfall und
Papiere); die Ordner überschneiden sich nicht.

Die Reihenfolge über alle drei Masken (Wellen 0 bis 4) steht im Vertrag, Abschnitt 6.

**Zuerst** gebaut sein muss Paket 1. **Erster nutzbarer Stand** nach den Paketen 1 bis 5:
Auftrag anlegen (mit Kunde und Bereich, sobald vorhanden mit Dossier) oder aus einer Offerte
übernehmen (sobald die Offerte `GetOfferSnapshot` und `MarkOfferOrdered` anbietet; bis dahin
belegt ein Test mit einem Stellvertreter des Ports die Übernahme), Etappen, Positionen,
Adressen und Bedarf erfassen, Summen sehen.

Gemeinsame Dateien ändert kein Paket (`DependencyInjection.cs`, `MenuCatalog.cs`,
`screens.tsx`, `Program.cs` der Übernahme, Projektdateien, Migrationen); jedes Paket nennt
die nötigen Zeilen im Bericht. Menükatalog: `["Order"] = "order.orders"` (der Schlüssel der
Maske in `menu.json` ist von Paket 3 nachzuprüfen).

### 8.2 Signaturen des Fundaments (Paket 1)

Domäne, Namensraum `Helios.Modules.Order.Domain.Orders`:

- Entitäten und Ids nach Abschnitt 3: `OrderEntry`/`OrderEntryId`, `OrderTask`/`OrderTaskId`,
  `OrderPosition`/`OrderPositionId`, `OrderTaskAddress`/`OrderTaskAddressId`,
  `OrderTaskRequirement`/`OrderTaskRequirementId`, `OrderTaskAssignment`/`OrderTaskAssignmentId`,
  `OrderCarrier`/`OrderCarrierId`, `OrderCarrierCalculationLine`, `OrderClaim`/`OrderClaimId`,
  `OrderClaimJournalEntry`, `OrderTotals`.
- Je Entität ein Datensatz für Eingaben (`OrderHeaderData`, `OrderTaskData`,
  `OrderPositionData`, `OrderTaskAddressData`, `OrderTaskRequirementData`,
  `OrderTaskAssignmentData`, `OrderCarrierData`, `OrderClaimData`) und die Fabrik
  `Create(…)` sowie `Update(…)`; Regeln als `BusinessRuleViolationException` mit Regelnamen
  `order.<bereich>.<regel>`.
- `OrderEntry`: `RaiseStatus(int)`, `ResetStatus(int)`, `SetExchangeRate(decimal)`,
  `MoveToDossier(Guid)`. `OrderTask`: `EnsureEditable()`, `EnsureDeletable()`,
  `RaiseStatus(int)`, `ResetToCaptured()`, `MarkScheduled()` (Status ≥ 25, gesperrt,
  Übertragungsstatus 1), `SetTimes(…)`. `OrderPosition`: `ApplyCalculation(PriceLineResult)`,
  `RaiseStatus(int)`, `SetInvoice(Guid?, int)`, `SetDeliveredQuantity(decimal)`.
  `OrderTotals`: `Apply(PriceTotals)` (beide Typen aus `Helios.Shared.Domain.Pricing`, Vertrag 4.2).
- Repositories (alle erfüllen `IRepository<T, TId>`): `IOrderEntryRepository` (zusätzlich
  `SearchAsync(OrderSearch, …)`, `ListByDossierAsync`, `ExistsNumberAsync`,
  `ListSubOrdersAsync`), `IOrderTaskRepository` (`ListByOrderAsync`, `NextNumberAsync`,
  `ListByDateAsync`), `IOrderPositionRepository` (`ListByOrderAsync`, `ListByTaskAsync`),
  `IOrderTaskAddressRepository`, `IOrderTaskRequirementRepository`,
  `IOrderTaskAssignmentRepository` (`ListByTaskAsync`, `ListBusyAsync`),
  `IOrderCarrierRepository`, `IOrderClaimRepository`, `IOrderTotalsRepository`.
- `IOrderNumberAllocator.NextAsync(int departmentNumber, CancellationToken)`.

Anwendung, Namensraum `Helios.Modules.Order.Application.Common`:

```csharp
public static class OrderPermissions
{
    public const string View = "order.orders.view";
    public const string Edit = "order.orders.edit";
    public const string Delete = "order.orders.delete";
    public const string Schedule = "order.orders.schedule";     // siehe Frage 4
}

/// Rechnet alle Positionen eines Auftrags und seine Summen neu und speichert sie
/// (Umsetzung: Paket 4). Aufrufer: jeder Befehl, der Kopfwerte der Rechnung oder Positionen ändert.
public interface IOrderRecalculator
{
    Task RecalculateAsync(OrderEntryId orderId, CancellationToken cancellationToken);
}

/// Prüft R-33 und R-34 und das Recht (Umsetzung: Paket 3).
public interface IOrderAccessGuard
{
    Task<Result> EnsureEditableAsync(OrderEntry order, CancellationToken cancellationToken);
}

/// Führt den Referenzauftrag nach (4.11). Paket 1 liefert eine Umsetzung ohne Wirkung.
public interface IReferenceOrderSync
{
    Task SyncTaskAsync(OrderTaskId taskId, CancellationToken cancellationToken);
}
```

Ports nach 6.1 im Ordner `Common/Ports/` (`IQuotationHandoverSource` mit
`QuotationHandover`, `IDossierDirectory`, `IItemCatalog`, `ICurrencyRates`,
`IDepartmentDirectory`, `ICustomerDirectory`) und je eine Ersatz-Umsetzung
`Unavailable<Port>` mit dem Verhalten aus 6.1. Die Registrierung der Ersatz-Umsetzungen
(`TryAdd`) und der Adapter nennt jedes Paket im Bericht.

### 8.3 Signaturen der übrigen Pakete

**Paket 2**, Namensraum `Helios.Modules.Order.Domain.Calculation` (keine Abhängigkeit zu
Entitäten):

```csharp
// Zeile, Summe, Fremdwährung, Rundung und MwSt.: gemeinsamer Rechenkern Helios.Shared.Domain.Pricing (Vertrag 4.2).
// Im Modul entfallen OrderPricing, OrderLineInput, OrderLineResult, OrderTotalsResult, OrderLineCalculator,
// OrderTotalsCalculator, OrderRounding und FreightUnits. Die Abbildung baut Paket 4 in …Order.Application/Calculation/:
public static class OrderPricingMapping
{
    public static PriceHeader ToPriceHeader(OrderEntry order, bool homeCurrencyIsChf);     // Stufen 2–4 aus dem Kopf
    public static PriceLine ToPriceLine(OrderPosition position, bool isOptionTask);        // Art über PriceLineKinds.FromItemGroup
}
public static class TaskTimeWindow
{
    public static (TimeOnly DepotFrom, TimeOnly DepotTo, TimeOnly CustomerFrom, TimeOnly CustomerTo) Normalize(…); // R-30
    public static decimal DepotHours(TimeOnly? from, TimeOnly? to);                                                 // R-09
}
public enum SeriesMode { Weekly, Monthly }
public static class SeriesDates
{
    public static IReadOnlyList<DateOnly> Build(DateOnly from, DateOnly to, IReadOnlySet<DayOfWeek> weekdays, int interval, SeriesMode mode);
}
// FreightUnits entfällt: web/src/lib/freightUnits.ts (Vertrag 5, V-07)
public static class OrderNumbering
{
    public const int BlockSize = 100_000;
    public static int Compose(int departmentNumber, int counter);
    public static (int First, int Last) Block(int departmentNumber);
}
public static class OrderStatusRules
{
    public const int Captured = 15, Ready = 20, Dispatched = 25, PaperPrinted = 26, Reported = 30;
    public static int Raise(int current, int target);
    public static bool IsTaskEditable(int status);   // 15..24
    public static bool IsTaskDeletable(int status);  // < 25
    public static bool IsOrderDeletable(IEnumerable<int> taskStatuses); // alle < 17
}
public static class LegacyResourceKey { public static (int Kind, int LegacyId)? Map(int resourceType, int resourceId); }
```

Tests des Pakets 2 belegen R-30, R-31, R-09, R-43 bis R-45, Nummer und Status. Die Regeln R-01
bis R-24, die Rundungsfälle 10.025 und 10.075 (F-02) und die Fälle F-01, F-03, F-05 belegen die
Tests des gemeinsamen Rechenkerns (Vertrag 4.5, T-01 bis T-30).

**Paket 3**, `Helios.Modules.Order.Application.Orders`; Route `api/v1/order/orders`,
Routenname `Orders.GetById`:

| Abfrage / Befehl | Route |
|---|---|
| `SearchOrders(OrderSearch)` → `PagedResult<OrderListItemDto>`; Filter: Text (Nummer, Titel, Referenz), Bereich, Sparte, Status, Kunde, Adresse, Dossier, Sachbearbeiter, Berater, Auftragsdatum von/bis, Etappendatum von/bis | `GET` |
| `GetOrder(Guid)` → `OrderDto` (Kopf, Version, Sperrgründe, Bearbeitbarkeit) | `GET {id}` |
| `ListOrderOptions(search, page, pageSize)`, `GetOrderOption(Guid)` | `GET options`, `GET options/{id}` |
| `CreateOrder(Guid? DossierId, Guid? QuotationId, Guid? CustomerId, Guid? DepartmentId, Guid? BranchId)` → Id | `POST` |
| `UpdateOrder(Guid Id, uint ExpectedVersion, OrderHeaderData Data)` | `PUT {id}` |
| `RefreshExchangeRate(Guid Id, uint ExpectedVersion)` | `POST {id}/exchange-rate` |
| `CopyOrder(Guid Id, Guid TargetDepartmentId, Guid? TargetBranchId, bool AsSubOrder)` → Id | `POST {id}/copy` |
| `MoveOrderToDossier(Guid Id, Guid DossierId)` → `IReadOnlyList<Guid>` (Ids der mitverschobenen Unteraufträge; Vertrag 2.4) | `POST {id}/move` |
| `DeleteOrder(Guid Id, uint ExpectedVersion)` | `DELETE {id}` |

Dazu `ListOrdersOfDossier(Guid)`, `ListOrdersOfQuotation(Guid)`, `ReconcileQuotationLinks`,
die Umsetzung `OrderAccessGuard` und im Host die Adapter `DepartmentDirectoryAdapter`,
`CustomerDirectoryAdapter`. Die Adapter `QuotationHandoverSourceAdapter` und
`DossierDirectoryAdapter` baut das Verbund-Paket V3-A in Welle 3 (Vertrag 6); Paket 3 baut dazu
die Angebote aus Vertrag 2.4 (`FindDossierIdsByOrderCriteria`, `GetDossierOrderFacts`,
`GetOrderCapabilities`, `IsCurrencyUsed`) und meldet in `DeleteOrder` die Freigabe der Offerte.

**Paket 4**, `Helios.Modules.Order.Application.Tasks`; Routen unter
`api/v1/order/orders/{orderId}`:

| Abfrage / Befehl | Route |
|---|---|
| `GetOrderTotals(Guid OrderId)` → `OrderTotalsDto` (mit Kurs, Kennzeichen «Kurs fehlt», wirksamer Gesamtbetrag) | `GET totals` |
| `ListOrderTasks`, `GetOrderTask`, `AddOrderTask`, `UpdateOrderTask(…, ExpectedVersion, OrderTaskData)`, `DeleteOrderTask`, `CopyOrderTask` | `GET/POST tasks`, `GET/PUT/DELETE tasks/{taskId}`, `POST tasks/{taskId}/copy` |
| `ListOrderPositions(TaskId)`; `AddOrderPositions(TaskId, IReadOnlyList<NewPosition>)` (Auswahl mehrerer Artikel; `NewPosition(ItemId, Quantity?, UnitPrice?, ItemSnapshot?)`); `UpdateOrderPosition(…, ExpectedVersion, Quantity, Factor, UnitPrice, UnitPriceForeign?, DiscountPercent)`; `DeleteOrderPosition`; `ApplyGroupDiscount(TaskId, GroupTypeNumber, Percent)` | `…/tasks/{taskId}/positions`, `…/positions/{positionId}`, `POST …/positions/discount` |
| Adressen und Bedarf: je `List`, `Add`, `Update`, `Delete` | `…/tasks/{taskId}/addresses`, `…/requirements` |

Dazu `OrderRecalculator` (Umsetzung von `IOrderRecalculator`), im Host die Adapter
`ItemCatalogAdapter` und `CurrencyRatesAdapter` (Kurs über `GetExchangeRate`, zentrale Vorarbeit
VA-2 des Vertrags; Paket 4 legt im Modul Finanzen nichts an). `OrderRecalculator` ruft
`PriceCalculator.Calculate` des gemeinsamen Rechenkerns.

**Paket 5**, Oberfläche: `OrderPage.tsx` (`export function OrderPage({ active, onDirtyChange }: ScreenProps)`),
`orderApi.ts`, `OrderList.tsx`, `OrderHeaderForm.tsx`, `OrderTotalsPanel.tsx`,
`OrderTextTabs.tsx`, `NewOrderDialog.tsx`, `extensions.ts`; im Unterordner `tasks/`:
`OrderTaskPanel.tsx`, `orderTaskApi.ts`, `PositionGrid.tsx`, `ItemPicker.tsx`,
`TaskAddressList.tsx`, `RequirementGrid.tsx`. Die Reiter der Pakete 6 und 7 hängen über
`extensions.ts` ein, ohne dass Paket 5 deren Dateien kennt:

```ts
export interface OrderTabProps { orderId: string; readOnly: boolean; onChanged: () => void }
export interface TaskTabProps { orderId: string; taskId: string; taskStatus: number; readOnly: boolean; onChanged: () => void }
export interface OrderTabExtension { key: string; title: string; component: (props: OrderTabProps) => JSX.Element }
export interface TaskTabExtension { key: string; title: string; component: (props: TaskTabProps) => JSX.Element }
export const orderTabs: OrderTabExtension[] = [];
export const taskTabs: TaskTabExtension[] = [];
```

Die Pakete 6 und 7 nennen die Einträge für `orderTabs` und `taskTabs` im Bericht.
Beschriftungen und Reihenfolge der Felder nach 2.2. Die sechs Positionslisten sind Reiter
mit Zähler im Titel (`X:1231-1253`).

**Paket 6:** `ListTaskAssignments`, `AddTaskAssignment`, `UpdateTaskAssignmentFunction`,
`DeleteTaskAssignment` (`…/tasks/{taskId}/assignments`); `ListBusyResources` (`GET
api/v1/order/assignments/busy?from=&to=&timeFrom=&timeTo=&kind=`); `ScheduleTask(TaskId,
ExpectedVersion)` (`POST …/tasks/{taskId}/schedule`); `CreateTaskSeries` (`POST
…/tasks/{taskId}/series`); im Ordner `Integration/` die Abfragen und Befehle aus 6.3.
Oberfläche: `resources/AssignmentPanel.tsx`, `AssignmentDialog.tsx`, `SeriesDialog.tsx`,
`assignmentApi.ts`.

**Paket 7:** Verkehrsträger (`…/{orderId}/carriers`, mit Kalkulationszeilen lesend unter
`…/carriers/{carrierId}/calculation`), Schadenfälle (`…/{orderId}/claims`, Journal lesend),
`BuildOrderPaper(TaskId, OrderPaperKind, bool MarkPrinted)` → PDF (`GET
…/tasks/{taskId}/papers/{kind}`), `OrderPaperFactory` (liefert `PrintDocument`).
Oberfläche: `international/InternationalTab.tsx`, `CalculationTab.tsx`, `claims/ClaimsTab.tsx`,
`papers/PaperMenu.tsx`.

**Paket 8:** `OrderImport`, `OrderTaskImport`, `OrderPositionImport`, `OrderTaskAddressImport`,
`OrderTaskRequirementImport`, `OrderTaskAssignmentImport`, `OrderCarrierImport`,
`OrderClaimImport`, `OrderNumberCounterImport`, `OrderLinkImport` mit den Befehlen aus
Abschnitt 7; Verarbeitung in Blöcken (Positionen: 1.39 Mio. Zeilen).

---

## 9. Weggelassen und Abweichungen

### 9.1 Weggelassen, weil unnötig (Stil Register Abschnitt D)

| Nr. | Bereich | Was | Begründung |
|---|---|---|---|
| W-01 | Auftrag | Aktion «Drucken» der Maske (`PrintOrder`) | abgeschaltet und ohne Ziel (`X:1653`, `X:1158`) |
| W-02 | Auftrag | «Neue Kopie anlegen» der Maske | abgeschaltet (`X:1646-1648`); kopiert wird im Dossier |
| W-03 | Auftrag | `tblOrderDocument`, `tblOrderWorkingPaper` | je 0 Zeilen; kein Gitter in der Maske |
| W-04 | Auftrag | Kopfspalten `IsExport`, `intCarrierType`, `strWordPath`, `IsShowInScheduling` | nicht in der Maske; `IsExport` und `intCarrierType` liest keine Prozedur über einen Auftrags-Alias (Suche über `P/`, `TR/`); `IsShowInScheduling` des Kopfs wird nur durchgereicht; Word-Dokumente entfallen (Reg. C-029) |
| W-05 | Auftrag | Bereich und Sparte je Etappe, Position, Bedarf, Zuteilung, Verkehrsträger | doppelt zum Kopf |
| W-06 | Auftrag | `tblOrderTaskFunctionLicense.intStatus` | nur von der eigenen Leseprozedur gelesen |
| W-07 | Auftrag | Bearbeiten der Kalkulationszeilen im Auftrag | wird im Original nie gespeichert (2.3) |
| W-08 | Auftrag | Zweige ohne Steuerelement (Entsperren, Stunden neu rechnen, Planungsdatum, Summen je Art, Ablehnungsgrund) | laut A13 3.12 nicht verdrahtet |
| W-09 | Auftrag | Prozeduren ohne Aufrufer (Liste in 2.3) | Reg. D-002; vor dem Weglassen nochmals geprüft |
| W-10 | Auftrag | Texte von Auftrag und Etappe in weiteren Sprachen | Arbeitssprache ist nur Deutsch (Reg. C-010) |
| W-11 | Auftrag | Protokolle `xst_trtOrder`, `xst_trtOrderTaskResource`, `xst_TransactionLog`, Schalter `xst_TriggerExecution` | technische Mittel der Trigger und der Disposition |
| W-12 | Auftrag | Menü Bearbeiten (Rückgängig, Ausschneiden, Einfügen, Editor öffnen) | Funktion des Browsers (Reg. D-020) |

### 9.2 Abweichungen und Berichtigungen (Stil Register Abschnitt A)

| Nr. | Bereich | Original | Nachbau |
|---|---|---|---|
| N-01 | Auftrag | Rechnen, Prüfen und Sperren nur im Client; gesperrte Etappen verwerfen Änderungen stillschweigend (F-08) | alles auf dem Server; Ablehnung mit Meldung |
| N-02 | Auftrag | Maske ohne Liste, Suche und «Neu»; über das Menü geöffnet bleibt sie leer | Liste mit Suche und Blättern auf dem Server; «Neu» mit Wahl des Dossiers |
| N-03 | Auftrag, Rechnen | 5-Rappen-Rundung der Zeile wird überschrieben; Rundung zur geraden Ziffer (F-01, F-02; Reg. B-003) | Zeile auf zwei Stellen, Summe kaufmännisch auf 5 Rappen bei Hauswährung CHF |
| N-04 | Auftrag, Rechnen | Faktor in der FW-Neuberechnung umgekehrt; Rabattbetrag zeigt nur Stufe 1; Gebühren uneinheitlich (F-03, F-04, F-05) | eine Formel für Zeile, Summe und Fremdwährung (4.1 bis 4.3) |
| N-05 | Auftrag, Fremdwährung | Kurs wird bei jeder Bearbeitung neu aus der Währungsliste gelesen und nicht gespeichert | Kurs am Auftragsdatum, am Kopf gespeichert, ausdrücklich aktualisierbar |
| N-06 | Auftrag, Preise | Kopie, Trigger und Lager suchen den Preis an der Liste statt an der Periode und die Kursperiode mit «oder» (F-06, F-07; Reg. A-005, A-047, A-048) | Preisfindung des Artikels, Kurs der gültigen Periode |
| N-07 | Auftrag, Position | Bezeichnung, Art und Kennzeichen des Artikels werden bei jedem Laden aus dem Artikelstamm gelesen | Momentaufnahme an der Position; spätere Änderungen am Artikel wirken auf bestehende Positionen nicht |
| N-08 | Auftrag, Nummer | Zähler ohne Schutz gegen gleichzeitige Vergabe und Überlauf des Blocks (F-11) | Zähler mit Sperre; Ablehnung beim Überlauf |
| N-09 | Auftrag, Übernahme aus Offerte | Dokumente der Offerte werden dem Auftrag umgehängt | Auftrag zeigt sie zusätzlich; die Offerte behält sie |
| N-10 | Auftrag, Serie | Datum nach dem Enddatum möglich; «sofort disponieren» ohne Prüfungen (F-09) | Enddatum gilt; jede Abschrift durchläuft «Disponieren» |
| N-11 | Auftrag, Löschen | ohne Meldung wirkungslos; Reste bleiben (F-10) | Meldung; vollständig |
| N-12 | Auftrag, Referenzauftrag | Nachführung über Trigger, die nur eine Zeile je Anweisung sehen | Regel der Domäne (4.11), gebaut nach Frage 1 |
| N-13 | Auftrag, Druck | Status nach Druck setzt der Client per eingebettetem SQL (laut A06 13) | Server setzt ihn beim Erzeugen des PDF mit `markPrinted` |
| N-14 | Auftrag, Texte | RTF je Sprache | Kopftexte, Beschreibung und Transportgut der Etappe formatiert nach `formatierte-texte.md`, übrige reiner Text; ein Text je Feld (Reg. C-018, C-010) |
| N-15 | Auftrag, «Disponieren» | sichtbar für die festen Rollen 1 und 37 | eigenes Recht (Frage 4) |
| N-16 | Auftrag, neuer Auftrag | fehlender Verkäufer wird durch eine feste Benutzernummer ersetzt (F-12) | bleibt leer |

---

## 10. Fragen an den Auftraggeber

Die Fragen stehen im Register als C-048 (Frage 1), C-038 (Frage 2), C-039 (Frage 3) und C-049
(Frage 4). Für die Fragen 2 und 3 gilt bis zur Antwort das Verhalten des Originals, je mit einem
Schalter im gemeinsamen Rechenkern (Vertrag 4.2, `PricingOptions`).

1. **Referenzaufträge:** Wird «Auftrag kopieren in einen anderen Bereich» noch gebraucht
   (ein Bereich beauftragt einen anderen; der zweite Auftrag wird bei jeder Änderung
   automatisch nachgeführt, 4.11)? Ohne diese Funktion entfallen die aufwendigste Regel und
   ihr Risiko. Bis zur Antwort baut Paket 3 nur das Kopieren im selben Bereich und den
   Unterauftrag.
2. **Optionen in der Summe:** Etappen mit dem Haken «Optionen» zählen im Original zur
   Auftragssumme, im Druck stehen sie getrennt (F-13). Soll die Summe des Auftrags Optionen
   enthalten (wie heute in der Maske) oder nicht (wie im Druck)? Die Antwort bestimmt die
   Beträge, die Rechnung und Dossier vom Auftrag lesen.
3. **Gesamtrabatt auf Gebühren:** Das Original rechnet einen Gesamtrabatt auch in
   Gebührenartikel hinein, die als rabattberechtigt markiert sind (F-05); der Nachbau tut
   vorerst dasselbe, in Auftrag und Offerte gleich. Soll der Gesamtrabatt auf Gebühren
   wirken oder nie? (Reg. B-001 führt es bei der Offerte als Unstimmigkeit.)
4. **Recht «Disponieren» in der Auftragsmaske:** Heute sehen den Knopf nur die Rollen 1 und
   37. Wer soll es im neuen System dürfen: alle, die die Maske «Disposition» ändern dürfen,
   oder ein eigenes Recht je Rolle?

Nicht gefragt, sondern als Annahme entschieden: Stichtag für Preis und Kurs ist das
Auftragsdatum (Reg. C-037); ein Auftrag gehört im Endausbau immer zu einem Dossier; die
Kopftexte sind formatiert; Doppelbelegungen von Ressourcen warnen, sperren aber nicht;
Bestandsprüfung und «hat Güter» folgen mit Lager und Mietkonto.
