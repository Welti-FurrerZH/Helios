# Entwurf der Geschäftsmaske «Dossier»

Stand: 25.11.2026 · Auftragsvorlage: [`_auftrag-entwurf.md`](_auftrag-entwurf.md) · Modul
`Helios.Modules.Project` (Schema `project`) · Entität `Dossier`, Tabelle `project.dossiers`.

Dieser Entwurf ist ein Bauplan. Gebaut wird danach in sieben Paketen (Abschnitt 8).

**Vertrag.** Für alles, was Offerte oder Auftrag betrifft (Schnittstellen, gemeinsame Datentypen,
Vorarbeiten, Reihenfolge des Baus), gilt `docs/geschaeft/geschaeftskern-vertrag.md` (kurz
«Vertrag»); er geht diesem Entwurf vor. Die betroffenen Stellen sind angepasst und verweisen dorthin.

**Kennzeichnung.** Aussagen über das Altsystem tragen eine Fundstelle (Datei:Zeile). «Annahme»
heisst: nicht belegt, von mir nach den Grundsätzen entschieden. «Vermuteter Fehler» heisst: aus
dem Code gelesen, nicht an Daten geprüft. «Gezählt» heisst: an den exportierten Stammdaten unter
`output/export/masterdata/` mit einem Skript ausgezählt (Projektchecklisten, Typen, Sparten). Die
Bewegungsdaten (`tblProject*`, `tblDocument`) liegen nicht als Export vor und sind nicht geprüft.

**Pfad-Kürzel** (relativ zum Projektstamm `XS Analyzer/`):

| Kürzel | Pfad |
|---|---|
| `CTX` | `output/sys/XS_SYS_V250_Welti/contexts/Project.resolved.xml` |
| `PM` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsProjectManager.cs` |
| `DFB` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsDocumentWithFolderBox.cs` |
| `FRM/` | `decompiled/XS2.Controller/XS2/Controller/Forms/` |
| `BL/` | `decompiled/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/` |
| `REP/` | `decompiled/XS2.App.ReportingCS/XS2/App/ReportingCS/` |
| `SP/` | `output/db/XS_ERP_V250_Welti/sql/procedures/` |
| `TBL/` | `output/db/XS_ERP_V250_Welti/sql/tables/` |
| `TRG/` | `output/db/XS_ERP_V250_Welti/sql/triggers/` |
| `EXP/` | `output/export/masterdata/` |
| `H/` | `helios-erp-v2/` |

---

## 1. Zweck und Ablauf

1. Ein Dossier ist die Klammer um ein Vorhaben eines Kunden: Es trägt Kunde, Bereich und
   Sparte, drei Zuständige, das Bestelldatum und eine eigene Nummer; daran hängen höchstens
   **eine** Offerte, beliebig viele Aufträge (mit Unteraufträgen), die Rechnungen, über die
   Aufträge das Mietkonto, und eine Dokumentablage.
2. Der Benutzer legt ein Dossier neu an, entweder leer oder indem er eine Offerte wählt, aus
   der Sparte, Kunde, Titel, Zuständige und Bestelldatum übernommen werden.
3. Mit «Dossier aktivieren» entstehen Nummer und Datensatz; vorher lebt das Dossier nur in der
   Maske. Danach ist der Kopf gesperrt.
4. Dem aktiven Dossier weist er eine Dossier-Checkliste zu; je Punkt der Checkliste entsteht
   ein Schritt, den er als «erledigt» oder «nicht benötigt» kennzeichnet.
5. Im Dossier legt er Aufträge an (als Kopie der Offerte, wenn das Dossier eine hat, sonst
   leer), jeden mit einer eigenen Auftrags-Checkliste; Aufträge lassen sich kopieren, löschen
   und in ein anderes Dossier verschieben.
6. Ein Schritt kann eine Aktion tragen: Offerte oder Auftrag öffnen, ein Dokument aus einer
   Vorlage erzeugen oder ein Arbeitspapier drucken.
7. Aus dem Dossier werden Rechnungen angelegt und geöffnet und zurückgemeldete Aufträge als
   verrechnet gekennzeichnet; Dateien, Mails und Notizen liegen in Ordnern am Dossier.
8. Am Ende setzt der Benutzer ein Abschlussdatum; es darf nicht vor dem spätesten
   Auftragstermin und der spätesten Rechnung liegen und ist unmöglich, solange Mietartikel
   offen sind. Nach diesem Datum sind neue Aufträge und Rechnungen gesperrt.
9. Jede Änderung am Dossier geht als Projektstamm an die Buchhaltung (Abacus).
10. Weiter geht es in die Masken Offerte, Auftrag (Disposition, Rückmeldung), Rechnung,
    Serienrechnung und Mietkonto; sie alle verweisen über die Id auf das Dossier.

Die Fundstellen zu diesen zehn Sätzen stehen in den Abschnitten 2, 4 und 6.

---

## 2. Aufbau der Maske

Die Maske heisst «Dossier» (Fenstertitel, `CTX:817`), der Kopfbalken «Dossierverwaltung»
(`CTX:1458`), im Menü «Geschäft › Dossier» (Schlüssel `Project`,
`H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Navigation/menu.json:180-181`).
Die drei Listen (Dossier-Checkliste, Aufträge, Auftrags-Checkliste) sind keine Controls der
Maske; `xsProjectManager` baut sie zur Laufzeit in drei leere Rahmen (`CTX:1369-1382`,
`CTX:1563`, `CTX:1623`, `CTX:1634`).

### 2.1 Bereiche

| Bereich | Inhalt | Dahinter | Einstufung | Fundstelle |
|---|---|---|---|---|
| Kopf (Reiter «Dossier») | Bereich, Sparte, Dossier-Nr. (gesperrt), Status (gesperrt), «Aktiv», Offerte mit «…», Bezeichnung (3 Zeilen), Erstellungsdatum (gesperrt), Bestelldatum, Abschlussdatum (gesperrt) mit «…», Kunde mit «Neu», Sachbearbeiter, Berater/Vermittler, Verkäufer, «Zuständigkeit ändern», «Dossier aktivieren», Checkliste (gesperrt) mit «…» | `tblProject`; Laden mit `usp_PROJ_InitGetProject` (vier Ergebnisse: Dossier, Details ohne Typ 15, Dossier-Schritte, Auftrags-Details); Speichern generisch | Kern | `CTX:1518-1553`, `CTX:257-267`, `SP/usp_PROJ_InitGetProject.sql:109-121`, `CTX:691-697` |
| Leiste «Rechnung» | «Neue Rechnung», «Rechnung öffnen», «Aufträge schliessen» | öffnet die Maske Rechnung; `usp_INVO_GetInvoiceList`; `usp_INVOv2_InitGetInvoiceOrderList`, Methode `SaveMarkeOrderAsInvoiced` (Klasse der Rechnung) | Zusatz, erst mit Rechnung | `CTX:1556-1562`, `PM:1423-1486`, `CTX:451-465`, `CTX:698-705`, `BL/clsINVO.cs:420` |
| Dossier-Checkliste | Spalten: erledigt, «n.b.» (nicht benötigt), Schritt, Aktion, Nr., Benutzer, Datum | `tblProjectDetailStep` mit `intProjectDID = 0`; `usp_PROJ_InitGetProjectDossier` | Kern | `PM:790-926`, `SP/usp_PROJ_InitGetProjectDossier.sql:31-34`, `CTX:1369-1381` |
| Aufträge | Baum (Unteraufträge eingerückt, auf- und zuklappbar): Auftr.-Nr., Symbol «öffnen», Checkliste, Kunde, Titel; Leiste Hinzufügen, Löschen, Kopieren, Transfer | `tblProjectDetail` Typ 15 mit Angaben aus `tblOrder`; `usp_PROJ_GetProjectDetail` | Kern, erst mit Auftrag | `PM:637-775`, `SP/usp_PROJ_GetProjectDetail.sql:77-104`, `:169-263` |
| Auftrags-Checkliste | wie die Dossier-Checkliste, ohne Spalte «Nr.»; lädt 100 ms nach dem Wechsel der Auftragszeile | `tblProjectDetailStep` des Auftrags; `usp_PROJ_InitGetProjectOrder` | Kern | `PM:1543-1551`, `CTX:405-415`, `SP/usp_PROJ_InitGetProjectOrder.sql:32-34` |
| Reiter «Dokumente» | Ordnerliste, Dokumenttabelle des gewählten Ordners, Vorschau | `tblDocumentGroup`, `tblDocument` mit `intSchemaTableID = 71`; `usp_COMM_GetDocumentGroup`, `usp_COMM_GetDocumentWithoutBinary`, `usp_COMM_GetDocument`, `usp_COMM_SaveDocument`, `usp_COMM_SaveDocumentGroup` | Zusatz, erst mit der Dokumentablage | `CTX:1566-1612`, `CTX:268-283`, `CTX:467-481`, `CTX:524-564`, `CTX:861` |

### 2.2 Dialoge

| Dialog | Zweck | Dahinter | Einstufung | Fundstelle |
|---|---|---|---|---|
| `dlgSearch` «Dossier» (F3) | Suche. Treffer: Dossier-Nr., Name, Sachbearbeiter, Kunde. Kriterien: Bereich, Sparte, Dossier-Nr. von/bis, Auftr.-Nr. von/bis, Re.-Nr. von/bis, Bezeichnung, Auftragstitel, Ausführungsdatum von/bis, «Aktiv», Sachbearbeiter, Berater/Vermittler, Referenz, Volumen, Verkehrsträger, ETS/ETA-Ort, Abgangs-/Ankunftshafen, Lade-/Abladeort, Kunden (Mehrfachwahl), «nur offene Dossiers anzeigen» | `usp_PROJ_GetProjectList` | Kern | `CTX:864-994`, `CTX:289-318`, `SP/usp_PROJ_GetProjectList.sql:143-495` |
| `dlgSelectQuotation` | Offerte wählen (Sparte, Status; Treffer: Offertennr., Datum, Kunde) | `usp_QUOT_GetQuotationList`, `usp_QUOT_GetQuotation`, `usp_QUOT_GetQuotationTask` | Kern, erst mit Offerte | `CTX:995-1072`, `CTX:352-391`, `PM:1617-1701` |
| `dlgSelectChecklist` | Checkliste wählen (für das Dossier und für «Auftrag hinzufügen») | Liste aus `usp_PROJ_InitGetProjectChecklist` | Kern | `CTX:1073-1102`, `PM:2021-2034`, `PM:2090-2103` |
| `dlgCopyOrder` | Auftrag kopieren: «Unterauftrag», Checkliste; Bereich und Sparte sind unsichtbar | `usp_ORDE_CopyOrder` | Kern, erst mit Auftrag | `CTX:1103-1143`, `CTX:1129-1131`, `CTX:429-442`, `PM:2147-2212` |
| `dlgTransferOrder` | Zieldossier wählen | `usp_ORDE_TransferOrder` | Kern, erst mit Auftrag | `CTX:1207-1236`, `CTX:343-350`, `PM:2268-2333` |
| `dlgOpenInvoice` | Rechnung des Dossiers suchen und öffnen | `usp_INVO_GetInvoiceList` | Zusatz, erst mit Rechnung | `CTX:1144-1206` |
| `dlgCloseOrder` «Aufträge schliessen» | Rechnung wählen, nicht verrechnete Rückmeldungen ankreuzen, speichern | `usp_INVOv2_InitGetInvoiceOrderList`, `SaveMarkeOrderAsInvoiced` | Zusatz, erst mit Rechnung und Rückmeldung | `CTX:1276-1328` |
| `dlgChangeResponsibility` | drei Zuständige neu setzen (nur Administrator) | generisches Speichern | Kern | `CTX:1237-1275`, `PM:1962-2019` |
| `dlgCloseProject` «Projekt schliessen» | Abschlussdatum setzen | `usp_PROJ_GetMaxDateForClosing` | Kern | `CTX:1329-1362`, `PM:1789-1867` |

### 2.3 Tot oder in dieser Maske nicht erreichbar

| Was | Befund | Fundstelle |
|---|---|---|
| Löschen eines Dossiers | Die Aktion verweist auf ein Raster `dgrProject`, das es in der Maske nicht gibt; der Kopfbalken verbietet Löschen. Ein Dossier lässt sich in der Maske nicht löschen. | `CTX:109-111`, `CTX:1458` |
| Abschlussart ändern, Dossier-Kontrolle, Rechnungsart | Im Manager programmiert, in der Welti-Maske ohne Control (Suche nach `cbxProjectClosingType`, `dlgSaveProject`, `dlgProjectControl`, `cbxInvoiceType` in `CTX` ohne Treffer). | `PM:1869-1960`, `PM:577-585` |
| Drucklisten «Transferierte Aufträge» und «offene Akonto» | `PrintProjectLists` hat in keiner Maske der Welti-ERP-Konfiguration einen Aufruf; nur die Dossier-Maske des Lagerprogramms ruft sie (`output/sys/XS_WMS_SYS_Welti/contexts/Project.resolved.xml:194`, `:1490`). | `BL/clsProject.cs:229-248`, `:250`, `:339` |
| Bereich und Sparte beim Kopieren | Controls unsichtbar; kopiert wird immer im Bereich des Dossiers. Der Zweig «neues Dossier beim Kopieren in einen anderen Bereich» ist aus dieser Maske nicht erreichbar. | `CTX:1129-1131`, `SP/usp_ORDE_CopyOrder.sql:111-125`, `:183-224` |
| Transfer mit Bereichswechsel | `@IsWarehouse` hat die Vorgabe 1 und wird von der Maske nicht übergeben; der Zweig `@IsWarehouse = 0` läuft nie. | `SP/usp_ORDE_TransferOrder.sql:24`, `:82`, `:110`, `CTX:343-350` |
| `usp_PROJ_ImportFromExcel` | Kein Aufrufer; liest eine Tabelle `ImportProject`, die es in der Datenbank nicht gibt (kein Eintrag unter `TBL/`). | `SP/usp_PROJ_ImportFromExcel.sql:8-10`, `:88`, `output/analysis/sp_coverage.json` |
| `usp_PROJ_CloseAllProject` | Einmalige Massenschliessung bis 31.12.2020, kein Aufrufer. | `SP/usp_PROJ_CloseAllProject.sql:7-9`, `:15`, `:55` |
| `usp_PROJ_GetDataIDperStep` | Kein Aufrufer (Vorgänger von `usp_PROJ_GetStepInfo`). | `SP/usp_PROJ_GetDataIDperStep.sql:9-11` |
| PDF-Ablage beim Erzeugen eines Dokuments | Schalter `projectsavepdf` steht bei Welti auf `false`. | `output/sys/XS_SYS_V250_Welti/applications.json:35`, `REP/xsWordOrderManager.cs:447-467` |
| Felder `IsTransfered`, `IsWMS`, `intClosingType` | Ohne Control in der Maske; `IsWMS` setzen nur die Lager-Schnittstellen, `IsTransfered` setzt keine Prozedur. | `TBL/tblProject.sql:24-26`, `SP/usp_WEBAPI_INVOv2_InitNewInvoice.sql:231-233` |

### 2.4 Übersichten: was die Maske zeigt und ab wann der Nachbau es kann

| Liste oder Anzeige | Quelle im Altsystem | Im Nachbau möglich ab |
|---|---|---|
| Trefferliste der Suche (eigene Felder des Dossiers) | `usp_PROJ_GetProjectList` | Paket 1 |
| Suche nach Auftrags-Nr., Auftragstitel, Ausführungsdatum, Referenz, Volumen, Verkehrsträger, Häfen, Lade-/Abladeort | Verknüpfung mit `tblOrder`, `tblOrderTask`, `tblOrderCarrier`, `tblOrderAddress` (`SP/usp_PROJ_GetProjectList.sql:173-238`) | Auftrag |
| Suche nach Rechnungs-Nr. | Verknüpfung mit `tblInvoice` (`SP/usp_PROJ_GetProjectList.sql:197-200`) | Rechnung |
| Dossier-Checkliste mit Schritten | `tblProjectDetailStep` | Paket 2 (erster nutzbarer Stand) |
| Offerte im Kopf, Spalte «Nr.» der Dossier-Checkliste | `tblQuotation` (`SP/usp_PROJ_GetProjectDetail.sql:77-81`) | Offerte |
| Auftragsbaum, Auftrags-Checkliste | `tblOrder` über `tblProjectDetail` | Auftrag (die Schritte selbst ab Paket 2) |
| Rechnungen des Dossiers, «Aufträge schliessen» | `usp_INVO_GetInvoiceList`, `usp_INVOv2_InitGetInvoiceOrderList` | Rechnung, Rückmeldung |
| Kundenampel am Feld «Kunde»: grün; gelb bei 1 bis 15 Tagen Verzug; orange bei 16 bis 29; korallenrot über 29; rot mit dem Zusatz «gesperrt» bei gesperrtem Kunden | Verzugstage aus `usp_CUST_GetCustomerBalanceDue` (offene Posten der Buchhaltung), Grenzen fest 15/30/29 (`PM:512-569`, `SP/usp_CUST_GetCustomerList.sql:48-50`, `:67-69`) | «gesperrt» sofort (Kunde ist gebaut); Verzugstage erst mit der Abacus-Schnittstelle der offenen Posten |
| Prüfung des Abschlussdatums | spätester Auftragstermin, späteste Rechnung, offenes Mietkonto (`SP/usp_PROJ_GetMaxDateForClosing.sql:26-64`) | je Teil mit Auftrag, Rechnung, Mietkonto |
| Dokumente | `tblDocument` (Schema-Tabelle 71) | Dokumentablage |
| Dashboard «Dossiers ohne Rechnung» (andere Maske) | `SP/usp_DASH_InitDashboard.sql:662-697` | Dashboard und Rechnung |
| Dossierliste im Adress-Cockpit (andere Maske) | `usp_PROJ_GetProjectList` mit `@intAddrID` (`SP/usp_PROJ_GetProjectList.sql:38`, `:129-136`) | Adress-Cockpit |
| «Transfer Mietartikel» (eigene Maske `ProjectTransferRentItem`) | `usp_PROJ_GetProjectListRentItem`, `usp_CUST_RENT_TransferRentAccount2NewProject` | Mietkonto |
| Auswertung «Kundenzufriedenheit»: zählt Dossiers, deren Schritt mit Sortierung 9999 erledigt ist | `SP/usp_RPLL_1650_GetProjectCustomerSatisfaction.sql:46-56`; Aufrufer ist das Reporting-Programm (`output/analysis/sp_coverage.json`) | Auswertungen; die Schritte bleiben dafür abfragbar |

