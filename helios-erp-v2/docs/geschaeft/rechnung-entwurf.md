# Entwurf: Masken «Rechnung» und «Serienfakturierung»

Stand: 26.11.2026. Bauplan für das Modul `Helios.Modules.Invoice` (Schema `invoice`). Grundlage:
`docs/geschaeft/_auftrag-entwurf.md`, `docs/geschaeft/geschaeftskern-vertrag.md` (Kürzel `V`;
er geht diesem Entwurf vor), `docs/geschaeft/_auftrag-bau.md`, `docs/druck/druckgrundlage.md`,
`docs/abweichungen-vom-original.md` (Kürzel `Reg.`). Offerte, Dossier und Auftrag sind gebaut
(`OE`, `DE`, `AE` = deren Entwürfe).

**Kennzeichnung.** Eine Fundstelle ohne Zusatz ist für diesen Entwurf gelesen. «nach A07», «nach
A15», «nach A09» heisst: aus der Analyse übernommen, hier nicht erneut gelesen. «Annahme» = nicht
belegt, nach den Grundsätzen entschieden, bei der Abnahme zu bestätigen. «neu» = im Original nicht
vorhanden. Fehler des Originals sind aus dem Code gelesen und nicht an Daten geprüft.

**Kürzel der Fundstellen** (relativ zum Projektstamm `XS Analyzer/`):

| Kürzel | Pfad |
|---|---|
| `IM`, `SM` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsInvoiceManager.cs`, `xsInvoiceSeriesManager.cs` |
| `BL` | `decompiled/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsINVO.cs` |
| `XI`, `XS` | `output/sys/XS_SYS_V250_Welti/contexts/Invoice.resolved.xml`, `InvoiceSeries.resolved.xml` |
| `SP/`, `TBL/`, `FN/` | `output/db/XS_ERP_V250_Welti/sql/procedures/`, `…/tables/`, `…/functions/` |
| `A07`, `A09`, `A15` | `output/analysis/framework/07-logic-invoice-quotation-rent.md`, `09-reporting-printing.md`, `15-manager-invoice.md` |
| `H/` | `helios-erp-v2/` |

**Name des Aggregats.** Die Rechnung heisst im Code `InvoiceDocument`, nicht `Invoice`: Ein Typ
`Invoice` im Namensraum `Helios.Modules.Invoice.…` wird vom Compiler als Namensraum gelesen
(gleicher Grund wie `OrderEntry` im Modul `Order`, V Kopftabelle).

Inhalt: 1 Zweck und Ablauf · 2 Aufbau der Masken · 3 Datenmodell · 4 Regeln und Rechnungen ·
5 Abläufe und Aktionen · 6 Schnittstellen · 7 Übernahme der Altdaten · 8 Baupakete ·
9 Weggelassen und Abweichungen · 10 Fragen an den Auftraggeber.

---

## 1. Zweck und Ablauf

1. In der Maske «Rechnung» entsteht aus den Leistungen eines Dossiers eine Rechnung oder
   Gutschrift an einen Debitor; die Maske «Serienfakturierung» erzeugt für ein Dossier die
   periodischen Mietrechnungen aller Aufträge in einem Lauf.
2. Eine Rechnung wird aus dem Dossier heraus angelegt («Neue Rechnung»): Die Maske zeigt links die
   fakturierbaren Etappen aller Aufträge des Dossiers; der Benutzer kreuzt an, was auf diese
   Rechnung gehört, und erhält die Positionen als Vorschlag (`XI:90-107`, `XI:311-335`,
   `SP/usp_INVOv2_GetInvoiceOrderListTemp.sql:115-141`).
3. Eine Rechnung ohne Auftrag entsteht über «Neu → Rechnung» mit Bereich, Sparte, Kunde,
   Rechnungsart und Valutadatum; die Positionen erfasst der Benutzer von Hand (`XI:52-80`, `XI:978`).
4. Der Benutzer ergänzt oder ändert Positionen (Menge, Stunden/Periode, Preis, Rabatt, MwSt.,
   Konto, Text), wählt Zahlungskondition, Währung, Bank und Kopf-/Fusstext; die Maske rechnet
   Netto, Rabatt, MwSt., Gesamtbetrag und Rundung.
5. Gespeichert ist die Rechnung ein Entwurf (Status 35, ohne Nummer); ihre Auftragspositionen sind
   damit für andere Rechnungen vergeben (`SP/usp_INVO_SaveInvoice.sql:318`, `:847-851`).
6. Mit «Rechnung wurde definitiv erstellt. Rechnung wird transferiert.» erhält die Rechnung ihre
   Nummer und die Zahlungsreferenz, wird unveränderlich (Status 45) und geht an die Buchhaltung
   (Abacus); Auftragspositionen und Auftrag steigen auf 45 (`XI:1190`, `IM:1234-1250`,
   `SP/usp_INVO_SaveInvoice.sql:1100`, `:943-959`).
7. Gedruckt wird als PDF mit Briefkopf, Positionen, Summenblock, MwSt.-Ausweis und QR-Zahlteil;
   die Rechnung geht auf Papier oder als Anhang einer E-Mail an den Debitor.
8. Teil-, Akonto-, Schluss- und Sammelrechnung sind keine eigenen Arten: Sie entstehen durch die
   Auswahl der Etappen und Positionen, durch Positionen auf dem Akontokonto und durch das Kennzeichen
   «Abschlussrechnung» der Mietposition (nach A15 6).
9. Korrigiert wird eine definitive Rechnung nie: «Neue Kopie anlegen» erzeugt daraus eine
   Gutschrift (`XI:979`, `SP/usp_INVOv2_CopyInvoice.sql:123-142`).
10. Weiter geht es in die Buchhaltung (offene Posten, Zahlungen und Mahnungen führt Abacus, 4.14),
    ins Dossier (spätestes Rechnungsdatum für den Abschluss) und in den Auftrag (Status der
    Positionen).

---

## 2. Aufbau der Masken

### 2.1 Maske «Rechnung» (Context `Invoice`, Fenster 1270 × 900, `XI:586`)

Manager: `xsInvoiceManager` (`XI:923`). Laden `usp_INVOv2_InitGetInvoice`, Vorschlag
`usp_INVOv2_InitNewInvoice` / `…InitNewInvoiceWithoutOrder` / `…InitNewInvoiceDetail`, Kopie
`usp_INVOv2_CopyInvoice`, Speichern Methode `SaveInvoice` → `usp_INVO_SaveInvoice`, Druck Methode
`PrintInvoiceSeries` (`XI:478-506`). Tabellen `tblInvoice`, `tblInvoiceDetail`.

| Teil | Inhalt | Dahinter | Rang | Fundstelle |
|---|---|---|---|---|
| Menü «Datei → Neu» | «Rechnung» (ohne Auftrag), «Neue Kopie anlegen»; «Speichern», «Drucken» | `AddNew`, `Save`, `Print` | Kern | `XI:976-984` |
| Menü «Bearbeiten» | «Aktualisieren», «Suchen» (F3), «Löschen»; Rückgängig, Ausschneiden usw. | Rahmen | Kern (Suchen, Löschen), Rest Rahmen | `XI:988-1003` |
| Werkzeugleiste «Rechnungsverwaltung» | Neu, Speichern, Drucken, Suchen | – | Kern | `XI:1006-1020` |
| Links oben: Gruppe «Auftrag» | Liste der fakturierbaren Etappen: Ankreuzfeld, «Auftr.-Nr.», «Dokumentennr.», «Datum (Von)» (änderbar) | `tblInvoiceOrderList` | Kern | `XI:1023-1028` |
| Links unten: Gruppe «Betrag» | je in Haus- und Fremdwährung: «Nettobetrag», «Rabattbetrag», «MwSt.-Betrag», «Gesamtbetrag», «Rundung», Akonto (Beschriftung unsichtbar, Felder sichtbar), «Ausstehend», Schaltfläche «Akonto» | `tblInvoice` | Kern | `XI:1037-1080` |
| Reiter «Allgemein», Gruppe «Rechnung» | «Bereich», «Sparte» (beide gesperrt), «Sachbearbeiter»\*, «Rechnungs-Nr.» (gesperrt), «Rechnungsstatus» (gesperrt), «Gutschrifts-Dossier/-Kostenstelle»\*, «Belastungs-Dossier/-Kostenstelle», «Rechnungsdatum» (gesperrt), «Periodendatum», «Valutadatum», «Gesamtrabatt (%)», «Bank»\*, «Rechnungsart»\*, «Zahlungskondition»\*, «Währung»\* mit Kurs (gesperrt), «MwSt.»\*, Kästchen «Rechnungspositionen Mengen/Stunden wie Auftrag», Auswahl «QR oder Bank (leer)», Kästchen «Rechnung wurde definitiv erstellt. Rechnung wird transferiert.» | `tblInvoice` | Kern | `XI:1140-1192` |
| Reiter «Allgemein», Gruppe «Debitor» | «Kunde»\* mit Suche, «Kunden-Nr.», «Rechnungsadresse» (Adresse und Kontakt), «Adresse (alternativ)» (freier Adresstext), «Kunden laden» | `tblInvoice` | Kern | `XI:1195-1242` |
| Reiter «Details» → «Liste» | Positionen: Ankreuzfeld, «Auftr.-Nr.», «Konto Nr.» (änderbar), «Typ», «Dokumentnr.», «Artikel», «Stunden/Periode», «Menge», «Preis», «Rabatt», «MwSt.», «Nettobetrag», «Rabattbetrag», «MwSt.-Betrag», «Gesamtbetrag»; Betragsspalten je Währung | `tblInvoiceDetail` | Kern | `XI:1283-1302` |
| Reiter «Details» → «Position» | «Textblock» (formatiert), «Auftr.-Nr.», «Dokumentnr.», «Name» (nur bei überschreibbarem Artikel), «Typ», «Konto Nr.», «Konto», «MwSt.»\*, «Datum (Von)», «Datum (Bis)», «Abschlussrechnung» (die drei letzten nur bei Typ Miete, `XI:535-537`) | `tblInvoiceDetail` | Kern | `XI:1305-1360` |
| Leiste der Positionen | «Hinzufügen», «Fremdwährung» (schaltet die Betragsspalten um), Blättern, Suchen | – | Kern | `XI:1366-1380` |
| Reiter «Kopf-/Fussbereich» | «Kopfbereich», «Fussbereich» (formatierte Texte) | `strHeader`, `strFooter` | Kern | `XI:1383-1390` |
| Dialog «Neue Rechnung erstellen (ohne Auftrag)» | «Bereich»\*, «Sparte»\*, «Kunde»\*, «Rechnungsart», «Datum (Valuta)»; Bereich nur für Administratoren wählbar | `usp_INVOv2_InitNewInvoiceWithoutOrder` | Kern | `XI:52-80`, `XI:198`, Layout ab `XI:632` |
| Dialog «Neue Rechnungsposition erstellen» | «Auftr.-Nr.», «Artikel»\*, «Typ», «Preis», «Rabatt», «MwSt.»\*, «überschreibbarer Text» | `usp_ITEM_GetItemList`, Befehl `Generic` | Kern | `XI:689-720`, `XI:124-151` |
| Dialog «nach Daten suchen» | Kriterien «Bereich» (nur Administratoren), «Sparte», «Rechnungs-Nr.» von/bis, «Rechnungsdatum» von/bis, «Status», «Sachbearbeiter», «Referenz», «Volumen», «Verkehrsträger», «ETS/ETA Ort», «Abgangs-/Ankunftshafen», «Lade-/Abladeadresse», «Betrag» von/bis, Kundenliste zum Ankreuzen; Treffer «Re.-Nr.», «Re.-Datum», «Kunden-Nr.», «Kunde», «Rechnungsart», «Betrag», «Währung», «Sachbearbeiter» | `usp_INVO_GetInvoiceList` | Kern | `XI:741-847`, `XI:197` |
| Dialog «Akonto» | frühere Akontorechnungen: «Rechnungs-Nr.», «Rechnungsdatum», «Gesamtbetrag», «bezaht», «offener Betrag», «Letzte Zahlung» | `tblInvoiceAkonto` (nur im Client) | Kern, berichtigt (F-12) | `XI:864-903` |
| Kostenstellen einer Position | Liste «Kostenstelle», «Stunden/Periode», «Menge», «Preis», «Nettobetrag», «Max. Wert übernehmen» | `tblInvoiceCostCenter` (0 Zeilen, `TBL/tblInvoiceCostCenter.sql:2`); Raster unsichtbar (nach A15 2.4) | tot | `XI:1252-1275` |
| Felder «Projektrabatt», «Skonto», «Allg. Abzug» | Rabattstufen 2 bis 4, unsichtbar, vom Manager aber aus dem Auftrag gefüllt und gerechnet | `decDiscount2..4` | Zusatz (4.5) | `XI:1167-1172`, `IM:650-664` |
| Kästchen «QR oder Bank (leer)» | unsichtbar, an dasselbe Feld gebunden wie die sichtbare Auswahl | `IsISR` | tot | `XI:1188` |
| Barrechnung, «zu bezahlen bis» | Der Manager sucht die Controls, die Maske hat sie nicht (nach A15 3.6, 7.4) | `IsCashInvoice`, `dtmPrintedDate` | tot | `TBL/tblInvoice.sql:44`, `:48` |
| Komponente Crystal Reports, Befehl `PrintInvoice` | ohne Aufrufer (nach A09) | – | tot | `XI:505` |

\* = Pflichtfeld der Maske.

Die Maske hat keinen Menüpunkt «Neue Rechnung aus Auftrag»: Diesen Weg öffnet das Dossier mit
Dossier, Auftrag, Kunde, Bereich und Sparte (`XI:571-577`; Leiste «Rechnung» des Dossiers,
`output/sys/XS_SYS_V250_Welti/contexts/Project.resolved.xml:1557`; DE 2.1).

### 2.2 Maske «Serienfakturierung» (Context `InvoiceSeries`)

Manager: `xsInvoiceSeriesManager` (`XS:758`). Vorschlag `usp_INVOv3_InitNewInvoiceSeries`, Laden
`usp_INVOv3_InitGetInvoiceSeries`, Speichern Methode `SaveInvoiceSeries` →
`usp_INVOv3_SaveInvoiceSeries` (nach A15 9), Druck `PrintInvoiceSeries` mit `@intDialog = 2`,
`@IsSeries = 1` (`XS:194-204`).

| Teil | Inhalt | Rang | Fundstelle |
|---|---|---|---|
| Menü | «Neu», «Speichern», «Drucken», «Suchen» | Kern | `XS:798-820` |
| Dialog «Neue Serie erstellen» | «Dossier»\* (nur nach Abschlussdatum aktive), «MwSt.»\* (Sätze zum Tagesdatum), «Sachbearbeiter», «Quartal», «Periodenende» | Kern | `XS:664-690`, `XS:7-20`, `XS:56-61` |
| Kopf | «Dossier», Kästchen «Rechnung wurde definitiv erstellt. Rechnung wird transferiert.» (gebunden an `tblProject.IsTransfered`) | Kern | `XS:870-871` |
| Gruppe «Rechnung» | eine Zeile je Rechnung: Ankreuzfeld, «Versand», «Rechnungs-Nr.», «Belastungs-Dossier/-Kostenstelle», «Rechnungsdatum», «Valutadatum», «Kunde», «Rechnungsadr.», «Kontakt», «QR», Beträge, «Rundung», «Akonto», «Ausstehend» | Kern | `XS:878-903` |
| Gruppe «Rechnungsdetail» → «Liste» | Positionen der gewählten Rechnung: wie 2.1, zusätzlich «Referenz»; «Konto Nr.» gesperrt | Kern | `XS:914-936` |
| Gruppe «Rechnungsdetail» → «Position» | wie 2.1 | Kern | `XS:939-994` |
| Dialog «Neue Rechnungsposition erstellen» | wie 2.1 | Kern | `XS:711-742` |
| Suchdialog | Dossiers nach Bereich, Sparte, Dossier-, Auftrags-, Rechnungsnummer, Datum, Bezeichnung, Kunde und den Angaben des Auftrags | Kern | `XS:208-240` |
| «Aborechnung» (`NewInvoiceSubscription`, `usp_INVOv4_InitNewInvoiceSeries`) | Aufgabe und Befehl sind vorhanden; das Menü «Neu» löst nur `NewInvoiceSeries` aus | tot (Frage 6) | `XS:25`, `XS:64-80`, `XS:644`, `XS:799` |
| «zu bezahlen bis», «Fremdwährung anzeigen», «Periodenende» im Kopf | unsichtbar | tot | `XS:873-875`, `XS:886` |

Die Serie ist im Original ein Mietlauf: Vorgeschlagen wird je Auftrag des Dossiers, der offene
Mietkonto-Positionen hat, eine Rechnung (`SP/usp_INVOv3_InitNewInvoiceSeries.sql:296-299`,
`:461-472`). Ohne Mietkonto liefert sie nichts.

### 2.3 Was die Masken aus Teilen brauchen, die noch nicht gebaut sind

| Teil | Wofür | Stand im Nachbau | Folge |
|---|---|---|---|
| Rückmeldung (`tblPostOrderTask*`, 417'118 Zeilen) | Dienstleistungs-Positionen aus rückgemeldeten Stunden (`SP/usp_INVOv2_InitNewInvoiceDetail.sql:304-306`); Lohnarten-Zuschläge (`:429-528`) | nicht gebaut | Port mit Ersatz: Dienstleistungen kommen aus den Auftragspositionen, wie im Original bei fehlender Rückmeldung (`:919-922`) |
| Mietkonto (`tblCustRentAccount*`) | Mietpositionen mit Perioden; die ganze Serienfakturierung | nicht gebaut | Port mit Ersatz: Mietpositionen kommen aus den Auftragspositionen; die Serie meldet «Mietkonto nicht verfügbar». (Gesamtplan) Adapter `Integration/Invoice/Rental/InvoiceRentSourceAdapter.cs` mit Paket MV in Welle W1 (`warehouse-gesamtplan.md` 3.6) |
| Lager (Status 20 bis 22 der Position) | Verkauf und Miete sind erst ab Status 21 fakturierbar (R-11) | nicht gebaut | Untergrenze ist eine Einstellung; bis zum Lager 15 (8.6). (Gesamtplan) Lagerbuchungen mit Paket LB in Welle W3; Umstellung nach Frage G-2 |
| Dokumentablage (V V-12) | Ablage des PDF der definitiven Rechnung | Welle 4 | Port mit Ersatz: PDF wird bei Bedarf neu erzeugt |
| Abacus-Schnittstelle | Übergabe der definitiven Rechnungen | eigenes späteres Paket | Das Modul stellt die Übergabesätze bereit (4.13) |

---

## 3. Datenmodell für den Nachbau

Schema `invoice`. Namensraum der Domäne `Helios.Modules.Invoice.Domain.Invoices` (Rechnung) und
`…Domain.Series` (Serie). Alle Tabellen tragen Mandant, Audit-Angaben und Versionsmarke wie die
gebauten Module; gelöscht wird logisch.

### 3.1 Aggregat `InvoiceDocument` (Tabelle `invoices`; alt `tblInvoice`, `TBL/tblInvoice.sql:6-63`)

Die Rechnung wird mit ihren Positionen als Ganzes geladen und gespeichert (wie im Original, das
Kopf und Positionen bei jedem Speichern neu schreibt, nach A07 3.2).

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `Id` | `InvoiceDocumentId` (`Guid`, Version 7) | ja | neu; alt `intInvoiceID` → `LegacyId` |
| `Number` | `long?` | ab Status 45 | `intInvoiceNo` (0 = keine) |
| `Kind` | `InvoiceKind { Invoice = 1, CreditNote = 2 }` | ja | `intPaymentType`, Typgruppe 1189 (nach A15 2.1) |
| `Status` | `int` (35, 45; 40 nur aus Altdaten) | ja | `intStatus`, Typgruppe 1092 |
| `DossierId` | `Guid` | ja | `intProjectID` («Gutschrifts-Dossier») |
| `TargetDossierId` | `Guid?` | bei internem Kunden | `intTargetProjectID` («Belastungs-Dossier») |
| `DepartmentId`, `BranchId` | `Guid`, `Guid?` | ja, nein | `intCompDepID`, `intCompDepBraID` |
| `ResponsibleUserId` | `Guid` | ja | `intInvoiceUserID` |
| `CustomerId` | `Guid` | ja | `intCustomerID` |
| `InvoiceAddressId`, `InvoiceContactId` | `Guid?` | nein (leer = Kundenadresse, `SP/usp_INVO_SaveInvoice.sql:324-329`) | `intInvoiceAddrID`, `intInvoiceAddrDID` |
| `AddressText` | `string` (reiner Text, mehrzeilig, höchstens 500) | nein | `strAddressText` («Adresse (alternativ)»); ersetzt im Druck den Adressblock, wenn er druckbare Zeichen enthält (`SP/usp_INVO_LL_InitInvoiceSeries.sql:607-609`) |
| `Language` | `string` (`de`, `fr`, `it`, `en`) | ja | Sprache der Rechnungsadresse, sonst der Kundenadresse (`SP/usp_INVO_SaveInvoice.sql:331-335`), sonst `de` |
| `InvoiceDate` | `DateOnly` | ja | `dtmInvoiceDate` |
| `ValueDate` | `DateOnly?` | nein | `dtmValueDate` (01.01.1900 = leer) |
| `PeriodEndDate` | `DateOnly` | ja | `dtmPeriodEndDate` |
| `PaymentTermNumber` | `int` | ja | `intConditionID`, Typgruppe 1273 |
| `CurrencyId`, `ExchangeRate` | `Guid`, `decimal(18,6)` | ja | `intCurrencyID`, `intConversionRate` (`decimal(10,4)`) |
| `VatCodeId` | `Guid` | ja | `intVATID` (Vorgabe für die Positionen, 4.6) |
| `BankId` | `Guid` | ja | `intBankID` |
| `PaymentSlipKind` | `PaymentSlipKind { None = 0, LegacyEsr = 1, Qr = 2 }` | ja | `IsISR`, Typgruppe 1630 (1 «ESR» ist dort gelöscht, nach A07 3.5); `LegacyEsr` nur aus Altdaten |
| `PaymentReferenceType`, `PaymentReference` | `PaymentReferenceType { None, Qrr, Scor }`, `string(27)` | ab Status 45 mit Zahlteil | die Stellen zwischen `>` und `+` aus `strISRNumber` (`SP/usp_INVO_SaveInvoice.sql:1120-1128`) |
| `DiscountPercent`, `Discount2Percent` bis `Discount4Percent` | `decimal(5,2)`, 0 bis 100 | ja | `decDiscount` bis `decDiscount4` |
| `HeaderText`, `FooterText` | formatierter Text (`docs/druck/formatierte-texte.md`) | nein | `strHeader`, `strFooter` (RTF) |
| `NetAmount`, `DiscountAmount`, `VatAmount`, `GrossAmount`, `AdvanceAmount` und je `…Foreign` | `decimal(18,2)` | ja | `decNetAmount`, `decDisAmount`, `decVATAmount`, `decGrossAmount`, `decAkonto`, `…FC` |
| `RoundingDifference` | `decimal(5,2)` | ja | `decRoundingDifference`; neu mit umgekehrtem Vorzeichen (R-36) |
| `IsSeries`, `SeriesRunId` | `bool`, `Guid?` | ja, nein | `IsInvoiceSeries`; Lauf ist neu |
| `SourceInvoiceId` | `Guid?` | nein | neu: Rechnung, aus der die Gutschrift entstand (das Original merkt sie sich nicht) |
| `FinalizedAt`, `FinalizedByUserId` | `DateTimeOffset?`, `Guid?` | ab Status 45 | neu |
| `DebtorSnapshot`, `PaymentSnapshot` | Wertobjekte (jsonb) | ab Status 45 | neu: was Druck und Übergabe unverändert brauchen (3.6) |
| `LedgerExportState`, `LedgerExportedAt` | `LedgerExportState`, `DateTimeOffset?` | ja | neu; alt nur `IsReadyForTransfer` |
| `IsLegacy`, `LegacyId` | `bool`, `int?` | ja, nein | übernommene Rechnung: Beträge werden nie neu gerechnet (7) |

Nicht im Modell: `intTargetCompDepID`, `intTargetCompDepBraID` (die Bedingung `TargetDepartment.Visible`
wird genannt, aber nirgends definiert, `XI:5`, `XI:524-570`), `IsCashInvoice`, `dtmPrintedDate`,
`dtmSesamTransferDate`, `intAlternateCompanyID`, `intSesamID` (steht im `DebtorSnapshot`),
`IsExport` (9.1).

### 3.2 `InvoiceLine` (Tabelle `invoice_lines`; alt `tblInvoiceDetail`, `TBL/tblInvoiceDetail.sql:6-52`)

Gespeichert werden nur die angekreuzten Positionen (`XI:12`, `SP/usp_INVO_SaveInvoice.sql:851`).

| Feld | Typ | Pflicht | Herkunft |
|---|---|---|---|
| `Id`, `InvoiceId` | `InvoiceLineId`, `InvoiceDocumentId` | ja | `intInvoiceDID` (im Original über mehrere Speicherungen nicht stabil, nach A07 3.2), `intInvoiceID` |
| `Sequence` | `int` | ja | neu; das Original kennt keine Reihenfolge und sortiert im Druck (R-90) |
| `Origin` | `InvoiceLineOrigin { Manual = 0, OrderPosition = 1, Feedback = 2, RentAccount = 3, Copy = 4 }` | ja | neu |
| `OrderId`, `OrderNumber`, `OrderReference` | `Guid?`, `int`, `string(100)` | nein | `intOrderID`; Nummer und Kundenreferenz als Kopie für Liste und Druck (`SP/usp_INVO_LL_InitInvoiceSeries.sql:724`, `:728`) |
| `OrderTaskId`, `DocumentNumber` | `Guid?`, `int` | nein | Etappe statt Rückmeldung (`intPostOrderTaskID`); `intDocumentNo` = Etappennummer (`SP/usp_INVOv2_InitNewInvoiceDetail.sql:715`) |
| `OrderPositionId` | `Guid?` | nein | `intOrderDID` |
| `ItemId`, `ItemNumber`, `ItemName`, `UnitNumber` | `Guid`, `string(50)`, `string(500)`, `int` | ja | `intItemID`; Bezeichnung in der Sprache der Rechnung, bei überschreibbarem Artikel der Text des Benutzers (`strDummyItemDesc`; `SP/usp_INVO_LL_InitInvoiceSeries.sql:813`) |
| `IsOverwritable`, `IsDiscountAllowed`, `IsFlatPrice` | `bool` | ja | Momentaufnahme des Artikels (im Original nur im DataSet: `IsDummyItem`, `IsDiscountAllowed`, `IsCalculateFlat`, `SP/usp_INVOv2_InitNewInvoiceDetail.sql:415-416`) |
| `Kind` | `PriceLineKind` (V 4.2) | ja | `intItemType` (nur im DataSet); Sonderfall R-25 |
| `TextBlock` | formatierter Text | nein | `strTextBlock` |
| `LedgerAccountId`, `LedgerAccountNumber` | `Guid?`, `string(20)` | Nummer ab Status 45 | `strAccountNo` |
| `Quantity`, `Factor` | `decimal(18,2)` | ja | `decQty`, `decHRPeriod` |
| `UnitPrice`, `UnitPriceForeign` | `decimal(18,2)` | ja | `decPrice`, `decPriceFC` |
| `DiscountPercent` | `decimal(5,2)` | ja | `decDiscount`; nach der Rechnung der wirksame Rabatt (V RK-4) |
| `VatCodeId`, `VatRatePercent`, `VatKey` | `Guid?`, `decimal(5,2)?`, `string(20)` | Code ja (Maske) | `intVATID`, `decTax`; Schlüssel des Codes für die Übergabe (`SP/usp_INVO_SaveInvoice.sql:1469`) |
| `ServiceDate` | `DateOnly?` | nein | neu: Stichtag des MwSt.-Satzes und Lieferdatum der Übergabe; alt Datum der Rückmeldung (R-41) |
| `NetAmount`, `Discount1Amount` bis `Discount4Amount`, `VatAmount`, `GrossAmount` und je `…Foreign` | `decimal(18,2)` | ja | `decItemNetAmount`, `decItemDiscAmount` bis `…4`, `decItemVATAmount`, `deItemGrossAmount`, `…FC` |
| `DateFrom`, `DateTo`, `IsFinalInvoice`, `HasReturns` | `DateOnly?`, `DateOnly?`, `bool`, `bool` | nein | Miete: `dtmDateFrom`, `dtmDateTo`, `IsLastInvoice`, `strReturnDeliveries = '*'` |
| `IsAdvance` | `bool` | ja | neu: Konto ist ein Akontokonto (R-50) |
| `LegacyId` | `int?` | nein | `intInvoiceDID` |

Nicht im Modell: `decKm` (Spalte unsichtbar und gesperrt, `XI:1288`), `decRate` (Kopie des
Kopfkurses), eigener Bereich und eigene Sparte je Position (seit 2026 gleich dem Kopf, nach A07 3.2).

### 3.3 Unterzeilen

| Entität, Tabelle | Felder | Herkunft |
|---|---|---|
| `InvoiceLinePeriod`, `invoice_line_periods` | `Id`, `InvoiceId`, `LineId`, `OrderId?`, `ItemId`, `RentAccountLineId?` (Id des Mietkontos, sobald es gebaut ist), `LegacyRentAccountLineId?`, `Period decimal(10,2)`, `Quantity decimal(10,2)`, `DateFrom`, `DateTo`, `IsFinalInvoice`, `LegacyId?` | `tblInvoiceItemPeriod` (`TBL/tblInvoiceItemPeriod.sql:6-25`); `Period` neu mit zwei Stellen (F-23) |
| `InvoiceVatTotal`, `invoice_vat_totals` | `InvoiceId`, `VatCodeId?`, `RatePercent?`, `VatKey`, `BaseAmount`, `VatAmount`, `BaseAmountForeign`, `VatAmountForeign`; eindeutig je Rechnung, Code und Satz | neu; das Original bildet die Aufteilung erst im Druck und höchstens für drei Sätze (nach A15 3.7) |
| `InvoiceAdvanceDeduction`, `invoice_advance_deductions` | `InvoiceId`, `AdvanceInvoiceId`, `Amount`, `AmountForeign` | neu (R-52); im Original nur die Summe `decAkonto` |
| `InvoiceJournalEntry`, `invoice_journal` | `Id`, `InvoiceId`, `Kind { Created, Finalized, Printed, Mailed, CreditNoteCreated, ClosedTasks, LedgerQueued, LedgerExported, LedgerFailed, Deleted }`, `At`, `UserId`, `Text(500)` | neu; ersetzt den Eintrag im Adressjournal (nach A07 3.7) |
| `InvoiceLedgerExport`, `invoice_ledger_exports` | `InvoiceId` (Schlüssel), `State`, `QueuedAt`, `ExportedAt?`, `Attempts`, `LastError(1000)`, `ExternalReference(100)` | neu (4.13) |
| `InvoiceNumberCounter`, `invoice_number_counters` | `TenantId`, `Key` (`INVOICE_NO`), `LastNumber bigint` | `xst_AutoId`, Schlüssel `INVOICE_NO` (Reg. C-019) |

### 3.4 Serie (`…Domain.Series`)

| Entität, Tabelle | Felder | Herkunft |
|---|---|---|
| `InvoiceSeriesRun`, `invoice_series_runs` | `Id`, `DossierId`, `PeriodEndDate`, `VatCodeId`, `ResponsibleUserId`, `State { Open = 0, Finalized = 1 }`, `FinalizedAt?`, `LegacyId?` | neu. Das Original kennt keinen Lauf: «Serie» sind alle Rechnungen eines Dossiers mit `IsInvoiceSeries = 1`, «definitiv» hängt an `tblProject.IsTransfered`, das keine Prozedur schreibt (nach A15 9.3) |
| `InvoiceSeriesRunItem`, `invoice_series_run_items` | `RunId`, `OrderId`, `InvoiceId?`, `State { Proposed = 0, Saved = 1, Finalized = 2, Failed = 3 }`, `Message(500)`; eindeutig je Lauf und Auftrag | neu (R-84) |

### 3.5 Beziehungen, eindeutige Regeln, Indizes

- `InvoiceDocument` 1 : n `InvoiceLine` 1 : n `InvoiceLinePeriod`; `InvoiceDocument` 1 : n
  `InvoiceVatTotal`, `InvoiceAdvanceDeduction`, `InvoiceJournalEntry`; 1 : 0..1 `InvoiceLedgerExport`.
- Eindeutig: `Number` je Mandant für nicht übernommene Rechnungen (Teilindex `number IS NOT NULL AND
  is_legacy = false`; doppelte Nummern in Altdaten meldet die Übernahme, 7.4); `LegacyId` je Mandant
  und Tabelle. Der Zähler (R-60) berücksichtigt auch die übernommenen Nummern.
- Kein eindeutiger Index auf `OrderPositionId`: Die Wahrheit «Position gehört zu Rechnung» führt der
  Auftrag (`OrderPosition.InvoiceId`, `Status`; V 1.4 sinngemäss), die Rechnung führt die Zeile.
- Indizes: `invoices (tenant_id, dossier_id)`, `(tenant_id, customer_id)`, `(tenant_id, status)`,
  `(tenant_id, invoice_date)`, `(tenant_id, series_run_id)`; `invoice_lines (invoice_id, sequence)`,
  `(order_position_id)`, `(order_id)`, `(ledger_account_number)`.
- Über Modulgrenzen nur als Id: Dossier, Bereich, Sparte, Benutzer, Kunde, Adresse, Kontakt, Währung,
  MwSt.-Code, Bank, Buchungskonto, Artikel, Auftrag, Etappe, Auftragsposition, Mietkonto-Position.

### 3.6 Momentaufnahmen beim Abschliessen

`DebtorSnapshot`: Kundennummer, Kundenname, Adressnummer des Kunden, Adressnummer und Kontaktnummer
der Rechnungsadresse, Zeilen des Adressblocks, Strasse, Hausnummer, PLZ, Ort, ISO-Code des Landes,
Kontierungsvorschlag, Dossier-Nummer, Nummer des Belastungs-Dossiers, Bereichs- und Spartennummer,
ISO-Code der Währung, Abacus-Nummer des Erstellers. `PaymentSnapshot`: Name und Adresse der Firma,
verwendete Kontonummer (IBAN oder QR-IBAN), Referenzart, Referenz, Zahlbetrag, Währung des
Zahlteils, Text der Zahlungskondition. Beide enthalten, was das Original bei Druck und Übergabe aus
den Stammdaten nachliest (`SP/usp_INVO_SaveInvoice.sql:1191-1197`, `:1274`, `:1284`;
`SP/usp_INVO_LL_InitInvoiceSeries.sql:1394-1436`). Eine definitive Rechnung ändert sich damit nicht
mehr, wenn sich Kunde, Adresse oder Bank ändern (Abweichung A-Inv-07).

### 3.7 Statusmodell

| Status | Bezeichnung (Typgruppe 1092) | Bedeutung im Nachbau | Nummer | Änderbar |
|---|---|---|---|---|
| – | – | Vorschlag in der Maske, nicht gespeichert (wie im Original bis zum ersten Speichern) | – | ja |
| 35 | «Rechnung erfasst» | Entwurf; Auftragspositionen sind vergeben | keine | ja |
| 40 | «Rechnung abgeschlossen» | nur in Altdaten möglich; keine Prozedur setzt oder prüft 40 (nach A15 7.1) | – | nein |
| 45 | «Rechnung transferiert (abgeschlossen)» | definitiv, unveränderlich; Stand der Übergabe steht in `LedgerExportState` | ja | nein |
| gelöscht | – | nur aus Status 35 | – | – |

`LedgerExportState { NotRequired = 0, Pending = 1, Exported = 2, Failed = 3, LegacyAssumed = 9 }`.
Der Status bleibt wie im Original zweistufig, weil Listen und der Auftrag auf die Zahlenwerte
vergleichen (`H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Domain/Calculation/OrderStatusRules.cs`);
ob Abacus die Rechnung erhalten hat, ist ein eigenes Feld (im Original war 45 ohne Übergabe möglich,
F-26).

### 3.8 Rechte

| Recht | Wofür |
|---|---|
| `invoice.invoices.view` | Maske «Rechnung» lesen, suchen, Vorschau |
| `invoice.invoices.edit` | Entwurf speichern, abschliessen, Gutschrift anlegen, drucken, mailen, «Aufträge schliessen» |
| `invoice.invoices.delete` | Entwurf löschen |
| `invoice.series.view`, `invoice.series.edit` | Maske «Serienfakturierung»; Speichern, Abschliessen und Sammelmail verlangen zusätzlich `invoice.invoices.edit`, Sammeldruck und Druckvermerk `invoice.invoices.view` (8.4; nachgeführt 26.11.2026) |
| `system.administrator` | Bereich in Suche und «Neu» frei wählen (`XI:197-198`), Übergabe erneut anstossen, Abgleich |

`MenuCatalog.cs`: `["Invoice"] = "invoice.invoices"`, `["InvoiceSeries"] = "invoice.series"`
(Schlüssel der Masken: `H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Navigation/menu.json:200-205`).
Wer nicht Administrator ist, sucht und erfasst nur im Bereich seines Benutzers (Original: nur im
Client gesperrt). Annahme: Abschliessen verlangt kein eigenes Recht; im Original kreuzt jeder an,
der die Maske ändern darf.

---

## 4. Regeln und Rechnungen

Gerechnet wird nur auf dem Server und nur über den Rechenkern `Helios.Shared.Domain.Pricing`
(V 4; `H/src/Helios.Shared/Helios.Shared.Domain/Pricing/`). Die Oberfläche rechnet nichts selbst:
Sie ruft `CalculateInvoice` (5.3) und zeigt das Ergebnis. `R2`, `R5` wie V 4.1.

### 4.1 Wie eine Rechnung entsteht

| Weg | Auslöser | Was vorgeschlagen wird | Original |
|---|---|---|---|
| W-1 Aus einem Auftrag | Dossier, Leiste «Rechnung» → «Neue Rechnung» mit markiertem Auftrag | Kopf nach 4.2; Liste der Etappen dieses Auftrags und seiner Unteraufträge (eine Ebene) | `SP/usp_INVOv2_InitNewInvoice.sql:562-572` |
| W-2 Aus mehreren Aufträgen (Sammelrechnung) | wie W-1 ohne markierten Auftrag | Liste der Etappen aller Aufträge des Dossiers; der Benutzer kreuzt an | `SP/usp_INVOv2_GetInvoiceOrderListTemp.sql:127-141` |
| W-3 Aus Etappen (Teilrechnung) | Ankreuzen einzelner Etappen und Positionen | Nicht Angekreuztes bleibt fakturierbar | `XI:12`, `SP/usp_INVO_SaveInvoice.sql:851` |
| W-4 Akonto | Position auf einem Akontokonto (von Hand oder als Auftragsposition) | – | R-50 |
| W-5 Schlussrechnung | Abzug der Akontorechnungen (R-52); bei Miete Kästchen «Abschlussrechnung» je Position | – | `XI:1360`, nach A15 6 |
| W-6 Frei ohne Auftrag | Menü «Neu → Rechnung» | Kopf aus dem Dialog; keine Etappen; Positionen von Hand | `XI:52-80` |
| W-7 Gutschrift/Storno | «Neue Kopie anlegen» auf einer definitiven Rechnung mit Nummer, oder Rechnungsart «Gutschrift» bei W-6 | Abschrift der Rechnung als Gutschrift (R-76) | `SP/usp_INVOv2_CopyInvoice.sql:50-52`, `:123-142` |
| W-8 Serie | Maske «Serienfakturierung» | je Auftrag mit offenen Mietpositionen eine Rechnung (4.15) | `SP/usp_INVOv3_InitNewInvoiceSeries.sql:461-472` |
| W-9 Ohne Rechnung schliessen | Dossier → «Aufträge schliessen»: Rechnung wählen, Etappen ankreuzen | Positionen ohne Rechnungsbezug erhalten Status 99 und den Bezug zur gewählten Rechnung | `SP/usp_INVOv2_MarkeOrderAsInvoiced.sql:56-75` |

Eine Rechnung über mehrere Dossiers gibt es nicht: Der Kopf trägt genau ein Gutschrifts-Dossier.
In allen Wegen ist der Vorschlag bis zum ersten «Speichern» nicht gespeichert und ohne
Nebenwirkung (Original: F-08, F-09).

### 4.2 Vorschlag des Kopfs

| Nr. | Feld | Vorschlag im Nachbau | Original |
|---|---|---|---|
| R-01 | Bereich, Sparte | W-1/W-2: Bereich und Sparte des Dossiers; W-6: aus dem Dialog (Bereich des Benutzers, nur Administratoren wählen frei) | `SP/usp_INVOv2_InitNewInvoice.sql:480-481`; `XI:197-198` |
| R-02 | Kunde | Kunde des Dossiers; ist er nicht aktiv, bleibt das Feld leer. Ist er gesperrt, wird keine neue Rechnung angeboten (DE R-24) | `:420-421` |
| R-03 | Rechnungsadresse | Rechnungsadresse des Kunden, wenn gesetzt und aktiv, sonst die Kundenadresse; Kontakt leer | `:425-431` |
| R-04 | Zahlungskondition | des ersten Auftrags der Liste (nach Auftragsnummer), wenn gesetzt; sonst des Kunden. Eine feste Kondition je Bereich ist eine Einstellung (`InvoiceSettings.PaymentTermByDepartmentNumber`), bis Reg. C-041 beantwortet ist | `:423` (ein Bereich fest verdrahtet, F-14) |
| R-05 | Währung | des ersten Auftrags, wenn gesetzt; sonst des Kunden; sonst Hauswährung. Kurs: R-45 | `:424`, `:467-477` |
| R-06 | Bank | die in den Finanzen als «Vorgabe für Rechnungen» bezeichnete Bank (Reg. C-012), deren Währung leer oder die der Rechnung ist; wählbar sind Banken mit leerer oder gleicher Währung | `:466` (erste Bank mit der Währung des Kunden, F-16); Filter `XI:592` |
| R-07 | Gesamtrabatt | Rabatt des Kunden. Werden die ersten Positionen eines Auftrags geladen und steht der Gesamtrabatt auf 0, gelten die vier Rabattstufen dieses Auftrags | `:437`; `IM:642-665`, `SP/usp_INVOv2_InitNewInvoiceDetail.sql:1050-1056` |
| R-08 | übrige | Rechnungsdatum und Periodendatum heute, Valutadatum leer, Rechnungsart «Rechnung», Status 35, Zahlteil «QR», MwSt. leer (Pflicht), Sachbearbeiter der angemeldete Benutzer (Annahme), Texte leer | `:413-418`, `:441-442`, `:454-463` |
| R-09 | Standardpositionen | je Bereich eine einstellbare Liste von Artikeln (`InvoiceSettings.DefaultItemNumbersByDepartmentNumber`), als nicht angekreuzte Positionen mit Menge 1 vorgeschlagen; Vorgabe leer (Frage 5) | zwei fest verdrahtete Artikel, für einen Bereich ein dritter, in allen Wegen (`:526-560`, `SP/usp_INVOv2_InitNewInvoiceWithoutOrder.sql:361-389`; F-14) |

### 4.3 Fakturierbare Etappen und Positionen

| Nr. | Regel | Original |
|---|---|---|
| R-10 | Die Liste «Auftrag» zeigt je Etappe eine Zeile, wenn die Etappe zu einem nicht gelöschten Auftrag des Dossiers gehört und mindestens eine fakturierbare Position hat (R-11) oder bereits Positionen auf dieser Rechnung hat. | `SP/usp_INVOv2_GetInvoiceOrderListTemp.sql:127-141`, `:167-188` |
| R-11 | Eine Auftragsposition ist fakturierbar, wenn sie nicht gelöscht ist und ihr Status zwischen der Untergrenze und 34 liegt. Untergrenze: Verkauf 21; Miete 21, Lagermiete 15; alle übrigen Arten 15. Ein Rechnungsbezug zählt nur bei Status über 34. Die beiden Untergrenzen 21 sind Einstellungen (`SalesBillableFromStatus`, `RentBillableFromStatus`). | `:139`; `SP/usp_INVOv2_InitNewInvoiceDetail.sql:799` |
| R-12 | Eine Rückmeldung ist keine Voraussetzung: Das Original legt für jede Etappe ohne Rückmeldung selbst eine an («automatisch rückgemeldet»). Der Nachbau liest die Etappen direkt. | `SP/usp_INVOv2_InitNewInvoice.sql:259-262`, `:296-300` |
| R-13 | «Dokumentennr.» = Kennbuchstabe und Etappennummer je Art der Positionen: «A» Dienstleistung, «M» Verkauf und Miete, sonst nur die Nummer; mehrere durch Komma getrennt. | `SP/usp_INVOv2_GetInvoiceOrderListTemp.sql:119-122`, `:249-264` |
| R-14 | «Datum (Von)» = Datum der Etappe; in der Liste änderbar. Die Änderung gilt für den Stichtag der Positionen dieser Etappe auf dieser Rechnung (R-41) und ändert die Etappe nicht. | Original schreibt das Datum in die Rückmeldung zurück (`SP/usp_INVO_SaveInvoice.sql:932-940`) |
| R-15 | Ankreuzen einer Etappe lädt ihre Positionen nach 4.4 und rechnet neu; Abwählen entfernt die auftragsbezogenen Positionen dieser Etappe. Von Hand erfasste Positionen ohne Etappe bleiben immer sichtbar. | nach A15 2.3 (`IM:1363-1430`) |
| R-16 | Positionen im Status 99 («als fakturiert markiert», W-9) sind nicht fakturierbar. | folgt aus R-11 |

### 4.4 Vorschlag der Positionen einer Etappe

| Nr. | Regel | Original |
|---|---|---|
| R-20 | Quellen in dieser Reihenfolge: (1) Dienstleistungen aus den rückgemeldeten Stunden (Port P-R9), (2) Zuschläge der Rückmeldung nach Lohnart (Port P-R9), (3) Mietpositionen mit Perioden aus dem Mietkonto (Port P-R10), (4) Auftragspositionen aller Arten ausser Dienstleistung, Miete und Hilfsmaterial, (5) Auftragspositionen der Arten Dienstleistung, Miete und Hilfsmaterial, soweit (1) und (3) für dieselbe Etappe und denselben Artikel nichts geliefert haben. Ohne Rückmeldung und Mietkonto sind das alle fakturierbaren Auftragspositionen der Etappe. | `SP/usp_INVOv2_InitNewInvoiceDetail.sql:298-306`, `:429-528`, `:533-547`, `:703-813`, `:816-926` (Stufe 5 vergleicht den Artikel über den ganzen Vorschlag, F-28) |
| R-21 | Menge: Verkauf: gelieferte Menge; übrige Arten: gelieferte Menge, wenn ≠ 0, sonst bestellte Menge. Einstellung `SalesUseDeliveredQuantity` (Vorgabe ja; 8.6). | `:730` |
| R-22 | Stunden/Periode: wie die Auftragsposition. | `:727` |
| R-23 | Preis: der Preis der Auftragsposition, wenn ≠ 0; sonst `FindItemPrice` mit der Preisliste des Auftrags, sonst des Kunden, sonst der Standardpreisliste, am Stichtag Valutadatum, sonst heute (Reg. A-048, C-037). Preis in Fremdwährung: R-46. | `:276-279`, `:733-738` |
| R-24 | Rabatt: Gesamtrabatt des Auftrags, wenn > 0, sonst Rabatt der Auftragsposition; danach gilt V RK-4 mit dem Gesamtrabatt der Rechnung. | `:740` |
| R-25 | Versicherung bei Lagermiete: Enthält der Vorschlag eine Lagermiete-Position, erhalten die Gebühren-Positionen desselben Auftrags die Art «Dienstleistung» sowie Stunden/Periode und MwSt.-Satz der Lagermiete-Position (der Preis der Gebühr wird so mit der Mietperiode multipliziert). Bei mehreren Lagermiete-Positionen gilt die erste (Annahme). | `:1013-1038` |
| R-26 | Konto: R-55. MwSt.-Code: Kopf-Code (R-40). Text: Bezeichnung des Artikels in der Sprache der Rechnung; bei überschreibbarem Artikel schreibt der Benutzer. Beim Speichern wird die Bezeichnung nicht überschreibbarer Artikel neu aus dem Artikel gelesen. | `:269-272`, `:337`, `:372`; nach A07 3.2 |
| R-27 | Position von Hand (Dialog): Artikel, Typ, Preis (Vorgabe: Preis der Artikelliste), Rabatt, MwSt. (Vorgabe: Kopf-Code), überschreibbarer Text; Menge und Stunden/Periode 0 bis zur Eingabe. Sie übernimmt Auftrag, Etappe und Dokumentnr. der gerade gewählten Position; ohne gewählte Position steht sie ohne Auftrag. | `XI:124-151`, `XI:1289-1290` (Vorgabe 0.00) |
| R-28 | Artikel der Art «Lohnart» und Hilfsartikel stehen im Dialog nicht zur Wahl (`SearchItemOptions` ohne Hilfsartikel; Annahme: das Original lädt die Artikelliste mit `@IsOnInvoice = 1`). | `SP/usp_INVOv2_InitNewInvoice.sql:576` |

### 4.5 Zeilen- und Summenrechnung

Abbildung auf den Rechenkern (reine Funktion `InvoiceAmounts.Calculate`, 4.18):

```
PriceHeader(DiscountPercent = P1, Discount2Percent..4 = P2..P4, ExchangeRate = k,
            RoundTotalsToFiveCentimes = Hauswährung ist CHF, IsFlatRate = false, 0, 0)
