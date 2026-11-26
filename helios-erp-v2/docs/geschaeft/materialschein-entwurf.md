# Entwurf «Materialschein und Auftragspapiere» – Bauplan

Stand: 26.11.2026, unabhängig gegen Contexts, Prozeduren, Vorlage, Export und Code geprüft und
berichtigt (gleicher Tag). Grundlage: `docs/geschaeft/_auftrag-entwurf.md`, `_auftrag-bau.md` (Wellen 1 bis 7),
`geschaeftskern-vertrag.md` (kurz «Vertrag», Abschnitte 1 bis 3), `auftrag-entwurf.md` (kurz «AE»),
`rueckmeldung-entwurf.md` («RE»), `xor-schnittstelle-entwurf.md` («XE»), `rechnung-entwurf.md`
(«RchE»), Register Abschnitt C. Gebaut wird in den Paketen aus Abschnitt 8.

**Gesamtplan.** `docs/geschaeft/warehouse-gesamtplan.md` (26.11.2026) geht vor, soweit er diesen Entwurf berührt: Die Pakete heissen dort
PS (M1, Welle W1), PZ (M3, W3), PL (M2, W4) und PO (M4, W4) – die Kürzel M1 bis M4 kollidieren mit denen des
Mietkontos; die Fragen sind mit denen des Lagers zusammengeführt. Angepasste Stellen tragen «(Gesamtplan)».

Festlegungen, die durchgehend gelten:

- Zielmodul ist **`Helios.Modules.Order`**, Schema **`orders`**. Die Papiere liegen dort schon
  (`O/Application/Papers/`, Reg. A-085); dieser Entwurf baut darauf auf. Es entsteht **keine neue
  Tabelle** und keine Migration.
- Vier Masken, Schlüssel aus `menu.json` (`MJ:257-269`, `:485-490`, `:590-609`):

  | Maske (Menü «Geschäft») | Schlüssel | Berechtigungs-Präfix (neu) |
  |---|---|---|
  | Materialschein bearbeiten | `DeliveryNoteMaintain` | `order.materialslips` |
  | Materialschein drucken | `PrintNoteOfMaterial` | `order.deliverynotes` |
  | Materialschein (leer) drucken | `PrintEmptyNoteOfMaterial` | `order.emptymaterialslips` |
  | Auftragsscheine drucken | `PrintOrderPapers` | `order.orderslips` |

- Mechanik zwischen Modulen nach Vertrag Abschnitt 1 (Ports, Ersatz-Umsetzung, Adapter). Gedruckt wird
  als PDF über `IPdfRenderer` (`docs/druck/druckgrundlage.md`); direkt auf einen Drucker druckt der
  Nachbau nicht (Druckgrundlage Abschnitt 5).

Kürzel der Fundstellen (Pfade unter `C:/Users/M Konrad/Desktop/Development/XS Analyzer/`):

| Kürzel | Pfad |
|---|---|
| `XM:` | `output/sys/XS_SYS_V250_Welti/contexts/DeliveryNoteMaintain.resolved.xml` |
| `XN:` | `output/sys/XS_SYS_V250_Welti/contexts/PrintNoteOfMaterial.resolved.xml` |
| `XL:` | `output/sys/XS_SYS_V250_Welti/contexts/PrintEmptyNoteOfMaterial.resolved.xml` |
| `XA:` | `output/sys/XS_SYS_V250_Welti/contexts/PrintOrderPapers.resolved.xml` |
| `P/`, `T/` | `output/db/XS_ERP_V250_Welti/sql/procedures/`, `…/tables/` |
| `B/` | `decompiled/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/` |
| `TPL/` | `output/x/reports/Reports_Welti/` (List-&-Label-Vorlagen, nur gelesen) |
| `EX/` | `output/export/masterdata/` und `output/export/identity/` (nur gezählt, keine Inhalte übernommen) |
| `A09`, `A06`, `A13`, `A29`, `A30` | `output/analysis/framework/09-reporting-printing.md`, `06-logic-order-project.md`, `13-manager-order-address.md`, `output/analysis/satellites/29-print-templates-dispo.md`, `…/satellites/30-jobs-maintenance-unassigned.md` |
| `H/` | `helios-erp-v2/` |
| `O/` | `helios-erp-v2/src/Modules/Helios.Modules.Order/Helios.Modules.Order.` – danach die Schicht |
| `MJ` | `helios-erp-v2/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Navigation/menu.json` |
| `Reg.` | `helios-erp-v2/docs/abweichungen-vom-original.md` |

Kennzeichnung: «Annahme» = nach den Grundsätzen entschieden, nicht belegt. «Vermutet» = aus dem Code
gelesen, nicht an Daten geprüft. «laut A09/A29» = nur aus der Analyse. Eine Fundstelle ohne Zusatz ist
für diesen Entwurf gelesen. Zahlen aus `EX/` sind Zählungen nicht gelöschter Zeilen des Exports vom
25.11.2026.

Begriffe: **Etappe** (Maske: «Bestellung», «Arbeitsschritt»; Code `OrderTask`). **Material** =
Positionen der Arten Verkauf (1) und Miete (3) ohne Lagermiete. Der Materialschein einer Etappe trägt
die Nummer «Auftrag-M<Etappe>», der Auftragsschein «Auftrag-A<Etappe>»
(`P/usp_WARE_GetOrderTaskDeliveryNoteList.sql:46`, `P/usp_ORDE_GetOrderPaperList.sql:66`).

**Befund vorweg: Materialschein und Lieferschein sind dasselbe Formular.** Es gibt im Original genau
eine Vorlage `Materialschein.lst` (Formular «FM-062», `TPL/Materialschein.lst:675`) mit genau einer
Datenprozedur `usp_ORDE_LL_InitOrderTaskDeliveryNote`. Der gedruckte Titel ist der Auftragsname des
Aufrufers, ausser bei einer Rücknahme (`TPL/Materialschein.lst:527`). Die Varianten unterscheiden sich
nur in der Menge, in den Zeilen und im Statusvermerk:

| Variante (Titel) | Aufrufer | `@IsDelivery` | Menge | Vermerk | Fundstelle |
|---|---|---|---|---|---|
| «Rüstschein» | Dossier, Checklistenschritt «Arbeitspapier» (im Nachbau: Maske «Auftrag», «Papiere») | 0 | bestellt | Materialpositionen → 20 | `B/clsOrder.cs:1406-1491`, `:1930`, `:2085` |
| «Lieferschein» | Maske «Materialschein drucken»; Anhang der Agentur-Bestellung (dort ohne Vermerk) | 1 | geliefert, nur Zeilen ≠ 0; in zwei Bereichen bestellt | gedruckte Positionen und Etappe → 22 | `B/clsOrder.cs:861`, `:923`, `:957`, `:2077-2081`, `:3064`, `:3151-3154`; `P/usp_ORDE_GetOrderDetailSalesRent.sql:43-99` |
| «Material» (leer) | Maske «Materialschein (leer) drucken» | 2 | keine; Artikelkatalog | keiner | `B/clsOrder.cs:1011-1034`; `P/usp_ORDE_GetOrderDetailSalesRent.sql:101-117` |
| «Rücknahme» | jede der obigen, wenn die Etappe «Rücknahme» ist | – | bestellte Menge der Artikel mit offenem Saldo, dazu der offene Mietsaldo | wie oben | `TPL/Materialschein.lst:527`; `P/usp_ORDE_LL_InitOrderTaskDeliveryNote.sql:632-735` |

Zwei weitere «Materialscheine» sind **eigene Formulare** und nicht Teil dieses Entwurfs: der
WMS-Lieferschein `MaterialscheinWMS.lst` (eigene Prozedur, Ablage an der Etappe, `B/clsOrder.cs:1790-1898`,
`A29:221`) gehört zum Lager/WMS; das PDF `MaterialscheinPDF.lst`, das der Tablet-Dienst nach der
Rückmeldung mit Unterschriften erzeugt (`B/clsOrder.cs:4596`, `:4808-4880`;
`P/usp_ORDE_LL_GetOrderForPDF.sql:46-53`), gehört zu Paket X6 (XE 8.1, Reg. C-073). Für X6 legt dieser
Entwurf die Andockstelle fest (8.2, `MaterialSlipSignatures`).

---

## 1. Zweck und Ablauf

1. Material (Verkauf und Miete) einer Etappe geht mit dem Formular «Materialschein» vom Lager zum
   Kunden; je nach Zweck heisst es Rüstschein, Lieferschein, Rücknahme oder leerer Materialschein.
2. Der Sachbearbeiter druckt den Rüstschein mit der bestellten Menge (Original: im Dossier; im Nachbau
   in der Maske «Auftrag» unter «Papiere»); die Materialpositionen erhalten den Status 20.
3. In «Materialschein bearbeiten» meldet er Etappen seiner Aufträge als bereitgestellt (Etappe 20); die
   Disposition setzt dort den Standort der Etappe, über den ein Lagerscanner die Etappen je Standort
   liest (`P/SDsp_ORDE_GetOrderNoLocation.sql:44-46`).
4. Das Lager bucht den Ausgang: Liefermenge und Status 21 an Position und Etappe
   (`P/SDsp_WARE_SaveMoveOut.sql:684`, `:693`; `P/usp_WARE_SaveSimpleRemoval.sql:135-138`); das Tablet
   setzt die Liefermenge bei der Rückmeldung (XE XR-28).
5. In «Materialschein drucken» wählt man Tag und Dispositionsbereich, hakt Etappen an und druckt die
   Lieferscheine; sie zeigen die gelieferte Menge (in den Bereichen 305 und 307 die bestellte) und heben
   gedruckte Positionen und Etappe auf 22.
6. Ab Status 21 sind Verkauf und Miete fakturierbar (RchE R-11, `RchE:344`); die Rückmeldung schlägt
   die Liefermenge als «Menge Amort.» vor (RE RF-03).
7. «Materialschein (leer) drucken» liefert das Formular mit allen Artikeln mit dem Kennzeichen «drucken
   auf Materialschein (leer)» zum Ausfüllen von Hand, in der gewünschten Anzahl Kopien.
8. In «Auftragsscheine drucken» wählt die Disposition die Etappen eines Tages (neu zu drucken, Kopie oder
   nicht disponiert) und druckt alle angehakten Auftragsscheine in einem Zug; disponierte Etappen
   erhalten 26.
9. Danach folgen Ausführung (Papier oder Tablet), Rückmeldung und Rechnung.
10. Im Nachbau entsteht jedes Papier als PDF mit dem Drucklayout des Bereichs; mehrere Etappen ergeben
    ein einziges PDF; die Vorschau ändert nichts, erst «Drucken» vermerkt den Status.