---

## 3. Datenmodell für den Nachbau

### 3.1 Zuordnung

| Altsystem | Zeilen | Nachbau | Bemerkung |
|---|---|---|---|
| `tblProject` | 73'408 (`TBL/tblProject.sql:2`) | Aggregat `Dossier`, Tabelle `project.dossiers` | |
| `tblProjectDetail`, Typ 15 | Teil von 203'978 (`TBL/tblProjectDetail.sql:2`) | Entität `DossierOrder`, Tabelle `project.dossier_orders` | Verknüpfung Dossier–Auftrag mit der Checkliste des Auftrags |
| `tblProjectDetail`, Typ 10 | Teil von 203'978 | entfällt; die Offerte steht als `Dossier.QuotationId` am Dossier | redundant zu `tblProject.intQuotationID` (`TBL/tblProject.sql:10`, `SP/usp_PROJ_InitNewProjectDetailStep.sql:157-183`) |
| `tblProjectDetailStep` | 3'408'495, 310 MB (`TBL/tblProjectDetailStep.sql:2`) | Entität `DossierStep`, Tabelle `project.dossier_steps` | |
| `tblProjectChecklist`, `tblProjectChecklistDetail` | 280 / 4'050 | `ProjectChecklist`, `ProjectChecklistStep` (gebaut: `project.checklists`, `project.checklist_steps`) | Dossier, Offerte und Auftrag verweisen darauf (`H/docs/masken/stammdaten-paket-4.md:67-70`) |
| `xst_ContextTypeMapping` | 10 (`TBL/xst_ContextTypeMapping.sql:2`) | feste Aufzählung `ChecklistStepActionKind` | Masken-GUID entfällt mit dem alten Rahmen |
| Nummer: `MAX + 1` in `usp_PROJ_NO_GetProjectNo` | – | Zählertabelle `project.dossier_number_counters` | Abschnitt 3.6 |
| `tblDocumentGroup`, `tblDocument` (Schema-Tabelle 71) | 19'185 / 123'683 über alle Masken (`TBL/tblDocumentGroup.sql:2`, `TBL/tblDocument.sql:2`) | nicht in diesem Modul: Dokumentablage des Moduls Dokumente | Abschnitt 6.6 |

Im Altsystem trägt ein Dossier genau eine Offerte: `tblProject.intQuotationID` ist ein
einzelnes Feld, die Offerte ist nur vor dem Aktivieren wählbar (`CTX:764-766`), und die
Zeile des Typs 10 wird je Dossier und Offerte genau einmal angelegt
(`SP/usp_PROJ_InitNewProjectDetailStep.sql:157-183`). Mehrere Offerten je Dossier gibt es nicht.

### 3.2 Aggregat `Dossier` (`project.dossiers`)

`AuditableEntity<DossierId>` (Mandant, Erfasser, Änderer, Soft Delete, Versionsmarke wie bei den
Stammdaten). Felder:

| Feld | Typ | Pflicht beim Anlegen | Herkunft | Bemerkung |
|---|---|---|---|---|
| `Number` | `long?` | ja, vom Server | `intrProjectNo` (`TBL/tblProject.sql:9`) | Altdaten mit 0 oder NULL: leer |
| `IsNumberAmbiguous` | `bool` | – | neu | nur Übernahme: zweites und jedes weitere Dossier mit derselben Nummer |
| `DepartmentId` | `Guid` | ja | `intCompDepID` | Bereich (Modul Systemverwaltung) |
| `BranchId` | `Guid?` | ja | `intCompDepBraID` | Sparte; bei Altdaten leer möglich |
| `CustomerId` | `Guid?` | ja | `intCustomerID` | Kunde (Modul Kunden); bei Altdaten leer möglich |
| `CustomerName` | `string` (200) | Kopie | – | Kopie von Name und Vorname für Liste und Suche (Muster: Kunde führt die Kopie des Adressnamens) |
| `CustomerNumber` | `int?` | Kopie | – | Kundennummer als Kopie |
| `Name1` | `string` (40) | ja | `strProjectName` | Abacus übernimmt 40 Zeichen (`TRG/utr_PROJ_InsUpdProject.sql:59-61`) |
| `Name2`, `Name3` | `string` (40) | nein | `strProjectName2`, `strProjectName3` | |
| `CreatedOn` | `DateOnly` | vom Server | `dtmDateFrom` | «Erstellungsdatum» (`CTX:1533`) |
| `OrderDate` | `DateOnly?` | ja | `dtmDateTo` | «Bestelldatum» (`CTX:1535`); bestimmt Jahr und Monat der Nummer |
| `ClosingDate` | `DateOnly?` | nein | `dtmFirstWorkingDate` | «Abschlussdatum» (`CTX:1552`); 01.01.1900 = leer (`PM:1393`) |
| `ResponsibleUserId` | `Guid?` | ja | `intProjectUserID` | Sachbearbeiter |
| `ConsultantUserId` | `Guid?` | ja | `intExternalUserID` | Berater/Vermittler |
| `SalesUserId` | `Guid?` | ja | `intAccountManagerUserID` | Verkäufer |
| `QuotationId` | `Guid?` | nein | `intQuotationID` | Offerte (Modul Offerten), nach dem Anlegen fest |
| `QuotationNumber` | `string` (50) | Kopie | `tblQuotation.strQuotationNo` | Kopie für die Anzeige |
| `QuotationLegacyId` | `int?` | – | `intQuotationID` | nur Übernahme, bis die Offerten übernommen sind |
| `ChecklistId` | `Guid?` | nein | `intChecklistID` | Dossier-Checkliste (gleiches Modul) |
| `IsActive` | `bool` | Vorgabe `true` | `IsActive` | |
| `IsTransferred` | `bool` | Vorgabe `false` | `IsTransfered` | aufbewahrt, ohne Maske; die Serienrechnung liest es (`SP/usp_INVOv3_SaveInvoiceSeries.sql:396`) |
| `IsWarehouseDossier` | `bool` | Vorgabe `false` | `IsWMS` | Jahresdossier der Lager-Schnittstellen |
| `LegacyId` | `int?` | – | `intProjectID` | |

Nicht übernommen als Feld: `intOrderStatus` und `intClosingType` (Abschnitt 3.5 und 9).
Altdaten dürfen leere Pflichtfelder tragen; die Pflicht gilt für `Dossier.Open`.

### 3.3 Entität `DossierOrder` (`project.dossier_orders`)

| Feld | Typ | Herkunft | Bemerkung |
|---|---|---|---|
| `DossierId` | `DossierId` | `tblProjectDetail.intProjectID` | |
| `OrderId` | `Guid?` | `intDataID` bei Typ 15 | Auftrag (Modul Aufträge, Schema `orders`); leer nur bei übernommenen Zeilen, deren Auftrag noch nicht übernommen ist |
| `OrderLegacyId` | `int?` | `intDataID` | nur Übernahme |
| `ChecklistId` | `Guid?` | `intChecklistID` | Auftrags-Checkliste; die Serienrechnung liest darüber «Serienrechnung» und «Vorauszahlung» (`SP/usp_INVOv4_InitNewInvoiceSeries.sql:434-442`) |
| `LegacyId` | `int?` | `intProjectDID` | |

Welches Dossier ein Auftrag hat, bestimmt allein `OrderEntry.DossierId` im Modul Aufträge;
`DossierOrder` ist davon abgeleitet und trägt Checkliste und Schritte (Vertrag 1.4).

Der Auftrag selbst führt die Id seines Dossiers (im Altsystem `tblOrder.intProjectID`,
`TBL/tblOrder.sql:9`); das gehört zum Entwurf «Auftrag». Unteraufträge kennt nur der Auftrag
(`tblOrder.intParentID`, `TBL/tblOrder.sql:11`).

### 3.4 Entität `DossierStep` (`project.dossier_steps`)

| Feld | Typ | Herkunft | Bemerkung |
|---|---|---|---|
| `DossierId` | `DossierId` | `intProjectID` | |
| `DossierOrderId` | `DossierOrderId?` | `intProjectDID` | leer = Schritt der Dossier-Checkliste (im Altsystem 0, `SP/usp_PROJ_GetProjectDetailStep.sql:78-85`) |
| `ChecklistStepId` | `ProjectChecklistStepId` | `intChecklistDID` | Punkt der Checkliste; Bezeichnung, Sortierung, «Zwingend», «Benutzereingabe», Anwendung, Referenz und Dokument kommen bei jeder Anzeige vom Punkt (`SP/usp_PROJ_GetProjectDetailStep.sql:54`, `:66`, `:102`) |
| `IsDone` | `bool` | `IsDone` | |
| `IsNotNeeded` | `bool` | `IsNotNeeded` | |
| `MarkedAt`, `MarkedBy` | `DateTimeOffset?`, `string?` | `dtmUpdatedDate`, `intUpdatedBy` | wer zuletzt abgehakt hat; die Maske zeigt Änderer und Änderungszeit, sobald erledigt oder nicht benötigt (`PM:910-922`) |
| `LegacyId` | `int?` | `intProjectStepID` | |

`intProjectDID2` (Bezugsdatensatz) wird nicht gespeichert, sondern berechnet (Regel R-17).

### 3.5 Zustand eines Dossiers

Das Altsystem führt ein Statusfeld aus der Typgruppe 1092, die Maske zeigt daraus nur 0, 10 und
50 (`CTX:828`). Texte (gezählt in `EXP/tblTypeMaster.json`, `EXP/tblTypeMasterTextDetail.json`):
10 = «Dossier eröffnet», 50 = «Dossier schliessen». 0 ist der Zustand vor dem Aktivieren und
wird nie gespeichert: Alle Speicheraufgaben beim Verlassen und bei «Neu» sind an
`Status != 0` gebunden (`CTX:6`, `CTX:96`, `CTX:392`); «Aktivieren» setzt den zweiten Eintrag der
Liste und speichert (`PM:1766-1779`). 50 setzt kein gelesener Code. Der wirkliche Zustand ergibt
sich aus «Aktiv» und Abschlussdatum.

Der Nachbau speichert kein Statusfeld und berechnet:

| Zustand (`DossierState`) | Bedingung | Anzeige |
|---|---|---|
| `Inactive` | `IsActive = false` | «Inaktiv» |
| `Closed` | `ClosingDate` gesetzt und kleiner als heute | «Abgeschlossen am …» |
| `ClosingScheduled` | `ClosingDate` gesetzt und heute oder später | «Dossier eröffnet, Abschluss am …» |
| `Open` | sonst | «Dossier eröffnet» |

«Offen» im Sinn der Listen ist `Open` oder `ClosingScheduled`: Abschlussdatum leer oder nicht
vor heute (`SP/usp_PROJ_GetProjectList.sql:283-288`, `SP/usp_DASH_InitDashboard.sql:693-695`).
Ein Entwurf wird wie im Original nicht gespeichert; er lebt im Browser bis «Dossier aktivieren».

### 3.6 Nummernvergabe

Aufbau (`SP/usp_PROJ_NO_GetProjectNo.sql:48-70`): Ziffer `2`, Jahr zweistellig, Monat
zweistellig (beides aus dem Bestelldatum), Nummer der Sparte zweistellig, Laufnummer
dreistellig. Beispiel: Bestelldatum 14.11.2026, Sparte 4, dritte Vergabe: `2261104003`. Die
Sparten tragen ein- bis zweistellige Nummern (gezählt in `EXP/tblCompanyDepartmentBranch.json`:
63 nicht gelöschte Sparten, 44 verschiedene Nummern von 0 bis 86); Sparten verschiedener
Bereiche mit gleicher Nummer teilen sich also den Nummernkreis. Der Bereich steht nicht in der
Nummer; der Parameter `@intCompDepID` wird nicht verwendet (`SP/usp_PROJ_NO_GetProjectNo.sql:23`, `:48-58`).

Nachbau:

- `project.dossier_number_counters (tenant_id, prefix bigint, last_serial int)`, Schlüssel
  `(tenant_id, prefix)`; `prefix` ist `2JJMMSS`.
- Eine einzige Anweisung liest und erhöht den Zähler (Muster
  `H/src/Modules/Helios.Modules.Employee/Helios.Modules.Employee.Infrastructure/Persistence/AgencyResources/AgencyResourceNumberAllocator.cs`):
  neue Laufnummer = Grösseres aus «Zähler + 1» und «höchste vorhandene Laufnummer dieses Kreises
  + 1» (auch gelöschter und übernommener Dossiers).
- Laufnummer über 999: Meldung `project.dossier.number_range_exhausted`, kein Dossier.
- Die Nummer wird im Befehl `CreateDossier` vergeben, nicht vorher im Client.
- Eindeutiger Index `(tenant_id, number)` für Zeilen mit Nummer, nicht gelöscht und nicht
  `is_number_ambiguous`.
- Darstellung mit Punkten für Listen und Druck: `226.11.04.003`
  (`output/db/XS_ERP_V250_Welti/sql/functions/udf_PROJ_FormatProjectNo.sql:19-33`); die Maske
  zeigt die Nummer ohne Punkte (`CTX:1522`).

### 3.7 Indizes und eindeutige Regeln

| Tabelle | Index | Zweck |
|---|---|---|
| `dossiers` | eindeutig `(tenant_id, number)`, Filter siehe 3.6 | Nummer |
| `dossiers` | eindeutig `(tenant_id, legacy_id)` mit Filter `legacy_id IS NOT NULL` | Übernahme |
| `dossiers` | `(tenant_id, department_id, is_active, closing_date)` | Suche |
| `dossiers` | `(tenant_id, customer_id)`, `(tenant_id, quotation_id)`, `(tenant_id, responsible_user_id)` | Suche, «Dossier zur Offerte» |
| `dossier_orders` | eindeutig `(tenant_id, order_id)` für nicht gelöschte Zeilen mit `order_id` | ein Auftrag liegt in genau einem Dossier |
| `dossier_orders` | `(tenant_id, dossier_id)`; eindeutig `(tenant_id, legacy_id)` gefiltert | Liste, Übernahme |
| `dossier_steps` | `(tenant_id, dossier_id, dossier_order_id)` | Schritte einer Checkliste |
| `dossier_steps` | eindeutig `(dossier_id, checklist_step_id)` für nicht gelöschte Zeilen ohne `dossier_order_id`; eindeutig `(dossier_order_id, checklist_step_id)` für nicht gelöschte Zeilen mit `dossier_order_id` | je Punkt höchstens ein Schritt (`SP/usp_PROJ_InitNewProjectDetailStep.sql:253-263`) |
| `dossier_steps` | eindeutig `(tenant_id, legacy_id)` gefiltert | Übernahme |

### 3.8 Was über Modulgrenzen nur als Id geführt wird

Kunde, Bereich, Sparte, drei Benutzer, Offerte, Auftrag: nur `Guid`, ohne Fremdschlüssel. Von
Kunde und Offerte führt das Dossier zusätzlich eine Anzeigekopie (Name, Nummer); sie dient nur der
eigenen Liste und Suche und steht nicht in den Kurzangaben an andere Module (Vertrag 2.1, K-3). Die Checkliste
und ihre Punkte liegen im selben Modul und im selben Schema; auch dorthin gibt es keinen
kaskadierenden Fremdschlüssel, weil gelöschte Checklisten und Punkte lesbar bleiben.

---

## 4. Regeln und Rechnungen

### 4.1 Anlegen und Kopf

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-01 | «Dossier aktivieren» verlangt: Sparte, Sachbearbeiter, Berater/Vermittler, Verkäufer, Kunde, Bestelldatum, Bezeichnung (Zeile 1). Der Bereich ist immer gesetzt. | `PM:571-635`, `CTX:35-38` |
| R-02 | Neues Dossier: Bereich = Bereich des Benutzers. Nur der Administrator darf den Bereich wählen. | `CTX:38`, `CTX:114`, `PM:1285-1294` |
| R-03 | Auswahl der Zuständigen: Sachbearbeiter = Benutzer ohne «Vermittler»; Berater/Vermittler = «Aussendienst» oder «Vermittler»; Verkäufer = «Aussendienst» und nicht «Vermittler». | `CTX:832`, `CTX:833`, `CTX:836`, `CTX:837-839` |
| R-04 | Kunden zur Auswahl: aktiv und nicht gesperrt. Ein bereits gewählter, inzwischen gesperrter Kunde bleibt sichtbar. | `SP/usp_CUST_GetCustomerList.sql:52-79`, `:81-104` |
| R-05 | Offerte wählen (nur vor dem Aktivieren): übernimmt Sparte, Kunde, Titel als Bezeichnung (auf 40 Zeichen gekürzt), die drei Zuständigen, die Offerte und als Bestelldatum das Datum der ersten Etappe der Offerte (Sortierung nach Etappennummer). Kunde: der Kunde der Offerte; fehlt er, der Kunde zur Rechnungsadresse der Offerte; fehlt auch der, der Kunde zur Adresse der Offerte. Nachbau: Vorschlag aus `GetOfferDossierProposal` der Offerte (Vertrag 2.2, 2.8). | `PM:1629-1701`, `CTX:764-766`, `CTX:857` |
| R-05a | Legt der Benutzer über «Neu» einen Kunden an, während eine Offerte gewählt ist, schreibt die Maske den neuen Kunden auch in die Offerte. Den Status der Offerte ändert das Dossier nie; 15 setzt erst die Umwandlung in einen Auftrag. Nachbau (Annahme, vereinfacht): Trägt die gewählte Offerte keinen Kunden, erhält sie beim Aktivieren den Kunden des Dossiers (Nachmeldung über `IDossierQuotationWriter` an `AssignOfferCustomer`, Vertrag 2.2). | `PM:1703-1752`, `PM:2453-2482`, `CTX:684-690`, `SP/usp_ORDE_CopyQuotationToOrder.sql:477`, `TBL/tblQuotation.sql:5` |
| R-06 | Aktivieren: Nummer nach 3.6, Erstellungsdatum = heute, «Aktiv» = ja. | `PM:1754-1787`, `SP/usp_PROJ_NO_GetProjectNo.sql:48-70` |
| R-07 | Nach dem Aktivieren sind gesperrt: Bestelldatum, Kunde, die drei Zuständigen, Bereich, Sparte, Offerte und alle drei Bezeichnungen. | `PM:1258-1283`, `CTX:764-766`, `CTX:794-802` |
| R-08 | «Zuständigkeit ändern»: nur Administrator, nur nach dem Aktivieren, alle drei Benutzer sind Pflicht. | `PM:1285-1294`, `PM:1962-2019` |
| R-09 | «Aktiv» schaltet nur der Administrator, nur nach dem Aktivieren. Ein inaktives Dossier sperrt die Auftragsleiste und die Rechnungsleiste. | `PM:1285-1297`, `PM:1488-1492`, `PM:1367-1374` |
| R-10 | Die Checkliste des Dossiers ist erst nach dem Aktivieren sichtbar und wählbar. | `CTX:770-778` |