PriceLine(Key = Zeile, Kind, IsOptionStage = false, Quantity = q, Factor = h, UnitPrice = p,
          UnitPriceForeign = pf, DiscountPercent = r, IsDiscountAllowed, IsFlatPrice,
          VatCodeId = Schlüssel der Gruppe (MwSt.-Code, Satz) nach R-33)
prices = PriceCalculator.Calculate(header, lines, options)
vat    = VatCalculator.Calculate(header, prices, lines, Satz je Gruppe, options)
```

| Nr. | Grösse | Nachbau | Original | Fundstelle |
|---|---|---|---|---|
| R-30 | Netto der Zeile `N` | V RK-2, RK-3: `R2(q × f × p)`, `f = h` bei Dienstleistung, Miete, Lagermiete ohne «Pauschalpreis», sonst 1 | `q × p` bzw. `q × h × p` bei Typ 2 oder 3 ohne `IsCalculateFlat`; gerundet erst bei der Ablage | `IM:625-634`, `:745` |
| R-31 | Rabatte `D1` bis `D4`, Total `T` | V RK-4 bis RK-6: je Stufe `R2`, `T = N − D1 − D2 − D3 − D4` | `D1 = N × r / 100` nur bei rabattberechtigter Zeile, sonst `r = 0`; Stufen 2 bis 4 auf den Rest, für jede Zeile; abgelegt `R2(D1)` und `D2..D4` ungerundet | `IM:710-733`, `:741-758` |
| R-32 | Summen `Net`, `Discount` | `Net = Σ N`, `Discount = Σ (D1 + D2 + D3 + D4)` der gerundeten Zeilenwerte (V RK-8) | `R2(Σ N)`; `R2(Σ D1 der berechtigten Zeilen + Σ D2 + Σ D3 + Σ D4)` | `IM:529-541`, `:551-553` |
| R-33 | MwSt. je Gruppe (MwSt.-Code, Satz) | `Basis = Σ T`, `MwSt = R2(Basis × Satz / 100)` (V RK-12). Weil der Kern je Code einen Satz erwartet, bildet die Rechnung für jede Gruppe (Code, Satz) einen eigenen Schlüssel. | je Zeile `V = (N − D1 − D2 − D3 − D4) × Satz / 100`, gerundet und summiert; Aufteilung je Satz erst im Druck, höchstens drei | `IM:734-735`, `:749`, `:542`, `:555`; nach A15 3.7 |
| R-34 | Gesamtbetrag `Gross` | `vat.TotalInclVat = R5(Σ T + Σ MwSt)`, `R5` nur bei Hauswährung CHF | `Σ (R2(N) − R2(D1 + D2 + D3 + D4) + R2(V))`, bei Hauswährungs-Nummer 1 `Round(Σ × 2, 1) / 2` | `IM:736-739`, `:557-564` |
| R-35 | MwSt. und Gesamtbetrag der Zeile | `V_i = R2(T_i × Satz / 100)`; die Differenz `MwSt − Σ V_i` der Gruppe geht an die Zeile mit dem grössten Betrag `T_i` (bei Gleichstand die erste). `G_i = T_i + V_i`. Damit ergeben die Zeilen die Summe. | Zeilenwerte sind die Quelle der Summe | `IM:738-752` |
| R-36 | Rundung `RoundingDifference` | `Gross − (Σ T + Σ MwSt)` (Betrag, der zum Gesamtbetrag führt; im Druck «Rundung») | umgekehrtes Vorzeichen: `R2(Σ) − gerundet`; Druck und Übergabe rechnen mit `× −1` | `IM:566-572`; nach A15 3.4 |
| R-37 | Zu bezahlen `PayableAmount` | `max(0, Gross − AdvanceAmount)`; «Ausstehend» der Maske | `Gross − Akonto`, im Zahlschein mindestens 0 | `IM:611`; `BL:2169-2178` |
| R-38 | ohne Positionen | alle Beträge 0 (V RK-13); nicht abschliessbar | Kopf wird ohne Positionen gespeichert, aber nie übergeben | nach A07 3.2 |
| R-39 | Gesamtrabatt geändert | V RK-4 und RK-7: `P1 ≠ 0` gilt für jede berechtigte Zeile; wird `P1` von ≠ 0 auf 0 gesetzt, ist der Rabatt jeder berechtigten Zeile 0 (`PriceLineCalculator.DiscountPercentAfterHeaderDiscountCleared`) | Kopfwert überschreibt den Zeilenrabatt bei jeder Neuberechnung, sobald er ≠ 0 ist | `IM:712-715` |

Folgen gegenüber dem Original (Abweichung A-Inv-01): kaufmännische Rundung statt «zur geraden
Ziffer» (F-01), jede Rabattstufe einzeln gerundet (F-02), MwSt. aus der Summe je Satz statt je
Zeile (F-06), ein Rabatt der Zeile gilt bei Gebühren ohne Gesamtrabatt nicht (V RK-4; das Original
der Rechnung nimmt Gebühren nicht aus). Bei gleichen Positionen stimmen Offerte, Auftrag und
Rechnung damit überein; gegenüber einer heute gerechneten Rechnung sind Abweichungen im
Rappenbereich möglich. Übernommene Rechnungen werden nie neu gerechnet (7.4).

### 4.6 MwSt.-Code, Satz und Stichtag

| Nr. | Regel | Original |
|---|---|---|
| R-40 | Der MwSt.-Code des Kopfs ist Pflicht und die Vorgabe für jede neu geladene oder neu erfasste Position, nicht der Code des Artikels. Je Position änderbar. Ein Wechsel im Kopf ändert bestehende Positionen nicht. | `SP/usp_INVOv2_InitNewInvoiceDetail.sql:371-372`, `:742-743` (seit 2016); `XI:123`; nach A15 3.1 |
| R-41 | Stichtag der Position (`ServiceDate`): «Datum (Von)» ihrer Etappe (R-14); Mietposition: ihr «Datum (Von)»; ohne beides das Valutadatum, sonst das Periodendatum. | `:376` (Datum der Rückmeldung, sonst Valutadatum), `:603`; `XI:119` (Dialog: Periodendatum) |
| R-42 | Satz = der am Stichtag gültige Satz des Codes (`ListVatRatesOn`), Tagesvergleich mit beiden Grenzen eingeschlossen (Reg. C-011). Er wird in der Position gespeichert und nur neu gelesen, wenn Code oder Stichtag ändern. | `:376`; `IM:1509-1524` nach A15 |
| R-43 | Gilt am Stichtag kein Satz, zeigt die Position eine Warnung und rechnet ohne MwSt.; der Entwurf ist speicherbar, das Abschliessen wird abgelehnt (Reg. A-022). | Original rechnet stillschweigend mit 0 % (F-17) |
| R-44 | Interner Kunde (Kontierungsvorschlag 20 oder 30): Beim Wählen des Kunden erhalten Kopf und alle Positionen den MwSt.-Code der Einstellung `InternalVatCodeId`; ohne Einstellung geschieht nichts. | fester Schlüssel 14 (nach A15 3.7; F-14) |

### 4.7 Fremdwährung

| Nr. | Regel | Original |
|---|---|---|
| R-45 | Kurs `k` (voller Kurs, V RK-11): Stammt die Währung vom Auftrag, gilt dessen gespeicherter Kurs; sonst `GetExchangeRate(Währung, Valutadatum, sonst heute)`; Hauswährung 1; ohne gültige Periode der Kurs der Währung mit Warnung. | Kurs der Währung des Kunden am Tagesdatum, auch wenn die Rechnung die Währung des Auftrags trägt (`SP/usp_INVOv2_InitNewInvoice.sql:467-477`; F-16) |
| R-46 | Preise einer Auftragsposition: `p` und `pf` unverändert, wenn die Rechnung Währung und Kurs des Auftrags trägt; sonst `pf = R2(p / k)`. | `SP/usp_INVOv2_InitNewInvoiceDetail.sql:733-738` (ist `pf = p`, teilt das Original durch den Kurs) |
| R-47 | Währung im Entwurf wechseln: Kurs nach R-45 ohne Auftragskurs, `pf = R2(p / k)` für alle Positionen, neu rechnen. Preiseingabe: Es führt das sichtbare Feld; in der Fremdwährungsansicht ist `p = R2(pf × k)`. Die Ansicht «Fremdwährung» ist nur wählbar, wenn die Rechnungswährung nicht die Hauswährung ist. | nach A15 3.1, 3.5 (`IM:1267-1311`, `:1525-1577`, `:443-465`) |
| R-48 | Fremdwährungsbeträge: Zeilen aus `pf` (V RK-3, RK-5); MwSt. je Gruppe `R2(Basis_F × Satz / 100)`; `GrossForeign = Σ T_F + Σ MwSt_F`, nie auf 5 Rappen; Zeilen-MwSt. wie R-35. Die 5-Rappen-Rundung gilt für den Gesamtbetrag in Hauswährung auch bei einer Fremdwährungsrechnung. | `IM:552-556`, `:565`; nach A15 3.4 |

### 4.8 Akonto

| Nr. | Regel | Original |
|---|---|---|
| R-50 | Akontoposition ist eine Position, deren Kontonummer in `InvoiceSettings.AdvanceAccountNumbers` steht; Akontorechnung ist eine definitive Rechnung mit mindestens einer Akontoposition. | festes Konto in der Akonto-Liste, zwei feste Konten in der Typ-Funktion (`SP/usp_INVOv2_InitNewInvoice.sql:392`; `FN/udf_INVO_GetInvoiceType.sql`, Zweig «A»; F-13) |
| R-51 | «Akonto» (`AdvanceAmount`) ist eine Eingabe ≥ 0 und mindert nur den Zahlbetrag (R-37), nicht den Gesamtbetrag und nicht die Übergabe. `AdvanceAmountForeign = R2(Advance / k)`; bei Eingabe in Fremdwährung `Advance = PriceCalculator.FlatTotalFromForeign(F, k, CHF)`. Dabei bleibt `AdvanceAmountForeign = R2(F)` unverändert; es wird nie aus dem gerundeten Hauswährungsbetrag zurückgerechnet. Ein mitgegebener Fremdwährungsbetrag gilt auch beim Abschliessen, solange er `Advance` ergibt, sonst `R2(Advance / k)`. Stammt das Akonto aus Abzügen (R-52), ist `AdvanceAmountForeign` die Summe der Abzüge in Fremdwährung (nachgeführt 26.11.2026). | `IM:611`, `:1325-1353`; nach A07 6.1; `decAkontoFC` bleibt wie eingegeben (`AkontoFC_Validated`) |
| R-52 | Dialog «Akonto»: die definitiven Akontorechnungen desselben Dossiers und Kunden mit Gesamtbetrag, bereits angerechnetem Betrag (Summe der `InvoiceAdvanceDeduction` anderer nicht gelöschter Rechnungen) und Rest. Die gewählten Reste ergeben `AdvanceAmount`; je gewählte Rechnung entsteht eine Zeile `InvoiceAdvanceDeduction`. Als bereits angerechnet zählen (nachgeführt 26.11.2026): (a) die Abzüge anderer nicht gelöschter Rechnungen, die einer per Gutschrift stornierten Rechnung voll, denn die Storno-Gutschrift trägt kein Akonto (R-76) und schreibt den ganzen Betrag gut, gibt das Akonto also zurück; (b) die definitiven Gutschriften der Akontorechnung selbst, auch Teilgutschriften; (c) bei übernommenen Akontorechnungen das Akonto späterer übernommener Rechnungen desselben Dossiers und Kunden (`LegacyId`, auch Entwürfe, ohne Abzugszeile, abzüglich ihrer eigenen Abzüge), der Reihe nach, älteste Akontorechnung zuerst; diese Schätzung soll der Dialog mit «Anrechnung im Altsystem geschätzt» kennzeichnen. Abzug in Fremdwährung: Trägt die Akontorechnung die Währung der Rechnung, gilt ihr Rest in dieser Währung, ganz oder anteilig `R2(Betrag / Rest × Rest_F)`; sonst `R2(Betrag / k)`. | Liste mit «bezahlt» fest 0; Summe der gewählten Zeilen ergibt für Rechnungen ohne Barzahlung 0 (`SP/usp_INVOv2_InitNewInvoice.sql:376-394`; nach A15 3.6; F-12) |
| R-53 | Zahlungen kennt das Modul nicht (4.14): «bezahlt» und «Letzte Zahlung» des Dialogs entfallen. | `SP/usp_INVOv2_InitGetInvoice.sql:408-410`, `:422-450` (Abgleich auskommentiert) |

### 4.9 Kontierung

| Nr. | Regel | Original |
|---|---|---|
| R-55 | Konto der Position = Inlandkonto des Artikels; das Exportkonto wird nie gewählt (Reg. C-001). | `SP/usp_INVOv2_InitNewInvoiceDetail.sql:234`, `:338` |
| R-56 | In der Maske «Rechnung» ist das Konto je Position änderbar (Buchungskonten der Kontoart 1), in der Serie gesperrt. Gespeichert wird die Kontonummer als Text und die Id. | `XI:1284`, `XS:919`; nach A15 10 |
| R-57 | Kostenstelle und Projekt werden nicht erfasst; die Übergabe bildet sie (4.13). | `SP/usp_INVO_SaveInvoice.sql:1427-1455` |
| R-58 | Bereich und Sparte gelten für alle Positionen der Rechnung. | nach A07 3.2 |

### 4.10 Rechnungsnummer

**R-60.** Die Nummer ist eine fortlaufende Zahl über alle Bereiche aus dem Zähler `INVOICE_NO`
(Reg. C-019, entschieden; Stand bei der Übernahme 7.3). Sie wird beim Abschliessen vergeben, in
derselben Datenbank-Transaktion wie der Statuswechsel: neuer Stand = das Grössere aus «Zähler + 1»
und «höchste vergebene Nummer + 1» (Muster V V-06), die Zeile des Zählers bleibt bis zum Abschluss
der Transaktion gesperrt. Scheitert das Abschliessen, ist keine Nummer verbraucht (Original: Nummer
vor dem Speichern gezogen, F-18). Entwürfe haben keine Nummer. Typ `long`.

### 4.11 Zahlungsreferenz und QR-Zahlteil

| Nr. | Regel | Original |
|---|---|---|
| R-61 | Ein Zahlteil wird gedruckt, wenn `PaymentSlipKind = Qr`, die Rechnungsart «Rechnung» ist, `PayableAmount > 0`, die Rechnungswährung CHF oder EUR ist und die Bank eine IBAN oder QR-IBAN führt. Sonst stehen die Bankangaben als Text auf der Rechnung. | Zahlschein bei `IsISR > 0` und gesetzter Bank, auch bei Gutschriften (`BL:2117`) |
| R-62 | QR-Referenz (27 Ziffern) = `B + N + K + P`; mit `OmitCustomerInPaymentReference` der Firma `B + 0000000000 + N + P`. `B` = ESR-Kundennummer der Bank, 6 Stellen (hat die Firma eine Postkonto-Nummer oder gilt die QR-IBAN der Firma nach R-63: `000000`; nachgeführt 26.11.2026); `N` = Rechnungsnummer, 10 Stellen; `K` = Kundennummer, 10 Stellen, mit `PaymentReferencePrefix` der Firma `00` + Vorsatz + Kundennummer 7-stellig; `P` = Prüfziffer Modulo 10 rekursiv über die 26 Stellen. Ergibt sich nicht genau 27 Stellen, wird das Abschliessen abgelehnt. | `BL:2123-2131`, `:2159-2167`, `:2199-2208`, `:2216-2225`; Prüfziffer nach A07 3.5 (`BL:2327-2454`); F-19 |
| R-63 | Referenzart (Reg. C-013): Führt die Bank eine QR-IBAN, gilt QRR mit der QR-IBAN; sonst SCOR mit der IBAN. Die QR-IBAN der Firma (Reg. A-027) gilt ersatzweise, wenn die Bank keine führt und die Firma eine eingetragen hat, aber nur bei einer Rechnung in CHF über eine Bank in CHF oder ohne Währung (`PaymentSlipData.ChooseAccount`); eine EUR-Rechnung ohne QR-IBAN der Bank erhält SCOR mit der IBAN der Bank der Rechnung. Dieselbe Auswahl gilt beim Abschliessen und im Druck von Entwurf und übernommener Rechnung: Eine übernommene QRR- oder SCOR-Referenz wird nur mit dem passenden Konto gedruckt, sonst entfällt sie mit Hinweis; eine gebuchte Rechnung ohne verwertbare Referenz zeigt die IBAN der Bank, nie eine QR-IBAN ohne QR-Referenz (nur ohne IBAN die QR-IBAN, mit Hinweis). Den Ersatz durch die QR-IBAN der Firma bestätigt der Auftraggeber noch (Reg. C-013) (nachgeführt 26.11.2026). | Referenzart fest QRR; QR-IBAN der Bank nur mit Schalter, sonst Feld der Firma (`SP/usp_INVO_LL_InitInvoiceSeries.sql:1386`, `:1400`, `:1410`) |
| R-64 | SCOR nach ISO 11649: `RF` + zwei Prüfziffern + Kundenkennung der Bank (`ReferenceCustomerId`) + Rechnungsnummer 14-stellig; Prüfziffern `98 − (Zahl aus Referenz + «RF00» modulo 97)`, zweistellig. | Zweig unerreichbar und falsch gerechnet (`:1447-1456`; F-20) |
| R-65 | Betrag des Zahlteils = `PayableAmount` in der Rechnungswährung (bei Fremdwährung `GrossForeign − AdvanceForeign`), zwei Stellen. Ein einziger Betrag für Maske, Druck, Zahlteil. | Referenzbetrag aus dem Kopf des Clients, QR-Betrag aus der Drucksumme (nach A07 3.5; F-07) |
| R-66 | Darstellung der Referenz: QRR in Gruppen nach `ReferenceGroupSize` der Bank von rechts, ohne Angabe 2 + 5 × 5; SCOR in Vierergruppen. | `:1360-1370`, `:1455` |

Angaben des Zahlteils (Schweizer QR-Rechnung, Version 0200, strukturierte Adressen «S»; Aufbau des
Originals: `SP/usp_INVO_LL_InitInvoiceSeries.sql:1528-1571`):

| Angabe | Woher im Nachbau | Original |
|---|---|---|
| Kopf: `SPC`, `0200`, Zeichensatz `1` | fest | `:1528-1530` |
| Konto | QR-IBAN (QRR) oder IBAN (SCOR, ohne Referenz) der Bank der Rechnung, ersatzweise die QR-IBAN der Firma nach R-63 (nachgeführt 26.11.2026); neues Angebot der Finanzen (6.3) | `:1532` |
| Zahlungsempfänger: Name, Strasse, Hausnummer, PLZ, Ort, Land | Firma (`CompanyProfile.Name`, `Street`, `HouseNumber`, `PostalCode`, `City`); Land `CH` (Annahme: die Firma führt kein Land) | `:1394-1398`, `:1535-1540` |
| Endgültiger Zahlungsempfänger | leer (sieben leere Zeilen) | `:1541-1547` |
| Betrag, Währung | R-65; Währung der Rechnung (CHF oder EUR) | `:1549-1550` (Währung fest `CHF`) |
| Zahlungspflichtiger: Name, Strasse, Hausnummer, PLZ, Ort, Land | Rechnungsadresse: Vorname und Name bzw. Firma, Strasse und Hausnummer getrennt (nachgeführt 26.11.2026: bis der Adressen-Port beide Felder liefert, trennt `PaymentSlipData.SplitStreetAndNumber` die Hausnummer aus `StreetAndNumber` ab, nämlich das letzte Wort, wenn es mit einer Ziffer beginnt und höchstens 16 Zeichen hat; sonst bleibt alles im Feld Strasse), `Zip`, `City`, ISO-Code des Landes der Adresse (leer: `CH`, Land der Firma) | `:1426-1430`, `:1553-1558` (Land fest `CH`); seit 30.11.2025 führt das Original `strStreet` und `strHouseNumber` getrennt |
| Referenzart, Referenz | R-62 bis R-64 (`QRR`, `SCOR`, `NON`) | `:1560-1564` |
| Mitteilung | leer | `:1568` |
| Abschluss `EPD` | fest | `:1569` |
| Empfangsschein und Zahlteil (Text) | Konto und Empfänger, Referenz in Gruppen, Zahlungspflichtiger, Währung, Betrag; Beschriftungen in der Sprache der Rechnung | Felder der Druckprozedur `:1591-1605` |

Alle Angaben werden beim Abschliessen in `PaymentSnapshot` festgeschrieben (3.6).

Prüfung (nachgeführt 26.11.2026): Das Abschliessen prüft den Zahlteil nach der Norm auf denselben Werten, die
gedruckt werden (`PaymentSlipData.FromSnapshots`): bereinigt mit `QrBillPayload.Clean` (’ wird ', – wird -,
Zeilenumbruch wird Leerzeichen), aber ungekürzt. Ein Befund verhindert das Abschliessen
(`invoice.invoice.payment_slip_invalid`; die Rechnung bleibt Entwurf, keine Nummer verbraucht), auch eine
überlange Angabe oder ein Zahlungspflichtiger ohne Namen. Der Druck ist nachsichtiger: Er kürzt und zeigt
bei einem Befund die Bankangaben als Text mit Hinweis.

### 4.12 Status, Sperren, Rückwirkung auf Auftrag und Dossier

| Nr. | Regel | Original |
|---|---|---|
| R-70 | Übergänge: Vorschlag → 35 (Speichern) → 45 (Abschliessen). Kein Weg zurück. Löschen nur aus 35. Der Server lehnt jede Änderung einer Rechnung im Status 40 oder 45 ab. | Schutz nur im Client; die Datenbank prüft weder beim Speichern noch beim Löschen (`XI:515-517`; nach A15 7.3; F-10) |
| R-71 | Speichern verlangt: Recht; Gutschrifts-Dossier vorhanden, nicht gelöscht, aktiv und offen (V 2.9 `IsLocked = false`), ebenso ein gesetztes Belastungs-Dossier; Kunde vorhanden; Pflichtfelder Sachbearbeiter, Zahlungskondition, Währung, Bank, MwSt. Meldungen wie im Original: «Kein gültiges oder aktives Gutschrifts-Dossier!», «…Belastungs-Dossier!». | nach A15 8.3 (`BL:68-171`) |
| R-72 | Interner Kunde (Kontierungsvorschlag 20 oder 30): Belastungs-Dossier ist Pflicht und nur dann änderbar. | `IM:1122`, `:1135-1143`; nach A15 10 |
| R-73 | Wirkung des Speicherns auf den Auftrag: neu aufgenommene Auftragspositionen erhalten Status 35 und den Rechnungsbezug; nicht mehr enthaltene verlieren den Bezug und fallen auf 30. Der Kopf eines Auftrags trägt danach den höchsten Status ≥ 35 seiner Positionen, sonst 30, wenn er zwischen 35 und 45 stand (Reg. A-067). Eine Position, die bereits an einer anderen Rechnung hängt, wird abgelehnt (`order.invoicing.position_taken`). (nachgeführt 26.11.2026) Alle Regeln werden vor dem Besetzen geprüft, auch Etappen und Positionen gegen das Dossier (`invoice.invoice.order_scope_invalid`). Freigegeben wird nach dem Bestand des Auftrags an dieser Rechnung und nur aus Status 35; 40 und 45 gibt nur eine Storno-Gutschrift frei (R-76). Rückgemeldete Stunden (R-20, Quelle 1): Speichern setzt je Etappe und Funktion den Rechnungsbezug der freien Ist-Zeilen (die Rückmeldung steigt auf 35 und ist gesperrt) und gibt die Ist-Zeilen entfernter Positionen nach dem Stand der Rückmeldung frei; eine Rückmeldung ohne verrechnete Ist-Zeile fällt auf 30. Hält eine andere Rechnung die Stunden, wird abgelehnt (`invoice.invoice.feedback_hours_taken`, die Meldung nennt die Position); eine Position, die sich keiner Funktion zuordnen lässt (z. B. geänderter Artikel der Funktion), bleibt geduldet und ändert nichts. Scheitert das Besetzen (auch ein späteres Paket zu 200 Positionen) oder das Schreiben, gleicht die Rechnung sofort mit dem gespeicherten Stand ab; bei einer neuen Rechnung wird alles freigegeben. | `SP/usp_INVO_SaveInvoice.sql:847-851`, `:943-959`; Rücksetzung nach A07 3.2 (`:430-513`); F-22; Ist-Zeilen je Etappe und Funktion ohne Prüfung, auch fremde (`:858-883`) |
| R-74 | Abschliessen verlangt zusätzlich: mindestens eine Position; jede Position mit Konto, MwSt.-Code und Satz (R-43); bei Zahlteil eine gültige Referenz (R-62); die Versionsmarke; keine offene Sperre nach R-71. | Häkchen löst Speichern mit Status 45 aus (`IM:1234-1250`) |
| R-75 | Wirkung des Abschliessens: neu rechnen, Rechnungsdatum = heute, Nummer (R-60), Referenz, Momentaufnahmen (3.6), MwSt.-Summen, Status 45, Übergabesatz «wartet» (4.13), Journal; danach steigen die Auftragspositionen und der Kopf des Auftrags auf 45 (Nachmeldung, V S-2). (nachgeführt 26.11.2026) Abschliessen lehnt ab, wenn eine besetzte Auftragsposition gelöscht ist oder an einer anderen Rechnung hängt (`invoice.invoice.order_positions_changed`; die Meldung nennt die Position und gibt `lineSequences` und `orderPositionIds` mit). Die Nachmeldung setzt auch die Ist-Zeilen je Etappe und Funktion auf 45, überspringt im Auftrag gelöschte Positionen und versucht jeden Schritt einzeln: Ein Fehler wird eine Warnung, die Rechnung bleibt definitiv. Eine Wiederholung meldet nicht erneut, was eine definitive Storno-Gutschrift freigegeben hat. | `SP/usp_INVO_SaveInvoice.sql:318`, `:847-851`, `:953`, `:1100`; Rechnungsdatum bei jedem Speichern = Tagesdatum (nach A07 3.2) |
| R-76 | Gutschrift aus einer Rechnung: Rechnungsart «Gutschrift», Zahlungskondition aus `InvoiceSettings.CreditNotePaymentTermNumber` (Vorgabe 8 «Zahlbar sofort»), Rechnungs- und Valutadatum heute, Positionen mit Konto, Satz und Beträgen unverändert und positiv; `SourceInvoiceId` zeigt auf die Rechnung. Die Positionen der Gutschrift tragen den Verweis auf die Auftragsposition nur zur Anzeige (`Origin = Copy`): Der Rechnungsbezug der Auftragsposition bleibt bei der ursprünglichen Rechnung. Eine Gutschrift erhält keinen Zahlteil. (nachgeführt 26.11.2026) Nach Reg. C-065 (vorläufig; Frage 2) macht eine definitive Gutschrift aus einer Rechnung genau die Auftragspositionen wieder fakturierbar, die ihre abgeschriebenen Zeilen nennen (Status 30, Bezug leer, auch aus 45), dazu die Ist-Zeilen dieser Etappen und Artikel an der Quelle. Unveränderte Abschriftzeilen (betragsbestimmende Werte wie die Quellzeile) behalten Art, Konto (auch ohne Id), Satz, MwSt.-Schlüssel und alle Beträge in beiden Währungen, im Vorschlag, beim Speichern und beim Abschliessen; bei vollständiger Abschrift gelten auch Kopfsummen, MwSt.-Gruppen und Rundung der Quelle. Eine geänderte Zeile wird mit dem Satz an ihrem Stichtag neu gerechnet; ein geänderter Gesamtrabatt oder eine andere Währung rechnet alle Zeilen neu. Der Vorschlag setzt kein Akonto (R-52). | `SP/usp_INVOv2_CopyInvoice.sql:123-139`; Vorzeichen erst in der Übergabe (`SP/usp_INVO_SaveInvoice.sql:1518-1527`); F-25 |
| R-77 | Rechnungsdatum ist nie änderbar. Valutadatum ist änderbar, wenn die Firma «Valutadatum (Rechnung) mutierbar» trägt oder der Benutzer das gleichnamige Kennzeichen hat. Periodendatum ist frei. (nachgeführt 26.11.2026) Der Server prüft das auch beim Anlegen (`invoice.invoice.value_date_locked`): Ohne Kennzeichen ist für eine neue Rechnung oder Gutschrift nur ein leeres Valutadatum oder das Tagesdatum zulässig, wie es das gesperrte Feld übergibt; danach bleibt es unverändert. Der Vorschlag ohne Auftrag setzt ohne Kennzeichen das Tagesdatum; Fähigkeiten und `InvoiceDto` melden `canEditValueDate`, danach sperren «Neu» und Kopf das Feld. | `XI:1160`, `XI:567-569` (eine feste Benutzernummer); `IM:195-199`, `:363-379`; `XI:74`; gesperrt nur in der Maske |
| R-78 | Löschen eines Entwurfs: gibt genau seine Auftragspositionen frei (R-73), entfernt seine Akonto-Abzüge, Journal «gelöscht». (nachgeführt 26.11.2026) Löschen schreibt zuerst fest (Versionsmarke, `IInvoiceFinalizeTransaction`) und gibt danach wie eine Nachmeldung frei, erst die Ist-Zeilen der Rückmeldung, dann die Auftragspositionen. Scheitert die Freigabe, bleibt die Rechnung gelöscht; der Abgleich 5.10 (b) räumt auf. | setzt nach Auftrag und Artikel zurück, Auftrag und alle Rückmeldungen auf 30, in einer Transaktion mit dem Löschen (`SP/usp_INVO_DeleteInvoice.sql:102-131`; F-11) |
| R-79 | Dossier: Das späteste Rechnungsdatum der nicht gelöschten Rechnungen eines Dossiers bestimmt dessen frühestes Abschlussdatum (DE R-26); die Rechnung liefert es über `GetDossierInvoiceFacts` (6.5). Ein abgeschlossenes oder inaktives Dossier nimmt keine neue Rechnung an und lässt keinen Entwurf mehr speichern oder abschliessen (R-71). Für eine Gutschrift zu einem abgeschlossenen Dossier trägt der Benutzer ein offenes Gutschrifts-Dossier ein (das Feld ist wie im Original änderbar). | `SP/usp_PROJ_GetMaxDateForClosing.sql:57-58`; nach A15 8.3; die Einstellung `OverruleProjectClosingDate` öffnet nur den Menüpunkt (nach A15 8.2) |

Rückwirkung auf den Auftrag, zusammengefasst:

| Ereignis | Auftragsposition | Kopf des Auftrags | Aufruf (6.4) |
|---|---|---|---|
| Entwurf gespeichert, Position neu enthalten | 35, Bezug gesetzt | mindestens 35 | `SyncInvoicePositions` |
| Entwurf gespeichert, Position entfernt; Entwurf gelöscht | 30, Bezug leer | nach den übrigen Positionen (R-73) | `SyncInvoicePositions`, `ResetInvoiced` |
| Rechnung abgeschlossen | 45 | mindestens 45 | `MarkInvoiced(…, 45)` |
| «Aufträge schliessen» (W-9) | 99, Bezug zur gewählten Rechnung | unverändert | `MarkPositionsAsInvoiced` |
| Gutschrift gespeichert | unverändert (R-76) | unverändert | – |
| Gutschrift aus einer Rechnung abgeschlossen (Reg. C-065, vorläufig; nachgeführt 26.11.2026) | die genannten Positionen der Quelle: 30, Bezug leer, auch aus 45 | nach den übrigen Positionen (R-73) | `SyncInvoicePositions` mit `ReleaseInvoiced` |
| Ist-Zeilen der Rückmeldung je Etappe und Funktion (nachgeführt 26.11.2026) | gespeichert: Bezug, Rückmeldung 35; abgeschlossen: 45; entfernt, gelöscht oder storniert: Bezug leer, ohne verrechnete Ist-Zeile Rückmeldung 30 | unverändert | `MarkReportedHoursInvoiced`, `ResetReportedHoursInvoiced` |

### 4.13 Verbuchen und Übergabe an Abacus

**Original.** Die Rechnung wird nicht im ERP verbucht. Beim Speichern mit `IsReadyForTransfer = 1`
fügt die Speicher-Prozedur in derselben Transaktion je Rechnung eine Kopfzeile und je Position eine
Zeile in zwei Tabellen einer Zwischendatenbank der Buchhaltung ein (`trtFakturaKopfDe`,
`trtFakturaPositionDe`); welche Zwischendatenbank (Betrieb oder Test), bestimmt der Name der
ERP-Datenbank (`SP/usp_INVO_SaveInvoice.sql:1100`, `:1174-1179`, `:1411`). Abacus holt die Zeilen
ab; einen Rückweg (Status, Zahlungen) zeigen die gelesenen Prozeduren nicht (nach A07 6.1). Es ist
keine Datei und kein Dienstaufruf. Fundstellen der beiden Tabellen: `SP/usp_INVO_SaveInvoice.sql`.

| Feld der Kopfzeile | Inhalt | Fundstelle |
|---|---|---|
| Status, Transaktionsarten | feste Werte 1, 150, 151 | `:1181-1183` |
| Mandant | feste Zahl je Firma des ERP | `:1184-1187` |
| Belegart | `R` Rechnung, `G` Gutschrift | `:1189` |
| Rechnungsnummer | Nummer | `:1190` |
| Debitor, Debitor-Adresse, Faktura-Adresse, Kontakt | Kundennummer, Adressnummer des Kunden, Adressnummer der Rechnungsadresse, Kontaktnummer | `:1191-1196` |
| Kontierungsvorschlag | des Kunden | `:1197` |
| Projekt Belastung | Belastungs-Dossier bzw. Regelkette über Kontierungsvorschlag und Referenzauftrag (nach A07 6.1; hier nicht nachgerechnet) | `:1199-1260` |
| Faktura-, Fibu-, Dispo-Datum | Rechnungsdatum, Valutadatum (leer möglich), Rechnungsdatum | `:1262-1264` |
| Zahlungskondition, Währung | Nummer der Kondition, ISO-Code | `:1265-1266` |
| Belegtotal Belegwährung / Landeswährung | Summe der Zeilen-Gesamtbeträge; in Landeswährung mit Rundung, wenn die Rechnung in Hauswährung lautet; Akonto wird nicht abgezogen | `:1163-1169`, `:1267-1272` |
| Kurs | Kurs auf zwei Stellen × 100 | `:1273` |
| Bereich | Nummer des Bereichs | `:1274` |
| ESR-Verfahren, ESR-Nummer | nur bei Zahlschein «ESR»; bei QR leer | `:1275-1276` |
| Bemerkung, Referenz | Dossier-Nummer des ersten Auftrags, Name des Kunden | `:1277-1278` |
| Erstellt, geändert | Zeitpunkte und Abacus-Nummern der Benutzer | `:1283-1286` |

| Feld der Positionszeile | Inhalt | Fundstelle |
|---|---|---|
| Positionsnummer | laufend je Rechnung | `:1405`, `:1422` |
| Konto | Kontonummer der Position als Zahl | `:1424` |
| Kostenstelle | Nummer des Bereichs, gefolgt von der dreistelligen Nummer der Sparte, wenn die Dossier-Nummer über 999 liegt | `:1427-1442` |
| Projekt | Dossier-Nummer; ist sie 0, die Kostenstelle | `:1455`, `:1507-1510` |
| Bilanzkonto | bei Konto unter 3000 sind Projekt und Kostenstelle 0 | `:1512-1516` |
| Betrag der Position | Gesamtbetrag der Zeile **mit** MwSt., in Beleg- und Landeswährung | `:1457-1461` |
| MwSt.-Betrag | MwSt. der Zeile × −1, in beiden Währungen | `:1463-1467` |
| MwSt.-Code, Satz | Schlüssel des Codes, Satz der Zeile | `:1469-1470` |
| Lieferdatum | Datum der Rückmeldung, sonst Valutadatum, in die Gültigkeit des Satzes gezogen | `:1480-1491` |
| Bemerkung | 30 Zeichen des Positionstexts | `:1494` |
| Gutschrift | alle vier Beträge × −1 | `:1518-1527` |
| Zusatzzeile «Rundungsdifferenz» | bei Rundung ≠ 0 in Hauswährung; Konto, Kostenstelle und MwSt.-Code der ersten Position (nach A07 6.1) | nicht gelesen |

**Nachbau.** Der Bau der Schnittstelle ist ein eigenes späteres Paket. Das Modul Rechnung hält
dafür bereit:

1. **Zeitpunkt.** Beim Abschliessen entsteht in derselben Transaktion ein Übergabesatz
   (`InvoiceLedgerExport`, Zustand `Pending`). Die Rechnung ist ab dann gesperrt, unabhängig davon,
   ob und wann Abacus sie erhält. Mit der Einstellung `InvoiceSettings.LedgerExportEnabled = false`
   entsteht kein Satz (`NotRequired`).
2. **Format.** Eine neutrale Abfrage `GetInvoiceLedgerRecord(InvoiceId)` liefert alles, was die
   beiden Tabellen oben brauchen, aus der unveränderlichen Rechnung und ihren Momentaufnahmen
   (Signatur 8.4, Paket R8). Beträge sind positiv; das Vorzeichen der Gutschrift, die Mandantennummer,
   die festen Transaktionsarten und das Ziel (Tabelle, Datei oder Dienst) setzt die Schnittstelle.
3. **Ablauf.** `ListLedgerExports(State, …)` nennt die wartenden Sätze; die Schnittstelle
   bestätigt mit `ConfirmLedgerExport(InvoiceId, ExternalReference)` (→ `Exported`,
   `LedgerExportedAt`) oder meldet `FailLedgerExport(InvoiceId, Message)` (→ `Failed`, Zähler der
   Versuche). Beide sind wiederholbar. Ein bestätigter Satz wird nie erneut geliefert; nur ein
   Administrator stellt ihn mit `RequeueLedgerExport` wieder ein (Original: Werkzeug-Prozedur
   `usp_LazyAdminReexportInvoice`, nicht gelesen).
4. **Berichtigt gegenüber dem Original (F-21):** Die QR-Referenz wird mitgegeben (Reg. C-002); der
   Kurs mit allen Stellen; die Positionsnummer zählt die gespeicherten Zeilen in ihrer Reihenfolge;
   die Kostenstelle bildet die reine Funktion `LedgerCostCenter.Compose` (4.18); die Rundung ist
   ein eigenes Feld (`RoundingDifference`) und eine eigene Zeile (`IsRounding`), ihr Konto legt das
   Schnittstellen-Paket fest.

Für das Schnittstellen-Paket offen (nicht Teil dieses Entwurfs): Konto der Rundungsdifferenz;
Regelkette «Projekt Belastung» (`:1199-1260`); ob und wie ein Akonto-Abzug gebucht wird;
Abacus-Nummer der Benutzer (das Original liest `tblUser.intAbacusID`); Übergabe der Dossiers als
Projektstamm (DE 6.8).

### 4.14 Offene Posten, Zahlungen, Mahnungen

Das Original führt sie nicht. Es gibt keine Tabelle für Zahlungen, offene Posten oder Mahnungen
(Suche in `TBL/` nach `pay`, `dunn`, `mahn`, `remind`, `openitem`, `debit`: kein Treffer) und keine
Prozedur dafür. Die einzige Stelle, die offene Posten lesen würde, ist auskommentiert und zeigt auf
die Zwischendatenbank eines anderen Mandanten des Herstellers
(`SP/usp_INVOv2_InitGetInvoice.sql:422-450`); die Liste «offene Akonto» kennt in der Welti-Datenbank
keine Zahlungen (DE F-13, Reg. C-047). Offene Posten, Zahlungseingang und Mahnwesen führt Abacus.
Der Nachbau baut dafür nichts; «Ausstehend» der Maske ist Gesamtbetrag minus Akonto, kein Saldo.

### 4.15 Serienfakturierung

| Nr. | Regel | Original |
|---|---|---|
| R-80 | Auswahl: ein Dossier (aktiv und offen), Periodenende (frei oder aus dem Quartal: letzter Tag des Quartals, Annahme), MwSt.-Code, Sachbearbeiter. | `XS:7-20`, `XS:56-61`; Quartal nach A15 9.1 |
| R-81 | Vorschlag: je Auftrag des Dossiers mit offenen Mietpositionen eine Rechnung. Kunde, Rechnungsadresse, Kontakt, MwSt.-Code und Belastungs-Dossier kommen von der letzten Serienrechnung dieses Auftrags, sonst von seiner letzten Einzelrechnung mit einer Mietposition, sonst gilt der Kunde des Auftrags und der gewählte Code. Interner Kunde: Belastungs-Dossier = Dossier des Auftrags, aus dem dieser kopiert wurde, und MwSt.-Code nach R-44. Übriger Kopf nach 4.2; Kopftext = zweite Bezeichnung des Dossiers; «Versand» = Versandart des Auftrags. (nachgeführt 26.11.2026) «Letzte Einzelrechnung» ist die jüngste (Rechnungsdatum, Nummer) mit einer Mietzeile des Auftrags, gesucht ohne Grenze. Zahlteil: der der Vorrechnung (ohne bleibt ohne, ESR und QR werden QR), ohne Vorrechnung QR (R-08); die Eingabe der Maske gilt in beide Richtungen. Das Belastungs-Dossier wird nur bei internen Kunden vorgeschlagen und geprüft; bei externen bleibt es leer, auch bei einer Eingabe (R-72). | `SP/usp_INVOv3_InitNewInvoiceSeries.sql:461-472`, `:487-525`, `:555-571`; nach A07 4.1, 4.2; Vorrechnung über die jüngste Mietzeile (`intInvoiceDID`, `:504-525`), ohne Vorrechnung kein Zahlteil (`:593-600`), Belastungs-Dossier auch für externe Kunden (`:567-577`) |
| R-82 | Positionen: die offenen Mietpositionen mit ihren Perioden bis zum Periodenende, wie sie das Mietkonto liefert (Port P-R10). Menge mindestens die Mindestmenge des Artikels (nach A07 4.1). Preis nach R-23, gerechnet nach 4.5 wie jede Rechnung. Wie das Mietkonto Perioden zählt (Halbmonate, Monate, Teilrückgaben), ist aus dem Code nicht als Formel ablesbar (nach A07 4.1) und gehört zum Entwurf des Mietkontos. (nachgeführt 26.11.2026) Eine Zeile je Mietperiode, ohne Bezug zur Auftragsposition (Bezug über `RentAccountLineId`). Preis, Rabatt und Dokumentnr. kommen aus den Auftragspositionen jedes Status (auch 35, 45, 99; Port `ISeriesOrderPositionSource`): je Etappe und Artikel die erste Position mit Preis ≠ 0 in der Reihenfolge der Etappe; scheitert das Lesen, ist die Rechnung nicht speicherbar; ohne Adapter gelten die fakturierbaren Positionen, mit Hinweis im Vorschlag. Gebühren des Auftrags (jeder Status) stehen als angekreuzte, abwählbare Zeilen auf jeder Serienrechnung: Menge, Preis und Rabatt der Position, Faktor, Etappe und Zeitraum der ersten Mietzeile, Art Dienstleistung, MwSt.-Code des Kopfs (R-40), ohne Auftragsposition und ohne Periode. Mindestmenge: Menge = max(Menge, Mindestmenge); im Vorschlag behält die Periode die tatsächliche Menge, beim Speichern aus der Maske gilt die Mindestmenge auch für die Periode (wie `SP/usp_INVO_SaveInvoice.sql:1005-1011`). Sie wirkt erst, wenn der Artikel-Port sie liefert (bis dahin 0); Quelle 3 der Einzelrechnung (R-20) braucht dieselbe Regel (`SP/usp_INVOv2_InitNewInvoiceDetail.sql:587`). | `:296-299`; `SM` nach A15 4 (eigener, einfacherer Rechenweg, F-05); Preis per `TOP 1` ohne Ordnung nur aus fakturierbaren Positionen (`:747`, `:758-761`); Mindestmenge `:756`; Gebühren `:913-1027`, ihr MwSt.-Code aus Artikel oder letzter Rechnungszeile (`:950-967`) |
| R-83 | Bearbeiten wie im Original: je Rechnung Belastungs-Dossier, Valutadatum (R-77), Kunde, Rechnungsadresse (leert den Kontakt), Kontakt, Zahlteil, Akonto; je Position Stunden/Periode, Menge, Preis, Rabatt, MwSt.; weitere Positionen über den Dialog. Konto gesperrt. | `XS:883-890`, `XS:900-901`, `XS:919-928`; nach A15 9.2 |
| R-84 | Speichern: Nur angekreuzte Rechnungen werden gespeichert, jede für sich (eigene Transaktion, Regeln R-71, R-73) als Entwurf mit `IsSeries` und `SeriesRunId`. Je Auftrag führt der Lauf eine Zeile mit Zustand und Meldung. Schlägt eine Rechnung fehl, werden die anderen trotzdem gespeichert. | alle angekreuzten in einem Aufruf; Fehler ohne Meldung (nach A07 4.2; F-26) |
| R-85 | Abschliessen des Laufs: Jede gespeicherte Rechnung wird einzeln nach R-74, R-75 abgeschlossen. Das Ergebnis nennt je Rechnung Erfolg oder Grund. Der Lauf ist `Finalized`, wenn keine seiner Rechnungen mehr Entwurf ist. Erneutes Abschliessen nimmt nur die noch offenen (wiederholbar). | ein Status für alle Rechnungen des Aufrufs aus dem Häkchen des Dossiers (nach A15 9.3) |
| R-86 | Wiederholbarkeit des Vorschlags: Der Vorschlag hat keine Nebenwirkung. Perioden, die auf einer nicht gelöschten Rechnung stehen (`InvoiceLinePeriod`), schlägt das Mietkonto nicht erneut vor; ein zweiter Lauf für dasselbe Dossier zeigt die schon gespeicherten Rechnungen und was noch fehlt. | Periodenbeginn = Tag nach dem letzten fakturierten «Datum (Bis)» (nach A07 4.1); Vorschlag schreibt in das Mietjournal (`:278-285`; F-08) |
| R-87 | «Abschlussrechnung» je Mietposition: Beim Abschliessen meldet die Rechnung dem Mietkonto die fakturierten Perioden und, mit Kennzeichen, das Schliessen der Mietkonto-Position (Port P-R10, Nachmeldung). | nach A07 3.2 (`SP/usp_INVO_SaveInvoice.sql:961-1049`) |
| R-88 | Eine Serienrechnung ist nach dem Speichern eine gewöhnliche Rechnung: Sie lässt sich in der Maske «Rechnung» öffnen, ändern, abschliessen, drucken. | `IsInvoiceSeries` ist nur ein Kennzeichen (`TBL/tblInvoice.sql:54`) |

### 4.16 Druck

Die Berichtsdateien des Originals (List & Label) liegen nicht vor (nach A09); belegt sind nur die
Daten, die die Druckprozedur liefert. Das Druckbild wird neu gebaut und mit einem Muster abgenommen.

| Nr. | Regel | Original |
|---|---|---|
| R-90 | Reihenfolge der Positionen: nach Stichtag, Auftragsnummer, Dokumentnr., Art (`PriceLineKinds.DisplayOrder`), Artikelnummer; `Sequence` wird beim Speichern so vergeben, von Hand erfasste Positionen stehen am Ende ihrer Gruppe. Gruppenkopf je Auftrag und Dokument: Auftragsnummer, Dokument («A»/«M» + Etappennummer), Datum, Referenz des Kunden. | Datum der Rückmeldung, Dokumentnr., Sortierung der Artikelgruppe, Artikelnummer (`SP/usp_INVO_LL_InitInvoiceSeries.sql:851`); Gruppendaten `:720-732` |
| R-91 | Sprache = `Language` der Rechnung: Beschriftungen, Artikelbezeichnungen (Reg. C-025), Text der Zahlungskondition (Typgruppe 1273), Anrede. | `:550`, `:652`, `:671-687`, `:813` |
| R-92 | Beträge in der Rechnungswährung: bei Fremdwährung die Fremdwährungsbeträge, sonst Hauswährung. | `:632`, `:702-707`, `:817-829` |
| R-93 | Summenblock: «Nettobetrag» (Σ N); Rabatt je Stufe, nur wenn ≠ 0; Zwischensumme bei Rabatt; je Gruppe (MwSt.-Code, Satz) eine Zeile mit Satz, Bemessungsgrundlage und Betrag, ohne Obergrenze der Anzahl; «Rundung», wenn ≠ 0; «Gesamtbetrag»; «Akonto» und «Zu bezahlen», wenn Akonto > 0. | höchstens drei Sätze und drei Rabattzeilen; dritte MwSt.-Zeile prüft den zweiten Satz (nach A15 3.7; Reg. A-007) |
| R-94 | Gutschrift: Titel «Gutschrift», Beträge positiv, kein Zahlteil. Entwurf: Vermerk «Entwurf», keine Nummer, kein Zahlteil (Annahme). Kopie: Zusatz «Kopie» im Titel, sonst gleich. | eigene Berichte für Kopie, Lager, Akonto (nach A07 3.7) |
| R-95 | Dateiname `Rechnung-<Nr>.pdf`; Entwurf `Rechnung-Entwurf.pdf`. | nach A09 |

### 4.17 Vermutete Fehler des Originals (aus dem Code gelesen, nicht an Daten geprüft)

| Nr. | Fehler | Fundstelle | Nachbau |
|---|---|---|---|
| F-01 | Zwei Stellen werden «zur geraden Ziffer» gerundet (`decimal.Round` ohne Angabe), die Datenbank rundet kaufmännisch. | `IM:738-752`; `FN/udf_SYST_RoundAmountTo5.sql` | V RK-1 (Reg. B-007) |
| F-02 | Das Raster zeigt als Rabattbetrag die Summe aller vier Stufen, abgelegt wird Stufe 1; die Stufen 2 bis 4 werden ungerundet in zweistellige Spalten geschrieben, der Zeilen-Gesamtbetrag zieht die gerundete Summe ab. | `IM:736-739`, `:747`, `:753-758`, `:767` | ein Feld je Stufe, jede `R2` (Reg. B-002) |
| F-03 | Die Rabattsumme des Kopfs mischt gerundete Werte der Stufe 1 mit ungerundeten der Stufen 2 bis 4. | `IM:531-541`, `:553` | Summe der gerundeten Zeilenwerte (R-32) |
| F-04 | Der Gesamtrabatt überschreibt den Rabatt der Zeile bei jeder Neuberechnung, sobald er ≠ 0 ist; beim Verlassen eines der vier Rabattfelder wird Stufe 1 in alle Zeilen geschrieben (nach A15 3.2). | `IM:712-715` | V RK-4, RK-7 (R-39) |
| F-05 | Die Serienmaske rechnet anders: ohne «Pauschalpreis», Rabatt ohne Prüfung der Berechtigung, nur Stufe 1; unberührte Positionen behalten die Beträge des Vorschlags (nach A15 4). | `SM:344-380` nach A15 | ein Rechenweg (R-82) |
| F-06 | MwSt. je Zeile gerundet und summiert; im Druck höchstens drei Sätze (nach A15 3.7). | `IM:734-735`, `:749` | R-33, R-93 (Reg. A-007) |
| F-07 | Zwei Rechenwege für den Zahlbetrag: Referenzbetrag aus dem Kopf des Clients, QR-Betrag aus der Drucksumme der Datenbank (nach A07 3.3, 3.5). | `BL:2169-2195` | ein Betrag (R-65) |
| F-08 | Der blosse Vorschlag schreibt: Er legt Rückmeldungen an und ändert das Mietjournal. | `SP/usp_INVOv2_InitNewInvoice.sql:259-300`; `SP/usp_INVOv3_InitNewInvoiceSeries.sql:278-285` | Vorschlag ohne Nebenwirkung |
| F-09 | «Neue Kopie anlegen» speichert die Gutschrift sofort, bevor der Benutzer speichert; bricht er ab, bleibt ein Entwurf zurück. | `SP/usp_INVOv2_CopyInvoice.sql:141-142` | Vorschlag; gespeichert erst mit «Speichern» |
| F-10 | Kein Schutz definitiver Rechnungen in der Datenbank: Speichern schreibt sie neu und fügt die Übergabezeilen erneut ein (nach A07 3.6); Löschen prüft nur das Recht der Rolle, nicht den Status, und meldet der Buchhaltung nichts. | `SP/usp_INVO_DeleteInvoice.sql:48-63` | R-70 |
| F-11 | Löschen setzt nach Auftrag und Artikel zurück statt nach Rechnung: Positionen anderer Rechnungen desselben Auftrags mit gleichem Artikel verlieren Status und Bezug; Auftrag und alle seine Rückmeldungen fallen auf 30. | `SP/usp_INVO_DeleteInvoice.sql:102-126` | R-73, R-78 (Reg. A-067) |
| F-12 | Akonto-Auswahl ohne Zahlungen: «bezahlt» fest 0; der Dialog ergibt für Rechnungen ohne Barzahlung die Summe 0 (nach A15 3.6). | `SP/usp_INVOv2_InitNewInvoice.sql:376-394` | R-52 |
| F-13 | Akonto wird über fest eingebaute Kontonummern erkannt, an zwei Stellen mit verschiedenen Listen. | `SP/usp_INVOv2_InitNewInvoice.sql:392`; `FN/udf_INVO_GetInvoiceType.sql` | Einstellung (R-50) |
| F-14 | Fest eingebaute Werte: MwSt.-Schlüssel für interne Kunden; Zahlungskondition eines Bereichs; Standardartikel und ein Sonderbereich; ein Bereich bei der Untergrenze; eine Benutzernummer für das Rechnungsdatum; Zahlungskondition der Gutschrift; Mandantennummern; Kontogrenze 3000; Name der Datenbank als Schalter. | `SP/usp_INVOv2_InitNewInvoice.sql:423`, `:526-550`; `SP/usp_INVOv2_InitNewInvoiceDetail.sql:804`; `XI:567-569`; `SP/usp_INVOv2_CopyInvoice.sql:131`; `SP/usp_INVO_SaveInvoice.sql:1174`, `:1184-1187`, `:1513` | Einstellungen (8.6) bzw. Schnittstellen-Paket |
| F-15 | Liste und Positionsvorschlag verwenden verschiedene Untergrenzen für «fakturierbar». | `SP/usp_INVOv2_GetInvoiceOrderListTemp.sql:139`; `SP/usp_INVOv2_InitNewInvoiceDetail.sql:804`, `:913` | eine Regel (R-11) |
| F-16 | Bank und Kurs des Vorschlags folgen der Währung des Kunden, auch wenn die Rechnung die Währung des Auftrags trägt; die Bank wird ohne Sortierung und ohne Löschfilter gewählt. | `SP/usp_INVOv2_InitNewInvoice.sql:424`, `:466-477` | R-05, R-06, R-45 (Reg. C-012) |
| F-17 | MwSt.-Satz: Vergleich mit Uhrzeit; ohne Satz stillschweigend 0 %. | `SP/usp_INVOv2_InitNewInvoiceDetail.sql:376` | R-42, R-43 (Reg. C-011, A-022) |
| F-18 | Rechnungsnummer: Die Prozedur setzt Jahr, Monat, Bereich und Sparte zusammen, schneidet die Laufnummer auf drei Stellen und wandelt in `int`; laut Register entstehen tatsächlich fortlaufende Nummern aus einem anderen Zähler. Die Nummer wird vor dem Speichern gezogen; bleibt sie 0, wird trotzdem mit Status 45 gespeichert (nach A07 3.4). | `SP/usp_INVO_NO_GetInvoiceNo.sql:40-62`; `BL:2116` | R-60 (Reg. C-019) |
| F-19 | Zahlungsreferenz: Mit Vorsatz und einer Kundennummer über 7 Stellen wird der Kundenteil länger als 10 Stellen (das Auffüllen kürzt nicht, nach A07 3.5); der Betrag der Codierzeile entsteht durch Zerlegen eines Textes am Punkt. | `BL:2160-2163`, `:2179-2189` | R-62 prüft die Länge |
| F-20 | QR-Zahlteil: Währung fest `CHF`, Land des Zahlungspflichtigen fest `CH`, Referenzart fest QRR, QR-IBAN ersatzweise aus einem Druckerfeld der Firma, leere Referenz bei Bank ohne Gruppierung; unerreichbarer SCOR-Zweig mit falscher Prüfziffer. | `SP/usp_INVO_LL_InitInvoiceSeries.sql:1360`, `:1386`, `:1400`, `:1410`, `:1447-1456`, `:1550`, `:1558` | R-61 bis R-66 (Reg. C-013, A-027) |
| F-21 | Übergabe: QR-Referenz fehlt; Kurs auf zwei Stellen gekürzt; Rundungsdifferenz ohne eigenes Konto; Positionsnummer zählt die übergebenen statt der gespeicherten Zeilen; Rechnung ohne Positionen wird nie übergeben (nach A07 3.2, 6.1). | `SP/usp_INVO_SaveInvoice.sql:1273`, `:1275-1276`, `:1397-1405`, `:1504-1505` | 4.13 (Reg. C-002) |
| F-22 | Der Status einer Rückmeldung mit Ressourcen steigt nur, wenn der Durchschnitt der Positionsstatus genau 35 ist (bei definitiver Rechnung also nie); der Vergleich setzt die Etappen-Id gleich der Rückmelde-Id. | `SP/usp_INVO_SaveInvoice.sql:897-911` | entfällt: Status je Position, Kopf nach R-73 |
| F-23 | Die Periode der Mietposition ist ganzzahlig abgelegt; halbe Perioden gehen verloren (nach A07 3.2). | `TBL/tblInvoiceItemPeriod.sql:14` | `decimal(10,2)` |
| F-24 | Pauschalauftrag: Keine Prozedur der Rechnung liest «Pauschal» und den Pauschalbetrag des Auftrags (Suche nach `FlatRate` in `SP/usp_INVO*.sql` und `SP/usp_WEBAPI_INVO*.sql`: kein Treffer); vorgeschlagen werden die Preise der Positionen. | Suche | wie Original, mit Hinweis «Auftrag ist pauschal: Betrag …» in der Maske (Frage 3) |
| F-25 | Gutschrift aus Kopie: Beim Speichern der Gutschrift zeigen die Auftragspositionen auf die Gutschrift statt auf die Rechnung; wird der Gutschrift-Entwurf gelöscht, werden sie wieder fakturierbar (F-11). | `SP/usp_INVO_SaveInvoice.sql:847-851`; Kopie der Positionen nach A15 7.2 | R-76 (Frage 2) |
| F-26 | Ein leerer Schalter ergibt Status 45, übergeben wird nur bei genau 1; in der Serie stammt der Schalter vom Dossier, wo ihn keine Prozedur speichert (nach A15 7.1, 9.3). | `SP/usp_INVO_SaveInvoice.sql:318`, `:1100` | R-70, R-85, `LedgerExportState` |
| F-27 | Das Kästchen «Rechnungspositionen Mengen/Stunden wie Auftrag» ist an `IsExport` gebunden; der Vorschlag überschreibt den Wert, im Druck unterdrückt er Rundungszeile und 5-Rappen-Rundung (nach A07 3.3). | `XI:1186`; `SP/usp_INVOv2_InitNewInvoiceDetail.sql:234` | weggelassen (Frage 7) |
| F-28 | Stufe 5 des Vorschlags lässt eine Auftragsposition weg, sobald derselbe Artikel irgendwo im Vorschlag steht, auch bei einer anderen Etappe. | `SP/usp_INVOv2_InitNewInvoiceDetail.sql:922` | Vergleich je Etappe (R-20) |

### 4.18 Reine, getestete Funktionen (Paket R1, `…Invoice.Domain/Calculation/`)

| Funktion | Inhalt |
|---|---|
| `InvoiceAmounts.Calculate(InvoiceAmountsInput, PricingOptions) : InvoiceAmountsResult` | 4.5, R-48; ruft `PriceCalculator.Calculate` und `VatCalculator.Calculate`; liefert Zeilen (N, D1 bis D4, V, G je Währung), MwSt.-Gruppen, Kopfsummen, Rundung, Zahlbetrag, Zeilen ohne Code und Gruppen ohne Satz |
| `InvoiceBillingRules.IsBillable(PriceLineKind kind, int status, InvoiceBillingOptions options)`, `.Quantity(kind, quantity, delivered, options)`, `.DocumentLabel(kinds, taskNumber)` | R-11, R-21, R-13 |
| `InvoiceStatusRules.CanEdit(status)`, `.CanFinalize(…)`, `.CanDelete(status)` | R-70 |
| `PaymentReference.BuildQrr(esrCustomerId, invoiceNumber, customerNumber, prefix, omitCustomer) : Result<string>`, `.BuildScor(customerId, invoiceNumber) : string`, `.Mod10Recursive(digits) : int`, `.Format(reference, type, groupSize) : string` | R-62, R-64, R-66 |
| `QrBillPayload.Build(PaymentSlipData) : string` | Zeilen des QR-Codes nach 4.11, getrennt mit CR LF, ohne Abschluss nach `EPD` |
| `LedgerCostCenter.Compose(departmentNumber, branchNumber, dossierNumber) : int`, `.Project(dossierNumber, costCenter, accountNumber, profitAccountFrom) : (long Project, int CostCenter)` | 4.13 |

Testfälle (Pflicht; Hauswährung CHF, Kurs 1, `PricingOptions` mit Vorgaben, Satz A = 8.1 %):

| Nr. | Eingabe | Erwartet |
|---|---|---|
| TR-01 | Dienstleistung q 2, h 3.5, p 95, r 10; Verkauf q 3, p 12.35; beide Code A | Net 702.05 · Discount 66.50 · Basis 635.55 · MwSt. 51.48 (roh 51.47955) · Gross 687.05 (roh 687.03) · Rundung 0.02 · Zeilen-MwSt. 48.48 und 3.00 |
| TR-02 | drei Zeilen Verkauf q 1, p 0.55, Code A | Basis 1.65 · MwSt. 0.13 (roh 0.13365; je Zeile gerundet wären es 0.12) · Zeilen-MwSt. 0.05, 0.04, 0.04 · Gross 1.80 (roh 1.78) · Rundung 0.02 |
| TR-03 | zwei Zeilen Verkauf je T 100.00, gleicher Code, Stichtage mit Satz 7.7 % und 8.1 % | zwei Gruppen: 7.70 und 8.10 · MwSt. 15.80 · Gross 215.80 |
| TR-04 | Verkauf q 7, p 100, k 0.9345, r 10, Code A | pf 107.01 · T 630.00 · T_F 674.16 · MwSt. 51.03 · MwSt_F 54.61 (roh 54.60696) · Gross 681.05 (roh 681.03) · GrossForeign 728.77 |
| TR-05 | Gross 1'000.00; Akonto 400.00 · Akonto 1'200.00 | Zahlbetrag 600.00 · 0.00 |
| TR-06 | eine Zeile mit Code ohne Satz am Stichtag | MwSt. 0 · Gruppe ohne Satz gemeldet · `CanFinalize` nein |
| TR-07 | `Mod10Recursive("21000000000313947143000901")` · `BuildQrr("123456", 1256965, 20000001, null, false)` · dasselbe mit `omitCustomer` | 7 · `123456000125696500200000017` · `123456000000000000012569658` |
| TR-08 | `BuildQrr` mit Vorsatz `9` und Kundennummer 20000001 | Fehler «Referenz hat nicht 27 Stellen» (F-19) |
| TR-09 | `BuildScor("000123", 1256965)` | `RF6000012300000001256965` (Rest 38, Prüfziffern 60) |
| TR-10 | `Compose(150, 3, 1500001)` · `Compose(150, 3, 999)` · `Project(1500001, 150003, "1100", 3000)` · `Project(0, 150003, "3400", 3000)` | 150003 · 150 · (0, 0) · (150003, 150003) |
| TR-11 | `IsBillable`: Verkauf 20 · Verkauf 21 · Dienstleistung 15 · Lagermiete 15 · Miete 15 · beliebig 35 · beliebig 99 | nein · ja · ja · ja · nein · nein · nein |
| TR-12 | `Quantity`: Verkauf 5, geliefert 3 · Verkauf 5, geliefert 0 · Dienstleistung 5, geliefert 0 · Dienstleistung 5, geliefert 2 | 3 · 0 · 5 · 2 |
| TR-13 | Gleichheit mit dem Auftrag: dieselben Positionen über `OrderPricingMapping` und über die Abbildung der Rechnung | gleiche `PriceCalculation` (Test in `H/tests/Helios.Api.Tests/Integration/Invoice/`, Paket R7) |

---

## 5. Abläufe und Aktionen

Signaturen der Befehle und Abfragen: 8.4. Mechanik über Modulgrenzen: V 1 (Ports, Adapter,
Reihenfolge S-1 bis S-6).

### 5.1 Suchen und Öffnen

`SearchInvoices` sucht auf dem Server mit Blättern nach den Kriterien des Dialogs (2.1). Bereich:
für Nicht-Administratoren fest der Bereich des Benutzers. Die Kriterien «Referenz», «Volumen»,
«Verkehrsträger», «ETS/ETA Ort», «Lade-/Abladeadresse» gehören dem Auftrag: Die Rechnung fragt
über P-R1 die Dossiers ab (`FindDossierIdsByOrderCriteria`, V 2.4) und schränkt auf Rechnungen
dieser Dossiers ein (Annahme; das Original verknüpft über den Auftrag der Positionen).
«Abgangs-/Ankunftshafen» entfällt wie in Offerte und Dossier (V 2.9). Namen von Kunde und
Sachbearbeiter holt die Rechnung gebündelt (V K-2). `GetInvoice` liefert Kopf, Positionen, Summen,
MwSt.-Gruppen, die Liste «Auftrag» (R-10) und die Sperrgründe (`InvoiceLockDto`: Status,
Dossier gesperrt, Kunde gesperrt).

### 5.2 Neu

| Aktion | Vorbedingung | Wirkung | Über Modulgrenzen |
|---|---|---|---|
| Neu aus dem Dossier (W-1, W-2): `GetInvoiceProposal(DossierId, OrderId?)` | Recht `…edit`; Dossier nicht gesperrt; Kunde nicht gesperrt | Vorschlag nach 4.2 und Liste «Auftrag» nach 4.3; nichts gespeichert | P-R2 (Dossier), P-R1 (Etappen, Kopfangaben der Aufträge), P-R3, P-R6 |
| Neu ohne Auftrag (W-6): `GetInvoiceProposalWithoutOrder(DepartmentId, BranchId, CustomerId, Kind, ValueDate?)` | Recht `…edit`; Bereich = Bereich des Benutzers, ausser Administrator | Vorschlag nach 4.2 ohne Etappen; das Gutschrifts-Dossier trägt der Benutzer ein | P-R3, P-R6, P-R7 |
| Position von Hand: Dialog (R-27) | Entwurf oder Vorschlag | Zeile in der Maske; gerechnet mit 5.3 | Oberfläche: `GET item/items/options` |
| Etappe ankreuzen: `GetBillableLines(…)` (R-15, 4.4) | Etappe steht in der Liste | Positionen als Vorschlag, alle angekreuzt; Rabattstufen des Auftrags nach R-07 | P-R1, P-R5, P-R6, P-R9, P-R10 |

### 5.3 Rechnen

`CalculateInvoice(InvoiceCalculationInput)` (ohne Speichern, `POST …/calculate`): nimmt Kopf und
angekreuzte Positionen, liest fehlende MwSt.-Sätze am Stichtag, liefert Beträge je Zeile, MwSt.-Gruppen,
Summen, Rundung, Zahlbetrag und Warnungen (Position ohne Code, Code ohne Satz, kein Kurs). Die
Oberfläche ruft sie nach jeder Änderung von Menge, Stunden/Periode, Preis, Rabatt, MwSt., Währung,
Rabattstufen, Akonto und Auswahl (verzögert, eine Anfrage zur Zeit). Gespeichert werden immer die
Werte, die der Server beim Speichern selbst rechnet; Beträge aus der Anfrage werden nie übernommen.

### 5.4 Speichern (`SaveInvoiceDraft`)

Vorbedingung: R-70, R-71; bei bestehendem Entwurf die Versionsmarke.

| Schritt | Wer | Was | Gespeichert |
|---|---|---|---|
| 1 | Rechnung | prüft Recht, Status, Pflichtfelder; liest Dossier (P-R2), Kunde (P-R3), Artikel und Konten (P-R5, P-R6), Sätze und Kurs (P-R6); rechnet (4.5); bestimmt, welche Auftragspositionen neu enthalten und welche entfallen sind | nichts |
| 2 | Rechnung → P-R1 | `SyncAsync(invoiceId, reserve, release, 35)`; der Auftrag prüft «bereits an anderer Rechnung» und setzt Status und Bezug nach R-73 | Klammer des Auftrags |
| 3 | Rechnung | schreibt Kopf, Positionen (neue `Sequence` nach R-90), Perioden, MwSt.-Summen, Akonto-Abzüge; beim ersten Mal Journal «angelegt» | Klammer von `SaveInvoiceDraft` |

Die Id der Rechnung entsteht vor Schritt 2. Scheitert Schritt 2, ist nichts geändert. Scheitert
Schritt 3 nach gelungenem Schritt 2 (V S-6), tragen Auftragspositionen einen Stand, der nicht zur
Rechnung passt; Schritt 2 ist wiederholbar, und der Abgleich 5.10 räumt auf.
(nachgeführt 26.11.2026) Vor Schritt 2 prüft die Rechnung alle Regeln an einer Probe; scheitert Schritt 2
(auch ein späteres Paket) oder Schritt 3, gleicht sie sofort mit dem gespeicherten Stand ab (neue Rechnung: alles frei). Zu Schritt 2 gehören auch die
Ist-Zeilen der Rückmeldung (R-73).

### 5.5 Abschliessen (`FinalizeInvoice`)

Auslöser: Kästchen «Rechnung wurde definitiv erstellt. Rechnung wird transferiert.» mit Rückfrage
«Rechnung Nr. wird vergeben, danach ist sie nicht mehr änderbar». Ungespeicherte Änderungen werden
zuerst gespeichert (5.4), wie im Original (`IM:1239-1249`). Vorbedingung: R-74.

| Schritt | Wer | Was | Gespeichert |
|---|---|---|---|
| 1 | Rechnung | prüft R-74 über die Ports, rechnet neu, bildet die Momentaufnahmen | nichts |
| 2 | Rechnung | eine Transaktion im eigenen Kontext (`IInvoiceFinalizeTransaction`, Vorbild `IOfferMailingTransaction`): Nummer (R-60), Rechnungsdatum, Referenz, Status 45, Übergabesatz, Journal «definitiv» | sofort |
| 3 | Rechnung → P-R1 | Nachmeldung `MarkInvoicedAsync(positionIds, invoiceId, 45)` (V S-2) | Klammer des Auftrags |
| 4 | Rechnung → P-R10 | Nachmeldung der fakturierten Mietperioden und Abschlüsse (R-87); ohne Mietkonto ohne Wirkung | – |
| 5 | Rechnung → P-R8 | PDF erzeugen und ablegen (5.8); ein Fehler ist eine Warnung im Ergebnis | – |

Scheitern Schritt 3 oder 4, bleibt die Rechnung definitiv (V S-2); der Abgleich 5.10 meldet nach.
Der Befehl ist wiederholbar: Auf eine bereits definitive Rechnung angewendet, wiederholt er nur die
Schritte 3 bis 5 und meldet Erfolg.

### 5.6 Gutschrift, Löschen, «Aufträge schliessen»

| Aktion | Vorbedingung | Wirkung | Nebenwirkung |
|---|---|---|---|
| «Neue Kopie anlegen»: `GetCreditNoteProposal(SourceInvoiceId)` | Quelle im Status 45 mit Nummer, Rechnungsart «Rechnung»; Recht `…edit` | Vorschlag einer Gutschrift nach R-76; gespeichert erst mit 5.4 | beim Speichern Journal «Gutschrift angelegt» an der Quelle |
| Löschen: `DeleteInvoice(Id, ExpectedVersion)` | Status 35; Recht `…delete` | logisch löschen und festschreiben, danach P-R1 `ReleaseAsync(invoiceId)` als Nachmeldung (R-78; nachgeführt 26.11.2026, zuvor «zuerst freigeben, dann löschen» nach V S-1) | Journal «gelöscht» |
| «Aufträge schliessen» (W-9): `CloseTasksWithoutInvoice(InvoiceId, TaskIds)` | Rechnung des Dossiers, nicht gelöscht; Recht `…edit` | P-R1 `MarkClosedAsync(taskIds, invoiceId)`: Positionen dieser Etappen ohne Rechnungsbezug erhalten 99 und den Bezug | Journal «Aufträge geschlossen» |

### 5.7 Aufbau der gedruckten Rechnung

Ein `PrintDocument` (`docs/druck/druckgrundlage.md`), zusammengestellt von `InvoicePrintComposer`
aus der Rechnung (bei Status 45 aus Rechnung und Momentaufnahmen):

| Teil | Baustein | Inhalt | Daten des Originals |
|---|---|---|---|
| Briefkopf, Fusszeile | `PrintLetterhead` | Drucklayout des Bereichs bzw. der Vorlage (`GetEffectivePrintLayout`) | Kopftext des Bereichs (`SP/usp_INVO_LL_InitInvoiceSeries.sql:647-649`) |
| Empfänger | `PrintAddressBlock` | `AddressText`, wenn gefüllt; sonst Adressblock der Rechnungsadresse mit Kontakt | `:607-619`, `:710` |
| Angaben rechts | `PrintInfoLine` | Rechnungs-Nr., Datum, Kunden-Nr., Dossier-Nr., Sachbearbeiter mit Telefon und E-Mail (`ListUserContactsByIds`, Reg. C-051), MwSt.-Nr. der Firma | `:600-602`, `:635-640` |
| Titel | `PrintHeading` | «Rechnung» bzw. «Gutschrift» mit Nummer; zweite Bezeichnung des Dossiers als Untertitel | `:624`, `:656` |
| Kopftext | `PrintRichText` | `HeaderText` | `:622` |
| Positionen | `PrintTable` | Gruppenkopf je Auftrag und Dokument (R-90); Spalten Bezeichnung (mit Textblock darunter), Menge, Einheit, Std./Periode bzw. Mietzeitraum «von – bis», Preis, Rabatt %, Betrag (N) | `:720-732`, `:786-839` |
| Summenblock | `PrintTable` mit `Subtotal`/`Total` | R-93 | `:854-1260` (nach A15 3.7) |
| Zahlungskondition, Bank | `PrintKeyValues` | Text der Kondition in der Sprache; ohne Zahlteil Name der Bank und Kontonummer | `:652`, Abschnitt «Invoice bank» ab `:1279` |
| Fusstext, Werbetext | `PrintRichText` | `FooterText`; Bemerkung des Bereichs, sonst Werbetext der Firma | `:623`, `:1325-1328` |
| Zahlteil | `PrintPaymentSlip` (neu, Paket R3) | Empfangsschein und Zahlteil mit QR-Code am Fuss der letzten Seite (105 mm hoch, ganze Breite); reicht der Platz nicht, auf einer neuen Seite | `:1381-1605` |

Sprachen: `de`, `fr`, `it`, `en` (Beschriftungen in `InvoicePrintLabels`). Druckvorlage: optional;
zur Wahl stehen Vorlagen mit Verwendung «Rechnung» oder «alle Dokumente» des Bereichs
(`IInvoiceTemplateSource`). Die Vorlage liefert Drucklayout, Fusstext, Werbetext, Grussformel und
Mailtext; ihr Haupttext wird für die Rechnung nicht gedruckt (an seiner Stelle steht der Kopftext
der Rechnung; Annahme). Ohne Vorlage gilt das Drucklayout des Bereichs.

### 5.8 Drucken, Mailen, Ablage

| Aktion | Vorbedingung | Wirkung | Nebenwirkung |
|---|---|---|---|
| Vorschau/Druck: `GetInvoicePdf(Id, TemplateId?, AsCopy)` | Recht `…view` | PDF im Browser; Entwurf mit Vermerk (R-94) | bei Status 45 Journal «gedruckt» (nur beim ersten Mal je Tag und Benutzer) |
| Ablage | Status 45 | Das beim Abschliessen erzeugte PDF liegt in der Dokumentablage mit Besitzer `invoice` (P-R8); spätere Drucke liefern dieses PDF, «Kopie» erzeugt neu | Original legt das PDF am Auftrag und an der Adresse ab und schreibt ins Adressjournal (nach A07 3.7) |
| Mail: `SendInvoiceMail(Id, TemplateId?, To, Subject, Body)` | Status 45; Recht `…edit`; `IMailSender` | PDF als Anhang `Rechnung-<Nr>.pdf`; Vorschlag `GetInvoiceMailProposal`: Empfänger = E-Mail des Kontakts, sonst der Rechnungsadresse (`SP/usp_INVO_LL_InitInvoiceSeries.sql:660-668`), Betreff «Rechnung <Nr>», Text aus dem Mailtext der Vorlage mit `[[BriefAnrede]]`, `[[Sachbearbeiter]]`, `[[TelDirekt]]`, `[[EMail]]`, `[[Zahlungskondition]]` (nach A07 3.7), neu `[[RechnungNr]]` | Journal «gemailt» mit Empfängern; Absender nach `InvoiceMailSettings` (wie Offerte, Reg. C-042) |

Nicht nachgebaut: Ablage im Archivsystem «Therefore», Druck auf einen bestimmten Drucker, Versand
über Outlook (nach A07 3.7, A09).

### 5.9 Serienfakturierung

| Aktion | Vorbedingung | Wirkung | Nebenwirkung |
|---|---|---|---|
| Neu: `GetSeriesProposal(DossierId, PeriodEndDate, VatCodeId, ResponsibleUserId?)` | Recht `invoice.series.edit`; Dossier nicht gesperrt; Mietkonto verfügbar (`capabilities.rentAccount`) | Vorschlag nach R-81, R-82; schon gespeicherte Rechnungen des Laufs werden mitgeliefert (R-86) | keine |
| Vorschau: `GetSeriesProposalPdf(…)` | wie oben | Liste «Vorschlag Serienfakturierung»: je Rechnung Kunde, Auftrag, Positionen, Beträge, Summe des Laufs | keine (Original druckt die ungespeicherten Daten der Maske) |
| Speichern: `SaveSeriesRun(…)` | Recht; Lauf nicht `Finalized` | je angekreuzte Rechnung 5.4 für sich; Lauf und Zeilen nach R-84 | wie 5.4 je Rechnung |
| Abschliessen: `FinalizeSeriesRun(RunId, ExpectedVersion)` | mindestens eine gespeicherte Rechnung | je Rechnung 5.5 für sich; Ergebnis je Rechnung (R-85) | wie 5.5 je Rechnung |
| Suchen/Öffnen: `SearchSeriesRuns`, `GetSeriesRun` | Recht `…view` | Läufe nach Dossier, Zeitraum, Zustand; die Kriterien des Auftrags wie 5.1 | – |
| Sammeldruck: `GetSeriesPdf(RunId, Kind, Sort)` | definitive Rechnungen im Lauf | ein PDF, jede Rechnung auf neuer Seite mit eigenem Zahlteil; `Kind`: `Invoices`, `Copies`, `PaperOnly` (ohne die gemailten); `Sort`: nach Nummer oder Kunde | Journal «gedruckt» je Rechnung (Original: Auswahl 1, 3, 4, 5 des Druckdialogs, nach A09) |
| Sammelmail: `SendSeriesMails(RunId, Force)` | definitive Rechnungen; `IMailSender` | Gemailt wird jede Rechnung, deren Auftrag eine Versandart aus `InvoiceSettings.MailDeliveryTypeNumbers` trägt und deren Empfänger eine E-Mail-Adresse hat, einzeln mit ihrem PDF (5.8); Ergebnis je Rechnung: gesendet, keine Adresse, Fehler. Bereits gemailte werden übersprungen, ausser mit `Force` | Journal je Rechnung (Original: Rechnungen mit Mailadresse und Versandart «Mail» einzeln als PDF, der Rest in einem Drucklauf, nach A07 3.7, A09) |

Die verdeckte Kopie an eine Sammeladresse (nach A09) entfällt, solange `MailMessage` keine Kopie
kennt (6.3).

### 5.10 Abgleich (`ReconcileInvoiceLinks`)

Täglich über `IBackgroundRunner` und auf Verlangen eines Administrators: (a) Für jede definitive
Rechnung der letzten 30 Tage wiederholt er die Nachmeldung 5.5 Schritt 3. (b) Er fragt den Auftrag
nach den Rechnungs-Ids, auf die Positionen im Status 35 zeigen (`ListDraftInvoiceReferences`), und
gibt jene frei, zu denen es keinen nicht gelöschten Entwurf gibt. (c) Er gleicht je Entwurf die
enthaltenen Auftragspositionen mit dem Auftrag ab (Schritt 2 von 5.4). Ergebnis
`(int Confirmed, int Released, int Failed)`. Vorbild: `ReconcileQuotationLinks` (V 2.4).

(nachgeführt 26.11.2026) (a) gibt auch Reste gescheiterter Speicherversuche frei (Positionen im Status 35
an einer definitiven Rechnung, die in keiner Zeile stehen) und bestätigt die Ist-Zeilen der Rückmeldung (45).
(a) und (b) ziehen ab, was definitive Storno-Gutschriften jeden Alters freigegeben haben; zeigt ein Bezug auf
eine definitive Rechnung ausserhalb der 30 Tage, wird nachgemeldet statt freigegeben. (b) und (c) halten eine
Schonfrist von 10 Minuten ein: Ein Bezug gilt erst als verwaist bzw. entfallen, wenn seine Position oder
Ist-Zeile so lange nicht geändert wurde (`modified_at`), damit ein eben gespeicherter Entwurf nichts verliert.
(c) gleicht Auftragspositionen und Ist-Zeilen ab. Jeder fremde Aufruf zählt einzeln; ein Fehler hält den
Lauf nicht an. Offen: Eine gelöschte Rechnung nur mit Stunden, ohne Positionen, findet (b) nicht.

### 5.11 Sprünge zwischen den Masken (V 2.8)

| In Maske | Aktion | Aufruf |
|---|---|---|
| Dossier | «Neue Rechnung» | `openScreen('Invoice', { action: 'newForDossier', payload: { dossierId, orderId? } })` |
| Dossier | «Rechnung öffnen» (Dialog mit den Rechnungen des Dossiers) | `GET invoice/invoices/by-dossier/{dossierId}`, dann `openScreen('Invoice', { recordId })` |
| Dossier | «Aufträge schliessen» (Dialog) | `GET invoice/invoices/by-dossier/{id}`, `GET invoice/invoices/billable-tasks?dossierId=`, `POST invoice/invoices/{id}/close-tasks` |
| Dossier | Schritt-Aktion «Rechnung öffnen» (Bezug 35, DE 4.3) | `openScreen('Invoice', { recordId })` |
| Rechnung | «zum Dossier», «zum Auftrag» (Symbol an Dossierfeld und Auftragsnummer; neu) | `openScreen('Project', { recordId })`, `openScreen('Order', { recordId })` |
| Serienfakturierung | Rechnung einer Zeile öffnen | `openScreen('Invoice', { recordId })` |
| Auftrag | Rechnungen des Auftrags (Anzeige) | `GET invoice/invoices/by-order/{orderId}` |

---

## 6. Schnittstellen zu gebauten Modulen

### 6.1 Ports der Rechnung (`…Invoice.Application/Common/Ports/`, Muster `_auftrag-bau.md`)

Jeder Port trägt `bool IsAvailable { get; }` und eine Ersatz-Umsetzung `Unavailable…` in derselben
Datei. Alle Methoden nehmen zuletzt ein `CancellationToken` (unten weggelassen). Adapter im Host:
`H/src/Helios.Api/Integration/Invoice/<Ordner>/` (Paket R7).

| Nr. | Port (Datei) | Anbieter | Methoden | Adapter ruft | Ersatz-Umsetzung |
|---|---|---|---|---|---|
| P-R1 | `IInvoiceOrderGateway` (`InvoiceOrderGateway.cs`) | Auftrag | `ListBillableTasksAsync(Guid dossierId, Guid? orderId, Guid? forInvoiceId) : Task<Result<IReadOnlyList<BillableTask>>>` · `GetBillablePositionsAsync(IReadOnlyCollection<Guid> taskIds, Guid? forInvoiceId) : Task<Result<IReadOnlyList<BillablePosition>>>` · `GetOrderHeadersAsync(IReadOnlyCollection<Guid> orderIds) : Task<IReadOnlyList<InvoicingOrderHeader>>` · `SyncAsync(Guid invoiceId, IReadOnlyCollection<Guid> reserve, IReadOnlyCollection<Guid> release, int status) : Task<Result>` · `MarkInvoicedAsync(IReadOnlyCollection<Guid> positionIds, Guid invoiceId, int status) : Task<Result>` · `ReleaseAsync(Guid invoiceId) : Task<Result>` · `MarkClosedAsync(IReadOnlyCollection<Guid> taskIds, Guid invoiceId) : Task<Result>` · `ListDraftInvoiceReferencesAsync() : Task<IReadOnlyList<Guid>>` · `FindDossierIdsAsync(InvoiceOrderCriteria criteria, int limit) : Task<IReadOnlyList<Guid>>` | Angebote 6.4 | Listen leer; `SyncAsync`, `MarkInvoicedAsync`, `ReleaseAsync`: Erfolg ohne Wirkung, wenn keine Position betroffen ist, sonst Fehler `integration.invoice_order_gateway.unavailable`. Folge: nur Rechnungen ohne Auftrag |
| P-R2 | `IInvoiceDossierDirectory` (`InvoiceDossierDirectory.cs`) | Dossier | `GetAsync(Guid dossierId) : Task<InvoiceDossier?>` · `GetManyAsync(IReadOnlyCollection<Guid> ids) : Task<IReadOnlyList<InvoiceDossier>>` | `GetDossierSummaries` | `null`, leer. Folge: Speichern wird abgelehnt (ohne Dossier keine Rechnung) |
| P-R3 | `IInvoiceCustomerDirectory` (`InvoiceCustomerDirectory.cs`) | Kunde | `GetAsync(Guid id) : Task<InvoiceCustomer?>` · `GetManyAsync(ids)` | `GetCustomerOption`, `ListCustomerOptionsByIds` | `null`, leer; Abschliessen wird abgelehnt |
| P-R4 | `IInvoiceAddressBook` (`InvoiceAddressBook.cs`) | Adresse | `GetManyAsync(IReadOnlyCollection<Guid> addressIds) : Task<IReadOnlyList<InvoiceAddress>>` (Zeilen des Adressblocks, Strasse, PLZ, Ort, ISO-Code des Landes, Sprache, E-Mail, Adressnummer, Kontakte mit Nummer, Anrede und E-Mail) | `ListAddressOptionsByIds`, Auswahl der Länder | leer; Sprache `de`; Abschliessen wird abgelehnt |
| P-R5 | `IInvoiceItemCatalog` (`InvoiceItemCatalog.cs`) | Artikel | `GetManyAsync(IReadOnlyCollection<Guid> itemIds, string language) : Task<IReadOnlyList<InvoiceItem>>` · `FindPriceAsync(InvoicePriceRequest request) : Task<decimal?>` | `GetItemOption` (bis VR-3: je Artikel), `FindItemPrice`, `GetCompanyPricingDefaults` | leer, `null`; Positionen von Hand sind nicht möglich |
| P-R6 | `IInvoiceFinance` (`InvoiceFinance.cs`) | Finanzen | `GetBaseCurrencyAsync() : Task<InvoiceCurrency?>` · `GetRateAsync(Guid currencyId, DateOnly date) : Task<InvoiceRate?>` · `ListVatRatesAsync(DateOnly date) : Task<IReadOnlyList<InvoiceVatRate>>` · `GetLedgerAccountsAsync(IReadOnlyCollection<Guid> ids) : Task<IReadOnlyList<InvoiceLedgerAccount>>` · `GetDefaultBankAsync(Guid? currencyId) : Task<Guid?>` · `GetBankPaymentProfileAsync(Guid bankId) : Task<InvoiceBankProfile?>` | `ListCurrencyOptions`, `GetExchangeRate`, `ListVatRatesOn`, `ListLedgerAccountOptions`, neu `GetInvoiceBank`, `GetBankPaymentProfile` (6.3) | `null`, leer; Speichern und Abschliessen werden abgelehnt |
| P-R7 | `IInvoiceOrganisation` (`InvoiceOrganisation.cs`) | Systemverwaltung | `GetCompanyProfileAsync() : Task<InvoiceCompanyProfile?>` · `GetDepartmentsAsync() : Task<IReadOnlyList<InvoiceDepartment>>` (Nummer, Sparten mit Nummer, Bemerkung je Sprache) · `GetUserContactsAsync(ids) : Task<IReadOnlyList<InvoiceUserContact>>` · `GetCurrentUserAsync() : Task<InvoiceUser>` (Bereich, Administrator, Valutadatum änderbar) · `GetTypeTextsAsync(int groupKey, string language) : Task<IReadOnlyDictionary<int, string>>` | neu `GetCompanyInvoiceProfile` (6.3), `ListDepartmentOptions(IncludeDeleted: true)`, `GetDepartment`, `ListUserContactsByIds`, `ListUserOptionsByIds`, `ListTypeValues` | `null`, leer; Druck ohne Firmenangaben; Zahlteil nicht möglich |
| P-R8 | `IInvoiceTemplateSource`, `IInvoicePrintLayoutSource`, `IInvoiceMailTexts`, `IInvoiceDocumentArchive` (je eine Datei) | Dokumente, Offerte (Mailtext), Dokumentablage | wie `IOfferTemplateSource` und `IOfferPrintLayoutSource` der Offerte; `IInvoiceMailTexts.GetAsync(Guid mailTextId, string language) : Task<InvoiceMailText?>`; `IInvoiceDocumentArchive.StoreAsync(Guid invoiceId, string fileName, byte[] content) : Task<Result<Guid>>`, `.FindAsync(Guid invoiceId) : Task<ArchivedInvoicePdf?>` | `ListTemplateOptions`, `GetTemplateContent`, `GetEffectivePrintLayout`; Mailtext der Maske «Mailtext»; V V-12 | ohne Vorlage und Briefkopf; Mailtext leer; ohne Ablage wird das PDF jedes Mal neu erzeugt |
| P-R9 | `IInvoiceFeedbackSource` (`InvoiceFeedbackSource.cs`) | Rückmeldung (nicht gebaut) | `GetServiceLinesAsync(IReadOnlyCollection<Guid> taskIds) : Task<IReadOnlyList<FeedbackLine>>` (Etappe, Artikel, Stunden, Menge, Art «Dienstleistung» oder «Lohnart») | – | leer (R-20) |
| P-R10 | `IInvoiceRentSource` (`InvoiceRentSource.cs`) | Mietkonto (nicht gebaut) | `ListOpenPeriodsAsync(Guid dossierId, IReadOnlyCollection<Guid>? orderIds, DateOnly periodEnd) : Task<IReadOnlyList<RentPeriodLine>>` · `ConfirmInvoicedAsync(Guid invoiceId, IReadOnlyCollection<InvoicedRentPeriod> periods) : Task<Result>` · `HasOpenRentItemsAsync(Guid dossierId) : Task<bool?>` | – | leer; Erfolg ohne Wirkung; `null`. `GetInvoiceCapabilities.RentAccount = false` |

Datensätze der Ports (jeweils in der Datei des Ports; nur Ids, Zahlen, Texte):

```csharp
public sealed record BillableTask(Guid TaskId, Guid OrderId, int OrderNumber, int TaskNumber, DateOnly DateFrom,
    IReadOnlyList<PriceLineKind> Kinds, bool IsOnThisInvoice);
