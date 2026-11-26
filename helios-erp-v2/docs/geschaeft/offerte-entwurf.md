# Entwurf «Offerte» (Bauplan für die Geschäftsmaske)

Stand: 25.11.2026. Verbindlicher Bauplan für `Helios.Modules.Quotation` (Schema `quotation`).
Grundlage: `docs/geschaeft/_auftrag-entwurf.md`. Gebaut wird nach `docs/masken/_auftrag-maske.md`.

**Vertrag.** Für alles, was Dossier oder Auftrag betrifft (Schnittstellen, gemeinsame Datentypen, Rechenkern, Vorarbeiten, Reihenfolge des Baus), gilt `docs/geschaeft/geschaeftskern-vertrag.md` (kurz «Vertrag»); er geht diesem Entwurf vor. Die betroffenen Stellen sind angepasst und verweisen dorthin.

**Namen (Festlegung):** `Quotation` ist der Namensraum des Moduls. Die Entität der Offerte heisst
`Offer` (Tabelle `quotation.offers`), ihre Teile `OfferStage`, `OfferStageAddress`, `OfferPosition`,
`OfferCarrier`, `OfferCalculationLine`. Der Auftrag liegt in `Helios.Modules.Order` (Schema
`orders`), das Dossier als `Dossier` in `Helios.Modules.Project` (`project.dossiers`).