### 4.2 Checkliste und Schritte

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-11 | Dossier-Checkliste: zur Auswahl stehen nicht gelöschte Checklisten mit «Projekt» und der Sparte des Dossiers. Auftrags-Checkliste: ohne «Projekt», Sparte des Dossiers. | `PM:2021-2034`, `PM:2090-2103` |
| R-12 | Zuweisen legt je nicht gelöschtem Punkt der Checkliste einen Schritt an (nicht erledigt, nicht «nicht benötigt»); Punkte, zu denen es auf dieser Ebene schon einen nicht gelöschten Schritt gibt, werden ausgelassen. | `SP/usp_PROJ_InitNewProjectDetailStep.sql:233-263` |
| R-13 | Wechsel der Dossier-Checkliste: alle bisherigen Schritte des Dossiers werden gelöscht, die neuen angelegt; «keine Checkliste» entfernt die Schritte. Dieselbe Checkliste erneut wählen ändert nichts. | `PM:2036-2088`, `SP/usp_PROJ_InitNewProjectDetailStep.sql:198-206` |
| R-14 | Die Punkte werden nicht kopiert. Eine geänderte Bezeichnung wirkt sofort in allen Dossiers; ein neuer Punkt erscheint in bestehenden Dossiers nicht (Schritte entstehen nur beim Zuweisen); ein gelöschter Punkt bleibt als Schritt bestehen. | `SP/usp_PROJ_GetProjectDetailStep.sql:54`, `:65-66`, `CTX:117-125` |
| R-15 | Reihenfolge der Schritte: Sortierung des Punktes. | `SP/usp_PROJ_GetProjectDetailStep.sql:102` |
| R-16 | Niemand hakt Schritte automatisch ab; nur der Benutzer. | `SP/usp_PROJ_InitGetProjectOrder.sql:30` (offener Vermerk), kein schreibender Zugriff ausser dem generischen Speichern (`TBL/tblProjectDetailStep.sql:5`) |

**Entscheidungstabelle der Schritte** (`PM:790-926`, `PM:1027-1132`; reine Funktion
`DossierChecklistRules`). Die Schritte werden in ihrer Reihenfolge durchlaufen; «Kette» sind die
zwingenden Schritte, die nicht als «nicht benötigt» gekennzeichnet sind.

| Schritt | Abhaken freigegeben | Aktion freigegeben | Anzeige |
|---|---|---|---|
| nicht zwingend, oder «nicht benötigt» | ja | wenn nicht «Benutzereingabe», oder wenn erledigt | Bezeichnung |
| zwingend, erster der Kette | ja | ja | `*` vor der Bezeichnung |
| zwingend, vorheriger Schritt der Kette erledigt | ja | ja | `*` vor der Bezeichnung |
| zwingend, vorheriger Schritt der Kette nicht erledigt | nein | nein | `*`, grau |

| Handlung | Wirkung | Fundstelle |
|---|---|---|
| «erledigt» setzen | `IsDone = ja` | `PM:1047-1052` |
| «erledigt» zurücknehmen bei einem zwingenden Schritt | zusätzlich werden alle in der Reihenfolge folgenden zwingenden Schritte auf nicht erledigt gesetzt | `PM:1080-1101` |
| «nicht benötigt» setzen oder zurücknehmen | nur dieses Kennzeichen; der Schritt verlässt die Kette bzw. kehrt zurück | `PM:978-1025`, `PM:831-834` |
| jede Handlung | Benutzer und Zeit werden am Schritt festgehalten | `PM:910-922` |

### 4.3 Bedeutung von «Anwendung» und «Referenz» der Checklistenpunkte (Antwort auf C-027)

Beide Spalten der Maske «Projektcheckliste» speichern Nummern aus `xst_ContextTypeMapping`
(`output/sys/XS_SYS_V250_Welti/contexts/ProjectChecklist.resolved.xml:262-263`). «Anwendung»
bietet alle Einträge an, «Referenz» nur die unter 1000 (`:137-138`).

**«Anwendung» (`intContextType`) sagt, was die Aktion des Schritts tut:**

| Nummer | Bedeutung | Beleg | Punkte (gezählt, nicht gelöscht) |
|---|---|---|---|
| 0 | keine Aktion, nur abhaken | `PM:1170` | 1'036 |
| unter 1000 | Maske öffnen und den Bezugsdatensatz laden: 1 = Dossier, 10 = Offerte, 15 = Auftrag, 35 = Rechnung | `PM:1204-1225`; Nummern: `SP/usp_PROJ_SearchContextDocument.sql:42-79`, `FRM/xsToolStrip.cs:1405-1418` | 10: 21 |
| 1000 | **Dokument aus Vorlage erzeugen**: Befehl `PrintWordTemplate`, füllt die am Punkt hinterlegte Vorlage (`intTextDocumentID`) mit den Daten des Auftrags | `PM:1187-1191`, `CTX:176-182`, `BL/clsProject.cs:22-62`, `BL/clsOrder.cs:555-720` | 747 |
| 1001 | **Arbeitspapier drucken** (List & Label): Befehl `PrintWorkingPaper`; welches Papier, entscheidet der Dateiname der Vorlage am Punkt (Auftragsschein, Materialschein, Etiketten …) | `PM:1192-1194`, `CTX:190-196`, `BL/clsProject.cs:106-146`, `BL/clsOrder.cs:1231-1264` | 290 |
| 1002 | **Dokument aus Vorlage für eine Etappe**: wie 1000, vorher wählt der Benutzer eine Etappe des Auftrags; bei Etiketten ebenfalls mit Etappenwahl | `PM:1195-1197`, `CTX:183-189`, `BL/clsProject.cs:64-104`, `BL/clsOrder.cs:575-579`, `:1551` | 5 |

Die Texte der Einträge 1000 bis 1002 stehen in `xst_ContextTypeMapping.strContextName`
(`SP/xsp_SYST_GetContextMapping.sql:26-32`); der Inhalt der Tabelle (10 Zeilen) ist nicht
exportiert. In gelöschten Punkten kommen noch 20, 25 und 35 vor (je 2, 2 und 4 Punkte, gezählt);
35 ist die Rechnung, 20 und 25 sind aus dem Code nicht bestimmbar und für den Nachbau ohne
Belang.

**«Referenz» (`intContextType2`) sagt, auf welchen Datensatz sich die Aktion bezieht:**

| Nummer | Bedeutung | Beleg | Punkte (gezählt, nicht gelöscht) |
|---|---|---|---|
| 0 | kein Bezug | `SP/usp_PROJ_InitNewProjectDetailStep.sql:236-238` | 1'030 |
| 10 | die Offerte des Dossiers; wirkt nur in einer Dossier-Checkliste | `:157-183`, `:236` | 21 |
| 15 | der Auftrag, zu dem die Checkliste gehört; wirkt nur in einer Auftrags-Checkliste | `:101-150`, `:237` | 1'048 |

Vorkommende Paare (gezählt, nicht gelöschte Punkte): (0, 0) 1'030; (0, 15) 6; (10, 10) 21;
(1000, 15) 747, davon 614 mit Vorlage; (1001, 15) 290, alle mit Vorlage; (1002, 15) 5, davon 2
mit Vorlage. Die Druckaktionen laufen nur mit Referenz 15: Bei jeder anderen Referenz tut der
Code nichts (`BL/clsProject.cs:53-56`, `:95-98`, `:137-140`).

| Nr. | Regel im Nachbau |
|---|---|
| R-17 | Bezugsdatensatz eines Schritts: Referenz 10 in einem Schritt des Dossiers = `Dossier.QuotationId`; Referenz 15 in einem Schritt eines Auftrags = `DossierOrder.OrderId`; sonst keiner. |
| R-18 | Aktion eines Schritts aus «Anwendung»: 0 = keine; 1, 10, 15, 35 = Maske öffnen (nur mit Bezugsdatensatz, sonst gesperrt); 1000 = Dokument erzeugen; 1001 = Arbeitspapier; 1002 = Dokument je Etappe; jede andere Nummer = «nicht unterstützt» (wie im Original, `PM:1207-1210`). |
| R-19 | «Auftragsstatus» am Punkt hat keine Wirkung: Ausser den Leseprozeduren der Checkliste wertet ihn niemand aus (`SP/usp_PROJ_GetProjectChecklistDetail.sql:49`; Suche in `PM` ohne Treffer). 23 nicht gelöschte Punkte tragen den Wert 20, den es in der Typgruppe 1092 nicht gibt (gezählt). |

Vorschlag für das Register, Zeile C-027: «Geklärt beim Entwurf des Dossiers: 1000 = Dokument aus
Vorlage zum Auftrag, 1001 = Arbeitspapier zum Auftrag, 1002 = Dokument aus Vorlage für eine
Etappe; Referenz 10 = Offerte des Dossiers, 15 = Auftrag. Die Maske «Projektcheckliste»
beschriftet die Nummern entsprechend.»

### 4.4 Aufträge im Dossier

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-20 | «Hinzufügen»: Der Benutzer wählt eine Auftrags-Checkliste (Pflicht). Hat das Dossier eine Offerte, entsteht der Auftrag als Kopie der Offerte, sonst als leerer Auftrag mit Bereich, Sparte, Kunde, Zuständigen und Bestelldatum des Dossiers. Das gilt für jeden weiteren Auftrag ebenso. | `PM:2090-2116`, `CTX:78-92`, `SP/usp_PROJ_InitNewProjectDetailStep.sql:113-150`, `SP/usp_ORDE_NewOrder.sql:203-213`, `:453` |
| R-21 | «Kopieren»: Checkliste wählen (Pflicht), wahlweise «Unterauftrag»; die Kopie liegt im selben Dossier und erhält die Schritte der gewählten Checkliste. | `PM:2147-2212`, `CTX:429-442`, `SP/usp_ORDE_CopyOrder.sql:134-141`, `:871` |
| R-22 | «Löschen»: mit Rückfrage; der Auftrag entscheidet, ob er löschbar ist (im Original: höchster Etappenstatus unter 17). Verknüpfung und Schritte werden mitgelöscht. | `PM:2118-2145`, `SP/usp_ORDE_DeleteOrder.sql:35`, `:51-66` |
| R-23 | «Transfer»: nur für Benutzer mit dem Kennzeichen «Auftragstransfer»; die gewählten Aufträge und ihre Unteraufträge wechseln samt Verknüpfung und Schritten ins Zieldossier. Bereich und Sparte der Aufträge bleiben. | `PM:1407-1421`, `PM:2268-2333`, `SP/usp_ORDE_TransferOrder.sql:76-108` |
| R-24 | Auftragsleiste und «Neue Rechnung» sind gesperrt, wenn das Dossier nicht aktiviert, inaktiv oder abgeschlossen ist (Abschlussdatum vor heute), oder wenn der Kunde gesperrt ist. | `PM:1258-1299`, `PM:1336-1405`, `PM:534-559` |
| R-25 | Das Setzen eines Schritts bleibt auch im abgeschlossenen Dossier möglich (gesperrt werden nur die beiden Leisten). | `PM:1376-1401` |

### 4.5 Abschluss

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-26 | Frühestes Abschlussdatum = Maximum aus dem spätesten Termin («Datum von») einer nicht gelöschten Etappe der nicht gelöschten Aufträge des Dossiers und dem spätesten Rechnungsdatum der nicht gelöschten Rechnungen des Dossiers. | `SP/usp_PROJ_GetMaxDateForClosing.sql:45-64` |
| R-27 | Solange ein Mietartikel offen ist (Menge grösser als zurückgegebene Menge, Position nicht geschlossen, Artikelgruppe nicht «Lagermiete»), ist kein Abschluss möglich (im Original: frühestes Datum 31.12.2099, Meldung «Offenes Mietartikelkonto»). | `SP/usp_PROJ_GetMaxDateForClosing.sql:26-43`, `PM:1823-1826` |
| R-28 | Ein gewähltes Datum vor dem frühesten Abschlussdatum wird abgelehnt (Meldung mit dem frühesten Datum). | `PM:1809-1829` |
| R-29 | Wer darf, Firma 1: das erste Abschlussdatum jeder, der die Maske bedienen darf; ein bestehendes ändern nur, wer «Kann Kunde sperren» trägt oder eine von zwei festen Rollen hat. Übrige Firmen: jedes Setzen nur mit «Kann Kunde sperren». | `CTX:791-793` |
| R-30 | Wirkung in anderen Masken (nur im Client): Auftrag: bei Abschluss vor heute keine neuen Etappen, kein Kopieren, Löschen, Speichern; Etappendatum nach dem Abschlussdatum wird mit Rückfrage zurückgesetzt. Rechnung: Rechnungsdatum nicht nach dem Abschlussdatum und nach dem Abschluss nicht mehr änderbar; «Rechnung kopieren» gesperrt. | `FRM/xsOrderManager.cs:591-604`, `:735-753`, `FRM/xsInvoiceManager.cs:322-347`, `:1096-1105` |

### 4.6 Reine, getestete Funktionen

| Funktion | Inhalt |
|---|---|
| `DossierNumber.Prefix(orderDate, branchNumber)` | `2JJMMSS`; Sparten-Nummer ausserhalb 0 bis 99: Regelverletzung |
| `DossierNumber.Compose(prefix, serial)`, `Range(prefix)`, `Format(number)` | Zusammensetzen, Nummernkreis, Darstellung mit Punkten |
| `Dossier.StateOn(today)`, `Dossier.IsLockedOn(today)` | Zustand nach 3.5; gesperrt = inaktiv oder Abschlussdatum vor heute |
| `DossierChecklistRules.Evaluate(steps)` | Entscheidungstabelle aus 4.2 |
| `DossierChecklistRules.StepsToResetWhenUndone(steps, stepId)` | folgende zwingende Schritte |
| `ChecklistStepActions.FromContextType(number)`, `ResolveReference(...)` | R-17, R-18 |
| `DossierClosingRules.EarliestClosingDate(latestTaskDate, latestInvoiceDate)`, `CanClose(...)` | R-26 bis R-28 |
| `DossierResponsibilityRules.Check(...)` | R-03 |

### 4.7 Vermutete Fehler des Originals (aus dem Code gelesen, nicht an Daten geprüft)