public sealed record BillablePosition(Guid PositionId, Guid OrderId, int OrderNumber, Guid TaskId, int TaskNumber, DateOnly TaskDateFrom,
    Guid ItemId, string ItemNumber, int UnitNumber, PriceLineKind Kind, bool IsDiscountAllowed, bool IsFlatPrice,
    decimal Quantity, decimal DeliveredQuantity, decimal Factor, decimal UnitPrice, decimal UnitPriceForeign, decimal DiscountPercent,
    int Status, Guid? InvoiceId);
public sealed record InvoicingOrderHeader(Guid OrderId, int Number, Guid? DossierId, Guid? ParentOrderId, Guid? SourceOrderId, Guid? CustomerId,
    string CustomerReference, int PaymentTermNumber, int DeliveryTypeNumber, Guid? PriceListId, Guid? CurrencyId, decimal ExchangeRate,
    decimal DiscountPercent, decimal Discount2Percent, decimal Discount3Percent, decimal Discount4Percent,
    bool IsFlatRate, decimal FlatTotal, decimal FlatTotalForeign, bool IsDeleted);
public sealed record InvoiceOrderCriteria(string? CustomerReference, decimal? VolumeM3, int? CarrierType, string? EtsCity, string? EtaCity,
    string? LoadingCity, string? UnloadingCity);