**Kürzel der Fundstellen** (alle unter `C:\Users\M Konrad\Desktop\Development\XS Analyzer\`):

| Kürzel | Pfad |
|---|---|
| `CTX` | `output/sys/XS_SYS_V250_Welti/contexts/Quotation.resolved.xml` |
| `TBL/` | `output/db/XS_ERP_V250_Welti/sql/tables/` |
| `SP/` | `output/db/XS_ERP_V250_Welti/sql/procedures/` |
| `QM` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsQuotationManager.cs` |
| `CM` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsCalculationManager.cs` |
| `BL` | `decompiled/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsQuotation.cs` |
| `BLX` | `decompiled_x/TestClient/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsQuotation.cs` (neuere Fassung mit Nachfassen) |
| `SVC/` | `decompiled_x/TestClient/XS2.QuotationRecalcService/XS2/QuotationRecalcService/` |
| `FW` | `decompiled/XS2.App.ReportingCS/XS2/App/ReportingCS/clsFillWord.cs` |
| `LLQ` | `decompiled/XS2.App.ReportingCS/XS2/App/ReportingCS/xsLLQuotationManager.cs` |
| `A14`, `A07`, `A09` | `output/analysis/framework/14-manager-quotation-calculation.md`, `07-…`, `09-…` |

**Kennzeichnung:** Eine Fundstelle ohne Zusatz ist für diesen Entwurf gelesen. «nach A14 §x» heisst:
aus der gegengeprüften Analyse übernommen, hier nicht erneut gelesen. «Annahme» heisst: nicht
belegt, nach den Grundsätzen entschieden. Vermutete Fehler sind aus dem Code gelesen und nicht an
Daten geprüft.

---

## 1. Zweck und Ablauf

1. Ein Sachbearbeiter erfasst zu einem Kunden (Adresse, wahlweise mit Kontaktperson) eine Offerte für einen Umzug, einen Transport, eine Lagerung oder einen Verkauf.
2. Die Offerte gliedert sich in Etappen (im Original «Bestellung»): Arbeitsschritte mit Datum, Zeit, Lade- und Abladeadressen; eine Etappe kann als Option gekennzeichnet sein.
3. Je Etappe wählt er Artikel aus sechs Arten (Dienstleistung, Verkauf, Miete samt Lagermiete, Gebühren, Pauschal National, Pauschal International); der Preis kommt aus der Preisliste der Offerte und lässt sich überschreiben.
4. Der Server rechnet Zeilenbeträge, Rabatt, Summe, MwSt. und die Fremdwährung; wahlweise gilt statt der Summe ein von Hand gesetzter Pauschalbetrag.
5. Für internationale Umzüge erfasst er Verkehrsträger (Möbelwagen, LCL, FCL, Luftfracht) und kalkuliert je Verkehrsträger die Kosten aus einem Kalkulationsschema mit Marge; grosse Beträge gibt ein Berechtigter frei.
6. Texte (Einleitung, Leistungen, Spezielles, Bemerkungen, Abschluss, Transportgut) schreibt er frei oder übernimmt sie aus Textblöcken.
7. Aus Offerte und Druckvorlage entsteht ein PDF, das er ansieht und dem Kunden mailt.
8. Bleibt eine Offerte ohne Antwort, legt das System nach der eingestellten Frist eine Kopie mit Zusatzrabatt an und mailt dem Kunden den Hinweis (Nachfassen).
9. Der Status zeigt den Stand: erfasst, nachgefasst, in Verhandlung, abgelehnt (mit Grund) oder Auftrag erfasst.
10. Aus der Offerte entsteht im Dossier ein Auftrag: Das Dossier verweist auf die Offerte, der Auftrag übernimmt Etappen, Adressen, Positionen, Verkehrsträger und Kalkulation; die Offerte wechselt auf «Auftrag erfasst».

---

## 2. Aufbau der Maske

### 2.1 Fenster, Menü, Suche

- Fenster «Offerte» / «Offertenverwaltung», 1200 × 900 (`CTX:1069`, `:1424`). Eine Offerte ist geladen; gewechselt wird über die Suche (F3) oder durch Aufruf mit einer Nummer aus einer anderen Maske (Parameter `RecordID`, Aktion `Search`/`LoadRecord`, `CTX:1029-1030`, `:907-927`).
- Menü Datei: Neu › Offerte, Neu › «Neue Kopie anlegen», Speichern, Drucken › «Drucken Word» und «Drucken L&L» (`CTX:1387-1398`). Menü Bearbeiten: Aktualisieren, Erweitert › «Kopiert die ausgewählten Bestellungen mit allen Untereinträgen» und «Kopieren Verkehrsträger mit Kalkulation», Suchen, Editor öffnen (`CTX:1402-1421`).
- Suchdialog `dlgSearch` (`CTX:1136-1252`): Bereich, Sparte, Offertennr. von/bis, Offertendatum von/bis, Status, Sachbearbeiter/Berater, Referenz, Volumen, Verkehrsträger, ETS/ETA Ort, Abgangs-/Ankunftshafen, Lade-/Abladeort, Kundenadressen zum Ankreuzen; Trefferliste mit Offertennr., Datum, Kunde, Betrag, Sachbearbeiter. Dahinter `usp_QUOT_GetQuotationList` (`CTX:673-697`), sortiert nach Datum absteigend (`SP/usp_QUOT_GetQuotationList.sql:321`).
- Bereich ist für Nicht-Administratoren in Maske und Suche gesperrt (`CTX:279-280`); die Suche ist auf den eigenen Bereich voreingestellt (`CTX:862`).

### 2.2 Reiter, Listen, Unterlisten

| Reiter / Bereich | Inhalt | Tabelle, Prozedur | Stufe | Fundstelle |
|---|---|---|---|---|
| **Allgemein** › Offerte › «Offerte» | Bereich/Sparte, Offertnr./Version, Titel, Status/Datum, Ablehnungsgrund und -text, Sachbearbeiter, Berater/Vermittler, Verkäufer, Volumen | `tblQuotation`, `usp_QUOT_GetQuotation` | Kern | `CTX:1480-1503` |
| … › «Reinigungsofferte/Relocation» | Reinigungsfirma (Adresse), Status (Typ 1244) | `tblQuotation` | Zusatz | `CTX:1506-1526` |
| … › «Objekt/Volumen» | Objekt (`strValue`) | `tblQuotation` | Zusatz | `CTX:1529-1541` |
| **Allgemein** › Kunde › «Allgemein» | Kundenadresse mit Kontakt und Kunde, Kontakt, Kontaktart (1226), Kontakt Datum, Versand (1217), Zahlungskondition (1273), Besichtigung mit Datum, Preisliste | `tblQuotation` | Kern | `CTX:1546-1585` |
| … › «Rechnungsadresse» | Firma/Account mit Kontakt | `tblQuotation` | Zusatz | `CTX:1588-1600` |
| … › «weitere Angaben» | Referenz, 2. Kontakt, Telefon, Mobil/Fax, E-Mail, Erreichbarkeit von/bis | `tblQuotation` | Zusatz | `CTX:1603-1637` |
| **Allgemein** › Währung und Beträge | Fremdwährung, Pauschal, Nettobetrag, Rabattbetrag, Gesamtbetrag (je CHF und FW), Gesamtrabatt % | `tblQuotation`; Rechnung in `QM` | Kern | `CTX:1642-1687` |
| **Allgemein** › Bestellung (Etappen) | Liste Nr./Datum (Von)/Bezeichnung; Formular Nr., «Optionen», Bezeichnung, Datum von/bis, Zeitraum, «Datum/Zeit (Text)» | `tblQuotationTask`, `usp_QUOT_GetQuotationTask` | Kern | `CTX:1698-1755` |
| … › Details (sechs Unterreiter) | Dienstleistung (Stunden), Verkauf, Miete (Periode), Gebühren (ohne Rabatt), Pauschal (National), Pauschal (International); Spalten Artikel, Menge, Preis, Rabatt, Gesamt; Leiste «Auswahl», «Fremdwährung», Rabatt % + Rechner | `tblQuotationDetail`, `usp_QUOT_GetQuotationDetail`, `usp_ITEM_GetItemList` | Kern | `CTX:1757-1840` |
| … › Adressen (Liste/Detail) | Typ (1106: 1 Ladeadresse, 2 Abladeadresse), Firma, Name, Vorname, Strasse 1/2, PLZ/Ort, Land, Telefone, Stockwerk, Distanz, Lift, Bemerkung; «Übernehmen» aus Adressstamm | `tblQuotationAddress`, `usp_QUOT_GetQuotationAddress` | Kern | `CTX:1842-1976` |
| … › «weitere Angaben» der Etappe | formatierte Beschreibung | `tblQuotationTask.intText2_tx_key` | Kern | `CTX:1981-1982` |
| **Textinhalte** | Einleitung, Unsere Leistungen, Ihre Leistungen, Spezielles, Bemerkungen, Abschluss, Transportgut, Interne Notizen (RTF) | `tblQuotation.intText1…7_tx_key` → `tblTextDetail`; `strNotes` | Kern | `CTX:2007-2031`; Zuordnung `SP/usp_QUOT_GetQuotation.sql:170-191` |
| **Anhänge / Dokumente** | oben Anhänge zum Ankreuzen; unten Dokumentablage (`DocumentBox`, Anwendung 78) | oben `tblAttachment` ⨝ `tblQuotationDocument`; unten `tblDocument`, `tblDocumentGroup` | oben tot, unten Zusatz | `CTX:2035-2084`; `SP/usp_QUOT_GetQuotationDocument.sql:51-79` |
| **International** | drei Agenten (Buchung, Absender, Empfänger); Verkehrsträger: Art (1240), Reederei, Laufzeit, Volumen/Gewichte, Collis, Abhol-/Liefer-/Packdatum, Fluglinie, Schiff, AWB, B/L, Plombe, Container, ETS/ETA, zwei Textfelder, Liftvans, Skyboxen | `tblQuotation` (Agenten), `tblQuotationCarrier` | Kern (international) | `CTX:2086-2251` |
| **International Kalkulation** | Verkehrsträger mit «Drucken», Beträgen, «Aktiv», «genehmigt»; Kalkulationszeilen; Kalkulationsschema «Hinzufügen», «neue Zeile» | `tblQuotationCarrier`, `tblQuotationCalculation`, `usp_QUOT_NewQuotationCalculation`, `usp_QUOT_GetQuotationCalculation`; Rechnung in `CM` | Kern (international) | `CTX:2255-2351` |

Mengen: 68'785 Offerten, 110'886 Etappen, 506'195 Positionen, 141'426 Etappenadressen, 38'098 Verkehrsträger, 168'979 Kalkulationszeilen (`TBL/tblQuotation*.sql`, je Zeile 2). Alle Reiter ausser den oberen Anhängen tragen also Daten.

### 2.3 Dialoge

| Dialog | Zweck | Fundstelle |
|---|---|---|
| `dlgSearch` | Suche, siehe 2.1 | `CTX:1136-1252` |
| `selQuotationDetail1…7` | Artikelauswahl je Art, mehrere ankreuzen; überträgt Artikel, Text, Preis, «Rabatt berechtigt», «Pauschalpreis» | `CTX:1253-1306` |
| Vorlagenwahl beim Druck (`dlgSelectPrintTemplate`) | Druckvorlage wählen, Kästchen «Mail» | `BL:660-680` |
| Etappenwahl in der Kalkulation (`dlgQuotationTask`) | Etappen wählen, deren Positionen die Kostenzeile füllen | nach A14 §6.2 (`CM:408-449`) |
| Editor mit Textblock-Baum | «Editor öffnen»; fügt den gewählten Textblock als Kopie ein | `decompiled/ctlFullRTFeditor/ctlFullRTFeditor/frmMain.cs:7534`, `:7813`, `:7884` |

### 2.4 Aktionen des Originals

| Aktion | Was geschieht | Fundstelle |
|---|---|---|
| Neu | Kopf mit Vorgaben: Version 1, Status 1, Datum und Kontaktdatum heute, Sachbearbeiter = Benutzer, Bereich des Benutzers, Berater und Verkäufer aus fest hinterlegten Benutzernummern je Firma, Zahlungskondition 2 nur für Bereich 49 | `CTX:26-45` |
| Speichern | generisches Speichern aller Tabellen; die Nummer wird erst jetzt vergeben, wenn sie leer ist | `CTX:952-972` |
| Neue Etappe / Adresse / Verkehrsträger / Kalkulationszeile | Vorgaben siehe Abschnitt 5 | `CTX:66-100`, `:192-234` |
| Position löschen | löst sofort «Speichern» der ganzen Offerte aus | `CTX:1762` (`UserDeletedRows` → `Save`) |
| Neue Kopie | `usp_QUOT_CopyQuotation` | `CTX:46-65` |
| Kalkulation «Hinzufügen» | Verkehrsträger speichern, `usp_QUOT_NewQuotationCalculation`, neu laden | `CTX:797-829` |
| Drucken Word / L&L | speichern, dann `PrintQuotation` bzw. `PrintQuotationLL` | `CTX:440-491` |
| Aktualisieren | lädt Listen und Offerte neu, dazu Freigabegrenze (`usp_COMM_GetUserAuditRole`, Anwendung 78) und Dokumente | `CTX:492-669` |

### 2.5 Tot oder stillgelegt

| Was | Beleg |
|---|---|
| Obere Liste «Anhänge»: liest `tblAttachment` (2 Zeilen, Maske «Anhänge verwalten» ausgebaut, D-033). Die Leseprozedur legt je Offerte und Anhang von selbst Zeilen in `tblQuotationDocument` an (4'823 Zeilen). | `SP/usp_QUOT_GetQuotationDocument.sql:70-79`, `:118-148`; `TBL/tblAttachment.sql:2` |
| «Drucken Word» (Word-Vorlagen im Netzwerk) | entfällt nach C-029; Ablauf in A09 §5.1 |
| Felder `visible="false"`: Offertenerfolg (Typgruppe 1515 fehlt in den Typen), Barrechnung, Projektrabatt, Skonto, Allg. Abzug | `CTX:1500-1501`, `:1668`, `:1682-1687`; nach A14 §10.1 |
| Spalten ohne Feld in der Maske: `intOrderTyp`, `strResponsiblePerson`, `IsExport`, `IsNotAccepted`, `intCarrierType`, `decWeightKg`, `decWeightLbs`, `dtmPickupDate`, `dtmDeliveryDate`, `dtmPackingDate`, `intNoOfCollis`, `strDuration` (Kopf; dieselben Angaben stehen am Verkehrsträger) | `TBL/tblQuotation.sql:9`, `:31-32`, `:63`, `:67`, `:74-80` gegen `CTX:1480-1687` |
| `xsQuotationExtGrid`, `xsQuotationExtManager`, `QuotationDialogForm` | in keinem Context verdrahtet (nach A14 §1) |
| `PrintQuotationWithSort` | kein Befehl, Prozedur fehlt (nach A07 §2.3) |
| `W8sp_QUOT_*` (Mobilgerät), `usp_SYST_CorrectQuotationDetailDiscount`, `usp_SYST_UpdTextKeyCreateMissingText` | ohne Aufrufer (Kopfzeilen der Dateien; nach A14 §4.8, §10.3) |
| Luftfracht-Volumengewicht in `QM` | die Spalten `decWeightM3`, `decWeightAirM3`, `decWeightChargableKg` gibt es in `TBL/tblQuotationCarrier.sql:7-58` nicht; der Code prüft `Columns.Contains` (`QM:1632-1648`) |

---

## 3. Datenmodell für den Nachbau

### 3.1 Übersicht

Alle Entitäten sind mandantengebunden, tragen `LegacyId` (alter Schlüssel) und werden weich gelöscht. Gespeichert wird in kleinen Schritten: der Kopf mit «Speichern» (Versionsmarke des Kopfs), jede Zeile einer Unterliste für sich und sofort (eigene Versionsmarke je Zeile). So ändert eine Position nie die Zeile `offers`, und ein offenes Kopfformular veraltet nicht (A-006, A-009; Muster «Zeiträume sofort speichern», C-036).

| Entität | Tabelle | Paket | Alt |
|---|---|---|---|
| `Offer` (Aggregat: Kopf, Texte) | `quotation.offers` | 1 | `tblQuotation` |
| `OfferStage` (Teil von `Offer`) | `quotation.offer_stages` | 1 | `tblQuotationTask` |
| `OfferStageAddress` (Teil von `Offer`) | `quotation.offer_stage_addresses` | 1 | `tblQuotationAddress` |
| Zähler | `quotation.offer_number_counters` | 1 | `xst_AutoId` |
| `OfferEvent` (Journal) | `quotation.offer_events` | 1 | Adressjournal (Kontext 10) |
| `OfferOrderLink` | `quotation.offer_order_links` | 7 | `tblOrder.intQuotationID` |
| `OfferPosition` (eigene Wurzel) | `quotation.offer_positions` | 2 | `tblQuotationDetail` |
| `OfferTotals`, `OfferVatTotal` | `quotation.offer_totals`, `quotation.offer_vat_totals` | 2 | Betragsfelder von `tblQuotation`; MwSt. neu |
| `OfferCarrier` (eigene Wurzel) | `quotation.offer_carriers` | 3 | `tblQuotationCarrier` |
| `OfferCalculationLine` (Teil von `OfferCarrier`) | `quotation.offer_calculation_lines`, `…_line_stages` | 3 | `tblQuotationCalculation` |
| `OfferFollowUp` | `quotation.offer_follow_ups` | 5 | neu (Ausgang und Protokoll des Nachfassens) |

### 3.2 `Offer`

| Feld | Typ | Pflicht | Herkunft (`TBL/tblQuotation.sql`) |
|---|---|---|---|
| `Number` | string(50) | ja, je Mandant eindeutig | `strQuotationNo` :8 |
| `EditionNumber` («Version») | int ≥ 1 | ja, Vorgabe 1 | `intVersion` :22 |
| `Title` | string(500) | nein | `strQuotationTitle` :23 |
| `StatusNumber` | int (Typgruppe 1092) | ja, Vorgabe 1 | `intOrderStatus` :10 |
| `DeclineReasonNumber`, `DeclineText` | int? (Typgruppe 1214), string(255) | nur bei Status 11 | `intNotAcceptType` :64, `strNotAcceptText` :65 |
| `OfferDate` | DateOnly | ja | `dtmQuotationDate` :24 |
| `FirstContactDate` | DateOnly? | nein | `dtmFirstContactDate` :25 |
| `IsSurveyRequired`, `SurveyDate` | bool, DateOnly? | Datum nur mit Kennzeichen | `IsVisitRequired` :52, `dtmSurveyDate` :26 |
| `DepartmentId`, `BranchId` | Guid, Guid? | Bereich ja | `intCompDepID` :85, `intCompDepBraID` :86 |
| `ClerkUserId` (Sachbearbeiter) | Guid | ja | `intQuotationUserID` :28 |
| `ConsultantUserId` (Berater/Vermittler) | Guid | ja (`mandatory`, `CTX:1497`) | `intExternalUserID` :29 |
| `SalesUserId` (Verkäufer) | Guid? | nein | `intAccountManagerUserID` :30 |
| `CustomerId`, `AddressId`, `ContactId` | Guid? | Adresse ist Pflicht für Druck und Mail | `intCustomerID` :11, `intAddrID` :12, `intAddrDID` :13 |
| `InvoiceAddressId`, `InvoiceContactId` | Guid? | nein | :14-15 |
| `BookingAgentAddressId/ContactId`, `OriginAgent…`, `DestinationAgent…` | Guid? | nein | :16-21 |
| `ContactPerson1/2`, `ContactPhone1/2`, `ContactMobile`, `ContactFax`, `ContactEmail` | string(255/255/50/50/50/50/254) | nein | :43-49 |
| `ReachableFrom`, `ReachableTo` | TimeOnly? | nein | `dtmContactTime1/2` :50-51 |
| `ContactTypeNumber`, `DeliveryTypeNumber`, `PaymentTermNumber` | int (Typgruppen 1226, 1217, 1273); 0 = leer | nein | :53, :54, :82 |
| `Reference` | string(100) | nein | `strCustomerOrderNo1` :27 |
| `VolumeText`, `ObjectText` | string(4000) | nein | `strVolume` :81, `strValue` :83 |
| `Language` | string(2): de, fr, it, en | ja | neu; Vorgabe Sprache der Kundenadresse (Original bestimmt sie beim Druck: `SP/usp_QUOT_WORD_InitQuotation.sql:350-358`) |
| `PriceListId` | Guid? | nein | `intPriceID` :68 |
| `CurrencyId`, `ExchangeRate` | Guid? (leer = Hauswährung), decimal (Stellen wie `ExchangeRate.RateDecimals` im Modul Finanzen) | Kurs > 0, wenn Währung gesetzt | `intCurrencyID` :34; Kurs neu (4.5) |
| `IsFlatRate`, `FlatTotal`, `FlatTotalForeign` | bool, decimal(18,2) | Betrag > 0 bei Pauschal | `IsFlatRate` :35, `decGrossFlatRate(FC)` :38, :41 |
| `DiscountPercent` | decimal(5,2), 0–100 | nein | `decDiscount` :42 |
| `CleaningCompanyAddressId`, `CleaningStatusNumber` | Guid?, int (Typgruppe 1244) | nein | :69-70 |
| `IntroText`, `OurServicesText`, `YourServicesText`, `SpecialText`, `RemarksText`, `ClosingText`, `FreightText` | formatierter Text, je ≤ 200'000 Zeichen | nein | `intText5`, `1`, `2`, `3`, `4`, `6`, `7_tx_key` :55-61 (Zuordnung `SP/usp_QUOT_GetQuotation.sql:170-189`) |
| `InternalNotes` | reiner Text ≤ 20'000 | nein | `strNotes` :62 |
| `FollowUpOfOfferId`, `FollowUpSequence`, `FollowedUpAt` | Guid?, int?, DateTimeOffset? | – | neu (Nachfassen) |
| `OrderedAt` | DateTimeOffset? | – | neu (Umwandlung) |

Nicht im Modell: siehe 2.5 und Abschnitt 9.

### 3.3 `OfferStage` und `OfferStageAddress`

`OfferStage` (`TBL/tblQuotationTask.sql`): `Number` (int, je Offerte eindeutig, höchste + 1; :10), `Name` (string(255); Text 1, `SP/usp_QUOT_GetQuotationTask.sql:78-79`), `DescriptionText` (formatiert; Text 2, `:81-82`), `DateFrom`, `DateTo` (DateOnly?; 01.01.1900 = leer, `CTX:74-75`), `TimeFrom`, `TimeTo` (TimeOnly?; 00:00 = leer, `QM:1474-1489`), `DateTimeText` (string(500), «Datum/Zeit (Text)», `CTX:1754-1755`), `IsOption` (bool; :19). Weggelassen: `intStatus` (:9, wird nur bei der Umwandlung auf 15 gesetzt), `dtmPlannedDate` (:18, kein Feld in der Maske).

`OfferStageAddress` (`TBL/tblQuotationAddress.sql`): `StageId`, `TypeNumber` (Typgruppe 1106; 1 Ladeadresse, 2 Abladeadresse: `SP/usp_QUOT_GetQuotationList.sql:167`, `:171`), `SortOrder`, `CompanyName`, `Name`, `FirstName`, `Street1`, `Street2`, `Zip`, `City` (je string(200)), `CountryId` (Guid?), `Phone1`, `Phone2`, `Mobile` (string(50)), `Floor`, `Distance`, `Elevator` (string(200)), `Remarks` (reiner Text ≤ 4000). Die Adresse ist eine Abschrift; «Übernehmen» kopiert Name, Vorname, Strasse (Adresszeile 2 → Strasse 1, Zeile 3 → Strasse 2), PLZ, Ort, Land, Telefone aus dem Adressstamm (`QM:1443-1451`).

### 3.4 `OfferPosition`, `OfferTotals`, `OfferVatTotal`

`OfferPosition` (`TBL/tblQuotationDetail.sql`):

| Feld | Typ | Herkunft |
|---|---|---|
| `OfferId`, `StageId` | Guid | :8-9 |
| `Kind` | `PriceLineKind` des Rechenkerns (Vertrag 4.2; in diesem Entwurf sonst `OfferPositionKind` genannt) (1 Verkauf, 2 Dienstleistung, 3 Miete, 31 Lagermiete, 4 Gebühren, 6 Pauschal National, 7 Pauschal International, 0 Übrige) | neu, festgehalten beim Einfügen. Original: Art des Artikels zur Laufzeit (`SP/usp_QUOT_GetQuotationDetail.sql:71`, `:109-110`); Lagermiete aus `tblItemGroup.IsWarehouseRent` nur im Druck (`SP/usp_QUOT_WORD_InitQuotation.sql:749-753`) |
| `SortOrder` | int | neu; Original lädt nach Schlüssel, druckt nach Artikelnummer (nach A14 §5; `SP/usp_QUOT_WORD_InitQuotation.sql:797`) |
| `ItemId` | Guid | `intItemID` :10 |
| `ItemNumber`, `ItemName`, `UnitNumber`, `IsDiscountAllowed`, `IsFlatPrice`, `VatCodeId` | string(50), string(500), int, bool, bool, Guid? | neu als Abschrift beim Einfügen (Sprache der Offerte). Original liest Text und Schalter bei jedem Laden aus dem Artikel (`SP/usp_QUOT_GetQuotationDetail.sql:69`, `:104-105`) |
| `Period` (Stunden bzw. Periode) | decimal(10,2) | `decHRPeriod` :11 |
| `Quantity` | decimal(10,2) | `decQty` :12 |
| `UnitPrice`, `UnitPriceForeign` | decimal(18,2) | :13-14 |
| `DiscountPercent` | decimal(5,2) | :15 |
| `NetAmount`, `DiscountAmount`, `TotalAmount` | decimal(18,2) | `decNetAmount` :16, `decDiscAmount` :17, `decGrossAmount` :21 |
| `NetAmountForeign`, `DiscountAmountForeign`, `TotalAmountForeign` | decimal(18,2) | :22, :23, :27 |

`OfferTotals` (eine Zeile je Offerte): `SubtotalAmount` (alt `decNetFlatRate`), `DiscountAmount` (`decDiscAmount`), `TotalExclVat` (`decGrossFlatRate`), `VatAmount`, `TotalInclVat` (beide neu), `SubtotalForeign`, `DiscountForeign`, `TotalExclVatForeign`, `IsLegacySnapshot` (wahr = Beträge stammen aus der Übernahme und sind noch nicht neu gerechnet), `CalculatedAt`. `OfferVatTotal`: `OfferId`, `VatCodeId`, `RatePercent`, `BaseAmount`, `VatAmount`.

### 3.5 `OfferCarrier` und `OfferCalculationLine`

`OfferCarrier` (`TBL/tblQuotationCarrier.sql`): `SortOrder` :10, `CarrierTypeNumber` (Typgruppe 1240) :9, `Description` :50, `ShippingAddressId/ContactId` :11-12, `Duration` :36, `VolumeM3`, `VolumeCuft`, `WeightCuft`, `WeightKg`, `WeightLbs` :27-31, `CollisCount` :35, `PickupDate`, `DeliveryDate`, `PackingDate` :32-34, `Airline` :23, `ShipName` :24, `Awb` :22, `BillOfLadingNo` :14, `SealNo` :15, `ContainerNo` :16, `EtsDate`, `EtsCity`, `EtaDate`, `EtaCity` :17-20, `ChargeableWeightText` (alt `strPortOfDeparture` :26), `MotorVehicleText` (alt `strPortOfArrival` :25), `LiftvanCount` :13, `SkyboxCount` :21, `IsPrint`, `IsActive`, `IsApproved` :47-49, dazu `ApprovedByUserId`, `ApprovedAt` (neu) und die gerechneten Summen `CostAmount`, `MarginPercent`, `MarginAmount`, `SalesAmount`, `ExtrasSalesAmount`, `VatAmount`.
Die beiden Textfelder sind in der Maske mit «Chargeable weight(lbs)» und «Motor-Fahrzeug» beschriftet (`CTX:2214-2217`) und werden so gedruckt (`FW:932`, `:936`); der Nachbau benennt sie nach dem Inhalt (Muster A-027).

`OfferCalculationLine` (`TBL/tblQuotationCalculation.sql`): `CarrierId`, `Kind` (`CalculationLineKind` 0 Kosten, 1 Profit, 2 Total; alt `intProfitOrTotal` :33), `TemplateLineId` (Guid?; A-039, alt `intCalculationDID` :10), `SortOrder` :37, `Description` (string(500)) :11, `AgentCustomerId` (Guid?) :12, `CurrencyId` (Guid?) :14, `ExchangeRate` (Stellen wie im Modul Finanzen; alt `decRate decimal(10,2)` :18), `CalcCode` (string(50)) :16, `Quantity` (10,2) :17, `PriceForeign` (18,4; alt 18,2 :19), `AmountForeign` :20, `Price` (18,4) :21, `Amount` :22, `MarginPercent` :23, `MarginAmount` :25, `IsMarginPercentManual`, `IsMarginAmountManual` :24, :26, `SalesPrice` (18,4) :27, `SalesAmount` :28, `VatCodeId` :29, `VatRatePercent` (neu), `VatAmount` :30, `ActualQuantity`, `ActualAmount` :31-32 (reine Eingaben, gehen in den Auftrag), `IsIncluded` (alt `IsOption` :34), `CostSource` (0 von Hand, 1 Dienstleistung, 2 Verkauf; alt `IsServiceItem`, `IsSellItem` :35-36).
`quotation.offer_calculation_line_stages` (`LineId`, `StageId`): welche Etappen eine Zeile mit `CostSource` 1 oder 2 füllen (ersetzt den Filtertext in `strSupplier` :13, nach A14 §6.2).

### 3.6 Statusmodell

Status ist eine Typnummer der Gruppe 1092 «Auftragsstatus», die Offerte und Auftrag teilen (`CTX:317-324`, `:1489`; Werte nach A14 §10.2 aus `output/analysis/type_master.json:1991-2116`).

| Nr. | Bezeichnung | Wer setzt | Beleg |
|---|---|---|---|
| 1 | Offerte erfasst | Vorgabe bei Neu und Kopie | `CTX:34` |
| 2 | Offerte kopiert mit % | nur das Nachfassen, auf Original und Kopie | `SP/usp_QUOT_RECA_CopyQuotationWithRecalculation.sql:116`, `:140` |
| 3 | Offerte in Verhandlung | Benutzer | Typliste |
| 10 | Dossier eröffnet | niemand: der Wert gehört zum Dossier, und das Dossier setzt keinen Status der Offerte (Vertrag 2.9, Entscheid 5); er bleibt nur bei übernommenen Offerten stehen | Typliste |
| 11 | Offerte abgelehnt | Benutzer; schaltet Ablehnungsgrund und -text frei | `QM:1066-1085`, `:1405-1408` |
| 14 | Vorerfasst/Reserviert | Benutzer | Typliste |
| 15 | Auftrag erfasst | Umwandlung in einen Auftrag; Benutzer | `SP/usp_ORDE_CopyQuotationToOrder.sql:476-479` |

Regeln des Nachbaus (Server):

1. Von Hand wählbar sind 1, 3, 11, 14, 15. 2 setzt nur das Nachfassen, 10 setzt niemand (Vertrag 2.9); 15 setzt als Folge allein `MarkOfferOrdered`. Die Werte 21–50 gehören zum Auftrag; sie sind in der Offerte nicht wählbar, bleiben bei übernommenen Offerten aber stehen (Original: die Auswahl bietet alle Werte, `CTX:1489`). Annahme.
2. `DeclineReasonNumber` und `DeclineText` sind nur bei Status 11 erlaubt und werden beim Verlassen von 11 geleert (`QM:1079-1083`).
3. Auswertungen des Originals lesen: < 11 offen, = 11 abgesagt, > 14 erhalten (nach A14 §10.2, `usp_RPLL_1000_GetQuotationSuccuss`). Die Nummern bleiben deshalb unverändert.
4. Eine umgewandelte Offerte (`OrderedAt` gesetzt) und eine gelöschte sind schreibgeschützt; möglich bleiben Kopie, Druck und Statuswechsel. Der Schreibschutz endet, wenn der letzte Auftrag der Offerte gelöscht wird (`ReleaseOfferOrder`, Vertrag 2.2). Das Original kennt keinen Schreibschutz (nach A14 §10.2). Abweichung, Abschnitt 9.

### 3.7 Nummernvergabe

Original (`SP/usp_QUOT_NO_GetQuotationNo.sql:34-48`): Zählername = Abkürzung des Bereichs + Jahr des Tagesdatums; nächster Stand aus `xst_AutoId`; liegt er unter 1000, wird er auf 1001 gesetzt; Nummer = Zählername + «-» + Stand (Beispiel im Register: `3002026-1878`). Der Parameter Sparte wird nicht gebraucht (`:21`). Vergeben wird erst beim Speichern (`CTX:954`).

Nachbau:

- `OfferNumbers.CounterName(abbreviation, year)` und `OfferNumbers.Format(counterName, running)` als reine Funktionen (dieselbe Regel steht in `DepartmentNumberRanges` des Moduls Systemverwaltung; über die Modulgrenze wird sie nicht aufgerufen).
- `IOfferNumberAllocator.NextAsync(abbreviation, year)`: eine Anweisung auf `quotation.offer_number_counters (tenant_id, counter_name, last_number)` nach dem Muster `AgencyResourceNumberAllocator`: neuer Stand = Grösstes aus «Zähler + 1», «höchste vergebene laufende Nummer dieses Zählernamens + 1» und 1001. Zwei gleichzeitige Aufrufe erhalten verschiedene Nummern (Grundsatz 2 des Registers).
- Vergeben wird beim Anlegen auf dem Server; das Jahr ist das Jahr des Anlegens. Eine verworfene Offerte hinterlässt eine Lücke (im Original entsteht die Lücke nicht, weil vor dem ersten Speichern keine Nummer gezogen wird).
- Nachfass-Kopie: Nummer des Originals + «-» + n; n = höchste Folge der Kopien desselben Originals + 1 (`FollowUpSequence`). Original: `SP/usp_QUOT_RECA_CopyQuotationWithRecalculation.sql:70-82`.

### 3.8 Eindeutige Regeln und Modulgrenzen

- `(tenant_id, number)` eindeutig unter nicht gelöschten Offerten; `(tenant_id, legacy_id)` eindeutig je Tabelle; `(offer_id, number)` eindeutig unter nicht gelöschten Etappen.
- Derselbe Artikel steht je Etappe und Art höchstens einmal (Regel im Befehl, kein Index: Altdaten können Doppel enthalten). Original: der Auswahldialog legt vorhandene Artikel nicht doppelt an (nach A14 §3.3).
- Nur als Id geführt: Bereich, Sparte, Benutzer, Kunde, Adresse, Kontaktperson, Land, Preisliste, Währung, Artikel, MwSt.-Code, Zeile des Kalkulationsschemas (gleiches Modul), Agent-Kunde, Auftrag. Typwerte als Nummer (`int`).

---

## 4. Regeln und Rechnungen

Geld ist `decimal`. Gerundet wird kaufmännisch (`MidpointRounding.AwayFromZero`): `R2(x)` auf zwei Stellen, `R5(x)` auf 5 Rappen. Der Client des Originals rundet «zur geraden Ziffer» (`decimal.Round(x*2,1)/2`, `QM:668`, `:847`), die Datenbank kaufmännisch (nach A14 §4.5); der Nachbau rundet überall kaufmännisch. Zeile, Summe, Fremdwährung und MwSt. rechnet der gemeinsame Rechenkern `Helios.Shared.Domain.Pricing` (Vertrag 4); 4.2 bis 4.5 beschreiben ihn aus Sicht der Offerte, bei Abweichung gilt der Vertrag.

### 4.1 Preisfindung beim Einfügen einer Position

| Schritt | Nachbau | Original |
|---|---|---|
| Preisliste | `Offer.PriceListId`; ist sie leer, die Standardpreisliste der Firma | `usp_QUOT_GetQuotation` liefert ersatzweise die Preisliste der Firma (`SP/usp_QUOT_GetQuotation.sql:199`); die Artikelliste wird mit der Preisliste der Offerte geladen (`CTX:714-722`) |
| Stichtag | `Offer.OfferDate` (C-037) | Tagesdatum (`SP/usp_ITEM_GetItemList.sql:120`) |
| Suche | `PriceFinder` über `FindItemPrice(ItemId, Date, Quantity, PriceListId, FallbackPriceListId, ExchangeRate)`: Liste → Periode am Stichtag → Standardliste → 0 (A-046) | `udf_ITEM_GetItemPrice` |
| Fremdwährung | `UnitPriceForeign = R2(UnitPrice / Kurs)`, voller Kurs (A-047) | Client: `QM:757` (teilt); Prozedur: Kurs in `decimal(10,2)` und vervielfacht (`SP/usp_ITEM_GetItemList.sql:44`, `:135`), der Wert wird nicht übernommen (nach A14 §3.3) |
| Danach | Der Preis ist eine Abschrift und frei überschreibbar. Ein Wechsel der Preisliste oder des Datums bepreist vorhandene Positionen nicht neu. | wie Nachbau (nach A14 §3.3) |

Artikelauswahl: nur aktive Artikel der gewählten Art, keine Hilfsartikel (`SP/usp_ITEM_GetItemList.sql:164-168`); im Nachbau `SearchItemOptions(GroupTypeNumber, IncludeHelperItems: false, Language)`.

Vorgaben einer neuen Position: Menge 1 (`QM:1234`); Dienstleistung: Stunden = Zeit bis − Zeit von der Etappe, sonst 0 (`QM:1239-1253`); Miete und Lagermiete: Periode 1 (`CTX:140`); übrige Arten: Periode 0, ohne Wirkung.

### 4.2 Positionsrechnung

Bezeichner: `q` Menge, `h` Periode, `p` Preis, `pf` Preis in Fremdwährung, `r` Rabatt der Zeile, `R` Gesamtrabatt des Kopfs.

```
f   = h      wenn Art ∈ {Dienstleistung, Miete, Lagermiete} und nicht «Pauschalpreis»
f   = 1      sonst                                                (QM:808-822)
N   = R2(q × f × p)          NF = R2(q × f × pf)                  Netto
r*  = wirksamer Rabatt nach Tabelle unten
D   = R2(N × r* / 100)       DF = R2(NF × r* / 100)               Rabattbetrag
T   = N − D                  TF = NF − DF                         Zeilentotal (alt decGrossAmount)
```

Wirksamer Rabatt `r*` (Entscheidungstabelle):

| «Rabatt berechtigt» | Gesamtrabatt `R` | Art | `r*` | gespeichertes `DiscountPercent` |
|---|---|---|---|---|
| nein | beliebig | beliebig | 0 | 0 (`QM:778-782`) |
| ja | ≠ 0 | beliebig, auch Gebühren | `R` | `R` (`QM:541-544`, `:769-772`) |
| ja | = 0 | Gebühren | 0 | 0 (keine Rabattspalte, `CTX:1797-1803`; `QM:765`, `:823`) |
| ja | = 0 | übrige | `r` der Zeile | `r` |

Wird `R` von ≠ 0 auf 0 geändert, wird der Rabatt jeder berechtigten Zeile 0 (`QM:541-544`; Vertrag 4.3, RK-7). Die Rabattstufen 2–4 kennt der Rechenkern (RK-5); die Offerte übergibt dafür 0 (F-01).

Die Zeile wird nicht auf 5 Rappen gerundet. Das Original rundet sie in `RecalcDetailRow` (`QM:845-848`) und überschreibt sie gleich danach ungerundet (`QM:864` → `:607`).

### 4.3 Summen, MwSt., Rundung (Modus «nicht pauschal»)

```
S    = Σ N                    SF  = Σ NF            Nettobetrag
Dk   = Σ D                    DkF = Σ DF            Rabattbetrag
G    = R5(S − Dk) in CHF      GF  = SF − DkF        Gesamtbetrag ohne MwSt. (alt decGrossFlatRate)
je MwSt.-Code c:  Basis_c = Σ T der Zeilen mit c;   MwSt_c = R2(Basis_c × Satz_c / 100)
V    = Σ MwSt_c
GI   = R5(Σ T + V) in CHF                           Total inkl. MwSt.
```

- 5 Rappen gelten nur für die Summen `G` und `GI` und nur, wenn die Hauswährung CHF ist (Original: feste Währungsnummer 1, `QM:666`, `:845`; C-005). Fremdwährungsbeträge bleiben auf zwei Stellen.
- MwSt.-Code ist der Inland-Code des Artikels (Abschrift an der Position); Satz am `OfferDate` über `GetVatRateOn`. Fehlt ein Satz, meldet die Rechnung das (A-022) und rechnet diese Zeilen ohne MwSt. Original: MwSt. entsteht erst im Druck, mit dem Satz am Drucktag (`SP/usp_QUOT_WORD_InitQuotation.sql:1221`, `:1229-1231`), Summen je Schlüssel (`:1362-1372`), «Total in CHF» auf 5 Rappen (`:1412-1419`). Export-Code wird nicht gewählt (C-001).
- Alle Positionen aller Etappen zählen, auch jene optionaler Etappen (`QM:526-535`; Druck nach A14 §4.7). Ob das gewollt ist: Frage 1.
- Ohne Positionen sind alle Summen 0 (Original behält den letzten Stand, nach A14 §4.8 Nr. 12).

### 4.4 Modus «Pauschal»

- `G = FlatTotal` (Eingabe). `S = 0`, `Dk = 0` (die Maske setzt beide Anzeigen auf 0, `QM:1136-1139`; Annahme, dass 0 auch gespeichert wird). Die Summenroutine schreibt im Pauschalmodus nichts (`QM:621-633`, `:674`).
- Eingabe in CHF: `FlatTotalForeign = R2(FlatTotal / Kurs)` (`QM:1562-1574`). Eingabe in Fremdwährung: `FlatTotal = R5(R2(FlatTotalForeign × Kurs))` (`QM:1576-1590`).
- Die Zeilen werden weiter nach 4.2 gerechnet und gedruckt, aber nicht summiert.
- MwSt. im Pauschalmodus (Annahme): Gibt es Positionen mit `Σ T > 0`, wird `FlatTotal` im Verhältnis der Basen je MwSt.-Code verteilt und daraus `V` und `GI` gebildet; ohne Positionen gibt es keine MwSt.-Zeilen, `GI` bleibt leer und der Druck weist nur den Pauschalbetrag aus. Das Original summiert im Druck die Positionen und beachtet den Pauschalbetrag nicht (`SP/usp_QUOT_WORD_InitQuotation.sql:1257-1267`).
- `FlatTotal > 0` ist im Pauschalmodus Pflicht (Validator `Currency.GreaterZero`, `CTX:1678`); im Normalmodus wird der Betrag nicht geprüft (Annahme: sonst liesse sich eine neue Offerte ohne Positionen nicht speichern).

### 4.5 Fremdwährung

- Führend ist der Preis in Hauswährung; Fremdwährungswerte sind abgeleitet und je Zeile gerundet (nach A14 §4.6).
- Kurs: Wert einer Einheit der Fremdwährung in Hauswährung. Beim Wählen der Währung liest der Server den am `OfferDate` gültigen Kurs (`GetExchangeRate`, Vertrag 5 VA-2) und hält ihn an der Offerte fest; ohne Fremdwährung ist der Kurs 1 (Vertrag RK-11); «Kurs aktualisieren» liest ihn neu. Original: aktueller Kurs der Währungsliste beim Laden, nicht gespeichert (`QM:1047-1050`).
- Währung oder Kurs geändert: für alle Zeilen `pf = R2(p / Kurs)`, danach 4.2 (`QM:867-953`, nach A14 §4.6).
- Preis in Fremdwährung geändert: `p = R2(pf × Kurs)` (`QM:762`).
- Fremdwährungsfelder nur sichtbar, wenn eine Fremdwährung gewählt ist (`QM:1034-1036`).

### 4.6 Vorgaben aus dem Kunden

Beim Wählen der Kundenadresse übernimmt die Oberfläche aus `CustomerOptionDto` Zahlungskondition, Preisliste und Rabatt, jeweils nur, wenn das Feld der Offerte noch leer bzw. 0 ist (`QM:1366-1396`). Ob das bei Welti heute wirkt, ist offen: die gebundene Adressprozedur liefert die drei Spalten nicht (nach A14 §3.4).

### 4.7 Kalkulation je Verkehrsträger

Anlegen aus dem Schema: `QuotationCalculationPlan.FromTemplate` (gebaut): inkludierte Zeilen, «Profit» (998), «Total» (999), übrige Zeilen (+10'000). Nur möglich, solange der Verkehrsträger keine Zeilen hat (nach A14 §6.1, `CM:339-360`). «neue Zeile» hängt eine Kostenzeile von Hand an (`CTX:220-234`, `:2351`).

Bezeichner: `Q` Menge, `PF` Preis FW, `AF` Betrag FW, `K` Kurs (0 gilt als 1), `P` Preis CHF, `A` Betrag CHF, `M%`/`M` Marge, `PS` Preis VK, `AS` Gesamt, `t` MwSt.-Satz.

Kostenzeile (`OfferCostCalculator.CalculateLine`):

| Schritt | Regel des Nachbaus | Original |
|---|---|---|
| 1 Kosten | `Q≠0, PF≠0`: `AF = R2(Q×PF)`, `P = PF×K`, `A = R2(Q×P)` · sonst `Q≠0, P≠0`: `A = R2(Q×P)` · sonst `Q=0, PF≠0`: `P = PF×K`, `A = R2(P)` · sonst `Q=0, PF=0, P≠0`: `A = R2(P)` · sonst `AF≠0`: `A = R2(AF×K)` · sonst `A` wie eingegeben | `CM:645-675` |
| 1a Kosten aus Positionen | `CostSource` 1 oder 2: `A = Σ T` der Positionen Dienstleistung bzw. Verkauf der zugeordneten Etappen; bei jedem Laden, vor Druck und Übergabe neu gerechnet | nach A14 §6.2 (`CM:408-449`, `:497-513`); im Original nur beim Klick |
| 2 Verkauf | `M% ≠ 0`: `M = R2(A×M%/100)`, `AS = A + M` · sonst `PS ≠ 0`: `AS = R2(PS×Q)`, `M = AS − A`, `M% = M×100/A` (bei `A = 0`: 0) · sonst `AS = A`, `M = 0` | `CM:684-700`, `:706-719`; siehe F-12, F-13 |
| 3 MwSt. | `V = R2(AS × t / 100)`; `AS` bleibt ohne MwSt.; `t` ist der Satz des MwSt.-Codes **der Zeile** am `OfferDate` | `CM:638-643`, `:701-705`; siehe F-10, F-11 |

Total und Verkehrsträger (`OfferCostCalculator.CalculateTotals`), über inkludierte Kostenzeilen:

```
ΣA, ΣM, ΣV;  ΣAF nur, wenn alle inkludierten Zeilen dieselbe Währung tragen
Total.Amount       = ΣA
Total.MarginAmount = ΣM            oder von Hand: Marge % → M = R2(ΣA × %/100);  Marge CHF → M;  Gesamt CHF → M = Gesamt − ΣA
Total.MarginPercent= M × 100 / ΣA  (ΣA = 0 → 0)
Total.SalesAmount  = ΣA + M        (ohne MwSt.)
Total.VatAmount    = ΣV
Zeile «Profit»     = von Hand gesetzte Gesamtmarge, sonst 0
Carrier.CostAmount = ΣA;  Carrier.MarginAmount = M;  Carrier.SalesAmount = Total.SalesAmount
Carrier.ExtrasSalesAmount = Σ AS der nicht inkludierten Zeilen;  Carrier.VatAmount = ΣV
```

Belege: Total `CM:799-904`; Handwerte am Total nach A14 §6.3 (`CM:949-1250`); Verkehrsträger `CM:1252-1313`. Division durch `ΣA = 0` ist im Original nicht abgefangen (nach A14 §6.3).

Weitere Regeln: «inkludiert» umschalten verschiebt die Zeile um ±10'000 (`QuotationCalculationPlan.SortOrderAfterToggle`). Zeilen mit «Calc» haben gesperrte Preise (`PlannedCalculationLine.IsPriceLocked`). Agent gewählt → Währung und Kurs des Agenten; Währung gewählt → Kurs am `OfferDate` (`CM:530-549`).

Freigabe: «genehmigt» darf setzen, wessen Freigabegrenze (Systemverwaltung, Anwendung 78, Bereich der Offerte) mindestens `Carrier.SalesAmount + Carrier.ExtrasSalesAmount` beträgt (`CM:157-174`; `CTX:650-657`). Ein genehmigter oder nicht aktiver Verkehrsträger ist für Änderungen an der Kalkulation gesperrt (nach A14 §6.3, `CM:240-255`). Geprüft wird auf dem Server.

### 4.8 Volumen und Gewicht des Verkehrsträgers

Die Oberfläche rechnet beim Verlassen eines Felds die anderen nach, der Server prüft nichts davon: `cuft = m³ / 0.0283`, `Gewicht (cu.ft.) = cuft × 6.5`, `m³ = cuft × 0.0283`, `lbs = kg / 0.4536`, `kg = lbs × 0.4536`, im Original jeweils auf ganze Zahlen gerundet (`QM:1614-1653`, `:1684-1700`, `:1802`, `:1841`). Nachbau: eine gemeinsame Funktion für Offerte und Auftrag in `web/src/lib/freightUnits.ts`, m³ auf eine Stelle (Vertrag 5, V-07).

### 4.9 Vermutete Fehler des Originals und Entscheid

Aus dem Code gelesen, nicht an Daten geprüft. F-01 bis F-09 decken die 13 Punkte von B-001 (A14 §4.8).

| Nr. | Original | Nachbau |
|---|---|---|
| F-01 | Rabatt 4 fällt bei leerem Feld auf Rabatt 3 zurück (`QM:517`); Betrag von Rabatt 4 wird gerechnet und verworfen (`QM:593-601`); Zwischenwerte von Rabatt 1 werden je Zeile nicht zurückgesetzt (`QM:487-488`, `:565-570`). Betrifft B-001 Nr. 1–3. | Rabatte 2–4 gibt es nicht (Felder unsichtbar, `CTX:1682-1687`). Die Übernahme meldet Offerten mit Wert ≠ 0. |
| F-02 | Zeilentotal wird auf 5 Rappen gerundet und sofort ungerundet überschrieben (`QM:845-864`, `:607`). Nr. 4. | Zeilen auf Rappen, 5 Rappen nur auf Summen (4.2, 4.3). |
| F-03 | Rabattbetrag des Kopfs auf zwei Wegen: bei `R > 0` aus der Summe der berechtigten Netti, sonst aus den Zeilen (`QM:552`, `:636-648`). Nr. 5. | Immer Summe der Zeilenrabatte. |
| F-04 | `RefreshForeignPrice` wertet «Pauschalpreis» in zwei Schleifen entgegengesetzt aus (nach A14 §4.8 Nr. 6). | Eine Formel (4.2) für beide Währungen. |
| F-05 | Leere `catch`-Blöcke und ungeschütztes Lesen des Rabattfelds (`QM:505-522`, `:734`, `:799-807`). Nr. 7–9. | Eingaben werden geprüft; die Rechnung ist eine reine Funktion. |
| F-06 | Gebühren: `RecalcDetailRow` nimmt sie vom Rabatt aus (`QM:765`, `:823`), `RecalcAmounts` wendet den Gesamtrabatt trotzdem an (`QM:539-564`); zuletzt schreibt `RecalcAmounts`. Nr. 10. | Eine Regel: Tabelle in 4.2 (entspricht dem Endstand des Originals). Die Übernahme zählt Gebührenzeilen mit Rabattbetrag ≠ 0. |
| F-07 | Nach einem Adresswechsel wird `_Calc = true` gesetzt, auch bei «Pauschal» (`QM:1400`); ein Kopfrabatt, der auf 0 rundet, gilt als leer (`QM:1387`). Nr. 11. | Der Modus hängt nur an `IsFlatRate`; verglichen wird mit 0. |
| F-08 | Ohne Positionen behalten die Kopfbeträge den alten Stand (nach A14 §4.8 Nr. 12). | Summen 0. |
| F-09 | Der Druck zieht die Rabatte 2–4 ein zweites Mal ab (nach A14 §4.8 Nr. 13). | Entfällt mit F-01; der Druck rechnet nicht selbst. |
| F-10 | Kalkulation: Bei inkludierten Zeilen mit Kosten, `PS ≠ 0` und `M% = 0` wird `AS` aus der Zelle übernommen (`CM:634-637`, `:693-700`) und bei `t ≠ 0` bei jeder Neuberechnung nochmals um die MwSt. erhöht (`CM:701-705`). | MwSt. wird nie in `AS` eingerechnet (4.7 Schritt 3). |
| F-11 | Der MwSt.-Satz stammt aus der gerade gewählten Zeile der MwSt.-Liste, nicht aus dem Code der Kalkulationszeile, und überschreibt deren Code (`CM:638-643`). | Satz des Codes der Zeile. |
| F-12 | Total: `Gesamt = ΣA + M` (`CM:882`, `:895`); die Summe der Zeilen-`AS` wird gebildet und nicht verwendet (`CM:819-822`). In Zeilen aufgeschlagene MwSt. und der Aufschlag aus «Preis VK» inkludierter Zeilen fehlen im Total. | `M = AS − A` in jeder Zeile (Schritt 2), damit `ΣA + ΣM = Σ AS`; MwSt. als eigene Summe. |
| F-13 | Verkehrsträger-Summe zählt alle Zeilen ausser «Total», also auch «Profit» und nicht inkludierte (`CM:1259-1284`): Bei von Hand gesetzter Gesamtmarge stehen Zeilenmargen und Gesamtmarge beide darin. | Summen wie in 4.7; die Freigabe rechnet mit `SalesAmount + ExtrasSalesAmount`. |
| F-14 | Kurs der Kalkulationszeile in `decimal(10,2)` (`TBL/tblQuotationCalculation.sql:18`): nach dem Speichern rechnet jede Neuberechnung mit dem gekürzten Kurs. | Voller Kurs (A-047). |
| F-15 | `ΣAF` addiert Fremdwährungsbeträge verschiedener Währungen (`CM:807-810`). | Nur bei einheitlicher Währung. |
| F-16 | Suche: Adressliste und Referenz werden in den SQL-Text verkettet (`SP/usp_QUOT_GetQuotationList.sql:277`, `:283`). | Abfragen mit Parametern (wie A-042). |
| F-17 | Kopie übernimmt Status, Ablehnungsgrund und Datum des Originals (`SP/usp_QUOT_CopyQuotation.sql:202-218`); die Kalkulationszeilen werden nicht kopiert, die Summen des Verkehrsträgers auf 0 gesetzt (`:461-472`). | Kopie: Status 1, Ablehnung leer, Datum heute; Kalkulation wie Original nicht kopiert. |
| F-18 | Druckblock «Bestellung»: Der Rabatt einer Art wird mit dem ersten Rabattsatz ≠ 0 auf die Summe aller rabattierten Zeilen gerechnet (`FW:2797-2803`, `:2907-2909`); verschiedene Sätze in einer Art ergeben einen falschen Betrag. Für `BestellungOhneLager` fehlt der Zweig in der Auswahl der Tabellen (`FW:2273-2295` gegen `:2315`, `LLQ:298-300`). Beschriftungen nur Deutsch, sonst Englisch (`FW:2556`, `:2866-2872`). «Total in CHF» steht fest im Text (`SP/usp_QUOT_WORD_InitQuotation.sql:1415`). | Der Druck liest die gespeicherten Beträge; Beschriftungen in vier Sprachen; Währung der Offerte. |
| F-19 | Texte der Offerte liegen je Sprache (`tblTextDetail`); die Maske lädt die Arbeitssprache des Benutzers (`SP/usp_QUOT_GetQuotation.sql:171`), der Druck die Sprache der Kundenadresse (`SP/usp_QUOT_WORD_InitQuotation.sql:350-358`). Annahme: Ein in Deutsch erfasster Text fehlt im Druck für einen Kunden anderer Sprache. | Ein Text je Feld in der Sprache der Offerte. |
| F-20 | Druck legt Etappen mit gleichem Datum zusammen und hängt ihre Positionen an die erste (`SP/usp_QUOT_WORD_InitQuotation.sql:756-786`). Ob gewollt, ist offen. | Vorerst wie Original (im Druckmodell, nicht in den Daten). |
| F-21 bis F-28 | Nachfassen, siehe 5.9. | |

### 4.10 Reine, getestete Funktionen

`OfferNumbers` (3.7) · `OfferStatusRules` (3.6) · Rundung, Zeile, Summen, Fremdwährung und MwSt. aus dem Rechenkern (`MoneyRounding`, `PriceLineCalculator`, `PriceCalculator`, `CurrencyConversion`, `VatCalculator`; Vertrag 4.2), im Modul nur die Abbildung der Positionen (4.2–4.5) · `OfferPositionDefaults.ServiceHours(TimeOnly?, TimeOnly?)` · `OfferCostCalculator.CalculateLine`, `.CalculateTotals` (4.7) · `OfferFollowUpRules.IsDue`, `.ApplyDiscount` (5.9) · `OfferPlaceholderCatalog.Values`, `OfferPrintComposer.Compose`, `OfferBlocks.*` (5.7).

Pflichtfälle der Tests (für den Rechenkern verbindlich: Vertrag 4.5, T-01 bis T-30): Dienstleistung `q=2, h=3.5, p=95` → `N=665.00`, `r=10` → `D=66.50`, `T=598.50`; «Pauschalpreis» ignoriert `h`; Gebühr mit `R=0` bleibt ohne Rabatt, mit `R=5` und berechtigtem Artikel erhält sie 5 %; `R5(1.025) = 1.05` (kaufmännisch); `Σ T = 1'234.57` → `G = 1'234.55`; MwSt. je Code aus ungerundeter Basis; `p=100`, Kurs `0.9345` → `pf = 107.01`; Pauschal mit und ohne Positionen; Kalkulation: MwSt. bleibt bei wiederholter Rechnung gleich (F-10), `ΣA + ΣM = Σ AS` (F-12), `ΣA = 0` ohne Ausnahme.

---

## 5. Abläufe und Aktionen

Jeder Befehl prüft die Berechtigung (`quotation.offers.view/.edit/.delete`) und den Schreibschutz (`OfferGuard.EnsureEditable`). Nicht-Administratoren (`system.administrator`) suchen und legen an nur im eigenen Bereich (`CTX:279-280`, `:862`); der Einzelabruf über die Id bleibt mit Leserecht möglich (Aufruf aus Dossier und Dashboard).

### 5.1 Neu

Vorbedingung: Recht `.edit`. Wirkung: Offerte mit Nummer (3.7), Status 1, `OfferDate` und `FirstContactDate` heute, Sachbearbeiter = Benutzer, Bereich des Benutzers (Administrator wählt), `EditionNumber` 1, Sprache Deutsch; dazu Etappe 1 mit `DateFrom` heute (Abweichung: das Original legt keine Etappe an; ohne Etappe ist der untere Teil der Maske gesperrt, `CTX:1009-1011`). Wahlweise mit `addressId` (Aufruf aus der Adressmaske, `CTX:235-252`). Berater und Verkäufer: Vorgabe aus den Einstellungen `Helios:Quotation:DefaultConsultantUserLegacyId` und `…:DefaultSalesUserLegacyId` (ersetzt die fest hinterlegten Benutzernummern, `CTX:41-42`; Frage 5). Journal: `Created`.

### 5.2 Speichern des Kopfs

`UpdateOffer` mit `ExpectedVersion` (409 bei Abweichung). Die Domäne prüft Pflichtfelder (3.2), Status (3.6), Pauschal (4.4) und ruft für die formatierten Texte `RichText.Sanitize`. Ändern sich Preisliste, Währung, Kurs, Pauschal, Gesamtrabatt oder Datum, ruft der Handler `IOfferRecalculator.RecalculateAsync` (Paket 2) in derselben Speicherung.

### 5.3 Etappen und Etappenadressen

- Neu: `Number` höchste + 1, `DateFrom` heute (`CTX:73-75`). Ändern mit eigener Versionsmarke. Löschen sofort (`mode="SaveAfterDelete"`, `CTX:1701`); die Teilnehmer (`IOfferStructureParticipant.StageRemovedAsync`) löschen Positionen und Zuordnungen der Kalkulation, danach Neuberechnung. Die letzte Etappe lässt sich nicht löschen.
- Kopieren (`CopyOfferStage`): neue Etappe mit Adressen; Positionen über die Teilnehmer. Das Original nutzt die Rahmenaktion `ExtendedCopy` (`CTX:1413`); deren genaue Wirkung ist nicht gelesen (Annahme: vollständige Kopie).
- Adresse: `SortOrder` Anzahl + 1 (`CTX:200`); «Aus Adresse übernehmen» in der Oberfläche über `SearchAddressOptions`.

### 5.4 Positionen

- Hinzufügen (`AddOfferPositions(OfferId, StageId, Kind, ItemIds)`): je Artikel eine Zeile mit Abschrift der Artikeldaten, Preis nach 4.1, Vorgaben nach 4.1; vorhandene Artikel derselben Etappe und Art werden übergangen. Lagermiete: Artikel der Art Miete mit `IsWarehouseRent` erhalten `Kind` 31.
- Ändern (`UpdateOfferPosition`): Menge, Periode, Preis oder Preis FW, Rabatt; `ExpectedVersion` der Zeile.
- Löschen (`RemoveOfferPosition`): sofort. Das Abwählen im Auswahldialog des Originals löscht die Position (nach A14 §3.3); im Nachbau wird nur ausdrücklich gelöscht.
- Rabatt für alle Zeilen der gewählten Art setzen (`SetOfferPositionsDiscount(OfferId, StageId, Kind, Percent)`; Leiste «Rabatt (%)», `QM:1207-1225`; nicht für Gebühren, wirkungslos bei `R ≠ 0`).
- Jeder dieser Befehle rechnet die Offerte neu (4.2–4.4) und gibt die neuen Summen zurück.

### 5.5 Kopieren der Offerte

`CopyOffer(OfferId)` → neue Id. Kopiert Kopf, Texte, Etappen, Adressen (Paket 1), Positionen (Paket 2), Verkehrsträger ohne Kalkulationszeilen, Summen 0, «Drucken» aus (Paket 3; `SP/usp_QUOT_CopyQuotation.sql:461-472`). Neu gesetzt: Nummer, `EditionNumber` 1, Status 1, Ablehnung leer, `OfferDate` heute, Sachbearbeiter bleibt, Verweise auf Auftrag und Nachfassen leer. Preise werden übernommen, nicht neu bestimmt. Die Dokumentablage wird nicht kopiert (Original kopiert nur die Zeilen der toten Anhänge, `:381-421`). Journal: `Copied` an beiden.

### 5.6 Statuswechsel und Löschen

- `ChangeOfferStatus(OfferId, StatusNumber, DeclineReasonNumber?, DeclineText?, ExpectedVersion)`; Regeln 3.6. Journal: `StatusChanged`.
- Löschen: weiches Löschen der Offerte; verweigert, wenn ein Auftrag auf sie verweist (`OfferOrderLink`), wenn sie Ursprung einer Nachfass-Kopie ist oder wenn ein nicht gelöschtes Dossier sie führt (Port `IOfferDossierDirectory`, Vertrag 2.2 und 2.5 P-8). Das Original prüft nichts. Verwendete Währungen: Die Offerte liefert `IsCurrencyUsed(CurrencyId)` für C-004.

### 5.7 Drucken (PDF)

Kette nach `docs/druck/druckgrundlage.md`: `OfferPrintModel` (Daten) + Druckvorlage → `OfferPrintComposer.Compose` → `PrintDocument` → `IPdfRenderer` → PDF im Browser. Vor dem Druck wird der Kopf gespeichert (Oberfläche) und die Kalkulation aufgefrischt.

Vorlagenwahl: Druckvorlagen mit Verwendung «Offerte» oder «alle Dokumente», des Bereichs oder ohne Bereich (A-040); Texte in der Sprache der Offerte, ersatzweise Deutsch (`GetTemplateContent(Id, Language)`). Original: `usp_COMM_GetTemplate`, `usp_COMM_LL_GetTemplate` (`BL:660-688`).

Aufbau des `PrintDocument`:

| Teil | Inhalt |
|---|---|
| `Title` | «Offerte {Nummer}»; Dateiname «{Name} {Vorname} {Nummer}.pdf» ohne Punkte und Apostrophe (`LLQ:97-99`) |
| `Letterhead` | aus dem Drucklayout der Vorlage (Modul Dokumente, folgt); bis dahin `null` |
| `Address` | Zeilen der Kundenadresse, mit Kontaktperson, wenn gesetzt |
| `Info` | Datum, Offert-Nr., Referenz, Sachbearbeiter, Telefon direkt, E-Mail (leere Zeilen entfallen) |
| `Blocks` | Haupttext der Vorlage, zerlegt nach den Regeln unten; danach Grussformel, Werbetext; Fusstext der Vorlage geht in `Letterhead.FooterRichText`, solange kein Drucklayout gewählt ist |

Regeln der Zerlegung (ersetzen `FillRTFTextBlock`, `FillRTFTextMarkerLL`, `PrepareRTFTemplate`; `FW:138-223`, `:225-1233`, `LLQ:268-431`):

1. Der Haupttext wird absatzweise gelesen. Ein Absatz, der genau eine **Textmarke** oder **Blockmarke** und sonst nichts enthält, wird durch den Text bzw. Block ersetzt. Ist der Text leer oder liefert der Block keine Zeile, entfällt der Absatz.
2. Alle übrigen Absätze laufen durch `RichTextPlaceholders.Fill` mit den **Wertmarken** (Werte werden maskiert).
3. Marken, die danach noch stehen, werden aus dem Druck entfernt (Original: `LLQ:430`) und der Vorschau als Liste «nicht ersetzt» mitgegeben (A-034). Eine Text- oder Blockmarke mitten in einem Absatz gilt als nicht ersetzt.
4. Ein Datum 01.01.1900 gilt als leer (nach A09 §5.3). Daten im Format `dd.MM.yyyy`, Beträge mit Hochkomma als Tausendertrenner und zwei Stellen.

**Textmarken** (formatierter Text der Offerte): `[[Einleitung]]` → `IntroText` (`FW:146`), `[[Leistungsdetail1]]` → `OurServicesText` (`:156`), `[[Leistungsdetail2]]` → `YourServicesText` (`:166`), `[[Spezielles]]` (`:176`), `[[Bemerkungen]]` (`:186`), `[[Abschluss]]` → `ClosingText` (`:196`), `[[Transportgut]]` (`:206`), `[[Instruktionen]]` → Beschreibung der ersten Etappe (`:214-216`).

**Wertmarken** (Auswahl; Quelle im Original jeweils `FW`, Zeile in Klammern):

| Gruppe | Marken |
|---|---|
| Beleg | `OffertNummer` (277), `OffertDatum` (281), `OffertTitel` (295), `ReferenzNr` (392), `ErsterKundenkontakt` (285), `BesichtigungsTermin` (289), `Bereich` (690), `Sparte` (694), `Kundennummer` (269), `Zahlungskondition` (858), `KontaktArt` (424), `Volumen` (866), `Wert` (862) |
| Empfänger | `BriefAnrede` (303), `Nachname` (307), `Vorname` (311), `Adresse` (315), `KontaktVorname` (319), `KontaktName` (323), `Kontaktperson1`, `Kontaktperson2` (396, 400), `KontaktTelefon1`, `KontaktTelefon2` (404, 408), `KontaktHandy` (412), `KontaktEMail` (420), `AdresseAcount` (327) |
| Personen | `Sachbearbeiter`, `SachbearbeiterName`, `SachbearbeiterVorname`, `SachbearbeiterFunktion` (698–722), `TelDirekt` (806), `EMail` (814), `Aussendienstmitarbeiter`, `AussendienstmitarbeiterTelefon`, `AussendienstmitarbeiterEMail` (734, 754, 758), `Verkäufer`, `VerkäuferTelefon`, `VerkäuferEMail` (770, 790, 794), `AbsenderAdresse` (818) |
| Beträge | `PauschalBetragNetto` (838) → `SubtotalAmount`, `RabattBetrag` (834), `PauschalBetragBrutto` (830) → `TotalExclVat`, `PauschalBetragNettoFW`, `RabattBetragFW`, `PauschalBetragBruttoFW` (850, 846, 842), `RabattInProzent` (854), `WaehrungISOCode` (822), `WaehrungsSymbol` (826); neu `MwStBetrag`, `TotalInklMwSt` |
| Lade-/Abladeadresse | `LadeFirma`, `LadeName`, `LadeVorname`, `LadeAdresse1`, `LadeAdresse2`, `LadePLZ`, `LadeOrt`, `LadeLand`, `LadeStockwerk`, `LadeLift`, `LadeDistanz`, `LadeBemerkung` (430–486) und dieselben mit `Ablade…` (490–546): erste Adresse des Typs 1 bzw. 2 der ersten Etappe, die eine hat (`SP/usp_QUOT_WORD_InitQuotation.sql:841-857`) |
| Verkehrsträger n = 1…3 (mit Paket 3) | `Verkehrstraeger{n}`, `VolumenM3{n}`, `GewichtKG{n}`, `ETSDatum{n}`, `ETSOrt{n}`, `ETADatum{n}`, `ETAOrt{n}`, `Laufzeit{n}`, `AnzahlCollis{n}`, `Abholdatum{n}`, `Auslieferungsdatum{n}`, `Packdatum{n}` (872–976, 983–1087, 1094–1198) |

Begründung der Auswahl: Das sind die Marken von `FillRTFTextMarkerLL`, deren Quelle ein Feld der Offertmaske ist und die ein Offertschreiben braucht. Nicht aufgenommen: Marken des Auftrags und des Dossiers, die dieselbe Klasse mitführt (`AuftragsNummer`, `AuftragsDatum`, `AuftragsTitel`, `DossierNummer`; `FW:235-259`), Agenten-Adressen (343–388), Sendungsangaben, die erst nach der Buchung feststehen (B/L, Plombe, Container, AWB, Fluglinie, Reederei, Schiff, Liftvans, Skyboxen, cu.ft., lbs; 876–956), Varianten der Personen (Initialen, Anrede, Kader, Adressblock), `FaxDirekt`, `KontaktFax`.

**Regel für weitere Marken:** Die unterstützten Marken stehen an genau einer Stelle (`OfferPlaceholderCatalog`: Name, Beschreibung, Art, Quelle). Paket 4 prüft als Erstes die drei übernommenen Druckvorlagen mit `RichTextPlaceholders.Find` gegen den Katalog und nennt im Bericht jede Marke, die fehlt. Eine fehlende Marke wird aufgenommen, wenn `FW` für sie eine Quelle nennt, die es im Modell gibt (Zeile im Kommentar angeben); sonst kommt sie in den Bericht. Die Maske «Druckvorlage» zeigt den Katalog (`ListOfferPlaceholders`) und warnt bei unbekannten Marken. Welche Marken die drei Vorlagen heute enthalten, war aus den lokalen Dateien nicht ersichtlich (die Texte liegen in der Datenbank).

**Blockmarken** (liefern `PrintHeading` und `PrintTable`):

| Marke | Inhalt im Nachbau | Original |
|---|---|---|
| `[[Bestellung]]` | Je Etappe ohne «Option», die Positionen der gewählten Arten hat: Überschrift (Bezeichnung der Etappe); je Art in der Reihenfolge Dienstleistung, Verkauf, Miete, Lagermiete, Gebühren, Pauschal National, Pauschal International eine Tabelle mit Titelzeile (Name der Art) und den Spalten Menge · Bezeichnung · Stunden/Periode · «à» · Preis · Betrag. Zeilen nach Artikelnummer. Preis bei Dienstleistung «Preis/Einheit», bei den beiden Pauschalen leer. Betrag = `NetAmount`. Abschluss je Art: «Total Richtpreis {ISO}» = Σ `TotalAmount`; ist der Gesamtrabatt 0 und die Summe der Zeilenrabatte ≠ 0, davor «Zwischentotal» und «Rabatt». In Fremdwährung die FW-Werte. | `FW:2247-3152`; Tabellenfolge `BL:585-591`; Sortierung `SP/usp_QUOT_WORD_InitQuotation.sql:797` |
| `[[BestellungOhnePauschalen]]`, `[[BestellungPauschalCH]]`, `[[BestellungPauschalINT]]`, `[[BestellungLager]]`, `[[BestellungOhneLager]]` | wie oben mit Arten {2,1,3,31,4} · {6} · {7} · {31} · alle ausser 31 | `FW:2273-2295`, `:2315` |
| `[[BestellungOption]]` | wie `[[Bestellung]]` für Etappen mit «Option» | `LLQ:333-339`; `SP/usp_QUOT_WORD_InitQuotation.sql:1028-1030`; Methode `FW:5258` nicht gelesen (Annahme: gleicher Aufbau) |
| `[[Kostenzusammenstellung]]` | Überschrift; je Art mit Betrag ≠ 0 eine Zeile; bei Gesamtrabatt > 0 «Zwischentotal» und «{R} % Rabatt» mit `DiscountAmount`; «Total Richtpreis {ISO}» = `TotalExclVat`. Ohne MwSt. | `FW:6591-7137` (im Original nur gefüllt, wenn davor ein Block «Bestellung» lief, `:6609-6617`) |
| `[[KostenzusammenstellungKomplex]]` | je Art eine Zeile; «Zwischentotal»; je MwSt.-Code «Mehrwertsteuer ({Code}) {Satz} %» mit Basis und Betrag; «Total inkl. MwSt. {ISO}» = `TotalInclVat` | `FW:8176-8384`; `SP/usp_QUOT_WORD_InitQuotation.sql:1257-1421` (dort Gruppen nach Artikelgruppe; im Nachbau nach Art, Abweichung) |
| `[[SachbearbeiterUnterschrift]]`, `[[AussendienstmitarbeiterUnterschrift]]`, `[[VerkäuferUnterschrift]]` | `PrintSignature` mit Name; Bild folgt mit dem Dateispeicher | `LLQ:397-421` |

Zweite Stufe (nach Regel oben, wenn die Vorlagen sie brauchen): `BestellungKompakt…`, `BestellungKomplex…`, `Termine`, Verkehrsträger-Betrag (`BetragPauschalKalkulation`, `…Zusatz`; `FW:11367-11435`), Vertrag als zweites PDF (`LLQ:127-138`). `[[Beilage]]` entfällt (2.5).

Nebenwirkungen: Journal `Printed` nur bei «als gedruckt festhalten» bzw. beim Mailen; das PDF wird nicht abgelegt, solange es keinen Dateispeicher gibt (Original: PDF im Exportordner, `BL:691-700`; Word-Pfad am Kopf, entfällt).

### 5.8 Mailen der Offerte

Original (`BL:723-755`, `:706-712`): Betreff «Offerte {Nummer}», Text der Vorlage mit fünf Marken (`BriefAnrede`, `TelDirekt`, `EMail`, `Sachbearbeiter`, `Zahlungskondition`), Empfänger = E-Mail der Kundenadresse, Absender = E-Mail des Sachbearbeiters; Outlook zeigt die Mail, der Benutzer sendet; danach Adressjournal (Kontext 10, Art 7).

Nachbau: `PrepareOfferMail(OfferId, TemplateId)` liefert Empfänger, Betreff, Text (Mailtext der Vorlage in der Sprache der Offerte, gefüllt mit `MailTextPlaceholders.FillBody`) und nicht ersetzte Marken. Der Benutzer ändert im Dialog und sendet mit `SendOfferMail(OfferId, TemplateId, To, Subject, Body, AttachContract)`. Der Server erzeugt das PDF neu, sendet über `IMailSender` und schreibt Journal `Mailed`. Absender: Frage 2. Zugangsdaten nur im Geheimnisspeicher (A-035).

### 5.9 Automatische Nachfass-Mail (C-022)

Ablauf des Originals:

1. Dienst `XS2.QuotationRecalcService`: Zeitgeber alle `ExportElapseMin` Minuten, ohne Tageszeitfenster (`SVC/clsWorker.cs:15-20`, `:28-43`).
2. Kandidaten (`SP/usp_QUOT_RECA_GetQuotation4Recalculation.sql:41-49`): Status 1, nicht gelöscht, erstellt nach dem 01.02.2026, `OfferDate ≤ heute − intDaysBack` der Mailtext-Gruppe des Bereichs mit Verwendung 10; Samstag und Sonntag keine Treffer (`:30-31`). Firma fest 1 (`BLX:954`).
3. Je Kandidat `usp_QUOT_RECA_CopyQuotationWithRecalculation` (`BLX:979-986`, Benutzer fest 1): Kopie mit Nummer + «-n» (`:70-84`); Rabatt aller Zeilen = neuer Satz (`:86-89`); bei berechtigten Artikeln Rabattbetrag **zusätzlich** `Netto × Satz / 100`, Zeilentotal = Netto − Rabatt (`:91-105`); Kopf = Summen der Zeilen, Status 2 (`:107-118`); wirksamer Satz `(1 − Gesamt/Netto) × 100` in Kopf und berechtigte Zeilen (`:121-136`); Original auf Status 2 (`:139-144`).
4. Mail (`BLX:997-1076`): Daten aus `usp_QUOT_RECA_GetQuotation4RecalcMail`; Betreff = Titel des Textblocks + «, Offerte {neue Nummer}»; Marken `BriefAnrede`, `TelDirekt`, `EMail`, `Sachbearbeiter`, `Rabatt` (`:1055-1063`); Absender aus der Einstellung, sonst E-Mail des Sachbearbeiters (`:1047-1050`); kein Anhang (`:1065`; `decompiled_x/TestClient/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsBusinessLogic.cs:476-481`).

Vermutete Fehler:

| Nr. | Original | Nachbau |
|---|---|---|
| F-21 | Zwei verschiedene feste Stichdaten: Kandidaten ab 01.02.2026 (`…4Recalculation.sql:46`), Kopie erst ab 27.04.2026 (`…WithRecalculation.sql:57`). Offerten dazwischen werden bei jedem Lauf gefunden und nie kopiert. | Ein einstellbares Datum `Helios:Quotation:FollowUp:CreatedAfter` (Vorgabe 27.04.2026 für Altdaten). |
| F-22 | Erst wird kopiert und der Status gesetzt (`SVC/clsQuotationRecalculation.cs:54`), dann gemailt (`:67`). Fehlt E-Mail, Anrede oder Text in der Sprache der Adresse, oder scheitert der Versand, bleibt es bei Kopie und Status 2 ohne Mail, ohne Wiederholung (`BLX:1031`; `SP/usp_QUOT_RECA_GetQuotation4RecalcMail.sql:47-48`, `:72-73`). | Vorbedingungen werden vor der Kopie geprüft; Kopie, Statuswechsel und Ausgangszeile entstehen in einer Speicherung; der Versand wird wiederholt und protokolliert. Text ersatzweise Deutsch (A-033). |
| F-23 | Pauschalofferten: Die Kopfbeträge werden durch die Summen der Positionen ersetzt (`:107-113`); der Pauschalbetrag geht verloren, ohne Positionen entstehen leere Beträge und eine Division durch 0 (`:121`). | Pauschal: `FlatTotal = R5(FlatTotal × (1 − Satz/100))` (Annahme). Offerten mit Total 0 werden übergangen und gemeldet. |
| F-24 | Der wirksame Satz ist ein Mischsatz über alle Zeilen, steht aber als Gesamtrabatt im Kopf; beim Öffnen rechnet der Client damit nur die berechtigten Zeilen neu, die Beträge ändern sich (nach A14 §9). Rabatte 2–4 und 5 Rappen bleiben unbeachtet. | Zusatzrabatt in Prozentpunkten auf dem Netto: bei `R ≠ 0` wird `R` um den Satz erhöht, sonst der Rabatt jeder berechtigten Zeile (höchstens 100); gerechnet mit dem gemeinsamen Rechenkern (Vertrag 4). |
| F-25 | `[[Rabatt]]` wird als ganze Zahl eingesetzt (`Convert.ToInt32`, `BLX:1056`, `:1063`): 2.5 wird zu 2. `[[Zahlungskondition]]` wird nicht ersetzt (A-034). Werte gehen ungeschützt ins HTML. | Satz ohne überflüssige Nullen; alle sechs Marken; Werte maskiert. |
| F-26 | Wochenende über englische Tagesnamen (`…4Recalculation.sql:30`), abhängig von der Sprache der Sitzung. Mails zu jeder Tageszeit. | Wochentag aus dem Datum; Lauf nur im Zeitfenster (Vorgabe 08:00–17:00, einstellbar; Annahme). |
| F-27 | Verbindungszeichenfolge, Mail-Benutzer und Passwort stehen im Klartext im Protokoll (`BLX:947`, `:1043-1046`). | Nie im Protokoll (A-035). |
| F-28 | Die Suche nach der letzten Kopie nimmt `LIKE Nummer%` (`…WithRecalculation.sql:73`): `…-1001%` trifft auch `…-10010`. Zwei Nachfass-Gruppen im Bereich verdoppeln die Kandidaten (A-032). | Folge über `FollowUpOfOfferId`; je Bereich eine Gruppe (umgesetzt). |

Nachbau: Befehl `RunOfferFollowUp(DateOnly Today, bool DryRun)` (Handler, getestet) und Hintergrunddienst `OfferFollowUpWorker`, der ihn im Zeitfenster je Mandant aufruft. Fällig (`OfferFollowUpRules.IsDue`): Status 1, nicht gelöscht, nicht umgewandelt, erstellt nach `CreatedAfter`, Werktag Montag bis Freitag, `OfferDate ≤ Today − DaysBack`, Bereich hat eine Mailtext-Gruppe «Nachfassen» mit mindestens einem Textblock, Kundenadresse hat eine E-Mail. Die Kopie behält `OfferDate` (Preise und MwSt. bleiben am ursprünglichen Stichtag). Der Probelauf listet, was geschähe, und ändert nichts.

### 5.10 Umwandeln in einen Auftrag (Schnittstelle)

Original: im Dossier, `usp_PROJ_InitNewProjectDetailStep` ruft `usp_ORDE_CopyQuotationToOrder(@intQuotationID, @intProjectID, …)` (`SP/usp_PROJ_InitNewProjectDetailStep.sql:117-124`). Der Auftrag erhält die Offert-Id, Kunde aus dem Dossier, Status 15 (`SP/usp_ORDE_CopyQuotationToOrder.sql:385-400`); kopiert werden Texte, Etappen, Adressen, Positionen, Verkehrsträger, Kalkulation (Kopfzeile «schreibt», `:8`); die Offerte samt Etappen und Positionen erhält Status 15 (`:476-479`, `:684`, `:866`); Dokumente wechseln von Anwendung 78 auf 57 (`:1126-1131`). Eine Sperre gegen mehrfaches Umwandeln gibt es nicht (nach A14 §10.3). Ein Tagesjob zieht Status 1 → 15 nach (`SP/usp_SYST_JOB_UpdQuationStatusAfterTransfer.sql:21-25`).

Die Offerte liefert (Paket 7):

| Signatur | Zweck |
|---|---|
| `GetOfferSnapshot(Guid Id) : IQuery<OfferSnapshotDto>` | Vollständiger Stand zum Kopieren: Kopf mit Beträgen und Texten, Etappen (mit `IsOption`), Adressen, Positionen mit allen Beträgen, Verkehrsträger, Kalkulationszeilen. Die Kalkulation wird beim Lesen neu gerechnet, gespeichert wird nichts. Recht `quotation.offers.view`. Route `GET api/v1/quotation/offers/{id}/snapshot`. Felder: Vertrag 2.6. |
| `MarkOfferOrdered(Guid OfferId, Guid OrderId) : ICommand` | Setzt Status 15 und `OrderedAt`, legt `OfferOrderLink` an; mehrfach mit derselben `OrderId` ohne weitere Wirkung. Weitere Aufträge zur selben Offerte werden als weitere Verknüpfungen geführt; sie sind zulässig (Vertrag 2.9). Ohne Route; aufgerufen vom Adapter des Auftrags nach dem Anlegen, sonst von niemandem (Entscheid 5). Journal `Ordered`. |
| `SearchOfferOptions(Search, StatusNumbers, CustomerId, DepartmentId, BranchId, Page, PageSize) : IQuery<PagedResult<OfferOptionDto>>` | Auswahl im Dossier (ohne Angabe Status 1, wie das Original; nach A14 §10.3). `OfferOptionDto` nach Vertrag 2.6: ohne Betrag; der Name des Empfängers wird gebündelt aufgelöst (Vertrag 2.1, K-2). |
| `GetOfferSummaries(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<OfferSummaryDto>>` | Kurzangaben für das Dossier, nur Ids und eigene Felder (Vertrag 2.2, 2.6); ersetzt `GetOfferSummary`. Original: `usp_PROJ_GetProjectDetail` liest Nummer, Status, Kunde, Titel (`SP/usp_PROJ_GetProjectDetail.sql:77-95`). |
| `ReleaseOfferOrder(Guid OfferId, Guid OrderId) : ICommand` | Gegenstück zu `MarkOfferOrdered`, wenn ein Auftrag gelöscht wird: löscht die Verknüpfung; mit der letzten wird `OrderedAt` geleert, der Status bleibt (Vertrag 2.2). Ohne Route. |
| `AssignOfferCustomer(Guid OfferId, Guid CustomerId) : ICommand` | Setzt den Kunden einer Offerte, die keinen trägt (Dossier, Vertrag 2.2). Ohne Route. |
| `GetOfferDossierProposal(Guid Id) : IQuery<OfferDossierProposalDto>` | Vorschlag für ein neues Dossier: Sparte, Kunde, Adressen, Titel, Zuständige, Datum der ersten Etappe (Vertrag 2.2). Route `GET api/v1/quotation/offers/{id}/dossier-proposal`. |
| `GetOfferCapabilities : IQuery<OfferCapabilitiesDto>` | Meldet der Oberfläche, ob das Dossier erreichbar ist (Vertrag 1.1, M-7). |

Das Dossier führt den Verweis (`tblProject.intQuotationID`, `tblProjectDetail` mit Kontext 10); die Offerte speichert keinen Verweis auf das Dossier. Den Tagesjob ersetzt der Aufruf von `MarkOfferOrdered` im Ablauf des Auftrags; der Abgleich «Aufträge mit Offerte, deren Status unter 15 liegt» liegt beim Auftrag (`ReconcileQuotationLinks`, Vertrag 2.4). Die Offerte ruft den Auftrag auf dem Server nie auf; ob ein Dossier sie führt, fragt sie über den Port `IOfferDossierDirectory` (Vertrag 2.5, P-8).

---

## 6. Schnittstellen zu gebauten Modulen

### 6.1 Grundsatz (Festlegung dieses Entwurfs)

Im Bestand ruft noch kein Modul ein anderes auf dem Server auf (jedes Modulprojekt verweist nur auf `Helios.Shared`). Die Offerte braucht das: Preis, MwSt.-Satz, Kurs, Abkürzung des Bereichs, Adresse für den Druck. Regel:

- Das Modul Offerten beschreibt, was es braucht, als Schnittstellen («Ports») in seiner Anwendungsschicht unter `Helios.Modules.Quotation.Application/Common/Ports/`: eine Datei je Port samt Ersatz-Umsetzung `Unavailable…` (Vertrag 1.1, M-2 und M-5). Die Datei gehört dem Paket, das die Tabelle in 6.2 für den Port nennt.
- Die Umsetzungen («Adapter») liegen im Host unter `src/Helios.Api/Integration/Quotation/<Paket>/` und rufen die Abfragen der anderen Module über MediatR (`ISender`) auf. Nur der Host kennt beide Seiten.
- Auswahllisten lädt weiterhin die Oberfläche über die API der anderen Maske.

Für alle drei Entwürfe verbindlich geregelt im Vertrag, Abschnitt 1 (dort auch die Registrierung der Adapter über `AddHeliosIntegration` und die Regeln für Schreibaufrufe über Modulgrenzen).

### 6.2 Benötigte Abfragen

| Zweck | Vorhandene Abfrage | Port (Paket) |
|---|---|---|
| Bereich: Abkürzung für die Nummer, Sparten, Preisliste | `GetDepartment`, `ListDepartments` (`DepartmentDto.Abbreviation`, `.Branches`, `.PriceListLegacyId`) | `IOfferDepartmentDirectory` (1) |
| Bereich und Administrator des Benutzers | Mitgliedschaft (`MembershipDto.DepartmentId`), Recht `system.administrator` | `IOfferUserContext` (1) |
| Benutzerlisten (Sachbearbeiter, Berater/Vermittler, Verkäufer) | `ListUsers` (`IsMiddleman`); Filter des Originals `CTX:1093-1097` | Oberfläche |
| Typen 1092, 1214, 1226, 1217, 1273, 1244, 1106, 1240, 1072 | `ListTypeValues(GroupKey, Language)` | Oberfläche; `IOfferTypeTexts` (4) |
| Kunde und Vorgaben | `SearchCustomerOptions`, `GetCustomerOption` (`PaymentTermNumber`, `PriceListLegacyId`, `DiscountPercent`, `CurrencyId`) | Oberfläche |
| Adresse, Kontaktperson, Sprache, E-Mail, Anrede, Land | `SearchAddressOptions(Role)`, `GetAddressOption`, `GetSalutationOption`, `GetCountryOption` | Oberfläche; `IOfferAddressBook` (4, 5) |
| Artikel der Art | `SearchItemOptions(GroupTypeNumber, Language)`, `GetItemOption` (`GroupTypeNumber`, `IsWarehouseRent`, `UnitNumber`, `VatCodeDomesticId`, `IsDiscountAllowed`, `IsFlatPrice`) | Oberfläche; `IOfferItemCatalog` (2) |
| Preis | `FindItemPrice` → `PriceFinder` | `IOfferPriceSource` (2) |
| Preislisten | `ListPriceListOptions(DepartmentId)` (Filter Bereich oder ohne Bereich, `CTX:1098`) | Oberfläche |
| Währung und Kurs | `ListCurrencyOptions`, `GetCurrency(Id, RateDate)` | Oberfläche; `IOfferCurrencyRates` (2, 3) |
| MwSt.-Satz | `GetVatRateOn(VatCodeId, Date)`, `ListVatCodes` | `IOfferVatRates` (2, 3) |
| Textblöcke | `ListTextBlockGroups`, `GetTextBlockGroup` (Texte je Sprache) | Oberfläche |
| Kalkulationsschema | `ICalculationTemplateRepository`, `QuotationCalculationPlan` (gleiches Modul) | direkt (3) |
| Agenten der Kalkulation | Kunden mit Agent-Kennzeichen (`usp_CUST_GetCustomerAgentList`, `CTX:411`) | Oberfläche |
| Freigabegrenze | `ListApprovalLimits` (Anwendung 78) | `IOfferApprovalLimits` (3) |
| Druckvorlage | `ListTemplates`, `GetTemplateContent(Id, Language)` | `IOfferTemplateSource` (4) |
| Mailtext | `IMailTextRepository`, `MailTextPlaceholders` (gleiches Modul) | direkt (5) |
| PDF | `IPdfRenderer`, `PrintDocument` (`Helios.Shared`) | direkt (4) |
| Formatierter Text | `RichText`, `RichTextPlaceholders`, `LegacyRtf`; `RichTextEditor`, `RichTextView` | direkt |
| Dossiers, die die Offerte führen (Löschverbot, Verweise) | `FindDossiersByQuotation` des Dossiers (Vertrag 2.3) | `IOfferDossierDirectory` (7) |

Durch die zentralen Vorarbeiten ersetzt (Vertrag 5): `ListUsers` → `ListUserOptions` (VA-1); `GetCurrency(Id, RateDate)` → `GetExchangeRate` (VA-2); `PriceListLegacyId` an Bereich und Kunde → `PriceListId`, Standardpreisliste über `GetCompanyPricingDefaults` (VA-3). Fremde Namen für eigene Listen (Empfänger, Benutzer) löst die Offerte gebündelt über ihre Ports auf (Vertrag 2.1, K-2; `ListAddressOptionsByIds`, V-05).

### 6.3 Was fehlt

| Was | Für |
|---|---|
| Standardpreisliste der Firma als Abfrage (`Company.PriceListLegacyId` gibt es in der Domäne) | Preisfindung |
| Kunden mit Agent-Kennzeichen als Auswahl | Kalkulation |
| Textblöcke als Auswahl mit Suche und Sprache (heute nur Gruppen der Pflegemaske) | Texte |
| `RichTextEditorHandle` fügt nur reinen Text ein; für «Textblock einfügen» fehlt das Einfügen von formatiertem Text (bis dahin: anhängen) | Texte |
| Drucklayout (Briefkopf) und Vorschau im Modul Dokumente | Druck |
| `IMailSender` in `Helios.Shared` mit Umsetzung (SMTP, Zugangsdaten aus dem Geheimnisspeicher) | Mail, Nachfassen |
| Mandant und Systembenutzer ausserhalb einer Anfrage (Hintergrunddienst); die Abfragen der anderen Module verlangen einen angemeldeten Benutzer | Nachfassen |
| Dateispeicher (`IFileStorage` ohne Umsetzung) | Dokumentablage, Unterschriftsbilder, Ablage versandter PDF |
| Adressjournal im Modul Adressen | Eintrag beim Mailen (bis dahin `OfferEvent`) |
| Erledigt durch den Vertrag: Rundung und Rechnung stehen im Rechenkern `Helios.Shared.Domain.Pricing` (Vertrag 4, V-01); `OfferRounding` entfällt | Rechnung |

Zentral vergeben und von keinem Paket der Offerte zu bauen (Vertrag 5): Standardpreisliste (VA-3), `IMailSender` (V-08), Mandant und Systembenutzer für den Hintergrunddienst (V-09), Textblock-Auswahl und formatiertes Einfügen (V-10), Drucklayout (V-11), Dateispeicher und Dokumentablage (V-12).

### 6.4 Was die Offerte anderen liefert

| An | Was |
|---|---|
| Auftrag, Dossier | 5.10 |
| Dashboard («offene Offerten»: Status < 11, eigener Benutzer und Vertretene, innerhalb der Frist; `SP/usp_DASH_GetQuotationList.sql:35-84`) | `ListOffers` mit den Filtern Sachbearbeiter (mehrere), Status bis, Datum ab |
| Währung (C-004) | `IsCurrencyUsed(CurrencyId)` |
| Agentur-Bestellung | nichts: sie hängt am Auftrag (`clsOrder`, nach A09 §6) |
| Disposition, Planung | Die Planung liest Offertpositionen in einer Vereinigung mit den Auftragspositionen (`SP/usp_ORDE_Planning.sql:416-426`); der Teil, der Offert-Etappen in die Auswahl aufnimmt, ist auskommentiert (`:232-246`). Annahme: ohne Wirkung. Die Offerte liefert dafür nichts; `IOfferPositionReader` stünde bereit. |
| Auswertungen (`usp_RPLL_1000`, `1001`, `1002`, `1014`, `1015`) | Die Felder Status, Kontaktart, Besichtigungsdatum, Verkehrsträger bleiben erhalten |

---

## 7. Übernahme der Altdaten

Nach `_auftrag-maske.md` (Abschnitt «Übernahme» und «Export»). Exportdateien `tools/Helios.LegacyImport/exports/<befehl>.<Tabelle>.sql`.

| Reihenfolge | Befehl | Alt-Tabellen (Zeilen) | Ziel |
|---|---|---|---|
| 1 | `offers` | `tblQuotation` (68'785), `tblQuotationTask` (110'886), `tblQuotationAddress` (141'426), Texte aus `tblTextDetail` (gesamt 6'674'372 Zeilen, 4.9 GB; Anteil der Offerten unbekannt), `xst_AutoId` (305) | `offers`, `offer_stages`, `offer_stage_addresses`, `offer_number_counters` |
| 2 | `offer-positions` | `tblQuotationDetail` (506'195) | `offer_positions`, `offer_totals` |
| 3 | `offer-calculations` | `tblQuotationCarrier` (38'098), `tblQuotationCalculation` (168'979) | `offer_carriers`, `offer_calculation_lines` |

Voraus: Bereiche, Benutzer, Adressen, Kunden, Länder, Artikel, Preislisten, Währungen, MwSt., Typen, Kalkulationsschemas.

Zuordnung und Regeln:

- Schlüssel: `LegacyId` je Zeile; Verweise über die `LegacyId` der Zielmodule (dieselbe Auflösung wie in den vorhandenen Übernahmen, z. B. `CustomerImport`). Wert 0 oder nicht auffindbar → leer, alte Nummer in den Bericht.
- Gelöschte Zeilen (`dbStatus = 'D'`) werden nicht übernommen. Offerten ohne Nummer werden übergangen und gezählt.
- Doppelte Offertnummern: die jüngste behält die Nummer, die übrigen erhalten «{Nummer} (alt {LegacyId})»; im Bericht.
- Daten 01.01.1900 und Zeiten 00:00 → leer.
- Status wird als Nummer übernommen (auch 21–50). Ablehnungsgrund nur bei Status 11, sonst in den Bericht.
- Sprache der Offerte: Sprache der Kundenadresse, sonst Deutsch.
- Texte: je Feld der Text in der Sprache der Offerte, ersatzweise Deutsch, ersatzweise der erste nicht leere; Umwandlung mit `LegacyRtf.ToRichText` (interne Notizen und Bemerkung der Etappenadresse zu reinem Text). Der Bericht nennt je Offerte verlorene Formatierung und Offerten mit Texten in mehreren Sprachen, nie Inhalte. Export: ein `SELECT` über `tblQuotation` ⨝ `tblTextDetail` auf die sieben Textschlüssel (Spalten `intQuotationID`, `intTxtID`, `intLanguageID`, `strText`), ein zweites für die zwei Textschlüssel der Etappen.
- Positionen: `Kind` aus der heutigen Art der Artikelgruppe (3 mit `IsWarehouseRent` → 31; 5, 8, 9 oder fehlender Artikel → 0 «Übrige», im Bericht); Artikelnummer, Bezeichnung, Einheit, Schalter und MwSt.-Code aus dem heutigen Artikel. Beträge werden **unverändert** übernommen und nicht neu gerechnet; `offer_totals` erhält die Kopfbeträge mit `IsLegacySnapshot = true`, MwSt. leer. Erst eine Änderung im neuen System rechnet die Offerte nach Abschnitt 4 neu; das kann Beträge um Rappen verschieben und gehört zur Abnahme.
- Kurs der Offerte: aus dem Verhältnis `decNetFlatRate / decNetFlatRateFC`, wenn beide ≠ 0, sonst der Kurs am `OfferDate`; im Bericht gezählt.
- Kalkulation: `TemplateLineId` bleibt leer, weil das Original die Nummer des Schemas statt der Zeile speichert (A-039); `Kind` aus `intProfitOrTotal`; `CostSource` aus `IsServiceItem`/`IsSellItem`; `strSupplier` wird nur ausgewertet, wenn es sich als Liste von Etappen-Nummern lesen lässt, sonst in den Bericht (Format nicht gelesen). Der Kurs kommt gekürzt (F-14).
- Zähler: aus `xst_AutoId` die Zeilen, deren Name auf vier Ziffern endet und nicht mit `tbl` beginnt; der Vergeber gleicht zusätzlich mit den vorhandenen Nummern ab (3.7).
- Zu zählen und im Bericht zu nennen: Offerten mit `decDiscount2/3/4 ≠ 0` (F-01), mit `intVersion ≠ 1`, mit `IsFlatRate = 1`, Gebührenzeilen mit Rabattbetrag ≠ 0 (F-06), Zeilen mit `decDiscAmount2/3/4 ≠ 0`, Kopffelder aus 2.5 mit Inhalt, doppelte Artikel je Etappe.

Nicht übernommen: `tblQuotationDocument` (2.5); `strWordPath` (Pfade auf Netzlaufwerke); die Spalten aus 2.5; `tblDocument` mit Anwendung 78 und das Adressjournal mit Kontext 10 (folgen mit Dateispeicher bzw. Adressjournal; Mengen je Anwendung aus den Tabellenköpfen nicht ersichtlich: `tblDocument` 123'683, `tblAddressJournal` 116'986 Zeilen über alle Anwendungen).

---

## 8. Baupakete

Sieben Pakete. Jedes arbeitet nur in seinen Ordnern; gemeinsame Dateien (`DependencyInjection.cs`, `Program.cs`, `MenuCatalog.cs`, `screens.tsx`, `offerTabRegistry.ts` nach dem ersten Stand, `tools/Helios.LegacyImport/Program.cs`) ändert niemand, die Zeilen stehen im Bericht. Alle programmieren gegen die Signaturen dieses Entwurfs, auch wenn das andere Paket gleichzeitig entsteht.

Ordner je Paket `<X>` im Modul: `Helios.Modules.Quotation.Domain/<X>/`, `….Application/<X>/`, `….Infrastructure/Persistence/<X>/`, Tests `tests/Helios.Modules.Quotation.Tests/<X>/`, Adapter `src/Helios.Api/Integration/Quotation/<X>/`; Steuerung als eine Datei im Projekt `….Api`; Oberfläche unter `web/src/features/quotation/offers/`.

| Nr. | Paket | Ordner `<X>` | Steuerung | Oberfläche | Aufgabe |
|---|---|---|---|---|---|
| 1 | Kern | `Offers` | `OffersController.cs` | Dateien direkt in `offers/` | `Offer` mit Etappen, Adressen, Texten; Nummer, Status, Kopie, Suche, Journal; Rahmen der Maske |
| 2 | Positionen, Preise, Summen | `OfferPositions` | `OfferPositionsController.cs` | `offers/positions/` | `OfferPosition`, Abbildung auf den gemeinsamen Rechenkern (Vertrag 4), Summen, MwSt., Fremdwährung |
| 3 | Verkehrsträger und Kalkulation | `OfferCalculations` | `OfferCarriersController.cs` | `offers/international/` | `OfferCarrier`, Kalkulationszeilen, `OfferCostCalculator`, Freigabe |
| 4 | Druck | `OfferPrinting` | `OfferPrintController.cs` | `offers/print/` | Druckmodell, Katalog der Marken, Blöcke, PDF-Vorschau |
| 5 | Mail und Nachfassen | `OfferMailing` | `OfferMailController.cs` | `offers/mail/` | Offert-Mail, `RunOfferFollowUp`, Hintergrunddienst, Protokoll |
| 6 | Übernahme | `tools/Helios.LegacyImport/` (`OfferImport.cs`, `OfferPositionImport.cs`, `OfferCalculationImport.cs`, `exports/offers.*.sql`, `exports/offer-positions.*.sql`, `exports/offer-calculations.*.sql`) | – | – | Abschnitt 7 |
| 7 | Übergabe an Auftrag und Dossier | `OfferHandover` | `OfferHandoverController.cs` | – | 5.10 |

**Reihenfolge über alle drei Masken:** Vertrag 6 (Wellen 0 bis 4; die Adapter zu Dossier und Auftrag entstehen in Welle 3).

**Erster nutzbarer Stand:** Pakete 1 und 2 (anlegen, Etappen, Positionen, Summen) und Paket 4 in der ersten Stufe (Vorschau mit `[[Bestellung]]`, `[[Kostenzusammenstellung]]`, Text- und Wertmarken, ohne Briefkopf). Diese drei beginnen zuerst und gleichzeitig. Pakete 3, 6 und 7 können mitlaufen. Paket 5 setzt Paket 4 und `IMailSender` voraus.

### 8.1 Paket 1 – Signaturen

```csharp
// Domain/Offers
public sealed class Offer : AuditableEntity<OfferId>            // Fabrik Offer.Create(OfferData, string number, …)
{
    public IReadOnlyList<OfferStage> Stages { get; }
    public void Change(OfferData data);                          // Kopf und Texte; prüft 3.2, 3.6, 4.4
    public void ChangePricing(OfferPricingData data);            // Preisliste, Währung, Kurs, Pauschal, Pauschalbetrag, Gesamtrabatt
    public static Offer FromLegacy(OfferLegacyData data);        // Übernahme: ohne Regeln für neue Offerten
    public void ChangeStatus(int statusNumber, int? declineReasonNumber, string? declineText);
    public OfferStage AddStage(OfferStageData data);             // Number = höchste + 1
    public void ChangeStage(OfferStageId id, OfferStageData data);
    public void RemoveStage(OfferStageId id);
    public OfferStageAddress AddStageAddress(OfferStageId stageId, OfferStageAddressData data);
    public void ChangeStageAddress(OfferStageAddressId id, OfferStageAddressData data);
    public void RemoveStageAddress(OfferStageAddressId id);
    public void MarkOrdered(DateTimeOffset at);                  // Status 15
    public void MarkFollowedUp(DateTimeOffset at);               // Status 2
    public bool IsLocked { get; }                                // gelöscht oder umgewandelt
}
public static class OfferStatus { public const int Captured = 1, FollowedUp = 2, Negotiating = 3, DossierOpened = 10, Declined = 11, Reserved = 14, Ordered = 15; }
public static class OfferStatusRules { public static bool IsManual(int n); public static bool IsOpen(int n); /* < 11 */ }
public static class OfferNumbers { public const int FirstRunningNumber = 1001; public static string CounterName(string? abbreviation, int year); public static string Format(string counterName, int running); public static string FollowUp(string number, int sequence); }
public interface IOfferRepository : IRepository<Offer, OfferId> { Task<Offer?> GetWithStagesAsync(OfferId id, CancellationToken ct); }
public interface IOfferNumberAllocator { Task<string> NextAsync(string? abbreviation, int year, CancellationToken ct); }

// Application/Offers – Verträge für die anderen Pakete
public interface IOfferRecalculator { Task RecalculateAsync(OfferId id, CancellationToken ct); }                 // Umsetzung: Paket 2
public interface IOfferAmountReader { Task<IReadOnlyDictionary<OfferId, OfferAmounts>> GetAsync(IReadOnlyCollection<OfferId> ids, CancellationToken ct); } // Paket 2
public sealed record OfferAmounts(decimal Subtotal, decimal Discount, decimal TotalExclVat, decimal? VatAmount, decimal? TotalInclVat,
    decimal SubtotalForeign, decimal DiscountForeign, decimal TotalExclVatForeign, bool IsLegacySnapshot);
public interface IOfferStructureParticipant                                                                     // Pakete 2 und 3
{
    Task OfferCopiedAsync(OfferCopyContext context, CancellationToken ct);
    Task StageCopiedAsync(OfferId offerId, OfferStageId source, OfferStageId target, CancellationToken ct);
    Task StageRemovedAsync(OfferId offerId, OfferStageId stage, CancellationToken ct);
}
public sealed record OfferCopyContext(OfferId Source, OfferId Target, IReadOnlyDictionary<OfferStageId, OfferStageId> StageMap, OfferCopyMode Mode);
public enum OfferCopyMode { Manual = 0, FollowUp = 1 }
public interface IOfferCopier { Task<OfferId> CopyAsync(OfferId source, OfferCopyMode mode, CancellationToken ct); }   // benutzt von CopyOffer und Paket 5
public interface IOfferJournal { Task RecordAsync(OfferId id, OfferEventKind kind, string details, CancellationToken ct); }
public enum OfferEventKind { Created, Copied, StatusChanged, Printed, Mailed, FollowedUp, Ordered }
public static class OfferGuard { public static Result EnsureEditable(Offer offer); }
public static class OfferPermissions { public const string View = "quotation.offers.view", Edit = "quotation.offers.edit", Delete = "quotation.offers.delete"; }
// Ports: IOfferDepartmentDirectory, IOfferUserContext (6.2)
```

Befehle und Abfragen: `CreateOffer`, `UpdateOffer`, `DeleteOffer`, `CopyOffer`, `ChangeOfferStatus`, `AddOfferStage`, `UpdateOfferStage`, `RemoveOfferStage`, `CopyOfferStage`, `AddOfferStageAddress`, `UpdateOfferStageAddress`, `RemoveOfferStageAddress`, `GetOffer`, `ListOffers` (geblättert; Filter Bereich, Sparte, Nummer von/bis, Datum von/bis, Status, Status bis, Sachbearbeiter (mehrere), Berater, Kundenadressen, Referenz, freie Suche über Nummer, Titel und Namen der Etappenadressen, Lade-/Abladeort; mit Paket 3 dazu Verkehrsträger, Volumen, ETS/ETA Ort), `ListOfferEvents`, `IsCurrencyUsed`.

Routen (Präfix `api/v1/quotation/offers`, Routennamen `Offers.*`): `GET /`, `GET /{id}`, `POST /`, `PUT /{id}`, `DELETE /{id}`, `POST /{id}/copy`, `PUT /{id}/status`, `POST|PUT|DELETE /{id}/stages[/{stageId}]`, `POST /{id}/stages/{stageId}/copy`, `POST|PUT|DELETE /{id}/stages/{stageId}/addresses[/{addressId}]`, `GET /{id}/events`.

Oberfläche (Dateien in `web/src/features/quotation/offers/`): `OffersPage.tsx` (`export function OffersPage({ active, onDirtyChange }: ScreenProps)`), `offerApi.ts`, `offerTypes.ts`, `offerTabRegistry.ts`, `OfferSearchDialog.tsx`, `OfferHeaderForm.tsx`, `OfferAgentsSection.tsx`, `OfferStagesPanel.tsx`, `OfferStageAddressesPanel.tsx`, `OfferTextsTab.tsx`, `TextBlockPicker.tsx`.

```ts
// offerTypes.ts – Vertrag für die Teile der anderen Pakete
export interface OfferPartProps {
  offerId: string
  offerDate: string            // Stichtag
  language: string
  currencyId: string | null
  readOnly: boolean            // kein Recht, gesperrt oder gelöscht
  active: boolean
  stageId: string | null       // gewählte Etappe
  reloadKey: number            // erhöht sich, wenn der Kopf gespeichert oder neu geladen wurde
  onAmountsChanged(): void     // Summen neu laden
}
export interface OfferTabDefinition { key: string; label: string; order: number; render(props: OfferPartProps): JSX.Element }
// offerTabRegistry.ts
export const offerTabs: OfferTabDefinition[]          // Reiter der Maske
export const offerStageParts: OfferTabDefinition[]    // Teile unter der gewählten Etappe
export const offerHeaderParts: OfferTabDefinition[]   // Kästen neben dem Kopf (Summen)
export const offerToolbarActions: { key: string; label: string; order: number; render(props: OfferPartProps): JSX.Element }[]
```

Paket 1 füllt die Register mit seinen eigenen Teilen («Allgemein», «Textinhalte»). Die Zeilen für die Teile der anderen Pakete stehen in deren Berichten: Paket 2 `offerHeaderParts` «Währung und Beträge» und `offerStageParts` «Details»; Paket 3 `offerTabs` «International», «International Kalkulation»; Paket 4 `offerToolbarActions` «PDF»; Paket 5 «Mailen» und `offerTabs` «Nachfassen».

Die Felder Preisliste, Währung, Kurs, Pauschal, Pauschalbetrag und Gesamtrabatt gehören zum Kopf (`UpdateOffer`), werden aber im Kasten «Währung und Beträge» von Paket 2 gezeigt. Paket 2 ändert sie über `PUT /{id}/pricing` (eigener Befehl `ChangeOfferPricing` in `OfferPositions`, der `Offer.ChangePricing(OfferPricingData)` ruft und neu rechnet); `Offer.ChangePricing` gehört zu Paket 1. Die Antwort trägt die neue Versionsmarke des Kopfs; `OffersPage` übernimmt sie, ohne die Eingaben neu zu laden.

### 8.2 Paket 2 – Signaturen

```csharp
// Art der Position: PriceLineKind aus Helios.Shared.Domain.Pricing (gleiche Werte: Other = 0, Sales = 1, Service = 2, Rent = 3, Fee = 4,
// FlatNational = 6, FlatInternational = 7, WarehouseRent = 31); einen eigenen Typ OfferPositionKind gibt es nicht.
public sealed class OfferPosition : AuditableEntity<OfferPositionId> { /* 3.4 */ }
public interface IOfferPositionRepository : IRepository<OfferPosition, OfferPositionId> { Task<IReadOnlyList<OfferPosition>> ListByOfferAsync(OfferId id, CancellationToken ct); }
// Rechnung: gemeinsamer Rechenkern Helios.Shared.Domain.Pricing (Vertrag 4.2). Im Modul entfallen OfferRounding, OfferPricingInput,
// OfferLineInput, OfferLineResult, OfferVatLine, OfferCalculationResult und OfferCalculator; OfferPositionKind ist PriceLineKind.
// Paket 2 baut nur die Abbildung und ruft PriceCalculator.Calculate und VatCalculator.Calculate:
public static class OfferPricingMapping
{
    public static PriceHeader ToPriceHeader(Offer offer, bool homeCurrencyIsChf);          // Stufen 2–4 = 0; ohne Fremdwährung Kurs 1
    public static PriceLine ToPriceLine(OfferPosition position, bool isOptionStage);
}
public interface IOfferPositionReader   // für Pakete 3, 4, 7
{
    Task<IReadOnlyList<OfferPositionDto>> ListAsync(OfferId id, CancellationToken ct);
    Task<IReadOnlyList<OfferStageKindTotal>> GetStageKindTotalsAsync(OfferId id, CancellationToken ct);   // (StageId, Kind, Total, TotalForeign)
    Task<IReadOnlyList<VatLine>> GetVatLinesAsync(OfferId id, CancellationToken ct);                    // VatLine aus dem Rechenkern
}
// Ports: IOfferItemCatalog, IOfferPriceSource, IOfferVatRates, IOfferCurrencyRates (6.2)
```

Setzt um: `IOfferRecalculator`, `IOfferAmountReader`, `IOfferStructureParticipant`. Befehle: `AddOfferPositions`, `UpdateOfferPosition`, `RemoveOfferPosition`, `SetOfferPositionsDiscount`, `ChangeOfferPricing`, `RefreshOfferExchangeRate`; Abfragen: `ListOfferPositions(OfferId, StageId?)`, `GetOfferAmounts(OfferId)` (mit MwSt.-Zeilen und Warnungen). Routen: `GET /{id}/positions`, `POST /{id}/stages/{stageId}/positions`, `PUT|DELETE /{id}/positions/{positionId}`, `PUT /{id}/stages/{stageId}/positions/discount`, `GET /{id}/amounts`, `PUT /{id}/pricing`, `POST /{id}/pricing/refresh-rate` (Routennamen `OfferPositions.*`).

Oberfläche: `positions/OfferPositionsPanel.tsx` (sieben Unterreiter mit Anzahl im Titel, `CTX:1043-1066`; Lagermiete im Reiter «Miete» als eigene Gruppe; «Übrige» nur, wenn vorhanden und nur lesend; Umschalter «Fremdwährung»), `positions/OfferItemPicker.tsx`, `positions/OfferPricingBox.tsx`, `positions/offerPositionApi.ts`.

### 8.3 Paket 3 – Signaturen

```csharp
public sealed class OfferCarrier : AuditableEntity<OfferCarrierId> { public IReadOnlyList<OfferCalculationLine> Lines { get; } /* 3.5 */ }
public sealed record CostLineInput(CalculationLineKind Kind, bool IsIncluded, CalculationCostSource CostSource, decimal Quantity, decimal PriceForeign, decimal AmountForeign,
    decimal ExchangeRate, decimal Price, decimal Amount, decimal MarginPercent, decimal SalesPrice, decimal? VatRatePercent, decimal? AmountFromPositions);
public sealed record CostLineResult(decimal AmountForeign, decimal Price, decimal Amount, decimal MarginPercent, decimal MarginAmount, decimal SalesAmount, decimal VatAmount);
public enum MarginOverrideKind { None = 0, Percent = 1, Amount = 2, SalesAmount = 3 }
public sealed record CostTotals(decimal? AmountForeign, decimal Amount, decimal MarginPercent, decimal MarginAmount, decimal SalesAmount, decimal VatAmount, decimal ExtrasSalesAmount);
public static class OfferCostCalculator
{
    public static CostLineResult CalculateLine(CostLineInput input);
    public static CostTotals CalculateTotals(IReadOnlyList<(CostLineInput Input, CostLineResult Result, Guid? CurrencyId)> lines, MarginOverrideKind kind, decimal overrideValue);
}
public interface IOfferCarrierReader   // für Pakete 4 und 7
{
    Task<IReadOnlyList<OfferCarrierDto>> ListAsync(OfferId id, CancellationToken ct);          // frischt Zeilen mit CostSource ≠ 0 auf
}
// Port: IOfferApprovalLimits; benutzt IOfferVatRates, IOfferCurrencyRates und IOfferPositionReader aus Paket 2
```

Befehle: `AddOfferCarrier`, `UpdateOfferCarrier`, `RemoveOfferCarrier`, `CopyOfferCarrier` (mit Kalkulation, `CTX:1414`), `CreateOfferCalculation(CarrierId, TemplateId)`, `AddOfferCalculationLine`, `UpdateOfferCalculationLine`, `RemoveOfferCalculationLine`, `SetOfferCalculationLineStages`, `SetOfferCalculationMargin(CarrierId, MarginOverrideKind, Value)`, `ApproveOfferCarrier(CarrierId, bool)`. Routen unter `/{id}/carriers…` (Routennamen `OfferCarriers.*`). Setzt `IOfferStructureParticipant` um. Oberfläche: `international/OfferCarriersTab.tsx` (bindet `OfferAgentsSection` aus Paket 1 ein), `international/OfferCalculationTab.tsx`, `international/offerCarrierApi.ts`.

### 8.4 Paket 4 – Signaturen

```csharp
public sealed record OfferPrintModel { /* Kopf, Empfänger, Personen, Beträge, MwSt.-Zeilen, Etappen mit Adressen und Positionen, Verkehrsträger, Texte, Sprache, Währung */ }
public sealed record OfferPlaceholder(string Name, string Description, OfferPlaceholderKind Kind);   // Value, Text, Block
public static class OfferPlaceholderCatalog { public static IReadOnlyList<OfferPlaceholder> All { get; } public static IReadOnlyDictionary<string, string?> Values(OfferPrintModel model); }
public static class OfferBlocks { public static IReadOnlyList<PrintBlock> Build(string blockName, OfferPrintModel model); }
public sealed record OfferPrintComposition(PrintDocument Document, IReadOnlyList<string> Unresolved, IReadOnlyList<string> Warnings);
public static class OfferPrintComposer { public static OfferPrintComposition Compose(OfferPrintModel model, OfferPrintTemplate template, PrintLetterhead? letterhead); }
public sealed record OfferPrintTemplate(Guid Id, string Language, string Body, string Advertisement, string Footer, string Closing);
public sealed record OfferPdf(byte[] Content, string FileName, int PageCount, IReadOnlyList<string> Unresolved, IReadOnlyList<string> Warnings);
public interface IOfferPdfBuilder { Task<Result<OfferPdf>> BuildAsync(OfferId id, Guid templateId, CancellationToken ct); }   // benutzt von Paket 5
// Ports: IOfferTemplateSource, IOfferAddressBook, IOfferPeople, IOfferTypeTexts
```

Abfragen: `ListOfferPrintTemplates(OfferId)`, `GetOfferPdf(OfferId, TemplateId)`, `ListOfferPlaceholders`. Routen: `GET /{id}/print-templates`, `GET /{id}/pdf?templateId=` (`application/pdf`, Kopfzeilen `X-Helios-Unresolved`, `X-Helios-Warnings` als JSON), `GET /placeholders` (Routennamen `OfferPrint.*`). Oberfläche: `print/OfferPrintAction.tsx` (Vorlage wählen, PDF in neuem Reiter, Liste nicht ersetzter Marken), `print/offerPrintApi.ts`. Beschriftungen der Blöcke in de, fr, it, en in `OfferPrintLabels`.

### 8.5 Paket 5 – Signaturen

`PrepareOfferMail(OfferId, TemplateId) : IQuery<OfferMailDraftDto>`, `SendOfferMail(…) : ICommand`, `RunOfferFollowUp(DateOnly Today, bool DryRun) : ICommand<OfferFollowUpRunDto>`, `ListOfferFollowUps(OfferId?) : IQuery<…>`, `RetryOfferFollowUp(Guid Id) : ICommand`; `OfferFollowUpRules` (rein); `OfferFollowUpWorker : BackgroundService` in `….Infrastructure/OfferMailing/`; Einstellungen `Helios:Quotation:FollowUp` (`Enabled`, `CreatedAfter`, `WindowFrom`, `WindowTo`, `IntervalMinutes`, `MaxAttempts`). Ein Lauf von Hand (`POST /follow-up/run?dryRun=`) nur für Administratoren. Oberfläche: `mail/OfferMailDialog.tsx`, `mail/OfferFollowUpTab.tsx`, `mail/offerMailApi.ts`.

### 8.6 Pakete 6 und 7

Paket 6: drei Klassen nach dem Muster `public static class OfferImport { public const string Command = "offers"; public static Task<int> RunAsync(…) }`; es liest und schreibt die Tabellen über `context.Set<T>()` der Entitäten aus den Paketen 1 bis 3 und umgeht deren Regeln für Altdaten über Fabriken `…FromLegacy(…)`, die jedes Paket bereitstellt (`Offer.FromLegacy`, `OfferPosition.FromLegacy`, `OfferCarrier.FromLegacy`).
Paket 7: Abschnitt 5.10 mit den Signaturen und Datensätzen aus Vertrag 2.2 und 2.6 (`GetOfferSnapshot`, `MarkOfferOrdered`, `ReleaseOfferOrder`, `GetOfferSummaries`, `AssignOfferCustomer`, `SearchOfferOptions`, `GetOfferDossierProposal`, `GetOfferCapabilities`) und dem Port `IOfferDossierDirectory` samt Ersatz-Umsetzung; benutzt `IOfferRepository`, `IOfferPositionReader`, `IOfferCarrierReader`, `IOfferAmountReader`. Den Adapter des Ports baut Welle 3 (Vertrag 6, Paket V3-O).

### 8.7 Gemeinsame Zeilen (von der Zusammenführung einzutragen)

- `MenuCatalog.cs`: `["Quotation"] = "quotation.offers"`.
- `screens.tsx`: `OffersPage` aus `../features/quotation/offers/OffersPage`.
- `DependencyInjection.cs` des Moduls: Repositories, Vergeber, Leser, Teilnehmer (mehrfach für `IOfferStructureParticipant`), Rechner, `IOfferPdfBuilder`, Hintergrunddienst. `Program.cs`: `AddHeliosPrinting`; die Adapter aus `src/Helios.Api/Integration/Quotation/` werden in `IntegrationRegistration.cs` eingetragen (Vertrag 1.1, M-6), die Ersatz-Umsetzungen der Ports im Modul mit `TryAddScoped`.
- Migrationen: zentral, je Paket die neuen Tabellen laut Bericht.

---

## 9. Weggelassen und Abweichungen

### 9.1 Weggelassen (Vorschlag für Abschnitt D des Registers)

| Bereich | Was | Begründung |
|---|---|---|
| Offerte | Obere Liste «Anhänge», Tabelle `tblQuotationDocument`, Marke `[[Beilage]]` | Hängt an «Anhänge verwalten» (D-033, C-023); die Zeilen legt die Leseprozedur von selbst an (`SP/usp_QUOT_GetQuotationDocument.sql:118-148`). |
| Offerte | «Drucken Word», Spalte `strWordPath`, Papierschächte | Keine Word-Vorlagen mehr (C-029). |
| Offerte | Projektrabatt, Skonto, Allg. Abzug (Kopf) und die Rabattbeträge 2–4 der Zeile | In der Maske unsichtbar (`CTX:1682-1687`); die Rechnung dazu ist fehlerhaft (F-01, F-09). Die Übernahme zählt Werte ≠ 0. Kandidat bis zum Ergebnis der Übernahme. |
| Offerte | Offertenerfolg, Barrechnung | Unsichtbar; die Typgruppe 1515 fehlt (`CTX:1500-1501`, `:1668`). |
| Offerte | Kopfspalten ohne Feld (2.5) | Kein Feld in der Maske; die Übernahme zählt Inhalte. |
| Etappe, Position | Status der Etappe und der Position, geplantes Datum | Nur bei der Umwandlung geschrieben bzw. kein Feld. |
| Verkehrsträger | «Preis VK», MwSt., «ef. Menge», «ef. Betrag», Währung auf Ebene Verkehrsträger | Schreibgeschützte bzw. unsichtbare Spalten (`CTX:2291`, `:2297`, `:2299-2301`); kein gelesener Code füllt sie (`CM:1292-1306` schreibt vier andere Felder). |
| Kalkulation | `strSupplier` als Filtertext, `strCurrency` | Ersetzt durch die Zuordnung Zeile ↔ Etappe; Währung als Id. |
| Suche | Abgangs-/Ankunftshafen | Die beiden Felder tragen laut Maske «Chargeable weight» und «Motor-Fahrzeug» (`CTX:2214-2217`). |
| Maske | Menü Bearbeiten (Rückgängig, Ausschneiden, Alle auswählen, Editor öffnen) | Funktion des Browsers bzw. des Editors (D-007, D-020). |
| Client | `xsQuotationExtGrid`, `xsQuotationExtManager`, `QuotationDialogForm`, `PrintQuotationWithSort`, Luftfracht-Gewichte in `QM` | Nicht verdrahtet (2.5). |
| Datenbank | `W8sp_QUOT_*`, `usp_SYST_CorrectQuotationDetailDiscount`, `usp_SYST_UpdTextKeyCreateMissingText`, `usp_SYST_JOB_UpdQuationStatusAfterTransfer` | Ohne Aufrufer bzw. durch `MarkOfferOrdered` ersetzt (D-002). |
| Neu | Vorgabe Zahlungskondition 2 für den Bereich 49, feste Benutzernummern für Berater und Verkäufer | Im Masken-XML fest eingetragen (`CTX:41-44`); ersetzt durch Kundenvorgabe und Einstellungen. |

### 9.2 Abweichungen (Vorschlag für Abschnitt A des Registers)

| Bereich | Original | Nachbau |
|---|---|---|
| Offerte, Rechnung | Drei Rechenwege (Client, Nachfass-Prozedur, Druck) mit den Fehlern F-01 bis F-09 (B-001). | Ein Rechenkern auf dem Server, gemeinsam mit dem Auftrag (`Helios.Shared.Domain.Pricing`, Vertrag 4); Zeilen auf Rappen, Summen auf 5 Rappen, kaufmännisch. |
| Offerte, MwSt. | Erst im Druck, mit dem Satz am Drucktag (`SP/usp_QUOT_WORD_InitQuotation.sql:1221`). | Teil der Summen, Satz am Offertdatum; fehlender Satz wird gemeldet. |
| Offerte, Preis | Preis am Tagesdatum; Kurs gekürzt (A-046, A-047). | Stichtag Offertdatum (C-037); Kurs an der Offerte festgehalten. |
| Position | Art, Text und Schalter kommen bei jedem Laden aus dem Artikel; eine Position wandert mit der Artikelgruppe in einen anderen Reiter oder verschwindet (nach A14 §2.3). | Abschrift beim Einfügen; Lagermiete als eigene Art. |
| Offerte, Speichern | Alles zusammen; das Löschen einer Position speichert die ganze Offerte (`CTX:1762`). | Kopf mit Versionsmarke; Unterlisten zeilenweise und sofort. |
| Offerte, Nummer | Erst beim Speichern, ohne Schutz gegen gleichzeitige Vergabe. | Beim Anlegen auf dem Server, kollisionsfrei; Lücken möglich. |
| Offerte, Neu | Keine Etappe. | Etappe 1 wird mit angelegt. |
| Offerte, Status | Frei wählbar aus allen Auftragsstatus; kein Schreibschutz. | Regeln 3.6; schreibgeschützt nach der Umwandlung. |
| Offerte, Kopie | F-17. | Status 1, Datum heute, Ablehnung leer. |
| Offerte, Suche | Nur im Client auf den eigenen Bereich beschränkt; verkettetes SQL (F-16). | Auf dem Server; geblättert. |
| Kalkulation | F-10 bis F-15. | 4.7. |
| Offerte, Texte | RTF je Sprache (F-19). | Formatierter Text nach `formatierte-texte.md`, ein Text je Feld in der Sprache der Offerte; interne Notizen reiner Text. Erweitert den Geltungsbereich von C-018 um die Offerte. |
| Offerte, Druck | List & Label und Word; Marken werden still entfernt; Fehler F-18. | PDF aus `PrintDocument`; nicht ersetzte Marken werden gemeldet. |
| Offerte, Mail | Outlook auf dem Arbeitsplatz. | Versand durch den Server nach Bestätigung im Dialog. |
| Nachfassen | F-21 bis F-28. | 5.9. |
| Verkehrsträger | Zwei Felder mit irreführendem Namen. | Nach dem Inhalt benannt. |
| Freigabe | Nur im Client geprüft (`CM:157-174`). | Auf dem Server. |

---

## 10. Fragen an den Auftraggeber

1. **Optionale Etappen:** Heute zählen die Positionen von Etappen mit «Option» zum Gesamtbetrag und zur MwSt. der Offerte. Soll das so bleiben, oder zählen Optionen nicht zum Total? (Register C-038. Bis zum Entscheid: wie heute, getrennt ausgewiesen; Schalter `OptionStagesCountInTotal` im Rechenkern.)
2. **Absender der Mails:** Heute sendet der Sachbearbeiter die Offerte aus seinem Outlook. Neu sendet der Server. Unter welcher Adresse: persönliche Adresse des Sachbearbeiters (das Mailkonto braucht dafür das Recht «Senden als») oder eine gemeinsame Adresse mit Antwort an den Sachbearbeiter? Gilt dasselbe für die Nachfass-Mail?
3. **Nachfass-Mail:** Sie geht heute ohne Anhang und zu jeder Tageszeit hinaus. Soll die neue Offerte als PDF beiliegen (dann braucht es je Bereich eine Standard-Druckvorlage), und passt ein Versandfenster von 08:00 bis 17:00 an Werktagen? Wie soll bei Pauschalofferten nachgefasst werden (Vorschlag: Rabatt auf den Pauschalbetrag)?
4. **Umfang der Übernahme:** Es gibt 68'785 Offerten seit 2008, dazu Texte in einer Tabelle von 4.9 GB. Sollen alle Offerten mit Texten übernommen werden oder nur jene ab einem Stichjahr (ältere ohne Texte oder gar nicht)?
5. **Vorgaben bei neuer Offerte:** Berater/Vermittler und Verkäufer werden heute mit zwei fest hinterlegten Benutzern je Firma vorbelegt, die Zahlungskondition für einen einzelnen Bereich mit einem festen Wert. Was bedeuten diese Vorgaben, und sollen sie bleiben?

Die Fragen stehen im Register als C-038 und C-041 bis C-044. Als Annahme entschieden und bei der Abnahme zu bestätigen: Statusregeln und Schreibschutz (3.6), Kopie mit Datum heute (5.5), Gebühren und Gesamtrabatt (4.2; Register C-039, Schalter `HeaderDiscountAppliesToFees`), MwSt. bei Pauschal (4.4), Zeitfenster und Zusatzrabatt des Nachfassens (5.9), Verwendung der Abschnitte «Reinigungsofferte/Relocation» und «Objekt/Volumen» (unverändert übernommen).

**Nicht gelesen oder offen:** Inhalt der drei Druckvorlagen (welche Marken sie verwenden); Blockmethoden `BestellungKompakt…`, `BestellungKomplex…`, `BestellungOption`, `Termine` in `FW`; Rahmenaktion `ExtendedCopy`; `usp_QUOT_NewQuotationCalculation` (nur über `QuotationCalculationPlan` und A14); Format von `strSupplier`; wo der Hinweistext des Bereichs für Offerten über CHF 50'000 gedruckt wird; Anteil der Offerten an `tblTextDetail`, `tblDocument` und `tblAddressJournal`; ob Rabatte 2–4, `intVersion ≠ 1` und doppelte Artikel in den Daten vorkommen.