| Nr. | Befund | Fundstelle | Nachbau |
|---|---|---|---|
| F-01 | Nummer als `MAX + 1` ohne Sperre, in einem eigenen Aufruf vor dem Speichern; kein eindeutiger Index auf der Nummer. Zwei gleichzeitige Aktivierungen können dieselbe Nummer erhalten. Die 1000. Nummer eines Monats und einer Sparten-Nummer führt zu einem Umwandlungsfehler. | `SP/usp_PROJ_NO_GetProjectNo.sql:58-70`, `PM:1754-1779`, `output/db/XS_ERP_V250_Welti/raw/indexes.json` (nur nicht eindeutige Indizes auf `tblProject`) | 3.6 |
| F-02 | «Auftrag kopieren» in einen anderen Bereich ruft die Nummernprozedur mit verschobenen Parametern (Sparte an der Stelle des Bereichs, Sparte fehlt). Das neue Dossier erhält die Nummer 0 oder eine Nummer ohne Sparte. | `SP/usp_ORDE_CopyOrder.sql:190` gegen `SP/usp_PROJ_NO_GetProjectNo.sql:22-25`, `:50-51` | Nummer immer über `CreateDossier` |
| F-03 | Dieselbe Stelle schreibt den Termin des Quellauftrags auch ins Abschlussdatum. Das so entstandene Dossier ist von Beginn an abgeschlossen, sobald der Termin in der Vergangenheit liegt. | `SP/usp_ORDE_CopyOrder.sql:204-206`, Spaltenfolge `TBL/tblProject.sql:16-18` | kein Abschlussdatum beim Anlegen |
| F-04 | Der Wechsel der Dossier-Checkliste setzt alle Auftragsverknüpfungen und Auftragsschritte des Dossiers wieder auf «nicht gelöscht», auch die eines früher gelöschten Auftrags. Ein gelöschter Auftrag erscheint danach wieder in der Auftragsliste. | `SP/usp_PROJ_InitNewProjectDetailStep.sql:208-223`, `SP/usp_ORDE_DeleteOrder.sql:51-66`, `PM:2049-2060` | der Wechsel berührt nur die Schritte des Dossiers |
| F-05 | Die Schritte entstehen über eine globale Hilfstabelle mit festem Namen; zwei gleichzeitige Aufrufe stören sich. | `SP/usp_PROJ_InitNewProjectDetailStep.sql:53-71`, `:299` | entfällt |
| F-06 | Die Sperre zwingender Schritte ist nur ein graues Bild: Der Klick prüft sie nicht, und die Datenbank auch nicht. | `PM:1573-1605`, `PM:831-846` | der Server lehnt «erledigt» an einem gesperrten Schritt ab |
| F-07 | Schlägt die Prüfung des Abschlussdatums fehl, wird der Fehler verschluckt und ohne Prüfung abgeschlossen. | `PM:1807-1838` | ohne Prüfergebnis kein Abschluss |
| F-08 | Ein inaktives Dossier lässt sich nicht mehr laden: Die Maske übergibt «Aktiv» nicht, die Vorgabe ist 1. Die Suche findet es (ohne Haken «Aktiv»), das Öffnen liefert keine Zeile. | `SP/usp_PROJ_InitGetProject.sql:36`, `:96`, `SP/usp_PROJ_GetProject.sql:170-173`, `CTX:571-580`, `CTX:645` | lesbar, vom Administrator wieder aktivierbar |
| F-09 | Suche: Sparte und Kunde filtern über die Aufträge; ein Dossier ohne Auftrag wird damit nicht gefunden. Ein Dossier ohne Kunde wird nie gefunden. Die Spalte «Kunde» der Treffer ist immer leer, weil die Maske `@IsShowCustomerName` nicht übergibt. Suchtexte werden in SQL verkettet. | `SP/usp_PROJ_GetProjectList.sql:173-182`, `:251-255`, `:272-275`, `:453-495`, `:292`, `:338`, `:344`, `:350`, `CTX:289-318`, `CTX:982` | Suche über die Felder des Dossiers, Kundenname in der Liste, keine verketteten Abfragen |
| F-10 | Ein beim Erzeugen abgelegtes PDF hat keinen Ordner und einen festen Benutzer als Ersteller; die Dokumenttabelle der Maske zeigt nur Dokumente des gewählten Ordners. | `REP/xsWordOrderManager.cs:447-467`, `CTX:861` | Ablage in einem Ordner, Ersteller = Benutzer (bei Welti heute ausgeschaltet, 2.3) |
| F-11 | Dokumente: Löschen von Dokument und Ordner ist endgültig; der Schutz vor doppelten Dokumenten greift nicht, weil die Maske für neue Dokumente -1 statt 0 sendet. | `SP/usp_COMM_SaveDocument.sql:48-60`, `:64-67`, `DFB:777-804`, `DFB:993-1013` | Abschnitt 6.6 |
| F-12 | Die Sperre nach dem Abschluss ist uneinheitlich: Dossier «vor heute», Rechnung «heute oder früher», Auftrag nur bei Abschlussart 3. | `PM:1393`, `FRM/xsInvoiceManager.cs:337-339`, `:1097`, `FRM/xsOrderManager.cs:592-593` | eine Regel: gesperrt ab dem Tag nach dem Abschlussdatum |
| F-13 | Die Liste «offene Akonto» liest Zahlungen nur, wenn die Datenbank einen anderen Kundennamen trägt; in der Welti-Datenbank gilt jede Akonto-Rechnung mit Betrag als offen. | `SP/usp_PROJ_LL_GetOpenAkonto.sql:69-90`, `:92-101`, `:118` | nicht Teil des Dossiers (Frage 5) |
| F-14 | Fest verdrahtet: eine Benutzernummer je Firma als Vorgabe für den Verkäufer; zwei Rollennummern für das Abschlussrecht. | `CTX:39`, `CTX:51`, `CTX:792` | keine festen Nummern (Frage 2, Abweichung A-Dos-08) |
| F-15 | `usp_ORDE_DeleteOrder` löscht nichts, wenn der Auftrag keine Etappe hat (`MAX` ist dann leer); die Maske entfernt die Zeile trotzdem aus der Liste, bis neu geladen wird. Betrifft den Entwurf «Auftrag». | `SP/usp_ORDE_DeleteOrder.sql:35`, `PM:2137-2142` | Antwort des Auftrags wird ausgewertet |
| – | Projektkosten-Übertrag: Zeilen einer Leistungsart werden mehrfach übertragen. Steht bereits im Register (A-008). | `SP/usp_PROJ_TransferProjectCosts.sql:98` | nicht Teil des Dossiers (6.8) |

---

## 5. Abläufe und Aktionen

«Server» heisst immer: Recht, Mandant und Versionsmarke werden im Befehl geprüft.

| Aktion | Vorbedingung | Wirkung | Nebenwirkungen | Über Modulgrenzen |
|---|---|---|---|---|
| **Neu** | Recht `project.dossiers.edit` | Leeres Formular im Browser; Bereich = Bereich des Benutzers. Nichts wird gespeichert. | – | Auswahllisten: Bereich/Sparte, Kunden (Suche), Benutzer |
| **Offerte wählen** | Formular neu, noch nicht aktiviert | R-05 füllt das Formular | – | Offerte liefert Vorschlag (6.4) |
| **Dossier aktivieren** (`CreateDossier`) | R-01 bis R-04; Sparte gehört zum Bereich; Kunde nicht gesperrt; Offerte, falls gewählt, vorhanden und nicht gelöscht | Dossier mit Nummer entsteht (3.6) | Zähler; Anzeigekopien von Kunde und Offerte; Dossier erscheint in «geänderte Dossiers» (6.8) | Kunde, Sparte, Benutzer, Offerte über Ports |
| **Kopieren eines Dossiers** | – | Gibt es im Original nicht; wird nicht gebaut. | – | – |
| **Checkliste zuweisen / wechseln** (`AssignDossierChecklist`) | Dossier vorhanden, aktiv; Checkliste nach R-11 oder «keine» | R-12, R-13 | Rückfrage in der Oberfläche, wenn Schritte bereits gekennzeichnet sind | – |
| **Schritt erledigt / nicht benötigt** (`SetDossierStepDone`, `SetDossierStepNotNeeded`) | Dossier aktiv; für «erledigt = ja» muss der Schritt freigegeben sein (4.2) | Kennzeichen, Benutzer, Zeit; beim Zurücknehmen eines zwingenden Schritts die Folgeschritte | – | – |
| **Schritt-Aktion** | Aktion freigegeben (4.2), Bezugsdatensatz vorhanden | Maske öffnen bzw. Dokument erzeugen oder Arbeitspapier drucken | bei Dokumenten später Ablage als PDF | die Oberfläche ruft die API von Offerte oder Auftrag; das Dossier liefert nur Art, Bezug und Vorlage |
| **Auftrag hinzufügen** (`AddOrderToDossier`) | Dossier nicht gesperrt (R-24), Kunde nicht gesperrt, Checkliste nach R-11 | Auftrag entsteht im Modul Aufträge (aus Offerte oder leer, R-20); Verknüpfung und Schritte entstehen | Auftragsnummer vergibt der Auftrag | Port `IDossierOrderGateway.CreateAsync` |
| **Auftrag kopieren** (`CopyOrderInDossier`) | wie oben; Quelle liegt im Dossier | R-21 | – | Port `CopyAsync` |
| **Auftrag löschen** (`RemoveOrderFromDossier`) | Recht `project.dossiers.delete`; Dossier nicht gesperrt | R-22; lehnt der Auftrag ab, bleibt alles | – | Port `DeleteAsync` |
| **Transfer** (`TransferDossierOrders`) | Kennzeichen «Auftragstransfer»; Quelle und Ziel nicht gesperrt; Ziel ungleich Quelle | R-23 | – | Port `MoveAsync` (liefert auch die Unteraufträge) |
| **Zuständigkeit ändern** (`ChangeDossierResponsibility`) | Administrator; R-03 | drei Benutzer neu | «geänderte Dossiers» | Benutzer über Port |
| **Aktiv / inaktiv** (`SetDossierActive`) | Administrator | Kennzeichen | – | – |
| **Abschliessen** (`SetDossierClosingDate`) | R-26 bis R-29; die Fakten müssen vollständig vorliegen | Abschlussdatum gesetzt, geändert oder entfernt | «geänderte Dossiers»; Sperre für Auftrag und Rechnung | Port `IDossierClosingFacts` |
| **Neue Rechnung / Rechnung öffnen / Aufträge schliessen** | Rechnung gebaut; Dossier nicht gesperrt (nur «Neue Rechnung») | öffnet die Maske Rechnung mit Dossier, Kunde, Bereich, Sparte und markiertem Auftrag | – | reine Navigation; Listen kommen von der API der Rechnung |
| **Drucken, Mailen** | – | Die Maske hat keinen eigenen Druck und keinen Mailversand; gedruckt wird über Schritt-Aktionen (Auftragsdokumente). | – | – |
| **Löschen eines Dossiers** | – | Im Original nicht möglich (2.3); wird nicht gebaut. Soft Delete bleibt der Datenpflege vorbehalten. | – | – |
| **Dokumente** (Ordner, Hochladen, Umbenennen, Verschieben, Löschen, Vorschau) | Dokumentablage gebaut | siehe 6.6 | – | Bauteil der Dokumentablage |

Journal: Die Maske hat keinen Befehl, der ein Adressjournal schreibt (Befehlsliste `CTX:725-758`). Zähler: nur die Dossiernummer.

---

## 6. Schnittstellen

### 6.1 Wie Module zusammenarbeiten (Festlegung für dieses Modul)

Die Module verweisen nicht aufeinander (keine Projektverweise zwischen
`H/src/Modules/*`), und der Rahmen kennt bisher nur Aufrufe aus der Oberfläche. Das Dossier
braucht aber Aufrufe auf dem Server (Nummer braucht die Sparten-Nummer, «Auftrag hinzufügen»
legt einen Auftrag an). Festlegung:

1. **Ports.** Was das Dossier von anderen Modulen braucht, steht als Schnittstelle mit
   einfachen Datensätzen (nur `Guid`, Zahlen, Texte, Daten) im eigenen Modul unter
   `Helios.Modules.Project.Application/Common/Ports/`, eine Datei je Port (Vertrag 1.1, M-2; die
   erste Fassung sah die Ports je Paket-Ordner vor). Die Datei gehört dem Paket, das 6.4 nennt.
2. **Adapter im Host.** Die Umsetzung liegt in `H/src/Helios.Api/Integration/Project/`; der Host
   kennt alle Module und ruft dort deren Abfragen und Befehle über `ISender` auf.
3. **Platzhalter.** Solange das andere Modul fehlt, registriert das Modul selbst eine Umsetzung
   «nicht verfügbar» (`TryAdd…`); die Abfrage `GetDossierCapabilities` sagt der Oberfläche, was
   verfügbar ist, und die Oberfläche blendet den Rest aus. Die Umsetzung heisst `Unavailable<Port>`
   und steht in der Datei des Ports; jeder Port zu Offerte und Auftrag trägt `IsAvailable`
   (Vertrag 1.1, M-5). Die Adapter trägt `AddHeliosIntegration` im Host ein (M-6).
4. **Angebot.** Was das Dossier anderen anbietet, sind öffentliche Abfragen und Befehle
   (MediatR) in `Helios.Modules.Project.Application/DossierIntegration/`; die anderen Module
   erreichen sie über ihre eigenen Ports und Adapter im Host oder über die API.

Die Entwürfe «Offerte» und «Auftrag» sind gleichzeitig entstanden; der Abgleich der Namen und der
offenen Punkte steht in 6.9 und ist im Vertrag entschieden. Für Ports, Adapter, Registrierung und
Schreibaufrufe über Modulgrenzen gilt Vertrag 1 (insbesondere 1.2: fremder Schreibaufruf vor den
eigenen Änderungen; Nachmeldungen zuletzt).

### 6.2 Vorhandene Abfragen, die gebraucht werden

| Bedarf | Vorhanden | Stelle |
|---|---|---|
| Kunde suchen und lesen (Name, Nummer, gesperrt, aktiv, gelöscht) | `SearchCustomerOptions`, `GetCustomerOption`; `GET api/v1/customer/customers/options`, `…/options/{id}` | `H/src/Modules/Helios.Modules.Customer/Helios.Modules.Customer.Application/Customers/CustomerOptionQueries.cs:30-55`, `:97` |
| Kunde zu einer Adresse (für R-05) | `SearchCustomerOptions { AddressId }` | ebenda `:39` |
| Bereiche mit Sparten und Sparten-Nummer | `GetDepartment`, Auswahl `GET api/v1/system/departments/options` | `H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Departments/DepartmentQueries.cs:48-58`, `DepartmentDtos.cs:22-25` |
| Checklisten mit Punkten, auch gelöschte | `ListProjectChecklistOptions`, `GetProjectChecklistTemplate`; `GET api/v1/project/checklists/options` | `H/src/Modules/Helios.Modules.Project/Helios.Modules.Project.Application/Checklists/ProjectChecklistQueries.cs:82-86`, `:131`; Repository `IProjectChecklistRepository.FindIncludingDeletedAsync` |
| Dokumentvorlagen der Punkte | `GET api/v1/document/text-documents/options` | `H/src/Modules/Helios.Modules.Document/Helios.Modules.Document.Application/TextDocuments/TextDocumentOptionQueries.cs:34` |
| Typen (Verkehrsträger 1240 für die Suche) | `GET api/v1/system/types/lookup/{groupKey}` | `H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Api/TypesController.cs:59` |
| Administrator | Recht `system.administrator` | `H/src/Modules/Helios.Modules.Customer/Helios.Modules.Customer.Application/Customers/CustomerPermissions.cs:22` |
| Bereich des angemeldeten Benutzers (Oberfläche) | `SessionInfo.department` | `H/web/src/features/auth/authApi.ts:41-42` |
| PDF erzeugen | `IPdfRenderer` | `H/docs/druck/druckgrundlage.md` |

### 6.3 Was dort noch fehlt

| Nr. | Fehlt | Wofür | Vorschlag |
|---|---|---|---|
| V-1 | Benutzer-Auswahl, die nur eine Anmeldung verlangt (`ListUsers` und `GetUser` gehören zur Maske «Benutzer») | Auswahl und Prüfung der drei Zuständigen; Kennzeichen «Aussendienst», «Vermittler», «Kann Kunde sperren», «Auftragstransfer»; Bereich des Benutzers auf dem Server | Systemverwaltung: `ListUserOptions`, `GetUserOption(Guid)` mit Id, Anzeigename, Kürzel, Bereich, den vier Kennzeichen, gesperrt; `GET api/v1/system/users/options`. Brauchen auch Offerte und Auftrag: einmal zentral bauen. |
| V-2 | Maske mit Datensatz öffnen: `openScreen` nimmt nur den Schlüssel der Maske (`H/web/src/app/Shell.tsx:125`), `ScreenProps` kennt keinen Datensatz (`H/web/src/app/screenProps.ts`) | Schritt-Aktion «Offerte/Auftrag öffnen», «Neue Rechnung», Sprung vom Auftrag ins Dossier | Rahmen: `openScreen(screenKey, request?)` und `ScreenProps.request?: { recordId?: string; action?: string; payload?: unknown; nonce: number }`. Zentral, für alle Geschäftsmasken. |
| V-3 | Adapter-Ordner im Host und Registrierung | Abschnitt 6.1 | `H/src/Helios.Api/Integration/<Modul>/`; Registrierung nach den Modulen in `Program.cs` |
| V-4 | Dokumentablage mit Dateispeicher (`IFileStorage` ist nur eine Schnittstelle ohne Umsetzung, `H/src/Helios.Shared/Helios.Shared.Application/Abstractions/IFileStorage.cs`) | Reiter «Dokumente» | Abschnitt 6.6 |
| V-5 | Eintrag im Menükatalog | Recht der Maske | `["Project"] = "project.dossiers"` in `MenuCatalog.cs`; Eintrag in `screens.tsx` |

V-1 bis V-5 sind zentrale Vorarbeiten; Signatur, Ort und Reihenfolge stehen im Vertrag, Abschnitt 5
(V-1 → VA-1, V-2 → V-04, V-3 → V-03, V-4 → V-12, V-5 → V-13). Dazu kommt V-05 (Kunden gebündelt
nach Ids) für die Kundennamen der Auftragsliste.

### 6.4 Was das Dossier von anderen braucht (Ports)