public sealed record InvoiceDossier(Guid Id, long? Number, string Name2, Guid DepartmentId, Guid? BranchId, Guid? CustomerId,
    BusinessResponsibles Responsibles, bool IsLocked, DateOnly? ClosingDate, bool IsDeleted);
public sealed record InvoiceCustomer(Guid Id, int Number, string Name, Guid? AddressId, Guid? InvoiceAddressId, Guid? CurrencyId,
    int PaymentTermNumber, decimal DiscountPercent, int AccountProposalNumber, Guid? PriceListId, bool IsActive, bool IsBlocked, bool IsDeleted)
{ public bool IsInternal => AccountProposalNumber is 20 or 30; }
public sealed record InvoiceBankProfile(Guid Id, string Name, string Iban, string QrIban, string ReferenceCustomerId, int? EsrCustomerId,
    int? ReferenceGroupSize, Guid? CurrencyId, string CurrencyIsoCode, bool IsDeleted);      // ToString ohne Kontoangaben
public sealed record InvoiceCompanyProfile(string Name, string Street, string HouseNumber, string PostalCode, string City, string VatNumber,
    string QrIban, int? PostAccountNumber, string PaymentReferencePrefix, bool OmitCustomerInPaymentReference, string AdvertisementText,
    bool IsInvoiceValueDateEditable);