Gebrauch laut Export (`EX/tblOrderTask.json`, `EX/tblOrderDetail.json`, nicht gelöschte Zeilen):
196'665 Etappen tragen 26, 4'690 Etappen 22, 1'569 Etappen 21, **eine** Etappe 20 (Datum 2016);
Positionen aller Arten: 42'134 mit 20, 2'736 mit 21, 140'280 mit 22 (davon Material nach MS-01:
41'849, 2'720, 137'490); 2026 angelegt: 6'870 Positionen mit 20 (Material 6'739) und 4'584 mit 22.
**Keine einzige** von 422'726 Etappen trägt einen Standort (`intCompDepLocID` immer 0).
Das Kennzeichen «Rücknahme» tragen 14'352 Etappen, seit 2022 keine mehr (2021: 480, 2022: 1).
(Bei der Prüfung nachgezählt, Stand 26.11.2026.)

---

## 2. Aufbau der Masken

Alle vier Masken sind im Original Listen mit Filterzeile, Werkzeugleiste und Raster; der Aufbau im
Nachbau folgt dem (keine Einzelsatz-Maske, `_auftrag-bau.md` «Stand nach Welle 6»).

### 2.1 «Materialschein bearbeiten» (`DeliveryNoteMaintain`)

| Teil | Original | Fundstelle |
|---|---|---|
| Filter | «Dispositionsbereich» (nur Bereiche mit Kennzeichen Disposition und «alle»), «Datum (Von)» und «bis», beide abschaltbar | `XM:80`, `:159-164` |
| Werkzeugleiste | «Aktualisieren», «Speichern» (Ctrl+S); im Banner «Drucken», Rückgängig, Ausschneiden … | `XM:111`, `:131-140`, `:165-169` |
| Raster | Auftr.-Nr., Arbeitsschrittnr., Beschreibung (Bezeichnung der Etappe), Kunde (Name des Debitors), Datum (Von), Zeit (Depot-Zeit von), **Standort** (Auswahl der Standorte des gewählten Bereichs), **Status** (Kästchen) | `XM:170-180`, `:83`; `P/usp_ORDE_GetOrderTaskStatusLocation.sql:72-82` |
| Rollenweiche | Rolle 12 («Disposition», `EX/identity/tblRole.json`) sieht nur «Standort» und liest alle Etappen des Bereichs; alle anderen sehen nur «Status» und lesen ihre eigenen Aufträge im Status 15 | `XM:38`, `:50`, `:66-71`; `P/usp_ORDE_GetOrderTaskStatusLocation.sql:94-96` |
| Laden | `usp_ORDE_GetOrderTaskStatusLocation` | `XM:29-41` |
| Speichern | Methode `SaveOrderTaskStatusLocation` → `usp_ORDE_SaveOrderTaskStatusLocation` (ganze Tabelle) | `XM:44-53`; `B/clsOrder.cs:2442-2508` |
| Fuss | «Abbrechen» | `XM:183` |

Kern: Liste, Status 20 setzen, Standort setzen. Tot: «Drucken» im Banner (kein Menüpunkt `mnuPrint`,
Befehl `PrintAllDeliveryNotes` ohne Task, `XM:58`, `:132`; laut A09 4.1), das
Bearbeiten-Menü (Reg. D-007), die geladene Statusliste 1092 (`XM:16-23`, `:82`; keine Spalte bindet
sie) und die Sparten (`XM:81`; kein Feld). Rahmen: Die Liste ist gesperrt, solange sie leer ist
(`XM:63-65`), und während des Ladens (`XM:27`, `:42`).

### 2.2 «Materialschein drucken» (`PrintNoteOfMaterial`)

| Teil | Original | Fundstelle |
|---|---|---|
| Filter | «Kopie» (Kästchen), «Datum (Von)» (abschaltbar), «Bereich/Sparte» (Bereich und Sparte; die Auswahl zeigt **alle** Bereiche, ohne Filter «Disposition») | `XN:152-157`, `:76` |
| Werkzeugleiste | «Aktualisieren», «Drucken» (Ctrl+P), «Druckvorschau»; Drucken nur mit mindestens einem Haken | `XN:103-104`, `:158-163`, `:65-67` |
| Raster | Haken, Dossier-Nr., Auftr.-Nr., Arbeitsschrittnr. («M3»), Datum (Von), Kunde (Name, Vorname, Adresse, PLZ, Ort der Auftragsadresse; ohne Auftragsadresse leer) | `XN:164-171`; `P/usp_WARE_GetOrderTaskDeliveryNoteList.sql:42-53` |
| Laden | `usp_WARE_GetOrderTaskDeliveryNoteList` | `XN:58` |
| Drucken | `PrintAllDeliveryNotes`: je angehakter Zeile ein eigener Druck «Lieferschein» und ein eigener Vermerk | `XN:35-54`; `B/clsOrder.cs:813-968` |
| Fuss | «Abbrechen» | `XN:174` |

Tot: der Init-Schritt `SetPrinting` (schreibt in einen Dialog `dlgInvoiceDetail`, den der Context
nicht hat, `XN:6`), Banner und Bearbeiten-Menü (Reg. D-007), «Abbrechen» (Rahmen).

### 2.3 «Materialschein (leer) drucken» (`PrintEmptyNoteOfMaterial`)

Kleines Fenster (280 × 140): «Anzahl Kopien» (Zahl, mindestens 1, Vorgabe 1), «Abbrechen», «Drucken»
(`XL:5`, `:23`, `:58-64`). Druck über `PrintEmptyDeliveryNotes` (`XL:8-17`; `B/clsOrder.cs:970-1066`).

### 2.4 «Auftragsscheine drucken» (`PrintOrderPapers`)

| Teil | Original | Fundstelle |
|---|---|---|
| Filter | «Kopie», «nicht disponierte Auftragsscheine», «Datum (Von)», «Bereich/Sparte» (alle Bereiche, `XA:79`); der Bereich ist mit dem Bereich des Benutzers vorbelegt und für Nicht-Administratoren gesperrt | `XA:5`, `:18`, `:156-162` |
| Werkzeugleiste | «Aktualisieren», «Drucken» (Ctrl+P), «Druckvorschau»; Drucken nur mit mindestens einem Haken | `XA:104-107`, `:163-168`, `:68-70` |
| Raster | Haken, Dossier-Nr., Auftr.-Nr., Arbeitsschrittnr. («A3»), Datum (Von), Zeit (Start) (Depot-Zeit von, «hh:mm:ss»), Kunde (wie 2.2) | `XA:169-177`; `P/usp_ORDE_GetOrderPaperList.sql:62-71` |
| Laden | `usp_ORDE_GetOrderPaperList` | `XA:61` |
| Drucken | `PrintAllOrderPaper`: alle angehakten Etappen in **einem** Druck `Auftragsschein.lst` | `XA:38-57`; `B/clsOrder.cs:1068-1229` |
| Fuss | «Abbrechen» | `XA:180` |

Fenstertitel «Auftragsscheine», Banner «Auftragsscheine drucken» (`XA:75`, `:127`); der Nachbau nimmt
den Titel des Menüs. Tot: `SetPrinting` (`XA:7`, wie 2.2), Banner und Bearbeiten-Menü (Reg. D-007), der
Parameter `@intOrderTaskID` der Prozedur (Auswahl für den Tablet-Dienst, `P/usp_ORDE_GetOrderPaperList.sql:31-51`,
`:112-115`; der Context übergibt ihn nicht, er gehört zu XE).

Tot bzw. weggelassen: Vorlage `Auftragsschein_v2.lst` (Firma 2 = Fine Art, `B/clsOrder.cs:1086-1090`;
Fine Art vorerst nicht), `AuftragsscheinAlleMitDetail.lst` (nur mit `@IsCashInvoice`, das dieser
Context nie übergibt, `B/clsOrder.cs:1104-1109`; Vorlage fehlt, A29 Zeile 159), die zusätzlichen
Ergebnisse der Prozedur (Dokumente, Material), die die Vorlage nicht liest
(`P/usp_ORDE_LL_InitOrderTaskAll.sql:751-801`; `TPL/Auftragsschein.lst:17690-17691`).

### 2.5 Aufbau im Nachbau (alle vier)

Bausteine aus `web/src/components/ui/` (`Screen`, `ScreenTitle`, `Toolbar`, `ToolbarButton`,
`Field`/`Label`, `Select`, `TextInput type="date"` wie `web/src/features/order/feedback/hours/FeedbackSearchDialog.tsx:163`, `Checkbox
fieldHeight`, `SegmentedControl`, `Table dense singleLine`, `Pager`, `Banner`). Anordnung von oben:
Titel und Werkzeugleiste, Filterzeile, Liste über die ganze Breite. Nichts wandert; Beschriftungen wie
im Original.

| Maske | Werkzeugleiste | Filterzeile (Breite bei 1280 px) | Spalten (`singleLine`) |
|---|---|---|---|
| Materialschein bearbeiten | Aktualisieren · Speichern (Ctrl+S, nur aktive Maske) | Dispositionsbereich `w-72` · Datum (Von) `w-40` · bis `w-40` · Ansicht «Bereitstellen / Standort» (nur wer beide Rechte hat, R-03) ≈ 1'000 px | Auftr.-Nr. `w-24` · Arbeitsschrittnr. `w-14` · Beschreibung · Kunde · Datum (Von) `w-24` · Zeit `w-14` · Standort `w-48` (Auswahl, nur Ansicht Standort) · Status `w-14` (Kästchen, nur Ansicht Bereitstellen); Blättern 100 je Seite |
| Materialschein drucken | Aktualisieren · Drucken (Ctrl+P, nur aktive Maske) · Druckvorschau | Kopie · Datum (Von) `w-40` · Bereich `w-72` ≈ 560 px | Haken `w-10` (Kopf: alle) · Dossier-Nr. `w-28` · Auftr.-Nr. `w-24` · Arbeitsschrittnr. `w-14` · Datum (Von) `w-24` · gedruckt `w-16` (neu, Ja/Nein) · Kunde |
| Materialschein (leer) drucken | – | Karte mittig `max-w-sm`: Anzahl Kopien `w-20` · «Drucken» | – |
| Auftragsscheine drucken | Aktualisieren · Drucken (Ctrl+P, nur aktive Maske) · Druckvorschau | Kopie · nicht disponierte Auftragsscheine · Datum (Von) `w-40` · Bereich `w-72` (gesperrt nach L-12) ≈ 820 px | Haken `w-10` · Dossier-Nr. `w-28` · Auftr.-Nr. `w-24` · Arbeitsschrittnr. `w-14` · Datum (Von) `w-24` · Zeit (Start) `w-16` · Kunde |

Feste Spalten der breitesten Liste («bearbeiten»): 96 + 56 + 96 + 56 + 192 + 56 = 552 px; bei 1280 px
bleiben rund 680 px für Beschreibung und Kunde, bei 1440 px rund 840 px. Die Filterzeilen umbrechen mit
`flex-wrap`, Beschriftung und Feld je in einem Behälter. Kunde: Name über
`customerApi.optionsByIds` («bearbeiten») bzw. Anschrift über `addressApi.optionsByIds` (Druckmasken;
ohne Auftragsadresse der Name des Debitors; Original: leer), je ein Aufruf je Seite (Vertrag K-2). Dossier-Nr. mit
`formatDossierNumber` (`web/src/features/project/dossiers/dossierApi.ts:508`), Auftrags-Nr. mit
`formatOrderNumber` (`web/src/lib/orderNumber.ts`). Drucken öffnet das PDF in einem neuen
Reiter wie `web/src/features/order/orders/papers/PaperMenu.tsx` (Reiter vor dem Warten öffnen); Hinweise
des Servers erscheinen als `Banner`. Ctrl+P druckt wie in der Tafel nur in der sichtbaren Maske
(`web/src/features/disposition/board/SchedulingBoardPage.tsx:893-906`). Der Bereich bietet in allen
vier Masken nur Dispositionsbereiche an (`departmentsApi.options({ schedulingOnly: true })`; Original:
«bearbeiten» ebenso, `XM:80`; die Druckmasken listen alle Bereiche, vergleichen aber nur den
Dispositionsbereich, L-11, ein anderer Bereich ergab immer eine leere Liste). Ist der feste eigene
Bereich (L-12) kein Dispositionsbereich, steht er trotzdem gesperrt im Feld. Rechte liest die
Oberfläche mit `useAuth().hasPermission` (Muster `PaperMenu.tsx:43-44`).

---

## 3. Datenmodell für den Nachbau

### 3.1 Benutzte Felder (alle vorhanden, alle übernommen)

| Nachbau | Typ | Herkunft | Verwendung |
|---|---|---|---|
| `OrderTask.Status` | `int` | `tblOrderTask.intStatus` | 20 bereitgestellt, 22 Lieferschein, 26 Auftragsschein |
| `OrderTask.LocationId` | `Guid?` (Standort eines Bereichs) | `intCompDepLocID` (`O/Domain/Orders/OrderTaskData.cs:57-58`) | Spalte «Standort» |
| `OrderTask.IsReturn` | `bool` | `IsReadyForScheduling` («Rücknahme», ohne Oberfläche, A13 Zeile 163) | Titel «Rücknahme» |
| `OrderTask.SchedulingDepartmentId`, `DateFrom`, `DepotTimeFrom/To`, `CustomerTimeFrom`, `BreakHours`, `DateTimeText`, `Freight`, `Volume`, `ShowInScheduling`, `Name` | – | `tblOrderTask` | Filter und Inhalt |
| `OrderPosition.Kind` (aus `GroupTypeNumber`, `IsWarehouseRent`), `Quantity`, `DeliveredQuantity`, `ItemName`, `Status`, `Sequence` | – | `tblOrderDetail` (`decQty`, `decQtyDelivered`, `intStatus`) | Zeilen, Menge, Vermerk |
| `OrderTaskAddress.*` | – | `tblOrderAddress` | Lade- und Abladeadressen |
| `OrderTaskAddress.PrintOnMaterialSlip` | `bool` | `IsOnDeliveryNote` | ohne Wirkung (F-Ms-12, W-Ms-08) |
| `OrderEntry.Number`, `DepartmentId`, `DossierId`, `CustomerId`, `CustomerAddressId`, `ResponsibleUserId`, `CustomerReference`, `Contact1`, `Phone1`, `SourceOrderId` | – | `tblOrder` | Kopf, Filter «eigene Aufträge» |
| `ItemDefinition.PrintOnEmptyMaterialSlip` (Modul Artikel) | `bool` | `tblItem.IsMultiQty` | Katalog des leeren Scheins |

### 3.2 Was neu ist

| Was | Ort | Grund |
|---|---|---|
| `OrderTask.SetLocation(Guid? locationId)` | `O/Domain/Orders/OrderTask.cs` | Standort unabhängig vom Status (Original schreibt nur das Feld, `P/usp_ORDE_SaveOrderTaskStatusLocation.sql:88-94`); `Update(OrderTaskData)` verlangt eine bearbeitbare Etappe |
| `MaterialSlipSettings` (Einstellung der Firma, `Helios:Order:Papers`) | `O/Application/Papers/MaterialSlips/` | ersetzt feste Bereichsschlüssel und feste Texte (MS-03, MS-12) |
| Lesesicht `IOrderPaperListReader` | `O/Domain/PaperLists/`, `O/Infrastructure/Persistence/PaperLists/` | drei Listen |

Keine neue Tabelle, keine Spalte, keine Nummernvergabe, keine Versionsmarke: Der Vermerk hebt nur an
(V-02), der Standort ist ein einzelnes Feld (L-05). Indizes: die vorhandenen
`order_tasks (scheduling_department_id, date_from)`, `(tenant_id, date_from)`,
`order_positions (task_id)`, `order_task_assignments (task_id)` genügen, weil jede Liste auf einen Tag
bzw. höchstens 31 Tage begrenzt ist (L-01, L-07).

### 3.3 Statusmodell (Ausschnitt; vollständig AE 3.9)

| Wert | Bedeutung | Etappe gesetzt durch | Position gesetzt durch | Fundstelle |
|---|---|---|---|---|
| 15 | erfasst | Anlage; Disposition hebt Sperre auf | Anlage | AE 3.9 |
| 20 | Material bereitgestellt | «Materialschein bearbeiten», Ansicht Bereitstellen | Druck Rüstschein | `P/usp_ORDE_SaveOrderTaskStatusLocation.sql:96-102`; `B/clsOrder.cs:2085` |
| 21 | Lagerausgang gebucht | Lager (später Lager/WMS) | Lager | `P/SDsp_WARE_SaveMoveOut.sql:684`, `:693` |
| 22 | Lieferschein gedruckt | Druck Lieferschein | Druck Lieferschein (nur gedruckte Zeilen) | `B/clsOrder.cs:2077-2081` |
| 25 | disponiert | Disposition | – | AE 3.9 |
| 26 | Auftragsschein gedruckt | Druck «Auftragsscheine drucken» | – | `B/clsOrder.cs:2030`, `:1220` |
| 30 | rückgemeldet | Rückmeldung | Rückmeldung | RE 3.9 |

Alle Vermerke heben nur an (`OrderStatusRules.Raise`). Die Liste 1092 führt 21 als «Auftrag bestätigt»
(AE 3.9); an Etappe und Position bedeutet 21 aber den Lagerausgang (F-Ms-14).

### 3.4 Über Modulgrenzen nur Ids

`DossierId` (Dossier, Nummer und «aktiv» über P-2 `IDossierDirectory.GetManyAsync`), `CustomerId`,
`CustomerAddressId` (Namen lädt die Oberfläche), `SchedulingDepartmentId`, `LocationId`,
`DepartmentId` (Nummer über `IDepartmentDirectory`), `ItemId`, `UserId`.

---

## 4. Regeln und Rechnungen

### 4.1 Material und Menge (reine Funktionen, `MaterialSlipRules`)

| Nr. | Regel | Fundstelle |
|---|---|---|
| MS-01 | Material ist eine nicht gelöschte Position der Art Verkauf oder Miete, nicht Lagermiete. Gleiche Regel wie RE RF-02 (`O/Domain/Feedback/AmortizationRules.cs:27`). | `P/usp_ORDE_GetOrderDetailSalesRent.sql:66-67` |
| MS-02 | Menge je Variante: Rüstschein = bestellte Menge; Lieferschein = Liefermenge, Zeilen mit Liefermenge 0 entfallen; Lieferschein in einem Bereich nach MS-03 = bestellte Menge, alle Zeilen; leer = keine Menge. Eine Menge 0 wird leer gedruckt. | `:45-99`; `TPL/Materialschein.lst` (Nullwerte unterdrückt, A29 3.2) |
| MS-03 | «Bestellte Menge auf dem Lieferschein» gilt für die Bereiche des **Auftrags** in `MaterialSlipSettings.OrderedQuantityDepartmentNumbers`, vorbelegt mit 305 und 307 (im Original fest die Schlüssel 11 und 14, Kommentar «for Bern always ordered qty»; `EX/tblCompanyDepartment.json`: 11 = 305, 14 = 307). Ohne angeschlossene Systemverwaltung: Liefermenge, mit Hinweis. | `P/usp_ORDE_GetOrderDetailSalesRent.sql:43-45`, `:59` |
| MS-04 | Text einer Zeile = Bezeichnung + « (V)» bei Verkauf, « (M)» bei Miete. Im Nachbau die Momentaufnahme `OrderPosition.ItemName` (Original: deutscher Text des Artikelstamms; Annahme An-01). Der leere Schein druckt die Bezeichnung **ohne** Zusatz. | `:51-55`, `:107` |
| MS-05 | Zweispaltig: Zeilen nach Text sortiert (de-CH, ohne Gross/Klein; bei Gleichheit `Sequence`); links die ersten ⌈n/2⌉, rechts der Rest, Zeile für Zeile gepaart. | `P/usp_ORDE_LL_InitOrderTaskDeliveryNote.sql:747-835` |
| MS-06 | Titel = Auftragsname (`XS.JobName`) des Aufrufers: Rüstschein «Rüstschein», Lieferschein «Lieferschein», leer «Material»; ist die Etappe «Rücknahme», immer «Rücknahme». Im Anhang der Agentur-Bestellung steht im Original der Dateiname als Titel («Materialschein-…-M1.pdf»); der Nachbau druckt dort «Lieferschein». | `B/clsOrder.cs:923`, `:1034`, `:1488`, `:3126`, `:3132`; `TPL/Materialschein.lst:527` |
| MS-07 | Nummer «<Auftrag>-M<Etappe>»; Dossier-Nr. «<Dossier>». Gehört der Referenzauftrag (`SourceOrderId`) zu einem **anderen** Dossier, dann «<Referenz>-M<n> / <Auftrag>-M<n>» und «<Dossier der Referenz> / <Dossier>»; sonst (gleiches Dossier, Referenz ohne Dossier) nur die eigenen Nummern. | `TPL/Materialschein.lst:231`, `:305`; `P/usp_ORDE_LL_InitOrderTaskDeliveryNote.sql:189-233` |
| MS-08 | Ausführungsdatum: «von – bis» oder ein Tag. | A29 3.1 Block 3 |
| MS-09 | Dauer = (Depot-Zeit bis − Depot-Zeit von) in Stunden − Pause; gedruckt «ca. n Std.» nur, wenn beide Zeiten gesetzt sind und das Ergebnis > 0 ist (berichtigt F-Ms-08). | `P/usp_ORDE_LL_InitOrderTaskDeliveryNote.sql:439` |
| MS-10 | Zeitrahmen: Depot-Zeit von **nicht** gesetzt → der Datum/Zeit-Text (auch wenn eine Kunden-Zeit gesetzt ist). Depot-Zeit gesetzt und ungleich Kunden-Zeit von → «06:30 h ab Dispo, 07:00 h vor Ort»; gleich → «07:00 h vor Ort». Depot-Zeit gesetzt, Kunden-Zeit leer → «06:30 h ab Dispo» (Original: «06:30 h ab Dispo,  h vor Ort», berichtigt). | `TPL/Materialschein.lst:2605` |
| MS-11 | Leerer Schein: Artikel mit «drucken auf Materialschein (leer)», Art 1 oder 3, nicht Lagermiete, **aktiv** (Original: auch inaktive, Annahme An-02), sortiert nach Bezeichnung; heute 29 Artikel (14 Verkauf, 15 Miete; `EX/tblItem.json`: 41 mit Kennzeichen, davon 10 gelöscht, 2 inaktiv). | `P/usp_ORDE_GetOrderDetailSalesRent.sql:101-117` |
| MS-12 | Formularnummer, Ausgabestand und Firmenname der mittleren Unterschrift sind Einstellungen (`FormNumber` Vorgabe «FM-062», darunter `FormEdition` Vorgabe «00/17.01.2012», `CompanyName`); im Original fest in der Vorlage. Ist `CompanyName` leer, bleibt die mittlere Spalte ohne Beschriftung. | `TPL/Materialschein.lst:675`, `:5821` |

### 4.2 Inhalt des Materialscheins (Reihenfolge wie `TPL/Materialschein.lst`)

| Teil | Inhalt | Fundstelle |
|---|---|---|
| Briefkopf | Drucklayout des Bereichs des Auftrags (`IOrderPrintLayoutSource`); leerer Schein: Bereich des Benutzers, sonst Firma | `P/…DeliveryNote.sql:319-321`, `:398-400` |
| Adressfenster | keines (das Formular ist ein Arbeitspapier) | `TPL/Materialschein.lst:7613` (kein Adressblock) |
| Infozeilen | Dossier-Nr. und Nummer ohne Beschriftung (MS-07) · «Sachbearbeiter/Tel.:» (Name, Telefon) · «Auftraggeber:» (Name, Vorname der Auftragsadresse; Original ohne Auftragsadresse leer, Nachbau wie die übrigen Papiere: Adresse des Debitors, An-05) · «Referenz:» (`CustomerReference`) · «Ausstelldatum:» (Druckdatum) · «Kontakt:» (`Contact1`) · «Telefon:» (`Phone1`) · Formular (MS-12) · «Seite n/m» | `TPL/Materialschein.lst:231`, `:305`, `:601`, `:786-988`, `:7265-7329`; `P/…DeliveryNote.sql:242` |
| Titel | MS-06 | `:527` |
| Transportgut | formatierter Text der Etappe, darunter das Volumen (nur wenn nicht leer) | `:1144`; `B/clsOrder.cs:908-912` |
| Adressen | je Adresse «Ladeadresse» (Art 1) bzw. «Abladeadresse»: PLZ, Ort, Strasse, Zusatz, Name Vorname, Firma, Stockwerk, Distanz, Lift, Bemerkung, Telefon 1, Telefon 2, Mobil, je nur wenn gesetzt; **alle** Adressen der Etappe | `:1879-1954` |
| Ausführung | Ausführungsdatum (MS-08), Zeitrahmen (MS-10), Dauer (MS-09) | `:2334-2686` |
| Material | Tabelle mit zwei Hälften «Liefern · Retour · Artikel» (Retour leer zum Ausfüllen); Breiten 14 · 12 · Rest mm je Hälfte (A4 hoch: 165 mm Satzbreite). Original je Hälfte vier Spalten: «Liefern» 14.25, «Retour» 12.3, «Mietartikel Saldo Offen» 19.3 (nur bei «Rücknahme» gefüllt; entfällt mit W-Ms-01), «Artikel» 48.25 mm | `:3542-4235`, `:4372-4966` |
| Abschluss | Unterschriften «Absender», Firmenname, «Empfänger» als dreispaltige Tabelle mit je 10 mm hohem Feld zum Unterschreiben (Original ohne Rahmen und Linie); mit Bildern (X6) drei `PrintSignature` untereinander; dann «Bemerkung: ……» | `:5728`, `:5821`, `:5914`, `:7048` |
| Leerer Schein | dieselbe Ordnung; alle Werte leer (Platz zum Ausfüllen von Hand, wie im Original ohne Punktlinien – nur «Bemerkung» hat eine), genau eine leere «Ladeadresse» und eine leere «Abladeadresse», Material aus dem Katalog (MS-11) ohne Mengen | `P/…DeliveryNote.sql:337-401`, `:513-608`; `TPL/Materialschein.lst:1954`, `:7048` |

Der Auftragsschein bleibt, wie er gebaut ist (`OrderPaperFactory.OrderSlip`, Reg. A-085).

### 4.3 Listen

| Nr. | Regel | Fundstelle |
|---|---|---|
| L-01 | «Materialschein bearbeiten»: «Datum (Von)» Pflicht (Vorgabe heute), «bis» leer = derselbe Tag, höchstens 31 Tage (Original: beide leer = 2000 bis 2050, nur «bis» = ab 2000; F-Ms-10). | `P/usp_ORDE_GetOrderTaskStatusLocation.sql:38-55` |
| L-02 | Ansicht Bereitstellen: Etappen der Aufträge, deren Sachbearbeiter der Benutzer ist, im Status genau 15, mit mindestens einer Materialposition (MS-01), «Datum von» im Zeitraum, auf Wunsch eines Dispositionsbereichs. | `:94-98` |
| L-03 | Ansicht Standort: alle Etappen des gewählten Dispositionsbereichs (Pflicht, sonst Meldung; F-Ms-07), jeder Status, mit Material, im Zeitraum. | `:60-61`, `:94-98` |
| L-04 | Spalte «Status» = Kästchen an bei Status ≥ 20. Speichern hebt angehakte Etappen auf 20 (nie tiefer, F-Ms-06); ein Abhaken senkt nichts. Der Server prüft je Zeile, dass die Etappe besteht, nicht gelöscht ist und – in der Ansicht Bereitstellen – zu einem Auftrag des Benutzers gehört; sonst Hinweis und keine Änderung (Original prüft nichts). | `:81`; `P/usp_ORDE_SaveOrderTaskStatusLocation.sql:96-102` |
| L-05 | Speichern in der Ansicht Standort setzt `LocationId` jeder gesendeten Zeile (leer = kein Standort), ohne Statusprüfung, ohne Versionsvergleich (nur dieses Feld). Gesendet werden nur geänderte Zeilen, höchstens 500. | `:88-94` |
| L-06 | Sortierung beider Ansichten: Datum, Auftragsnummer, Etappennummer (Original ohne Ordnung). Blättern auf dem Server, 100 je Seite. | – |
| L-07 | «Materialschein drucken»: ein Tag (Pflicht, Vorgabe heute; F-Ms-10), auf Wunsch ein Dispositionsbereich; Etappen mit mindestens einer Materialposition im Status ≥ 15, mit «Kopie» nur solche mit einer Materialposition im Status ≥ 22. Kein Filter auf Status der Etappe, Dossier oder «In Disposition anzeigen». | `P/usp_WARE_GetOrderTaskDeliveryNoteList.sql:54-69` |
| L-08 | Spalte «gedruckt» (neu) = mindestens eine Materialposition ≥ 22. Sortierung: Datum, Auftrag, Etappe. | – |
| L-09 | «Auftragsscheine drucken»: ein Tag (Pflicht, Vorgabe heute), «In Disposition anzeigen», Dossier des Auftrags aktiv (über P-2; Aufträge ohne Dossier erscheinen nicht), Status und Zuteilung nach L-10. Sortierung: Datum absteigend, Depot-Zeit, Auftragsnummer. | `P/usp_ORDE_GetOrderPaperList.sql:76-117` |
| L-10 | Entscheidungstabelle Status: Kopie nein / nicht disponiert nein → genau 25, Zuteilung nötig; nein / ja → 0 bis 24, ohne Zuteilung; ja / nein → 26 bis 99, Zuteilung nötig; ja / ja → 26 bis 99, ohne Zuteilung. «Zuteilung» = mindestens eine nicht gelöschte Zuteilung der Etappe. | `:88-108` |
| L-11 | Der Filter «Bereich» vergleicht den **Dispositionsbereich** der Etappe; die Sparte wirkt im Original nicht und entfällt (W-Ms-04). Etappen ohne Dispositionsbereich zeigt das Original nie (Vergleich mit NULL); der Nachbau zeigt sie, wenn kein Bereich gewählt ist. | `P/usp_WARE_GetOrderTaskDeliveryNoteList.sql:57-58`; `P/usp_ORDE_GetOrderPaperList.sql:79-80`; `P/usp_ORDE_GetOrderTaskStatusLocation.sql:94` |
| L-12 | «Auftragsscheine drucken»: Für Nicht-Administratoren gilt immer der eigene Bereich (vom Server erzwungen); ohne eigenen Bereich oder ohne angeschlossene Systemverwaltung entscheidet allein das Recht. | `XA:5`, `:18` |
| L-13 | Tageslisten liefern höchstens 500 Zeilen; mehr → `IsTruncated` und Hinweis «Mehr als 500 Treffer; bitte einen Bereich wählen» (Annahme An-03). Der Leser liefert dafür bis zu 501 Zeilen; der Filter «Dossier aktiv» (L-09) wirkt danach im Handler. Ist P-2 nicht angeschlossen, entfällt er mit Hinweis. | – |

### 4.4 Vermerk «gedruckt»

| Nr. | Regel | Fundstelle |
|---|---|---|
| V-01 | Rüstschein: gedruckte Materialpositionen → 20. Lieferschein: gedruckte Materialpositionen (nach MS-02) → 22, die Etappe → 22, auch wenn keine Zeile gedruckt ist. Auftragsschein: Etappe → 26, nur wenn sie mindestens 25 hat (berichtigt F-Ms-05; gebaut, `O/Application/Papers/OrderPaperCommands.cs:122-127`). Leerer Schein: nichts. | `B/clsOrder.cs:2030`, `:2077-2085` |
| V-02 | Jeder Vermerk hebt nur an; Lagermiete und nicht gedruckte Zeilen bleiben unberührt (berichtigt N-03). | `:2077` (`CASE … < 22 THEN 22`) |
| V-03 | Vorschau vermerkt nichts; «Drucken» erzeugt dasselbe PDF und vermerkt (berichtigt F-Ms-04). | – |
| V-04 | Mehrere Etappen: ein Befehl, ein PDF, eine Speicherung. Scheitert eine Etappe beim Erzeugen, entsteht kein PDF und nichts wird vermerkt; gelöschte oder unbekannte Etappen werden mit Hinweis übergangen. Höchstens 100 Etappen je Druck (Annahme An-03). | `B/clsOrder.cs:1144`, `:1220` |

### 4.5 Rechte

| Nr. | Regel |
|---|---|
| R-01 | Jede Abfrage und jeder Befehl prüft auf dem Server: Liste und Vorschau `.view`, Drucken mit Vermerk und Speichern `.edit` der jeweiligen Maske (Präfixe oben). Leerer Schein: `order.emptymaterialslips.view`. Die Rechte der Maske «Auftrag» sind nicht nötig (wie RE RF-48). |
| R-02 | Ansicht Bereitstellen verlangt `order.materialslips.edit`; Ansicht Standort verlangt zusätzlich `disposition.board.edit` (Original: fest Rolle 12 «Disposition», F-Ms-09). |
| R-03 | Hat ein Benutzer beide Rechte, wählt er die Ansicht (Vorgabe Bereitstellen); sonst gilt die eine, ohne Umschalter. |
| R-04 | Administrator = `system.administrator` (`OrderAdministratorPermission.Key`). |

Die Rechte entstehen ohne Übernahme: Die Rollen tragen ihre Einträge für die vier Masken seit der
Übernahme `identity` (`H/tools/Helios.LegacyImport/IdentityImporter.cs:1420-1456`); sie werden wirksam,
sobald `MenuCatalog.cs` die Präfixe kennt (Abschnitt 7).

### 4.6 Vermutete Fehler des Originals (aus dem Code gelesen, nicht an Daten geprüft)

| Nr. | Fehler | Fundstelle | Nachbau |
|---|---|---|---|
| F-Ms-01 | Lieferschein aus «Materialschein drucken» und als Anhang der Agentur-Bestellung: Transportgut und Volumen bleiben leer (ebenso die Anzahl Mitarbeiter, die das Formular nicht druckt), weil die Prozedur `@intOrderTaskID`/`@intOrderID` liest, der Aufruf aber nur die Listen `@strOrderTaskID` übergibt | `P/…DeliveryNote.sql:288-301`, `:313-318`; `B/clsOrder.cs:861-863`, `:3064-3066` | immer aus der Etappe |
| F-Ms-02 | Kopftexte des leeren Scheins fest vom Bereich mit Schlüssel 4 (303) | `P/…DeliveryNote.sql:398-400` | Drucklayout des Benutzerbereichs |
| F-Ms-03 | «Anzahl Kopien» ohne Wirkung: der Druckbaustein wertet `NumberOfCopies` nicht aus | `B/clsOrder.cs:1044`; laut A09 3.4 | n Kopien im PDF |
| F-Ms-04 | «Druckvorschau» vermerkt wie «Drucken»: der Vermerk folgt jedem erfolgreichen `Print`, `@IsPreview` steuert nur den Dialog | `B/clsOrder.cs:945-957`, `:1210-1220` | Vorschau ohne Wirkung |
| F-Ms-05 | «nicht disponierte Auftragsscheine» drucken hebt Etappen von 15 auf 26; sie sind danach nicht mehr bearbeitbar und überspringen die Disposition | `P/usp_ORDE_GetOrderPaperList.sql:88-100`; `B/clsOrder.cs:2030` | 26 nur ab 25 (gebaut) |
| F-Ms-06 | Speichern setzt 20 ohne Vergleich; eine veraltete Zeile senkt 25 oder 30 auf 20 | `P/usp_ORDE_SaveOrderTaskStatusLocation.sql:98-101`; laut A06 3.6 | nur anheben |
| F-Ms-07 | Ansicht Standort ohne Bereich zeigt nichts (Vergleich mit NULL) | `P/usp_ORDE_GetOrderTaskStatusLocation.sql:60-61`, `:94` | Bereich Pflicht, Meldung |
| F-Ms-08 | Dauer ohne Depot-Zeiten, aber mit Pause, wird negativ («ca. -0.5 Std.») | `P/…DeliveryNote.sql:439` | leer (MS-09) |
| F-Ms-09 | Rollenweiche fest auf Rolle 12; die Rolle «Disposition mit Rechnungstellung» (35) erhält die Ansicht der Sachbearbeiter | `XM:38`, `:50`, `:67`, `:70` | Recht (R-02) |
| F-Ms-10 | Ohne Datum laden die Listen alle Etappen seit 2009 | `P/usp_WARE_GetOrderTaskDeliveryNoteList.sql:59`; `P/usp_ORDE_GetOrderPaperList.sql:82` | Datum Pflicht |
| F-Ms-11 | Mehrere Etappen in einem Aufruf: `#tmpCad`/`#tmpOD` werden in der Schleife erneut angelegt, und `@IsDelivery = 2` bleibt für die folgenden Etappen stehen (schlummernd: kein bekannter Aufrufer übergibt mehrere Etappen) | `P/…DeliveryNote.sql:643`, `:696`, `:735` | je Etappe getrennt |
| F-Ms-12 | Das Kennzeichen «Materialschein» der Etappenadresse liest keine Vorlage und keine Prozedur (nur die Maske «Auftrag» schreibt es) | `TPL/Materialschein.lst:7613-7614`; `P/usp_ORDE_GetOrderAddress.sql:70`; `decompiled/XS2.Controller/XS2/Controller/Forms/xsOrderManager.cs:2487`, `:2502` | alle Adressen; Feld Kandidat zum Weglassen |
| F-Ms-13 | «Materialschein bearbeiten» zählt Lagermiete und **gelöschte** Positionen als Material, der Schein selbst nicht | `P/usp_ORDE_GetOrderTaskStatusLocation.sql:89-98` (kein `OD.dbStatus`, kein `IsWarehouseRent`) gegen `P/usp_ORDE_GetOrderDetailSalesRent.sql:64-67` | einheitlich MS-01 |
| F-Ms-14 | 21 erscheint mit der Bezeichnung der Liste 1092 («Auftrag bestätigt»), bedeutet an Etappe und Position aber «Lagerausgang gebucht» | AE 3.9; `P/SDsp_WARE_SaveMoveOut.sql:617` (Kommentar) | feste Bezeichnung (8.5) |

### 4.7 Fehler im gebauten Nachbau (Welle 3), berichtigt in Paket M1

| Nr. | Heute | Original | Neu |
|---|---|---|---|
| N-01 | Rüst- und Lieferschein drucken auch Lagermiete (`O/Application/Papers/OrderPaperFactory.cs:53-56`, `:386-390`) | ohne Lagermiete (`P/usp_ORDE_GetOrderDetailSalesRent.sql:67`) | MS-01 |
| N-02 | nur Adressen mit Kennzeichen «Materialschein» (`OrderPaperFactory.cs:319`); da die Übernahme der Offerte das Kennzeichen nie setzt (Vertrag 2.7), bleibt der Adressteil meist leer | alle Adressen (F-Ms-12) | alle Adressen |
| N-03 | Lieferschein vermerkt **alle** Materialpositionen (`OrderPaperCommands.cs:103`) | nur gedruckte Zeilen | V-02 |
| N-04 | einspaltige Tabelle mit Menge, Periode, Raum, «geliefert»; beide Scheine zeigen die bestellte Menge (`OrderPaperFactory.cs:309-381`) | zweispaltig, Menge nach MS-02, «Retour» zum Ausfüllen | 4.2 |
| N-05 | Adressfenster mit der Kundenanschrift (`OrderPaperFactory.cs:88`) | kein Adressfenster | 4.2 |

### 4.8 Rein und getestet

`MaterialSlipRules` (MS-01 bis MS-10, V-01) und `MaterialSlipLayout` (MS-04, MS-05) sind reine
Funktionen mit Tests je Regel, mindestens: Lagermiete fehlt; Lieferschein Bereich 303 mit Liefermenge
0/5 → nur die Zeile 5; Bereich 305 → beide Zeilen mit bestellter Menge; 5 Zeilen → 3 links, 2 rechts;
«Rücknahme» schlägt jeden Titel; leerer Schein heisst «Material»; Dauer ohne Depot-Zeit mit Pause →
leer; Zeitrahmen in den vier Fällen von MS-10 (ohne Depot-Zeit mit Kunden-Zeit → Datum/Zeit-Text);
Referenz nur bei anderem Dossier (MS-07).
Die Entscheidungstabelle L-10 als reine Funktion `OrderSlipSelection.StatusRange(bool copy, bool
notScheduled)` mit vier Tests.

---

## 5. Abläufe und Aktionen

| Aktion | Vorbedingung | Wirkung | Nebenwirkung |
|---|---|---|---|
| Aktualisieren (alle Listen) | Recht `.view`; Filter nach 4.3 | Liste neu vom Server | keine |
| Speichern («bearbeiten») | `.edit` (Standort zusätzlich R-02); nur geänderte Zeilen | L-04 bzw. L-05; Antwort `(Changed, Unchanged, Warnings)` | Versionsmarke der Etappe wechselt (die Tafel lädt dann den aktuellen Stand) |
| Druckvorschau (Lieferschein, Auftragsschein) | `.view`; mindestens ein Haken | ein PDF aller angehakten Etappen in der Reihenfolge der Liste | keine |
| Drucken | `.edit`; mindestens ein Haken | dasselbe PDF; Vermerk nach V-01 bis V-04 | Hinweise je Etappe («305-00012-M1: …») |
| Leeren Schein drucken | `order.emptymaterialslips.view`; 1 ≤ Kopien ≤ 50 | PDF mit n gleichen Exemplaren | keine |
| Rüst- und Lieferschein aus der Maske «Auftrag» | gebaut (`PaperMenu.tsx`, `BuildOrderPaper`) | ab M1 mit Inhalt und Vermerk nach 4.1 bis 4.4 | – |
| Lieferschein als Anhang der Agentur-Bestellung | gebaut (`DispositionAgencyAssignmentsAdapter` → `BuildOrderPaper(…, DeliveryNote, MarkPrinted: false)`) | ab M1 mit Liefermenge wie im Original (`B/clsOrder.cs:3064`) | keine Code-Änderung in der Disposition |

Kein Journal, keine Ablage: Das Original legt diese Papiere nicht ab (nur der WMS-Schein, A09 9). Die
Ablage am Dossier bzw. an der Etappe folgt mit der Dokumentablage (V-12, Reg. A-085).

Ablauf «Drucken» über Modulgrenzen (Paket M2, Befehl `PrintDeliveryNotes`/`PrintOrderSlips`):
(a) Recht, Etappen und Aufträge laden (Repositories des Moduls, ohne Wächter der Maske «Auftrag»);
(b) je Etappe `IOrderPaperBuilder.BuildAsync` (Namen, Dossier, Kunde, Layout über die vorhandenen Ports);
(c) `IPdfMerger.MergeAsync`; (d) mit Vermerk `BuildOrderPaperHandler.MarkPrinted` je Etappe, dann
`Update`; die Klammer `UnitOfWorkBehavior` speichert einmal. Kein fremder Schreibaufruf (Vertrag S-1
erfüllt).

---

## 6. Schnittstellen zu gebauten Modulen

### 6.1 Genutzt, vorhanden

| Was | Wo | Wofür |
|---|---|---|
| `IOrderPaperBuilder.BuildAsync`, `OrderPaperSourceLoader`, `BuildOrderPaperHandler.MarkPrinted` | `O/Application/Papers/` | jedes Papier je Etappe |
| `IOrderPaperDirectory` (Adressen, Benutzer, Länder), `IOrderPrintLayoutSource`, `ICustomerDirectory`, `IDossierDirectory` (P-2), `IDepartmentDirectory` | `O/Application/Papers/`, `O/Application/Common/Ports/` | Namen, Briefkopf, Dossier-Nr., «Dossier aktiv», Bereichsnummer (MS-03) |
| `AmortizationRules.IsMaterial` | `O/Domain/Feedback/AmortizationRules.cs:27` | MS-01 |
| Oberfläche: `departmentsApi.options({ schedulingOnly })` (mit Standorten), `customerApi.optionsByIds`, `addressApi.optionsByIds`, `formatDossierNumber`, `formatOrderNumber`, `orderStatusLabel` | `web/src/features/…`, `web/src/lib/` | Auswahl, Namen, Schreibweisen |

### 6.2 Neu

| Was | Anbieter | Paket |
|---|---|---|
| `IPdfMerger` (PDF aneinanderhängen) | `Helios.Shared.Printing` | M3 |
| `ListEmptyMaterialSlipItems(string? Language)` | Modul Artikel | M3 |
| Port `IEmptySlipItemCatalog` mit Ersatz (leere Liste, Hinweis auf dem Schein) und Adapter | Auftrag → Artikel | M2 (Port und Adapter; die Abfrage liefert M3) |
| Port `IPaperListUsers` mit Ersatz (`null`) und Adapter über `GetUserOption` | Auftrag → Systemverwaltung | M2 (Port und Adapter) |
| `MaterialSlipSettings` aus `Helios:Order:Papers` | Host | M1 (Datensatz), M2 (Lesen im Host) |

### 6.3 Zusammenhang mit Rückmeldung, Tablet, Rechnung, Lager und Dossier

- **Rückmeldung** (RE): «Auftragsdetail rückmelden» zeigt dieselben Materialpositionen (RF-02 = MS-01)
  und schlägt die Liefermenge als «Menge Amort.» vor (RF-03); sie hebt gespeicherte Positionen auf 30
  (RF-09). Ein Lieferschein nach der Rückmeldung senkt nichts (V-02). Keine Änderung an der Rückmeldung.
- **Tablet (XE)**: Die Rückdatei setzt die Liefermenge (XR-28) – danach zeigt der Lieferschein diese
  Mengen. Paket X6 erzeugt nach der Rückmeldung zusätzlich zum unterschriebenen Auftragsschein einen
  unterschriebenen Materialschein, wenn die Etappe Material hat (`P/usp_ORDE_LL_GetOrderForPDF.sql:46-53`;
  Liefermenge der Rückdatei, `P/usp_ORDE_LL_InitOrderTaskDeliveryNotePDF.sql:794-805`). Andockstelle:
  `MaterialSlipFactory.Build(source, signatures)` mit Variante Lieferschein und `MaterialSlipSignatures`
  (8.2); X6 baut nur Aufruf, Ablage und Mail. Die Hindatei an XOR ist vom Materialschein unabhängig.
- **Rechnung**: Verkauf und Miete sind erst ab 21 fakturierbar (RchE R-11; `BillingThresholds.Original`,
  `O/Application/Integration/OrderInvoicingOffers.cs:25-30`). Solange Lager/WMS und Tablet fehlen,
  erreicht Material 21+ nur über den Lieferschein (22) oder die Rückmeldung (30). Frage 2.
- **Lager/WMS** (im Umfang, nicht gebaut): Lagerausgang mit Liefermenge und 21, Scanner-Liste je
  Standort (`P/SDsp_ORDE_GetOrderNoLocation.sql`), WMS-Lieferschein mit Ablage, «Materialschein
  verbuchen» (A13 Zeile 444). Gehört in den Entwurf des Lagers (`docs/geschaeft/lager-entwurf.md`):
  Dort bucht `IWarehouseOrderGateway.RecordDeliveriesAsync` (P-L1, Regel R-L28) Liefermenge und
  Status 21; die Etappen mit gedrucktem Rüstschein (Positionen 20) sind seine Vorlage. «Materialschein
  bearbeiten» nennt der Lager-Entwurf ausdrücklich als eigenen Entwurf (6.7) – das ist dieser.
- **Dossier** (Reg. C-045): Drei Dokumente der Checklisten verweisen auf `Materialschein.lst`
  (Beschreibung zweimal «Rüstschein», einmal «Materialschein»; `EX/tblTextDocument.json`); keines enthält
  «Kundenadresse», der Weg `@IsDelivery = 2` mit Auftrag (`B/clsOrder.cs:1410`) ist damit ungenutzt.
  Wenn das Dossier die Schritte baut, ruft es `BuildOrderPaper(…, PickingSlip, MarkPrinted: true)`.
- **Disposition**: unverändert (Anhang der Agentur-Bestellung siehe 5). Das Zurücksetzen der Sperre
  senkt die Druck-Status 20 bis 26 wieder auf 15 (AE 3.9, wie im Original).

---

## 7. Übernahme der Altdaten

**Nichts Neues zu übernehmen.** Alle Felder aus 3.1 sind mit den Aufträgen (Welle 4, Reg. A-088) und
dem Artikelstamm übernommen; der Entwurf braucht keinen Befehl und keinen Export. Belegt in den
Exporten: `exports/order-tasks.tblOrderTask.sql:23` (`intStatus`), `:48` (`IsReadyForScheduling`),
`:52` (`intCompDepLocID`); `exports/order-positions.tblOrderDetail.sql:26` (`decQtyDelivered`), `:42`
(`intStatus`); `exports/order-task-addresses.tblOrderAddress.sql:36` (`IsOnDeliveryNote`);
`exports/items.tblItem.sql:62` (`IsMultiQty`) – alle unter `H/tools/Helios.LegacyImport/`.

| Alt-Tabelle | Zeilen (Kopf) | übernommen | Befehl (gelaufen) |
|---|---|---|---|
| `tblOrderTask` | 444'405 (`T/tblOrderTask.sql:2`) | 422'101 | `order-tasks` |
| `tblOrderDetail` | 1'389'213 | 1'251'892 | `order-positions` |
| `tblOrderAddress` | 834'845 | 787'028 | `order-task-addresses` |
| `tblItem` | 840 | – | `items` |
| `tblCompanyDepartmentLocation` | 37 | – | `departments` |
| `xst_ContextAccess` (vier Masken) | 22 Rollen-Einträge je Maske | Rollenrechte | `identity` |

Wiederholung nur bei Bedarf, unverändert: `Helios.LegacyImport order-tasks --dir <Export-Ordner>
--tenant <Guid> --report` (Syntax `H/tools/Helios.LegacyImport/Program.cs:55`).

**Prüfabfragen** (der Koordinator führt sie nur lesend aus; erwartete Werte aus `EX/`, Abweichungen
durch die in A-088 genannten nicht übernommenen Zeilen):

```sql
-- Altsystem (lesend)
SELECT OT.intStatus, COUNT(*) FROM tblOrderTask OT
 WHERE OT.dbStatus <> 'D' AND OT.intCompanyID = 1 GROUP BY OT.intStatus;            -- 20: 1, 21: 1'569, 22: 4'690, 26: 196'665
SELECT COUNT(*) FROM tblOrderTask WHERE dbStatus <> 'D' AND ISNULL(intCompDepLocID, 0) <> 0;   -- 0
SELECT OD.intStatus, COUNT(*) FROM tblOrderDetail OD
  JOIN tblItem I ON I.intItemID = OD.intItemID JOIN tblItemGroup G ON G.intItemGrpID = I.intItemGrpID
 WHERE OD.dbStatus <> 'D' AND G.intType IN (1, 3) AND G.IsWarehouseRent = 0 GROUP BY OD.intStatus;  -- 20: 41'849, 21: 2'720, 22: 137'490
SELECT COUNT(*) FROM tblItem I JOIN tblItemGroup G ON G.intItemGrpID = I.intItemGrpID
 WHERE I.dbStatus <> 'D' AND I.IsMultiQty = 1 AND G.intType IN (1, 3) AND G.IsWarehouseRent = 0;  -- 31 (davon 29 aktiv)

-- Helios (lesend)
SELECT status, count(*) FROM orders.order_tasks WHERE NOT is_deleted GROUP BY status ORDER BY status;
SELECT count(*) FROM orders.order_tasks WHERE NOT is_deleted AND location_id IS NOT NULL;      -- 0
SELECT count(*) FROM orders.order_tasks WHERE NOT is_deleted AND is_return;                     -- rund 14'350
SELECT status, count(*) FROM orders.order_positions
 WHERE NOT is_deleted AND group_type_number IN (1, 3) AND NOT is_warehouse_rent GROUP BY status;
SELECT count(*) FROM item.items i JOIN item.groups g ON g.id = i.group_id
 WHERE NOT i.is_deleted AND i.is_active AND i.print_on_empty_material_slip
   AND g.type_number IN (1, 3) AND NOT g.is_warehouse_rent;                                     -- 29
```

**Einstellungen** (keine Übernahme, Vorgabe im Code und in `appsettings.json`, Abschnitt
`Helios:Order:Papers`): `OrderedQuantityDepartmentNumbers` = [305, 307], `FormNumber` = «FM-062»,
`FormEdition` = «00/17.01.2012», `CompanyName` = Name der Firma wie auf dem heutigen Formular (trägt
der Koordinator ein; leer = mittlere Spalte ohne Beschriftung).

**Nicht übernommen:** Druckernamen der Benutzer (`tblUserCompany.strPrinter1..3`, `T/tblUserCompany.sql:13-15`;
kein Direktdruck), Lieferschein-PDF des WMS an der Etappe (`tblDocument`, Schema-Tabelle 64; folgt mit der
Dokumentablage), Scanner-Protokolle (`xst_trtScannerMove`; Lager/WMS).

---

## 8. Baupakete

### 8.1 Übersicht

(Gesamtplan 4) Nicht gleichzeitig: M1 → PS in Welle W1; M3 → PZ in W3 (der Ordner `…Item.Application/Items/` ist in
W1 und W2 belegt); M2 → PL und M4 → PO in W4 (`O/Domain/Orders/` und `O/Application/Common/Ports/` sind in W1 und W2
belegt). Ordner und Signaturen bleiben.

Vier Pakete für vier gleichzeitig arbeitende Agenten; alle beginnen sofort und programmieren gegen die
Signaturen aus 8.2 bis 8.5. `O/X/` = `src/Modules/Helios.Modules.Order/Helios.Modules.Order.X/`,
`OT/` = `tests/Helios.Modules.Order.Tests/`.

| Nr. | Paket | Eigene Ordner und Dateien (nur diese) | Voraussetzung |
|---|---|---|---|
| M1 | **Materialschein (Papier):** Regeln, Layout, Fabrik für Rüst-, Liefer- und leeren Schein; Lader und Vermerk berichtigen (N-01 bis N-05); Andockstelle X6 | neu `O/Domain/Papers/**`, neu `O/Application/Papers/MaterialSlips/**`; geändert die Dateien direkt in `O/Application/Papers/` (`OrderPaperKind.cs`, `OrderPaperFactory.cs`, `OrderPaperBuilder.cs`, `OrderPaperCommands.cs`, `OrderPaperSource.cs`, `OrderPaperRegistration.cs`); Tests neu `OT/Papers/**`, geändert `OT/Extras/OrderPaperTests.cs`, `OT/Extras/OrderPaperTestDoubles.cs`, `tests/Helios.Api.Tests/Integration/Order/Papers/OrderPaperSampleTests.cs` | – |
| M2 | **Listen und Druckaufträge (Server):** Lesesicht, drei Listen, Speichern, drei Druckbefehle, Fähigkeiten, Rechte, Controller, zwei Ports mit ihren Adaptern und das Lesen der Einstellungen im Host | neu `O/Domain/PaperLists/**`, `O/Infrastructure/Persistence/PaperLists/**`, `O/Application/PaperLists/**`, `O/Application/Common/Ports/EmptySlipItemCatalog.cs`, `O/Application/Common/Ports/PaperListUsers.cs`, `O/Api/OrderPaperListsController.cs`, `src/Helios.Api/Integration/Order/PaperLists/**`; geändert `O/Domain/Orders/OrderTask.cs` (nur `SetLocation`); Tests `OT/PaperLists/**` (eigene Testdoubles, nicht die von M1), `tests/Helios.Api.Tests/Integration/Order/PaperLists/**` | Signaturen M1, M3 |
| M3 | **Zulieferungen:** PDF aneinanderhängen; Abfrage des Artikelstamms | neu `src/Helios.Shared/Helios.Shared.Application/Printing/IPdfMerger.cs`, `src/Helios.Shared/Helios.Shared.Printing/PdfMerger.cs`, `src/Modules/Helios.Modules.Item/Helios.Modules.Item.Application/Items/EmptyMaterialSlipItemQueries.cs`; Tests `tests/Helios.Shared.Printing.Tests/Merging/**`, `tests/Helios.Modules.Item.Tests/Items/EmptyMaterialSlipItemQueriesTests.cs` | – |
| M4 | **Oberfläche:** vier Masken, API-Aufrufe, Bezeichnungen der Druck-Status | neu `web/src/features/order/papers/**`; geändert `web/src/lib/orderStatus.ts`, `web/src/features/order/orders/papers/orderPaperApi.ts` (die zwei Texte der Materialscheine; auf Wunsch der PDF-Abruf über `papers/pdfFetch.ts`, Verhalten unverändert) | Routen und Datensätze M2 (8.3) |

M1 und M3 hängen von keinem anderen Paket ab; M2 braucht beide (Merger, Leerschein-Erzeugung,
Vermerk, `MaterialSlipSettings`); M4 braucht M2. Die Adapter im Host gehören deshalb zu M2 (sie
setzen dessen Ports um), nicht zu M3. **Zuerst** zusammengeführt werden M3 und M1 (beliebige
Reihenfolge), dann M2, dann M4. **Erster nutzbarer Stand:** M1 allein
(richtige Rüst- und Lieferscheine aus der Maske «Auftrag» und für die Agentur-Bestellung). **Voller
Stand:** M1 bis M4 = die vier Masken im Menü.

### 8.2 Signaturen M1

```csharp
// O/Domain/Papers/MaterialSlipRules.cs                    namespace Helios.Modules.Order.Domain.Papers
public enum MaterialSlipVariant { Picking = 1, Delivery = 2, Blank = 3 }

public static class MaterialSlipRules
{
    public static bool IsMaterial(PriceLineKind kind);                                    // MS-01 (Sales, Rent)
    public static decimal? PrintedQuantity(MaterialSlipVariant variant, bool showOrderedQuantity,
        decimal quantity, decimal deliveredQuantity);                                     // MS-02; null = Zeile entfällt
    public static string KindSuffix(PriceLineKind kind);                                  // MS-04: " (V)", " (M)"
    public static int LeftColumnRows(int lineCount);                                      // MS-05: (n + 1) / 2
    public static string Title(MaterialSlipVariant variant, bool isReturn);               // MS-06
    public static decimal? DurationHours(TimeOnly? depotFrom, TimeOnly? depotTo, decimal breakHours); // MS-09
    public static string TimeFrame(TimeOnly? depotFrom, TimeOnly? customerFrom, string dateTimeText);  // MS-10 (ohne Depot-Zeit: dateTimeText)
    public static int? PositionStatusAfterPrint(MaterialSlipVariant variant);             // V-01: 20, 22, null
    public static int? TaskStatusAfterPrint(MaterialSlipVariant variant);                 // V-01: null, 22, null
}

// O/Application/Papers/MaterialSlips/            namespace Helios.Modules.Order.Application.Papers.MaterialSlips
public sealed record MaterialSlipSettings(IReadOnlyList<int> OrderedQuantityDepartmentNumbers, string FormNumber, string FormEdition, string CompanyName)
{
    public const string SectionName = "Helios:Order:Papers";
    public static MaterialSlipSettings Original { get; } = new([305, 307], "FM-062", "00/17.01.2012", string.Empty);
    public bool ShowsOrderedQuantity(int departmentNumber);
}
public sealed record MaterialSlipCatalogItem(Guid ItemId, string Number, string Name, PriceLineKind Kind);
public sealed record MaterialSlipLine(Guid? PositionId, string ItemText, decimal? Quantity);
public sealed record MaterialSlipRow(MaterialSlipLine? Left, MaterialSlipLine? Right);
/// Andockstelle Paket X6: Unterschriften der Rückdatei (Bilder PNG/JPEG) und Namen der Unterzeichner.
public sealed record MaterialSlipSignatures(PrintImage? SenderImage, string SenderName, PrintImage? RecipientImage, string RecipientName);

public static class MaterialSlipVariants
{
    public static MaterialSlipVariant? From(OrderPaperKind kind);   // PickingSlip → Picking, DeliveryNote → Delivery, sonst null
}
public static class MaterialSlipLayout
{
    public static IReadOnlyList<MaterialSlipLine> Lines(MaterialSlipVariant variant, bool showOrderedQuantity, IEnumerable<OrderPosition> positions);
    public static IReadOnlyList<MaterialSlipLine> CatalogueLines(IEnumerable<MaterialSlipCatalogItem> items);   // ohne « (V)»/« (M)» (MS-04), nach Name
    public static IReadOnlyList<MaterialSlipRow> Pair(IReadOnlyList<MaterialSlipLine> lines);
}
public static class MaterialSlipFactory
{
    /// Rüst- oder Lieferschein einer Etappe (source.Kind PickingSlip/DeliveryNote, genau eine Etappe).
    public static OrderPaperDocument Build(OrderPaperSource source, MaterialSlipSignatures? signatures = null);
    /// Leerer Schein ohne Auftrag.
    public static OrderPaperDocument BuildBlank(IReadOnlyList<MaterialSlipCatalogItem> items, MaterialSlipSettings settings, DateOnly printedOn);
    /// Die Positionen, die der Schein druckt (Grundlage des Vermerks V-01, V-02).
    public static IReadOnlyList<OrderPosition> PrintedPositions(OrderPaperSource source);
}
```

Änderungen an bestehenden Dateien in `O/Application/Papers/` (Signaturen, die andere Pakete und die
Disposition benutzen, **bleiben unverändert**: `BuildOrderPaper`, `OrderPaperKind`-Werte und -Kürzel,
`OrderPaperPdf`, `IOrderPaperBuilder.BuildAsync`, `BuildOrderPaperHandler.MarkPrinted`):

| Datei | Änderung |
|---|---|
| `OrderPaperSource.cs` | neu `public bool ShowOrderedQuantity { get; init; }`, `public MaterialSlipSettings MaterialSlipSettings { get; init; } = MaterialSlipSettings.Original;` und `public string? SourceDossierNumber { get; init; }` (Dossier-Nr. des Referenzauftrags, nur wenn er zu einem anderen Dossier gehört; MS-07) |
| `OrderPaperBuilder.cs` | `OrderPaperSourceLoader` erhält im Konstruktor zusätzlich `IDepartmentDirectory departments` und `MaterialSlipSettings materialSlipSettings` und setzt die drei Felder (MS-03 über `departments.GetAsync(order.DepartmentId)` → `Number`, Hinweis ohne Systemverwaltung; MS-07: `DossierId` des schon geladenen Referenzauftrags über `IDossierDirectory.GetAsync`). `IOrderPaperBuilder` erhält `Task<Result<OrderPaperPdf>> BuildBlankMaterialSlipAsync(Guid? departmentId, IReadOnlyList<MaterialSlipCatalogItem> items, CancellationToken cancellationToken);` (Layout `GetAsync(departmentId ?? Guid.Empty)` – der Adapter nimmt dann die Vorgabe der Firma –, Druckdatum aus `IDateTimeProvider`, Dateiname «Materialschein-leer.pdf»); `OrderPaperBuilder` erhält dazu im Konstruktor `MaterialSlipSettings` und `IDateTimeProvider`. Es gibt keine weitere Umsetzung von `IOrderPaperBuilder` (auch in den Tests nicht); die Konstruktoraufrufe in `OT/Extras/OrderPaperTests.cs:49-50` passt M1 an |
| `OrderPaperFactory.cs` | `Build` gibt für `PickingSlip`/`DeliveryNote` sofort `MaterialSlipFactory.Build(source)` zurück (eigenes Dokument: ohne Adressfenster, eigene Infozeilen nach 4.2, Dateiname wie bisher «Rüstschein-<Auftrag>-M<n>.pdf» bzw. «Lieferschein-…»); `MaterialSlip`, `_materialGroups` und `MaterialPositions` entfallen; `AddressLines`, `AddressKindLabel` und `OrderPaperFormat` darf `MaterialSlipFactory` mitbenutzen (gleiche Assembly) |
| `OrderPaperCommands.cs` | `MarkPrinted` nimmt `MaterialSlipFactory.PrintedPositions(source)` (N-03); Signatur unverändert `internal static List<string> MarkPrinted(OrderPaperKind kind, OrderTask task, OrderPaperSource source, IOrderPositionRepository positions)` |
| `OrderPaperKind.cs` | Kommentare der Papiere 2 und 3; `TaskStatusAfterPrint`/`PositionStatusAfterPrint` über `MaterialSlipRules` |
| `OrderPaperRegistration.cs` | `services.TryAddSingleton(MaterialSlipSettings.Original);` in `AddOrderExtras` |

### 8.3 Signaturen M2

```csharp
// O/Domain/Orders/OrderTask.cs (eine Methode dazu)
/// Standort des Bereichs; unabhängig vom Status (L-05).
public void SetLocation(Guid? locationId) => LocationId = OrderValues.OptionalId(locationId);

// O/Domain/PaperLists/IOrderPaperListReader.cs                namespace Helios.Modules.Order.Domain.PaperLists
public sealed record MaterialSlipTaskCriteria(bool ByLocation, Guid? SchedulingDepartmentId, Guid? ResponsibleUserId, DateOnly DateFrom, DateOnly DateTo); // L-02, L-03
public sealed record DeliveryNoteTaskCriteria(DateOnly Date, Guid? SchedulingDepartmentId, bool PrintedOnly);                                  // L-07
public sealed record OrderSlipTaskCriteria(DateOnly Date, Guid? SchedulingDepartmentId, int StatusFrom, int StatusTo, bool RequiresAssignment); // L-09, L-10; immer ShowInScheduling
public sealed record PaperTaskRecord(Guid TaskId, Guid OrderId, int OrderNumber, int TaskNumber, string TaskName, int TaskStatus,
    DateOnly DateFrom, TimeOnly? DepotTimeFrom, Guid? LocationId, Guid? CustomerId, Guid? CustomerAddressId, Guid? DossierId, bool HasPrintedMaterial);
public sealed record PaperTaskPage(IReadOnlyList<PaperTaskRecord> Items, int TotalCount);
public interface IOrderPaperListReader
{
    Task<PaperTaskPage> ListMaterialSlipTasksAsync(MaterialSlipTaskCriteria criteria, int skip, int take, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PaperTaskRecord>> ListDeliveryNoteTasksAsync(DeliveryNoteTaskCriteria criteria, int take, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PaperTaskRecord>> ListOrderSlipTasksAsync(OrderSlipTaskCriteria criteria, int take, CancellationToken cancellationToken = default);
}
// Umsetzung: O/Infrastructure/Persistence/PaperLists/OrderPaperListReader.cs (internal sealed, AsNoTracking, Mandanten- und
// Löschfilter des Modells wie OrderFeedbackReader); Material als EXISTS auf order_positions mit group_type_number IN (1, 3)
// AND NOT is_warehouse_rent (für «Materialschein drucken» zusätzlich status >= 15 bzw. mit PrintedOnly >= 22);
// Etappe nach L-06/L-08/L-09 sortiert; take = PaperListLimits.MaxDayRows + 1 erkennt das Abschneiden (L-13);
// Registrierung AddOrderPaperListReader() in OrderPaperListRegistration.cs (internal static wie OrderFeedbackRegistration).

// O/Application/Common/Ports/EmptySlipItemCatalog.cs
public interface IEmptySlipItemCatalog
{
    bool IsAvailable { get; }
    Task<Result<IReadOnlyList<EmptySlipItem>>> ListAsync(string language, CancellationToken cancellationToken);
}
public sealed record EmptySlipItem(Guid ItemId, string Number, string Name, PriceLineKind Kind);
public sealed class UnavailableEmptySlipItemCatalog : IEmptySlipItemCatalog;   // Ok(leer); der Schein meldet «Artikelstamm nicht angeschlossen»

// O/Application/Common/Ports/PaperListUsers.cs
public interface IPaperListUsers
{
    bool IsAvailable { get; }
    Task<Guid?> GetDepartmentIdAsync(Guid userId, CancellationToken cancellationToken);
}
public sealed class UnavailablePaperListUsers : IPaperListUsers;              // null

// O/Application/PaperLists/                          namespace Helios.Modules.Order.Application.PaperLists
public static class PaperListPermissions
{
    public const string MaterialSlipsPrefix = "order.materialslips", MaterialSlipsView = "order.materialslips.view", MaterialSlipsEdit = "order.materialslips.edit";
    public const string DeliveryNotesPrefix = "order.deliverynotes", DeliveryNotesView = "order.deliverynotes.view", DeliveryNotesEdit = "order.deliverynotes.edit";
    public const string EmptyMaterialSlipsPrefix = "order.emptymaterialslips", EmptyMaterialSlipsView = "order.emptymaterialslips.view";
    public const string OrderSlipsPrefix = "order.orderslips", OrderSlipsView = "order.orderslips.view", OrderSlipsEdit = "order.orderslips.edit";
    public const string SetLocation = "disposition.board.edit";      // R-02 (Recht der Tafel; nur als Text, kein Verweis auf das Modul)
}
public static class PaperListLimits { public const int MaxRangeDays = 31, PageSize = 100, MaxDayRows = 500, MaxSaveRows = 500, MaxPrintTasks = 100, MaxCopies = 50; }
public static class OrderSlipSelection { public static (int From, int To, bool RequiresAssignment) StatusRange(bool copy, bool notScheduled); } // L-10

public enum MaterialSlipMode { Ready = 1, Location = 2 }
public sealed record ListMaterialSlipTasks(MaterialSlipMode Mode, Guid? SchedulingDepartmentId, DateOnly DateFrom, DateOnly? DateTo, int Page = 1, int PageSize = PaperListLimits.PageSize)
    : IQuery<PagedResult<MaterialSlipTaskDto>>;
public sealed record MaterialSlipTaskDto(Guid TaskId, Guid OrderId, int OrderNumber, int TaskNumber, string TaskName, Guid? CustomerId,
    DateOnly DateFrom, TimeOnly? DepotTimeFrom, int Status, bool IsReady, Guid? LocationId);
public sealed record MaterialSlipTaskChange(Guid TaskId, bool MarkReady, Guid? LocationId);
public sealed record SaveMaterialSlipTasks(MaterialSlipMode Mode, IReadOnlyList<MaterialSlipTaskChange> Changes) : ICommand<MaterialSlipSaveResult>;
public sealed record MaterialSlipSaveResult(int Changed, int Unchanged, IReadOnlyList<string> Warnings);

public sealed record ListDeliveryNoteTasks(DateOnly Date, Guid? SchedulingDepartmentId, bool Copy) : IQuery<PaperTaskListDto>;
public sealed record ListOrderSlipTasks(DateOnly Date, Guid? SchedulingDepartmentId, bool Copy, bool NotScheduled) : IQuery<PaperTaskListDto>;
public sealed record PaperTaskRowDto(Guid TaskId, Guid OrderId, int OrderNumber, int TaskNumber, long? DossierNumber, DateOnly DateFrom,
    TimeOnly? DepotTimeFrom, Guid? CustomerId, Guid? CustomerAddressId, int Status, bool IsPrinted);
public sealed record PaperTaskListDto(IReadOnlyList<PaperTaskRowDto> Rows, bool IsTruncated, IReadOnlyList<string> Warnings);

public sealed record PrintDeliveryNotes(IReadOnlyList<Guid> TaskIds, bool MarkPrinted) : ICommand<OrderPaperPdf>;   // Kind DeliveryNote
public sealed record PrintOrderSlips(IReadOnlyList<Guid> TaskIds, bool MarkPrinted) : ICommand<OrderPaperPdf>;      // Kind OrderSlip
public sealed record PrintEmptyMaterialSlips(int Copies) : IQuery<OrderPaperPdf>;
public sealed record GetPaperListCapabilities : IQuery<PaperListCapabilitiesDto>;
public sealed record PaperListCapabilitiesDto(bool CanMarkReady, bool CanSetLocation, Guid? OwnDepartmentId, bool IsDepartmentFixed,
    bool Dossiers, bool EmptySlipItems);

// O/Application/PaperLists/PaperListRegistration.cs
public static IServiceCollection AddOrderPaperLists(this IServiceCollection services);
// TryAddScoped<IEmptySlipItemCatalog, UnavailableEmptySlipItemCatalog>(); TryAddScoped<IPaperListUsers, UnavailablePaperListUsers>();

// src/Helios.Api/Integration/Order/PaperLists/        namespace Helios.Api.Integration.Order.PaperLists
internal sealed class EmptySlipItemCatalogAdapter(ISender sender) : IEmptySlipItemCatalog;   // ListEmptyMaterialSlipItems (M3); Kind = PriceLineKinds.FromItemGroup(GroupTypeNumber, IsWarehouseRent)
internal sealed class PaperListUsersAdapter(ISender sender) : IPaperListUsers;               // GetUserOption(userId).DepartmentId, wie DispositionNamesAdapter
internal static class OrderPaperConfiguration { public static MaterialSlipSettings Read(IConfiguration configuration); } // Abschnitt Helios:Order:Papers, fehlender Wert = Original; ungültige Bereichsnummer → InvalidOperationException (Muster OrderFeedbackConfiguration)
```

Routen (`O/Api/OrderPaperListsController.cs`, `[Route("api/v1/order/paper-lists")]`, Routennamen
`OrderPaperLists.<Name>`; PDF-Antworten mit den Kopfzeilen von `OrderPapersController`):

| Methode und Route | Befehl/Abfrage |
|---|---|
| `GET capabilities` | `GetPaperListCapabilities` |
| `GET material-slips?mode=&departmentId=&from=&to=&page=&pageSize=` | `ListMaterialSlipTasks` |
| `PUT material-slips` (Rumpf `{ mode, changes }`) | `SaveMaterialSlipTasks` |
| `GET delivery-notes?date=&departmentId=&copy=` | `ListDeliveryNoteTasks` |
| `POST delivery-notes/preview`, `POST delivery-notes/print` (Rumpf `{ taskIds }`) | `PrintDeliveryNotes` mit `MarkPrinted` false/true |
| `GET order-slips?date=&departmentId=&copy=&notScheduled=` | `ListOrderSlipTasks` |
| `POST order-slips/preview`, `POST order-slips/print` | `PrintOrderSlips` |
| `GET empty-material-slip?copies=` | `PrintEmptyMaterialSlips` |

Handler der Druckbefehle nach Abschnitt 5; Dateiname «Lieferscheine-<Datum>.pdf» bzw.
«Auftragsscheine-<Datum>.pdf», bei einer Etappe der Name des einzelnen Papiers. `PrintEmptyMaterialSlips`:
Recht prüfen, 1 ≤ Kopien ≤ 50, Bereich des Benutzers über `IPaperListUsers`, Artikel über
`IEmptySlipItemCatalog.ListAsync("de")` → `MaterialSlipCatalogItem`, ein Exemplar mit
`IOrderPaperBuilder.BuildBlankMaterialSlipAsync`, dann `IPdfMerger.MergeAsync` mit n Kopien desselben
Inhalts. `ListMaterialSlipTasks` in der Ansicht Bereitstellen setzt `ResponsibleUserId` = angemeldeter
Benutzer; `GetPaperListCapabilities` liefert `OwnDepartmentId` über `IPaperListUsers` und
`IsDepartmentFixed` = kein Administrator und eigener Bereich bekannt (L-12).

### 8.4 Signaturen M3

```csharp
// src/Helios.Shared/Helios.Shared.Application/Printing/IPdfMerger.cs     namespace Helios.Shared.Application.Printing
/// Hängt PDF-Dateien in der gegebenen Reihenfolge aneinander (jede behält ihre Seitenzahlen).
/// Höchstens 200 Dateien und 50 MB; leere Liste oder unlesbare Datei: PrintDocumentException mit deutscher Meldung.
/// Das Ergebnis trägt den Titel und als Ersteller «Helios ERP».
public interface IPdfMerger
{
    Task<RenderedPdf> MergeAsync(IReadOnlyList<byte[]> pdfs, string title, CancellationToken cancellationToken = default);
}
// src/Helios.Shared/Helios.Shared.Printing/PdfMerger.cs: internal sealed class PdfMerger : IPdfMerger (PDFsharp: Import-Modus, Seiten übernehmen)

// src/Modules/Helios.Modules.Item/Helios.Modules.Item.Application/Items/EmptyMaterialSlipItemQueries.cs
/// Anmeldung genügt (Auswahl-Abfrage). MS-11; Sprache wie SearchItemOptionsHandler; sortiert nach Bezeichnung.
public sealed record ListEmptyMaterialSlipItems(string? Language = null) : IQuery<IReadOnlyList<ItemOptionDto>>;
```

Die Abfrage des Artikelstamms sucht über das vorhandene `IItemRepository.SearchAsync` zweimal (Art 1
und Art 3) mit `new ItemSearchCriteria(Text: null, IsActive: true, GroupId: null, CategoryId: null,
GroupTypeNumber: 1 bzw. 3, ExcludeHelperItems: false, Skip: 0, Take: 1000)` (das Original prüft keine
Hilfsartikel), behält `PrintOnEmptyMaterialSlip` und lässt Lagermiete weg (Gruppen über
`IItemGroupRepository.ListAsync`, Abbildung `ToOption` wie `SearchItemOptionsHandler`,
`Item.Application/Items/ItemQueries.cs:139-171`); keine Änderung am Repository. Die Adapter im Host
(8.3) baut M2.

### 8.5 M4: Oberfläche

| Datei | Inhalt |
|---|---|
| `web/src/features/order/papers/paperListApi.ts` | Aufrufe der Routen aus 8.3, Typen nach den Datensätzen, Schlüssel für TanStack Query, Rechte-Konstanten `paperListPermissions` (Präfixe 4.5), PDF-Abruf (Muster `fetchOrderPaper` in `web/src/features/order/orders/papers/orderPaperApi.ts:76-120`: Kopfzeilen `X-Helios-Warnings`, `X-Helios-Page-Count`, Zeitlimit 60 s; der gemeinsame Teil darf nach `web/src/features/order/papers/pdfFetch.ts` wandern, `orderPaperApi.ts` nutzt ihn dann, ohne sein Verhalten zu ändern) |
| `MaterialSlipMaintainPage.tsx` | «Materialschein bearbeiten» nach 2.1/2.5; ungespeicherte Änderungen über `onDirtyChange`; Speichern sendet nur geänderte Zeilen |
| `DeliveryNotePrintPage.tsx` | «Materialschein drucken» nach 2.2/2.5 |
| `EmptyMaterialSlipPage.tsx` | «Materialschein (leer) drucken» nach 2.3/2.5 |
| `OrderSlipPrintPage.tsx` | «Auftragsscheine drucken» nach 2.4/2.5; Bereich aus `capabilities` vorbelegt und bei `isDepartmentFixed` gesperrt |
| `web/src/lib/orderStatus.ts` | feste Bezeichnungen gehen der Typenliste vor: 20 «Material bereitgestellt», 21 «Lagerausgang gebucht», 22 «Lieferschein gedruckt», 26 «Auftragsschein gedruckt» (F-Ms-14) |
| `web/src/features/order/orders/papers/orderPaperApi.ts` | Text des Vermerks: Rüstschein «Die Materialpositionen (Verkauf und Miete ohne Lagermiete) erhalten den Status 20.», Lieferschein «Die gedruckten Materialpositionen und die Bestellung erhalten den Status 22.» |

Rechte liest jede Maske mit `useAuth().hasPermission` (Muster `PaperMenu.tsx:43-44`): ohne `.edit`
sind Speichern und Drucken ausgeblendet, die Vorschau bleibt. `capabilities` liefert nur, was die
Rechte nicht sagen (Ansicht Standort, eigener Bereich, Anschluss von Dossier und Artikelstamm).
Prüfung `npx --no-install tsc --noEmit` im Ordner `web/`.

### 8.6 Gemeinsame Dateien (Zeilen im Bericht, eingetragen bei der Zusammenführung)

| Datei | Zeile | Paket |
|---|---|---|
| `O/Infrastructure/DependencyInjection.cs` | `services.AddOrderPaperListReader();` und `services.AddOrderPaperLists();` | M2 |
| `…SystemAdmin.Application/Navigation/MenuCatalog.cs` | `["DeliveryNoteMaintain"] = "order.materialslips",` · `["PrintNoteOfMaterial"] = "order.deliverynotes",` · `["PrintEmptyNoteOfMaterial"] = "order.emptymaterialslips",` · `["PrintOrderPapers"] = "order.orderslips",` | M2 |
| `src/Helios.Shared/Helios.Shared.Printing/PrintingServiceCollectionExtensions.cs` | `services.TryAddSingleton<IPdfMerger, PdfMerger>();` in `AddHeliosPrinting` | M3 |
| `src/Helios.Api/Integration/IntegrationRegistration.cs` (Block Auftrag) | `services.Replace(ServiceDescriptor.Scoped<IEmptySlipItemCatalog, EmptySlipItemCatalogAdapter>());` · `services.Replace(ServiceDescriptor.Scoped<IPaperListUsers, PaperListUsersAdapter>());` · `services.Replace(ServiceDescriptor.Singleton(OrderPaperConfiguration.Read(configuration)));` (dazu `using Helios.Api.Integration.Order.PaperLists;`) | M2 |
| `src/Helios.Api/appsettings.json` | Abschnitt `Helios:Order:Papers` (7) | M2 |
| `web/src/app/screens.tsx` | `['DeliveryNoteMaintain', { component: MaterialSlipMaintainPage }],` · `['PrintNoteOfMaterial', { component: DeliveryNotePrintPage }],` · `['PrintEmptyNoteOfMaterial', { component: EmptyMaterialSlipPage }],` · `['PrintOrderPapers', { component: OrderSlipPrintPage }],` | M4 |
| Migration | keine | – |

### 8.7 Tests je Paket

- M1: 4.8; Rüstschein mit Lagermiete, Fremdadresse ohne Kennzeichen, Verkauf mit 0 → Inhalt und
  Vermerk; Lieferschein 303/305; Rücknahme; leerer Schein mit 29 Artikeln und mit leerem Katalog;
  `OrderPaperSampleTests` erzeugt weiterhin ein gültiges PDF.
- M2: jede Regel L-01 bis L-13 mit einem Leser im Speicher; Speichern hebt nur an, Standort ohne
  Statusprüfung, Recht R-02/R-03; Druck: Reihenfolge, gemeinsames PDF (Attrappe `IPdfMerger`), Vermerk
  nur mit `print`, Abbruch ohne Vermerk, übergangene Etappen, Grenze 100; L-12 mit Attrappe
  `IPaperListUsers`; die beiden Adapter nach Muster `UserNameLookupAdapterTests`;
  `OrderPaperConfiguration` mit leerem, vollem und ungültigem Abschnitt.
- M3: Merger mit 1, 3 und 201 Dateien, unlesbare Datei; Artikelabfrage (aktiv, Art, Lagermiete,
  Hilfsartikel bleiben, Sprache).
- M4: Typprüfung.

---

## 9. Weggelassen und Abweichungen

### 9.1 Weggelassen (Stil Register D)

| Nr. | Bereich | Was | Begründung | Status |
|---|---|---|---|---|
| W-Ms-01 | Materialschein | Offener Mietsaldo und Verkaufsrest der «Rücknahme» (Spalte «Mietartikel Saldo Offen», dazu die bestellte statt der gelieferten Menge für diese Artikel) | Nur bei «Rücknahme» gefüllt (`P/…DeliveryNote.sql:632-735`); das Kennzeichen hat keine Oberfläche und ist seit 2022 nicht mehr gesetzt (`EX/tblOrderTask.json`); braucht das nicht gebaute Mietkonto. Der Titel «Rücknahme» bleibt. | vorgesehen |
| W-Ms-02 | Materialschein | Variante «Material mit Kundenadresse» aus dem Dossier (`@IsDelivery = 2` mit Auftrag); Vorlage `MaterialscheinLogo.lst` | Kein Dokument der Checklisten nennt «Kundenadresse» (6.3); `MaterialscheinLogo.lst` steht nur im Code (`B/clsOrder.cs:1407`), die Vorlage fehlt in `TPL/` | vorgesehen |
| W-Ms-03 | Auftragsscheine | `Auftragsschein_v2.lst`, `AuftragsscheinAlleMitDetail.lst`, Zusatzergebnisse der Prozedur | Fine Art vorerst nicht; Weg nie aufgerufen; Vorlage liest sie nicht (2.4) | vorgesehen |
| W-Ms-04 | Druckmasken | Filter «Sparte» | im Original auskommentiert (L-11) | vorgesehen |
| W-Ms-05 | Druckmasken | Direktdruck auf den Benutzerdrucker, Papierschächte, Endlospapier der Bereiche 305/307, List-&-Label-Designer | PDF statt Drucker (Druckgrundlage 5; `P/…DeliveryNote.sql:322`; A29 3.1 «Papier») | vorgesehen |
| W-Ms-06 | alle vier Masken | Banner mit «Drucken» und Bearbeiten-Schaltern, Bearbeiten-Menü, «Abbrechen», Init-Schritt `SetPrinting` der Druckmasken, ungenutzte Statusliste und Sparten in «bearbeiten» | ohne Wirkung bzw. Funktion des Browsers und des Rahmens (Reg. D-007; 2.1, 2.2, 2.4) | vorgesehen |
| W-Ms-07 | Materialschein | Bemerkungstext des Bereichs nur auf der letzten Seite (`strDocLongNotice`) | Briefkopf und Fuss kommen aus dem Drucklayout; der gebaute Auftragsschein führt ihn ebenfalls nicht | vorgesehen |
| W-Ms-08 | Etappenadresse | Kennzeichen «Materialschein» | ohne Wirkung im Original (F-Ms-12); bleibt vorerst in der Maske «Auftrag», Entfernen mit deren nächstem Paket | Kandidat |
| W-Ms-09 | Materialschein, Auftragsschein | Strichcode «Auftrag-M n» bzw. «Auftrag-n» (CODE128) | Druckgrundlage 5; die Nummer steht als Text da; Frage 3 | vorgesehen bis zur Antwort |

### 9.2 Abweichungen (Stil Register A)

| Nr. | Bereich | Original | Nachbau |
|---|---|---|---|
| A-Ms-01 | Vier Masken | List & Label, Druck auf den Benutzerdrucker, Vorschau vermerkt | PDF mit Drucklayout; mehrere Etappen in einem PDF; Vorschau ohne Wirkung, «Drucken» vermerkt (V-03) |
| A-Ms-02 | Rüst- und Lieferschein | (Nachbau Welle 3: Lagermiete, gefilterte Adressen, alle Positionen vermerkt, einspaltig) | wie das Original: ohne Lagermiete, alle Adressen, nur gedruckte Zeilen vermerkt, zweispaltig, Menge nach MS-02; Transportgut auch auf dem Lieferschein (F-Ms-01) |
| A-Ms-03 | Lieferschein | feste Bereiche 11/14 zeigen die bestellte Menge | Einstellung `OrderedQuantityDepartmentNumbers`, vorbelegt 305, 307 |
| A-Ms-04 | Materialschein (leer) | Kopf fest Bereich 303, Kopien wirkungslos, auch inaktive Artikel | Drucklayout des Benutzerbereichs, n Kopien (höchstens 50), nur aktive Artikel |
| A-Ms-05 | Materialschein bearbeiten | feste Rolle 12, Status ohne Vergleich, alle Zeilen gesendet, Datum offen | Rechte R-02/R-03, nur anheben, nur geänderte Zeilen, Zeitraum Pflicht (≤ 31 Tage), Bereich Pflicht für Standort |
| A-Ms-06 | Druckmasken | Datum abschaltbar (alle Tage), Liste ungeordnet, ohne Grenze | Tag Pflicht (Vorgabe heute), feste Ordnung, 500 Zeilen, 100 Etappen je Druck; Spalte «gedruckt» neu |
| A-Ms-07 | Auftragsscheine drucken | «nicht disponierte» werden 26 | 26 nur ab 25 (gebaut, Reg. A-085) |
| A-Ms-08 | Status 20 und 21 | Bezeichnung aus Liste 1092 (21 «Auftrag bestätigt», 20 leer) | 20 «Material bereitgestellt», 21 «Lagerausgang gebucht» |
| A-Ms-09 | Materialschein, Kopf | Titel im Agentur-Anhang = Dateiname; Zeitrahmen «… h ab Dispo,  h vor Ort» ohne Kunden-Zeit; «Auftraggeber» ohne Auftragsadresse leer | «Lieferschein»; «06:30 h ab Dispo»; Adresse des Debitors (MS-06, MS-10, An-05) |

Annahmen: **An-01** Zeilentext aus der Momentaufnahme der Position (wie alle Papiere des Nachbaus).
**An-02** nur aktive Artikel auf dem leeren Schein. **An-03** Grenzen 500 Zeilen je Tag, 100 Etappen
je Druck, 50 Kopien. **An-04** Formularnummer, Ausgabestand und Firmenname als Einstellung.
**An-05** «Auftraggeber» ohne Auftragsadresse: Adresse des Debitors (Original: leer), wie der Lader
es für alle Papiere tut (`O/Application/Papers/OrderPaperBuilder.cs:172`). **An-06** Die Bereichsauswahl
der Druckmasken zeigt nur Dispositionsbereiche (2.5).

---

## 10. Fragen an den Auftraggeber

(Gesamtplan 6) Zusammengeführt: 1 → G-9, 2 → G-2, 3 → G-3.

1. **Wird «Materialschein bearbeiten» benutzt?** In 422'726 Etappen ist nie ein Standort gesetzt, der
   Status 20 an einer Etappe kommt einmal vor (2016, vor Entstehen der Maske 2018), und die
   Scanner-Liste je Standort benutzt keine bekannte Scanner-App (A30 Zeile 284). **Vorläufig:** gebaut
   mit beiden Ansichten (klein); bei «nein» entfällt die Maske samt Paket-Anteil in M2 und M4.
2. **Lieferschein: gelieferte oder bestellte Menge?** Heute zeigt er die gelieferte Menge (aus Lager
   oder Tablet) und lässt Zeilen ohne Liefermenge weg; nur die Bereiche 305 und 307 drucken die
   bestellte Menge. Solange Lager/WMS und Tablet im Nachbau fehlen, bleibt die Liefermenge neuer
   Aufträge 0, der Lieferschein der übrigen Bereiche damit leer, und Material wird erst mit Lieferschein
   oder Rückmeldung fakturierbar. **Vorläufig:** Regel wie heute; welche Bereiche die bestellte Menge
   zeigen, ist eine Einstellung (vorbelegt 305, 307) und lässt sich für die Übergangszeit erweitern.
3. **Wird der Strichcode auf Material- und Auftragsschein gescannt** (Lagerausgang, Tablet)? Er trägt
   «Auftragsnummer-M<Etappe>» bzw. «Auftragsnummer-<Etappe>» (A29 Zeilen 328-330); die
   Lagerbuchung nimmt genau Auftrags- und Etappennummer entgegen (`P/SDsp_WARE_SaveMoveOut.sql:3-4`).
   **Vorläufig:** ohne Strichcode, die Nummer steht als Text; bei «ja» kommt ein Strichcode-Baustein in
   die Druckgrundlage (mit dem Lager-Paket). Die Frage hängt an Frage 1 des Lager-Entwurfs
   (Handscanner im ERP-Lager) und wird mit ihr zusammen beantwortet.