```csharp
// Alle Ports liegen unter Helios.Modules.Project.Application/Common/Ports (Vertrag 1.1, M-2); der Vermerk «Paket n» nennt den Besitzer.
// Die Ports zu Offerte und Auftrag stehen verbindlich im Vertrag 2.5 (P-3 bis P-7), ihre Datensätze in 2.6.
// Paket 1
public sealed record DossierCustomerInfo(Guid Id, int Number, string Name, bool IsActive, bool IsBlocked, bool IsDeleted);
public interface IDossierCustomerReader
{
    Task<DossierCustomerInfo?> FindAsync(Guid customerId, CancellationToken ct);
    Task<IReadOnlyList<DossierCustomerInfo>> FindManyAsync(IReadOnlyCollection<Guid> customerIds, CancellationToken ct);   // gebündelt (Vertrag 2.1, K-2)
}

public sealed record DossierBranchInfo(Guid DepartmentId, Guid BranchId, int BranchNumber, bool IsDeleted);
public interface IDossierBranchReader { Task<DossierBranchInfo?> FindAsync(Guid departmentId, Guid branchId, CancellationToken ct); }

public sealed record DossierUserInfo(Guid Id, string DisplayName, Guid? DepartmentId,
    bool IsFieldStaff, bool IsMiddleman, bool CanLockCustomers, bool CanTransferOrders, bool IsLocked);
public interface IDossierUserReader { Task<DossierUserInfo?> FindAsync(Guid userId, CancellationToken ct); }

public sealed record DossierQuotationInfo(Guid Id, string Number, Guid DepartmentId, Guid? BranchId, Guid? CustomerId, bool IsDeleted);
public interface IDossierQuotationReader { bool IsAvailable { get; } Task<DossierQuotationInfo?> FindAsync(Guid quotationId, CancellationToken ct); }
public interface IDossierQuotationWriter { bool IsAvailable { get; } Task<Result> AssignCustomerAsync(Guid quotationId, Guid customerId, CancellationToken ct); }

/// Suche nach Angaben von Auftrag und Rechnung: liefert die Ids der Dossiers, höchstens `limit` + 1.
/// Ohne Abgangs- und Ankunftshafen: die beiden Felder tragen im Original anderes (Vertrag 2.9; D-Dos-14).
public sealed record DossierRelatedCriteria(int? OrderNumberFrom, int? OrderNumberTo, long? InvoiceNumberFrom, long? InvoiceNumberTo,
    string? OrderTitle, DateOnly? TaskDateFrom, DateOnly? TaskDateTo, string? CustomerReference, decimal? VolumeM3, int? CarrierType,
    string? EtsCity, string? EtaCity, string? LoadingCity, string? UnloadingCity);
public interface IDossierRelatedSearch { bool IsAvailable { get; } Task<IReadOnlyList<Guid>> FindDossierIdsAsync(DossierRelatedCriteria criteria, int limit, CancellationToken ct); }

// Paket 3 – nach Vertrag 2.5 (P-3) und 2.6: Kurzangabe ohne Kundenname, mit CustomerId und Versionsmarke; Auftragsnummer int;
// NewOrderForDossier entfällt, weil der Auftrag seine Vorgaben über GetDossierSummaries selbst holt.
public sealed record DossierOrderSummary(Guid OrderId, int Number, string Title, int Status, Guid? CustomerId, Guid? ParentOrderId,
    Guid? QuotationId, uint Version, bool IsDeleted);
public interface IDossierOrderGateway
{
    bool IsAvailable { get; }
    Task<Result<IReadOnlyList<DossierOrderSummary>>> ListAsync(Guid dossierId, CancellationToken ct);          // alle Aufträge mit dieser DossierId (Wahrheit beim Auftrag)
    Task<Result<Guid>> CreateAsync(Guid dossierId, Guid? quotationId, CancellationToken ct);                    // aus Offerte, wenn quotationId gesetzt
    Task<Result<Guid>> CopyAsync(Guid sourceOrderId, Guid departmentId, Guid? branchId, bool asSubOrder, CancellationToken ct);   // Bereich und Sparte des Dossiers
    Task<Result> DeleteAsync(Guid orderId, uint expectedVersion, CancellationToken ct);                         // lehnt ab, wenn nicht löschbar
    Task<Result<IReadOnlyList<Guid>>> MoveAsync(IReadOnlyCollection<Guid> orderIds, Guid targetDossierId, CancellationToken ct); // alle verschobenen Ids, samt Unteraufträgen
}

// Paket 4
/// IsComplete = false, solange Auftrag, Rechnung oder Mietkonto nicht antworten können.
public sealed record DossierClosingFacts(DateOnly? LatestOrderTaskDate, DateOnly? LatestInvoiceDate, bool HasOpenRentItems,
    int OrderCount, bool OrdersKnown, bool InvoicesKnown, bool RentAccountKnown);
public interface IDossierClosingFacts { bool IsAvailable { get; } Task<DossierClosingFacts> GetAsync(Guid dossierId, CancellationToken ct); }
```

Was die Module dafür anbieten müssen (aus Sicht des Dossiers; die verbindlichen Namen und
Signaturen stehen im Vertrag 2.2 und 2.4: `GetOfferSummaries`, `AssignOfferCustomer`,
`SearchOfferOptions`, `GetOfferDossierProposal`; `ListOrdersOfDossier`, `CreateOrder`, `CopyOrder`,
`DeleteOrder`, `MoveOrderToDossier`, `FindDossierIdsByOrderCriteria`, `GetDossierOrderFacts`):

| Modul | Abfrage oder Befehl | Inhalt |
|---|---|---|
| Offerten | Auswahl für den Dialog «Offerte wählen» (API) | Suche nach Bereich, Sparte, Status; Offertennr., Datum, Kunde (`CTX:352-361`, `CTX:1042`) |
| Offerten | Vorschlag für ein Dossier (API) | Sparte, Kunde, Rechnungsadresse, Adresse, Titel, drei Benutzer, Datum der ersten Etappe (R-05) |
| Offerten | Kurzangaben einer Offerte (Port) | Id, Nummer, Bereich, Sparte, gelöscht |
| Offerten | Kunde einer Offerte setzen, die keinen trägt (Port) | R-05a |
| Aufträge | Kurzangaben mehrerer Aufträge (Port) | Nummer, Titel, Kundenname, Status, übergeordneter Auftrag, gelöscht (`SP/usp_PROJ_GetProjectDetail.sql:77-104`) |
| Aufträge | Auftrag für ein Dossier anlegen, kopieren, löschen, in ein Dossier verschieben (Port) | R-20 bis R-23; der Auftrag setzt seine Dossier-Id selbst |
| Aufträge | Dossiers zu Suchangaben; spätester Etappentermin je Dossier (Port) | Suche (2.4), R-26 |
| Aufträge | Dokument zu einem Auftrag erzeugen, Arbeitspapier drucken, Etappen eines Auftrags zur Auswahl (API) | Schritt-Aktionen 1000, 1001, 1002 |
| Rechnung | Rechnungen eines Dossiers; spätestes Rechnungsdatum je Dossier; Dossiers zu Rechnungsnummern | «Rechnung öffnen», R-26, Suche |
| Mietkonto | offene Mietartikel je Dossier | R-27 |

### 6.5 Was das Dossier anderen anbietet

Abfragen verlangen nur eine Anmeldung, Befehle das genannte Recht. Ordner
`Helios.Modules.Project.Application/DossierIntegration/` (Paket 4), wo nicht anders vermerkt.

| Name | Für | Inhalt |
|---|---|---|
| `SearchDossierOptions` (Paket 1; `GET api/v1/project/dossiers/options`) | Auftrag, Rechnung, Serienrechnung, Mietkonto, Zieldossier beim Transfer | Suche nach Nummer, Bezeichnung, Kunde; Filter Bereich, nur offene; Seite. Zeile: Id, Nummer, Bezeichnung, Kundenname, Zustand, Abschlussdatum (ersetzt `usp_PROJ_GetProjectList` als Auswahlliste, `SP/usp_INVOv3_GetProjectList.sql:40`) |
| `GetDossierOption(Guid)` (Paket 1) | alle | ein Dossier, auch gelöscht oder inaktiv |
| `GetDossierSummaries(ids)` | Auftrag, Rechnung | `DossierSummaryDto` nach Vertrag 2.6: Id, Nummer, Bezeichnungen, Kunde (nur Id, ohne Name), Bereich, Sparte, drei Benutzer, Bestelldatum, Offerte und der Zustand `IsActive`, `IsOpen`, `ClosingDate`, `IsLocked` (Vertrag 2.9; keine Abschlussart). Einzige Quelle des Auftrags für Vorgaben und Sperre (ersetzt die Zugriffe in `SP/usp_ORDE_NewOrder.sql:203-213`, `:453`) |
| `FindDossiersByQuotation(quotationId)` | Offerte («Dossier zur Offerte finden», Löschverbot der Offerte; Vertrag 2.5 P-8); Hinweis beim Wählen einer Offerte | Liste der nicht gelöschten Dossiers mit dieser Offerte, als `DossierSummaryDto` (Vertrag 2.3) |
| `GetDossierLockState(dossierId)` (`GET …/{id}/lock`) | Auftrag, Rechnung | `IsLocked`, `ClosingDate`, `IsActive`; Grundlage für R-30 auf dem Server |
| `GetOrderChecklistFlags(orderIds)` | Serienrechnung | je Auftrag: Checkliste, «Serienrechnung», «Vorauszahlung» (`SP/usp_INVOv4_InitNewInvoiceSeries.sql:434-442`, `:455-463`) |
| `EnsureDossierOrderLink(dossierId, orderId, checklistId)` (Paket 3; Recht `edit`; Route `PUT …/{id}/orders/{orderId}/checklist`) | Oberfläche des Dossiers («Checkliste nachtragen» für einen Auftrag ohne Verknüpfung, Vertrag 1.2 S-6); später Lager-Schnittstellen, Mietartikel-Transfer | Verknüpfung anlegen oder eine in einem anderen Dossier liegende samt Schritten hierher umhängen; besteht sie, werden die Schritte neu angelegt (`SP/usp_PROJ_InitNewProjectDetailStep.sql:189-197`, Aufrufer `:15`) |
| `RemoveDossierOrderLink(orderId)` (Paket 3) | vorgemerkt für Lager-Schnittstellen; der Auftrag ruft es nicht auf, weil Anlegen, Kopieren, Verschieben und Löschen immer über die Befehle des Dossiers laufen (Vertrag 2.3, 2.8) | Verknüpfung und Schritte löschen |
| `MoveDossierOrderLinks(orderIds, targetDossierId)` (Paket 3) | Auftrag | Verknüpfungen und Schritte umhängen |
| `ListDossierLedgerRecords(changedSince, page)` | Abacus-Schnittstelle | 6.8 |
| `ResolveDossierLegacyIds(legacyIds)` | Übernahme anderer Module | alte Nummer → Id |
| `GetDossierCapabilities` (`GET …/capabilities`) | Oberfläche | welche Ports verfügbar sind |

«Dossier zu einer Offerte anlegen» ist kein eigener Befehl: Die Maske Offerte öffnet die Maske
Dossier im Zustand «Neu» mit der Offerte (V-2, `action = "newFromQuotation"`); angelegt wird mit
`CreateDossier`. So macht es das Original aus dem Adress-Cockpit mit dem Kunden
(`FRM/xsAddressCRMManager.cs:1141-1165`, `CTX:41-53`). «Schritte einer Checkliste für einen
Auftrag anlegen» ist `EnsureDossierOrderLink`; die Offerte hat keine eigenen Schritte (ihre
Schritte sind die des Dossiers mit Referenz 10).

Später, mit Auftrag und Lager, nur als Signatur vorgemerkt: `CreateDossierForCopiedOrder` (Ersatz
für `SP/usp_ORDE_CopyOrder.sql:183-224`, ohne F-02 und F-03) und `FindOrCreatePeriodDossier`
(Jahresdossier je Kunde der Lager-Schnittstellen, `SP/usp_WMS_ORDE_SaveOrder.sql:203-219`,
`:305-327`, `SP/usp_WEBAPI_INVOv2_InitNewInvoice.sql:143-156`, `:207-235`).

### 6.6 Dokumentablage: was das Dossier erwartet

Im Altsystem liegen die Dokumente als Binärfeld in `tblDocument` (`TBL/tblDocument.sql:14`), dem
Besitzer zugeordnet über `(intSchemaTableID, intDataID)`; das Dossier ist die Schema-Tabelle 71
(`CTX:273`, `CTX:473`). Es gibt genau eine Ordnerebene (`TBL/tblDocumentGroup.sql:6-20`, keine
Eltern-Spalte), und ohne gewählten Ordner lässt sich nichts ablegen (`DFB:1136-1166`). Die
Grösse einer Datei ist begrenzt (Einstellung `uploadsize`, `DFB:797-802`; bei Welti 20 MB laut
`output/analysis/framework/10-integrations.md:65`).

Die Ablage wird im Modul Dokumente gebaut, nicht hier. Das Dossier erwartet:

1. **Besitzer.** Schlüssel `(OwnerType, OwnerId)` mit `OwnerType = "dossier"` und der Id des
   Dossiers. Für die Übernahme: Schema-Tabelle 71 mit `intDataID` = alte Dossiernummer intern
   (`intProjectID`); das Dossier liefert die Zuordnung über `ResolveDossierLegacyIds`.
2. **Bauteil der Oberfläche.**
   `DocumentArchivePanel({ ownerType, ownerId, readOnly })` aus
   `web/src/features/document/archive/`: Ordner (eine Ebene: anlegen, umbenennen, löschen),
   Dokumente des Ordners (hochladen auch mehrfach und per Ziehen, umbenennen, verschieben,
   löschen, herunterladen), Vorschau für PDF. Das Dossier bettet es im Reiter «Dokumente» ein.
3. **Zugriff.** Die Ablage fragt den Besitzer: Schnittstelle
   `IDocumentOwnerAccess { string OwnerType; Task<DocumentOwnerAccess> GetAsync(Guid ownerId, ICurrentUser user, ct); }`
   mit `CanRead`, `CanWrite`, `Exists`. Das Dossier setzt sie um: lesen mit
   `project.dossiers.view`, schreiben mit `project.dossiers.edit`.
4. **Ablage vom Server aus.**
   `IDocumentArchive.StoreAsync(ownerType, ownerId, folderName, title, contentType, content, ct)`
   für erzeugte PDF (im Original `usp_COMM_SaveDocument` mit Schema-Tabelle 71,
   `REP/xsWordOrderManager.cs:447-467`); der Ordner wird bei Bedarf angelegt (F-10).
5. **Verhalten.** Löschen als Soft Delete mit Rückfrage (F-11); Umbenennen und Verschieben ohne
   erneutes Hochladen (im Original wird der Inhalt jedes Mal neu übertragen, `DFB:480-511`,
   `:537-584` laut `output/analysis/framework/17-manager-project-documents-misc.md:245-246`);
   gleicher Titel im selben Ordner erhält einen Zusatz statt einer zweiten gleichnamigen Zeile.
6. **Nicht verlangt.** Outlook-Anbindung über das Windows-Programm, Notizen als formatierter
   Text und die Vorschau von Mail-Dateien: Entscheid der Dokumentablage.

Bis die Ablage gebaut ist, zeigt die Maske den Reiter nicht (`GetDossierCapabilities`).

### 6.7 Druck

Das Dossier selbst druckt nichts. Die Schritt-Aktionen 1000, 1001 und 1002 erzeugen Dokumente
des **Auftrags**: Im Original füllt `clsOrder.PrintWordOrder` eine Word-Vorlage mit den Daten
des Auftrags (`BL/clsOrder.cs:555-720`) und `PrintWorkingPaperOrder` wählt das Arbeitspapier
nach dem Dateinamen der Vorlage (`BL/clsOrder.cs:1252-1264`,
`output/analysis/framework/09-reporting-printing.md:205-222`). Im Nachbau baut das Modul
Aufträge das Druckdokument (`H/docs/druck/druckgrundlage.md`); der Schritt des Dossiers liefert
Auftrag, Vorlage (`TextDocumentId`) und Art der Aktion. Word-Vorlagen gibt es nicht mehr
(Register C-029); was aus den 616 Punkten mit Vorlage wird, ist Frage 1.

### 6.8 Buchhaltung (Abacus), Kostenübertrag, Akonto

- **Projektstamm.** Ein Trigger schreibt bei jedem Einfügen und Ändern von `tblProject` eine
  Zeile in die Zwischendatenbank der Buchhaltung: Nummer, drei Bezeichnungen, Adressnummer des
  Kunden, Erstellungsdatum, Abschlussdatum als Enddatum, Abacus-Nummern der drei Benutzer,
  Bereichs- und Sparten-Nummer (`TRG/utr_PROJ_InsUpdProject.sql:10-12`, `:39-94`). Der Nachbau
  hat keinen Trigger und noch keine Abacus-Schnittstelle. Das Dossier bietet
  `ListDossierLedgerRecords(changedSince, page)` mit genau diesen Angaben als Ids und Werten; die
  spätere Schnittstelle holt die Änderungen ab und übersetzt Mandant, Benutzer und Adresse.
- **Kostenübertrag.** `usp_PROJ_TransferProjectCosts` überträgt Mietartikel-Buchungen als
  Projektbuchungen; kein Aufruf aus einer Maske, gestartet von einem Auftrag des
  Datenbank-Agenten (`SP/usp_PROJ_TransferProjectCosts.sql:6-8`, `:29`, `:95-100`,
  `output/analysis/sp_coverage.json`). Gehört zu Mietkonto und Abacus; das Dossier liefert dafür
  nur die Nummer (`GetDossierSummaries`). Fehler A-008 steht im Register.
- **Akonto.** `usp_PROJ_LL_GetOpenAkonto` ist eine Druckliste über Rechnungen, in der ERP-Maske
  nicht erreichbar (2.3) und in der Welti-Datenbank ohne Zahlungsdaten (F-13). Gehört, falls
  gebraucht, zur Rechnung (Frage 5).

### 6.9 Abgleich mit den Entwürfen «Offerte» und «Auftrag»

Beide Entwürfe lagen beim Abschluss als Datei vor (`offerte-entwurf.md`, `auftrag-entwurf.md`) und
verwenden dieselbe Mechanik wie 6.1 (Ports im Modul, Adapter unter
`src/Helios.Api/Integration/<Modul>/`). Verglichen sind nur ihre Abschnitte zur Übergabe. Die
damals offenen Punkte sind im Vertrag entschieden (Zeile «Entschieden» unter der Tabelle):

| Nr. | Punkt | Vorschlag |
|---|---|---|
| G-1 | Der Auftrag erwartet vom Dossier `IDossierDirectory.GetAsync` mit Nummer, Kunde, Bereich, Sparte, drei Benutzern, Bestelldatum, Abschlussdatum, Offerte und einer Abschlussart. | `GetDossierSummaries` liefert alles ausser der Abschlussart (D-Dos-02); für die Sperre `IsLocked` aus `GetDossierLockState` verwenden. |
| G-2 | Der Auftrag legt mit `CreateOrder(DossierId, QuotationId?, …)` an und holt die Vorgaben selbst. Die Maske «Auftrag» soll «Neu» mit Auswahl des Dossiers bieten. | Der Adapter von `IDossierOrderGateway.CreateAsync` übergibt Dossier und Offerte. Ein in der Maske «Auftrag» angelegter Auftrag braucht eine Checkliste und ruft `EnsureDossierOrderLink`. |
| G-3 | `ListOrdersOfDossier` liefert keinen Kundennamen des Auftrags; die Auftragsliste des Dossiers zeigt ihn (2.1). | Feld ergänzen, oder die Spalte entfällt (dann als Abweichung führen). |
| G-4 | `MoveOrderToDossier(Id, DossierId)` nimmt Unteraufträge mit, meldet sie aber nicht zurück. | Rückgabe der Ids aller verschobenen Aufträge, damit das Dossier Verknüpfungen und Schritte umhängt. |
| G-5 | `DeleteOrder(Id, ExpectedVersion)` verlangt die Versionsmarke des Auftrags. | Kurzangaben des Auftrags um die Versionsmarke ergänzen; `RemoveOrderFromDossier` reicht sie durch. |
| G-6 | Die Offerte bietet `SearchOfferOptions`, `GetOfferSummary` und `GetOfferSnapshot`. Für R-05 fehlen in der Auswahlzeile Sparte, Rechnungsadresse, die drei Benutzer und das Datum der ersten Etappe; die Suche kennt keinen Filter nach Sparte. | Den Vorschlag für das Dossier aus `GetOfferSnapshot` bilden oder die Auswahlzeile ergänzen. |
| G-7 | Die Offerte führt den Status 10 «Dossier eröffnet» und nennt als Auslöser das Dossier. | Das Dossier setzt im Original keinen Status der Offerte (R-05a). Soll es im Nachbau so sein, braucht die Offerte dafür einen Befehl; sonst bleibt 10 ein von Hand gesetzter Wert. |
| G-8 | Mehrere Aufträge zur selben Offerte: Die Offerte überlässt den Entscheid dem Dossier. | Zulässig, wie im Original (R-20). |