public sealed record RentPeriodLine(Guid OrderId, Guid? TaskId, Guid RentAccountLineId, Guid ItemId, decimal Quantity, decimal Period,
    DateOnly DateFrom, DateOnly DateTo, bool IsFinalInvoice, bool HasReturns);
```

### 6.2 Vorhandene Abfragen, die gebraucht werden (im Code nachgelesen)

| Modul | Abfrage | Wofür |
|---|---|---|
| Kunde | `GetCustomerOption(Id)`, `ListCustomerOptionsByIds(Ids)`, `SearchCustomerOptions` (Oberfläche) | Vorschlag (Rechnungsadresse, Währung, Zahlungskondition, Rabatt, Kontierungsvorschlag, Preisliste, gesperrt), Namen in Listen |
| Adresse | `GetAddressOption(Id)`, `ListAddressOptionsByIds(Ids)` mit Kontakten, `SearchAddressOptions` (Oberfläche); Auswahl der Länder | Adressblock, Sprache, E-Mail, Zahlteil |
| Artikel | `SearchItemOptions(…, Language)` (Oberfläche), `GetItemOption(Id, Language)`, `FindItemPrice(ItemId, Date, Quantity, PriceListId, …)` | Momentaufnahme (Art, Inlandkonto, Rabatt, Pauschalpreis, überschreibbar, Einheit), R-23 |
| Finanzen | `ListVatRatesOn(Date, OnlyWithRate)`, `GetVatRateOn(VatCodeId, Date)`, `GetExchangeRate(CurrencyId, Date)`, `ListCurrencyOptions` (mit `IsBaseCurrency`), `ListLedgerAccountOptions(DepartmentId, TypeNumber)`, `ListBankOptions` (ohne Kontoangaben) | 4.6, 4.7, 4.9, Auswahl «Bank» |
| Systemverwaltung | `ListDepartmentOptions(IncludeDeleted)`, `GetDepartment(Id)`, `ListUserOptions`, `ListUserOptionsByIds`, `ListUserContactsByIds`, `ListTypeValues` (Gruppen 1189, 1092, 1273, 1630, 1217), `GetCompanyPricingDefaults(DepartmentId)` | Bereich und Sparte mit Nummern, Sachbearbeiter, Texte der Typen, Standardpreisliste; Texte des Bereichs für Dokumente so, wie `IOfferDepartmentDirectory` der Offerte sie liest |
| Dokumente | `ListTemplateOptions`, `GetTemplateContent`, `GetEffectivePrintLayout(TemplateId?, DepartmentId?)` | 5.7 |
| Dossier | `GetDossierSummaries(Ids)` (Port), `SearchDossierOptions`, `GetDossierOption` (Oberfläche: Felder «Gutschrifts-Dossier», «Belastungs-Dossier», Dialog der Serie) | R-71, R-79, Vorschlag |
| Auftrag | `FindDossierIdsByOrderCriteria`, `MarkInvoiced`, `ResetInvoiced`, `MarkPositionsAsInvoiced` (`H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Application/Integration/OrderFollowUpOffers.cs:342-481`) | 5.1, R-73, R-75; Ergänzungen 6.4 |
| Shared | `IMailSender`, `IPdfRenderer`, `IBackgroundRunner`, `RichTextPlaceholders`, Rechenkern | 5.8, 5.10, 4.5 |

### 6.3 Was in gebauten Modulen fehlt (Vorarbeiten; Paket R7, soweit nicht anders vermerkt)

| Nr. | Wo | Was | Grund |
|---|---|---|---|
| VR-1 | Finanzen, `…Finance.Application/Banks/BankInvoiceQueries.cs` (neu) | `GetBankPaymentProfile(Guid BankId) : IQuery<BankPaymentProfileDto>` ohne Route, nur über `ISender` (Kontoangaben für Zahlteil und Druck); `GetInvoiceBank(Guid? CurrencyId) : IQuery<Guid?>`; an der Bank das Kennzeichen «Vorgabe für Rechnungen» (`IsInvoiceDefault`, höchstens eine je Währung) mit Feld in der Maske «Bank» | `ListBankOptions` trägt bewusst keine Kontoangaben (`BankOptionQueries.cs:14-25`); Reg. C-012 verlangt eine bezeichnete Bank |
| VR-2 | Systemverwaltung, `…SystemAdmin.Application/Companies/CompanyInvoiceQueries.cs` (neu) | `GetCompanyInvoiceProfile : IQuery<CompanyInvoiceProfileDto>` (nur Anmeldung): Name, Adresse, MwSt.-Nr., QR-IBAN, Postkonto-Nummer, Vorsatz der Referenz, «ohne Kundennummer», Werbetext, «Valutadatum mutierbar»; dazu `GetUserInvoiceFlags(Guid UserId) : IQuery<UserInvoiceFlagsDto>` (`CanEditInvoiceValueDate`, `User.cs:165`) | `GetCompany` verlangt das Recht der Maske «Firma» |
| VR-3 | Artikel | `ListItemOptionsByIds(IReadOnlyList<Guid> Ids, string? Language) : IQuery<IReadOnlyList<ItemOptionDto>>`, höchstens 200 Ids | V K-2: nie je Zeile |
| VR-4 | `Helios.Shared.Application/Business/DocumentOwnerTypes.cs`, `BusinessDocumentKind` | Konstante `Invoice = "invoice"` (der Typ `BusinessDocumentKind.Invoice = 35` besteht) | Ablage; nur der Koordinator ändert gemeinsame Typen |
| VR-5 | `Helios.Shared.Application/Abstractions/IMailSender.cs` | `MailMessage` um verdeckte Kopie erweitern (optional) | Kopie der Serienmails |
| VR-6 | Auftrag | Angebote 6.4 | Vorschlag und Rückwirkung |
| VR-7 | Dossier | 6.5 | Abschluss, Suche, Leiste «Rechnung» |
| VR-8 | Finanzen, Kunde | Löschsperren: Die Rechnung bietet `IsCurrencyUsed(Guid)`, `IsBankUsed(Guid)`, `IsVatCodeUsed(Guid)`, `IsCustomerUsed(Guid)` (nur Anmeldung, ohne Route); die Module fragen vor dem Löschen (V V-14, Reg. C-004) | definitive Rechnungen dürfen ihre Stammdaten nicht verlieren |

### 6.4 Angebote, die der Auftrag für die Rechnung noch braucht

Ort: `…Order.Application/Integration/OrderInvoicingOffers.cs` (neu, Paket R7); ohne Route, nur über
`ISender`, nur Anmeldung (V M-9), wiederholbar (V S-3), höchstens 200 Ids je Aufruf.

| Angebot | Inhalt |
|---|---|
| `ListBillableTasks(Guid DossierId, Guid? OrderId, Guid? ForInvoiceId) : IQuery<IReadOnlyList<BillableTaskDto>>` | Etappen nach R-10; mit `OrderId` nur dieser Auftrag und seine direkten Unteraufträge; die Untergrenzen nach R-11 als Parameter `BillingThresholds(SalesFrom, RentFrom)` |
| `ListBillablePositions(IReadOnlyList<Guid> TaskIds, Guid? ForInvoiceId, BillingThresholds Thresholds) : IQuery<IReadOnlyList<BillablePositionDto>>` | Positionen nach R-11 mit den Feldern von `BillablePosition`, dazu die bereits an `ForInvoiceId` hängenden |
| `GetOrderInvoicingHeaders(IReadOnlyList<Guid> OrderIds) : IQuery<IReadOnlyList<OrderInvoicingHeaderDto>>` | Felder von `InvoicingOrderHeader` |
| `SyncInvoicePositions(Guid InvoiceId, IReadOnlyList<Guid> ReservePositionIds, IReadOnlyList<Guid> ReleasePositionIds, int Status) : ICommand` | R-73 in einem Befehl: lehnt ab, wenn eine Position an einer anderen Rechnung hängt (Status ≥ 35 und anderer Bezug); gibt nur Positionen frei, die an `InvoiceId` hängen; Kopf des Auftrags nach R-73 |
| `ListDraftInvoiceReferences : IQuery<IReadOnlyList<Guid>>` | verschiedene Rechnungs-Ids der Positionen im Status 35 (5.10) |
| Änderung `MarkInvoiced` (`OrderFollowUpOffers.cs:342-402`) | lehnt Positionen ab, die an einer anderen Rechnung hängen (heute überschreibt es den Bezug) |
| Änderung `ResetInvoiced` (`:404-442`) | Kopf des Auftrags nach R-73 statt pauschal 30 |
| Änderung `MarkPositionsAsInvoiced` (`:444-481`) | zusätzlicher Parameter `Guid InvoiceId`; setzt den Bezug wie das Original (`SP/usp_INVOv2_MarkeOrderAsInvoiced.sql:65-75`); neue Form `MarkTasksAsInvoiced(IReadOnlyList<Guid> TaskIds, Guid InvoiceId)` für Positionen ohne Bezug |

Die Oberfläche des Auftrags zeigt den Status der Positionen bereits; eine Liste «Rechnungen des
Auftrags» ist neu und freiwillig (5.11).

### 6.5 Was das Dossier für die Rechnung noch braucht

| Was | Ort | Inhalt |
|---|---|---|
| Abschlussdatum (DE R-26) | Adapter `H/src/Helios.Api/Integration/Project/Business/DossierClosingFactsAdapter.cs` (ändern) | ruft zusätzlich `GetDossierInvoiceFacts(DossierId)` und füllt `LatestInvoiceDate`, `InvoicesKnown = true` (V 2.5 P-5 sieht das vor) |
| Suche nach Rechnungsnummer | Adapter `…/DossierRelatedSearchAdapter.cs` (ändern) | reicht `InvoiceNumberFrom/To` an `FindDossierIdsByInvoiceNumber` und schneidet mit dem Ergebnis des Auftrags (V 2.5 P-4) |
| Fähigkeit «Rechnungen» | `DossierIntegrationQueries.cs:61` (`Invoices: false`) | neuer kleiner Port des Dossiers `IDossierInvoiceLink { bool IsAvailable }` oder Einstellung; entscheidet der Koordinator, weil der Vertrag die Ports abschliessend nennt (V 2.5) |
| Leiste «Rechnung» der Oberfläche | `web/src/features/project/dossiers/invoices/` (neu, Paket R6) | «Neue Rechnung», Dialog «Rechnung öffnen», Dialog «Aufträge schliessen» nach 5.11; gesperrt nach DE R-24 |
| Löschsperre | `DeleteDossier` | Ein Dossier mit nicht gelöschten Rechnungen ist nicht löschbar (`GetDossierInvoiceFacts.InvoiceCount > 0`; neu, Annahme) |
| Schritt-Aktion «Rechnung öffnen» | Dossier, Checkliste | `ChecklistStepActionKind.OpenInvoice` besteht (DE 8.3); Sprung nach 5.11 |

Das Dossier bietet der Rechnung bereits alles Nötige (`GetDossierSummaries`, Auswahl); das Feld
`Dossier.IsTransferred` wird von der Serie nicht mehr gelesen (3.4).

---

## 7. Übernahme der Altdaten

### 7.1 Mengen (aus den Tabellenköpfen, `TBL/<Tabelle>.sql:2`)

| Alt-Tabelle | Zeilen | Grösse | Ziel | Befehl |
|---|---|---|---|---|
| `tblInvoice` | 262'455 | 483.91 MB | `invoices` | `invoices` |
| `tblInvoiceDetail` | 822'796 | 656.70 MB | `invoice_lines`, `invoice_vat_totals` | `invoice-lines` |
| `tblInvoiceItemPeriod` | 76'114 | 14.48 MB | `invoice_line_periods` | `invoice-line-periods` |
| `tblPostOrderTask` | 417'118 | 104.57 MB | nur als Zuordnung Rückmeldung → Etappe und Datum | gelesen von `invoice-lines` |
| `xst_AutoId` (Schlüssel `INVOICE_NO`) | 1 von 305 | – | `invoice_number_counters` | `invoice-number-counter` |
| `tblInvoiceCostCenter`, `tblInvoiceCreditCardDetails`, `tblInvoiceItemPeriod_Tmp` | 0, 0, 0 | – | – | nicht übernommen |

Wie viele Zeilen gelöscht, Entwurf oder definitiv sind und aus welchen Jahren sie stammen, ist ohne
Datenzugriff nicht bekannt; der Probelauf des Befehls `invoices` nennt es.

### 7.2 Vorschlag: alte Rechnungen als unveränderliche Belege

- Jede nicht gelöschte Rechnung im Status 40 oder 45 wird als unveränderlicher Beleg übernommen
  (`IsLegacy = true`): Kopf, Positionen, Perioden und alle Beträge **wie gespeichert**. Nichts wird
  neu gerechnet, weder bei der Übernahme noch später; der Server lehnt jede Änderung ab (R-70).
- Entwürfe (Status 35) werden übernommen und bleiben Entwürfe; beim ersten Speichern rechnet der
  Server sie nach 4.5 neu. Der Bericht nennt, bei wie vielen die Neuberechnung um mehr als 0.05 vom
  gespeicherten Gesamtbetrag abweicht.
- Übernommen werden alle Jahre (Annahme; Frage 4): Aufträge und Dossiers werden ohne Stichjahr
  übernommen, Umsatzauswertungen und das Adress-Cockpit lesen alle Rechnungen
  (`TBL/tblInvoice.sql:4`, Liste der lesenden Prozeduren), und die Datenmenge ist klein gegenüber den
  Texten der Offerte (Reg. C-044).
- Momentaufnahmen (3.6) übernommener Rechnungen bleiben leer. Ein Nachdruck liest die heutigen
  Stammdaten und trägt den Vermerk «Nachdruck aus übernommenen Daten». Das seinerzeit erzeugte PDF
  liegt im Altsystem am Auftrag (nach A07 3.7) und kommt mit der Übernahme der Dokumentablage, nicht
  mit diesem Paket.
- Stand der Übergabe: Status 45 → `LegacyAssumed` (das Altsystem führt kein Datum der Übergabe);
  sie werden nie erneut an Abacus geliefert.

### 7.3 Reihenfolge

Nach den Stammdaten (Bereiche, Benutzer, Adressen, Kunden, Artikel, Währungen, MwSt., Banken,
Buchungskonten) und nach `dossiers`, `orders`, `order-tasks`, `order-positions`:

1. `invoices` · 2. `invoice-lines` (liest `tblPostOrderTask` als Zuordnung; bildet danach je
   Rechnung die MwSt.-Summen) · 3. `invoice-line-periods` · 4. `invoice-number-counter` (Stand =
   das Grössere aus dem Zähler `INVOICE_NO` und der höchsten übernommenen Nummer) · 5. erneut
   `order-links` (trägt `OrderPosition.InvoiceId` nach, AE 7).

Jeder Befehl ist wiederholbar (Zuordnung über `LegacyId`; eine seit der Übernahme im Nachbau
geänderte Zeile wird nicht überschrieben) und kennt den Probelauf, wie die Befehle des Auftrags
(`H/tools/Helios.LegacyImport/OrderImportSupport.cs`).

### 7.4 Zuordnung und Umsetzungen

| Alt | Neu | Regel |
|---|---|---|
| `intInvoiceID`, `intInvoiceDID`, `intInvoiceItemPeriodID` | `LegacyId` | Schlüssel der Wiederholung |
| `intInvoiceNo` | `Number` | 0 → leer. Doppelte Nummern bleiben erhalten und stehen im Bericht (der eindeutige Index gilt nur für nicht übernommene Rechnungen) |
| `intStatus` | `Status` | 35, 40, 45 unverändert; andere Werte: mit Nummer 45, ohne 35, im Bericht |
| `intPaymentType` | `Kind` | 1 → Rechnung, sonst Gutschrift |
| `intProjectID`, `intTargetProjectID` | `DossierId`, `TargetDossierId` | über `Dossier.LegacyId`; fehlt das Dossier, bleibt der Verweis leer (nur bei übernommenen Rechnungen zulässig) und steht im Bericht |
| `intCustomerID`, `intSesamID` | `CustomerId` | über `LegacyId`; die alte Debitorennummer steht im Bericht, wenn sie von der Kundennummer abweicht |
| `intInvoiceAddrID`, `intInvoiceAddrDID`, `intInvoiceUserID`, `intCurrencyID`, `intVATID`, `intBankID`, `intCompDepID`, `intCompDepBraID` | Ids | je über `LegacyId` des Zielmoduls; 0 → leer |
| `dtmInvoiceDate`, `dtmValueDate`, `dtmPeriodEndDate` | Daten | 01.01.1900 → leer; fehlt das Rechnungsdatum, das Erstelldatum |
| `intConversionRate` | `ExchangeRate` | ≤ 0 oder leer → 1 |
| `IsISR`, `strISRNumber` | `PaymentSlipKind`, `PaymentReference`, `PaymentReferenceType` | Referenz = Stellen zwischen `>` und `+`; Art `Qrr` bei 27 Ziffern und `IsISR = 2`, sonst `None` |
| Beträge des Kopfs und der Positionen | gleichnamige Felder | unverändert; `RoundingDifference` mit umgekehrtem Vorzeichen (R-36) |
| `strHeader`, `strFooter`, `strTextBlock` | formatierter Text | RTF → formatierter Text nach `docs/druck/formatierte-texte.md`; Bericht nennt Verluste |
| `strAddressText`, `strDummyItemDesc` | reiner Text | RTF bzw. CDATA-Hülle entfernen (nach A15 10) |
| `intItemID` | `ItemId`, `ItemNumber`, `ItemName`, `Kind`, Kennzeichen | Momentaufnahme aus dem heutigen Artikel; fehlt er, bleibt `ItemId` leer, Name = alter Text oder «Artikel <alte Nummer>», Art «Übrige» |
| `intOrderID`, `intOrderDID` | `OrderId`, `OrderPositionId` | über `LegacyId`; fehlende Position: Verweis leer, im Bericht |
| `intPostOrderTaskID` | `OrderTaskId`, `ServiceDate` | über `tblPostOrderTask.intOrderTaskID` → `OrderTask.LegacyId`; Stichtag = Datum der Rückmeldung, wenn nicht 01.01.1900 |
| `strAccountNo` | `LedgerAccountNumber`, `LedgerAccountId`, `IsAdvance` | Nummer unverändert; Id, wenn die Nummer bei Kontoart 1 eindeutig ist; `IsAdvance` nach R-50 |
| `decTax` | `VatRatePercent` | unverändert |
| – | `Origin` | Auftragsposition, wenn `intOrderDID ≠ 0`; Mietkonto, wenn Perioden bestehen; sonst von Hand |
| – | `Sequence` | nach `intInvoiceDID` je Rechnung |
| – | `invoice_vat_totals` | je Rechnung, Code und Satz: Basis = Σ (Netto − Rabatte 1 bis 4), MwSt. = Σ MwSt. der Zeilen, wie gespeichert |
| `IsInvoiceSeries` | `IsSeries` | ohne Lauf (`SeriesRunId` leer) |
| `intRentAccountDID`, `intPeriod` | `LegacyRentAccountLineId`, `Period` | unverändert; die Id folgt mit dem Mietkonto |
| Audit-Spalten | Audit | wie Auftrag (`LegacyStamp`) |

Pflichtfelder der Abschnitte 3.1 und 3.2 gelten für neue Rechnungen; übernommene dürfen leere
Verweise tragen (Spalten in der Datenbank sind dafür leer zulässig, die Regeln prüft der Befehl).

### 7.5 Nicht übernommen

| Was | Grund |
|---|---|
| Zeilen mit `dbStatus = 'D'` | gelöscht; der Bericht nennt gelöschte Rechnungen mit Nummer (definitive Rechnung gelöscht, F-10) |
| `tblInvoiceCostCenter`, `tblInvoiceCreditCardDetails`, `tblInvoiceItemPeriod_Tmp` | leer bzw. Zwischentabelle |
| `IsCashInvoice`, `dtmPrintedDate`, `IsExport`, `dtmSesamTransferDate`, `intAlternateCompanyID`, `intTargetCompDepID`, `intTargetCompDepBraID`, `decKm`, `decRate`, Bereich und Sparte der Position | ohne Wirkung oder ohne Maske (9.1); der Bericht zählt je Spalte die Zeilen mit einem Wert ≠ 0 bzw. nicht leer |
| `tblPostOrderTask*` als eigene Daten | gehört zur Rückmeldung |
| Zeilen der Zwischendatenbank der Buchhaltung | liegen bei Abacus |

### 7.6 Prüfungen im Bericht des Laufs

Anzahl je Status und Jahr; Rechnungen im Status 45 ohne Nummer; doppelte Nummern; Rechnungen ohne
Dossier, Kunde, Währung oder Bank; Positionen mit Auftragsbezug, deren Auftragsposition fehlt;
Rechnungen, bei denen die Summe der Zeilen-Gesamtbeträge minus Rundung nicht dem Gesamtbetrag des
Kopfs entspricht (Abweichung über 0.05); Positionen ohne MwSt.-Code oder mit Satz 0 bei einem Code,
der am Stichtag einen Satz hatte (Reg. C-011); Entwürfe älter als ein Jahr. Der Bericht nennt Zeilen
nur mit alten Schlüsseln, ohne Namen.

---

## 8. Baupakete

Acht Pakete, die gleichzeitig gebaut werden können. Jedes Paket legt Dateien nur in seinen Ordnern
an. Gemeinsame Dateien führt der Koordinator zusammen (8.7). Wer etwas aus einem anderen Paket
braucht, programmiert gegen die Signaturen dieses Entwurfs.

### 8.1 Übersicht

| Paket | Aufgabe | Ordner (nur diese) |
|---|---|---|
| **R1 Kern** | Aggregat, Unterzeilen, Serie (Entitäten), Statusregeln, reine Funktionen (4.18), Einstellungen, Rechte, Persistenz, Nummernzähler, Transaktion des Abschliessens | `…Invoice.Domain/**`; `…Invoice.Infrastructure/Persistence/**`; `…Invoice.Application/Common/*.cs` (ohne `Ports/`); `tests/Helios.Modules.Invoice.Tests/Domain/**`, `…/Persistence/**` |
| **R2 Einzelrechnung** | Ports mit Ersatz-Umsetzungen, Vorschlag, Rechnen, Speichern, Abschliessen, Gutschrift, Löschen, «Aufträge schliessen», Suche, Angebote an andere Module, Abgleich, Controller | `…Invoice.Application/Common/Ports/**`; `…Invoice.Application/Invoices/**`; `…Invoice.Api/InvoicesController.cs`; `tests/Helios.Modules.Invoice.Tests/Invoices/**` |
| **R3 Zahlteil** | Druckbaustein `PrintPaymentSlip` mit QR-Code, Empfangsschein und Zahlteil | `H/src/Helios.Shared/Helios.Shared.Application/Printing/PrintPaymentSlip.cs` (neu); `H/src/Helios.Shared/Helios.Shared.Printing/PaymentSlip/**` (neu); als einzige bestehende Dateien `PrintDocumentBuilder.cs` und `PrintDocumentChecker.cs` desselben Projekts; `tests/Helios.Shared.Printing.Tests/PaymentSlip/**` |
| **R4 Druck und Mail** | `InvoicePrintComposer`, PDF, Ablage, Mailvorschlag und Versand, Dialoge der Oberfläche | `…Invoice.Application/Printing/**`; `…Invoice.Application/Mailing/**`; `…Invoice.Api/InvoicePrintController.cs`; `web/src/features/invoice/invoices/print/**`, `…/mail/**`; `tests/Helios.Modules.Invoice.Tests/Printing/**`, `…/Mailing/**` |
| **R5 Serienfakturierung** | Vorschlag, Lauf, Abschliessen, Sammeldruck, Sammelmail, Maske | `…Invoice.Application/Series/**`; `…Invoice.Api/InvoiceSeriesController.cs`; `web/src/features/invoice/series/**`; `tests/Helios.Modules.Invoice.Tests/Series/**` |
| **R6 Oberfläche «Rechnung»** | Maske nach 2.1, Dialoge, Leiste «Rechnung» des Dossiers | `web/src/features/invoice/invoices/**` (ohne `print/`, `mail/`); `web/src/features/project/dossiers/invoices/**` |
| **R7 Verbund** | Angebote in Auftrag, Finanzen, Systemverwaltung, Artikel (6.3, 6.4); Adapter aller Ports; Erweiterung der zwei Adapter des Dossiers (6.5) | `H/src/Helios.Api/Integration/Invoice/**`; `…Order.Application/Integration/OrderInvoicingOffers.cs` und Abschnitt «Rechnung» in `OrderFollowUpOffers.cs`; `…Finance.Application/Banks/BankInvoiceQueries.cs` samt Kennzeichen an der Bank (Domäne, Konfiguration, Maske «Bank»: Dateien im Bericht nennen); `…SystemAdmin.Application/Companies/CompanyInvoiceQueries.cs`; `…Item.Application/Items/ItemBatchQueries.cs`; `H/src/Helios.Api/Integration/Project/Business/DossierClosingFactsAdapter.cs`, `DossierRelatedSearchAdapter.cs`; `tests/Helios.Api.Tests/Integration/Invoice/**`; `tests/Helios.Modules.Order.Tests/Invoicing/**` |
| **R8 Übernahme und Buchhaltung** | Befehle der Übernahme (7); Bereitstellung für Abacus (4.13) | `H/tools/Helios.LegacyImport/Invoice*.cs`; `…Invoice.Application/Ledger/**`; `…Invoice.Api/InvoiceLedgerController.cs`; `tests/Helios.Modules.Invoice.Tests/Ledger/**`, `…/Import/**` |

`…Invoice.` steht für `H/src/Modules/Helios.Modules.Invoice/Helios.Modules.Invoice.`.

### 8.2 Reihenfolge und erster nutzbarer Stand

- Alle acht Pakete beginnen gleichzeitig. R1 legt als Erstes die Typen aus 8.3 an (Ids,
  Aufzählungen, Aggregat mit Signaturen, Schnittstellen der Repositories, Einstellungen); R2, R4,
  R5 und R8 übersetzen ab dann. R3 hängt von keinem Paket ab. R7 übersetzt seine Adapter, sobald die
  Ports von R2 stehen.
- Erster nutzbarer Stand: R1 + R2 + R6 + R7: Rechnung aus dem Dossier und ohne Auftrag erfassen,
  rechnen, speichern, abschliessen mit Nummer, Rückwirkung auf den Auftrag, Gutschrift, Suche.
- Mit R3 + R4: Druck mit Zahlteil, Mail, Ablage. Mit R8: Altdaten und Bereitstellung für Abacus.
- R5 ist gebaut, aber erst mit dem Mietkonto benutzbar (`capabilities.rentAccount`); bis dahin zeigt
  die Maske «Serienfakturierung» den Hinweis und die Suche nach übernommenen Serienrechnungen.

### 8.3 Signaturen von R1 (Domäne, Namensraum `Helios.Modules.Invoice.Domain.…`)

```csharp
// Invoices/InvoiceIds.cs, InvoiceValues.cs
public readonly record struct InvoiceDocumentId(Guid Value) : IGuidStronglyTypedId<InvoiceDocumentId>;   // ebenso InvoiceLineId, InvoiceLinePeriodId
public enum InvoiceKind { Invoice = 1, CreditNote = 2 }
public enum PaymentSlipKind { None = 0, LegacyEsr = 1, Qr = 2 }
public enum PaymentReferenceType { None = 0, Qrr = 1, Scor = 2 }
public enum LedgerExportState { NotRequired = 0, Pending = 1, Exported = 2, Failed = 3, LegacyAssumed = 9 }
public enum InvoiceLineOrigin { Manual = 0, OrderPosition = 1, Feedback = 2, RentAccount = 3, Copy = 4 }
public static class InvoiceStatus { public const int Draft = 35, LegacyClosed = 40, Final = 45; }

// Invoices/InvoiceDocument.cs – Felder nach 3.1; Zeilen nach 3.2 als InvoiceLine
public sealed class InvoiceDocument : AuditableEntity<InvoiceDocumentId>
{
    public static InvoiceDocument CreateDraft(InvoiceDocumentId id, InvoiceHeaderData header);
    /// Ersetzt Kopf, Zeilen, Perioden, Abzüge und Beträge eines Entwurfs; DomainException bei Status ≠ 35.
    public void ReplaceDraft(InvoiceHeaderData header, IReadOnlyList<InvoiceLineData> lines,
        IReadOnlyList<InvoiceAdvanceDeductionData> deductions, InvoiceAmountsResult amounts);
    public IReadOnlyList<Guid> ReservedOrderPositionIds { get; }      // Zeilen mit OrderPositionId, ausser Origin = Copy (R-73, R-76)
    public void Finalize(long number, DateOnly invoiceDate, PaymentReferenceType referenceType, string paymentReference,
        InvoiceDebtorSnapshot debtor, InvoicePaymentSnapshot payment, InvoiceAmountsResult amounts,
        Guid userId, DateTimeOffset at, bool queueLedgerExport);
    public void ConfirmLedgerExport(DateTimeOffset at, string externalReference);
    public void FailLedgerExport(string message);
    public void RequeueLedgerExport();
    public void MarkDeleted();                                         // nur Status 35
    public static InvoiceDocument ImportLegacy(InvoiceLegacyData data);   // Übernahme: ohne Regeln, ohne Rechnen
}
public sealed record InvoiceHeaderData { /* alle änderbaren Felder aus 3.1 */ }
public sealed record InvoiceLineData { /* alle Felder aus 3.2 ohne Beträge, dazu IReadOnlyList<InvoiceLinePeriodData> Periods */ }
public sealed record InvoiceAdvanceDeductionData(Guid AdvanceInvoiceId, decimal Amount, decimal AmountForeign);
public sealed record InvoiceDebtorSnapshot { /* 3.6 */ }   public sealed record InvoicePaymentSnapshot { /* 3.6 */ }