**Entschieden (Vertrag, Abschnitt 7):** G-1: der Auftrag fragt nur den Zustand ab (`IsActive`, `IsOpen`,
`ClosingDate`), keine Abschlussart (W-03). G-2: `CreateOrder(DossierId, QuotationId?)` holt die
Vorgaben selbst; «Neu» in der Maske Auftrag ruft `AddOrderToDossier` (W-18). G-3: Kurzangaben ohne
Kundenname; das Dossier löst die Namen gebündelt über `IDossierCustomerReader.FindManyAsync` auf
(W-05). G-4: `MoveOrderToDossier` meldet die mitverschobenen Unteraufträge (W-04). G-5: die
Kurzangabe trägt die Versionsmarke (W-19). G-6: `GetOfferDossierProposal`, Filter `BranchId` (W-20).
G-7: niemand setzt Status 10 der Offerte (W-06). G-8: zulässig (Vertrag 2.9).

---

## 7. Übernahme der Altdaten

| Alt-Tabelle | Zeilen | Ziel | Befehl |
|---|---|---|---|
| `tblProject` | 73'408 | `project.dossiers` | `dossiers` |
| `tblProjectDetail` | 203'978 | Typ 15 → `project.dossier_orders`; Typ 10 nur geprüft | `dossiers` |
| `tblProjectDetailStep` | 3'408'495 | `project.dossier_steps` | `dossier-steps` |
| `tblOrder`, `tblQuotation` (nur Schlüssel) | 165'552 / 68'785 (`TBL/tblOrder.sql:2`, `TBL/tblQuotation.sql:2`) | Nachtrag von `OrderId`, `QuotationId`, `QuotationNumber` | `dossier-links` (nach der Übernahme von Offerte und Auftrag) |

**Reihenfolge.** Voraus: Firma, Bereiche und Sparten, Benutzer, Kunden, Projektchecklisten.
Danach `dossiers`, dann `dossier-steps`. Offerten und Aufträge dürfen später kommen: Bis dahin
tragen die Zeilen die alten Schlüssel (`QuotationLegacyId`, `OrderLegacyId`), und
`dossier-links` trägt die Ids nach (Muster: `ProjectChecklist.LinkStepTextDocument`).

**Zuordnung.**

| Alt | Neu | Regel |
|---|---|---|
| `intCompanyID` | Mandant | nur die Firma des Mandanten (`Company.LegacyId`), wie bei den Stammdaten |
| `intProjectID` | `LegacyId` | Wiederholbarkeit |
| `intrProjectNo` | `Number` | 0 und NULL → leer. Mehrfach vorkommende Nummer: das Dossier mit dem kleinsten Schlüssel behält sie regulär, die übrigen erhalten `IsNumberAmbiguous`; alle werden im Bericht genannt (alte Schlüssel). |
| `intCustomerID` | `CustomerId`, Kopien | über `LegacyId` des Kunden; fehlt der Kunde: leer, im Bericht |
| drei Benutzer | Benutzer-Ids | über die alte Benutzernummer; fehlt der Benutzer: leer, im Bericht gezählt |
| `intCompDepID`, `intCompDepBraID` | Bereich, Sparte | über `LegacyId`; unbekannter Bereich: Zeile schlägt fehl |
| `intChecklistID` | `ChecklistId` | über `LegacyId`, auch gelöschte Checklisten |
| `dtmDateFrom`, `dtmDateTo`, `dtmFirstWorkingDate` | `CreatedOn`, `OrderDate`, `ClosingDate` | 01.01.1900 → leer; nur das Datum |
| `IsActive`, `IsTransfered`, `IsWMS` | gleichnamige Felder | |
| `dbStatus = 'D'` | gelöscht | wird übernommen (Soft Delete), damit Verweise auflösbar bleiben |
| `tblProjectDetail` Typ 15 | `DossierOrder` | nur nicht gelöschte; `intDataID` = 0 wird ausgelassen |
| `tblProjectDetail` Typ 10 | – | Vergleich mit `tblProject.intQuotationID`; Abweichungen im Bericht |
| `tblProjectDetailStep` | `DossierStep` | nur nicht gelöschte; `intProjectDID = 0` → Schritt des Dossiers, sonst über die Verknüpfung; `intChecklistDID` über `LegacyId` des Punktes (auch gelöschte Punkte); `MarkedAt`/`MarkedBy` aus Änderungszeit und Änderer, wenn erledigt oder nicht benötigt |

**Nicht übernommen.**

| Was | Warum |
|---|---|
| `intOrderStatus` | Zustand wird berechnet (3.5). Der Bericht zählt die Werte; alles ausser 10 wird mit den alten Schlüsseln genannt. |
| `intClosingType` | Die Maske setzt immer 3 (`PM:1841-1856`). Der Bericht nennt Dossiers mit Abschlussdatum, deren Abschlussart nicht 3 ist (Verdacht F-03); sie werden mit ihrem Abschlussdatum übernommen (Frage 4). |
| gelöschte Verknüpfungen und gelöschte Schritte | ohne Wirkung; spart einen unbekannten Teil der 3,4 Mio. Zeilen |
| Schritte ohne Dossier, ohne Verknüpfung oder ohne Punkt | verwaist; im Bericht gezählt |
| `xst_ContextTypeMapping` | ersetzt durch die feste Aufzählung |
| `tblDocument`, `tblDocumentGroup` | Übernahme der Dokumentablage |
| `tblProjectPrintInfo` | Hilfstabelle des Clients (`CTX:1389`), keine Daten |

**Technik.** Die bisherigen Übernahmen lesen eine JSON-Datei ganz in den Speicher
(`H/tools/Helios.LegacyImport/CustomerImport.cs:83`). Für 3,4 Mio. Schritte geht das nicht:
`dossier-steps` liest mehrere Dateien `tblProjectDetailStep.<n>.json` (Export in Scheiben nach
`intProjectStepID`, feste Spaltenliste, nur `dbStatus <> 'D'`) als Strom, schreibt in Stapeln
und ist über `LegacyId` wiederholbar. Der Bericht nennt nur alte Schlüssel und Anzahlen.

Nach `dossier-links`: Verknüpfungen, deren Auftrag fehlt oder gelöscht ist, werden gelöscht
(Soft Delete) und gezählt (F-04).

---

## 8. Baupakete

### 8.1 Übersicht

| Nr. | Paket | Aufgabe | Eigene Ordner | Braucht |
|---|---|---|---|---|
| 0 | Vorarbeiten (zentral, nicht Teil dieser Zählung; vergeben nach Vertrag 5) | V-1 Benutzer-Auswahl (VA-1), V-2 Maske mit Datensatz öffnen (V-04), V-5 Menükatalog (V-13), dazu V-02, V-03, V-05 des Vertrags | Systemverwaltung, Rahmen, `Helios.Shared`, Host | – |
| 1 | Dossier-Kern | Aggregat, Nummer, Anlegen, Lesen, Suche, Zuständigkeit, Aktiv; Ports Kunde/Sparte/Benutzer/Offerte/Suche mit Adaptern für Kunde, Sparte, Benutzer | `…Domain/Dossiers/`, `…Application/Dossiers/`, `…Infrastructure/Persistence/Dossiers/`, `…Api/DossiersController.cs`, `H/src/Helios.Api/Integration/Project/Core/`, `H/tests/Helios.Modules.Project.Tests/Dossiers/` | Paket 0 (V-1) |
| 2 | Checkliste und Schritte | Schritte, Regeln, Zuweisen, Abhaken; Dienst zum Anlegen von Schritten | `…Domain/DossierSteps/`, `…Application/DossierSteps/`, `…Infrastructure/Persistence/DossierSteps/`, `…Api/DossierStepsController.cs`, `…Tests/DossierSteps/` | Signaturen aus Paket 1 |
| 3 | Aufträge im Dossier | Verknüpfung, Hinzufügen, Kopieren, Löschen, Transfer, Liste; Port zum Auftrag mit Platzhalter | `…Domain/DossierOrders/`, `…Application/DossierOrders/`, `…Infrastructure/Persistence/DossierOrders/`, `…Api/DossierOrdersController.cs`, `…Tests/DossierOrders/` | Signaturen aus 1 und 2 |
| 4 | Abschluss und Angebot nach aussen | Abschlussdatum, Sperrzustand, Fähigkeiten, Abfragen für andere Module | `…Application/DossierClosing/`, `…Application/DossierIntegration/`, `…Infrastructure/Persistence/DossierIntegration/`, `…Api/DossierClosingController.cs`, `…Api/DossierIntegrationController.cs`, `…Tests/DossierClosing/`, `…Tests/DossierIntegration/` | Signaturen aus 1 bis 3 |
| 5 | Oberfläche: Seite, Suche, Kopf | Maske, Suchdialog, Formular «Neu», Aktivieren, Dialoge Zuständigkeit und Abschluss | `H/web/src/features/project/dossiers/` (ohne Unterordner) | API aus 1 und 4; V-2 |
| 6 | Oberfläche: Checklisten und Aufträge | Bauteile für Checkliste und Auftragsliste; Beschriftung der Nummern in der Maske «Projektcheckliste» | `H/web/src/features/project/dossiers/checklist/`, `…/dossiers/orders/` | API aus 2 und 3 |
| 7 | Übernahme | Befehle `dossiers`, `dossier-steps`, `dossier-links`, Exporte | `H/tools/Helios.LegacyImport/Dossier*.cs`, `…/exports/dossiers.*.sql`, `…/exports/dossier-steps.*.sql`, `…/exports/dossier-links.*.sql` | Entitäten aus 1 bis 3 |

`…` steht für `H/src/Modules/Helios.Modules.Project/Helios.Modules.Project.<Schicht>` bzw.
`H/tests/Helios.Modules.Project.Tests`. Es gelten die Regeln aus
`H/docs/masken/_auftrag-maske.md` (keine Änderung gemeinsamer Dateien; die Zeilen dafür stehen
im Bericht).

Ports liegen abweichend von den Ordnern der Pakete unter `…Application/Common/Ports/` (je Port eine
Datei, Besitzer nach 6.4). Die Adapter zu Offerte und Auftrag
(`H/src/Helios.Api/Integration/Project/Business/`) baut das Verbund-Paket V3-D in Welle 3; die
Reihenfolge über alle drei Masken steht im Vertrag, Abschnitt 6.

**Zuerst** Paket 0. **Erster nutzbarer Stand** = Pakete 1, 2, 5 und aus Paket 6 das Bauteil der
Checkliste: Dossier anlegen (ohne Offerte), suchen, Checkliste zuweisen, Schritte abhaken.
Pakete 3, 4 und 7 laufen gleichzeitig; der Auftragsteil der Oberfläche bleibt ausgeblendet, bis
der Auftrag gebaut und der Adapter verdrahtet ist.

**Ausdrücklich erlaubte Änderungen an bestehenden Dateien.** Paket 2: neue Datei
`…Domain/Checklists/ChecklistStepContexts.cs` (Konstanten 1, 10, 15, 35, 1000, 1001, 1002; die
bestehenden Konstanten in `ProjectChecklistStep.cs:56-59` bleiben). Paket 6:
`H/web/src/features/project/checklists/ProjectChecklistsPage.tsx`, nur die Beschriftung der
Auswahl «Anwendung» und «Referenz» nach 4.3.

### 8.2 Signaturen der Domäne

```csharp
namespace Helios.Modules.Project.Domain.Dossiers;                      // Paket 1

public readonly record struct DossierId(Guid Value) : IGuidStronglyTypedId<DossierId>;   // wie ProjectChecklistId

public sealed record DossierHeader(
    Guid DepartmentId, Guid BranchId, Guid CustomerId, string CustomerName, int CustomerNumber,
    string Name1, string? Name2, string? Name3, DateOnly OrderDate,
    Guid ResponsibleUserId, Guid ConsultantUserId, Guid SalesUserId,
    Guid? QuotationId, string? QuotationNumber);

public enum DossierState { Open = 10, ClosingScheduled = 40, Closed = 50, Inactive = 90 }

public sealed class Dossier : AuditableEntity<DossierId>
{
    public const int NameMaxLength = 40;
    // Felder nach Abschnitt 3.2, alle mit privatem Setter
    public static Dossier Open(DossierId id, long number, DossierHeader header, DateOnly today);   // prüft R-01
    public static Dossier Import(DossierId id, DossierImportData data);                             // Übernahme, ohne Pflichtprüfung
    public void ChangeResponsibility(Guid responsibleUserId, Guid consultantUserId, Guid salesUserId);
    public void SetActive(bool isActive);
    public void AssignChecklist(Guid? checklistId);          // Paket 2 ruft auf
    public void SetClosingDate(DateOnly? closingDate);       // Paket 4 ruft auf
    public void RefreshCustomerCopy(string name, int number);
    public void LinkQuotation(Guid quotationId, string number);   // nur Übernahme (dossier-links)
    public DossierState StateOn(DateOnly today);
    public bool IsLockedOn(DateOnly today);                  // inaktiv oder ClosingDate < today
}

public static class DossierNumber
{
    public const int MaxSerial = 999;
    public static long Prefix(DateOnly orderDate, int branchNumber);
    public static long Compose(long prefix, int serial);
    public static (long From, long To) Range(long prefix);
    public static string Format(long number);
}

public interface IDossierNumberAllocator { Task<int> NextSerialAsync(long prefix, CancellationToken ct = default); }

public interface IDossierRepository : IRepository<Dossier, DossierId>
{
    Task<Dossier?> FindIncludingDeletedAsync(DossierId id, CancellationToken ct = default);
    Task<(IReadOnlyList<Dossier> Items, int TotalCount)> SearchAsync(DossierSearchCriteria criteria, int skip, int take, CancellationToken ct = default);
    Task<IReadOnlyList<Dossier>> ListByIdsAsync(IReadOnlyCollection<DossierId> ids, bool includeDeleted, CancellationToken ct = default);
    Task<IReadOnlyList<Dossier>> ListByQuotationAsync(Guid quotationId, CancellationToken ct = default);
    Task<IReadOnlyList<Dossier>> ListChangedSinceAsync(DateTimeOffset since, int skip, int take, CancellationToken ct = default);
}

namespace Helios.Modules.Project.Domain.DossierSteps;                  // Paket 2

public readonly record struct DossierStepId(Guid Value) : IGuidStronglyTypedId<DossierStepId>;

public sealed class DossierStep : AuditableEntity<DossierStepId>
{
    // DossierId, DossierOrderId?, ChecklistStepId, IsDone, IsNotNeeded, MarkedAt, MarkedBy, LegacyId
    public static DossierStep Create(DossierStepId id, DossierId dossierId, DossierOrderId? dossierOrderId, ProjectChecklistStepId checklistStepId);
    public void SetDone(bool value, DateTimeOffset at, string by);
    public void SetNotNeeded(bool value, DateTimeOffset at, string by);
    public void MoveTo(DossierId dossierId);
}

public sealed record ChecklistRunStep(Guid StepId, int SortOrder, Guid ChecklistStepId, bool IsRequired, bool IsUserInput, bool IsDone, bool IsNotNeeded);
public sealed record ChecklistRunStepState(Guid StepId, bool CanSetDone, bool IsActionEnabled, bool IsInChain);

public static class DossierChecklistRules
{
    public static IReadOnlyList<ChecklistRunStep> InOrder(IEnumerable<ChecklistRunStep> steps);    // Sortierung, dann Id des Punktes
    public static IReadOnlyList<ChecklistRunStepState> Evaluate(IReadOnlyList<ChecklistRunStep> ordered);
    public static IReadOnlyList<Guid> StepsToResetWhenUndone(IReadOnlyList<ChecklistRunStep> ordered, Guid stepId);
}

public enum ChecklistStepActionKind { None, OpenDossier, OpenQuotation, OpenOrder, OpenInvoice, CreateDocument, PrintWorkingPaper, CreateDocumentForTask, Unsupported }

public static class ChecklistStepActions
{
    public static ChecklistStepActionKind FromContextType(int contextType);
    public static Guid? ResolveReference(int referenceContextType, bool isOrderStep, Guid? quotationId, Guid? orderId);
}

public interface IDossierStepRepository : IRepository<DossierStep, DossierStepId>
{
    Task<IReadOnlyList<DossierStep>> ListAsync(DossierId dossierId, DossierOrderId? dossierOrderId, CancellationToken ct = default);   // verfolgt
    Task<IReadOnlyList<DossierStep>> ListByOrderLinksAsync(IReadOnlyCollection<DossierOrderId> dossierOrderIds, CancellationToken ct = default);
}

namespace Helios.Modules.Project.Domain.DossierOrders;                 // Paket 3

public readonly record struct DossierOrderId(Guid Value) : IGuidStronglyTypedId<DossierOrderId>;

public sealed class DossierOrder : AuditableEntity<DossierOrderId>
{
    // DossierId, OrderId?, OrderLegacyId?, ChecklistId?, LegacyId?
    public static DossierOrder Create(DossierOrderId id, DossierId dossierId, Guid orderId, Guid? checklistId);
    public void AssignChecklist(Guid? checklistId);
    public void MoveTo(DossierId dossierId);
    public void LinkOrder(Guid orderId);                     // nur Übernahme
}

public interface IDossierOrderRepository : IRepository<DossierOrder, DossierOrderId>
{
    Task<IReadOnlyList<DossierOrder>> ListByDossierAsync(DossierId dossierId, CancellationToken ct = default);
    Task<DossierOrder?> FindByOrderAsync(Guid orderId, CancellationToken ct = default);
    Task<IReadOnlyList<DossierOrder>> ListByOrdersAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct = default);
}
```