// Invoices/IInvoiceRepositories.cs
public interface IInvoiceRepository : IRepository<InvoiceDocument, InvoiceDocumentId>
{
    Task<InvoiceDocument?> GetWithLinesAsync(InvoiceDocumentId id, CancellationToken ct = default);
    Task<IReadOnlyList<InvoiceDocument>> ListDraftsAsync(CancellationToken ct = default);                 // Abgleich
    Task<IReadOnlyList<InvoiceDocument>> ListFinalizedSinceAsync(DateTimeOffset since, CancellationToken ct = default);
}
public interface IInvoiceReadStore   // Lesesicht für Listen; liefert Zeilen-Datensätze der Anwendungsschicht (8.4)
{
    Task<PagedResult<InvoiceListRow>> SearchAsync(InvoiceSearchFilter filter, int page, int pageSize, CancellationToken ct);
    Task<IReadOnlyList<InvoiceSummaryRow>> ListByDossierAsync(Guid dossierId, CancellationToken ct);
    Task<IReadOnlyList<InvoiceSummaryRow>> ListByOrderAsync(Guid orderId, CancellationToken ct);
    Task<IReadOnlyList<InvoiceSummaryRow>> ListByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
    Task<DossierInvoiceFactsRow> GetDossierFactsAsync(Guid dossierId, CancellationToken ct);
    Task<IReadOnlyList<Guid>> FindDossierIdsByNumberAsync(long? from, long? to, int limit, CancellationToken ct);
    Task<IReadOnlyList<AdvanceInvoiceRow>> ListAdvanceInvoicesAsync(Guid dossierId, Guid customerId, Guid? exceptInvoiceId, CancellationToken ct);
    Task<bool> IsReferencedAsync(InvoiceReferenceKind kind, Guid id, CancellationToken ct);   // Currency, Bank, VatCode, Customer
    Task<PagedResult<LedgerExportRow>> ListLedgerExportsAsync(LedgerExportState? state, int page, int pageSize, CancellationToken ct);
}
public interface IInvoiceNumberAllocator { Task<long> NextAsync(CancellationToken ct = default); }      // nur innerhalb IInvoiceFinalizeTransaction
public interface IInvoiceFinalizeTransaction
{   /// Öffnet eine Transaktion auf dem Kontext der Rechnung, führt work aus, speichert und schliesst ab; bei Fehler alles zurück.
    Task<Result<T>> ExecuteAsync<T>(Func<CancellationToken, Task<Result<T>>> work, CancellationToken ct);
}