Die Typen `DossierOrderId` (Paket 3) und `DossierId` (Paket 1) werden von mehreren Paketen
gebraucht. Damit niemand warten muss, legt **Paket 1** beide Id-Dateien an
(`…Domain/Dossiers/DossierId.cs`, `…Domain/DossierOrders/DossierOrderId.cs`); Paket 3 legt
`DossierOrderId` nicht noch einmal an.

### 8.3 Signaturen der Anwendung und Routen

Rechte (Datei `…Application/Dossiers/DossierPermissions.cs`, Paket 1): `project.dossiers.view`,
`.edit`, `.delete` (Auftrag im Dossier löschen, wie im Original das Löschrecht der Maske,
`PM:1356`), `.close` (erstes Abschlussdatum setzen), `.changeclosing` (bestehendes Abschlussdatum ändern oder entfernen); Administrator über
`system.administrator`.

```csharp
// Paket 1 – Helios.Modules.Project.Application/Dossiers
public sealed record CreateDossier(Guid DepartmentId, Guid BranchId, Guid CustomerId, string Name1, string? Name2, string? Name3,
    DateOnly OrderDate, Guid ResponsibleUserId, Guid ConsultantUserId, Guid SalesUserId, Guid? QuotationId) : ICommand<Guid>;
public sealed record ChangeDossierResponsibility(Guid Id, uint ExpectedVersion, Guid ResponsibleUserId, Guid ConsultantUserId, Guid SalesUserId) : ICommand;
public sealed record SetDossierActive(Guid Id, uint ExpectedVersion, bool IsActive) : ICommand;
public sealed record GetDossier(Guid Id) : IQuery<DossierDto>;                      // auch inaktive (F-08)
public sealed record SearchDossiers : IQuery<PagedResult<DossierListItemDto>>        // Rechte: view
{   // Kurzschreibweise: jede Angabe ist eine init-Eigenschaft; zuerst die eigenen Felder
    public Guid? DepartmentId; public Guid? BranchId; public long? NumberFrom; public long? NumberTo; public string? Name;
    public IReadOnlyList<Guid>? CustomerIds; public Guid? ResponsibleUserId; public Guid? ConsultantUserId;
    public bool IsActive = true; public bool OnlyOpen = true;
    public DossierRelatedCriteria? Related;            // nur mit IDossierRelatedSearch.IsAvailable, sonst Eingabefehler
    public int Page = 1; public int PageSize = 25; }   // Sortierung: Nummer absteigend
public sealed record SearchDossierOptions(string? Search, Guid? DepartmentId, bool OnlyOpen, int Page, int PageSize) : IQuery<PagedResult<DossierOptionDto>>;
public sealed record GetDossierOption(Guid Id) : IQuery<DossierOptionDto>;

public sealed record DossierDto(Guid Id, long? Number, string NumberFormatted, DossierState State, bool IsActive, bool IsLocked,
    Guid DepartmentId, Guid? BranchId, Guid? CustomerId, string CustomerName, int? CustomerNumber,
    string Name1, string Name2, string Name3, DateOnly CreatedOn, DateOnly? OrderDate, DateOnly? ClosingDate,
    Guid? ResponsibleUserId, Guid? ConsultantUserId, Guid? SalesUserId,
    Guid? QuotationId, string QuotationNumber, Guid? ChecklistId, bool IsWarehouseDossier, int? LegacyId, uint Version);
public sealed record DossierListItemDto(Guid Id, long? Number, string Name1, string Name2, string CustomerName, int? CustomerNumber,
    Guid? ResponsibleUserId, Guid DepartmentId, Guid? BranchId, DateOnly? OrderDate, DateOnly? ClosingDate, DossierState State, bool IsActive);
public sealed record DossierOptionDto(Guid Id, long? Number, string Name1, string CustomerName, Guid DepartmentId, Guid? BranchId,
    DossierState State, DateOnly? ClosingDate, bool IsActive, bool IsDeleted, int? LegacyId);

// Paket 2 – Helios.Modules.Project.Application/DossierSteps
public sealed record AssignDossierChecklist(Guid DossierId, uint ExpectedVersion, Guid? ChecklistId) : ICommand;
public sealed record SetDossierStepDone(Guid DossierId, Guid StepId, uint ExpectedVersion, bool Value) : ICommand;
public sealed record SetDossierStepNotNeeded(Guid DossierId, Guid StepId, uint ExpectedVersion, bool Value) : ICommand;
public sealed record ListDossierSteps(Guid DossierId, Guid? DossierOrderId) : IQuery<DossierChecklistDto>;

public sealed record DossierStepDto(Guid Id, Guid ChecklistStepId, int SortOrder, string Name, bool IsRequired, bool IsUserInput,
    bool IsDone, bool IsNotNeeded, bool CanSetDone, bool IsActionEnabled,
    int ContextType, int ReferenceContextType, ChecklistStepActionKind Action, Guid? ReferenceId, string? ReferenceNumber,
    Guid? TextDocumentId, string? MarkedBy, DateTimeOffset? MarkedAt, bool IsChecklistStepDeleted, uint Version);
public sealed record DossierChecklistDto(Guid DossierId, Guid? DossierOrderId, Guid? ChecklistId, string ChecklistName,
    bool IsChecklistDeleted, bool IsReadOnly, IReadOnlyList<DossierStepDto> Steps);

/// Für Paket 3: legt die Schritte einer Ebene neu an bzw. hängt sie um.
public interface IDossierStepService
{
    Task<Result> ResetAsync(DossierId dossierId, DossierOrderId? dossierOrderId, Guid? checklistId, CancellationToken ct);
    Task MoveAsync(IReadOnlyCollection<DossierOrderId> dossierOrderIds, DossierId targetDossierId, CancellationToken ct);
    Task RemoveAsync(IReadOnlyCollection<DossierOrderId> dossierOrderIds, CancellationToken ct);
}

// Paket 3 – Helios.Modules.Project.Application/DossierOrders
public sealed record AddOrderToDossier(Guid DossierId, Guid ChecklistId) : ICommand<Guid>;                         // liefert die Id des Auftrags
public sealed record CopyOrderInDossier(Guid DossierId, Guid SourceOrderId, Guid ChecklistId, bool AsSubOrder) : ICommand<Guid>;
public sealed record RemoveOrderFromDossier(Guid DossierId, Guid OrderId, uint ExpectedOrderVersion) : ICommand;   // Versionsmarke des Auftrags (Vertrag 2.3)
public sealed record TransferDossierOrders(Guid DossierId, IReadOnlyList<Guid> OrderIds, Guid TargetDossierId) : ICommand;
public sealed record EnsureDossierOrderLink(Guid DossierId, Guid OrderId, Guid? ChecklistId) : ICommand<Guid>;
public sealed record RemoveDossierOrderLink(Guid OrderId) : ICommand;
public sealed record MoveDossierOrderLinks(IReadOnlyList<Guid> OrderIds, Guid TargetDossierId) : ICommand;
public sealed record ListDossierOrders(Guid DossierId) : IQuery<IReadOnlyList<DossierOrderRowDto>>;                // als Baum sortiert
public sealed record DossierOrderRowDto(Guid? DossierOrderId, Guid? OrderId, int? OrderNumber, string Title, Guid? CustomerId, string CustomerName, int Status,
    Guid? ParentOrderId, int Level, Guid? ChecklistId, string ChecklistName, uint? OrderVersion, bool IsOrderMissing);
    // DossierOrderId leer = Auftrag ohne Verknüpfung («ohne Checkliste»); CustomerName gebündelt aufgelöst; Vertrag 2.5

// Paket 4 – Helios.Modules.Project.Application/DossierClosing und /DossierIntegration
public sealed record GetDossierClosing(Guid DossierId) : IQuery<DossierClosingDto>;
public sealed record SetDossierClosingDate(Guid DossierId, uint ExpectedVersion, DateOnly? ClosingDate) : ICommand;
public sealed record DossierClosingDto(DateOnly? ClosingDate, DateOnly? EarliestClosingDate, bool HasOpenRentItems, bool FactsComplete,
    bool CanSet, bool CanChange, uint Version);
public sealed record GetDossierLockState(Guid DossierId) : IQuery<DossierLockStateDto>;
public sealed record DossierLockStateDto(Guid DossierId, bool IsLocked, bool IsActive, DateOnly? ClosingDate);
public sealed record GetDossierCapabilities : IQuery<DossierCapabilitiesDto>;
public sealed record DossierCapabilitiesDto(bool Quotations, bool Orders, bool RelatedSearch, bool Invoices, bool RentAccount, bool Documents);
public sealed record GetDossierSummaries(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<DossierSummaryDto>>;
public sealed record FindDossiersByQuotation(Guid QuotationId) : IQuery<IReadOnlyList<DossierSummaryDto>>;   // DossierSummaryDto: Vertrag 2.6
public sealed record GetOrderChecklistFlags(IReadOnlyList<Guid> OrderIds) : IQuery<IReadOnlyList<OrderChecklistFlagsDto>>;
public sealed record OrderChecklistFlagsDto(Guid OrderId, Guid DossierId, Guid? ChecklistId, bool IsSerialInvoice, bool IsPreliminaryPayment);
public sealed record ListDossierLedgerRecords(DateTimeOffset ChangedSince, int Page, int PageSize) : IQuery<PagedResult<DossierLedgerRecordDto>>;
public sealed record ResolveDossierLegacyIds(IReadOnlyList<int> LegacyIds) : IQuery<IReadOnlyDictionary<int, Guid>>;
```

| Route | Befehl oder Abfrage | Paket |
|---|---|---|
| `GET api/v1/project/dossiers` | `SearchDossiers` | 1 |
| `GET api/v1/project/dossiers/{id}` (Name `Dossiers.GetById`) | `GetDossier` | 1 |
| `POST api/v1/project/dossiers` | `CreateDossier` | 1 |
| `PUT api/v1/project/dossiers/{id}/responsibility` | `ChangeDossierResponsibility` | 1 |
| `PUT api/v1/project/dossiers/{id}/active` | `SetDossierActive` | 1 |
| `GET api/v1/project/dossiers/options`, `…/options/{id}` | `SearchDossierOptions`, `GetDossierOption` | 1 |
| `GET api/v1/project/dossiers/{id}/steps?dossierOrderId=` | `ListDossierSteps` | 2 |
| `PUT api/v1/project/dossiers/{id}/checklist` | `AssignDossierChecklist` | 2 |
| `PUT api/v1/project/dossiers/{id}/steps/{stepId}/done`, `…/not-needed` | `SetDossierStepDone`, `SetDossierStepNotNeeded` | 2 |
| `GET api/v1/project/dossiers/{id}/orders` | `ListDossierOrders` | 3 |
| `POST api/v1/project/dossiers/{id}/orders` | `AddOrderToDossier` | 3 |
| `POST api/v1/project/dossiers/{id}/orders/{orderId}/copy` | `CopyOrderInDossier` | 3 |
| `DELETE api/v1/project/dossiers/{id}/orders/{orderId}?orderVersion=` | `RemoveOrderFromDossier` | 3 |
| `PUT api/v1/project/dossiers/{id}/orders/{orderId}/checklist` | `EnsureDossierOrderLink` | 3 |
| `POST api/v1/project/dossiers/{id}/orders/transfer` | `TransferDossierOrders` | 3 |
| `GET`, `PUT api/v1/project/dossiers/{id}/closing` | `GetDossierClosing`, `SetDossierClosingDate` | 4 |
| `GET api/v1/project/dossiers/{id}/lock` | `GetDossierLockState` | 4 |
| `GET api/v1/project/dossiers/capabilities` | `GetDossierCapabilities` | 4 |
| `POST api/v1/project/dossiers/summaries`, `GET …/by-quotation/{quotationId}`, `POST …/order-checklist-flags` | Abfragen aus 6.5 | 4 |

Die festen Pfadteile (`options`, `capabilities`, `summaries`, `by-quotation`,
`order-checklist-flags`) stehen in eigenen Controllern mit derselben Basisroute; `{id}` ist überall
als `{id:guid}` eingeschränkt, damit sie sich nicht überschneiden.

### 8.4 Hinweise je Paket

> **Aufbau geändert (26.11.2026, Reg. A-095):** Die Maske hat keine dauernd sichtbare Trefferliste mehr. Sie ist wie das Original ganzseitig (Formular, Dossier-Checkliste und Aufträge links, Auftrags-Checkliste rechts); gefunden wird über die Schnellsuche mit aufklappender Trefferliste und den Dialog «Erweiterte Suche», geblättert über «n von m» in der Werkzeugleiste. Was unten von einer linken Liste sagt, gilt nicht mehr.

**Paket 1.** `CreateDossier`: Recht `edit`; Benutzer über `IDossierUserReader` (R-02: Bereich
ungleich dem eigenen nur für Administratoren; R-03); Sparte über `IDossierBranchReader`
(gehört zum Bereich, nicht gelöscht, liefert die Sparten-Nummer); Kunde über
`IDossierCustomerReader` (aktiv, nicht gesperrt, nicht gelöscht; Name und Nummer als Kopie);
Offerte, falls gesetzt, über `IDossierQuotationReader` (bei `IsAvailable = false` Eingabefehler);
trägt die Offerte keinen Kunden, erhält sie danach über `IDossierQuotationWriter` den Kunden (R-05a);
dann `DossierNumber.Prefix`, `IDossierNumberAllocator`, `Dossier.Open`. Der Zähler läuft
ausserhalb der Speicherung; scheitert das Speichern, bleibt die Nummer unbenutzt. Suche:
Nicht-Administratoren suchen nur im eigenen Bereich (der Server setzt den Bereich aus
`IDossierUserReader`; im Original ist das Feld gesperrt, `CTX:115`, `CTX:567`); Bezeichnung als
Teiltext ohne Gross-/Kleinschreibung; `OnlyOpen` nach 3.5. Die Adapter in
`H/src/Helios.Api/Integration/Project/Core/` rufen `GetCustomerOption`, `GetDepartment` und
`GetUserOption` (V-1) über `ISender`. `IDossierQuotationReader`, `IDossierQuotationWriter` und `IDossierRelatedSearch`
erhalten im Modul eine Umsetzung «nicht verfügbar». Tests: Nummer (Formeln, Grenzen 0, 99, 100,
Laufnummer 999 und 1000), Regeln R-01 bis R-09, alle Handler mit Speicher-Attrappen.

**Paket 2.** `AssignDossierChecklist` prüft R-10 und R-11 (Checkliste mit «Projekt», gleiche
Sparte wie das Dossier, nicht gelöscht), ruft `Dossier.AssignChecklist` und
`IDossierStepService.ResetAsync(dossierId, null, checklistId)`. `ResetAsync` löscht die
bisherigen Schritte der Ebene (Soft Delete) und legt je nicht gelöschtem Punkt einen an.
`SetDossierStepDone`: lädt die Schritte der Ebene, die Punkte dazu (eigener Leser über
`context.Set<ProjectChecklistStep>()` ohne Filter auf gelöschte, in
`…Infrastructure/Persistence/DossierSteps/`), wertet `DossierChecklistRules` aus; «ja» nur bei
`CanSetDone`; «nein» setzt auch die Folgeschritte zurück. Die Versionsmarke gilt für den
angeklickten Schritt. Ein inaktives Dossier ist nur lesbar; ein abgeschlossenes bleibt
bearbeitbar (R-25). `ListDossierSteps` liefert die ausgewerteten Zeilen samt Aktion und
Bezug (R-17, R-18); für Schritte eines Auftrags braucht es `IDossierOrderRepository`
(Signatur aus 8.2). Tests: Entscheidungstabelle vollständig, Kette mit «nicht benötigt»,
Zurücknehmen, Wechsel der Checkliste, Versionskonflikt.

**Paket 3.** Alle Befehle prüfen R-24 über `Dossier.IsLockedOn` und den Kunden über
`IDossierCustomerReader`. `AddOrderToDossier`: Checkliste ohne «Projekt», gleiche Sparte;
`IDossierOrderGateway.CreateAsync`; dann `DossierOrder.Create` und
`IDossierStepService.ResetAsync(dossierId, linkId, checklistId)`. Der Aufruf des Auftrags kommt
vor den eigenen Änderungen, weil ein geschachtelter Befehl alle offenen Änderungen mitspeichert
(`H/src/Helios.Shared/Helios.Shared.Application/Behaviors/UnitOfWorkBehavior.cs`). Transfer:
Kennzeichen «Auftragstransfer» über `IDossierUserReader`. `ListDossierOrders` holt die
Aufträge des Dossiers über `IDossierOrderGateway.ListAsync` (Wahrheit beim Auftrag, Vertrag 1.4),
legt die Verknüpfungen daneben, löst die Kundennamen gebündelt über
`IDossierCustomerReader.FindManyAsync` auf und ordnet als Baum nach Auftragsnummer, Unteraufträge
unter ihrem übergeordneten Auftrag (`SP/usp_PROJ_GetProjectDetail.sql:169-263`), sonst auf oberster
Ebene. Ein Auftrag ohne Verknüpfung erscheint «ohne Checkliste», eine Verknüpfung ohne lebenden
Auftrag nicht; `IsOrderMissing = true` gibt es nur für übernommene Verknüpfungen ohne `OrderId`.
`CopyOrderInDossier` übergibt Bereich und Sparte des Dossiers, `RemoveOrderFromDossier` die
Versionsmarke des Auftrags; `TransferDossierOrders` hängt Verknüpfungen und Schritte aller Ids um,
die `MoveAsync` meldet. Im Modul: Gateway «nicht verfügbar»; der echte Adapter entsteht beim
Zusammenführen mit dem Auftrag. Tests mit einem Gateway im Speicher.