// Series/InvoiceSeriesRun.cs – Felder nach 3.4
public sealed class InvoiceSeriesRun : AuditableEntity<InvoiceSeriesRunId>
{
    public static InvoiceSeriesRun Create(InvoiceSeriesRunId id, Guid dossierId, DateOnly periodEndDate, Guid vatCodeId, Guid responsibleUserId);
    public void SetItem(Guid orderId, Guid? invoiceId, InvoiceSeriesItemState state, string message);
    public void RefreshState(IReadOnlyCollection<Guid> draftInvoiceIds);   // Finalized, wenn keine seiner Rechnungen mehr Entwurf ist
}
public interface IInvoiceSeriesRunRepository : IRepository<InvoiceSeriesRun, InvoiceSeriesRunId>
{   Task<InvoiceSeriesRun?> FindOpenAsync(Guid dossierId, DateOnly periodEndDate, CancellationToken ct = default); }

// Calculation/InvoiceAmounts.cs (4.5, 4.18)
public sealed record InvoiceAmountsInput(decimal DiscountPercent, decimal Discount2Percent, decimal Discount3Percent, decimal Discount4Percent,
    decimal ExchangeRate, bool RoundTotalsToFiveCentimes, decimal AdvanceAmount, decimal AdvanceAmountForeign,
    IReadOnlyList<InvoiceAmountsLine> Lines);
public sealed record InvoiceAmountsLine(Guid Key, PriceLineKind Kind, decimal Quantity, decimal Factor, decimal UnitPrice, decimal UnitPriceForeign,
    decimal DiscountPercent, bool IsDiscountAllowed, bool IsFlatPrice, Guid? VatCodeId, decimal? VatRatePercent);
public sealed record InvoiceLineAmounts(Guid Key, decimal EffectiveDiscountPercent, PriceAmounts Home, PriceAmounts Foreign,
    decimal VatAmount, decimal VatAmountForeign, decimal GrossAmount, decimal GrossAmountForeign);
public sealed record InvoiceVatGroup(Guid? VatCodeId, decimal? RatePercent, decimal BaseAmount, decimal VatAmount,
    decimal BaseAmountForeign, decimal VatAmountForeign);
public sealed record InvoiceAmountsResult(IReadOnlyList<InvoiceLineAmounts> Lines, IReadOnlyList<InvoiceVatGroup> VatGroups,
    decimal NetAmount, decimal DiscountAmount, decimal VatAmount, decimal GrossAmount, decimal RoundingDifference, decimal PayableAmount,
    decimal NetAmountForeign, decimal DiscountAmountForeign, decimal VatAmountForeign, decimal GrossAmountForeign, decimal PayableAmountForeign,
    int LinesWithoutVatCode, int GroupsWithoutRate);
public static class InvoiceAmounts { public static InvoiceAmountsResult Calculate(InvoiceAmountsInput input, PricingOptions options); }

// Calculation/PaymentSlipData.cs – Eingabe für QrBillPayload; R4 bildet daraus den Druckbaustein PrintPaymentSlip (8.5)
public sealed record PaymentSlipParty(string Name, string Street, string HouseNumber, string PostalCode, string City, string CountryIsoCode);
public sealed record PaymentSlipData(string Account, PaymentSlipParty Creditor, PaymentSlipParty Debtor, decimal Amount, string CurrencyIsoCode,
    PaymentReferenceType ReferenceType, string Reference, string Message);

// …Invoice.Application/Common/InvoicePermissions.cs, InvoiceSettings.cs, InvoiceErrors.cs (R1)
public static class InvoicePermissions { public const string View = "invoice.invoices.view", Edit = "invoice.invoices.edit",
    Delete = "invoice.invoices.delete", SeriesView = "invoice.series.view", SeriesEdit = "invoice.series.edit"; }
```

Persistenz (R1): Tabellen nach Abschnitt 3 in snake_case, Konfigurationsklassen je Entität
(`InvoiceDbContext` findet sie selbst), Versionsmarke und Mandant wie in den gebauten Modulen;
`InvoiceNumberAllocator` nach dem Muster `DossierNumberAllocator`, aber ohne eigene Verbindung
(dieselbe Transaktion). R1 nennt im Bericht die Tabellen, Indizes und die Zeilen für
`DependencyInjection.cs`; die Migration erzeugt der Koordinator.

### 8.4 Signaturen von R2, R4, R5, R8 (Anwendung und Routen)

Routen unter `api/v1/invoice/…`. Rechte nach 3.8. «ohne» = nur über `ISender`.

| Paket | Name und Signatur | Recht | Route |
|---|---|---|---|
| R2 | `GetInvoiceCapabilities : IQuery<InvoiceCapabilitiesDto>` mit `InvoiceCapabilitiesDto(bool Orders, bool Dossiers, bool Feedback, bool RentAccount, bool Templates, bool Archive, bool Mail, bool LedgerExport, bool CanEditValueDate = false)` (R-77; nachgeführt 26.11.2026) | Anmeldung | `GET invoices/capabilities` |
| R2 | `SearchInvoices(InvoiceSearchCriteria Criteria, int Page, int PageSize) : IQuery<PagedResult<InvoiceListItemDto>>` | `…view` | `GET invoices` |
| R2 | `GetInvoice(Guid Id) : IQuery<InvoiceDto>` | `…view` | `GET invoices/{id}` |
| R2 | `GetInvoiceProposal(Guid DossierId, Guid? OrderId) : IQuery<InvoiceDto>` | `…edit` | `GET invoices/proposal?dossierId=&orderId=` |
| R2 | `GetInvoiceProposalWithoutOrder(Guid DepartmentId, Guid BranchId, Guid CustomerId, InvoiceKind Kind, DateOnly? ValueDate) : IQuery<InvoiceDto>` | `…edit` | `POST invoices/proposal-without-order` |
| R2 | `GetCreditNoteProposal(Guid SourceInvoiceId) : IQuery<InvoiceDto>` | `…edit` | `GET invoices/{id}/credit-note-proposal` |
| R2 | `ListBillableTasksForInvoice(Guid DossierId, Guid? OrderId, Guid? InvoiceId) : IQuery<IReadOnlyList<InvoiceTaskDto>>` | `…view` | `GET invoices/billable-tasks` |
| R2 | `GetBillableLines(BillableLinesRequest Request) : IQuery<BillableLinesDto>` (Etappen, Kopfangaben für Preis, Währung, MwSt., Sprache; liefert Positionen und die Rabattstufen des Auftrags) | `…edit` | `POST invoices/billable-lines` |
| R2 | `CalculateInvoice(InvoiceCalculationInput Input) : IQuery<InvoiceCalculationDto>` | `…view` | `POST invoices/calculate` |
| R2 | `SaveInvoiceDraft(Guid? Id, uint? ExpectedVersion, InvoiceHeaderInput Header, IReadOnlyList<InvoiceLineInput> Lines, IReadOnlyList<InvoiceAdvanceInput> Advances) : ICommand<InvoiceSavedDto>` mit `InvoiceSavedDto(Guid Id, uint Version)` | `…edit` | `POST invoices`, `PUT invoices/{id}` |
| R2 | `FinalizeInvoice(Guid Id, uint ExpectedVersion) : ICommand<InvoiceFinalizedDto>` mit `InvoiceFinalizedDto(Guid Id, long Number, uint Version, IReadOnlyList<string> Warnings)` | `…edit` | `POST invoices/{id}/finalize` |
| R2 | `DeleteInvoice(Guid Id, uint ExpectedVersion) : ICommand` | `…delete` | `DELETE invoices/{id}?version=` |
| R2 | `CloseTasksWithoutInvoice(Guid InvoiceId, IReadOnlyList<Guid> TaskIds) : ICommand` | `…edit` | `POST invoices/{id}/close-tasks` |
| R2 | `ListAdvanceInvoices(Guid DossierId, Guid CustomerId, Guid? ExceptInvoiceId) : IQuery<IReadOnlyList<AdvanceInvoiceDto>>` | `…view` | `GET invoices/advances` |
| R2 | `ListInvoicesOfDossier(Guid DossierId)`, `ListInvoicesOfOrder(Guid OrderId)`, `GetInvoiceSummaries(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<InvoiceSummaryDto>>` | Anmeldung | `GET invoices/by-dossier/{id}`, `GET invoices/by-order/{id}`, `POST invoices/summaries` |
| R2 | `GetDossierInvoiceFacts(Guid DossierId) : IQuery<DossierInvoiceFactsDto>` mit `DossierInvoiceFactsDto(int InvoiceCount, int DraftCount, DateOnly? LatestInvoiceDate)` | Anmeldung | ohne |
| R2 | `FindDossierIdsByInvoiceNumber(long? NumberFrom, long? NumberTo, int Limit) : IQuery<IReadOnlyList<Guid>>` | Anmeldung | ohne |
| R2 | `IsCurrencyUsed(Guid)`, `IsBankUsed(Guid)`, `IsVatCodeUsed(Guid)`, `IsCustomerUsed(Guid) : IQuery<bool>` | Anmeldung | ohne |
| R2 | `ReconcileInvoiceLinks : ICommand<ReconcileInvoiceLinksResult>`; Hintergrunddienst `InvoiceReconcileWorker` | `system.administrator` | `POST invoices/reconcile` |
| R2 | `IInvoiceAccessGuard.EnsureEditableAsync(InvoiceDocument, ct) : Task<Result>`, `.ReadLocksAsync(…) : Task<IReadOnlyList<InvoiceLockDto>>`; `IInvoiceDraftWriter.SaveAsync(…)`, `IInvoiceFinalizer.FinalizeAsync(Guid id, uint? expectedVersion, ct)` (von R5 benutzt) | – | – |
| R4 | `ListInvoicePrintTemplates(Guid InvoiceId) : IQuery<InvoicePrintTemplatesDto>` | `…view` | `GET invoices/{id}/print-templates` |
| R4 | `GetInvoicePdf(Guid Id, Guid? TemplateId, bool AsCopy) : IQuery<InvoicePdf>` mit `InvoicePdf(byte[] Content, string FileName, int PageCount, IReadOnlyList<string> Warnings)`; `IInvoicePdfBuilder.BuildAsync(Guid id, Guid? templateId, bool asCopy, ct)`, `.BuildManyAsync(IReadOnlyList<Guid> ids, bool asCopy, ct)` (von R2 Schritt 5 und R5 benutzt) | `…view` | `GET invoices/{id}/pdf` |
| R4 | `GetInvoiceMailProposal(Guid Id, Guid? TemplateId) : IQuery<InvoiceMailProposalDto>`; `SendInvoiceMail(Guid Id, Guid? TemplateId, IReadOnlyList<string> To, string Subject, string Body) : ICommand<InvoiceMailSentDto>`; `IInvoiceMailer.SendAsync(…)` (von R5 benutzt) | `…edit` | `GET invoices/{id}/mail-proposal`, `POST invoices/{id}/mail` |
| R5 | `GetSeriesCapabilities`, `GetSeriesProposal(Guid DossierId, DateOnly PeriodEndDate, Guid VatCodeId, Guid? ResponsibleUserId) : IQuery<SeriesProposalDto>` | `invoice.series.edit` | `GET series/proposal` |
| R5 | `SaveSeriesRun(Guid? RunId, uint? ExpectedVersion, Guid DossierId, DateOnly PeriodEndDate, Guid VatCodeId, Guid? ResponsibleUserId, IReadOnlyList<SeriesInvoiceInput> Invoices) : ICommand<SeriesRunResultDto>` (Sachbearbeiter leer = angemeldeter Benutzer) | `…series.edit` und `invoice.invoices.edit` | `POST series`, `PUT series/{id}` |
| R5 | `FinalizeSeriesRun(Guid RunId, uint? ExpectedVersion) : ICommand<SeriesRunResultDto>` mit `SeriesRunResultDto(Guid RunId, uint Version, int State, IReadOnlyList<SeriesItemResultDto> Items)` | `…series.edit` und `invoice.invoices.edit` | `POST series/{id}/finalize` |
| R5 | `SearchSeriesRuns(SeriesSearchCriteria, int Page, int PageSize)`, `GetSeriesRun(Guid Id)` | `…series.view` | `GET series`, `GET series/{id}` |
| R5 | `GetSeriesProposalPdf(…)` | `…series.edit` | `GET series/proposal/pdf` |
| R5 | `GetSeriesPdf(Guid RunId, SeriesPrintKind Kind, SeriesPrintSort Sort, int Part = 1, string? Stamp = null) : IQuery<SeriesPdfPart>` mit `SeriesPdfPart(InvoicePdf Pdf, int Part, int PartCount, int InvoiceCount, string Stamp, IReadOnlyList<Guid> InvoiceIds)`: Teile zu höchstens 200 Rechnungen; ein abweichender `Stamp` ergibt 409 `invoice.series.print_changed` (nachgeführt 26.11.2026) | `…series.view` und `invoice.invoices.view` | `GET series/{id}/pdf?kind=&sort=&part=&stamp=` (Kopfzeilen `X-Helios-Part`, `X-Helios-Part-Count`, `X-Helios-Invoice-Count`, `X-Helios-Print-Stamp`) |
| R5 | `RecordSeriesPrinted(Guid RunId, SeriesPrintKind Kind, SeriesPrintSort Sort, int Part, IReadOnlyList<Guid>? InvoiceIds) : ICommand<int>`: Journal «gedruckt» genau der Rechnungen des PDF (nachgeführt 26.11.2026) | `…series.view` und `invoice.invoices.view` | ohne (Controller nach dem PDF) |
| R5 | `SendSeriesMails(Guid RunId, bool Force) : ICommand<SeriesMailResultDto>` | `…series.edit` und `invoice.invoices.edit` | `POST series/{id}/mail` |
| R5 | `CalculateSeriesInvoice(Guid DossierId, DateOnly PeriodEndDate, Guid VatCodeId, Guid? ResponsibleUserId, SeriesInvoiceInput Invoice) : IQuery<SeriesInvoiceDto>` (zusätzlich gebaut) | `…series.edit` | `POST series/calculate` |
| R8 | `ListLedgerExports(LedgerExportState? State, int Page, int PageSize) : IQuery<PagedResult<LedgerExportDto>>` | `system.administrator` | `GET ledger/exports` |
| R8 | `GetInvoiceLedgerRecord(Guid InvoiceId) : IQuery<InvoiceLedgerRecordDto>` | Anmeldung | ohne |
| R8 | `ConfirmLedgerExport(Guid InvoiceId, string ExternalReference) : ICommand`, `FailLedgerExport(Guid InvoiceId, string Message) : ICommand` | Anmeldung | ohne |
| R8 | `RequeueLedgerExport(Guid InvoiceId) : ICommand` | `system.administrator` | `POST ledger/exports/{invoiceId}/requeue` |

Rechte der Serie (nachgeführt 26.11.2026, Befund ablauf/B8): Speichern und Abschliessen eines Laufs laufen über die
Dienste der Rechnung und verlangen deshalb zusätzlich `invoice.invoices.edit`, die Sammelmail ebenso;
Sammeldruck und Druckvermerk verlangen `invoice.invoices.view`, wie Mail und Druck einer einzelnen Rechnung.
Geprüft wird vor dem Anlegen oder Ändern des Laufs; fehlt das Recht, kommt eine klare Meldung
(`ForbiddenError`), und die Maske sperrt die Schaltflächen mit Hinweis. Annahme: Rollen mit
`invoice.series.edit` erhalten `invoice.invoices.edit` und `.view`, Rollen mit `invoice.series.view`
erhalten `invoice.invoices.view`.

```csharp
// R8 – …Invoice.Application/Ledger/InvoiceLedgerDtos.cs. Beträge positiv; Vorzeichen der Gutschrift setzt die Schnittstelle.
public sealed record InvoiceLedgerRecordDto(Guid InvoiceId, long Number, InvoiceKind Kind, DateOnly InvoiceDate, DateOnly? ValueDate,
    int CustomerNumber, int CustomerAddressNumber, int InvoiceAddressNumber, int InvoiceContactNumber, int AccountProposalNumber, string CustomerName,
    long DossierNumber, long? TargetDossierNumber, int DepartmentNumber, int? BranchNumber, int PaymentTermNumber,
    string CurrencyIsoCode, bool IsBaseCurrency, decimal ExchangeRate, decimal GrossAmount, decimal GrossAmountForeign,
    decimal RoundingDifference, decimal AdvanceAmount, PaymentReferenceType ReferenceType, string PaymentReference,
    Guid CreatedByUserId, DateTimeOffset FinalizedAt, IReadOnlyList<InvoiceLedgerLineDto> Lines);
public sealed record InvoiceLedgerLineDto(int PositionNumber, string AccountNumber, int CostCenter, long Project,
    decimal GrossAmount, decimal GrossAmountForeign, decimal VatAmount, decimal VatAmountForeign, string VatKey, decimal VatRatePercent,
    DateOnly ServiceDate, string Text, bool IsAdvance, bool IsRounding);
```

`InvoiceDto` (R2) trägt Kopf, Zeilen (mit Beträgen), MwSt.-Gruppen, Summen, Etappenliste,
Sperrgründe, Anzeigenamen (Kunde, Dossier-Nummern, Sachbearbeiter; gebündelt nach V K-2), `Version`
und `IsProposal`; `InvoiceHeaderInput` und `InvoiceLineInput` tragen die änderbaren Felder aus 3.1
und 3.2 ohne Beträge. Die Feldnamen folgen den Tabellen in Abschnitt 3.

### 8.5 Signatur zwischen R3 und R4 (Druckbaustein)

```csharp
// H/src/Helios.Shared/Helios.Shared.Application/Printing/PrintPaymentSlip.cs  (R3)
public sealed record PrintPaymentParty(string Name, string Street, string HouseNumber, string PostalCode, string City, string CountryIsoCode);
/// Schweizer QR-Zahlteil mit Empfangsschein. Steht als letzter Block des Dokuments; der Renderer setzt ihn an den Fuss der
/// letzten Seite (105 mm hoch, ganze Blattbreite, ohne Seitenränder) und beginnt dafür nötigenfalls eine neue Seite.
/// ReferenceType: "QRR", "SCOR" oder "NON". Reference ohne Leerzeichen; ReferenceDisplay so, wie sie gedruckt wird.
public sealed record PrintPaymentSlip(string Account, PrintPaymentParty Creditor, PrintPaymentParty? Debtor, decimal? Amount,
    string CurrencyIsoCode, string ReferenceType, string Reference, string ReferenceDisplay, string Message, string QrPayload) : PrintBlock;
```

R3: Beschriftungen in der Sprache des Dokuments (`de`, `fr`, `it`, `en`), Masse und Schriftgrössen
nach den Gestaltungsvorgaben der Schweizer QR-Rechnung, QR-Code 46 × 46 mm mit Schweizerkreuz,
Fehlerkorrektur M, Trennlinien mit Scherensymbol; prüft Konto, Währung (CHF, EUR), Länge der
Referenz und höchstens 997 Zeichen im QR-Code (`PrintDocumentException` mit deutscher Meldung);
höchstens ein Zahlteil je Rechnung, im Sammeldruck einer je Rechnung vor dem Seitenwechsel. Der
QR-Code wird im Projekt selbst erzeugt oder mit einer freigegebenen Bibliothek (Frage 1). R4 füllt
`QrPayload` mit `QrBillPayload.Build` (R1).

### 8.6 Einstellungen (`InvoiceSettings`, Abschnitt `Helios:Invoice`; R1, vom Host als Singleton eingetragen)

| Einstellung | Vorgabe | Herkunft |
|---|---|---|
| `SalesBillableFromStatus`, `RentBillableFromStatus` | 21, 21 | R-11. **Solange das Lager nicht gebaut ist, erreicht keine Position Status 21: beide auf 15 setzen**, sonst sind Verkauf und Miete nicht fakturierbar |
| `SalesUseDeliveredQuantity` | `true` | R-21. **Bis zum Lager `false`** (sonst Menge 0 bei Verkauf) |
| `AdvanceAccountNumbers` | leer; bei der Inbetriebnahme die Kontonummern aus F-13 | R-50 |
| `InternalVatCodeId` | leer; bei der Inbetriebnahme der Code mit dem alten Schlüssel aus F-14 | R-44 |
| `CreditNotePaymentTermNumber` | 8 | R-76 |
| `PaymentTermByDepartmentNumber` | leer; bei der Inbetriebnahme der Eintrag aus F-14 | R-04 |
| `DefaultItemNumbersByDepartmentNumber` | leer | R-09, Frage 5 |
| `MailDeliveryTypeNumbers` | leer (dann wird nichts automatisch gemailt) | 5.9; welche Werte der Typgruppe 1217 «Mail» bedeuten, ist nicht gelesen |
| `ProfitAccountFrom` | 3000 | 4.13 |
| `LedgerExportEnabled` | `true` | 4.13 |
| `InvoiceMailSettings.SendAsClerk` (Abschnitt `Helios:Invoice:Mail`) | `false` | Reg. C-042 |

### 8.7 Oberfläche (R6, R4, R5) und gemeinsame Dateien

Anordnung wie 2.1, im neuen Aussehen (`docs/gestaltung/gestaltungsgrundlage.md`), Bausteine aus
`web/src/components/ui/`. Bei 1280 × 760: linke Spalte fest 320 px (oben Liste «Auftrag» mit
`Table singleLine`: Kästchen `w-14`, «Auftr.-Nr.» 96 px, «Dok.» 64 px, «Datum» 96 px; darunter
«Betrag» als zweispaltiges Raster Haus-/Fremdwährung, die Fremdwährungsspalte nur bei
Fremdwährung); rechts die Reiter «Allgemein», «Details» (Unterreiter «Liste», «Position»),
«Kopf-/Fussbereich». «Allgemein»: Gruppen «Rechnung» und «Debitor» nebeneinander ab 1200 px
Containerbreite, sonst untereinander (`@container`); Felder zweispaltig nur, wenn beide ihren
Inhalt zeigen. Positionsliste: «Artikel» erhält den Rest; Zahlen rechtsbündig mit fester Breite
(Menge, Std./Per., Rabatt 72 px; Preis, Beträge 96 px); je Währungsansicht nur eine Betragsgruppe
sichtbar, damit bei 1280 px nichts überlappt. Rabattstufen 2 bis 4 erscheinen nur, wenn eine ≠ 0
ist, schreibgeschützt (4.5). Das Kästchen «definitiv» bleibt an seinem Ort und löst 5.5 aus; nach
Status 45 ist die Maske gesperrt, sichtbar bleiben «Neue Kopie anlegen», «Drucken», Mail und der
Stand der Übergabe. Dateien R6: `InvoicePage.tsx`, `InvoiceSearchDialog.tsx`,
`NewInvoiceDialog.tsx`, `InvoiceHeaderForm.tsx`, `InvoiceDebtorBox.tsx`, `InvoiceTaskList.tsx`,
`InvoiceTotalsPanel.tsx`, `InvoiceLinesTable.tsx`, `InvoiceLineForm.tsx`, `InvoiceLineDialog.tsx`,
`InvoiceTextsTab.tsx`, `AdvanceDialog.tsx`, `invoiceApi.ts`, `invoiceTypes.ts`, `invoiceDrafts.ts`;
im Dossier `DossierInvoiceBar.tsx`, `OpenInvoiceDialog.tsx`, `CloseTasksDialog.tsx`. Die Maske
wertet `ScreenProps.request` aus (`recordId`, `action: 'newForDossier'`; `useScreenRequest`).

Gemeinsame Dateien (Zeilen im Bericht nennen, nicht ändern): `DependencyInjection.cs` der Module
Rechnung, Auftrag, Finanzen, Systemverwaltung, Artikel; `Program.cs`; `IntegrationRegistration.cs`
(Block «Rechnung»: je Port `services.Replace(ServiceDescriptor.Scoped<IPort, Adapter>())`);
`MenuCatalog.cs` (3.8); `web/src/app/screens.tsx` (`['Invoice', { component: InvoicePage }]`,
`['InvoiceSeries', { component: InvoiceSeriesPage }]`); `tools/Helios.LegacyImport/Program.cs`;
Projektdateien (Verweis `Helios.Modules.Invoice.Application` → `Helios.Shared.*`, Host → Module);
Migrationen der Schemata `invoice`, `orders`, `finance`; `DocumentOwnerTypes.cs` (VR-4);
`IMailSender.cs` (VR-5); Einstellungsabschnitt `Helios:Invoice` in der allgemeinen Einstellungsdatei.

---

## 9. Weggelassen und Abweichungen

Zeilen im Stil des Registers `docs/abweichungen-vom-original.md`; die Nummern vergibt der
Koordinator beim Eintragen (heute belegt bis A-086, B-011, C-052, D-034). (nachgeführt 26.11.2026) Die Abweichungen der
Welle 7 (Bau und Korrekturen) stehen zusammengefasst im Register unter A-096 bis A-107; die Zeilen
A-Inv-xx bleiben hier als Herleitung.

### 9.1 Weggelassen, weil unnötig

| Nr. | Bereich | Was | Grund | Status |
|---|---|---|---|---|
| D-Inv-01 | Rechnung | Aufteilung einer Position auf Kostenstellen (Raster, «Max. Wert übernehmen», `tblInvoiceCostCenter`) | Tabelle leer, Raster unsichtbar (`TBL/tblInvoiceCostCenter.sql:2`; nach A15 2.4, 3.8). Die Kostenstelle der Buchhaltung entsteht bei der Übergabe (4.13). | vorgesehen |
| D-Inv-02 | Rechnung | Barrechnung (`IsCashInvoice`) und «zu bezahlen bis» (`dtmPrintedDate`) | Die Maske hat die Controls nicht; der Manager sucht sie vergeblich (nach A15 3.6, 7.4). | vorgesehen |
| D-Inv-03 | Rechnung, Druck | Zahlschein «ESR» mit Codierzeile (Belegart, Betrag, Konto); Bericht `RechnungESR.lst` | Der Wert «ESR» ist in der Typgruppe gelöscht (nach A07 3.5); der QR-Zahlteil braucht nur die Referenz. | vorgesehen |
| D-Inv-04 | Rechnung | Kästchen «Rechnungspositionen Mengen/Stunden wie Auftrag» (`IsExport`) | Ohne Wirkung auf den Vorschlag; im Druck unterdrückt es die 5-Rappen-Rundung (F-27). Exportkontierung ist stillgelegt (Reg. C-001). | Kandidat (Frage 7) |
| D-Inv-05 | Rechnung | Felder `intTargetCompDepID`, `intTargetCompDepBraID`, `intAlternateCompanyID`, `dtmSesamTransferDate`, `decKm`, `decRate`; Bereich und Sparte je Position | Ohne Control, ohne Wirkung oder Kopie des Kopfs; Sesam/Sage sind Altlasten (nach A07 6.3). | vorgesehen |
| D-Inv-06 | Rechnung | Rechnungsdatum für eine fest eingetragene Benutzernummer änderbar | Die Datenbank setzt beim Speichern ohnehin das Tagesdatum (nach A07 3.2); R-77. | vorgesehen |
| D-Inv-07 | Rechnung | Einstellung `OverruleProjectClosingDate`; Prüfung des Rechnungsdatums gegen die Abschlussart | Die Einstellung öffnet nur einen Menüpunkt und ist ausgeliefert übersteuert; die Prüfung ist wirkungslos, weil die Maske die Abschlussart nicht lädt (nach A15 8.2, 8.3). Es gilt eine Regel: R-71, R-79. | vorgesehen |
| D-Inv-08 | Serienfakturierung | «Aborechnung» (`usp_INVOv4_InitNewInvoiceSeries`, `…InitNewInvoiceDetail`) | Kein Control löst sie aus (`XS:799`). | Kandidat (Frage 6) |
| D-Inv-09 | Rechnung | Dialog «Akonto»: Spalten «bezaht» und «Letzte Zahlung» | Das ERP kennt keine Zahlungen (4.14). | vorgesehen |
| D-Inv-10 | Druck | Getrennte Berichte «Lagerrechnung», «Akontorechnung», «Rechnung mit Sort», `Rechnung.lst`, Crystal Reports | Ein Aufbau mit Varianten (5.7); die Prozedur zu «mit Sort» gibt es in keiner Datenbank (nach A07 3.7). | Kandidat (Frage 8) |
| D-Inv-11 | Druck, Mail | Ablage im Archiv «Therefore», Wahl eines Druckers, Versand über Outlook | Folgen der alten Technik (nach A07 3.7, A09). | Kandidat (Frage 8) |
| D-Inv-12 | Rechnung | Anlegen von Rückmeldungen «automatisch rückgemeldet» beim Vorschlag | Hilfsmittel des Originals, «bis die Rückmeldung gebaut ist» (`SP/usp_INVOv2_InitNewInvoice.sql:259-262`); R-12. | vorgesehen |
| D-Inv-13 | Rechnung | Prozeduren ohne Aufrufer in den beiden Masken: `usp_INVO_DeleteInvoiceSeries`, `usp_TEST_CopyInvoiceWithInvoiceNo`, `usp_SYST_CalcInvoiceAmount`, `usp_INVOv2_CalculateCompanyValues`, `usp_INVO_GetSesamTransfer`, `usp_INVO_CRPT_*`, die Fassungen `…_Orig`, `…_OldWF`, `…_NewWF`, `…_Old` | Nicht gelesen; Namen aus dem Verzeichnis der Prozeduren. Vor dem Weglassen je einzeln prüfen (Reg. D-002). `usp_WEBAPI_INVOv2_*` und `PrintInvoiceService` gehören zur Schnittstelle des Lagerprogramms. | Kandidat |

### 9.2 Abweichungen (Korrekturen und Schutz)

| Nr. | Bereich | Verhalten im Original | Verhalten im Nachbau | Status |
|---|---|---|---|---|
| A-Inv-01 | Rechnung, Rechnen | Rundung zur geraden Ziffer; Rabattstufen 2 bis 4 ungerundet abgelegt; MwSt. je Zeile; Gebühren nicht ausgenommen (F-01 bis F-04, F-06). | Rechenkern von Offerte und Auftrag (4.5); Rappendifferenzen gegenüber heute möglich. Übernommene Rechnungen bleiben unverändert. | vorgesehen |
| A-Inv-02 | Rechnung | Der Vorschlag schreibt (Rückmeldungen, Mietjournal); die Kopie wird sofort gespeichert (F-08, F-09). | Vorschlag ohne Nebenwirkung; gespeichert wird erst mit «Speichern». | vorgesehen |
| A-Inv-03 | Rechnung | Definitive Rechnungen sind nur im Client geschützt und lassen sich löschen (F-10). | Der Server lehnt Ändern und Löschen ab Status 40 ab; korrigiert wird mit einer Gutschrift. | vorgesehen |
| A-Inv-04 | Rechnung, Auftrag | Löschen setzt nach Auftrag und Artikel zurück, den Auftrag und alle Rückmeldungen auf 30; der Status der Rückmeldung hängt an einem Durchschnitt (F-11, F-22). | Freigegeben werden genau die Positionen der Rechnung; der Kopf des Auftrags folgt seinen Positionen (R-73). Eine Position kann nicht an zwei Rechnungen hängen. | vorgesehen |
| A-Inv-05 | Rechnungsnummer | Vor dem Speichern gezogen; Lücke bei Fehler; Status 45 mit Nummer 0 möglich (F-18). | In der Transaktion des Abschliessens, lückenlos (R-60). | vorgesehen |
| A-Inv-06 | Zahlteil | Währung und Land fest, Referenzart fest, zwei Rechenwege für den Betrag, Zahlschein auch bei Gutschriften (F-07, F-19, F-20). | R-61 bis R-66; ein Betrag; Länge der Referenz geprüft; Gutschrift ohne Zahlteil. | vorgesehen |
| A-Inv-07 | Rechnung | Druck und Übergabe lesen Kunde, Adresse, Bank und Firma zum Zeitpunkt des Drucks. | Momentaufnahmen beim Abschliessen (3.6); das abgelegte PDF ist der Beleg. | vorgesehen |
| A-Inv-08 | Rechnung, Abacus | Status 45 und Übergabe sind ein Schritt in einer Transaktion über zwei Datenbanken; QR-Referenz fehlt (F-21, F-26). | Status 45 beim Abschliessen; Übergabe als eigener, wiederholbarer Schritt mit Zustand (4.13); QR-Referenz enthalten (Reg. C-002). | vorgesehen |
| A-Inv-09 | Akonto | Erkennung über feste Konten; Auswahl ohne Wirkung (F-12, F-13). | Einstellung; angerechnete Beträge je Akontorechnung nachgeführt (R-50 bis R-52). | vorgesehen |
| A-Inv-10 | Rechnung, Vorschlag | Bank und Kurs nach der Währung des Kunden; Bank zufällig (F-16). | Bezeichnete Bank (Reg. C-012); Währung des Auftrags mit dessen Kurs, sonst Kurs am Valutadatum (R-45). | vorgesehen |
| A-Inv-11 | MwSt. | Vergleich mit Uhrzeit; ohne Satz 0 %; Stichtag nur über die Rückmeldung (F-17). | Tagesvergleich; fehlender Satz verhindert das Abschliessen; Stichtag je Position gespeichert (R-41 bis R-43). | vorgesehen |
| A-Inv-12 | Gutschrift | Die Auftragspositionen zeigen nach dem Speichern auf die Gutschrift (F-25). | Der Bezug bleibt bei der Rechnung; die Gutschrift verweist auf ihre Quelle (R-76). | zu klären (Frage 2) |
| A-Inv-13 | Serienfakturierung | Kein Lauf; ein Status für alle; eigener Rechenweg; Fehler stumm (F-05, F-26). | Lauf mit Zustand je Rechnung, wiederholbar; ein Rechenweg; Ergebnis je Rechnung (R-84 bis R-86). | vorgesehen |
| A-Inv-14 | Rechnung | Fest eingebaute Schlüssel, Bereiche, Artikel, Konten, Mandanten (F-14). | Einstellungen (8.6) bzw. Sache der Schnittstelle. | vorgesehen |
| A-Inv-15 | Rechnung, Suche | Alle Treffer in den Client; Bereich nur im Client gesperrt; Suche über Felder mit irreführendem Namen. | Suche und Blättern auf dem Server; Bereich des Benutzers erzwungen; «Abgangs-/Ankunftshafen» entfällt; Angaben des Auftrags über das Dossier (5.1). | vorgesehen |
| A-Inv-16 | Druck, Ablage | PDF am Auftrag und an der Adresse, Eintrag im Adressjournal. | PDF und Journal an der Rechnung (5.8); Auftrag und Adresse zeigen die Rechnungen über deren Abfragen. | vorgesehen |
| A-Inv-17 | Rechnung | «Datum (Von)» der Liste «Auftrag» wird in die Rückmeldung zurückgeschrieben. | Gilt nur für den Stichtag der Positionen dieser Rechnung (R-14). | vorgesehen |
| A-Inv-18 | Mietposition | Periode ganzzahlig abgelegt (F-23). | Zwei Nachkommastellen. | vorgesehen |
| A-Inv-19 | Rechnung | Rabattstufen 2 bis 4 wirken unsichtbar. | Sichtbar (schreibgeschützt), sobald eine ≠ 0 ist (8.7). | vorgesehen |

---

## 10. Fragen an den Auftraggeber

Nur was er entscheiden muss. Bis zur Antwort gilt, was in Klammern steht.

1. **QR-Code des Zahlteils.** Darf für das Erzeugen des QR-Codes eine weitere freie Bibliothek
   eingesetzt werden (so wie PDFsharp/MigraDoc freigegeben wurde), oder soll der QR-Code im Projekt
   selbst erzeugt werden? (Bis dahin: selbst erzeugen; grösserer Aufwand in Paket R3.)
2. **Storno.** Soll eine Gutschrift, die eine Rechnung aufhebt, die Auftragspositionen wieder
   fakturierbar machen, damit daraus eine neue Rechnung vorgeschlagen wird? (Bis dahin: Sie bleiben
   fakturiert wie heute; die Ersatzrechnung wird von Hand erfasst.)
3. **Pauschalaufträge.** Wie wird ein Auftrag mit «Pauschal» und Pauschalbetrag heute fakturiert?
   Die Rechnung liest den Pauschalbetrag nicht und schlägt die Positionspreise vor (F-24). Soll sie
   den Pauschalbetrag vorschlagen? (Bis dahin: wie heute, mit Hinweis auf den Pauschalbetrag.)
4. **Altdaten.** Sollen alle 262'455 Rechnungen übernommen werden oder nur ab einem Stichjahr? Sollen
   alte Entwürfe mitkommen? (Bis dahin: alle Jahre, Entwürfe eingeschlossen.)
5. **Standardpositionen.** Welche Artikel soll eine neue Rechnung als nicht angekreuzte Positionen
   vorschlagen? Heute sind es zwei fest eingebaute, in einem Bereich ein anderer (R-09). (Bis dahin:
   keine.)
6. **Serienfakturierung.** Wird die «Aborechnung» gebraucht (im Programm vorhanden, in der Maske nicht
   auslösbar)? Bleibt die Serie ein Lauf je Dossier über Mietartikel und Lagermiete? (Bis dahin:
   keine Aborechnung; Lauf je Dossier.)
7. **Kästchen «Rechnungspositionen Mengen/Stunden wie Auftrag».** Wird es benutzt, und wofür?
   (Bis dahin: weggelassen, F-27.)
8. **Druck.** Braucht es eigene Druckbilder für Lager- und Akontorechnung? Wird das Archiv «Therefore»
   weiter beliefert? Für die Abnahme des Druckbilds werden Muster heutiger Rechnungen je Art
   gebraucht, weil die Berichtsdateien nicht vorliegen. (Bis dahin: ein Druckbild, kein Archiv.)
9. **Abacus** (für das spätere Paket, hält den Bau der Rechnung nicht auf): Übergabe weiterhin über
   Tabellen der Zwischendatenbank oder als Datei bzw. Dienst? Auf welches Konto geht die
   Rundungsdifferenz? Wie wird ein Akonto-Abzug gebucht?

Offene Einträge des Registers, die die Rechnung mitbetreffen und hier nicht neu gestellt werden:
C-041 (fest eingebaute Vorgaben je Bereich, hier die Zahlungskondition, R-04), C-042 (Absender der
Mails), C-047 (Liste «offene Akonto»), C-038 und C-039 (Schalter des Rechenkerns; sie gelten über
`PricingOptions` auch für die Rechnung), C-045 (Dokumente aus Checklisten-Schritten).

### 10.1 Annahmen, bei der Abnahme zu bestätigen

Sachbearbeiter einer neuen Rechnung = angemeldeter Benutzer (R-08) · Quartal = letzter Tag des
Quartals (R-80) · Abschliessen ohne eigenes Recht (3.8) · Land der Firma im Zahlteil `CH` (4.11) ·
Mitteilung im Zahlteil leer · Entwurf und Gutschrift ohne Zahlteil (R-94, R-76) · Haupttext der
Druckvorlage wird nicht gedruckt (5.7) · Suche nach Angaben des Auftrags über das Dossier (5.1) ·
Dossier mit Rechnungen nicht löschbar (6.5) · bei mehreren Lagermiete-Positionen gilt für die
Versicherung die erste (R-25) · alle Jahre der Altdaten (7.2) · Nachdruck übernommener Rechnungen aus
heutigen Stammdaten (7.2).

### 10.2 Nicht gelesen oder offen geblieben

- Nur über die Analysen (A07, A15, A09) belegt, nicht selbst gelesen: `xsInvoiceSeriesManager.cs`,
  `clsINVO.cs` ausserhalb `:2100-2232`, `usp_INVOv3_SaveInvoiceSeries`, `usp_INVOv3_InitGetInvoiceSeries`,
  `usp_INVOv3_GetProjectList`, `usp_INVO_SaveInvoice.sql` ausserhalb `:314-350`, `:843-960`,
  `:1097-1135`, `:1160-1290`, `:1395-1530`, der Summenteil der Druckprozedur (`:854-1260`).
- Gar nicht gelesen: `usp_INVOv2_InitInvoiceMakeServiceItem`, `…MakeRentItem`,
  `usp_INVOv3_InitInvoiceMakeRentItem` (wie Stunden und Mietperioden zu Positionen werden: Sache
  der Entwürfe «Rückmeldung» und «Mietkonto»), `usp_INVOv4_*`, `usp_WEBAPI_INVOv2_*`,
  `usp_LazyAdminReexportInvoice`, `usp_INVO_GetInvoiceList` (nur die Parameter), die Regelkette
  «Projekt Belastung» der Übergabe.
- Das Druckbild der Rechnung ist nicht belegt (Berichtsdateien fehlen); belegt sind die Daten der
  Druckprozedur.
- Nichts ist an Daten geprüft: Anzahl je Status und Jahr, benutzte Rabattstufen 2 bis 4, Werte der
  Firma für Vorsatz und Postkonto, Bedeutung der Versandarten, ob Status 40 vorkommt.
- Die Serienfakturierung ist erst mit dem Mietkonto benutzbar, Verkauf und Miete erst mit dem Lager
  ohne Übergangseinstellung fakturierbar (8.6); beide Module haben noch keinen Entwurf.