**Paket 4.** `SetDossierClosingDate`: ohne bestehendes Datum Recht `close`, mit bestehendem Datum Recht
`changeclosing`; das Kennzeichen «Kann Kunde sperren» erlaubt beides (R-29, A-Dos-08); Fakten über
`IDossierClosingFacts`; mit `FactsComplete = false` nur für Dossiers ohne Aufträge erlaubt
(Annahme: solange Auftrag, Rechnung und Mietkonto nicht gebaut sind, kann nur ein leeres Dossier
abgeschlossen werden). Datum leeren = wieder öffnen. `GetDossierCapabilities` liest die
`IsAvailable` der Ports. Umsetzung der Fakten im Modul: «unbekannt».

**Paket 5.** `DossiersPage({ active, onDirtyChange, request })` nach dem Muster
`H/web/src/features/customer/customers/CustomersPage.tsx` (Suche und Blättern auf dem Server).
Aufbau: oben Suchzeile mit «Erweiterte Suche» (Dialog mit den Kriterien aus 2.2, ohne Abgangs- und Ankunftshafen, D-Dos-14; Felder zu
Auftrag und Rechnung nur mit `capabilities.relatedSearch`), links Trefferliste (Dossier-Nr.,
Bezeichnung, Sachbearbeiter, Kunde, Zustand), rechts das Dossier mit den Reitern «Dossier» und
«Dokumente» (nur mit `capabilities.documents`). Im Reiter «Dossier»: Kopf, darunter
`DossierChecklistPanel` für das Dossier, `DossierOrdersPanel` und `DossierChecklistPanel` für
den gewählten Auftrag (nur mit `capabilities.orders`). «Neu» öffnet das Formular; «Dossier
aktivieren» sendet `CreateDossier`; danach ist der Kopf gesperrt (R-07). Kunde: Suchfeld gegen
die Kunden-API, Anzeige «gesperrt» in Rot; Sparten und Benutzer aus den Auswahllisten, gefiltert
nach R-03. Dialoge: Zuständigkeit (nur Administrator), Abschluss (zeigt frühestes Datum und
«Offenes Mietartikelkonto»), Offerte wählen (nur mit `capabilities.quotations`; ruft die API
der Offerte). Tastenkürzel F3 = Suche, wenn `active`. Dateien: `DossiersPage.tsx`,
`dossierApi.ts`, `DossierSearchDialog.tsx`, `DossierHeaderForm.tsx`, `DossierDialogs.tsx`.

**Paket 6.** Feste Schnittstelle zu Paket 5:

```ts
// checklist/DossierChecklistPanel.tsx
export interface DossierChecklistPanelProps {
  dossierId: string
  dossierOrderId: string | null          // null = Checkliste des Dossiers
  title: string                          // «Dossier-Checkliste» bzw. «Auftrags-Checkliste»
  branchId: string | null                // für die Auswahl der Checkliste (nur Dossier)
  readOnly: boolean
  onRunAction?: (step: DossierStepRow) => void   // Paket 5 öffnet die Maske oder ruft den Druck
  onChanged?: () => void
}
// orders/DossierOrdersPanel.tsx
export interface DossierOrdersPanelProps {
  dossierId: string
  branchId: string | null
  readOnly: boolean                      // ohne Schreibrecht
  locked: boolean                        // R-24
  canTransfer: boolean
  selected: DossierOrderRow | null
  onSelect: (row: DossierOrderRow | null) => void
  onOpenOrder?: (orderId: string) => void
}
```

Checkliste: Spalten wie im Original (erledigt, «n.b.», Schritt mit `*`, Aktion, Nr., Benutzer,
Datum); gesperrte Schritte grau und nicht anklickbar; jeder Klick sendet genau einen Befehl mit
der Versionsmarke des Schritts und lädt die Ebene neu; Konflikt (409) mit «Aktuellen Stand
laden». «Checkliste wechseln» fragt nach, wenn Schritte gekennzeichnet sind. Aufträge: Baum mit
Auf- und Zuklappen, Leiste Hinzufügen, Löschen, Kopieren, Transfer (Zieldossier über
`dossiers/options`, nicht über eine Gesamtliste). Dateien: `checklist/DossierChecklistPanel.tsx`,
`checklist/dossierStepApi.ts`, `orders/DossierOrdersPanel.tsx`, `orders/dossierOrderApi.ts`,
`orders/OrderDialogs.tsx`.

**Paket 7.** Klassen `DossierImport` (`Command = "dossiers"`), `DossierStepImport`
(`"dossier-steps"`), `DossierLinkImport` (`"dossier-links"`) nach Abschnitt 7. Exporte mit
fester Spaltenliste: `dossiers.tblProject.sql`, `dossiers.tblProjectDetail.sql`,
`dossier-steps.tblProjectDetailStep.sql` (mit Vermerk, wie in Scheiben zu exportieren ist),
`dossier-links.tblOrder.sql` (nur `intOrderID`, `intProjectID`, `dbStatus`),
`dossier-links.tblQuotation.sql` (nur `intQuotationID`, `strQuotationNo`, `dbStatus`). Die
Benutzer werden als alte Nummer exportiert, nicht als Name.

---

## 9. Weggelassen und Abweichungen

Die Nummern sind vorläufig; das Register vergibt die endgültigen beim Übertrag.

### 9.1 Weggelassen

| Nr. | Bereich | Was | Begründung | Status |
|---|---|---|---|---|
| D-Dos-01 | Dossier | Statusfeld `intOrderStatus` (0, 10, 50) als gespeichertes Feld | Nach dem Aktivieren immer 10; 0 gibt es nur vor dem Speichern, 50 setzt kein Code. Der Zustand ergibt sich aus «Aktiv» und Abschlussdatum (3.5). | vorgesehen |
| D-Dos-02 | Dossier | Abschlussart `intClosingType`; Dialoge «Abschlussart ändern», «Dossier-Kontrolle», Auswahl «Rechnungsart» | Die Maske setzt immer 3 und hat dafür kein Control (`PM:1841-1856`, 2.3). | vorgesehen |
| D-Dos-03 | Dossier | Zeile je Offerte in `tblProjectDetail` (Typ 10) und Bezugsfeld `intProjectDID2` am Schritt | Doppelt zu `tblProject.intQuotationID`; der Bezug wird berechnet (R-17). | vorgesehen |
| D-Dos-04 | Dossier | `xst_ContextTypeMapping` als pflegbare Tabelle mit Masken-GUID | Technik des alten Rahmens (D-003); ersetzt durch eine feste Aufzählung. | vorgesehen |
| D-Dos-05 | Dossier | `usp_PROJ_ImportFromExcel`, `usp_PROJ_CloseAllProject`, `usp_PROJ_GetDataIDperStep` | Kein Aufrufer (D-002, 2.3). | vorgesehen |
| D-Dos-06 | Dossier | Transfer mit Wechsel von Bereich und Sparte; Bereich und Sparte im Dialog «Kopieren» | Aus der Maske nicht erreichbar (2.3). | vorgesehen |
| D-Dos-07 | Dossier | Drucklisten «Transferierte Aufträge» und «offene Akonto» | In der ERP-Maske nicht aufrufbar; die Akonto-Liste kennt bei Welti keine Zahlungen (F-13). | Kandidat (Frage 5) |
| D-Dos-08 | Dossier | Feste Vorgabe des Verkäufers je Firma | Fest verdrahtete Benutzernummer (F-14). | zu klären (Frage 2) |
| D-Dos-09 | Dossier | Löschen eines Dossiers, Kopieren eines Dossiers | Gibt es im Original nicht (2.3). | vorgesehen |
| D-Dos-10 | Dossier | Menü «Bearbeiten» (Rückgängig, Ausschneiden, Einfügen, Editor), Knopf «Abbrechen» | Funktionen des Browsers bzw. des Rahmens (D-007, D-020). | vorgesehen |
| D-Dos-11 | Dossier, Dokumente | Outlook-Anbindung des Windows-Programms, Herausziehen von Dateien, Zwischendateien | Technik des Windows-Clients; ersetzt durch Hoch- und Herunterladen (mit der Dokumentablage). | vorgesehen |
| D-Dos-12 | Projektcheckliste | Wirkung des Feldes «Auftragsstatus» am Punkt | Niemand wertet es aus (R-19); das Feld bleibt in der Checkliste, das Dossier liest es nicht. | vorgesehen |
| D-Dos-13 | Dossier | Periodenabschluss-Datum der Firma im Dossier (`SP/usp_PROJ_GetProject.sql:118`) | Nur für die nicht vorhandene «Dossier-Kontrolle» gebraucht. | vorgesehen |
| D-Dos-14 | Dossier, Suche | Suchkriterien «Abgangshafen» und «Ankunftshafen» | Sie vergleichen zwei Felder des Verkehrsträgers (`SP/usp_PROJ_GetProjectList.sql:369-375`), die in den Masken Offerte und Auftrag «Chargeable weight(lbs)» und «Motor-Fahrzeug» heissen (Vertrag 2.9); die Offerte lässt die Kriterien ebenfalls weg. | vorgesehen |

### 9.2 Abweichungen

| Nr. | Bereich | Original | Nachbau | Status |
|---|---|---|---|---|
| A-Dos-01 | Dossiernummer | `MAX + 1` ohne Sperre in einem eigenen Aufruf, kein eindeutiger Index; die 1000. Nummer eines Kreises bricht (F-01). | Zähler je Mandant und Nummernkreis, Vergabe im Befehl, eindeutiger Index; bei 1000 eine Meldung. | vorgesehen |
| A-Dos-02 | Dossier, Rechte | Pflichtfelder, Administrator-Vorbehalte, Abschlussrecht, «Auftragstransfer» und die Sperre bei gesperrtem Kunden prüft nur der Client. | Der Server prüft alles (A-006). | vorgesehen |
| A-Dos-03 | Schritte | Die Sperre zwingender Schritte ist nur ein Bild (F-06). | Der Server lehnt «erledigt» an einem gesperrten Schritt ab. | vorgesehen |
| A-Dos-04 | Schritte | Jeder Klick speichert sechs Tabellen und lädt die Maske neu (`PM:1109-1131`, `CTX:672-683`). | Ein Befehl je Schritt mit Versionsmarke. | vorgesehen |
| A-Dos-05 | Checkliste | Der Wechsel der Dossier-Checkliste löscht und belebt auch Auftragsdaten (F-04). | Betrifft nur die Schritte des Dossiers; Rückfrage, wenn gekennzeichnete Schritte verloren gehen. | vorgesehen |
| A-Dos-06 | Schritte | Reihenfolge bei gleicher Sortierung unbestimmt. | Sortierung, dann Id des Punktes. | vorgesehen |
| A-Dos-07 | Abschluss | Prüfung im Client, Fehler werden verschluckt (F-07). | Prüfung auf dem Server; ohne Ergebnis kein Abschluss. | vorgesehen |
| A-Dos-08 | Abschluss | Wer abschliessen darf, hängt an der festen Firmennummer 1 und an zwei festen Rollennummern (`CTX:791-793`, R-29). | Zwei Rechte statt fester Nummern: `project.dossiers.close` (erstes Abschlussdatum) und `project.dossiers.changeclosing` (ändern, entfernen); «Kann Kunde sperren» erlaubt beides. Die Übernahme der Rechte bildet den heutigen Stand ab: `close` für alle Rollen der Firma 1, die die Maske bedienen dürfen, `changeclosing` für die beiden Rollen. | vorgesehen |
| A-Dos-09 | Abschluss, Sperre | Sperre nur im Client und uneinheitlich (F-12). | Eine Regel (gesperrt ab dem Tag nach dem Abschlussdatum), vom Server geprüft, als Abfrage für Auftrag und Rechnung. | vorgesehen |
| A-Dos-10 | Dossier | Ein inaktives Dossier lässt sich nicht mehr öffnen (F-08). | Lesbar; der Administrator kann es wieder aktivieren. | vorgesehen |
| A-Dos-11 | Suche | Sparte und Kunde über die Aufträge, Kundenspalte leer, verkettete Suchtexte (F-09); alle Kunden und alle Dossiers werden in den Client geladen (`CTX:20-27`, `CTX:334-342`). | Suche und Blättern auf dem Server über die Felder des Dossiers; Kundenname in der Liste; Zieldossier über ein Suchfeld. | vorgesehen |
| A-Dos-12 | Dossier | Bezeichnung des Kunden und Offertnummer werden bei jeder Anzeige aus den anderen Tabellen gelesen. | Anzeigekopie am Dossier (Name, Kundennummer, Offertnummer). Eine spätere Umbenennung des Kunden erscheint in der Liste erst, wenn die Kopie aufgefrischt wird. | vorgesehen |
| A-Dos-13 | Zuständige | Die Auswahl nach «Aussendienst» und «Vermittler» gilt nur in der Maske. | Der Server prüft neue Eingaben nach R-03; Altdaten bleiben. | vorgesehen |
| A-Dos-14 | Dossier aus «Auftrag kopieren» | Falsche Nummer und ungewolltes Abschlussdatum (F-02, F-03). | Anlegen immer über `CreateDossier`: richtige Nummer, kein Abschlussdatum. | vorgesehen (mit dem Auftrag) |
| A-Dos-15 | Dokumente | Endgültiges Löschen, doppelte Dokumente, abgelegte PDF ohne Ordner (F-10, F-11). | Soft Delete mit Rückfrage, kein erneutes Hochladen beim Umbenennen, Ablage in einem Ordner. | vorgesehen (mit der Dokumentablage) |
| A-Dos-16 | Abacus | Ein Trigger schreibt bei jeder Änderung in die Zwischendatenbank. | Abfrage «geänderte Dossiers seit …» für die spätere Schnittstelle. | vorgesehen |
| A-Dos-17 | Schritt-Aktionen | 1000 und 1002 füllen Word-Vorlagen, 1001 druckt über List & Label. | PDF über die Druckgrundlage im Modul Aufträge (C-029). | zu klären (Frage 1) |
| A-Dos-18 | Dossier | Dieselbe Offerte kann unbemerkt in mehreren Dossiers stehen. | Wie im Original erlaubt, mit Hinweis beim Wählen der Offerte (Entscheid des Koordinators bis zur Antwort auf Frage 3; Belege im Vertrag 2.9). | vorgesehen |

---

## 10. Fragen an den Auftraggeber

Die Fragen stehen im Register als C-045 (Frage 1), C-041 (Frage 2), C-040 (Frage 3), C-046
(Frage 4) und C-047 (Frage 5).

1. **Dokumente der Checklisten.** 1'042 Punkte erzeugen heute ein Dokument oder Arbeitspapier
   zum Auftrag, 906 davon aus einer hinterlegten Vorlage (Word bzw. List & Label). Word-Vorlagen
   gibt es nicht mehr (C-029). Welche dieser Dokumente werden gebraucht und sollen als neue
   Druckvorlagen entstehen? Bis zur Antwort zeigt der Schritt die Aktion gesperrt mit «folgt».
   Hält den ersten Stand nicht auf, aber den Auftragsteil.
2. **Vorgabe «Verkäufer».** Ein neues Dossier trägt heute je Firma immer denselben, fest
   eingebauten Benutzer als Verkäufer. Soll es eine Vorgabe geben, und wenn ja, wo wird sie
   eingestellt (Firma, Bereich)? Annahme bis zur Antwort: keine Vorgabe, Pflichtfeld.
3. **Offerte in mehreren Dossiers.** Darf dieselbe Offerte zu mehreren Dossiers gehören?
   Vorläufig (Koordinator, Vertrag 2.9): ja, wie im Original, mit Hinweis; ein Dossier trägt
   höchstens eine Offerte. Register C-040.
4. **Altdaten.** (a) Dossiers mit Abschlussdatum, aber ohne Abschlussart (vermutlich durch
   «Auftrag kopieren» entstanden, F-03): als abgeschlossen oder als offen übernehmen? Annahme:
   wie sie sind, die Übernahme zählt sie zuerst. (b) Wofür werden Dossiers «inaktiv» gesetzt,
   wenn sie sich danach nicht mehr öffnen lassen?
5. **Listen im Lagerprogramm.** Werden «Transferierte Aufträge» und «offene Akonto» aus der
   Dossier-Maske des Lagerprogramms benutzt? Wenn ja, kommen sie zur Rechnung bzw. zum Auftrag.

**Offen geblieben (keine Frage an den Auftraggeber).**

- Der Inhalt von `xst_ContextTypeMapping` (10 Zeilen) ist nicht exportiert; die Nummern 20 und
  25 (nur in gelöschten Punkten) bleiben unbestimmt. Ein Export der Tabelle würde 4.3 bestätigen.
- An Daten nicht geprüft: doppelte Dossiernummern, Verteilung von Status und Abschlussart,
  Anteil gelöschter Schritte, Umfang der Dokumente des Dossiers.
- Die Entwürfe «Offerte» und «Auftrag» sind nur in den Abschnitten zur Übergabe verglichen (6.9);
  die Punkte G-1 bis G-8 sind im Vertrag entschieden (`geschaeftskern-vertrag.md`, Abschnitt 7).
- Nur in den für das Dossier nötigen Teilen gelesen: `usp_ORDE_NewOrder`,
  `usp_ORDE_CopyOrder`, `usp_ORDE_CopyQuotationToOrder`, `usp_ORDE_DeleteOrder`,
  `usp_WMS_ORDE_SaveOrder`, `usp_WEBAPI_INVOv2_InitNewInvoice`, `xsDocumentWithFolderBox.cs`;
  nicht gelesen: der Rumpf von `usp_CUST_RENT_TransferRentAccount2NewProject`,
  `usp_PROJ_GetProjectListRentItem`, `usp_INVOv3_GetProjectList` (gehören zu Mietkonto und
  Serienrechnung).
