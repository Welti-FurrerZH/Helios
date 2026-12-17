# Entwurf Bereich «Wms», Teil 4: Kundenportal-Schnittstelle (Ablösung `wmsapi`) – Bauplan

Stand: 17.12.2026 (gebauter Stand W6 nachgeführt, unten; davor 08.12. und 26.11.2026). Grundlage: `docs/geschaeft/wms-gliederung.md` (`GL`, Teil 4, 4.5), `docs/geschaeft/warehouse-gesamtplan.md`
(`GP`), `_auftrag-bau.md` (Muster für Ports, harte Regeln), das Register `docs/abweichungen-vom-original.md` Abschnitt C.
Dieser Entwurf ist der Bauplan für den Teil «Kundenportal-Schnittstelle»; gebaut wird in den Paketen WP1 bis WP6
(Abschnitt 8). Nur gelesen: Datenbank-Exporte, Masken-Exporte, dekompilierter Code, Analysen und Helios-Code; keine
Datenbank, kein Netzwerk, keine Netzlaufwerke.

**Nachführung 08.12.2026 (Koordinator):** Die Lager-Welle W4 lief ohne WMS-Pakete (Rückfall nach `GL` 7.1 Begründung 7).
Die WMS-Wellen heissen deshalb W5, W6, W7 (`GL` 7.6): Wo dieser Entwurf «W4» für WMS-Pakete nennt, gilt W5; «W5» gilt
als W6, «W6» als W7. Regeln und Signaturen bleiben unverändert.

**Nachführung 17.12.2026 (WMS-Welle W6 und Nachzüge):** Gebaut sind WP1 bis WP4 und WP6 (Register A-154); WP5
(Oberflächen: Maske «Zugriffsberechtigung Web», Baustein «Portal», Portal-Oberfläche) folgt mit W7. Die Portalaufträge
laufen über den Kern (Paket WAP, A-156; Kopf, Kontakt, Kostenstelle und Status «erledigt» Paket WAK, A-161); Grenzen der
Anfragen, 413 und Fehlercodes Paket WPT (A-160); Portaldaten übernommener Aufträge Paket WUP (A-163). Wo die gebaute
Fassung vom Entwurf abweicht, ist die Stelle nachgeführt und mit der Registerzeile bezeichnet; Überholtes ist
durchgestrichen oder «entfällt». Massgebend sind Code und Register.

**Vorrang.** Der Gesamtplan (`GP`) geht vor: ein Modul `Helios.Modules.Warehouse`, ein Schema `warehouse`, ein
`WarehouseDbContext`, eine Speicherung je Befehl, zwischen den Bereichen keine Ports und kein `ISender` (`GP` 1.1),
Bereich `Wms` mit `…/Wms/` in jeder Schicht (`GP` 1.2, Zeilen 81-84). Danach gilt die Gliederung (`GL` 4.1: Unterordner
`Wms/Portal` für Teil 4; Wellen nach `GL` 7: W5 für den Server, W6 für die Oberflächen). Verbindlich sind die Entscheide C-079
(das WMS wird vor der Einführung in Helios gebaut, XS:Lager und damit `wmsapi` laufen bis zum Stichtag unverändert,
**keine Übergangsbrücke**), C-080 (gescannt wird im WMS; für diesen Teil ohne Folgen) und C-081 (Kundenlager ganz
übernehmen; für diesen Teil ohne Folgen) (`H/docs/abweichungen-vom-original.md:231-233`). Ziel des Auftraggebers:
alles in einem System; Helios ersetzt am Stichtag XS:Dispo **und** XS:Lager, die Daten beider Datenbanken gehen in die
eine PostgreSQL-Datenbank von Helios.

**Kennzeichnung.** [Beobachtet] = steht so in der Quelle; [Abgeleitet] = Schluss aus mehreren Belegen; [Unbekannt] =
aus dem Material nicht entscheidbar; «nach A24 x» = aus der Analyse übernommen, hier nicht erneut gelesen; eine
Fundstelle ohne Zusatz ist für diesen Entwurf gelesen und gilt als [Beobachtet]. Regeln
heissen **WR-Pnn** (WMS-Regel, Teil 4 Portal), vermutete Fehler **WF-Pnn**, Sicherheitsmängel **S1** bis **S12**
(S1-S7 aus `A24` 3.3), Entscheide des Entwurfs **E-Pn**, Bedarf an anderen Teilen **B-n**, Pakete **WP1** bis **WP6**
(eigene Kürzel, weil `GP` die Kürzel PS, PZ, PL, PO schon vergibt).

**Abgleich mit Teil 1, 2 und 5 (26.11.2026, verbindlich).** B-1 bis B-5 übernimmt Teil 1 unter denselben Namen
(`wms-kern-entwurf.md` 6.6, Kürzel `WK`): `IWmsClientDirectory` (zusätzlich `BranchId`, `OrderGroup`; `CustomerId` und
`DepartmentId` sind Pflicht), `IWmsItemCatalog`, `IWmsPriceCalculator`, `IWmsPortalOrderIntake`, `IWmsPortalOrderDirectory`.
Herkunft und Portalkonto speichert Teil 1 in `wms_orders` (`PortalAccountId`; für übernommene Aufträge `LegacyOrderUserId`,
B-6), Anhänge über `IWmsTaskDocumentStore`. Die Portal-Felder des Lagerkunden (Bestätigungs-E-Mail, Bestätigungstext,
«alle Preise im Webshop») führt nur dieser Teil (`wms_portal_client_settings`); Teil 1 und 2 führen sie nicht. B-8: Teil 1
speichert keine Vorschaubilder; `Preview` liefert das Original, verkleinert wird im Browser (keine neue Bibliothek). B-10
liefert Teil 2 als `IWmsOrderConfirmationDocument` in `W/Application/Wms/Printing/` (nicht `Reports/`). Teil 5 baut
`GET /api/portal/v1/orders/{orderId}/tracking` und `GET /api/portal/v1/tracking` mit der Funktion `orders.read` (keine
eigene Funktion). Exporte heissen `<befehl>.WMS_Portal….sql` und prüfen die Quelldatenbank (`WK` 7.2). Wellen nach `GL` 7:
WP1 bis WP4 und WP6 in W5, WP5 in W6; V-P1 vor W4 (S2 von Teil 3 braucht sie).

**Zugangsdaten.** Die Konfiguration der Web-API (`output/x/configs/…`), `appsettings.Development.json`, `config/`
und `applications.json` wurden nicht geöffnet. Im dekompilierten Code stehen Verbindungs- und Mailzugangsdaten nur als
Schlüsselnamen der Konfiguration; die Bildung des Master-Passworts (`CDM:111`) und die Spalten
`AspNetUsers.PasswordHash`, `AspNetUsers.SecurityStamp`, `tblCompanyDepartment.strToken`, das Passwortfeld von
`tblUser` und `tblUser.strMobilePsw` werden nicht wiedergegeben und nicht exportiert (Zugangsdaten vorhanden).

**Kürzel der Fundstellen** (relativ zu `XS Analyzer/`):

| Kürzel | Pfad |
|---|---|
| `AC`, `AU`, `AD`, `TY`, `IT`, `OR` | `decompiled_x/wmsapi/XS2.WMSWebApi/XS2/AbsenzioAPI/Controllers/` `AccountController.cs`, `AuthenticationController.cs`, `AddressController.cs`, `TypeController.cs`, `ItemController.cs`, `OrderController.cs` |
| `API/` | `decompiled_x/wmsapi/XS2.WMSWebApi/XS2/AbsenzioAPI/` (`Startup.cs`, `Providers/`, `Models/`, …) |
| `BL` | `decompiled_x/wmsapi/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsWMSApiAccount.cs` |
| `BL2` | `…/BusinessLogicCS/clsWMSApiv2.cs` (neuere Fassung, von `wmsapi` nicht benutzt) |
| `CDM` | `decompiled_x/XSWMS/XS2.Controller/XS2/Controller/Forms/xsCompanyDepartmentManager.cs` |
| `WP/` | `output/db/XS_WMS_DATA_Welti/sql/procedures/` |
| `WT/` | `output/db/XS_WMS_DATA_Welti/sql/tables/` |
| `EP/` | `output/db/XS_ERP_V250_Welti/sql/procedures/` |
| `WCTX/<Maske>` | `output/sys/XS_WMS_SYS_Welti/contexts/<Maske>.resolved.xml` |
| `WIDX` | `output/sys/XS_WMS_SYS_Welti/context_index.json` |
| `INV` | `output/inventory/XS_WMS_DATA_Welti.json` (`table_row_counts`) |
| `CMP`, `COV` | `output/analysis/db_comparison.json` (`diffs[4]`), `output/analysis/sp_coverage_XS_WMS_DATA_Welti.json` |
| `A24`, `A25`, `A27` | `output/analysis/satellites/24-wms-webapi.md`, `25-xswms-client.md`, `27-android-lager-app.md` |
| `EXP` | `scripts/20_export_masterdata.py` |
| `H/` | `helios-erp-v2/` |
| `W/`, `O/`, `I/`, `TW/`, `TI/`, `IMP/`, `WEB/` | wie `GP` (Kopf): `H/src/Modules/Helios.Modules.Warehouse/Helios.Modules.Warehouse.<Schicht>/`, dasselbe für den Auftrag, `H/src/Helios.Api/Integration/`, `H/tests/Helios.Modules.Warehouse.Tests/`, `H/tests/Helios.Api.Tests/Integration/`, `H/tools/Helios.LegacyImport/`, `H/web/src/features/` |
| `GP`, `GL`, `KE`, `LE`, `ME`, `MS`, `AE`, `Reg.` | `H/docs/geschaeft/warehouse-gesamtplan.md`, `wms-gliederung.md`, `kundenlager-entwurf.md`, `lager-entwurf.md`, `mietkonto-entwurf.md`, `materialschein-entwurf.md`, `auftrag-entwurf.md`, `H/docs/abweichungen-vom-original.md` |

Inhalt: Befundlage · 1 Zweck und Abgrenzung · 2 Aufbau des Originals · 3 Datenmodell · 4 Regeln · 5 Abläufe ·
6 Schnittstellen · 7 Übernahme · 8 Baupakete · 9 Weggelassen und Abweichungen · 10 Fragen · Quellen.

**Befundlage vorweg.**

| Befund | Beleg | Art |
|---|---|---|
| `wmsapi` ist das Backend des Kundenportals der Lagerkunden: ASP.NET Web API 2 mit 28 Aktionen in 6 Controllern und dem OAuth-Endpunkt `/Token`; alle Fachaktionen laufen über die Fassade `clsWMSApiAccount` | `A24` Kurzfassung, 2.1-2.5; `OR:21-23`, `OR:94-97` | [Beobachtet] |
| Das Portal-Frontend liegt nicht vor; Betreiber und Nutzung sind unbekannt. Einziger nachweisbarer Aufrufer im Material ist der Desktop-Client (Master-Konto des Lagerkunden) | `A24` 7, O1; `CDM:101-137` | [Beobachtet] / [Unbekannt] |
| Identität: ASP.NET Identity in der WMS-Datenbank: `AspNetUsers` 126, `AspNetRoles` 10, `AspNetUserRoles` 121, Claims und Logins 0. Der Name der Identity-Rolle ist die Nummer des Lagerkunden (`tblCompanyDepartment.intDepNumber`), keine Fachrolle | `INV`; `WT/AspNetUsers.sql:2`; `WP/usp_WEBAPI_COMM_GetRolePermission.sql:35` | [Beobachtet] |
| Rechte: 22 Methoden (`xst_WMSContext`), 1'564 Rechte-Zeilen je Lagerkunde × Fachrolle × Methode (`xst_WMSContextAccess`); gewertet wird nur «berechtigt» (`IsEnabled`), `IsReadOnly` und `IsDelete` zeigt keine Maske und prüft kein Code | `INV`; `WP/usp_WEBAPI_COMM_GetRolePermission.sql:43-53`; `BL:252`; `WCTX/ContextAccessWeb:162`, `:186` | [Beobachtet] |
| Im Code werden 20 Methodennamen geprüft (`GetManufacturer` prüft `EditManufacturer`); 2 der 22 Zeilen haben im vorliegenden Code keinen Prüfer | Suche nach `GetRolePermission(…, "<Methode>")` in `decompiled_x/wmsapi`; `IT:777` | [Beobachtet] / [Unbekannt] (Inhalt der Tabelle nicht exportiert) |
| Ein Portalauftrag entsteht zuerst im ERP (`usp_WMS_ORDE_SaveOrder`: Monatsdossier, Auftrag, Etappe, Adressen, Positionen, Dokumente), dann im WMS (`usp_WEBAPI_ORDE_SaveOrder`), ohne gemeinsame Transaktion; danach Bestätigungs-PDF (List & Label `MaterialscheinWMS.lst`) und zwei Mails | `BL:893-1001`, `BL:1003-1249`, `BL:1251-1284`; `EP/usp_WMS_ORDE_SaveOrder.sql:18` | [Beobachtet] |
| Schwerwiegende Mängel: anonyme Master-Registrierung, Reset-Token in der Antwort, Passwort im Log, Token 28 Jahre gültig, ableitbares Master-Passwort (S1-S7); dazu neu: SQL-Injektion in Adresssuche und Artikelsortierung, Ändern und Löschen fremder Daten über die Id, Umgehung der Mastertoken-Prüfung über `/Token`, Rechteausweitung beim Anlegen (S8-S12, 4.10) | `A24` 3.3; `WP/usp_WEBAPI_ADDR_GetAddress.sql:74-89`; `WP/usp_WEBAPI_ITEM_GetItem.sql:222`; `WP/usp_WEBAPI_ADDR_SaveAddress.sql:158` | [Beobachtet] / [Abgeleitet] |
| Die Sperre gegen Änderungen disponierter Aufträge wirkt nur im ERP; im WMS prüft die Prozedur mit einer noch leeren Variable und ändert trotzdem (WF-P01); die Löschsperre des ERP wird ebenfalls nicht ausgewertet (WF-P02) | `WP/usp_WEBAPI_ORDE_SaveOrder.sql:236-238`, `:346`, `:675`; `EP/usp_ORDE_DeleteOrderWithoutReference.sql:48`, `:259-277` | [Abgeleitet] |
| Im Helios-Code gibt es für den Bereich `Wms` noch nichts; das Modul Lager ist ein Gerüst. Anmeldung, Sitzung, Mailversand, Hintergrunddienste, Druck und Objektspeicher sind gebaut und werden wiederverwendet | `H/src/Modules/Helios.Modules.Warehouse/**`; `H/src/Helios.Api/Program.cs:59-92` | [Beobachtet] |

---

## 1. Zweck und Abgrenzung

### 1.1 Zweck

Lagerkunden (im Original «Mandant», in Helios «Lagerkunde», `GL` 3.3) sehen und pflegen über ein Web-Portal ihre
eingelagerten Kundenartikel mit Bildern und Beständen und ihr Adressbuch (Gebäude und Abteilungen mit Gebäude-Nr.), und
sie erfassen Aufträge (Lieferungen, Abholungen, Reservationen) mit Preisangabe. Heute bedient das die Web-API `wmsapi`
aus der WMS-Datenbank; ein Auftrag wird von dort zuerst im ERP und dann im WMS angelegt, bestätigt und gemeldet. In
Helios gibt es nur noch eine Datenbank: Das Portal ist eine gesicherte Schnittstelle des Bereichs `Wms`, ein
Portalauftrag ein gewöhnlicher Helios-Auftrag, angelegt über Teil 1 (WMS-Kern).

Dieser Teil baut:

1. **Portalkonten** der Lagerkunden: Anlage (intern oder durch den Lagerkunden selbst), Einladung, Passwort per
   Mail-Link, Anmeldung, Sitzung, Sperre, Deaktivierung, eigenes Konto.
2. **Portalrollen und Methodenrechte** je Lagerkunde × Rolle × Funktion, gepflegt in der Maske **«Zugriffsberechtigung
   Web»** (Original `ContextAccessWeb`, Menü «Extra», `WCTX/Dispo:186`).
3. Die **Schnittstelle** (Server) für Anmeldung, Benutzer, Adressen mit Gebäude-Nr., Typen, Artikel mit Bildern,
   Gruppen, Kategorien, Hersteller, Preisberechnung, Aufträge lesen, anlegen, ändern und löschen, Kostenstellen.
4. **Bestätigungs-PDF und Mails** als Hintergrundaufträge mit Wiederholung und sichtbarem Fehlerstand.
5. Den **Kompatibilitätsentscheid** (F-1), die **Portal-Oberfläche** (Vorschlag: Helios baut sie, Paket WP5), den
   **Betrieb aus dem Internet** (F-2) und die **Übernahme der Konten** (F-10).
6. Den Portalteil der Lagerkunden-Stammdaten (heute in der Maske «Mandant»: E-Mail für Bestätigung, Text der
   Bestätigungsmail, «alle Preise im Webshop anzeigen», Token) als Einstellungen je Lagerkunde.

### 1.2 Nicht in diesem Teil

| Gegenstand | gehört | Bemerkung |
|---|---|---|
| Lagerkunde (Stamm), Kundenartikel, Bilderablage, Gruppen/Kategorien/Hersteller (Daten und Regeln), Seriennummern, Lageraufträge, Preismodell und Preisregel, Kostenregel, Monatsdossier, Auftragsregeln (wann ändern, wann löschen), Übernahme der WMS-Aufträge | Teil 1 WMS-Kern (`wms-kern-entwurf.md`) | dieser Teil ruft dessen Verträge (6.1, Bedarf B-1 bis B-8) |
| Masken «Lagerkunde», «Kundenartikel», «Artikel-Preismodell», Druckvorlage «Lieferschein WMS» | Teil 2 WMS-Masken (`wms-masken-entwurf.md`) | dieser Teil liefert den Bereich «Portal» der Maske «Lagerkunde» als Baustein (B-9) und nutzt die Vorlage für die Bestätigung (B-10) |
| Geräteschnittstelle, Anmeldung am Scanner | Teil 3 Scanner (`wms-scanner-entwurf.md`) | keine gemeinsamen Daten |
| Tracking-Stufen und ihre Abfrage | Teil 5 (`wms-tracking-entwurf.md`) | die Portal-Oberfläche hält eine Einsatzstelle frei (B-11) |
| Interne Benutzer, Rollen und Rechte der Mitarbeitenden | Modul Stammdaten (gebaut) | Portalkonten sind **keine** internen Benutzer (E-P1) |
| Fassaden RAPAPI, Storganise, Absenzio, Tracking-Fassade; mehrsprachige Beschriftungen (`Caption`), Unterkategorien, Lieferanten und Benutzergruppen der API v2 | – | nicht übernommen (9.1) |

### 1.3 Abgrenzung zu Lager, Kundenlager, Mietkonto, Materialschein (W1-W4)

| Gegenstand | Eigentümer | Teil 4 |
|---|---|---|
| Lagerort, Bestand, Bewegung, `IStockBookingService` | `LE` (LK, LB) | liest Bestände nur mittelbar über Teil 1 (Artikelliste) |
| Kundengüter, Lagermiete, Belegung | `KE` | keine Berührung (andere Kunden, anderer Stamm; `KE` 3.2 Punkt 4) |
| Mietkonto beider Arten | `ME` | keine Berührung |
| Modulweite Ports `IWarehouseNames`, `IWarehouseItemCatalog`, `IWarehousePrintLayoutSource` | LK (`GP` 3.1) | `IWarehouseNames` wird benutzt (Dossier, Kunde); keine Änderung |
| Materialschein-Masken, Rüst- und Lieferschein ERP | `MS` | keine Berührung; der Lieferschein WMS gehört zu Teil 2 (`MS:73`, `GL` 4.3) |
| Ordner | `GP` 1.2, 4.6 | Teil 4 benutzt nur `…/Wms/Portal/**`, `I/Warehouse/Wms/Portal/**`, `WEB/warehouse/wms/portal-admin/**`, `H/web/src/portal/**`, `IMP/Portal*.cs`, `IMP/exports/portal-*.sql` (8.0) |

### 1.4 Entscheide dieses Entwurfs (technisch, keine Fragen an den Auftraggeber)

| Nr. | Entscheid | Begründung |
|---|---|---|
| E-P1 | **Portalkonten sind eigene Konten des Bereichs `Wms`** (`warehouse.wms_portal_accounts`), nicht Benutzer des Moduls Stammdaten; eigenes Anmeldeschema, eigenes Cookie, eigene Sitzungen | `GL` 4.5 Abgrenzung; ein externes Konto darf nie interne Rechte erhalten; das Original führt beide in `tblUser` (`WP/usp_WEBAPI_USER_SaveUser.sql:79-120`) |
| E-P2 | **Neue, gesicherte Schnittstelle** unter `/api/portal/v1` (Variante A); die alte Schnittstelle wird nur nach F-1 Variante B als Fassade nachgebaut (6.7) | `GL` F-1 vorläufige Annahme; `GP` G-4; Mängel S1-S12 |
| E-P3 | **Adressbuch des Lagerkunden im Bereich `Wms`** (`warehouse.wms_portal_addresses`), nicht im Modul Adresse | die 811 WMS-Adressen sind Gebäude und Abteilungen einzelner Lagerkunden (`WT/tblAddress.sql:9`, `:42`; `WP/usp_WEBAPI_ADDR_GetAddress.sql:71-72`); im Modul Adresse (74'320 Geschäftsadressen) erschienen sie in Suche und Auswahl aller Masken und bräuchten zwei neue Felder (Gebäude-Nr., Lagerkunde). Aufträge kopieren Adressen ohnehin (`H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Domain/Orders/OrderTaskAddress.cs:87-102`). **Abweichung von `GL` 3.3** (dort «Modul Adresse + Gebäude-Nr.») |
| E-P4 | **Rechte = fester Funktionskatalog im Code** (21 Funktionen, 3.5) mit Zuordnung zu den alten Methodennamen; nur die Matrix liegt in der Datenbank | jede Funktion entspricht einem Endpunkt; ein Eintrag ohne Endpunkt hätte keine Wirkung |
| E-P5 | **Mails über eine Ausgangsliste** (`warehouse.wms_portal_notifications`) in derselben Speicherung wie der Portalbefehl, versandt von einem Hintergrunddienst über `IBackgroundRunner`; Mails mit Link (Einladung, Passwort) erzeugen den Link erst beim Versand, damit kein Klartext-Token gespeichert wird | `GL` 4.5; Muster `OfferFollowUpWorker` (`H/src/Modules/Helios.Modules.Quotation/Helios.Modules.Quotation.Infrastructure/OfferMailing/OfferFollowUpWorker.cs:47`); `IMailSender` (`H/src/Helios.Shared/Helios.Shared.Application/Abstractions/IMailSender.cs:18-27`); `IBackgroundRunner` (`…/IBackgroundRunner.cs:25-42`) |
| E-P6 | **Portal-Systembenutzer** `portal:<Lagerkunden-Nr.>` für Aufrufe in andere Module (Auftrag, Artikel, Stammdaten): angemeldet, Mandant des Kontos, genau die Rechte aus der Einstellung; die handelnde Person steht im Protokoll des Portals und in der Herkunft des Auftrags (B-4) | Muster Systembenutzer (`H/src/Helios.Api/Background/SystemUser.cs:27-30`, `HostCurrentUser.cs:18-43`); die Module prüfen `ICurrentUser` |
| E-P7 | **Bestätigungs-PDF beim Versand erzeugt** aus dem dann gültigen Stand, mit der Druckvorlage von Teil 2 | keine Ablage im Dateisystem (Original `BL:1124-1140`); eine spätere Änderung löst ohnehin eine neue Bestätigung aus |
| E-P8 | **Kein Löschen von Konten**, nur Deaktivieren; Protokoll und «erfasst von» bleiben lesbar | wie das Original (es gibt kein Löschen) |

---

## 2. Aufbau des Originals

### 2.1 Programme, Wege und Datenfluss

| Baustein | Befund | Beleg |
|---|---|---|
| Web-API `XS2.WMSWebApi` | .NET 4.8, OWIN, ASP.NET Identity, EF 6; Namensraum `XS2.AbsenzioAPI`; Hosts `wmsapi.welti-furrer.ch` (live), `testwmsapi.welti-furrer.ch` (Test) | nach `A24` 1; `API/Startup.cs:17-42` |
| Pipeline | `CustomMessageHandler` (POST mit `X-HTTP-Method-Override: GET` wird zu GET, damit GET mit Modell im Körper geht), Bearer-Authentifizierung, Attribut-Routen | `API/CustomMessageHandler.cs:11-26`; nach `A24` 1 |
| Fassade | `clsWMSApiAccount`: je Aktion ein Prozeduraufruf auf `XS_WMS_DATA_Welti`, für Aufträge zusätzlich auf `XS_ERP_V250_Welti`; Fehler werden zu `false` bzw. leeren Ergebnissen | `BL:238-261`, `BL:893-1001`; nach `A24` 6 |
| Desktop-Client XSWMS | Maske «Mandant»: Knopf «Erstellen» legt über die API ein Master-Konto des Lagerkunden an und speichert dessen Token in `strToken` | `CDM:101-137`; `WCTX/CompanyDepartment:237-239` |
| Portal-Frontend | nicht im Material; Mailtexte «via Portal», Feldauswahl, Paging und Miniaturbilder zeigen auf eine Web-Oberfläche für Lagerkunden | `BL:967`, `:979`, `:1410`; `IT:108-141`; `A24` 7 |
| Neuere Fassung `clsWMSApiv2` | Benutzergruppen, mehrere Lagerkunden je Benutzer, Passwort-Link per Mail, Auftrag nur im WMS speichern; in `wmsapi` nicht aufgerufen, ihre Prozeduren fehlen teils in der Datenbank | `BL2:572-611`, `:919-975`, `:1081-1120`, `:1648-1664`; `A24` 2.6 |

Datenfluss heute [Beobachtet, Pfeile nach `BL`, `OR`, `AU`, `AC`]:

```
Portal (unbekannt) ──Bearer──▶ wmsapi ──▶ usp_WEBAPI_COMM_GetRolePermission (WMS)   je Aktion
   │  /Token (anonym)                │
   │                                 ├─ Lesen/Speichern Benutzer, Adressen, Typen, Artikel, Preise ──▶ XS_WMS_DATA_Welti
   │                                 └─ Auftrag speichern/löschen:
   │                                       1. usp_WMS_ORDE_SaveOrder bzw. usp_ORDE_DeleteOrderWithoutReference ──▶ XS_ERP_V250_Welti
   │                                       2. usp_WEBAPI_ORDE_SaveOrder bzw. usp_ORDE_DeleteOrderWithoutReference ──▶ XS_WMS_DATA_Welti
   │                                       3. usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS + List & Label ──▶ PDF in WorkingPath\Pdf
   │                                       4. SMTP: Bestätigung (Lagerkunde, Kopie Kontakt) + Hinweis (Disposition, Kopie Sachbearbeiter)
XSWMS «Mandant» ──▶ api/Account/nretnIretsigeR, /Token ──▶ Master-Konto, Token in tblCompanyDepartment.strToken
XSWMS «Zugriffsberechtigung Web» ──▶ xst_WMSContextAccess (direkt, ohne API)
```

Ziel in Helios [Abgeleitet aus `GP` 1.1, `GL` 3.3]:

```
Portal-Oberfläche (WP5) ──Cookie──▶ Portal-Host (F-2) ──▶ Helios.Api /api/portal/v1/** (WP2-WP4)
                                                            ├─ Konten, Rechte, Adressen, Einstellungen ──▶ warehouse.wms_portal_* (WP1)
                                                            ├─ Artikel, Preise, Aufträge ──▶ Verträge Teil 1 ──▶ Bereich Wms + Ports (Auftrag, Artikel, Dossier)
                                                            └─ Ausgangsliste ──▶ Hintergrunddienst ──▶ PDF (Teil 2) + IMailSender
Helios intern: Maske «Zugriffsberechtigung Web», Bereich «Portal» der Maske «Lagerkunde» (WP5) ──▶ /api/v1/warehouse/wms/portal/** (WP2)
```

### 2.2 Anmeldung und Konten im Original

| Vorgang | Ablauf | Beleg |
|---|---|---|
| Token | `/Token` (anonym, `grant_type=password`): prüft Benutzername und Passwort mit `FindAsync` ohne Sperrprüfung, stellt ein Bearer-Token aus; Lebensdauer 10'200 Tage, HTTP erlaubt, kein Widerruf | `API/Startup.cs:25-33`; `API/Providers/ApplicationOAuthProvider.cs:25-40`, `:51-58` |
| Master-Konto | Desktop «Mandant» → «Erstellen»: ruft das anonyme `api/Account/nretnIretsigeR` mit E-Mail des Lagerkunden und Rollenname = Lagerkunden-Nr.; legt Identity-Konto, Identity-Rolle und WMS-Benutzer (Nachname «Admin », Fachrolle 6) an; holt ein Token und speichert es in `strToken` | `CDM:101-137`; `AC:567-631`, `:618`; `WP/usp_COMM_SaveCompanyDepartment.sql:325-351` |
| Portal-Anmeldung | `api/Authentication/Login` (GET mit Körper `Username`, `Password`; Bearer = Mastertoken): vergleicht die erste Identity-Rolle des Zielkontos mit der des Mastertokens, setzt die Token-Lebensdauer **global** auf 72 h und ruft das eigene `/Token` | `AU:58-126`, `:102`, `:116` |
| `LoginPost` | holt ein Token für beliebige Zugangsdaten, ohne Rollenvergleich | `AU:128-146` |
| Benutzer anlegen | `api/Account/Register` (Recht `Register`): der Anlegende setzt E-Mail **und Passwort** des neuen Kontos; Identity-Konto in der Rolle des Anlegenden, WMS-Benutzer über `usp_WEBAPI_USER_SaveUser` mit frei gewählter Fachrolle `intRoleID` | `AC:203-259`; `API/Models/RegisterBindingModel.cs:7-41`; `WP/usp_WEBAPI_USER_SaveUser.sql:76-140` |
| Benutzer ändern | `api/Account/UpdateUser` (Recht `UpdateUser`): Stammdaten und Fachrolle des Benutzers mit der `UserId` aus dem Körper; Fehler als Ausnahme | `AC:261-290`; `WP/usp_WEBAPI_USER_SaveUser.sql:141-168` |
| Passwort vergessen | `api/Account/ForgotPassword` (anonym): liefert das Reset-Token **in der Antwort**, keine Mail; `ResetPassword` (anonym) setzt das Passwort mit E-Mail und Token | `AC:134-162`, `:149-151`; `AC:164-201` |
| Passwortregeln | mindestens 6 Zeichen, Ziffer, Gross- und Kleinbuchstabe, Sonderzeichen; E-Mail eindeutig; Sperre 5 Fehlversuche / 5 min konfiguriert, an `/Token` aber unwirksam | `API/ApplicationUserManager.cs:21-36`; `API/Providers/ApplicationOAuthProvider.cs:28` |
| Sperre | im Portal keine; `tblUser.IsUserLocked` wirkt nicht auf `/Token` | [Abgeleitet: `ApplicationOAuthProvider.cs:28` prüft nur `AspNetUsers`] |
| Zwei-Faktor, SMS | Vorlagenreste ohne Aufrufer | `API/ApplicationUserManager.cs:37-47`; nach `A24` 3.1 |

### 2.3 Die 28 Aktionen und ihr Ersatz

Recht = geprüfter Methodenname (`GetRolePermission`), «–» = keine Prüfung. Ersatz = Route der neuen Schnittstelle (6.4),
Funktion nach 3.5. Alle Prozeduren `WP/…` ausser den mit `EP/` bezeichneten.

| Nr. | Route alt | Recht | Prozeduren | Beleg | Ersatz in Helios (Paket) |
|---|---|---|---|---|---|
| 1 | `api/Authentication/Login` | Mastertoken | – (`/Token`) | `AU:58-126` | `POST api/portal/v1/auth/sign-in` (WP2) |
| 2 | `api/Authentication/LoginPost` | – | – | `AU:128-146` | entfällt (S4, S10) |
| 3 | `api/Account/ForgotPassword` | anonym | – | `AC:134-162` | `POST auth/password-reset` (WP2), Mail-Link |
| 4 | `api/Account/ResetPassword` | anonym | – | `AC:164-201` | `POST auth/password-reset/confirm` (WP2) |
| 5 | `api/Account/Register` | `Register` | `usp_WEBAPI_USER_SaveUser` | `AC:203-259` | `POST users` = Einladung (WP2) |
| 6 | `api/Account/UpdateUser` | `UpdateUser` | `usp_WEBAPI_USER_SaveUser` | `AC:261-290` | `PUT users/{id}`, `POST users/{id}/lock`, `…/unlock` (WP2) |
| 7 | `api/Account/GetUser` | `GetUser` | `usp_WEBAPI_USER_GetUser` | `AC:292-360` | `GET users/{id}`, `GET me` (WP2) |
| 8 | `api/Account/GetUserList` | `GetUserList` | `usp_WEBAPI_USER_GetUser` | `AC:362-430` | `GET users` (WP2) |
| 9 | `api/Account/GetRole` | `GetRole` | `usp_WEBAPI_COMM_GetRole` | `AC:432-490` | `GET roles` (WP2) |
| 10 | `api/Account/GetRolePermissionList` | – | `usp_WEBAPI_COMM_GetRolePermissionList` | `AC:492-544` | `GET me/permissions` (nur eigene, WP2) |
| 11 | `api/Account/RegisterIntern` | – (nur Token) | – | `AC:546-565` | entfällt (S4) |
| 12 | `api/Account/nretnIretsigeR` | anonym | `usp_WEBAPI_USER_SaveUser` | `AC:567-631` | entfällt (S1, S2, S7); intern «Einladen» (WP2) |
| 13 | `api/Address/EditAddress` | `EditAddress` | `usp_WEBAPI_ADDR_SaveAddress` | `AD:25-69` | `POST addresses`, `PUT addresses/{id}`, ~~`POST addresses/{id}/deactivate`~~ (WP3; entfällt, A-154) |
| 14 | `api/Address/GetAddress` | `GetAddress` | `usp_WEBAPI_ADDR_GetAddress` | `AD:71-143` | `GET addresses`, `GET addresses/{id}` (WP3) |
| 15 | `api/Type/GetType` | `GetType` | `usp_WEBAPI_COMM_GetTypeMaster` | `TY:22-99` | `GET types/{group}` (WP3) |
| 16 | `api/Item/EditItem` | `EditItem` | `usp_WEBAPI_ITEM_SaveItem` | `IT:29-73` | `POST items`, `PUT items/{id}`, Bilder `POST/DELETE items/{id}/pictures…` (WP3) |
| 17 | `api/Item/GetItem` | `GetItem` | `usp_WEBAPI_ITEM_GetItem` (5 Ergebnismengen) | `IT:75-420`, `:422-454` | `GET items`, `GET items/{id}`, `GET items/{id}/pictures/{pictureId}` (WP3) |
| 18 | `api/Item/EditItemGroup` | `EditItemGroup` | `usp_WEBAPI_ITEM_SaveItemGroup` | `IT:456-500` | `POST/PUT item-groups` (WP3) |
| 19 | `api/Item/GetItemGroup` | `GetItemGroup` | `usp_WEBAPI_ITEM_GetItemGroup` | `IT:502-578` | `GET item-groups` (WP3) |
| 20 | `api/Item/EditItemCategory` | `EditItemCategory` | `usp_WEBAPI_ITEM_SaveItemCategory` | `IT:580-624` | `POST/PUT item-categories` (WP3) |
| 21 | `api/Item/GetItemCategory` | `GetItemCategory` | `usp_WEBAPI_ITEM_GetItemCategory` | `IT:626-701` | `GET item-categories` (WP3) |
| 22 | `api/Item/EditManufacturer` | `EditManufacturer` | `usp_WEBAPI_ITEM_SaveItemManufacturer` | `IT:703-747` | `POST/PUT manufacturers` (WP3) |
| 23 | `api/Item/GetManufacturer` | `EditManufacturer` (!) | `usp_WEBAPI_ITEM_GetItemManufacturer` | `IT:749-817`, `:777` | `GET manufacturers` mit eigener Funktion (WR-P17, WP3) |
| 24 | `api/Item/GetItemPrice` | `GetItemPrice` | `usp_WEBAPI_ITEM_GetItemPrice` | `IT:819-890` | `POST prices/calculate` (WP3) |
| 25 | `api/Order/EditOrder` | `EditOrder` | `WP/usp_WEBAPI_ORDE_GetERPOrderID`, `EP/usp_WMS_ORDE_SaveOrder`, `WP/usp_WEBAPI_ORDE_SaveOrder`, `WP/usp_WEBAPI_ORDE_GetOrderTaskID`, `WP/usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS` | `OR:27-104`; `BL:893-1249` | `POST orders`, `PUT orders/{id}` (WP4) |
| 26 | `api/Order/GetOrder` | `GetOrder` | `usp_WEBAPI_ORDE_GetOrder` (4 Ergebnismengen, liest die ERP-Dossiers) | `OR:106-417` | `GET orders`, `GET orders/{id}`, `GET orders/{id}/documents/{documentId}`, `GET orders/{id}/confirmation` (WP4) |
| 27 | `api/Order/DeleteOrder` | `DeleteOrder` | `WP/usp_WEBAPI_ORDE_GetERPOrderID`, `EP/` und `WP/usp_ORDE_DeleteOrderWithoutReference`, `WP/usp_WEBAPI_ORDE_GetCompDepEmail` | `OR:419-465`; `BL:1352-1517` | `DELETE orders/{id}` (WP4) |
| 28 | `api/Order/GetCostcenter` | `GetCostcenter` | `usp_WEBAPI_ORDE_GetCostcenter` | `OR:467-524` | `GET orders/cost-centers` (WP4) |
| – | `/Token` | anonym | – | `API/Startup.cs:25-33` | entfällt; Anmeldung nur über Nr. 1 |

Antworthülle heute `ApiResponse<T>` mit `Success`, `Message`, `Result`; bei Listen steht die Gesamtzahl in `Message`
(`API/Models/ApiResponse.cs:3-10`; nach `A24` 2.4, 2.5). Feldnamen mit Schreibfehlern sind Teil des Vertrags:
`strContacPerson`, `strContacTel`, `strBuildungCode`, Route `GetCostcenter` (`API/Models/OrderModel.cs:26-28`,
`API/Models/OrderAddress.cs:27`, `OR:467`).

### 2.4 Maske «Zugriffsberechtigung Web» (`ContextAccessWeb`, 700 × 700, Stand 2024-04-25)

| Element | Inhalt | Beleg |
|---|---|---|
| Menü | «Extra» → «Zugriffsberechtigung Web» (nach «Zugriffsberechtigung») | `WCTX/Dispo:185-186` |
| Kopf | Banner «Zugriffsberechtigung Web»; Knöpfe Speichern, Rückgängig, Widerrufen, Ausschneiden, Kopieren, Einfügen; Menü «Datei» (Speichern, Beenden), «Bearbeiten» | `WCTX/ContextAccessWeb:96-127` |
| Filter | «Mandant Filter»: Auswahl des Lagerkunden; die Wahl lädt die Rechte (Aktion `Request`) | `:138-139`, `:39-49` |
| Reiter «Anwendung» | links Liste der Methoden (Name), rechts Tabelle der Rollen mit «Berechtigt» (Häkchen) für die gewählte Methode | `:143-166`, `:161-162` |
| Reiter «Rolle» | links Liste der Rollen (nur `IsWebAPI = 1`), rechts Tabelle der Methoden mit «Berechtigt» für die gewählte Rolle | `:167-190`, `:15-16`, `:185-186` |
| Fuss | «Abbrechen» | `:192-194` |
| Laden | Rollen (`usp_COMM_GetRole` mit `@IsWebAPI = 1`), Lagerkunden, Methoden (`xsp_WMS_SYST_GetWMSContext`); je Lagerkunde `xsp_WMS_SYST_GetWMSContextAccess`, das **beim Lesen** fehlende Zeilen Rolle × Methode mit «nicht berechtigt» einfügt | `:8-29`, `:53-57`; `WP/xsp_WMS_SYST_GetWMSContextAccess.sql:31-63`, `:68-88` |
| Speichern | generische Methode auf `xst_WMSContextAccess` | `:30-37`, `:56` |
| Rollenpflege | nicht in dieser Maske: Maske «Rolle», Kennzeichen «Rolle für WebAPI» | `WCTX/Role:146` |

### 2.5 Portalfelder der Maske «Mandant» (`CompanyDepartment`, Stand 2024-09-23)

| Feld (Beschriftung) | Spalte | Wirkung im Portal | Beleg |
|---|---|---|---|
| Nr./Abk. | `intDepNumber` | Name der Identity-Rolle = Lagerkunde im Portal; zugleich Kundennummer (`intSesamID`) im ERP | `WCTX/CompanyDepartment:232-233`; `EP/usp_WMS_ORDE_SaveOrder.sql:195` |
| E-mail | `strEMail` | Anmeldename des Master-Kontos | `:263-264`; `CDM:108-119`; `WP/usp_COMM_SaveCompanyDepartment.sql:342-344` |
| «Token» mit Knopf «Erstellen» | `strToken` (Zugangsdaten vorhanden) | Mastertoken; Knopf nur ohne Token aktiv | `:237-239`, `:109-110` |
| «E-Mail für Bestätigung» | `strOtherPagesTray` (Feld mit fremdem Namen) | Empfänger der Bestätigung und der Löschmeldung | `:258`; `WP/usp_WEBAPI_ORDE_GetOrderTaskID.sql:31`; `WP/usp_WEBAPI_ORDE_GetCompDepEmail.sql:27` |
| «Text für E-Mail Bestätigung» | Text 6 (RTF, `intText6_tx_key`), ersatzweise `strNotes` | Mailtext der Bestätigung | `:260`; `WP/usp_WEBAPI_ORDE_GetOrderTaskID.sql:27-30` |
| «alle Preise im Webshop anzeigen» | `intPriceID` (als Kennzeichen) | Artikelliste liefert die Preise je Artikel | `:262`; `WP/usp_WEBAPI_ITEM_GetItem.sql:131`, `:729-735` |
| Kunde | `intCustomerID` (Auswahl über die ERP-Verbindung) | Kunde der Portalaufträge (im ERP über `intSesamID`) | `:100`, `:235-236` |

### 2.6 Ablauf «Auftrag speichern» und «Auftrag löschen» mit Mails

**Speichern** (`BL:893-1001`) [Beobachtet]:

1. Rechte (`EditOrder`); Leerdaten auf 01.01.1900, Zeilenumbrüche zu `\n\r` (`OR:48-70`).
2. Bei Änderung: ERP-Auftrags-Id über `intReferenceOrderID` (`BL:906-909`; `WP/usp_WEBAPI_ORDE_GetERPOrderID.sql:32-36`, `:38-47`).
3. ERP `usp_WMS_ORDE_SaveOrder` mit festem Benutzer 669, Kunde über `intSesamID = Lagerkunden-Nr.`, Monatsdossier über
   die Dossiernummer «2JJMM…» des Kunden (offen: ohne oder mit künftigem Abschlussdatum), ersatzweise Bereich 301/Sparte 3;
   bei «in Disposition angezeigt» keine Änderung; neue Etappe nicht in der Disposition; Rückgabe `tblNumbers` (Auftrag,
   Dossier, Etappe, E-Mail des Sachbearbeiters des Dossiers, Adress-Ids) (`EP/usp_WMS_ORDE_SaveOrder.sql:194-266`,
   `:307-336`, `:434`, `:1026-1045`).
4. WMS `usp_WEBAPI_ORDE_SaveOrder`: Spiegel-Trigger abschalten, Preis je Position neu aus dem Preismodell, Sonderfall
   Lagerkunde `20004053` (Artikel-Nr. im Feld «Raum»), WMS-Dossier, Auftrag mit Kostenstelle im Feld `strContactFax`,
   Etappe mit «Umfang» = Titel + Zeilenumbruch + Bemerkungen; beim Ändern alle Etappen, Adressen und Kundenartikel-Positionen
   löschen und neu anlegen (`WP/usp_WEBAPI_ORDE_SaveOrder.sql:146-157`, `:260-290`, `:305-372`, `:463-466`, `:672-711`,
   `:1182-1187`). Keine Transaktion über beide Datenbanken (`BL:932`, `:941-952`).
5. «Sofort! » vor Betreff und Text, wenn das Ausführungsdatum heute ist (`BL:912-915`).
6. Bestätigung: Daten über `usp_ORDE_LL_InitOrderTaskDeliveryNoteWMS` (`@IsDelivery = 0`, Benutzer 1, Firma 1), PDF mit
   `MaterialscheinWMS.lst` auf Drucker «EXP» nach `WorkingPath\Pdf`; HTML-Mail mit PDF (`BL:1035-1041`, `:1103-1124`,
   `:1146-1167`, `:1172-1202`).
7. Hinweis: Textmail an `MailTo` der Konfiguration (Disposition), Kopie an den Sachbearbeiter (`BL:953-992`, `:1251-1284`).

**Löschen** (`BL:1352-1517`): ERP-Id ermitteln, `usp_ORDE_DeleteOrderWithoutReference` erst im ERP, dann im WMS (je
Benutzer 1, Firma 1; die Prozedur löscht nur, wenn alle Etappen Status < 17 haben, liefert die Auftragsdaten aber immer),
Mail an den Lagerkunden (`BL:1363-1390`; `EP/usp_ORDE_DeleteOrderWithoutReference.sql:31-48`, `:259-277`).

| Mail | An | Kopie | Betreff (ohne «Sofort! ») | Text | Anhang | Beleg |
|---|---|---|---|---|---|---|
| Bestätigung neu | «E-Mail für Bestätigung», sonst `MailTo` | Kontakt-E-Mail des Auftrags | «Bestätigung Auftrag ‹Nr› / ‹Titel›» | Text 6 des Lagerkunden als HTML | «Welti-Furrer Auftragsbestaetigung_‹Datum›_‹Nr›-A‹Etappe›.pdf» | `BL:1103`, `:1172`, `:1182-1202` |
| Bestätigung Reservation | wie oben | wie oben | «Reservation Bestätigung Auftrag …» | wie oben | «…Reservationsbestaetigung_…» | `BL:1104-1107`, `:1173-1176` |
| Bestätigung Änderung | wie oben | wie oben | «Anpassung … Bestätigung Auftrag …» | wie oben | «…Aenderungsbestaetigung_…» | `BL:1108-1111`, `:1177-1180` |
| Hinweis neu | `MailTo` (Disposition) | Sachbearbeiter des Dossiers | «Neuer Auftrag ‹Nr› wurde via Portal erfasst!» | «Ein neuer Auftrag mit der Nummer … wurde im Dossier … erfasst. Auftragstitel: …» | – | `BL:963-975` |
| Hinweis Änderung | wie oben | wie oben | «Der Auftrag ‹Nr› wurde via Portal mutiert!», bei Status 14 «Reservation ‹Nr› im Portal!» | entsprechend | – | `BL:976-986` |
| Löschmeldung | «E-Mail für Bestätigung», sonst `MailTo` | Sachbearbeiter, Kontakt-E-Mail | «Auftrag ‹Nr› wurde via Portal gelöscht! ‹Titel›» | «Der Auftrag mit der Nummer … wurde im Dossier … gelöscht.» | – | `BL:1393-1429`, `:1460-1473` |

### 2.7 Antworten, Fehler, Protokoll

Lesen ohne Treffer und fehlendes Recht ergeben beide HTTP 400; schreibende Aktionen antworten `Ok()` ohne Körper oder
`BadRequest("Fehler beim speichern.")`; Fassadenfehler werden verschluckt; Protokoll nur in zwei fest codierte
Textdateien, eine davon mit Klartextpasswort (nach `A24` 6; `BL:900-901`, `:107-108`; `AC:585`). Zahlen und Daten
liefern `GetItem` und `GetOrder` als Text (nach `A24` 4).

### 2.8 Kern, Zusatz, tot

| Gruppe | Inhalt | Nachbau |
|---|---|---|
| Kern | Anmeldung, Benutzer, Rollen, Rechte, Adressen, Typen, Artikel mit Bildern, Gruppen, Kategorien, Hersteller, Preis, Aufträge, Kostenstellen, Bestätigung und Mails, Maske «Zugriffsberechtigung Web», Portalfelder «Mandant» | ja |
| Zusatz | Mastertoken und Master-Konto, `LoginPost`, `RegisterIntern`, `X-HTTP-Method-Override`, Feldauswahl `Attributes`, Miniaturbilder auf Anfrage, Hilfeseiten | nein (9.1); Master-Konto als «Hauptkonto» übernommen (7.3) |
| tot | `api/Account/ExternalLogin` (ohne Aktion), Zwei-Faktor, SMS, `Caption`, Unterkategorien, Lieferanten, Benutzergruppen der v2, `xst_WMSTextKey`/`…Value` (0 Zeilen), `AspNetUserClaims`/`…Logins` (0), Importprozeduren `usp_WEBAPI_ADDR_Import*`, `usp_WEBAPI_ITEM_Import*`, `usp_WEBAPI_ORDE_GetOrder_New` ohne Aufrufer | nein (9.1); `API/Startup.cs:29`; `INV`; `COV` (nach `A24` 2.6) |

---

## 3. Datenmodell für Helios

### 3.1 Einordnung

- Modul `Helios.Modules.Warehouse`, Schema `warehouse`, Kontext `WarehouseDbContext` (`GP` 1.1); Bereich `Wms`,
  Unterbereich `Portal`: Namensräume `Helios.Modules.Warehouse.<Schicht>.Wms.Portal(.<Teil>)` (`GP` 1.2, `GL` 4.1).
- Tabellen mit Vorsilbe `wms_portal_`; alle mandantenbezogen (`TenantId`), Konfigurationen in
  `W/Infrastructure/Persistence/Wms/Portal/` (der Kontext findet sie in seiner Assembly, `GP` 1.1 Grund 3).
- Verweise über Modul- und Bereichsgrenzen nur als Id: `WmsClientId` (Lagerkunde, Teil 1), `OrderId`, `TaskId`
  (Auftrag), `CountryId` (Adresse), `UserId` (Stammdaten). Keine Fremdschlüssel in andere Schemata; zu Teil 1 (gleicher
  Kontext) Fremdschlüssel nur, wenn Teil 1 die Tabelle `wms_clients` mit Primärschlüssel `id` anlegt (B-1).
- Neu sind zehn Tabellen (3.2). Wiederverwendet wird, was 3.4 nennt; nichts wird doppelt geführt.

### 3.2 Tabellen

**`wms_portal_roles`** – `PortalRole` (`AuditableEntity`): Portalrollen (Original `tblRole` mit `IsWebAPI = 1`,
`WCTX/Role:146`).

| Spalte | Typ | Pflicht | Herkunft | Bemerkung |
|---|---|---|---|---|
| `id` | uuid | ja | neu | UUID v7 |
| `number` | int | ja | `intRoleID` | eindeutig je Mandant; nennt die Rolle in Übernahme und Bericht |
| `name` | varchar(50) | ja | `strRoleName` | |
| `description` | text | nein | `strRoleDesc` | |
| `is_active` | bool | ja | `dbStatus <> 'D'` | eine Rolle mit Konten wird nur deaktiviert (WR-P20) |
| `legacy_id` | int | nein | `intRoleID` | Übernahme |

**`wms_portal_access`** – `PortalAccessProfile` (`AuditableEntity`, Kopf der Rechte eines Lagerkunden; `Version`
schützt die Maske vor gleichzeitigem Speichern) und **`wms_portal_permissions`** – `PortalPermission` (Zeile).

| Tabelle | Spalte | Typ | Pflicht | Herkunft | Bemerkung |
|---|---|---|---|---|---|
| `wms_portal_access` | `id` | uuid | ja | neu | |
| | `wms_client_id` | uuid | ja | `intCompDepID` | eindeutig |
| | `revision` | int | ja | neu | ≥ 0; jede wirksame Änderung der Rechte erhöht sie und schreibt den Kopf mit, gleichzeitiges Speichern ergibt 409 (WR-P16; A-154) |
| `wms_portal_permissions` | `id` | uuid | ja | neu | |
| | `access_id` | uuid | ja | – | Kopf |
| | `role_id` | uuid | ja | `intRoleID` | Portalrolle |
| | `function` | varchar(40) | ja | `strMethod` über 3.5 | Schlüssel des Funktionskatalogs |
| | `is_enabled` | bool | ja | `IsEnabled = 1` | einzige wirksame Angabe (WR-P15) |
| | `legacy_id` | int | nein | `intWMSContextAccessID` | |

Eindeutig: (`access_id`, `role_id`, `function`). Fehlt eine Zeile, gilt «nicht berechtigt» (WR-P14). Die Zeilen tragen
wie alle Portaltabellen den Mandanten (`tenant_id`, A-154).

**`wms_portal_accounts`** – `PortalAccount` (`AuditableEntity`): Portalkonto (Original `AspNetUsers` + `tblUser` +
`tblUserCompany`).

| Spalte | Typ | Pflicht | Herkunft | Bemerkung |
|---|---|---|---|---|
| `id` | uuid | ja | neu | |
| `wms_client_id` | uuid | ja | `tblUserCompany.intCompDepID` bzw. Identity-Rolle | genau ein Lagerkunde (WR-P01) |
| `role_id` | uuid | ja | `tblUserCompany.intRoleID` | Portalrolle |
| `email` | varchar(254) | ja | `AspNetUsers.UserName` | Anmeldename und Mailadresse |
| `normalized_email` | varchar(254) | ja | berechnet | eindeutig über alle Mandanten, ohne gelöschte |
| `first_name`, `last_name` | varchar(100) | nein | `strUserFirstName`, `strUserLastName` | |
| `street`, `zip`, `city`, `state` | varchar(200)/(15)/(100)/(100) | nein | `strAddress1`, `strZip`, `strCity`, `strState` | |
| `phone`, `mobile` | varchar(50) | nein | `strPhone`, `strFax` (!) | Mobile stand im Fax-Feld (WR-P11) |
| `language` | varchar(2) | ja | `intLanguageID` (2 = de) | Sprache der Oberfläche und der Mails; Vorgabe `de`; erlaubt de, fr, it, en (`WmsValues.Languages`); Übernahme 7.3 |
| `status` | smallint | ja | 3.6 | 1 eingeladen, 2 aktiv, 3 gesperrt, 4 deaktiviert |
| `password_hash` | varchar(400) | nein | – (nie übernommen) | PBKDF2 wie interne Konten (Reg. A-010); leer bis zum ersten Setzen |
| `password_changed_at` | timestamptz | nein | – | |
| `failed_sign_ins` | int | ja | – | Zähler der Fehlversuche in Folge |
| `locked_out_until` | timestamptz | nein | – | zeitliche Sperre nach Fehlversuchen (WR-P06) |
| `last_sign_in_at` | timestamptz | nein | – | |
| `invited_at`, `invited_by` | timestamptz, varchar(100) | nein | – | |
| `is_main_account` | bool | ja | Master-Konto (`CDM:108-119`) | Hauptkonto des Lagerkunden; im Portal nicht sperrbar, nicht in der Benutzerliste (WR-P12) |
| `legacy_identity_id` | varchar(128) | nein | `AspNetUsers.Id` | eindeutig, wenn gesetzt |
| `legacy_user_id` | int | nein | `tblUser.intUserID` | für «erfasst von» der übernommenen Aufträge (B-6) |

**`wms_portal_tokens`** – `PortalCredentialToken` (`AggregateRoot`, mandantenbezogen): Einmal-Links.

| Spalte | Typ | Pflicht | Bemerkung |
|---|---|---|---|
| `id` | uuid | ja | |
| `account_id` | uuid | ja | |
| `purpose` | smallint | ja | 1 Einladung, 2 Passwort zurücksetzen |
| `token_hash` | char(64) | ja | SHA-256 des Tokens (Muster `H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Identity/SessionTokens.cs:11-34`); eindeutig |
| `created_at`, `expires_at` | timestamptz | ja | WR-P04 |
| `used_at`, `revoked_at` | timestamptz | nein | einmal benutzbar; ein neuer Link widerruft die offenen desselben Zwecks |
| `created_by` | varchar(100) | ja | Benutzername, `portal:<Id>` oder `system:<Dienst>` |

**`wms_portal_sessions`** – `PortalSession` (`AggregateRoot`, mandantenbezogen); Aufbau wie die interne Sitzung
(`H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Domain/Identity/Session.cs:29-70`).

| Spalte | Typ | Pflicht | Bemerkung |
|---|---|---|---|
| `id` | uuid | ja | |
| `account_id` | uuid | ja | |
| `token_hash` | char(64) | ja | eindeutig |
| `created_at`, `last_seen_at`, `expires_at` | timestamptz | ja | WR-P07 |
| `ended_at`, `end_reason` | timestamptz, varchar(50) | nein | `signed_out`, `expired`, `password_changed`, `access_revoked`, `account_changed` |
| `client_address`, `user_agent` | varchar(64), varchar(300) | ja | wie interne Sitzung; gelöscht nach Aufbewahrungsfrist (WR-P57) |

**`wms_portal_events`** – `PortalEvent` (nur anhängen): Sicherheits- und Vorgangsprotokoll.

| Spalte | Typ | Pflicht | Bemerkung |
|---|---|---|---|
| `id` | uuid | ja | |
| `tenant_id` | uuid | ja | |
| `wms_client_id`, `account_id` | uuid | nein | |
| `kind` | varchar(40) | ja | `sign_in`, `sign_in_failed`, `locked_out`, `invited`, `password_set`, `password_reset_requested`, `account_changed`, `account_locked`, `account_unlocked`, `account_deactivated`, `permissions_changed`, `order_created`, `order_changed`, `order_deleted`, `notification_failed` |
| `at` | timestamptz | ja | |
| `actor` | varchar(100) | ja | Benutzername, `portal:<Konto-Id>` oder `system:<Dienst>` |
| `subject_id` | uuid | nein | z. B. Auftrag, Konto |
| `detail` | varchar(200) | nein | nur Codes und Nummern, keine Adressen, keine Inhalte |

**`wms_portal_addresses`** – `PortalAddress` (`AuditableEntity`): Adressbuch des Lagerkunden (Original `tblAddress` mit
`intCompDepID > 0`; E-P3).

| Spalte | Typ | Pflicht | Herkunft | Bemerkung |
|---|---|---|---|---|
| `id` | uuid | ja | neu | |
| `wms_client_id` | uuid | ja | `intCompDepID` | |
| `number` | int | ja | `intAddrNo` | fortlaufend je Lagerkunde; Übernahme behält die alte Nummer |
| `building_number` | int | nein | `intBuildingNo` | Gebäude-Nr. (WR-P24) |
| `short_name`, `name`, `first_name` | varchar(100)/(200)/(100) | nein / ja / nein | `strShortName`, `strName`, `strFirstName` | |
| `address_line1`, `address_line2`, `address_line3` | varchar(200) | nein | `strAddress1` bis `strAddress3` | Zeile 1 = Strasse, Zeile 3 wird in Aufträgen «Stockwerk» (WR-P27) |
| `building_code` | varchar(100) | nein | `strAddress4` (API-Feld `strBuildungCode`) | |
| `zip`, `city` | varchar(15), varchar(100) | nein | `strZip`, `strCity` | |
| `country_id` | uuid | nein | `intCountryID` über `LegacyId` der Länder | Vorgabe Schweiz |
| `phone`, `mobile`, `email`, `web` | varchar(50)/(50)/(254)/(200) | nein | `strPhone1`, `strPhone2`, `strEMail`, `strWeb` | |
| `is_active` | bool | ja | – | neue Adressen aktiv (WR-P25) |
| `legacy_id` | int | nein | `intAddrID` | |

**`wms_portal_client_settings`** – `PortalClientSettings` (`AuditableEntity`): Portal-Einstellungen eines Lagerkunden; einzige
Quelle dieser Felder (Abgleich 26.11.2026: Teil 1 und Teil 2 führen sie nicht).

| Spalte | Typ | Pflicht | Herkunft | Bemerkung |
|---|---|---|---|---|
| `id` | uuid | ja | neu | |
| `wms_client_id` | uuid | ja | `intCompDepID` | eindeutig |
| `is_enabled` | bool | ja | Lagerkunde hat Master-Konto bzw. Portalkonten | ohne Freigabe keine Anmeldung (WR-P06) |
| `confirmation_recipients` | varchar(1000) | nein | `strOtherPagesTray` | bis 5 Adressen, durch «;» getrennt |
| `confirmation_text` | text (Format `RichText`) | nein | Text 6 (Deutsch), ersatzweise `strNotes` | über `LegacyRtf`/`RichText` (`H/src/Helios.Shared/Helios.Shared.Domain/Text/`); in der Entität `string?`, leerer Text wird `null` (A-154) |
| `show_item_prices` | bool | ja | `intPriceID = 1` | WR-P34 |
| `legacy_id` | int | nein | `intCompDepID` | |

**`wms_portal_notifications`** – `PortalNotification` (`AggregateRoot`, mandantenbezogen): Ausgangsliste (E-P5).

| Spalte | Typ | Pflicht | Bemerkung |
|---|---|---|---|
| `id` | uuid | ja | |
| `wms_client_id` | uuid | ja | |
| `kind` | smallint | ja | 1 Bestätigung, 2 Hinweis Disposition, 3 Löschmeldung, 4 Einladung, 5 Passwort zurücksetzen, 6 Passwort geändert |
| `variant` | smallint | nein | 1 neu, 2 Änderung, 3 Reservation, 4 Reservation geändert (nur und immer bei Arten 1 bis 3; 4 neu, A-154) |
| `is_urgent` | bool | ja | «Sofort!» (WR-P49) |
| `order_id`, `task_id` | uuid | nein | |
| `account_id` | uuid | nein | Empfängerkonto (Arten 4 bis 6) bzw. handelndes Konto |
| `snapshot` | jsonb | ~~ja~~ nein (A-154: Pflicht nur für Arten 1 bis 3, Prüfregel; Kontomails ohne) | beim Anlegen festgehalten: Auftrags-Nr., Etappen-Nr., Titel, Dossier-Nr., Kontakt-E-Mail, Ausführungsdatum, Sachbearbeiter-Id (für gelöschte Aufträge nötig, WR-P53) |
| `status` | smallint | ja | 1 offen, 2 gesendet, 3 fehlgeschlagen, 4 abgebrochen |
| `attempts` | int | ja | |
| `next_attempt_at` | timestamptz | nein | |
| `last_error` | varchar(100) | nein | nur Fehlercode (`IMailSender`-Fehler, `pdf_failed`, `no_recipient`, `link_failed`, `snapshot_missing`, `obsolete`, `mail_failed`, `exception`; A-154) |
| `created_at`, `sent_at` | timestamptz | ja / nein | |

**`warehouse.wms_order_portal_data`** – `WmsOrderPortalData` (Teil 1, Paket WAP, A-156; Datei
`W/Application/Wms/Orders/Portal/WmsOrderPortalData.cs`, Konfiguration `W/Infrastructure/Persistence/Wms/WmsOrderPortalDataConfiguration.cs`):
Portaldaten eines Lagerauftrags, eine Zeile je Helios-Auftrag (Muster: die Kopie in der WMS-Datenbank des Originals,
`WP/usp_WEBAPI_ORDE_GetOrder.sql:178-213`). Ohne Zeile sieht das Portal den Auftrag nicht. Neu; keine Tabelle dieses Teils.

| Spalte | Typ | Bemerkung |
|---|---|---|
| `order_id`, `task_id` | uuid | Helios-Auftrag und Etappe 1 (die Etappe des Portals) |
| `client_id` | uuid | Lagerkunde |
| `order_number`, `task_number` | int, int | für Suche und Sortierung (die Verträge liefern die Auftrags-Nr. als Text) |
| `title` | varchar(255) | |
| `order_date` | date | |
| `customer_reference`, `cost_center`, `contact_person` | varchar(200) | voller Wert des Portals; der Auftrag hält gekürzte Fassungen (WR-P63) |
| `contact_phone`, `contact_mobile` | varchar(50) | |
| `contact_email` | varchar(255) | |
| `execution_date`, `execution_time` | date, time | leer bleibt leer (WR-P47) |
| `description`, `remarks` | text (≤ 8'000) | Bemerkungen ohne vorangestellten Titel (WR-P46) |
| `requested_status` | int | 14 oder 15 (WR-P40); 99 wird nie gespeichert |
| `names1`, `names2` | varchar(1000) | Namen der Adressen «von» bzw. «nach» für den Filter (WR-P38) |
| `addresses` | jsonb | Adressen der Etappe, wie gesandt (WR-P28) |

Eindeutig (`tenant_id`, `order_id`); Suche über (`tenant_id`, `client_id`, `title` | `execution_date` | `order_number` |
`cost_center`). Eine Migration der Welle W6 (`20261217121858_WarehouseWmsDevicesPortal`) legt die zehn Portaltabellen,
diese Tabelle und die Indizes 3.7 an.

### 3.3 Eigentum je Tabelle

| Tabelle | legt an (Entität, Konfiguration, Repository) | schreibt | liest |
|---|---|---|---|
| `wms_portal_roles` | WP1 | WP2 (Maske), WP6 (Übernahme) | WP2, WP3, WP4 |
| `wms_portal_access`, `wms_portal_permissions` | WP1 | WP2 (Maske), WP6 | Berechtigungsprüfung aller Portalendpunkte (WP1-Dienst) |
| `wms_portal_accounts` | WP1 | WP2, WP6 | WP2, WP4 (Benachrichtigung) |
| `wms_portal_tokens`, `wms_portal_sessions` | WP1 | WP2; der Versanddienst (WP4) legt Einladungs- und Passwort-Links beim Senden an | WP2 |
| `wms_portal_events` | WP1 | alle Portalbefehle über `IPortalEventLog` (WP1) | WP2 (Maske: Ereignisse eines Kontos) |
| `wms_portal_addresses` | WP1 | WP3, WP6 | WP3, WP4 (Auftrag: Adresse aus dem Adressbuch) |
| `wms_portal_client_settings` | WP1 | WP2 (Bereich «Portal» der Maske «Lagerkunde»), WP6 | WP2, WP3 (Preise), WP4 (Empfänger, Text) |
| `wms_portal_notifications` | WP1 | WP2 (Arten 4 bis 6), WP4 (Arten 1 bis 3, Versand) | WP4, WP2 (Liste fehlgeschlagener Mails) |
| `wms_order_portal_data` (Teil 1) | WAP (A-156) | Kern über `IWmsPortalOrderIntake` (Aufruf aus WP4); Kopfänderungen der Maske «Auftrag» über `IOrderWmsHeadSync` (WAK, A-161); Übernahme `wms-orders` (WUP, A-163) | Kern über `IWmsPortalOrderDirectory` (Aufruf aus WP4) |

Kein anderer Teil schreibt die zehn Portaltabellen. Teil 2 zeigt den Bereich «Portal» als Baustein von WP5 an (B-9), schreibt aber
nicht selbst.

### 3.4 Was wiederverwendet wird

| Gegenstand | Quelle | Verwendung |
|---|---|---|
| Lagerkunde (Nummer, Name, E-Mail, Kunde, Bereich) | Teil 1 `wms_clients` (`GL` 3.3) | Zuordnung der Konten und Einstellungen; Nummer im Systembenutzer `portal:<Nr>` (B-1) |
| Kundenartikel, Bilder, Gruppen, Kategorien, Hersteller, Bestand, reserviert, verfügbar | Teil 1 (eigener Stamm `wms_items`, `wms_item_groups`, `wms_item_categories`, `wms_manufacturers`, `wms_item_pictures`, `WK` E-1; Bestand aus `stock_balances` des Lagerkerns) | Artikel-Endpunkte (B-2) |
| Preismodell und Preisregel | Teil 1 `wms_price_*` | Preisberechnung, Preise je Artikel (B-3) |
| Lagerauftrag = Helios-Auftrag mit WMS-Teil, Monatsdossier, Kundenartikel-Positionen, Dokumente | Teil 1 über die Ports zu Auftrag und Dossier | Aufträge lesen, anlegen, ändern, löschen, Kostenstellen (B-4, B-5) |
| Druckvorlage Lieferschein WMS («Bestätigung») | Teil 2 | Bestätigungs-PDF (B-10) |
| Dossier (Nummer, Sachbearbeiter, Abschluss) | `IWarehouseNames.GetDossiersAsync` (`GP` 3.1) | Mailkopie an den Sachbearbeiter, Status «erledigt» |
| Kunde | `IWarehouseNames.GetCustomersAsync` | Anzeige im Portal (Name des Kunden) |
| Typen | Modul Stammdaten `ListTypeValues` (`H/src/Modules/Helios.Modules.SystemAdmin/Helios.Modules.SystemAdmin.Application/Types/TypeQueries.cs:101-105`) | `GET types/{group}` über Port P-WP1 |
| Kontakt eines Mitarbeitenden (E-Mail) | Modul Stammdaten `ListUserContactsByIds` (`…/Users/UserContactQueries.cs:55`) | Kopie an den Sachbearbeiter, Port P-WP2 |
| Länder | Modul Adresse `ListCountryOptions` (`H/src/Modules/Helios.Modules.Address/Helios.Modules.Address.Application/Countries/CountryOptionQueries.cs:32-33`, `LegacyId` in `CountryDtos.cs:25-28`) | Land der Adressen, Port P-WP3 |
| Passwort-Hash, Token-Hash | `IPasswordHasher` (`…SystemAdmin.Application/Identity/Abstractions.cs:50`), `Pbkdf2PasswordHasher` (600'000 Durchgänge, `…SystemAdmin.Infrastructure/Security/Pbkdf2PasswordHasher.cs:21-27`), `SessionTokens` | Vorarbeit V-P1 (8.8): nach `Helios.Shared` verschieben, damit der Bereich `Wms` dieselbe Umsetzung nutzt (erledigt, 6.6) |
| Mailversand, Hintergrunddienst, Objektspeicher, PDF | `IMailSender`, `IBackgroundRunner`, `IFileStorage` (`H/src/Helios.Shared/Helios.Shared.Application/Abstractions/IFileStorage.cs:7-38`), `IPdfRenderer` | unverändert |
| Lager (`LE`), Kundenlager (`KE`), Mietkonto (`ME`) | – | nichts; keine Tabelle, kein Vertrag dieser Bereiche wird benutzt (1.3) |

### 3.5 Funktionskatalog (E-P4)

Fest im Code (`W/Domain/Wms/Portal/PortalFunctions.cs`); «alt» = `xst_WMSContext.strMethod`. Die Beschriftung der Maske
übernimmt die Übernahme aus `strName`, sonst gilt die Spalte «Bezeichnung».

| Schlüssel | alt | Bezeichnung | Endpunkte (6.4) |
|---|---|---|---|
| `users.create` | `Register` | Benutzer anlegen | `POST users` |
| `users.edit` | `UpdateUser` | Benutzer ändern | `PUT users/{id}`, `POST users/{id}/lock`, `…/unlock`, `…/resend-invitation` |
| `users.read` | `GetUser` | Benutzer lesen | `GET users/{id}` |
| `users.list` | `GetUserList` | Benutzerliste | `GET users` |
| `roles.read` | `GetRole` | Rollen lesen | `GET roles` |
| `addresses.edit` | `EditAddress` | Adresse bearbeiten | `POST addresses`, `PUT addresses/{id}`, ~~`POST addresses/{id}/deactivate`~~ entfällt (A-154, WR-P26) |
| `addresses.read` | `GetAddress` | Adressen lesen | `GET addresses`, `GET addresses/{id}` |
| `types.read` | `GetType` | Typen lesen | `GET types/{group}` |
| `items.edit` | `EditItem` | Artikel bearbeiten | `POST items`, `PUT items/{id}`, `POST items/{id}/pictures`, `DELETE items/{id}/pictures/{pictureId}` |
| `items.read` | `GetItem` | Artikel lesen | `GET items`, `GET items/{id}`, `GET items/{id}/pictures/{pictureId}` |
| `itemgroups.edit` | `EditItemGroup` | Artikelgruppe bearbeiten | `POST item-groups`, `PUT item-groups/{id}` |
| `itemgroups.read` | `GetItemGroup` | Artikelgruppen lesen | `GET item-groups` |
| `itemcategories.edit` | `EditItemCategory` | Kategorie bearbeiten | `POST item-categories`, `PUT item-categories/{id}` |
| `itemcategories.read` | `GetItemCategory` | Kategorien lesen | `GET item-categories` |
| `manufacturers.edit` | `EditManufacturer` | Hersteller bearbeiten | `POST manufacturers`, `PUT manufacturers/{id}` |
| `manufacturers.read` | – (neu; alt über `EditManufacturer`) | Hersteller lesen | `GET manufacturers` |
| `prices.calculate` | `GetItemPrice` | Preis berechnen | `POST prices/calculate` |
| `orders.edit` | `EditOrder` | Auftrag erfassen und ändern | `POST orders`, `PUT orders/{id}` |
| `orders.read` | `GetOrder` | Aufträge lesen | `GET orders`, `GET orders/{id}`, `GET orders/{id}/documents/{documentId}`, `GET orders/{id}/confirmation` |
| `orders.delete` | `DeleteOrder` | Auftrag löschen | `DELETE orders/{id}` |
| `costcenters.read` | `GetCostcenter` | Kostenstellen lesen | `GET orders/cost-centers` |

Ohne Funktion (jedes angemeldete Konto): `GET me`, `PUT me`, `GET me/permissions`, `POST me/password`, Abmelden;
`GET countries` (Länderliste, A-154).
Methoden der Tabelle ohne Eintrag in dieser Liste (2 von 22, [Unbekannt]) nennt der Bericht der Übernahme und werden
nicht übernommen.

### 3.6 Zustände

| Gegenstand | Zustände und Übergänge |
|---|---|
| Konto | **eingeladen** (angelegt, kein Passwort) → **aktiv** (Passwort über Einladungslink gesetzt) ↔ **gesperrt** (von Hand; Entsperren nur intern oder durch `users.edit`) → **deaktiviert** (endgültig, nur intern wieder aktivierbar). Die Sperre nach Fehlversuchen ist zeitlich (`locked_out_until`), kein Zustand. Übernommene Konten beginnen als «eingeladen» (7.3) |
| Einmal-Link | offen → benutzt / abgelaufen / widerrufen |
| Sitzung | aktiv → beendet (Grund) |
| Benachrichtigung | offen → gesendet; offen → (nach ~~5~~ 6 Versuchen: sofort, dann nach 1, 5, 15, 60, 240 Minuten; A-154) fehlgeschlagen → von Hand «erneut senden» → offen; offen → abgebrochen (Konto deaktiviert, Lagerkunde gesperrt; Kontomails, wenn das Portal des Lagerkunden nicht freigegeben ist; offene und fehlgeschlagene Auftragsmails, wenn der Auftrag gelöscht wird; A-154). Eine Ausnahme beim Senden zählt als misslungener Versuch mit Code `exception` |

### 3.7 Indizes

`wms_portal_accounts`: eindeutig `normalized_email` (ohne gelöschte), eindeutig `legacy_identity_id` (gesetzt),
(`wms_client_id`, `status`). `wms_portal_sessions` und `wms_portal_tokens`: eindeutig `token_hash`; ~~(`account_id`,
`ended_at`)~~ Sitzungen (`account_id`, `ended_at`), Einmal-Links (`account_id`, `purpose`) gefiltert auf offene Links;
beide zusätzlich (`expires_at`) für das Aufräumen (A-154). `wms_portal_roles`: eindeutig (`tenant_id`, `number`).
`wms_portal_access`: eindeutig `wms_client_id`.
`wms_portal_permissions`: eindeutig (`access_id`, `role_id`, `function`). `wms_portal_addresses`: (`wms_client_id`,
`name`), (`wms_client_id`, `zip`), eindeutig (`wms_client_id`, `number`). `wms_portal_client_settings`: eindeutig
`wms_client_id`. `wms_portal_notifications`: (`status`, `next_attempt_at`) gefiltert `status = 1`; (`order_id`);
(`wms_client_id`, `created_at` absteigend) für die Liste der Maske (A-154).
`wms_portal_events`: (`account_id`, `at`), (`at`); eindeutig (`account_id`, `kind`, `detail`) für `order_created`,
`order_changed`, `order_deleted` (Vorgangsschlüssel, WR-P42; A-154). Dazu je Mandant die Indizes der alten Schlüssel
(`legacy_id`). `wms_order_portal_data`: siehe 3.2 (A-156).

---

## 4. Regeln

Fachregeln zu Aufträgen, Preisen, Kundenartikeln, Dossiers und Beständen gehören Teil 1; hier stehen die Regeln der
Schnittstelle und der Konten. Wo eine Regel nur weitergibt, steht «Teil 1».

### 4.1 Konten und Anmeldung

| Nr. | Regel | Beleg (Original) |
|---|---|---|
| WR-P01 | Ein Portalkonto gehört genau einem Lagerkunden und hat genau eine Portalrolle. Anmeldename ist die E-Mail, eindeutig über alle Mandanten, ohne Rücksicht auf Gross- und Kleinschreibung. Der Lagerkunde einer Anfrage kommt nur aus dem Konto, nie aus der Anfrage | Identity-Rolle = Lagerkunden-Nr., Fachrolle aus `tblUserCompany`: `OR:36-47`; `WP/usp_WEBAPI_COMM_GetRolePermission.sql:35-41`; E-Mail eindeutig: `API/ApplicationUserManager.cs:21-25` |
| WR-P02 | Anlage intern (Recht `warehouse.wms.portalaccess.edit`) oder im Portal mit `users.create`. Das Konto entsteht «eingeladen», ohne Passwort; die Einladung geht als Mail mit Einmal-Link. Wer anlegt, kennt nie ein Passwort | Original: der Anlegende setzt das Passwort (`AC:233-238`; `API/Models/RegisterBindingModel.cs:12-21`) → berichtigt |
| WR-P03 | Im Portal darf nur eine Rolle vergeben werden, deren Funktionen (für diesen Lagerkunden) eine Teilmenge der eigenen sind; das eigene Konto kann seine Rolle nicht ändern | Original: beliebige `intRoleID`, auch die Admin-Rolle 6 (`AC:251`, `AC:283`; `WP/usp_WEBAPI_USER_SaveUser.sql:129`, `:159-167`) → S11 |
| WR-P04 | Einmal-Links: 32 Byte Zufall (43 Zeichen), gespeichert nur als SHA-256; Einladung 72 Stunden, Passwort zurücksetzen 60 Minuten gültig (Einstellung); einmal benutzbar; ein neuer Link widerruft die offenen desselben Zwecks; die URL enthält nur das Token, keine E-Mail | Muster `SessionTokens.cs:11-34`; Original v2: Link mit E-Mail in der URL (`BL2:1652`) |
| WR-P05 | Passwortregeln wie für interne Konten: mindestens 12 Zeichen, höchstens 128, E-Mail nicht enthalten; Hash PBKDF2 wie Reg. A-010 | Reg. C-009, A-010; Original 6 Zeichen mit Zeichenklassen (`API/ApplicationUserManager.cs:26-33`) |
| WR-P06 | Anmeldung nur für Konten «aktiv» eines Lagerkunden mit freigegebenem Portal (`is_enabled`) und nicht gelöschtem Lagerkunden. 5 Fehlversuche in Folge sperren das Konto 15 Minuten, auch an der Anmeldung selbst; je Absender-Adresse 10 Versuche je Minute; die Meldung verrät nicht, ob es das Konto gibt. Die zeitliche Sperre gilt auf jedem Weg: `POST me/password` antwortet während der Sperre 422 `current_password`, ohne zu prüfen und ohne zu zählen; laufende Sitzungen beendet sie nicht (A-154) | Original: Sperre konfiguriert, an `/Token` unwirksam (`API/ApplicationUserManager.cs:34-36`; `API/Providers/ApplicationOAuthProvider.cs:28`); Muster Reg. A-011, `SystemAdminApi.cs:87-107` |
| WR-P07 | Sitzung über das Cookie `__Host-helios_portal` (HttpOnly, Secure, SameSite=Strict, ohne Ablaufdatum); sie endet nach 60 Minuten ohne Aktivität, spätestens nach 12 Stunden (Einstellungen), beim Abmelden, bei Sperre, Deaktivierung, Rollen-, E-Mail- oder Passwortwechsel und wenn das Portal des Lagerkunden gesperrt wird | Original: Token 10'200 Tage bzw. global 72 h, nicht widerrufbar (`API/Startup.cs:30-31`; `AU:116`) → S5; Muster `SessionAuthentication.cs:20-57` |
| WR-P08 | «Passwort vergessen» antwortet immer gleich («Falls ein Konto besteht, wurde eine Mail gesendet»; 202); eine Mail geht nur an Konten «eingeladen» oder «aktiv», ein Konto «eingeladen» erhält statt des Rücksetz-Links eine neue Einladung; höchstens 3 Anfragen je Konto und Stunde. «Einladung erneut senden» ebenfalls höchstens 3 je Konto und Stunde (sonst 409 `status_invalid`), dazu die Begrenzung je Adresse; das Ereignis `invited` steht beim eingeladenen Konto (A-154) | Original: Token in der Antwort, 500 bei unbekannter E-Mail (`AC:134-162`, `:148-151`) → S3, WF-P19 |
| WR-P09 | Sperren, Entsperren, Deaktivieren: intern für alle Konten; im Portal mit `users.edit` nur für Konten des eigenen Lagerkunden, nie das eigene, nie das Hauptkonto. Sperre und Deaktivierung beenden alle Sitzungen und widerrufen offene Links. Mit `users.edit` ändern, sperren, entsperren und neu einladen lassen sich nur Konten, deren Rolle eine Teilmenge der eigenen Funktionen ist (wie WR-P03), sonst 403 `role_not_assignable` (A-154) | Original: im Portal keine Sperre; `tblUser.IsUserLocked` wirkt nicht auf `/Token` [Abgeleitet] |
| WR-P10 | Kontodaten (Name, Adresse, Telefon, Mobile, Sprache) ändert der Inhaber unter «Mein Konto» oder wer `users.edit` hat. Ein Wechsel der E-Mail ist ein Wechsel des Anmeldenamens: nur mit `users.edit` oder intern, beendet die Sitzungen und verlangt eine neue Einladung an die neue Adresse; das Konto steht danach wieder auf «eingeladen», nur eine geänderte Gross- und Kleinschreibung lässt es aktiv (A-154) | Original: `UpdateUser` ändert nur `tblUser.strEMail`, der Anmeldename in `AspNetUsers` bleibt (`WP/usp_WEBAPI_USER_SaveUser.sql:152`) → WF-P13 |
| WR-P11 | Mobile-Nummer in einem eigenen Feld | Original im Feld Fax (`AC:338`; `WP/usp_WEBAPI_USER_GetUser.sql:46`) |
| WR-P12 | Die Benutzerliste zeigt nur Konten des eigenen Lagerkunden ohne Hauptkonto und ohne deaktivierte; `GET users/{id}` liefert genau dieses Konto | Original: Ausblenden fest Benutzer 178, nur `IsUserOnline = 1`, Filter auf die Id auskommentiert (`WP/usp_WEBAPI_USER_GetUser.sql:52-56`) → WF-P12 |
| WR-P13 | Konten werden nicht gelöscht, nur deaktiviert (E-P8) | Original: kein Löschen |

### 4.2 Rechte

| Nr. | Regel | Beleg |
|---|---|---|
| WR-P14 | Ein Endpunkt mit Funktion ist erlaubt, wenn für (Lagerkunde des Kontos, Rolle des Kontos, Funktion) «berechtigt» gesetzt ist; fehlt die Zeile, ist er verboten (403) | `WP/usp_WEBAPI_COMM_GetRolePermission.sql:43-53`; `BL:252` |
| WR-P15 | Nur «berechtigt» wirkt. `IsReadOnly` und `IsDelete` entfallen: keine Maske zeigt sie, kein Code wertet sie aus (Lesen, Ändern und Löschen sind ohnehin eigene Funktionen) | `WCTX/ContextAccessWeb:162`, `:186`; `WP/usp_WEBAPI_COMM_GetRolePermission.sql:53`. Berichtigt `GL` 4.5 («lesen, ändern, löschen») |
| WR-P16 | Lesen schreibt nie: Fehlende Zeilen zeigt die Maske als «nicht berechtigt»; «Speichern» schreibt nur geänderte Zeilen, in einer Speicherung, mit Versionsprüfung des Kopfs (409 bei gleichzeitiger Änderung). Jede wirksame Änderung erhöht `revision` und schreibt den Kopf mit; ein Speichern ohne Änderung lässt ihn unberührt (A-154) | Original legt beim Öffnen Zeilen an (`WP/xsp_WMS_SYST_GetWMSContextAccess.sql:31-63`) |
| WR-P17 | `manufacturers.read` ist eine eigene Funktion; die Übernahme setzt sie dort, wo `EditManufacturer` berechtigt ist (gleiche Wirkung wie heute) | Original verlangt zum Lesen das Schreibrecht (`IT:777`) |
| WR-P18 | Die eigenen Rechte liest jedes angemeldete Konto (`GET me/permissions`, für die Oberfläche); die Rechte anderer Rollen sieht im Portal niemand | Original ohne Prüfung, beliebige Rolle, Vorgabe Rolle 6 (`AC:492-544`, `:520`; `WP/usp_WEBAPI_COMM_GetRolePermissionList.sql:31-44`) → S4 |
| WR-P19 | Änderungen an Rechten, Rolle, Sperre und Freigabe wirken bei der nächsten Anfrage | wie Reg. A-013 |
| WR-P20 | Portalrollen werden in der Maske «Zugriffsberechtigung Web» angelegt, umbenannt und deaktiviert; eine Rolle mit aktiven Konten wird nicht deaktiviert | Original in der Maske «Rolle» (`WCTX/Role:146`); `WP/usp_WEBAPI_COMM_GetRole.sql:20-25` |
| WR-P21 | Kein Sonderfall für einzelne Rollen- oder Lagerkunden-Nummern; die Zuordnung «303» → Rolle 3, Lagerkunde 4 ohne Benutzerprüfung entfällt | `WP/usp_WEBAPI_COMM_GetRolePermission.sql:33`, `:58-76` |
| WR-P22 | Intern: Lesen der Maske mit `warehouse.wms.portalaccess.view`, Speichern, Rollen, Konten, Einstellungen mit `.edit`, Deaktivieren eines Kontos mit `.delete` (Rechte auf dem Server, `_auftrag-bau.md` Regel 7) | Rechteschema `MenuCatalog.cs:128-160` |

### 4.3 Datenbereich des Lagerkunden

| Nr. | Regel | Beleg |
|---|---|---|
| WR-P23 | Jede Abfrage und jeder Befehl wirkt nur auf Daten des Lagerkunden des Kontos (Adressen, Konten, Artikel, Gruppen, Kategorien, Hersteller, Aufträge, Dokumente, Bilder). Eine fremde oder unbekannte Id ergibt 404, ohne Unterschied | Original prüft beim Ändern und Löschen nicht: Adresse `WP/usp_WEBAPI_ADDR_SaveAddress.sql:158`, Artikel `WP/usp_WEBAPI_ITEM_SaveItem.sql:343`, Gruppe `WP/usp_WEBAPI_ITEM_SaveItemGroup.sql:150`, Kategorie `WP/usp_WEBAPI_ITEM_SaveItemCategory.sql:145`, Hersteller `WP/usp_WEBAPI_ITEM_SaveItemManufacturer.sql:135`, Benutzer `WP/usp_WEBAPI_USER_SaveUser.sql:157`, Auftrag `WP/usp_WEBAPI_ORDE_SaveOrder.sql:694`, Löschen `BL:1380-1387` → S9 |
| WR-P24 | Die Prüfung geschieht im Server des Portals vor jedem Aufruf in Teil 1; Teil 1 prüft zusätzlich, dass Auftrag, Artikel und Bild zum übergebenen Lagerkunden gehören (B-2, B-4) | doppelte Sicherung, weil Teil 1 auch von Masken und Scanner gerufen wird |

### 4.4 Adressen

| Nr. | Regel | Beleg |
|---|---|---|
| WR-P25 | Felder: Kurzname, Name (Pflicht), Vorname, Adresszeilen 1 bis 3, Gebäude-Nr. (ganzzahlig ≥ 0, leer erlaubt), Gebäudecode, PLZ, Ort, Land, Telefon, Mobile, E-Mail, Web. Land: Auswahl aus der Länderliste (Id); ohne Angabe Schweiz. Die Länderliste liefert `GET countries` (nur Sitzung, ohne Funktion); ein unbekanntes Land ergibt 400 (A-154) | `API/Models/AddressModels.cs:5-35`; Original sucht das Land per `LIKE` im Namen, Vorgabe 756 (`WP/usp_WEBAPI_ADDR_SaveAddress.sql:81`) |
| WR-P26 | Neue Adressen sind aktiv; ~~«Löschen» heisst deaktivieren; die Suche zeigt aktive, auf Wunsch alle~~ entfällt (A-154): Das Portal löscht und deaktiviert keine Adressen (keine Fundstelle im Original, Grundsatz C-097); kein `addresses/{id}/deactivate`, kein `IncludeInactive`. Inaktiv sind nur im Altsystem gelöschte Adressen (ein späterer Lauf von `portal-addresses` deaktiviert sie, 7.3); sie fehlen in Suche und Einzelansicht, Ändern ergibt 404 | Original legt `IsActive = 0` an (`WP/usp_WEBAPI_ADDR_SaveAddress.sql:119`), wertet es aber nirgends aus (`WP/usp_WEBAPI_ADDR_GetAddress.sql:71-72`) |
| WR-P27 | Suche nach Name, Adresszeile 1, PLZ, Ort, je «enthält», mit UND verknüpft, parametrisiert; Seiten zu höchstens 200 | Original setzt die Werte in SQL-Text ein (`WP/usp_WEBAPI_ADDR_GetAddress.sql:74-89`) → S8 |
| WR-P28 | In Aufträgen wird die Adresse kopiert (Auftragsadresse), nicht verwiesen; übergeben werden alle Felder an Teil 1 (B-4). Die Zuordnung zur Etappenadresse im Original: Gebäude-Nr. → «Firma», Adresszeile 3 → «Stockwerk», Gebäudecode → «Distanz»; Helios hat dieselben Felder | `EP/usp_WMS_ORDE_SaveOrder.sql:602`, `:613-614`; `WP/usp_WEBAPI_ORDE_SaveOrder.sql:543`; `H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Domain/Orders/OrderTaskAddress.cs:87`, `:98-99` |

### 4.5 Typen, Artikel, Bilder, Gruppen, Kategorien, Hersteller

| Nr. | Regel | Beleg |
|---|---|---|
| WR-P29 | Typen nur aus freigegebenen Gruppen (Einstellung `TypeGroups`, Vorgabe: 1092 Auftragsstatus nur mit 14, 15, 21, 99; 1072 Einheiten; 1106 Adressarten); Texte in der Sprache des Kontos, ersatzweise Deutsch. Ohne Gruppe keine Antwort; eine Gruppe ausserhalb von `TypeGroups` ergibt 404 (A-154) | Original: Status-Filter `WP/usp_WEBAPI_COMM_GetTypeMaster.sql:57-61`; ohne Gruppe alle 411 Typen (`:33-37`, `:52-54`; `INV`) |
| WR-P30 | Artikel: nur ~~Kundenartikel des Lagerkunden~~ aktive Kundenartikel des Lagerkunden; ein inaktiver oder fremder Artikel ergibt auch beim Speichern und bei Bildern 404 (A-154); Filter Id, Artikel-Nr. (Anfang der Nummern und des deutschen Namens, wie Teil 1; A-154), Gruppe, Hersteller, Suchtext (Name in de, en, fr), «verfügbar» (Bestand − reserviert > 0), «reserviert» (Bestand > 0 und reserviert > 0); je Artikel Bestand, reserviert, verfügbar (Teil 1, B-2) | `WP/usp_WEBAPI_ITEM_GetItem.sql:150-165`, `:192-205`, `:250-266` |
| WR-P31 | Seiten zu höchstens 200 Zeilen (Vorgabe 100); Sortierung nur nach Artikel-Nr., Name, Gruppe, verfügbar, je auf- oder absteigend (Vorgabe Artikel-Nr. aufsteigend); Antwort typisiert mit `totalCount` | Original: Vorgaben `IT:108-140`; Sortierfeld als SQL-Text (`WP/usp_WEBAPI_ITEM_GetItem.sql:222`) → S8; Gesamtzahl in `Message`, Zahlen als Text (nach `A24` 4) |
| WR-P32 | Bilder über eigene Endpunkte: Liste der Bild-Ids mit Beschreibung und Dateiname; Abruf als Vorschau oder Original; Hochladen nur JPEG oder PNG (an den ersten Bytes erkannt), höchstens 10 MB (Einstellung; grösser: 413, A-154; Anfrage nach WR-P60); Löschen einzeln. Das Speichern eines Artikels lässt seine Bilder unberührt | Original löscht bei jedem Speichern alle Bilder und legt die mitgesandten neu an (`WP/usp_WEBAPI_ITEM_SaveItem.sql:345-346`) → WF-P14; Bilder als Base64 im JSON (`WP/usp_WEBAPI_ITEM_GetItem.sql:614`) |
| WR-P33 | Artikel anlegen und ändern mit `items.edit`; Felder nach `API/Models/ItemModel.cs:5-60` (ohne Bilder und Preise); «mit Seriennummer» nach Eingabe. Pflichtfelder, Eindeutigkeit der Artikel-Nr. je Lagerkunde und Artikelgruppe der Art «Kundenartikel» regelt Teil 1 | Original legt jeden neuen Artikel mit Seriennummer an (`WP/usp_WEBAPI_ITEM_SaveItem.sql:242`); Gruppen der Art 1 (`WP/usp_WEBAPI_ITEM_SaveItemGroup.sql:118`) |
| WR-P34 | Preise je Artikel in Liste und Einzelansicht nur, wenn der Lagerkunde «Preise anzeigen» hat | `WP/usp_WEBAPI_ITEM_GetItem.sql:131`, `:729-735`; `WCTX/CompanyDepartment:262` |
| WR-P35 | Gruppen, Kategorien, Hersteller: Listen und Bearbeiten je Lagerkunde; Namen in de, en, fr (Gruppe, Kategorie), Hersteller mit Firma, Name, Adresse, Telefon, E-Mail, Web. Art, Zubehör und «bestellbar» der Gruppe ändert das Portal nicht; der Kanton des Herstellers wird nicht gespeichert; das Land des Herstellers wird wie bei Adressen geprüft (unbekannt 400, leer Schweiz) (A-154) | `API/Models/ItemGroupModel.cs`, `ItemCategoryModel.cs`, `ManufacturerModel.cs`; `WP/usp_WEBAPI_ITEM_GetItemGroup.sql:53-59`, `…GetItemCategory.sql:49-56`, `…GetItemManufacturer.sql:55-58` |

### 4.6 Preise

| Nr. | Regel | Beleg |
|---|---|---|
| WR-P36 | `POST prices/calculate` mit Adresse von und nach (PLZ, Ort, Adresszeile 1) und Positionen (Positions-Nr. eindeutig, Artikel, Menge > 0, Auftragsart); Antwort je Position Preis und Betrag. Die Rechenregel gehört Teil 1 (B-3); Artikel nur des Lagerkunden. Doppelte Positions-Nr. ergibt 400; höchstens 1'000 Positionen (A-154) | `API/Models/ItemPriceRequestModel.cs:5-20`, `ItemPricePositionsModel.cs:3-12`; Original rechnet mit fester Distanz (1, Lagerkunde 10: 4) und ignoriert die Adressen (`WP/usp_WEBAPI_ITEM_GetItemPrice.sql:94-96`), verbindet nur über die Positions-Nr. (`:186-187`) → WF-P21 |
| WR-P37 | Der Preis eines Auftrags wird immer auf dem Server bestimmt; ein vom Portal gesandter Preis wird nicht angenommen | Original rechnet ebenfalls neu (`WP/usp_WEBAPI_ORDE_SaveOrder.sql:260-262`); Teil 1 |

### 4.7 Aufträge (Schnittstelle)

| Nr. | Regel | Beleg |
|---|---|---|
| WR-P38 | Lesen: Aufträge des Lagerkunden; Filter Auftrags-Nr., Etappen-Nr., Portalstatus, Ausführungsdatum, Titel, Kunden-Referenz, Auftragsdatum, Kostenstelle, Kontaktperson, Kontakt-E-Mail, Name der Adresse 1 bzw. 2 (je «enthält»); Seiten ≤ 200 (Vorgabe 100); Sortierung nach Ausführungsdatum, Auftrags-Nr., Titel (Vorgabe Titel aufsteigend wie Original). Sortierfelder `title`, `executionDate`, `orderNumber`, ein anderes ergibt 400 (A-154); gefiltert und sortiert wird in der Datenbank über die Portaldaten `wms_order_portal_data` (3.2; A-156) | `API/Models/OrderRequestModel.cs:6-43`; `WP/usp_WEBAPI_ORDE_GetOrder.sql:105-212`; Vorgabe-Sortierung nach `A24` 2.5; im SQL ist die Sortierung auskommentiert (`:259-263`) |
| WR-P39 | Portalstatus je Auftrag (Etappe 1): **99 erledigt**, wenn das Dossier ein Abschlussdatum vor heute hat; sonst **21 bestätigt**, wenn die Etappe in der Disposition angezeigt wird und ihr Status < 22 ist; sonst der Status der Etappe (14 Reservation, 15 erfasst, sonst Wert unverändert). Das Original zeigt 99 nur beim Filter 99, Helios immer. Filter ohne Status: alle; Filter 99: nur erledigte; Filter 14: auch Aufträge abgeschlossener Dossiers; andere Filter: nur nicht erledigte. Umsetzung im Kern (A-156, A-161): 99 gilt auch für Reservationen; das Abschlussdatum kommt je Dossier einmal über `IWarehouseNames`; Filter 14 sieht vom Abschlussdatum ab, solche Reservationen erscheinen mit 99 (`MatchesStatus` in `WmsPortalOrderDirectory`); mit Status-Filter prüft der Kern höchstens 10'000 Zeilen; Etappen gelöschter Aufträge erscheinen nicht | `WP/usp_WEBAPI_ORDE_GetOrder.sql:140-151`, `:188`, `:223`, `:324-344`; Abschlussdatum = `dtmFirstWorkingDate` (`H/docs/geschaeft/dossier-entwurf.md:174`) |
| WR-P40 | Erfassen: Status 14 (Reservation) oder 15 (Auftrag); Ändern: zusätzlich 99 = «Status nicht ändern»; erlaubt ist 14 → 15; jeder andere Wert wird mit 422 abgelehnt. Beim Ändern ersetzt WP4 die 99 durch den aktuellen Status der Etappe (A-154); der Kern speichert 99 nie und lehnt jeden anderen Wechsel mit `wms.portal_order.status_invalid` ab. Der Auftrag kennt 14 nicht: eine Reservation ist eine Etappe mit Status 15 und Name «Reservation», die Portaldaten halten 14 als gewünschten Status, das Portal zeigt 14, solange die Etappe auf 15 steht; beim Wechsel 14 → 15 fällt der Name «Reservation» weg, ein anderer Etappenname bleibt (A-156) | Original speichert den Status des Portals ungeprüft, seit 02.03.2026 ausser 99 (`WP/usp_WEBAPI_ORDE_SaveOrder.sql:355`, `:680`) |
| WR-P41 | Ob ein Auftrag geändert oder gelöscht werden darf, entscheidet Teil 1 (Original: Ändern gesperrt ab «in Disposition angezeigt», Löschen nur mit allen Etappen < 17); die Schnittstelle antwortet bei Ablehnung 409 mit dem Grund und sendet keine Mail. 409 gibt es nur für Sperren (Liste `LockRules` in `WmsPortalOrderIntake`: Auftrag oder Etappe nicht änderbar bzw. nicht löschbar, WMS-Etappe abgeschlossen, Dossier gesperrt oder gelöscht, Kunde gesperrt, Position verrechnet, Etappe fehlt) mit `warehouse.wms.order.not_changeable` bzw. `not_deletable`; Eingabefehler wie `order.wms.date_after_closing` bleiben Regelfehler, wie der Auftrag sie meldet (A-156) | `EP/usp_WMS_ORDE_SaveOrder.sql:264-266`; `EP/usp_ORDE_DeleteOrderWithoutReference.sql:48`; im Original folgt trotzdem Erfolg und Mail (WF-P01, WF-P02) |
| WR-P42 | Jede schreibende Auftragsanfrage trägt die Kopfzeile `Idempotency-Key` (GUID); Teil 1 erhält ihn als Vorgangsschlüssel; dieselbe Anfrage zweimal ergibt einen Auftrag bzw. eine Änderung, die zweite Antwort gleicht der ersten. Umsetzung: WP4 hält den Schlüssel 7 Tage im Protokoll (`detail` = `op:<Schlüssel>`, eindeutiger Index 3.7; keine eigene Tabelle, A-154); der Kern erhält ihn als `WmsOrderOrigin.OperationId` (= `RequestId` des Lagerauftrags), derselbe Schlüssel eines anderen Kontos ergibt 409 (A-156) | [Abgeleitet] heute entstehen bei doppeltem Absenden zwei Aufträge (kein Schutz in `BL:893-1001`) |
| WR-P43 | Kostenstellen: die bisher verwendeten «internen Kostenstellen» der Aufträge des Lagerkunden, ohne leere, ohne Doppel, sortiert; gelesen aus den Portaldaten (`cost_center`, voller Wert, WR-P63), höchstens 1'000 (A-156) | `WP/usp_WEBAPI_ORDE_GetCostcenter.sql:29-35`; Feld in Helios `InternalCostCenter` (`H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Domain/Orders/OrderHeaderData.cs:106-107`) |
| WR-P44 | Positionen nennen den Artikel über Id **oder** Artikel-Nr.; Menge > 0, Dauer ≥ 0, Auftragsart, Raum (Text). Die Artikel-Nr. ersetzt den Sonderweg eines Lagerkunden | Original: nur für Lagerkunde `20004053` steht die Artikel-Nr. im Feld «Raum» (`WP/usp_WEBAPI_ORDE_SaveOrder.sql:264-290`); `API/Models/OrderDetail.cs:5-17` |
| WR-P45 | Dokumente zum Auftrag: höchstens 10 je Anfrage, je höchstens 10 MB, PDF, JPEG oder PNG (an den ersten Bytes erkannt); Ablage an der Etappe über Teil 1; Abruf einzeln. Dokumente kommen als Base64 im JSON; eine zu grosse Datei ergibt 413 «Die Datei ist zu gross.» statt 422 (A-160). Im Kern (A-156): Anhänge werden angefügt, gleicher Name mit gleichem SHA-256 wird übersprungen, höchstens 100 je Auftrag (`wms.portal_order.too_many_documents`), Titel = Dateiname; im Portal nicht entfernbar; Portalanhänge (Art 2) gehen nie ins Archiv. Das Portal zeigt vorerst nur Portalanhänge; die Leseseite des Archivs folgt mit W7 (A-161) | Original: Base64-Text ohne Grenze, Anfragen bis 3 GB (`API/Models/OrderDocument.cs:5-11`; nach `A24` 1) |
| WR-P46 | Texte: «Beschreibung» → Instruktion der Etappe; «Bemerkungen» → Bemerkungen; beim Lesen kommen sie unverändert zurück. Die Zuordnung zu den Feldern des Auftrags regelt Teil 1 (B-4); das Original schreibt «Umfang» = Titel + Zeilenumbruch + Bemerkungen und liefert dieses Feld beim Lesen als «Bemerkungen». Umsetzung (A-156, A-161): der Kern schreibt den Umfang der Etappe wie das Original, gelesen werden Beschreibung und Bemerkungen aber aus den Portaldaten, darum wachsen sie nicht; die internen Notizen des Auftrags erhalten die Bemerkungen nur bei Portalaufträgen. Übernommene Aufträge: Bemerkungen ohne vorangestellten Titel (7.6, A-163) | `EP/usp_WMS_ORDE_SaveOrder.sql:508`, `:520`, `:746`; `WP/usp_WEBAPI_ORDE_SaveOrder.sql:463-466`, `:369`; `WP/usp_WEBAPI_ORDE_GetOrder.sql:236-237` → WF-P07 |
| WR-P47 | Zeilenumbrüche bleiben unverändert; leere Daten bleiben leer | Original: `\n` → Zeichenfolge `\n\r` und zurück, Leerdatum 01.01.1900 (`OR:48-70`; `WP/usp_WEBAPI_ORDE_SaveOrder.sql:218-225`) |
| WR-P48 | Ein Portalauftrag ist ein Helios-Auftrag mit Herkunft «Portal» und dem anlegenden Konto (B-4); in Masken und Listen des Auftrags erscheint als Bearbeiter der Portal-Systembenutzer `portal:<Lagerkunden-Nr.>` (E-P6) | `GL` 4.5 Abgrenzung |
| WR-P62 | Annahme und Verzeichnis der Portalaufträge laufen über den Kern (`IWmsPortalOrderIntake`, `IWmsPortalOrderDirectory`, umgesetzt in `W/Application/Wms/Orders/Portal/`); die Portaldaten je Auftrag stehen in `wms_order_portal_data` (3.2), Etappe 1 ist die Etappe des Portals, ohne Zeile sieht das Portal den Auftrag nicht. Das Dossier muss zum Kunden gehören (`wms.order.dossier_not_of_customer`). Beim Ändern leert der Kern wie das Original «Datum bis», «Zeit bis», «Text», «Hilfsmaterial» und «Verpackung» der Etappe. Der Portal-Systembenutzer braucht dafür `project.dossiers.edit` (`ModulePermissions`, B-7) (A-156) | Kopie in der WMS-Datenbank: `WP/usp_WEBAPI_ORDE_GetOrder.sql:178-213` |
| WR-P63 | Kontakt (Person, Telefon, Mobile, E-Mail) und Kostenstelle stehen im Auftragskopf (Kontakt 1, Telefon 1, Mobile, E-Mail, interne Kostenstelle bis 50 Zeichen) **und** voll in den Portaldaten (bis 200); die Kunden-Referenz hält das Portal bis 200 Zeichen, der Auftrag gekürzt auf 100. Ändern aus dem Portal lässt die Kontaktperson (Kontakt-Id) des Auftrags stehen (A-161) | `OrderWmsOffers.cs` (`Fit`); `OrderEntry.CustomerReferenceMaxLength` |
| WR-P64 | Kopfänderungen in der Maske «Auftrag» (Titel, Auftragsdatum, Kunden-Referenz, Kontakt, Kostenstelle) führt der Auftrag über den Port `IOrderWmsHeadSync.HeadChangedAsync(before, after)` in die Portaldaten nach. Das Lager speichert vor dem Auftrag, ohne gemeinsame Transaktion; ein Konflikt am Auftrag ergibt dessen 409. Ein in der Maske unverändertes Feld lässt den Portalwert stehen, wenn er länger ist und mit dem Auftragswert beginnt oder das Feld im Auftrag leer ist; ein in der Maske geleertes Feld wird auch im Portal leer. Adressen, Ausführungsdatum und -zeit der Etappe 1 aus der Maske werden noch nicht nachgeführt (folgt mit W7) (A-161) | `H/src/Modules/Helios.Modules.Order/…/Integration/Wms/OrderWmsHeadSync.cs` |

### 4.8 Bestätigungen und Mails

| Nr. | Regel | Beleg |
|---|---|---|
| WR-P49 | «Sofort! » vor Betreff und Text, wenn das Ausführungsdatum der Etappe heute ist (Schweizer Zeit), **einmal**. Ein Titel mit Zeilenumbruch oder Steuerzeichen ergibt beim Erfassen und Ändern 422; der Betreff ist einzeilig, höchstens 255 Zeichen; die Dossier-Nr. steht formatiert (A-154) | `BL:912-915`; doppelt im Betreff der Änderungsbestätigung (`BL:1172`, `:1179`) → WF-P06 |
| WR-P50 | Nach erfolgreichem Erfassen oder Ändern entstehen in derselben Speicherung zwei Benachrichtigungen: (a) **Bestätigung** mit PDF an «E-Mail für Bestätigung» des Lagerkunden, ersatzweise an die Disposition (Einstellung `DispositionMail`), Kopie an die Kontakt-E-Mail des Auftrags; (b) **Hinweis** an die Disposition, Kopie an den Sachbearbeiter des Dossiers (über `IPortalStaffDirectory`). `IMailSender` kennt keine Kopie: die Kopie-Empfänger gehen mit in «An» (A-154) | `BL:953-992`, `:1186-1202`, `:1251-1284`; Sachbearbeiter `EP/usp_WMS_ORDE_SaveOrder.sql:1036` |
| WR-P51 | Nach dem Löschen: **Löschmeldung** an «E-Mail für Bestätigung», ersatzweise Disposition, Kopie an Sachbearbeiter und Kontakt-E-Mail; neu zusätzlich als Hinweis an die Disposition. Gebaut als eine Mail an die Empfänger der Bestätigung und immer an die Disposition; offene und fehlgeschlagene Mails des gelöschten Auftrags werden abgebrochen (A-154) | `BL:1393-1473`; im Original erfährt die Disposition vom Löschen nur, wenn der Lagerkunde keine Adresse hat (A-P07) |
| WR-P52 | Varianten: neu, Änderung, Reservation (Status 14 bei Neu **und** Änderung); Betreff, Text und Dateiname nach 2.6, Firmenname im Dateinamen aus der Firma statt fest «Welti-Furrer». Gebaut mit vierter Variante «Reservation geändert» (`ReservationChange = 4`, Wahl `PortalNotificationVariants.For(taskStatus, isNew)`): Betreff «Anpassung Reservation Bestätigung …», Dateiname «Aenderungsbestaetigung», PDF der Art «Änderung»; die Löschmeldung einer Reservation heisst «Reservation». Dateiname aus `WmsPdf.FileName`, Firma aus dem Briefkopf (A-154) | `BL:963-986`, `:1103-1120`, `:1172-1180`; Reservation beim Neu nicht erkannt (`BL:981` nur im Zweig «Änderung») → WF-P05; Löschmeldung nie «Reservation» (`BL:1358`, `:1424`) → WF-P04 |
| WR-P53 | Text der Bestätigung = «Text für E-Mail Bestätigung» des Lagerkunden; fehlt er, ein kurzer fester Text mit Auftrags-Nr. und Titel | `WP/usp_WEBAPI_ORDE_GetOrderTaskID.sql:27-30` (Ersatztext mit falschem Schlüssel `:28` → WF-P08) |
| WR-P54 | Das PDF erzeugt der Versanddienst beim Senden mit der Vorlage von Teil 2 (Variante «Bestätigung», `IsDelivery = 0`); scheitert es, wird die Bestätigung wiederholt, der Hinweis an die Disposition geht unabhängig davon | `BL:1035-1041`, `:1122-1124`, `:1168-1171` |
| WR-P55 | Versand im Hintergrund: Versuch sofort, dann nach 1, 5, 15, 60 und 240 Minuten; danach «fehlgeschlagen», sichtbar im Bereich «Portal» der Maske «Lagerkunde» mit «Erneut senden»; Protokoll ohne Adressen und Inhalte. Eine Ausnahme beim Senden zählt als misslungener Versuch (Code `exception`); der Dienst `system:wms-portal-mail` hat die Rechte `warehouse.wms.portalaccess.edit`, Aufträge lesen und Lagerkunden lesen (A-154) | Original: Fehler nur in der Logdatei, verschluckt (`BL:1238-1248`, `:1281-1283`); `IMailSender.cs:10-17` |
| WR-P56 | Löschmeldungen und Hinweise lesen ihre Angaben aus der beim Anlegen festgehaltenen Momentaufnahme (Auftrag ist dann gelöscht) | `BL:1396-1429` liest aus der Rückgabe der Löschprozedur |
| WR-P57 | Einladungs- und Passwort-Mails: Link mit Token (erst beim Senden erzeugt, E-P5), Gültigkeit im Text; «Passwort geändert» als Hinweis an das Konto. Links `/portal/einladung?token=…` und `/portal/passwort?token=…` (`PortalCredentialLinks`); die Seiten dazu baut WP5 (W7). Ist das Portal des Lagerkunden nicht freigegeben, werden Kontomails abgebrochen (A-154) | neu (Original ohne Mail, `AC:134-162`) |

### 4.9 Betrieb, Antworten, Protokoll

| Nr. | Regel | Beleg |
|---|---|---|
| WR-P58 | Antworten: 200/201 mit Daten, leere Liste = 200; 400/422 Prüffehler als ProblemDetails mit Feld; 401 nicht angemeldet; 403 Funktion fehlt; 404 unbekannt oder fremd; 409 Regel oder Versionskonflikt; 413 zu gross; 429 zu viele Anfragen. Gebaut (A-154, A-160): 422 für Passwort, Link und WR-P40, übrige Regeln des Portals 409, bei Aufträgen 409 nur für Sperren (WR-P41); 413 `upload_too_large` kommt, bevor der Körper gelesen wird (auch bei Chunked-Übertragung); 401, 403 und 404 tragen den allgemeinen Code, der Portal-Code (`warehouse.wms.portal.*`) steht in `errors[0].rule`. Die Kopfzeile `Location` nach 201 bildet der Server aus dem Host der Anfrage (`Request.Host`); im Betrieb muss der vorgeschaltete Server den Host weitergeben (A-160) | Original 400 für «keine Daten» und «kein Recht» (nach `A24` 6); Helios `ResultProblem` (`H/src/Helios.Shared/Helios.Shared.Api/ApiController.cs:29-42`) |
| WR-P59 | Portalrouten nur unter `/api/portal/v1/**`; sie nehmen nur das Portal-Cookie an, das interne Sitzungs-Cookie wird dort nicht ausgewertet; interne Routen nehmen das Portal-Cookie nie an; über den Portal-Host (F-2) sind nur Portalrouten und die Portal-Oberfläche erreichbar | `SystemAdminApi.cs:81-85` (Vorgabeschema, Rückfallregel) |
| WR-P60 | Grösse des Anfragekörpers: ~~25 MB für Aufträge mit Dokumenten und für Bilder~~ Bild hochladen, Auftrag erfassen und Auftrag ändern nach der Einstellung `MaxRequestMegabytes` (Vorgabe 25, mindestens `MaxUploadMegabytes`, höchstens 100; `PortalUploadLimitAttribute` und `PortalRequestLimitFilter` in `W/Api/Wms/Portal/Accounts/PortalRequestLimits.cs`), sonst 1 MB (`[RequestSizeLimit]`). Grösser: 413 `upload_too_large` mit Regel WR-P60 und «Die Anfrage ist zu gross.»; eine einzelne zu grosse Datei bleibt WR-P45 bzw. WR-P32 «Die Datei ist zu gross.». Interne Routen antworten auf eine zu grosse Anfrage ebenfalls 413 statt 500 (`ExceptionHandlerOptions.StatusCodeSelector` in `Helios.Shared.Api/ApiController.cs`) (A-160) | Original 3 GB (nach `A24` 1) |
| WR-P61 | Protokoll (`wms_portal_events`): Anmeldung, Fehlversuch, Sperre, Einladung, Passwort gesetzt, Konto geändert, Rechte geändert, Auftrag erfasst/geändert/gelöscht, Mail fehlgeschlagen; nie Passwort, Token oder Inhalte; Aufbewahrung 365 Tage, Sitzungen 90 Tage (Einstellungen); dazu das strukturierte Protokoll des Hosts mit Korrelations-Id | Original: Klartextpasswort in `xsWMSApiUserRegister.log` (`AC:585`) → S2 |

### 4.10 Sicherheitsmängel (nicht übernommen)

| Nr. | Mangel | Beleg | Nachbau |
|---|---|---|---|
| S1 | anonyme Master-Registrierung `nretnIretsigeR` | `AC:567-631` | entfällt; Hauptkonto lädt intern ein (WR-P02) |
| S2 | Passwort im Klartext im Log | `AC:585` | WR-P61 |
| S3 | Reset-Token in der Antwort | `AC:134-162` | WR-P08, Mail-Link |
| S4 | `RegisterIntern`, `GetRolePermissionList` ohne Recht, `LoginPost` ohne Lagerkunden-Prüfung | `AC:546-565`, `:520`; `AU:128-146` | entfallen bzw. WR-P18 |
| S5 | Token praktisch unbefristet, nicht widerrufbar, HTTP erlaubt | `API/Startup.cs:30-31` | WR-P07; nur HTTPS (HSTS, `H/src/Helios.Api/Program.cs:113-116`) |
| S6 | detaillierte Fehlerseiten | nach `A24` 3.3 | ProblemDetails ohne Ausnahme-Text (`Program.cs:110`) |
| S7 | Master-Passwort aus Stammdaten ableitbar | `CDM:111` (nicht wiedergegeben) | kein Master-Konto mit Passwort (7.3) |
| S8 | SQL-Injektion: Adresssuche und Sortierfeld der Artikel | `WP/usp_WEBAPI_ADDR_GetAddress.sql:74-89`; `WP/usp_WEBAPI_ITEM_GetItem.sql:222`, `:325`, `:425` | parametrisiert, Sortierung aus fester Liste (WR-P27, WR-P31) |
| S9 | fremde Adressen, Artikel, Gruppen, Kategorien, Hersteller, Benutzer und Aufträge über die Id ändern bzw. löschen | 4.3 WR-P23 | WR-P23, WR-P24 |
| S10 | `/Token` ist anonym und umgeht die Mastertoken-Prüfung von `Login` | `API/Startup.cs:27`; `API/Providers/ApplicationOAuthProvider.cs:51-58`; `AU:69-102` | eine Anmeldung, WR-P06 |
| S11 | Rechteausweitung: Anlegen und Ändern mit beliebiger Rolle | `AC:251`, `:283` | WR-P03 |
| S12 | gemeinsamer statischer `HttpClient` mit je Anfrage gesetzter Standard-Autorisierung bei der Anmeldung | `AU:23`, `:150-153` | entfällt (keine interne HTTP-Schleife) [Abgeleitet: parallele Anmeldungen teilen die Kopfzeile] |

### 4.11 Vermutete Fehler des Originals (aus dem Code gelesen, nicht an Daten geprüft)

| Nr. | Befund | Fundstelle | Nachbau |
|---|---|---|---|
| WF-P01 | Die Änderungssperre im WMS prüft `IsShowInScheduling` mit der noch leeren Variable `@intOrderID` und greift nie; das ERP lehnt die Änderung ab, das WMS ändert trotzdem, Mail «Änderungsbestätigung» geht | `WP/usp_WEBAPI_ORDE_SaveOrder.sql:236-238` (Zuweisung erst `:346`, `:675`); `EP/usp_WMS_ORDE_SaveOrder.sql:264-266` | eine Prüfung in Teil 1, 409 ohne Mail (WR-P41) |
| WF-P02 | Löschen: das ERP löscht nur bei allen Etappen < 17, liefert die Auftragsdaten aber immer; die Fassade wertet das als Erfolg, löscht im WMS und meldet «gelöscht» | `EP/usp_ORDE_DeleteOrderWithoutReference.sql:48`, `:259-277`; `BL:1376-1390` | WR-P41 |
| WF-P03 | Löschen mit fremder oder ohne Referenz: im WMS wird der Auftrag mit der übergebenen Id gelöscht (ohne Prüfung des Lagerkunden), im ERP läuft die Löschung mit Id 0 und markiert Dossierschritte ohne Auftrag als gelöscht | `BL:1363-1387`; `WP/usp_WEBAPI_ORDE_GetERPOrderID.sql:38-47`; `EP/usp_ORDE_DeleteOrderWithoutReference.sql:52-60` | WR-P23 [Abgeleitet] |
| WF-P04 | Löschmeldung nie als «Reservation»: der Status bleibt fest 15 | `BL:1358`, `:1424` | WR-P52 |
| WF-P05 | Hinweis «Reservation» nur beim Ändern, nicht beim Erfassen | `BL:963-985` | WR-P52 |
| WF-P06 | «Sofort!» doppelt im Betreff der Änderungsbestätigung | `BL:1172`, `:1179` | WR-P49 |
| WF-P07 | «Bemerkungen» wachsen bei jedem Ändern um den Titel: Lesen liefert «Umfang» (Titel + Bemerkungen), Speichern setzt «Umfang» = Titel + gelieferte Bemerkungen | `WP/usp_WEBAPI_ORDE_GetOrder.sql:237`; `WP/usp_WEBAPI_ORDE_SaveOrder.sql:463`, `:775` | WR-P46 |
| WF-P08 | Ersatztext der Bestätigung sucht den Lagerkunden mit der Firmen-Id | `WP/usp_WEBAPI_ORDE_GetOrderTaskID.sql:28` | WR-P53 |
| WF-P09 | Keine Transaktion: bricht das Speichern ab, bleiben die Spiegel-Trigger für diesen Benutzer abgeschaltet; `xst_TriggerExecution` hat 40 Zeilen | `WP/usp_WEBAPI_ORDE_SaveOrder.sql:154-157`, `:1183-1186`; `INV` | entfällt (keine Trigger, eine Speicherung je Befehl) [Abgeleitet] |
| WF-P10 | Ändern löscht im WMS alle Etappen, Adressen und Kundenartikel-Positionen und legt Etappe 1 neu an; weitere Etappen und Bezüge darauf gehen verloren | `WP/usp_WEBAPI_ORDE_SaveOrder.sql:697-711`, `:759-798` | Teil 1 ändert die bestehende Etappe (B-4) [Abgeleitet] |
| WF-P11 | Globale Temporärtabelle `##T2`: zwei gleichzeitige Auftragsabfragen stören sich | `WP/usp_WEBAPI_ORDE_GetOrder.sql:316`, `:372` | entfällt [Abgeleitet] |
| WF-P12 | «Benutzer lesen» filtert nicht nach der Id und liefert alle Benutzer des Lagerkunden; Benutzer 178 fest ausgeblendet | `WP/usp_WEBAPI_USER_GetUser.sql:52-54` | WR-P12 |
| WF-P13 | E-Mail-Wechsel ändert den Anmeldenamen nicht | `WP/usp_WEBAPI_USER_SaveUser.sql:152` | WR-P10 |
| WF-P14 | Artikel speichern ohne Fotos löscht alle Bilder | `WP/usp_WEBAPI_ITEM_SaveItem.sql:345-346` | WR-P32 |
| WF-P15 | Neue Adressen werden inaktiv angelegt | `WP/usp_WEBAPI_ADDR_SaveAddress.sql:119` | WR-P26 |
| WF-P16 | Fehlt die Feldauswahl `Attributes`, endet `GetItem`/`GetOrder` mit einer Null-Referenz | `IT:100`; nach `A24` 4 | keine Feldauswahl (WR-P31) |
| WF-P17 | Ein anderer Lagerkunde kann über `EditOrder` mit fremder Id den WMS-Auftrag überschreiben; das ERP legt dabei einen neuen Auftrag an, weil die ERP-Id dann 0 ist | `WP/usp_WEBAPI_ORDE_GetERPOrderID.sql:38-47`; `WP/usp_WEBAPI_ORDE_SaveOrder.sql:675-694`; `EP/usp_WMS_ORDE_SaveOrder.sql:262-263`, `:288` | WR-P23 [Abgeleitet] |
| WF-P18 | Die Bestätigung geht nur, wenn das PDF gelang; Fehler des PDF bleiben unbemerkt | `BL:1160-1171` | WR-P54, WR-P55 |
| WF-P19 | «Passwort vergessen» mit unbekannter E-Mail endet mit HTTP 500 | `AC:148-149` | WR-P08 |
| WF-P20 | Preisberechnung: verbunden wird nur über die Positions-Nr.; doppelte Nummern vermischen Artikel | `WP/usp_WEBAPI_ITEM_GetItemPrice.sql:181-187` | WR-P36 (Nummer eindeutig) |
| WF-P21 | Fest codierte Benutzer, Bereiche und Lagerkunden: Benutzer 669 (ERP), 262 (Lagerkunde 8), 1 (PDF, Löschen), Bereich 301/Sparte 3, Distanz für Lagerkunde 10 | `EP/usp_WMS_ORDE_SaveOrder.sql:194`, `:247-248`; `WP/usp_WEBAPI_ORDE_SaveOrder.sql:363`; `BL:1040-1041`, `:1372-1373`; `WP/usp_WEBAPI_ITEM_GetItemPrice.sql:95-96` | Einstellungen bzw. Stammdaten in Teil 1 (B-4, B-3) |

### 4.12 Reine, getestete Funktionen (WP1, `W/Domain/Wms/Portal/Rules/`)

Namensraum `Helios.Modules.Warehouse.Domain.Wms.Portal.Rules`; ohne Datenbank, je mit Tests in `TW/Wms/Portal/Domain/`.
Gebaut in drei Dateien (A-154): `PortalAccessRules.cs` (Passwort, Anmeldung, Sitzung, Token, Rechte), `PortalOrderRules.cs`
(Status, Varianten, Mailtexte), `PortalNotificationRules.cs` (Wiederholung, Typengruppen); die Domäne liefert
`PortalResult` statt `Result`.

```csharp
public static class PortalPasswordRules { public static string? Check(string? password, string email, int minLength); }          // WR-P05
public static class PortalSignInRules
{
    public static bool IsLockedOut(DateTimeOffset? lockedOutUntil, DateTimeOffset now);                                        // WR-P06
    public static (int FailedSignIns, DateTimeOffset? LockedOutUntil) AfterFailure(int failed, DateTimeOffset now, int max, TimeSpan lockout);
}
public static class PortalSessionRules
{
    public static bool IsExpired(DateTimeOffset createdAt, DateTimeOffset lastSeenAt, DateTimeOffset now, TimeSpan idle, TimeSpan absolute); // WR-P07
}
public static class PortalTokenRules { public static DateTimeOffset ExpiresAt(PortalTokenPurpose purpose, DateTimeOffset now, PortalTokenLifetimes lifetimes); } // WR-P04
public static class PortalPermissionRules
{
    public static bool IsAllowed(IReadOnlySet<string> enabledFunctions, string function);                                       // WR-P14
    public static bool CanAssignRole(IReadOnlySet<string> actorFunctions, IReadOnlySet<string> targetRoleFunctions);           // WR-P03
}
public static class PortalOrderStatus
{
    public const int Reservation = 14, Entered = 15, Confirmed = 21, Done = 99;
    public static int From(int taskStatus, bool isShownInScheduling, DateOnly? dossierClosingDate, DateOnly today);             // WR-P39
    public static PortalResult Validate(int requested, bool isNew, int currentTaskStatus);                                     // WR-P40 (A-154: PortalResult)
}
public static class PortalNotificationVariants                                                                                   // WR-P52 (A-154)
{
    public static PortalNotificationVariant For(int taskStatus, bool isNew);
    public static bool IsReservation(this PortalNotificationVariant variant);  public static bool IsChange(this PortalNotificationVariant variant);
}
public static class PortalMailTexts
{
    public static string ConfirmationSubject(PortalNotificationVariant variant, string orderNumber, string title, bool urgent); // WR-P49, WR-P52
    public static string DispositionSubject(PortalNotificationVariant variant, string orderNumber, bool urgent);
    public static string DeletionSubject(string orderNumber, string title, bool urgent);
    public static string DeletionSubject(PortalNotificationVariant variant, string orderNumber, string title, bool urgent);     // A-154
    public static string ConfirmationFileName(PortalNotificationVariant variant, string companyName, DateOnly date, string orderNumber, int taskNumber);
}
public static class PortalNotificationRules { public static DateTimeOffset? NextAttempt(int attempts, DateTimeOffset now); }  // WR-P55
public static class PortalTypeGroups { public static bool IsAllowed(IReadOnlyDictionary<int, int[]?> allowed, int group, int value); } // WR-P29
```

---

## 5. Abläufe

### 5.1 Lagerkunde für das Portal freischalten (intern)

1. Maske «Lagerkunde» (Teil 2), Bereich «Portal» (Baustein WP5): «Portal freigegeben», «E-Mail für Bestätigung»,
   «Text für E-Mail Bestätigung», «Preise anzeigen»; Speichern → `PUT api/v1/warehouse/wms/portal/clients/{clientId}/settings`
   (Recht `warehouse.wms.portalaccess.edit`).
2. «Hauptkonto einladen» (ersetzt Token «Erstellen», `WCTX/CompanyDepartment:237-239`): E-Mail (Vorgabe: E-Mail des
   Lagerkunden), Name, Rolle → Konto «eingeladen» mit `is_main_account`, Benachrichtigung «Einladung» in derselben
   Speicherung, Protokoll `invited`.
3. Weitere Konten: «Konto einladen» in derselben Liste; oder der Lagerkunde selbst (5.5).

### 5.2 Einladung annehmen

1. Die Mail enthält `https://<Portal-Host>/portal/einladung?token=…` (Gültigkeit im Text).
2. Die Oberfläche prüft das Token (`POST api/portal/v1/auth/invitation/check`: gültig, E-Mail maskiert, Ablauf), zeigt
   die Passwortregeln; `POST auth/invitation/accept` mit Token und Passwort: Link einmal benutzt, Konto «aktiv»,
   `password_changed_at`, Protokoll `password_set`; danach angemeldet (neue Sitzung, Cookie).
3. Abgelaufen oder benutzt: Meldung «Link ungültig»; neuer Link intern oder durch `users.edit` («Einladung erneut senden»).

### 5.3 Anmelden, Sitzung, Abmelden

1. `POST auth/sign-in` (E-Mail, Passwort): Begrenzung je Adresse (WR-P06); Konto aktiv, Lagerkunde freigegeben, nicht
   zeitlich gesperrt, Passwort passt → Fehlversuche 0, neue Sitzung (Token im Cookie, Hash in `wms_portal_sessions`),
   `last_sign_in_at`, Protokoll `sign_in`; sonst Fehlversuch zählen, ab 5 sperren, einheitliche Meldung, Protokoll
   `sign_in_failed` bzw. `locked_out`.
2. Jede Anfrage: das Portal-Schema liest das Cookie, prüft Sitzung (WR-P07), Konto, Lagerkunde; setzt den Portal-Kontext
   (Konto, Lagerkunde, Rolle, Funktionen) und den Portal-Systembenutzer (E-P6); `last_seen_at` wie die interne Sitzung.
3. `GET auth/session` liefert Konto, Lagerkunde (Nummer, Name), Sprache, Funktionen, Ablauf; zählt nicht als Aktivität.
4. `POST auth/sign-out`: Sitzung beendet (`signed_out`), Cookie gelöscht.

### 5.4 Passwort vergessen, Passwort ändern

1. `POST auth/password-reset` (E-Mail): Begrenzung (WR-P08); passendes Konto → Benachrichtigung «Passwort zurücksetzen»
   (Konto «eingeladen»: neue Einladung, A-154); immer dieselbe Antwort 202; Protokoll `password_reset_requested` nur bei
   Treffer.
2. Der Versanddienst erzeugt beim Senden den Link `https://<Portal-Host>/portal/passwort?token=…` (60 min) und widerruft
   ältere Links (A-154).
3. `POST auth/password-reset/confirm` (Token, Passwort): Passwort gesetzt, alle Sitzungen beendet (`password_changed`),
   Benachrichtigung «Passwort geändert», Protokoll.
4. `POST me/password` (bisheriges und neues Passwort): wie 3, die laufende Sitzung bleibt.

### 5.5 Benutzer verwalten im Portal

- Liste (`users.list`), Einzelansicht (`users.read`), Rollen (`roles.read`).
- «Benutzer anlegen» (`users.create`): E-Mail, Name, Adresse, Telefon, Mobile, Sprache, Rolle (WR-P03) → Konto
  «eingeladen», Einladung (5.2).
- «Benutzer ändern» (`users.edit`): Felder und Rolle (WR-P03, WR-P10); «Sperren»/«Entsperren» (WR-P09); «Einladung erneut
  senden» für «eingeladen».
- «Mein Konto» (ohne Funktion): eigene Kontaktdaten, Sprache, Passwort.

### 5.6 Konten intern verwalten

Bereich «Portal» der Maske «Lagerkunde» (WP5, `warehouse.wms.portalaccess.*`): Liste der Konten (Name, E-Mail, Rolle,
Status, letzte Anmeldung, Hauptkonto) mit «Konto einladen», «Einladung erneut senden», «Rolle ändern», «Sperren»,
«Entsperren», «Deaktivieren» (`.delete`), «Reaktivieren» (`.edit`), «Ereignisse» (letzte 100 des Kontos);
darunter «Benachrichtigungen» (offen und fehlgeschlagen) mit «Erneut senden» und «Abbrechen»; «Einladungen an alle
übernommenen Konten senden» (Stichtag, 5.12).

### 5.7 Rechte pflegen (Maske «Zugriffsberechtigung Web»)

Aufbau wie das Original (2.4; `_auftrag-bau.md` Regel 8): oben «Lagerkunde» (Filter), Reiter «Anwendung» (links
Funktionen, rechts Rollen mit «Berechtigt») und «Rolle» (links Rollen, rechts Funktionen mit «Berechtigt»), Speichern,
Abbrechen. Zusatz im Reiter «Rolle» unter der Liste: «Neue Rolle», «Umbenennen», «Deaktivieren» (WR-P20). Laden:
`GET api/v1/warehouse/wms/portal/access?clientId=…` (Matrix, Version); Speichern:
`PUT …/access/{clientId}` mit geänderten Zellen und Version (WR-P16); Protokoll `permissions_changed`.

### 5.8 Artikel im Portal

Liste mit Filter, Seiten, Sortierung, Vorschaubild, Bestand, reserviert, verfügbar (und Preisen, WR-P34); Einzelansicht
mit allen Feldern und Bildern; «Neu», «Speichern» (`items.edit`); Bilder hinzufügen und entfernen; Gruppen, Kategorien,
Hersteller in eigenen kleinen Listen.

### 5.9 Preis berechnen

Im Auftragsformular nach Wahl der Adressen und Positionen: `POST prices/calculate` (WR-P36); die Oberfläche zeigt je
Position Preis und Betrag und die Summe; gespeichert wird der Preis von Teil 1 (WR-P37).

### 5.10 Auftrag erfassen, ändern, löschen

1. **Erfassen** (`orders.edit`): Titel, Auftragsdatum, Status (Auftrag/Reservation), Kunden-Referenz, Kostenstelle
   (Auswahl aus `GET orders/cost-centers` oder frei), Kontakt (Person, Telefon, Mobile, E-Mail), Ausführungsdatum und
   -zeit, Beschreibung, Bemerkungen; Adressen (Abhol- und Lieferadresse aus dem Adressbuch oder frei, mit Gebäude-Nr.);
   Positionen (Artikel aus der Liste, Menge, Dauer, Auftragsart, Raum); Dokumente.
2. Server: Funktion, Prüfungen (WR-P40, WR-P44, WR-P45), Isolation (WR-P23), Vorgangsschlüssel (WR-P42) →
   `IWmsPortalOrderIntake.CreateAsync` (Teil 1, B-4): Helios-Auftrag mit Monatsdossier, Etappe, Adressen, Positionen
   (Preis vom Server), Dokumenten, WMS-Teil mit Herkunft «Portal» und Zeile in `wms_order_portal_data` (WR-P62, A-156);
   in **derselben Speicherung** des Bereichs: zwei Benachrichtigungen (WR-P50), Protokoll `order_created`. Antwort 201
   mit Auftrags-Id, Auftrags-Nr., Dossier-Nr., Portalstatus; `Location` aus dem Host der Anfrage (WR-P58, A-160).
3. **Ändern** (`orders.edit`, Version im Körper): `UpdateAsync` (Teil 1 prüft, ob noch änderbar, WR-P41); Bestätigung
   «Änderung» bzw. ~~«Reservation»~~ «Reservation geändert» (WR-P52, A-154), Hinweis an die Disposition.
4. **Löschen** (`orders.delete`): `DeleteAsync` (Teil 1 prüft); Momentaufnahme, Löschmeldung und Hinweis (WR-P51, WR-P56).
5. **Lesen**: Liste und Einzelansicht (WR-P38, WR-P39); Dokumente einzeln (vorerst nur Portalanhänge, WR-P45, A-161);
   `GET orders/{id}/confirmation` erzeugt die Bestätigung als PDF zum Herunterladen (gleiche Vorlage, ohne Mail).
6. **Ändern in der Maske «Auftrag»**: Kopfänderungen gehen über `IOrderWmsHeadSync` in die Portaldaten (WR-P64, A-161).

### 5.11 Versand (Hintergrunddienst `PortalNotificationWorker`)

Alle 60 Sekunden (Einstellung ~~`NotificationIntervalSeconds`~~ `Notifications:IntervalSeconds`, A-154) über
`IBackgroundRunner.RunForEachTenantAsync` mit `system:wms-portal-mail` und ~~den Rechten zum Lesen der Aufträge und zum
Drucken~~ den Rechten nach WR-P55 (A-154): je offene Benachrichtigung mit fälligem
`next_attempt_at` (höchstens 50 je Lauf, älteste zuerst): Empfänger bestimmen (WR-P50, WR-P51), bei Bestätigung PDF über
Teil 2 (WR-P54), bei Einladung/Passwort Link erzeugen (E-P5), `IMailSender.SendAsync`; Erfolg → «gesendet»; Fehler →
`attempts + 1`, `next_attempt_at` nach WR-P55 oder «fehlgeschlagen» mit Protokoll `notification_failed`. Ausschalten
über `Helios:Warehouse:Wms:Portal:Notifications:Enabled` (in der Entwicklung aus, wie `OfferFollowUpWorker`). Der Wert
steht nicht in `appsettings.json`: ungesetzt ist der Dienst in der Entwicklung aus, sonst an (A-154).

### 5.12 Stichtag

1. Bis zum Stichtag läuft `wmsapi` unverändert (C-079); Helios-Portal ist gebaut, getestet, der Portal-Host ist bereit
   (F-2), aber nicht öffentlich.
2. Am Stichtag nach dem letzten Export: Übernahme 7.4 (Konten ohne Passwort, Status «eingeladen»).
3. Portal-Host öffentlich schalten; alte Hosts `wmsapi`/`testwmsapi` abschalten bzw. auf eine Hinweisseite leiten
   (Variante A) oder auf die Fassade (Variante B, 6.7).
4. Intern «Einladungen an alle übernommenen Konten senden» (je Lagerkunde oder alle): eine Benachrichtigung je Konto
   «eingeladen» ohne offene Einladung; der Versanddienst verteilt sie (F-10).

---

## 6. Schnittstellen

### 6.1 Bedarf an Teil 1 (modulinterne Verträge, ohne Port, gleiche Speicherung)

Teil 1 wird gleichzeitig entworfen; massgebend sind dessen Signaturen (`wms-kern-entwurf.md`). Abweichungen gleicht der
Koordinator ab; dieser Teil programmiert gegen die folgenden Vorschläge. Alle Verträge ändern verfolgte Entitäten des
`WarehouseDbContext` und **speichern nicht** (`GP` 1.1 Folge); Aufrufe in andere Module (Auftrag, Artikel, Dossier) macht
Teil 1 über seine Ports.

```csharp
// B-1 Lagerkunde – Vorschlag W/Application/Wms/Clients/WmsClientDirectory.cs (Teil 1)
public interface IWmsClientDirectory
{
    Task<WmsClientInfo?> GetAsync(Guid clientId, CancellationToken cancellationToken);
    Task<IReadOnlyList<WmsClientInfo>> GetManyAsync(IReadOnlyCollection<Guid> clientIds, CancellationToken cancellationToken);
    Task<WmsClientInfo?> FindByLegacyIdAsync(int legacyCompDepId, CancellationToken cancellationToken);   // Übernahme
}
public sealed record WmsClientInfo(Guid Id, int Number, string Abbreviation, string Name, string Email, Guid? CustomerId,
    Guid? DepartmentId, bool IsActive, bool IsDeleted, int? LegacyId);

// B-2 Kundenartikel, Bilder, Gruppen, Kategorien, Hersteller – Vorschlag W/Application/Wms/Items/ (Teil 1)
public interface IWmsItemCatalog
{
    Task<WmsItemPage> SearchAsync(Guid clientId, WmsItemFilter filter, int page, int pageSize, WmsItemSort sort, bool descending, CancellationToken cancellationToken);
    Task<WmsItemView?> GetAsync(Guid clientId, Guid itemId, CancellationToken cancellationToken);           // null: fremd oder unbekannt
    Task<Result<Guid>> SaveAsync(Guid clientId, Guid? itemId, uint? expectedVersion, WmsItemInput input, CancellationToken cancellationToken);
    Task<Result<Guid>> AddPictureAsync(Guid clientId, Guid itemId, WmsPictureUpload picture, CancellationToken cancellationToken);
    Task<Result> RemovePictureAsync(Guid clientId, Guid itemId, Guid pictureId, CancellationToken cancellationToken);
    Task<WmsPictureContent?> OpenPictureAsync(Guid clientId, Guid itemId, Guid pictureId, WmsPictureSize size, CancellationToken cancellationToken);
    Task<IReadOnlyList<WmsNamedEntry>> ListGroupsAsync(Guid clientId, string? search, CancellationToken cancellationToken);
    Task<Result<Guid>> SaveGroupAsync(Guid clientId, Guid? groupId, WmsNamedEntryInput input, CancellationToken cancellationToken);
    Task<IReadOnlyList<WmsNamedEntry>> ListCategoriesAsync(Guid clientId, string? search, CancellationToken cancellationToken);
    Task<Result<Guid>> SaveCategoryAsync(Guid clientId, Guid? categoryId, WmsNamedEntryInput input, CancellationToken cancellationToken);
    Task<IReadOnlyList<WmsManufacturerView>> ListManufacturersAsync(Guid clientId, string? company, CancellationToken cancellationToken);
    Task<Result<Guid>> SaveManufacturerAsync(Guid clientId, Guid? manufacturerId, WmsManufacturerInput input, CancellationToken cancellationToken);
}
public sealed record WmsItemFilter(Guid? ItemId, string? Number, Guid? GroupId, Guid? ManufacturerId, string? Search, bool OnlyAvailable, bool OnlyReserved);
public enum WmsItemSort { Number = 1, Name = 2, Group = 3, Available = 4 }
public sealed record WmsItemPage(IReadOnlyList<WmsItemView> Items, int TotalCount);
public sealed record WmsItemView(Guid Id, uint Version, string Number, string Number1, WmsTexts Name, WmsTexts Description,
    Guid? GroupId, Guid? CategoryId, Guid? ManufacturerId, decimal Volume, decimal Width, decimal Length, decimal Height,
    decimal Weight, string Color, string Material, string Owner, int UnitNumber, bool IsFifo, bool IsLot, bool HasSerialNumbers,
    decimal QuantityPerBox, decimal MinQuantity, decimal MaxQuantity, decimal InStock, decimal Reserved, decimal Available,
    IReadOnlyList<WmsPictureInfo> Pictures);
public sealed record WmsTexts(string De, string En, string Fr);
public sealed record WmsPictureInfo(Guid Id, string FileName, string Description, string ContentType, bool HasPreview);
public sealed record WmsPictureUpload(string FileName, string ContentType, string Description, byte[] Content);
public sealed record WmsPictureContent(string FileName, string ContentType, Stream Content);
public enum WmsPictureSize { Preview = 1, Original = 2 }
public sealed record WmsItemInput(string Number, string Number1, WmsTexts Name, WmsTexts Description, Guid? GroupId, Guid? CategoryId,
    Guid? ManufacturerId, decimal Volume, decimal Width, decimal Length, decimal Height, decimal Weight, string Color, string Material,
    string Owner, int UnitNumber, bool IsFifo, bool IsLot, bool HasSerialNumbers, decimal QuantityPerBox, decimal MinQuantity, decimal MaxQuantity);
public sealed record WmsNamedEntry(Guid Id, string Number, int SortOrder, WmsTexts Name);
public sealed record WmsNamedEntryInput(string Number, int SortOrder, WmsTexts Name);
public sealed record WmsManufacturerView(Guid Id, string Company, string Name, string Street, string Street2, string Zip, string City,
    string State, Guid? CountryId, string Phone, string Email, string Web);
public sealed record WmsManufacturerInput(string Company, string Name, string Street, string Street2, string Zip, string City,
    string State, Guid? CountryId, string Phone, string Email, string Web);

// B-3 Preise – Vorschlag W/Application/Wms/Pricing/ (Teil 1)
public interface IWmsPriceCalculator
{
    Task<Result<IReadOnlyList<WmsPriceLine>>> CalculateAsync(Guid clientId, WmsPriceRequest request, CancellationToken cancellationToken);
    Task<IReadOnlyList<WmsItemPrice>> ListItemPricesAsync(Guid clientId, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken);
}
public sealed record WmsPriceRequest(WmsPriceAddress From, WmsPriceAddress To, IReadOnlyList<WmsPricePosition> Positions);
public sealed record WmsPriceAddress(string Zip, string City, string Street);
public sealed record WmsPricePosition(int Position, Guid ItemId, decimal Quantity, int OrderTypeNumber);
public sealed record WmsPriceLine(int Position, Guid ItemId, decimal Price, decimal Amount);
public sealed record WmsItemPrice(Guid ItemId, string Distance, string OrderType, decimal Price);    // alt ItemPriceAllModel

// B-4 Portalauftrag schreiben – Vorschlag W/Application/Wms/Orders/ (Teil 1)
public interface IWmsPortalOrderIntake
{
    Task<Result<WmsOrderRef>> CreateAsync(Guid clientId, WmsPortalOrderInput input, WmsOrderOrigin origin, CancellationToken cancellationToken);
    Task<Result<WmsOrderRef>> UpdateAsync(Guid clientId, Guid orderId, uint expectedVersion, WmsPortalOrderInput input, WmsOrderOrigin origin, CancellationToken cancellationToken);
    Task<Result<WmsOrderRef>> DeleteAsync(Guid clientId, Guid orderId, WmsOrderOrigin origin, CancellationToken cancellationToken);
}
public sealed record WmsOrderOrigin(Guid PortalAccountId, Guid OperationId);                       // WR-P42, WR-P48
public sealed record WmsPortalOrderInput(string Title, DateOnly? OrderDate, int Status, string CustomerReference, string CostCenter,
    string ContactPerson, string ContactPhone, string ContactMobile, string ContactEmail, DateOnly? ExecutionDate, TimeOnly? ExecutionTime,
    string Description, string Remarks, IReadOnlyList<WmsPortalOrderAddress> Addresses, IReadOnlyList<WmsPortalOrderLine> Lines,
    IReadOnlyList<WmsPortalOrderDocument> Documents);
public sealed record WmsPortalOrderAddress(int Kind, int SortOrder, Guid? AddressBookId, int? BuildingNumber, string Name, string FirstName,
    string AddressLine1, string AddressLine2, string AddressLine3, string BuildingCode, string Zip, string City, Guid? CountryId,
    string Phone, string Mobile, string Remarks);
public sealed record WmsPortalOrderLine(Guid? ItemId, string? ItemNumber, decimal Quantity, decimal Duration, int OrderTypeNumber, string Room);
public sealed record WmsPortalOrderDocument(string Title, string FileName, string ContentType, byte[] Content);
public sealed record WmsOrderRef(Guid OrderId, Guid TaskId, uint Version, string OrderNumber, int TaskNumber, long? DossierNumber,
    Guid? DossierId, Guid? ResponsibleUserId, string Title, string ContactEmail, DateOnly? ExecutionDate, int TaskStatus);
// Fehlercodes für 409 (WR-P41): warehouse.wms.order.not_changeable, warehouse.wms.order.not_deletable
// Gebaut (A-156): Verträge in W/Application/Wms/Orders/WmsPortalOrderContracts.cs, Umsetzung WmsPortalOrderIntake in
//   W/Application/Wms/Orders/Portal/ (Paket WAP); 409 nur für Sperren (LockRules); weitere Regeln
//   wms.portal_order.status_invalid, wms.portal_order.too_many_documents, wms.order.dossier_not_of_customer

// B-5 Portalauftrag lesen – Vorschlag W/Application/Wms/Orders/ (Teil 1)
public interface IWmsPortalOrderDirectory
{
    Task<WmsPortalOrderPage> SearchAsync(Guid clientId, WmsPortalOrderFilter filter, int page, int pageSize, WmsPortalOrderSort sort, bool descending, CancellationToken cancellationToken);
    Task<WmsPortalOrderView?> GetAsync(Guid clientId, Guid orderId, CancellationToken cancellationToken);
    Task<WmsDocumentContent?> OpenDocumentAsync(Guid clientId, Guid orderId, Guid documentId, CancellationToken cancellationToken);
    Task<IReadOnlyList<string>> ListCostCentersAsync(Guid clientId, CancellationToken cancellationToken);
}
public sealed record WmsPortalOrderFilter(string? OrderNumber, int? TaskNumber, int? PortalStatus, DateOnly? ExecutionDate, string? Title,
    string? CustomerReference, DateOnly? OrderDate, string? CostCenter, string? ContactPerson, string? ContactEmail, string? Name1, string? Name2);
public enum WmsPortalOrderSort { Title = 1, ExecutionDate = 2, OrderNumber = 3 }
public sealed record WmsPortalOrderPage(IReadOnlyList<WmsPortalOrderView> Items, int TotalCount);
public sealed record WmsPortalOrderView(Guid OrderId, Guid TaskId, uint Version, string OrderNumber, int TaskNumber, int OrderTypeNumber,
    string Title, DateOnly? OrderDate, int TaskStatus, bool IsShownInScheduling, DateOnly? DossierClosingDate, long? DossierNumber,
    string CustomerReference, string CostCenter, string ContactPerson, string ContactPhone, string ContactMobile, string ContactEmail,
    DateOnly? ExecutionDate, TimeOnly? ExecutionTime, string Description, string Remarks, Guid CreatedByPortalAccountId,
    IReadOnlyList<WmsPortalOrderAddress> Addresses, IReadOnlyList<WmsPortalOrderLineView> Lines, IReadOnlyList<WmsDocumentInfo> Documents,
    int? LegacyOrderUserId = null);                                                                     // B-6 (gebaut, A-156)
// Gebaut (A-156, A-161): Umsetzung WmsPortalOrderDirectory in W/Application/Wms/Orders/Portal/; liest wms_order_portal_data,
//   Status, Nummern und Dossier über den Port zum Auftrag, Abschlussdatum über IWarehouseNames (WR-P39)
public sealed record WmsPortalOrderLineView(Guid LineId, Guid ItemId, string ItemNumber, string ItemName, decimal Quantity, decimal Duration,
    int OrderTypeNumber, string Room, decimal Price, decimal Amount);
public sealed record WmsDocumentInfo(Guid Id, string Title, string FileName, string ContentType, long Size);
public sealed record WmsDocumentContent(string FileName, string ContentType, Stream Content);
```

Weiterer Bedarf an Teil 1 (ohne eigene Signatur):

| Nr. | Bedarf | Grund |
|---|---|---|
| B-6 | Die Abbildung der WMS-Benutzer (`tblUser`, `tblUserCompany`) auf Helios-Benutzer lässt Portalbenutzer aus: Zeilen mit `strUserId` aus `AspNetUsers.Id` sind Portalkonten. Für übernommene Aufträge mit Portal-Bearbeiter (`tblOrder.intOrderUserID`) liefert dieser Teil die Zuordnung `legacy_user_id → PortalAccountId` (`IPortalAccountLookup`, 8.2) | E-P1; `WP/usp_WEBAPI_USER_SaveUser.sql:79-139`; `WP/usp_WEBAPI_ORDE_SaveOrder.sql:363` |
| B-7 | Teil 1 nennt die Rechte, die seine Ports zum Auftrag, Dossier und Artikel im Portal-Systembenutzer brauchen (Einstellung `ModulePermissions`, 6.6) | E-P6 |
| B-8 | Vorschaubilder je Bild (längste Seite 200 px): erzeugt beim Speichern; ob mit einer Bildbibliothek (neues Paket, Entscheid des Koordinators) oder im Browser beim Hochladen, entscheidet Teil 1; ohne Vorschau liefert `OpenPictureAsync(Preview)` das Original | `IT:422-454` (Original rechnet die Miniatur bei jeder Abfrage) |

Abgleich 26.11.2026: Teil 1 übernimmt B-1 bis B-5 mit diesen Namen und Datensätzen (`WK` 6.6). B-6: Teil 1 speichert je
übernommenem Auftrag `LegacyOrderUserId` und gibt ihn in `WmsPortalOrderView` mit; WP4 bildet ihn über `legacy_user_id` auf das Portalkonto ab, Teil 1 schreibt dafür
nichts nach (keine Abhängigkeit von W4 auf W5). B-7: WA nennt im Bericht die Rechte, die seine Ports im Portal-Systembenutzer
brauchen; der Koordinator trägt sie in `ModulePermissions` ein. B-8: keine gespeicherte Vorschau (Kopf).

Stand 17.12.2026: B-4 und B-5 sind im Kern gebaut (Paket WAP, A-156; Kopf und Status WAK, A-161), Portaldaten in
`wms_order_portal_data` (3.2). B-6: `LegacyOrderUserId` steht in `WmsPortalOrderView`. B-7: `ModulePermissions` =
`["project.dossiers.edit"]` (A-156). Der Auftrag meldet Kopfänderungen der Maske über den Port `IOrderWmsHeadSync`
(Modul Auftrag, Adapter im Host; WR-P64, A-161).

### 6.2 Bedarf an Teil 2 und Teil 5

| Nr. | Bedarf | Signatur |
|---|---|---|
| B-9 | Die Maske «Lagerkunde» (Teil 2) setzt an einer markierten Stelle den Baustein `PortalClientPanel` (WP5) ein: `{/* WMS-Portal: PortalClientPanel (WP5) */}`; der Baustein erhält `clientId` und die Rechte der Maske | `export function PortalClientPanel(props: { clientId: string; canEdit: boolean; canDelete: boolean }): JSX.Element` in `WEB/warehouse/wms/portal-admin/PortalClientPanel.tsx` |
| B-10 | Bestätigungs-PDF mit der Vorlage «Lieferschein WMS» in der Variante «Bestätigung» (Original `@IsDelivery = 0`, `BL:1037`) | `public interface IWmsOrderConfirmationDocument { Task<Result<WmsPdf>> RenderAsync(Guid orderId, Guid taskId, WmsConfirmationKind kind, string language, CancellationToken cancellationToken); }` · `public enum WmsConfirmationKind { Order = 1, Reservation = 2, Change = 3 }` · `public sealed record WmsPdf(string FileName, byte[] Content);` (Abgleich 26.11.2026: geliefert von Teil 2 OD in `W/Application/Wms/Printing/WmsOrderConfirmationDocument.cs`, `wms-masken-entwurf.md` 6.4) |
| B-11 | Teil 5 kann in der Portal-Oberfläche (Einzelansicht Auftrag) eine Sendungsverfolgung zeigen: Einsatzstelle `{/* WMS-Portal: OrderTrackingView (Teil 5) */}` in `H/web/src/portal/orders/OrderDetailPage.tsx`; die Abfrage dazu (`GET api/portal/v1/orders/{id}/tracking`) baut Teil 5 mit Funktion `orders.read` über `IPortalRequestContext` (8.2) | nur Einsatzstelle; kein Bau in diesem Teil. Abgleich 26.11.2026: Teil 5 baut zusätzlich die Liste `GET api/portal/v1/tracking` mit derselben Funktion (`wms-tracking-entwurf.md` 6.6) |

### 6.3 Ports zu anderen Modulen (eigene)

Nach `_auftrag-bau.md` «Muster für Ports»; Ordner `W/Application/Wms/Portal/Common/Ports/`; Ersatz-Umsetzungen in
`AddWmsPortalFoundation()` (WP1); Adapter in `I/Warehouse/Wms/Portal/` (WP2), registriert in
`AddWarehouseWmsPortalIntegration()`.

```csharp
// PortalTypeDirectory.cs – Typen für GET types/{group}
public interface IPortalTypeDirectory
{
    bool IsAvailable { get; }
    Task<IReadOnlyList<PortalTypeValue>> ListAsync(int groupKey, string language, CancellationToken cancellationToken);
}
public sealed record PortalTypeValue(int Number, string Name, string Abbreviation);
// Ersatz: leere Liste. Adapter PortalTypeDirectoryAdapter → ListTypeValues(GroupKey, Language) (TypeQueries.cs:101-105).

// PortalStaffDirectory.cs – E-Mail des Sachbearbeiters (Kopie der Mails)
public interface IPortalStaffDirectory
{
    bool IsAvailable { get; }
    Task<IReadOnlyList<PortalStaffContact>> GetContactsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
public sealed record PortalStaffContact(Guid UserId, string DisplayName, string Email);
// Ersatz: leere Liste (ohne Kopie). Adapter → ListUserContactsByIds(Ids) (UserContactQueries.cs:55), über 200 Ids aufgeteilt.

// PortalCountryDirectory.cs – Länder der Adressen
public interface IPortalCountryDirectory
{
    bool IsAvailable { get; }
    Task<IReadOnlyList<PortalCountry>> ListAsync(string language, CancellationToken cancellationToken);
}
public sealed record PortalCountry(Guid Id, int? LegacyId, string IsoAlpha2, string Name);
// Ersatz: leere Liste (Land bleibt leer). Adapter → ListCountryOptions(Language) (CountryOptionQueries.cs:32-33).
```

| Port | Kurzname | Ersatz | Adapter (WP2) |
|---|---|---|---|
| `IPortalTypeDirectory` | `portal_type_directory` | leer | `I/Warehouse/Wms/Portal/PortalTypeDirectoryAdapter.cs` |
| `IPortalStaffDirectory` | `portal_staff_directory` | leer | `I/Warehouse/Wms/Portal/PortalStaffDirectoryAdapter.cs` |
| `IPortalCountryDirectory` | `portal_country_directory` | leer | `I/Warehouse/Wms/Portal/PortalCountryDirectoryAdapter.cs` |
| `IWarehouseNames` (`GP` 3.1) | `warehouse_names` | – | LK (W1); benutzt: `GetDossiersAsync`, `GetCustomersAsync` |

Gebaut (A-154): die drei Adapter stehen zusammen in `I/Warehouse/Wms/Portal/PortalDirectoryAdapters.cs`; Typen und Länder
fragen in den Sprachen der Stammdaten (de, fr, it, en), sonst ohne Sprache (Deutsch).

### 6.4 Portal-Schnittstelle (`/api/portal/v1`, Schema «HeliosPortal»)

Alle Routen verlangen eine Portal-Sitzung, ausser «anonym». Ändernde Anfragen tragen `X-Helios-Request` (wie die
interne API, `SystemAdminApi.cs:116-140`). Körper und Antworten als JSON mit camelCase; Listen
`{ items, page, pageSize, totalCount }` (`PagedResult`). Controller in `W/Api/Wms/Portal/<Teil>/`.

| Methode | Route | Funktion | Befehl / Abfrage | Paket |
|---|---|---|---|---|
| POST | `auth/sign-in` | anonym, Begrenzung | `SignInPortal(Email, Password)` → `PortalSessionDto` | WP2 |
| POST | `auth/sign-out` | – | `SignOutPortal` | WP2 |
| GET | `auth/session` | – | `GetPortalSession` | WP2 |
| POST | `auth/password-reset` | anonym, Begrenzung | `RequestPortalPasswordReset(Email)` → 202 | WP2 |
| POST | `auth/password-reset/confirm` | anonym | `ConfirmPortalPasswordReset(Token, NewPassword)` | WP2 |
| POST | `auth/invitation/check` | anonym | `CheckPortalInvitation(Token)` → `PortalInvitationDto` | WP2 |
| POST | `auth/invitation/accept` | anonym | `AcceptPortalInvitation(Token, NewPassword)` → `PortalSessionDto` | WP2 |
| GET / PUT | `me` | – | `GetMyPortalAccount` / `UpdateMyPortalAccount(PortalContactInput)` | WP2 |
| GET | `me/permissions` | – | `GetMyPortalPermissions` → Funktionsschlüssel | WP2 |
| POST | `me/password` | – | `ChangeMyPortalPassword(Current, New)` | WP2 |
| GET | `users` | `users.list` | `ListPortalUsers(Page, PageSize, Search)` | WP2 |
| GET | `users/{id}` | `users.read` | `GetPortalUser(Id)` | WP2 |
| POST | `users` | `users.create` | `InvitePortalUser(PortalUserInput)` → 201 | WP2 |
| PUT | `users/{id}` | `users.edit` | `UpdatePortalUser(Id, Version, PortalUserInput)` | WP2 |
| POST | `users/{id}/lock`, `users/{id}/unlock`, `users/{id}/resend-invitation` | `users.edit` | `LockPortalUser`, `UnlockPortalUser`, `ResendPortalInvitation` | WP2 |
| GET | `roles` | `roles.read` | `ListPortalRoles` | WP2 |
| GET | `addresses` | `addresses.read` | `SearchPortalAddresses(Name, Street, Zip, City, Page, PageSize)` (`IncludeInactive` entfällt, A-154) | WP3 |
| GET | `addresses/{id}` | `addresses.read` | `GetPortalAddress(Id)` | WP3 |
| POST / PUT | `addresses`, `addresses/{id}` | `addresses.edit` | `CreatePortalAddress(PortalAddressData)`, `UpdatePortalAddress(Id, Version, PortalAddressData)` (statt `PortalAddressInput`, A-154) | WP3 |
| ~~POST~~ | ~~`addresses/{id}/deactivate`~~ | ~~`addresses.edit`~~ | ~~`DeactivatePortalAddress(Id, Version)`~~ entfällt (A-154, WR-P26) | WP3 |
| GET | `countries` | – (Sitzung) | `ListPortalCountries` → `PortalCountryDto(Id, IsoAlpha2, Name)` (neu, A-154; WR-P25) | WP3 |
| GET | `types/{group}` | `types.read` | `ListPortalTypes(Group)` | WP3 |
| GET | `items` | `items.read` | ~~`SearchPortalItems(PortalItemQuery)`~~ `PortalItemQuery` (ist selbst die Abfrage, A-154) | WP3 |
| GET | `items/{id}` | `items.read` | `GetPortalItem(Id)` | WP3 |
| POST / PUT | `items`, `items/{id}` | `items.edit` | `SavePortalItem(Id?, Version?, WmsItemInput)` (statt `PortalItemInput`, A-154) | WP3 |
| GET | `items/{id}/pictures/{pictureId}?size=preview\|original` | `items.read` | Datei (Stream, `Cache-Control: private`) | WP3 |
| POST | `items/{id}/pictures` | `items.edit` | `AddPortalItemPicture` (multipart); Grenze WR-P60 (A-160) | WP3 |
| DELETE | `items/{id}/pictures/{pictureId}` | `items.edit` | `RemovePortalItemPicture` | WP3 |
| GET / POST / PUT | `item-groups`, `item-groups/{id}` | `itemgroups.read` / `.edit` | `ListPortalItemGroups`, `SavePortalItemGroup` | WP3 |
| GET / POST / PUT | `item-categories`, `item-categories/{id}` | `itemcategories.read` / `.edit` | `ListPortalItemCategories`, `SavePortalItemCategory` | WP3 |
| GET / POST / PUT | `manufacturers`, `manufacturers/{id}` | `manufacturers.read` / `.edit` | `ListPortalManufacturers`, `SavePortalManufacturer` | WP3 |
| POST | `prices/calculate` | `prices.calculate` | `CalculatePortalPrices(WmsPriceRequest)` (statt `PortalPriceRequest`, A-154) | WP3 |
| GET | `orders` | `orders.read` | `SearchPortalOrders(PortalOrderQuery)` | WP4 |
| GET | `orders/{id}` | `orders.read` | `GetPortalOrder(Id)` | WP4 |
| GET | `orders/{id}/documents/{documentId}` | `orders.read` | Datei | WP4 |
| GET | `orders/{id}/confirmation` | `orders.read` | PDF (B-10), ohne Mail | WP4 |
| POST | `orders` | `orders.edit` | `CreatePortalOrder(WmsPortalOrderInput, IdempotencyKey)` → 201 (wie 8.5; statt `PortalOrderInput`); Grenze WR-P60 (A-160) | WP4 |
| PUT | `orders/{id}` | `orders.edit` | `UpdatePortalOrder(Id, Version, WmsPortalOrderInput, IdempotencyKey)` (wie 8.5); Grenze WR-P60 (A-160) | WP4 |
| DELETE | `orders/{id}` | `orders.delete` | `DeletePortalOrder(Id, IdempotencyKey)` | WP4 |
| GET | `orders/cost-centers` | `costcenters.read` | `ListPortalCostCenters` | WP4 |

### 6.5 Interne Routen (Helios-Benutzer, `/api/v1/warehouse/wms/portal`, Schema «HeliosSession»)

| Methode | Route | Recht | Befehl / Abfrage | Paket |
|---|---|---|---|---|
| GET | `access?clientId=` | `warehouse.wms.portalaccess.view` | `GetPortalAccessMatrix(ClientId)` → Rollen, Funktionen, Zellen, Version | WP2 |
| PUT | `access/{clientId}` | `.edit` | `SavePortalAccessMatrix(ClientId, Version, Changes)` | WP2 |
| GET / POST / PUT | `roles`, `roles/{id}` | `.view` / `.edit` | `ListPortalRolesAdmin`, `SavePortalRole(Id?, Version?, Number, Name, Description, IsActive)` | WP2 |
| GET / PUT | `clients/{clientId}/settings` | `.view` / `.edit` | `GetPortalClientSettings`, `SavePortalClientSettings` | WP2 |
| GET | `clients/{clientId}/accounts` | `.view` | `ListPortalAccountsAdmin(ClientId, IncludeDeactivated)` | WP2 |
| POST | `clients/{clientId}/accounts` | `.edit` | `InvitePortalAccountAdmin(ClientId, PortalUserInput, IsMainAccount)` | WP2 |
| PUT | `accounts/{id}` | `.edit` | `UpdatePortalAccountAdmin(Id, Version, PortalUserInput)` | WP2 |
| POST | `accounts/{id}/lock`, `/unlock`, `/resend-invitation`, `/reactivate` | `.edit` | wie Portal, ohne Einschränkung auf das Hauptkonto | WP2 |
| POST | `accounts/{id}/deactivate` | `.delete` | `DeactivatePortalAccount(Id, Version)` | WP2 |
| GET | `accounts/{id}/events` | `.view` | `ListPortalAccountEvents(Id, Take = 100)` | WP2 |
| POST | `invitations/send-pending?clientId=` | `.edit` | `SendPendingPortalInvitations(ClientId?)` → Anzahl | WP2 |
| GET | `notifications?clientId=&status=` | `.view` | `ListPortalNotifications(ClientId, Status)` | WP4 |
| POST | `notifications/{id}/resend`, `notifications/{id}/cancel` | `.edit` | `ResendPortalNotification`, `CancelPortalNotification` | WP4 |

### 6.6 Host: Anmeldeschema, Portal-Systembenutzer, Portal-Host (Vorarbeiten des Koordinators)

| Nr. | Vorarbeit | Inhalt |
|---|---|---|
| V-P1 | Passwort- und Token-Hilfen gemeinsam nutzen | `IPasswordHasher`, `Pbkdf2PasswordHasher`, `SessionTokens` aus dem Modul Stammdaten nach `Helios.Shared` (`…Shared.Application/Security/`, `…Shared.Infrastructure/Security/`) verschieben; Stammdaten und Bereich `Wms` benutzen dieselbe Umsetzung. Ohne Verschiebung baut WP1 eine eigene Umsetzung mit denselben Parametern (nicht empfohlen: zwei Kryptographie-Stellen) |
| V-P2 | Portal-Systembenutzer im Host | `HostCurrentUser` (`H/src/Helios.Api/Background/HostCurrentUser.cs:36-39`) erhält eine dritte Quelle: Ist der Portal-Kontext (`IPortalRequestContext`, WP1) gesetzt, gilt `PortalSystemUser` (Name `portal:<Lagerkunden-Nr.>`, `UserId.Empty`, Mandant des Kontos, Rechte aus `Helios:Warehouse:Wms:Portal:ModulePermissions`, B-7); auf Portalrouten wird eine interne Sitzung nicht beachtet (WR-P59); der Name `portal:` ist wie `system:` für echte Benutzer gesperrt (`SystemUser.cs:30`, `IsReservedName`) |
| V-P3 | Anmeldeschema registrieren | `services.AddWmsPortalApi(configuration);` (WP2) nach `AddSystemAdminApi`: Schema `HeliosPortal` (nicht Vorgabe), Begrenzungen `portal-sign-in`, `portal-password-reset`; Portal-Controller tragen `[Authorize(AuthenticationSchemes = PortalAuthentication.SchemeName)]`; die Rückfallregel (`SystemAdminApi.cs:84-85`) bleibt für alle übrigen Endpunkte |
| V-P4 | Portal-Host (F-2) | Eintrag des vorgeschalteten Servers in `Helios:Proxy:KnownProxies` (`SystemAdminApi.cs:61-74`); Middleware `app.UseWmsPortalZone();` (WP2) vor `UseAuthentication`: Anfragen über den Portal-Host (Kopfzeile `X-Forwarded-Host` = `Helios:Warehouse:Wms:Portal:PublicHost`) erreichen nur `/api/portal/**` und `/portal/**`, alles andere 404 |
| V-P5 | Portal-Oberfläche ausliefern | Zweiter Einstieg `H/web/portal.html` mit `src/portal/main.tsx` in `vite.config.ts` (`build.rollupOptions.input`); Auslieferung unter `/portal/` |

Stand 17.12.2026: V-P1 erledigt (`Helios.Shared.Application/Security/PasswordHashing.cs`, `SessionTokens.cs`). V-P2 erledigt
(`H/src/Helios.Api/Background/PortalSystemUser.cs`, dritte Quelle in `HostCurrentUser`; `portal:` ist wie `system:`
reserviert, `SystemUser.IsReservedName`; A-154). V-P3 und V-P4 erledigt (`AddWmsPortalApi`, `UseWmsPortalZone` in
`Program.cs`); `Helios:Proxy:KnownProxies` und `PublicHost` trägt der Betrieb ein, der vorgeschaltete Server muss den Host
weitergeben (WR-P58, A-160). V-P5 offen: folgt mit WP5 in W7.

### 6.7 Kompatibilitätsfassade (nur nach F-1 Variante B)

Muss das heutige Portal-Frontend am Stichtag unverändert weiterlaufen, baut WP5 statt der Portal-Oberfläche eine Fassade
`W/Api/Wms/Portal/Legacy/**` mit den alten Routen und Feldnamen (2.3), die auf dieselben Befehle wie 6.4 führt. Nachgebaut
werden: Routen und Feldnamen samt Schreibfehlern, `ApiResponse<T>` mit Gesamtzahl in `Message`, GET mit Körper und
`X-HTTP-Method-Override`, Zahlen als Text in `GetItem`/`GetOrder`, HTTP 400 bei leerem Ergebnis, `/Token` mit
`grant_type=password` (Bearer, 12 Stunden, widerrufbar, nur HTTPS) und `Authentication/Login`. **Nicht** nachgebaut, auch
in Variante B: S1 bis S12 (insbesondere: `ForgotPassword` liefert kein Token, sondern sendet die Mail; `Register` setzt
kein Passwort, sondern lädt ein; kein Mastertoken mit Passwort; `RegisterIntern`, `nretnIretsigeR`, `LoginPost` fehlen).
Folge: Auch in Variante B ändern sich für das alte Frontend Registrierung und Passwort-Rücksetzung; es muss mindestens dort
angepasst werden [Abgeleitet]. Ohne Quellcode des Frontends lässt sich nicht prüfen, welche Felder es tatsächlich benutzt
(`A24` O1, O3: der Desktop-Client erwartet bereits eine andere API-Fassung).

### 6.8 Zusammenfassung: Berührung mit Lager, Kundenlager, Mietkonto, Auftrag, Artikel, Kunde

| Bereich / Modul | Weg | Inhalt |
|---|---|---|
| Lager (`LE`) | keiner direkt | Bestände kommen über Teil 1 (`IWmsItemCatalog`, B-2) |
| Kundenlager (`KE`) | keiner | – |
| Mietkonto (`ME`) | keiner | – |
| Auftrag | über Teil 1 (B-4, B-5), dessen Ports; Portal-Systembenutzer (V-P2); zurück vom Auftrag über `IOrderWmsHeadSync` (WR-P64, A-161) | Auftrag, Etappe, Adressen, Positionen, Dokumente, Status, Kontakt, interne Kostenstelle, interne Notiz (nur Portalaufträge) |
| Dossier | `IWarehouseNames.GetDossiersAsync` (Sachbearbeiter, Abschlussdatum, Nummer); Monatsdossier in Teil 1 | Mailkopie, Status «erledigt» |
| Artikel | über Teil 1 (B-2, B-3) | Kundenartikel, Gruppen, Kategorien, Hersteller, Bilder, Preise |
| Kunde | `IWarehouseNames.GetCustomersAsync`; Lagerkunde → Kunde in Teil 1 | Name des Kunden im Portal |
| Stammdaten | Ports P-WP1 (Typen), P-WP2 (Kontakt des Sachbearbeiters) | Auswahllisten, Mailkopie |
| Adresse | Port P-WP3 (Länder) | Land der Adressbuch-Einträge |

---

## 7. Übernahme der Portaldaten aus `XS_WMS_DATA_Welti`

### 7.1 Tabellen, Mengen, Befehle

| Quelle (Zeilen, `INV`) | Ziel | Befehl | übernommen | Bemerkung |
|---|---|---|---|---|
| `tblRole` (8; Portalrollen = `IsWebAPI = 1`, Anzahl [Unbekannt]) | `wms_portal_roles` | `portal-access` | Rollen mit `IsWebAPI = 1`, auch gelöschte (inaktiv), wenn Rechte oder Konten auf sie zeigen | Rollen ohne `IsWebAPI` sind interne Rollen (Teil 1/3) |
| `xst_WMSContext` (22) | Funktionskatalog (3.5) | `portal-access` | Zuordnung `strMethod` → Schlüssel; `strName` als Beschriftung im Bericht | 2 Methoden ohne Prüfer im Code: Bericht, nicht übernommen |
| `xst_WMSContextAccess` (1'564) | `wms_portal_access`, `wms_portal_permissions` | `portal-access` | nur `IsEnabled = 1`, `dbStatus <> 'D'`, bekannte Funktion, Rolle und Lagerkunde; dazu `manufacturers.read` wo `EditManufacturer` (WR-P17) | Zeilen mit «nein» braucht Helios nicht (WR-P14); `IsReadOnly`, `IsDelete` werden gezählt, nicht übernommen (WR-P15) |
| `AspNetUsers` (126), `AspNetUserRoles` (121), `AspNetRoles` (10) + `tblUser`/`tblUserCompany` (Portalanteil von 184/182) | `wms_portal_accounts` | `portal-accounts` | Konten mit Lagerkunde (über `tblUserCompany.intCompDepID`, ersatzweise Identity-Rolle = Lagerkunden-Nr.) und Portalrolle | ohne Passwort, Status «eingeladen» (F-10); mindestens 5 Konten ohne Identity-Rolle (126 Konten, 121 Zuordnungen) und Konten ohne `tblUser`-Zeile: Bericht |
| Master-Konten (höchstens eines je Lagerkunde; 10 Identity-Rollen, Anzahl [Unbekannt]) | `wms_portal_accounts` mit `is_main_account` | `portal-accounts` | erkannt am Anmeldenamen = E-Mail des Lagerkunden (`WP/usp_COMM_SaveCompanyDepartment.sql:342-344`) bzw. Nachname «Admin » mit Rolle 6 (`AC:618`) | Status «deaktiviert»; reaktivieren und einladen nur bewusst intern (7.3) |
| `tblAddress` (811; Anteil mit `intCompDepID > 0` [Unbekannt]) | `wms_portal_addresses` | `portal-addresses` | nicht gelöscht, Lagerkunde bekannt; ein späterer Lauf deaktiviert im Altsystem gelöschte, seit der Übernahme unveränderte Adressen (WR-P26, A-154) | Zeilen ohne Lagerkunde sind Kopien aus dem ERP-Schema (2022): Bericht, nicht übernommen |
| WMS-`tblOrder`, Etappe 1, `tblOrderAddress` | `wms_order_portal_data` (3.2) | `wms-orders` (Teil 1, Paket WUP) | je übernommenem Lagerauftrag eine Zeile (7.6, A-163) | ohne Zeile sähe das Portal den Auftrag nicht |
| `tblCompanyDepartment` (11): `strOtherPagesTray`, `intPriceID`, Text 6, `strNotes` | `wms_portal_client_settings` | `portal-settings` | je Lagerkunde eine Zeile; `is_enabled` = Lagerkunde hat Portalkonten | **nicht**: `strToken` (Zugangsdaten vorhanden) |
| `tblTextDetail` (Text 6, Deutsch) | `confirmation_text` | `portal-settings` | RTF → `RichText` (`LegacyRtf`) | andere Sprachen: Bericht |
| `xst_WMSTextKey`, `xst_WMSTextValue` (0), `AspNetUserClaims`, `AspNetUserLogins` (0), `CSAddress` (367), `CSAddressFilter` (202), `InselAdressen` (0) | – | – | nein | leer bzw. Importreste (`GL` 2.2) |
| Protokolldateien `xsWMSApi.log`, `xsWMSApiUserRegister.log` | – | – | nein | enthalten Klartextpasswörter (S2); nicht lesen, nicht übernehmen |

Grössen: alle Quelltabellen zusammen unter 1 MB (`WT/AspNetUsers.sql:2` 0,13 MB, `WT/xst_WMSContextAccess.sql:2`
0,20 MB, `WT/tblAddress.sql:2` 0,38 MB). Portalaufträge, Dokumente und Bilder übernimmt Teil 1, die Portaldaten der
Aufträge ebenfalls (7.6, A-163).

### 7.2 Export-Abfragen (nur lesend)

Aufruf im Projektstamm `XS Analyzer/`, je Befehl:

```
python scripts/20_export_masterdata.py --db XS_WMS_DATA_Welti --only portal-access
python scripts/20_export_masterdata.py --db XS_WMS_DATA_Welti --only portal-accounts
python scripts/20_export_masterdata.py --db XS_WMS_DATA_Welti --only portal-addresses
python scripts/20_export_masterdata.py --db XS_WMS_DATA_Welti --only portal-settings
```

Das Skript führt nur `SELECT` mit fester Spaltenliste aus, lehnt `SELECT *` und Spalten mit «password», «psw» und
Unterschriften ab (`EXP:33-42`) und benennt die Ausgabedatei nach dem zweiten Teil des Dateinamens (`EXP:98`). Darum
beginnen die Namen mit `WMS_` (einheitlich für alle WMS-Teile, Abgleich 26.11.2026), damit sie die ERP-Exporte
(`tblAddress.json`, `tblUser.json` …) nicht überschreiben (Lehre aus `GP` G-W05). Jede Abfrage liefert zusätzlich
`DB_NAME() AS strSourceDb` und filtert `WHERE DB_NAME() = N'XS_WMS_DATA_Welti'`; die Befehle brechen ab, wenn eine Datei
leer ist oder aus einer anderen Datenbank stammt (`WK` 7.2); die Abfragen enthalten auch in Kommentaren keines der gesperrten Wörter. Ablage:
`IMP/exports/<befehl>.<Datei>.sql`.

```sql
-- IMP/exports/portal-access.WMS_PortalRoles.sql
SELECT R.intRoleID, R.strRoleName, R.strRoleDesc, R.IsWebAPI, R.dbStatus
FROM tblRole R

-- IMP/exports/portal-access.WMS_PortalFunctions.sql
SELECT W.intWMSContextID, W.strName, W.strMethod, W.dbStatus
FROM xst_WMSContext W

-- IMP/exports/portal-access.WMS_PortalPermissions.sql
SELECT A.intWMSContextAccessID, A.intWMSContextID, A.intRoleID, A.intCompDepID,
       A.IsEnabled, A.IsReadOnly, A.IsDelete, A.dbStatus, A.dtmUpdatedDate
FROM xst_WMSContextAccess A

-- IMP/exports/portal-accounts.WMS_PortalAccounts.sql   (eine Zeile je Identity-Konto und Lagerkunden-Zuordnung)
SELECT A.Id AS strIdentityId, A.UserName, A.Email, A.EmailConfirmed, A.LockoutEndDateUtc, A.AccessFailedCount,
       (SELECT TOP 1 R.Name FROM AspNetUserRoles UR INNER JOIN AspNetRoles R ON R.Id = UR.RoleId
        WHERE UR.UserId = A.Id ORDER BY R.Name) AS strIdentityRole,
       (SELECT COUNT(*) FROM AspNetUserRoles UR WHERE UR.UserId = A.Id) AS intIdentityRoleCount,
       U.intUserID, U.strUserName, U.strUserFirstName, U.strUserLastName, U.strAddress1, U.strZip, U.strCity,
       U.strState, U.strPhone, U.strFax, U.strEMail, U.intLanguageID, U.IsUserLocked, U.IsUserOnline,
       U.dbStatus AS strUserDbStatus, U.dtmCreatedDate, U.dtmUpdatedDate,
       UC.intUserCompanyID, UC.intCompDepID, UC.intRoleID, UC.dbStatus AS strUserCompanyDbStatus
FROM AspNetUsers A
LEFT JOIN tblUser U ON U.strUserId = A.Id
LEFT JOIN tblUserCompany UC ON UC.intUserID = U.intUserID

-- IMP/exports/portal-accounts.WMS_PortalIdentityRoles.sql
SELECT R.Id, R.Name
FROM AspNetRoles R

-- IMP/exports/portal-addresses.WMS_PortalAddresses.sql
SELECT A.intAddrID, A.intAddrNo, A.intBuildingNo, A.strShortName, A.strName, A.strFirstName,
       A.strAddress1, A.strAddress2, A.strAddress3, A.strAddress4, A.intCountryID, A.strZip, A.strCity,
       A.strPhone1, A.strPhone2, A.strEMail, A.strWeb, A.IsActive, A.intCompDepID, A.dbStatus,
       A.dtmCreatedDate, A.dtmUpdatedDate
FROM tblAddress A
WHERE ISNULL(A.intCompDepID, 0) > 0

-- IMP/exports/portal-settings.WMS_PortalClientSettings.sql
SELECT CD.intCompDepID, CD.intDepNumber, CD.strEMail, CD.strOtherPagesTray, CD.intPriceID,
       CD.intText6_tx_key, CD.strNotes, CD.dbStatus
FROM tblCompanyDepartment CD

-- IMP/exports/portal-settings.WMS_PortalClientTexts.sql
SELECT TD.intTxtDID, TD.intTxtID, TD.intLanguageID, TD.strText, TD.dbStatus
FROM tblTextDetail TD
WHERE TD.intTxtID IN (SELECT CD.intText6_tx_key FROM tblCompanyDepartment CD WHERE CD.intText6_tx_key > 0)
```

### 7.3 Zuordnung und Umsetzung

| Gegenstand | Regel |
|---|---|
| Lagerkunde | `intCompDepID` → `IWmsClientDirectory.FindByLegacyIdAsync` (B-1); fehlt er, Zeile in den Bericht. Gebaut: die Übernahme liest `wms_clients` direkt; ein Konto eines nicht übernommenen Lagerkunden geht in den Bericht (A-154) |
| Rolle | `intRoleID` → `wms_portal_roles.legacy_id`; Rollen werden in `portal-access` zuerst angelegt |
| Funktion | `strMethod` nach 3.5 (genau, ohne Rücksicht auf Gross- und Kleinschreibung) |
| Konto: Lagerkunde | `tblUserCompany.intCompDepID` (nicht gelöscht); mehrere Zuordnungen: die zur Identity-Rolle passende, sonst Bericht und keine Übernahme; ohne Zuordnung: Lagerkunde mit `intDepNumber` = Identity-Rolle; Rolle «303» ohne Zuordnung: Bericht (WR-P21) |
| Konto: Rolle | `tblUserCompany.intRoleID`; fehlt sie oder ist sie keine Portalrolle: Bericht und keine Übernahme |
| Konto: Anmeldename | `AspNetUsers.UserName` (= E-Mail); weicht `tblUser.strEMail` ab, gilt der Anmeldename, der Bericht nennt die Id (WF-P13); doppelte normalisierte E-Mail: erstes nach `dtmCreatedDate`, übrige in den Bericht |
| Konto: Status | «eingeladen» ohne Passwort; «gesperrt», wenn `tblUser.IsUserLocked = 1` oder `IsUserOnline = 0` oder `tblUser.dbStatus = 'D'`; Hauptkonten «deaktiviert» mit `is_main_account` |
| Konto: Daten | Vorname, Nachname, Strasse, PLZ, Ort, Kanton, Telefon, Mobile (aus `strFax`), Sprache (`intLanguageID` 2 → `de`, 1 → `en`, 3 → `fr`, sonst `de`). Sprache 4 (Italienisch) kommt in den Daten nicht vor; sie ergäbe wie jede andere `de` (`PortalImportSupport.Language`; Befund des Abgleichs T4 vom 17.12.2026, ohne eigene Registerzeile) |
| Konto: alte Schlüssel | `legacy_identity_id` = `AspNetUsers.Id`, `legacy_user_id` = `tblUser.intUserID` |
| Adresse | alle Felder nach 3.2; Land über `intCountryID` → `PortalCountry.LegacyId` (die WMS-Länder sind eine Kopie der ERP-Länder von 2022 [Abgeleitet, `GL` 1.1]); ohne Treffer leer und Bericht; `IsActive` wird nicht übernommen (alle aktiv, WR-P26). Gebaut (A-154): Länder über `CountryImport.LoadIdMapAsync`; `intAddrNo` 0, fehlend oder doppelt erhält die nächste freie Nummer (zwei Durchgänge); ungültige E-Mail oder negative Gebäude-Nr. bleiben leer, zu lange Texte werden gekürzt, je mit Bericht |
| Einstellungen | `confirmation_recipients` = `strOtherPagesTray` (geprüft als E-Mail-Liste, ungültige in den Bericht); `show_item_prices` = `intPriceID = 1`; `confirmation_text` = Text 6 Sprache 2 (`LegacyRtf`), sonst `strNotes`; `is_enabled` = Lagerkunde hat mindestens ein übernommenes, nicht deaktiviertes Konto |
| Wiederholbarkeit | jeder Befehl über `legacy_id` bzw. `legacy_identity_id` wiederholbar; ein zweiter Lauf ändert Stammdaten, setzt aber nie Passwort, Status «aktiv» oder Sitzungen zurück. Gebaut (A-154): Änderungen des Altsystems kommen nur in Sätze, die seit der Übernahme unverändert sind; in Helios geänderte Rechte (Kopf) überschreibt ein späterer Lauf nicht; gelöschte Rollen nur, wenn wirksame Rechte oder Konten auf sie zeigen |
| Bericht | nur alte Schlüssel und Anzahlen, keine E-Mail-Adressen und Namen (`GP` 5, letzter Satz) |

### 7.4 Reihenfolge

Nach `GP` 5: Schritt 0 (`identity`, `departments`, `countries`, `customers`, `addresses`, `dossiers`, `orders` …) und die
Lagerkunden aus Teil 1 (Befehl nach `wms-kern-entwurf.md`, hier `wms-clients` genannt) müssen gelaufen sein; die Schritte
1 bis 5 des Gesamtplans (Mietkonto, Lager, Kundenlager) sind keine Voraussetzung.

| Schritt | nach | Exporte (`--db XS_WMS_DATA_Welti --only`) | Befehle in dieser Reihenfolge | Bemerkung |
|---|---|---|---|---|
| W-P1 | Schritt 0, Teil 1 `wms-clients`; Welle W5 (WP6); Gesamtreihenfolge `GL` 7.4 | `portal-access`, `portal-accounts`, `portal-addresses`, `portal-settings` | `portal-access` → `portal-accounts` → `portal-addresses` → `portal-settings` | je zuerst `--dry-run --report`, dann ohne; Aufruf `Helios.LegacyImport <befehl> --dir output/export/masterdata --tenant <Guid> [--report]` |
| W-P2 | Stichtag, nach W-P1 und Freischaltung des Portal-Hosts | – | intern «Einladungen an alle übernommenen Konten senden» (`POST …/invitations/send-pending`) | kein Befehl der Übernahme: die Übernahme sendet nie Mails |

Probeläufe vor dem Stichtag sind wiederholbar; am Stichtag läuft W-P1 nach dem letzten Export erneut, damit seither im
alten Portal angelegte Konten und Adressen dabei sind (C-079: keine Brücke). Die Portaldaten der Aufträge legt Teil 1
mit `wms-orders` an (7.6, A-163).

### 7.5 Nicht übernommen

Passwort-Hashes und Sicherheitsstempel (`AspNetUsers`), Mastertoken (`strToken`), Mobilpasswörter, Logdateien,
Zeilen «nicht berechtigt» der Rechte, `IsReadOnly`/`IsDelete`, leere Tabellen und Importreste (7.1). Interne
WMS-Benutzer übernimmt Teil 1 bzw. 3 (B-6).

### 7.6 Portaldaten übernommener Lageraufträge (Teil 1, Paket WUP, A-163)

Der Befehl `wms-orders` von Teil 1 (`IMP/WmsOrderPortalImport.cs`) legt je übernommenem Lagerauftrag eine Zeile
`wms_order_portal_data` (3.2) an, so wie das Portal sie beim Anlegen schreibt; gelesen wird wie
`WP/usp_WEBAPI_ORDE_GetOrder.sql:215-237` (Kopf und Etappe), `:305-307` (ohne CR) und `:374-398` (Adressen).

| Gegenstand | Regel |
|---|---|
| Zeile | eine je Auftrag, an der Etappe 1 (nicht gelöschte ERP-Etappe mit der kleinsten Nummer; gespeichert wird deren Nummer); ohne übernommene Etappe oder ERP-Auftrag keine Zeile, Bericht |
| Bemerkungen | Umfang ohne alle vorangestellten «Titel + Zeilenumbruch» und ohne CR (berichtigt WF-P07); bleibt nur der Titel, sind sie leer |
| Gebäude-Nr. | aus «Firma» der Etappenadresse nur, wenn sie eine Zahl grösser 0 ist, sonst leer; Firmen mit Text werden gezählt |
| Adressen | nur die der Etappe 1, aus `WMS_tblOrderAddress.json` (Pflichtdatei); CR auch in Adressbemerkungen entfernt |
| Datum, Zeit, Status | leere Zeit und leeres Datum bleiben leer; Status 14 nur, wenn die Etappe 14 hat, sonst 15 (WR-P40) |
| Wiederholbarkeit | eine vorhandene Zeile wird nachgeführt, solange sie die Änderungsangaben der Übernahme trägt; im Portal oder in Helios geänderte Zeilen bleiben unverändert (Befund); die gespeicherte Etappe einer vorhandenen Zeile bleibt (Befunde «andere Etappe als die erste», «Etappe fehlt im Export») |

---

## 8. Baupakete

### 8.0 Ordner und Abgleich

Regel aus `GP` 4.1: In einer Welle ändern keine zwei Pakete denselben Ordner oder dieselbe Datei; gemeinsame Dateien nur
der Koordinator. Teil 4 benutzt ausschliesslich Unterordner `Portal` des Bereichs `Wms` und neue Dateinamen:

| Ordner | Paket | Überschneidung mit W1-W4 (`GP` 4.6) | mit den anderen WMS-Teilen (`GL` 4.1) |
|---|---|---|---|
| `W/Domain/Wms/Portal/**`, `W/Application/Wms/Portal/Common/**`, `W/Infrastructure/Persistence/Wms/Portal/**` | WP1 | keine (W1-W4 nur `Locations`, `Stock`, `Rental`, `CustomerStorage` …) | Teil 1 benutzt `…/Wms/<Clients, Items, Serials, Orders, Bookings, Pricing, History, Migration>/**` und **nicht** ganz `…/Persistence/Wms/**` (Bitte an Teil 1; erledigt, `WK` 8.1) |
| `W/Application/Wms/Portal/Accounts/**`, `…/Portal/Access/**`, `W/Infrastructure/Wms/Portal/Accounts/**`, `W/Api/Wms/Portal/Accounts/**`, `W/Api/Wms/Portal/Admin/**`, `I/Warehouse/Wms/Portal/**` | WP2 | keine | Teil 1-3, 5: eigene Unterordner unter `I/Warehouse/Wms/` |
| `W/Application/Wms/Portal/Catalog/**`, `W/Infrastructure/Wms/Portal/Catalog/**`, `W/Api/Wms/Portal/Catalog/**` | WP3 | keine | keine |
| `W/Application/Wms/Portal/Orders/**`, `…/Portal/Notifications/**`, `W/Infrastructure/Wms/Portal/Notifications/**`, `W/Api/Wms/Portal/Orders/**`, `W/Api/Wms/Portal/Notifications/**` | WP4 | keine | Teil 1 `Wms/Orders` liegt nicht unter `Portal` |
| `WEB/warehouse/wms/portal-admin/**`, `H/web/src/portal/**` (Variante B statt dessen `W/Api/Wms/Portal/Legacy/**`) | WP5 | keine (`WEB/warehouse/<structure, bookings, …>`) | Teil 2 `WEB/warehouse/wms/<eigene>`, Teil 3 `WEB/warehouse/wms/scanner` |
| `IMP/Portal*.cs`, `IMP/exports/portal-*.sql` | WP6 | keine (`IMP/Rent*`, `IMP/Warehouse*`, `IMP/CustomerGoods*`) | Teil 1 `IMP/Wms*`, `exports/wms-*` |
| Tests `TW/Wms/Portal/<Teil>/**`, `TI/Warehouse/Wms/Portal/**` | je Paket | keine | Teil 1 `TW/Wms/<eigene>` |

### 8.1 Übersicht

| Nr. | Paket | Welle | Ordner (nur diese) | Voraussetzung |
|---|---|---|---|---|
| **WP1** | **Portal-Kern:** Ids, Werte, Entitäten 3.2, Regeln 4.12, Funktionskatalog, Repositories, Portal-Kontext, Berechtigungsprüfung, Protokoll, Einstellungen, Ports 6.3 mit Ersatz, Fehlercodes, Persistenz | W5 (zuerst) | `W/Domain/Wms/Portal/**`; `W/Application/Wms/Portal/Common/**` (mit `Ports/`); `W/Infrastructure/Persistence/Wms/Portal/**`; Tests `TW/Wms/Portal/Domain/**`, `TW/Wms/Portal/Persistence/**` | Teil 1 B-1 (Signatur); V-P1 |
| **WP2** | **Anmeldung, Konten und Rechte (Server):** Anmeldeschema, Sitzung, Einladung, Passwort, eigenes Konto, Benutzer im Portal, interne Verwaltung der Konten, Rollen, Matrix, Einstellungen, Portal-Zone, Adapter 6.3 | W5 | `W/Application/Wms/Portal/Accounts/**`, `W/Application/Wms/Portal/Access/**`; `W/Infrastructure/Wms/Portal/Accounts/**`; `W/Api/Wms/Portal/Accounts/**`, `W/Api/Wms/Portal/Admin/**`; `I/Warehouse/Wms/Portal/**`; Tests `TW/Wms/Portal/Accounts/**`, `TW/Wms/Portal/Access/**`, `TI/Warehouse/Wms/Portal/**` | WP1 (Signaturen); V-P1 bis V-P4 |
| **WP3** | **Stammdaten-Schnittstelle:** Adressen, Typen, Artikel mit Bildern, Gruppen, Kategorien, Hersteller, Preisberechnung | W5 | `W/Application/Wms/Portal/Catalog/**`; `W/Infrastructure/Wms/Portal/Catalog/**`; `W/Api/Wms/Portal/Catalog/**`; Tests `TW/Wms/Portal/Catalog/**` | WP1; Teil 1 B-2, B-3 (Signaturen) |
| **WP4** | **Aufträge und Benachrichtigungen:** Aufträge lesen, anlegen, ändern, löschen, Kostenstellen, Bestätigung als Download, Ausgangsliste, Versanddienst, interne Liste der Mails | W5 | `W/Application/Wms/Portal/Orders/**`, `W/Application/Wms/Portal/Notifications/**`; `W/Infrastructure/Wms/Portal/Notifications/**`; `W/Api/Wms/Portal/Orders/**`, `W/Api/Wms/Portal/Notifications/**`; Tests `TW/Wms/Portal/Orders/**`, `TW/Wms/Portal/Notifications/**` | WP1; Teil 1 B-4, B-5; Teil 2 B-10 (Signaturen) |
| **WP5** | **Oberflächen:** Maske «Zugriffsberechtigung Web», Baustein «Portal» der Maske «Lagerkunde», Portal-Oberfläche (Variante A) bzw. Fassade (Variante B) | W6 | `WEB/warehouse/wms/portal-admin/**`; `H/web/src/portal/**` (Variante B: `W/Api/Wms/Portal/Legacy/**`, Tests `TW/Wms/Portal/Legacy/**`) | Routen 6.4, 6.5; V-P5 |
| **WP6** | **Übernahme:** vier Befehle, acht Exporte | W5 | `IMP/PortalAccessImport.cs`, `IMP/PortalAccountImport.cs`, `IMP/PortalAddressImport.cs`, `IMP/PortalSettingsImport.cs`, `IMP/PortalImportSupport.cs`, `IMP/exports/portal-*.sql`; Tests `TW/Wms/Portal/Import/**` | WP1; Teil 1 `wms-clients` (zum Lauf) |

Bei weniger Agenten: 4 → WP1+WP6 · WP2 · WP3+WP4 · WP5; 3 → WP1+WP2+WP6 · WP3+WP4 · WP5.
**Zuerst** zusammengeführt wird WP1 (mit der Migration), dann WP2, WP6, WP3, WP4; WP5 in W6.
**Erster nutzbarer Stand:** WP1 + WP2 + WP6 (Konten und Rechte übernommen, interne Verwaltung über die API); **zweiter:**
+ WP3 + WP4 (vollständige Schnittstelle); **dritter:** + WP5 (Oberflächen).
**Stand 17.12.2026:** WP1 bis WP4 und WP6 gebaut und zusammengeführt (W6, A-154; Migration
`20261217121858_WarehouseWmsDevicesPortal`); WP5 folgt mit W7. Abweichungen der Signaturen stehen in 8.2 bis 8.5 als
Kommentar «gebaut» bzw. in 6.4.

### 8.2 Signaturen WP1 (Portal-Kern)

Namensräume `Helios.Modules.Warehouse.Domain.Wms.Portal(.Rules)`, `Helios.Modules.Warehouse.Application.Wms.Portal.Common(.Ports)`.
Stil der Entitäten wie `KE` 8.2 (privater Konstruktor, Fabrik, Regeln als `Result`); Ids nach
`H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Domain/Orders/OrderIds.cs` (`IGuidStronglyTypedId`, UUID v7).

```csharp
// W/Domain/Wms/Portal/PortalIds.cs
public readonly record struct PortalAccountId(Guid Value) : IGuidStronglyTypedId<PortalAccountId>;
public readonly record struct PortalRoleId(Guid Value) : IGuidStronglyTypedId<PortalRoleId>;
public readonly record struct PortalAccessProfileId(Guid Value) : IGuidStronglyTypedId<PortalAccessProfileId>;
public readonly record struct PortalCredentialTokenId(Guid Value) : IGuidStronglyTypedId<PortalCredentialTokenId>;
public readonly record struct PortalSessionId(Guid Value) : IGuidStronglyTypedId<PortalSessionId>;
public readonly record struct PortalAddressId(Guid Value) : IGuidStronglyTypedId<PortalAddressId>;
public readonly record struct PortalClientSettingsId(Guid Value) : IGuidStronglyTypedId<PortalClientSettingsId>;
public readonly record struct PortalNotificationId(Guid Value) : IGuidStronglyTypedId<PortalNotificationId>;

// W/Domain/Wms/Portal/PortalValues.cs
public enum PortalAccountStatus { Invited = 1, Active = 2, Locked = 3, Deactivated = 4 }
public enum PortalTokenPurpose { Invitation = 1, PasswordReset = 2 }
public enum PortalNotificationKind { Confirmation = 1, DispositionNotice = 2, DeletionNotice = 3, Invitation = 4, PasswordReset = 5, PasswordChanged = 6 }
public enum PortalNotificationVariant { New = 1, Change = 2, Reservation = 3, ReservationChange = 4 }   // 4 neu (WR-P52, A-154)
public enum PortalNotificationStatus { Pending = 1, Sent = 2, Failed = 3, Cancelled = 4 }
public sealed record PortalTokenLifetimes(TimeSpan Invitation, TimeSpan PasswordReset);

// W/Domain/Wms/Portal/PortalFunctions.cs (3.5)
public sealed record PortalFunctionInfo(string Key, string? LegacyMethod, string Label, int SortOrder);
public static class PortalFunctions
{
    public const string UsersCreate = "users.create", UsersEdit = "users.edit", UsersRead = "users.read", UsersList = "users.list",
        RolesRead = "roles.read", AddressesEdit = "addresses.edit", AddressesRead = "addresses.read", TypesRead = "types.read",
        ItemsEdit = "items.edit", ItemsRead = "items.read", ItemGroupsEdit = "itemgroups.edit", ItemGroupsRead = "itemgroups.read",
        ItemCategoriesEdit = "itemcategories.edit", ItemCategoriesRead = "itemcategories.read", ManufacturersEdit = "manufacturers.edit",
        ManufacturersRead = "manufacturers.read", PricesCalculate = "prices.calculate", OrdersEdit = "orders.edit",
        OrdersRead = "orders.read", OrdersDelete = "orders.delete", CostCentersRead = "costcenters.read";
    public static IReadOnlyList<PortalFunctionInfo> All { get; }
    public static string? FromLegacyMethod(string? method);           // ohne Rücksicht auf Gross-/Kleinschreibung; null: unbekannt
    public static bool IsKnown(string key);
}

// W/Domain/Wms/Portal/PortalAccount.cs
public sealed record PortalContactData(string FirstName, string LastName, string Street, string Zip, string City, string State,
    string Phone, string Mobile, string Language);
public sealed class PortalAccount : AuditableEntity<PortalAccountId>
{
    public Guid WmsClientId { get; }  public PortalRoleId RoleId { get; }  public string Email { get; }  public string NormalizedEmail { get; }
    public PortalContactData Contact { get; }  public PortalAccountStatus Status { get; }  public string? PasswordHash { get; }
    public DateTimeOffset? PasswordChangedAt { get; }  public int FailedSignIns { get; }  public DateTimeOffset? LockedOutUntil { get; }
    public DateTimeOffset? LastSignInAt { get; }  public DateTimeOffset? InvitedAt { get; }  public string? InvitedBy { get; }
    public bool IsMainAccount { get; }  public string? LegacyIdentityId { get; }  public int? LegacyUserId { get; }
    public static string Normalize(string email);
    public static Result<PortalAccount> Invite(Guid wmsClientId, PortalRoleId roleId, string email, PortalContactData contact,
        bool isMainAccount, DateTimeOffset now, string invitedBy);                                             // WR-P02
    public static PortalAccount Import(Guid wmsClientId, PortalRoleId roleId, string email, PortalContactData contact,
        PortalAccountStatus status, bool isMainAccount, string legacyIdentityId, int? legacyUserId);           // 7.3
    public Result SetPassword(string passwordHash, DateTimeOffset now);                                       // eingeladen/aktiv → aktiv; Fehlversuche 0
    public bool CanSignIn(DateTimeOffset now);                                                                // aktiv, nicht zeitlich gesperrt (WR-P06)
    public void RecordSignIn(DateTimeOffset now);
    public void RecordFailedSignIn(DateTimeOffset now, int maxFailed, TimeSpan lockout);
    public Result ChangeContact(PortalContactData contact);
    public Result ChangeRole(PortalRoleId roleId);
    public Result ChangeEmail(string email, DateTimeOffset now);                                              // → eingeladen, Passwort leer (WR-P10)
    public Result Lock();  public Result Unlock();  public Result Deactivate();  public Result Reactivate(DateTimeOffset now);
    public Result ResetInvitation(DateTimeOffset now, string invitedBy);                                      // nur «eingeladen»
}

// W/Domain/Wms/Portal/PortalRole.cs
public sealed class PortalRole : AuditableEntity<PortalRoleId>
{
    public int Number { get; }  public string Name { get; }  public string Description { get; }  public bool IsActive { get; }  public int? LegacyId { get; }
    public static Result<PortalRole> Create(int number, string name, string description, int? legacyId);
    public Result Update(string name, string description);
    public Result Deactivate(bool hasActiveAccounts);                                                         // WR-P20
    public void Activate();
}

// W/Domain/Wms/Portal/PortalAccessProfile.cs
public sealed class PortalPermission : Entity<Guid>
{
    public PortalRoleId RoleId { get; }  public string Function { get; }  public bool IsEnabled { get; }  public int? LegacyId { get; }
}
public sealed class PortalAccessProfile : AuditableEntity<PortalAccessProfileId>
{
    public Guid WmsClientId { get; }  public IReadOnlyList<PortalPermission> Permissions { get; }
    public static PortalAccessProfile Create(Guid wmsClientId);
    public Result Set(PortalRoleId roleId, string function, bool isEnabled, int? legacyId = null);           // unbekannte Funktion: Fehler
    public IReadOnlySet<string> EnabledFunctions(PortalRoleId roleId);
}

// W/Domain/Wms/Portal/PortalCredentialToken.cs, PortalSession.cs, PortalEvent.cs
public sealed class PortalCredentialToken : AggregateRoot<PortalCredentialTokenId>
{
    public Guid TenantId { get; }  public PortalAccountId AccountId { get; }  public PortalTokenPurpose Purpose { get; }  public string TokenHash { get; }
    public DateTimeOffset CreatedAt { get; }  public DateTimeOffset ExpiresAt { get; }  public DateTimeOffset? UsedAt { get; }
    public DateTimeOffset? RevokedAt { get; }  public string CreatedBy { get; }
    public static PortalCredentialToken Issue(Guid tenantId, PortalAccountId accountId, PortalTokenPurpose purpose, string tokenHash,
        DateTimeOffset now, PortalTokenLifetimes lifetimes, string createdBy);
    public bool IsUsable(DateTimeOffset now);
    public Result Use(DateTimeOffset now);
    public void Revoke(DateTimeOffset now);
}
public sealed class PortalSession : AggregateRoot<PortalSessionId>
{
    public Guid TenantId { get; }  public PortalAccountId AccountId { get; }  public string TokenHash { get; }  public DateTimeOffset CreatedAt { get; }
    public DateTimeOffset LastSeenAt { get; }  public DateTimeOffset ExpiresAt { get; }  public DateTimeOffset? EndedAt { get; }
    public string? EndReason { get; }  public string ClientAddress { get; }  public string UserAgent { get; }
    public static PortalSession Start(Guid tenantId, PortalAccountId accountId, string tokenHash, DateTimeOffset now, TimeSpan absolute,
        string clientAddress, string userAgent);
    public bool IsActive(DateTimeOffset now, TimeSpan idle);
    public void Touch(DateTimeOffset now);
    public void End(DateTimeOffset now, string reason);
}
public sealed record PortalEvent(Guid Id, Guid TenantId, Guid? WmsClientId, Guid? AccountId, string Kind, DateTimeOffset At,
    string Actor, Guid? SubjectId, string? Detail);                                                          // nur anhängen

// W/Domain/Wms/Portal/PortalAddress.cs, PortalClientSettings.cs, PortalNotification.cs
public sealed record PortalAddressData(int? BuildingNumber, string ShortName, string Name, string FirstName, string AddressLine1,
    string AddressLine2, string AddressLine3, string BuildingCode, string Zip, string City, Guid? CountryId, string Phone, string Mobile,
    string Email, string Web);
public sealed class PortalAddress : AuditableEntity<PortalAddressId>
{
    public Guid WmsClientId { get; }  public int Number { get; }  public PortalAddressData Data { get; }  public bool IsActive { get; }  public int? LegacyId { get; }
    public static Result<PortalAddress> Create(Guid wmsClientId, int number, PortalAddressData data, int? legacyId = null);   // WR-P25
    public Result Update(PortalAddressData data);
    public void Deactivate();  public void Reactivate();                                                      // nur Übernahme (WR-P26, A-154)
}
public sealed class PortalClientSettings : AuditableEntity<PortalClientSettingsId>
{
    public Guid WmsClientId { get; }  public bool IsEnabled { get; }  public IReadOnlyList<string> ConfirmationRecipients { get; }
    public string? ConfirmationText { get; }  public bool ShowItemPrices { get; }  public int? LegacyId { get; }   // gebaut: string? im RichText-Format (A-154)
    public static PortalClientSettings Create(Guid wmsClientId, int? legacyId = null);
    public void Update(bool isEnabled, IReadOnlyList<string> confirmationRecipients, string? confirmationText, bool showItemPrices);   // gebaut (A-154)
}
public sealed record PortalNotificationSnapshot(string OrderNumber, int TaskNumber, string Title, long? DossierNumber, string ContactEmail,
    DateOnly? ExecutionDate, Guid? ResponsibleUserId);
public sealed class PortalNotification : AggregateRoot<PortalNotificationId>
{
    public Guid TenantId { get; }  public Guid WmsClientId { get; }  public PortalNotificationKind Kind { get; }
    public PortalNotificationVariant? Variant { get; }  public bool IsUrgent { get; }  public Guid? OrderId { get; }  public Guid? TaskId { get; }
    public PortalAccountId? AccountId { get; }  public PortalNotificationSnapshot? Snapshot { get; }  public PortalNotificationStatus Status { get; }
    public int Attempts { get; }  public DateTimeOffset? NextAttemptAt { get; }  public string? LastError { get; }
    public DateTimeOffset CreatedAt { get; }  public DateTimeOffset? SentAt { get; }
    public static PortalNotification ForOrder(Guid tenantId, Guid wmsClientId, PortalNotificationKind kind, PortalNotificationVariant variant,
        bool isUrgent, Guid orderId, Guid taskId, PortalAccountId actor, PortalNotificationSnapshot snapshot, DateTimeOffset now);
    public static PortalNotification ForAccount(Guid tenantId, Guid wmsClientId, PortalNotificationKind kind, PortalAccountId accountId, DateTimeOffset now);
    public void MarkSent(DateTimeOffset now);
    public void MarkAttemptFailed(DateTimeOffset now, string errorCode);                                      // WR-P55 über PortalNotificationRules
    public Result Resend(DateTimeOffset now);  public Result Cancel(DateTimeOffset now);
}

// W/Domain/Wms/Portal/IPortalRepositories.cs
public interface IPortalAccountRepository
{
    Task<PortalAccount?> GetAsync(PortalAccountId id, CancellationToken cancellationToken);
    Task<PortalAccount?> FindByEmailAsync(string normalizedEmail, CancellationToken cancellationToken);    // über alle Mandanten (Anmeldung)
    Task<PortalAccount?> FindByLegacyIdentityIdAsync(string legacyIdentityId, CancellationToken cancellationToken);
    Task<IReadOnlyList<PortalAccount>> ListByClientAsync(Guid wmsClientId, bool includeDeactivated, CancellationToken cancellationToken);
    Task<IReadOnlyList<PortalAccount>> ListPendingInvitationsAsync(Guid? wmsClientId, CancellationToken cancellationToken);
    Task<bool> AnyActiveWithRoleAsync(PortalRoleId roleId, CancellationToken cancellationToken);
    void Add(PortalAccount account);
}
public interface IPortalRoleRepository { Task<PortalRole?> GetAsync(PortalRoleId id, CancellationToken ct); Task<IReadOnlyList<PortalRole>> ListAsync(bool includeInactive, CancellationToken ct); Task<PortalRole?> FindByLegacyIdAsync(int legacyId, CancellationToken ct); void Add(PortalRole role); }
public interface IPortalAccessRepository { Task<PortalAccessProfile?> GetByClientAsync(Guid wmsClientId, CancellationToken ct); void Add(PortalAccessProfile profile); }
public interface IPortalTokenRepository { Task<PortalCredentialToken?> FindByHashAsync(string tokenHash, CancellationToken ct); Task<IReadOnlyList<PortalCredentialToken>> ListOpenAsync(PortalAccountId accountId, PortalTokenPurpose purpose, CancellationToken ct); void Add(PortalCredentialToken token); }
public interface IPortalSessionRepository { Task<PortalSession?> FindByHashAsync(string tokenHash, CancellationToken ct); Task<IReadOnlyList<PortalSession>> ListActiveAsync(PortalAccountId accountId, CancellationToken ct); void Add(PortalSession session); }
public interface IPortalAddressRepository { Task<PortalAddress?> GetAsync(Guid wmsClientId, PortalAddressId id, CancellationToken ct); Task<int> NextNumberAsync(Guid wmsClientId, CancellationToken ct); Task<PortalAddress?> FindByLegacyIdAsync(int legacyId, CancellationToken ct); void Add(PortalAddress address); }
public interface IPortalClientSettingsRepository { Task<PortalClientSettings?> GetByClientAsync(Guid wmsClientId, CancellationToken ct); void Add(PortalClientSettings settings); }
public interface IPortalNotificationRepository { Task<IReadOnlyList<PortalNotification>> ListDueAsync(DateTimeOffset now, int take, CancellationToken ct); Task<PortalNotification?> GetAsync(PortalNotificationId id, CancellationToken ct); void Add(PortalNotification notification); }

// W/Application/Wms/Portal/Common/PortalRequestContext.cs
public sealed record PortalPrincipal(PortalAccountId AccountId, Guid TenantId, Guid WmsClientId, int ClientNumber, PortalRoleId RoleId,
    string Email, string Language, PortalSessionId SessionId, IReadOnlySet<string> Functions, bool IsMainAccount);
public interface IPortalRequestContext { PortalPrincipal? Current { get; } void Set(PortalPrincipal principal); }   // scoped; liest der Host (V-P2)
public interface IPortalAccessGuard
{
    Result<PortalPrincipal> RequireSignedIn();                                       // 401
    Result<PortalPrincipal> Require(string function);                               // 403 (WR-P14)
}
public interface IPortalEventLog { void Append(string kind, Guid? wmsClientId, PortalAccountId? accountId, Guid? subjectId, string? detail); } // Akteur aus dem Kontext
public interface IPortalCredentialLinks                                               // Umsetzung WP2, benutzt vom Versanddienst (WP4)
{
    Task<Result<string>> CreateLinkAsync(PortalAccountId accountId, PortalTokenPurpose purpose, CancellationToken cancellationToken);   // widerruft ältere, liefert die URL
}
public interface IPortalAccountLookup                                                 // für Teil 1 (B-6)
{
    Task<IReadOnlyDictionary<int, Guid>> MapLegacyUsersAsync(IReadOnlyCollection<int> legacyUserIds, CancellationToken cancellationToken);
}
public interface IPortalPasswordHasher { string Hash(string password); bool Verify(string hash, string password); }  // über V-P1 auf IPasswordHasher

// W/Application/Wms/Portal/Common/PortalSettings.cs – Abschnitt Helios:Warehouse:Wms:Portal (8.8)
public sealed class PortalSettings
{
    public const string SectionName = "Helios:Warehouse:Wms:Portal";
    public string PublicHost { get; set; } = "";          public string PublicBaseUrl { get; set; } = "";
    public int SessionIdleMinutes { get; set; } = 60;     public int SessionAbsoluteHours { get; set; } = 12;
    public int MaxFailedSignIns { get; set; } = 5;        public int LockoutMinutes { get; set; } = 15;
    public int PasswordMinLength { get; set; } = 12;      public int InvitationHours { get; set; } = 72;
    public int PasswordResetMinutes { get; set; } = 60;   public int MaxUploadMegabytes { get; set; } = 10;
    public int MaxRequestMegabytes { get; set; } = 25;    public Dictionary<int, int[]?> TypeGroups { get; set; } = new();
    public string DispositionMail { get; set; } = "";     public string MailFrom { get; set; } = "";
    public string[] ModulePermissions { get; set; } = []; public int EventRetentionDays { get; set; } = 365;
    public int SessionRetentionDays { get; set; } = 90;   public PortalNotificationSettings Notifications { get; set; } = new();
}
public sealed class PortalNotificationSettings { public bool? Enabled { get; set; } public int IntervalSeconds { get; set; } = 60; public int BatchSize { get; set; } = 50; }

// W/Application/Wms/Portal/Common/PortalErrors.cs – Fehlercodes «warehouse.wms.portal.<…>»
//   sign_in_failed, account_locked, invalid_link, password_rule, function_missing, not_found, role_not_assignable,
//   main_account_protected, own_account, email_taken, status_invalid, item_not_found, upload_too_large, upload_type, version_conflict
//   gebaut zusätzlich (A-154, A-160): role_in_use, function_unknown, current_password (PortalAccountSupport);
//   RequestTooLarge = upload_too_large mit Regel WR-P60; bei 401/403/404 steht der Portal-Code in errors[0].rule
// Ports 6.3 in W/Application/Wms/Portal/Common/Ports/ mit Unavailable<…>.

// W/Infrastructure/Persistence/Wms/Portal/WmsPortalRegistration.cs
public static IServiceCollection AddWmsPortalFoundation(this IServiceCollection services, IConfiguration configuration);
//   Konfigurationen der zehn Tabellen, Repositories, PortalRequestContext (scoped), PortalAccessGuard, PortalEventLog,
//   PortalAccountLookup, PortalSettings, TryAddScoped der drei Ersatz-Umsetzungen; gebaut zusätzlich
//   PortalSettingsStartupCheck (IHostedService, prüft die Einstellungen beim Start; A-154).
```

### 8.3 Signaturen WP2 (Anmeldung, Konten und Rechte)

```csharp
// W/Application/Wms/Portal/Accounts/PortalAuthCommands.cs
public sealed record PortalSessionDto(Guid AccountId, string Email, string DisplayName, string Language, int ClientNumber, string ClientName,
    IReadOnlyList<string> Functions, DateTimeOffset ExpiresAt);
public sealed record SignInPortal(string Email, string Password, string ClientAddress, string UserAgent) : ICommand<PortalSignInResult>;
public sealed record PortalSignInResult(string SessionToken, PortalSessionDto Session);         // Token nur für das Cookie
public sealed record SignOutPortal : ICommand;
public sealed record GetPortalSession : IQuery<PortalSessionDto>;
public sealed record RequestPortalPasswordReset(string Email) : ICommand;                         // immer Erfolg (WR-P08)
public sealed record ConfirmPortalPasswordReset(string Token, string NewPassword) : ICommand;
public sealed record PortalInvitationDto(string MaskedEmail, DateTimeOffset ExpiresAt, int PasswordMinLength);
public sealed record CheckPortalInvitation(string Token) : IQuery<PortalInvitationDto>;
public sealed record AcceptPortalInvitation(string Token, string NewPassword, string ClientAddress, string UserAgent) : ICommand<PortalSignInResult>;
public sealed record ChangeMyPortalPassword(string CurrentPassword, string NewPassword) : ICommand;
// Authentifizierung je Anfrage (vom Handler gerufen, kein MediatR):
public interface IPortalSessionAuthenticator { Task<PortalPrincipal?> AuthenticateAsync(string token, bool countAsActivity, CancellationToken ct); }

// W/Application/Wms/Portal/Accounts/PortalUserCommands.cs
public sealed record PortalUserInput(string Email, PortalContactData Contact, Guid RoleId);
public sealed record PortalUserDto(Guid Id, uint Version, string Email, PortalContactData Contact, Guid RoleId, string RoleName,
    PortalAccountStatus Status, DateTimeOffset? LastSignInAt, bool IsMainAccount);
public sealed record GetMyPortalAccount : IQuery<PortalUserDto>;
public sealed record UpdateMyPortalAccount(uint Version, PortalContactData Contact) : ICommand;
public sealed record GetMyPortalPermissions : IQuery<IReadOnlyList<string>>;
public sealed record ListPortalUsers(int Page = 1, int PageSize = 100, string? Search = null) : IQuery<PagedResult<PortalUserDto>>;
public sealed record GetPortalUser(Guid Id) : IQuery<PortalUserDto>;
public sealed record InvitePortalUser(PortalUserInput Input) : ICommand<Guid>;                     // WR-P02, WR-P03
public sealed record UpdatePortalUser(Guid Id, uint Version, PortalUserInput Input) : ICommand;    // WR-P03, WR-P10
public sealed record LockPortalUser(Guid Id, uint Version) : ICommand;
public sealed record UnlockPortalUser(Guid Id, uint Version) : ICommand;
public sealed record ResendPortalInvitation(Guid Id) : ICommand;
public sealed record PortalRoleDto(Guid Id, int Number, string Name, string Description, bool IsActive, uint Version = 0);   // Version gebaut (A-154)
public sealed record ListPortalRoles : IQuery<IReadOnlyList<PortalRoleDto>>;                       // Portal: nur aktive

// W/Application/Wms/Portal/Access/PortalAdminCommands.cs (intern, Rechte warehouse.wms.portalaccess.*)
public static class PortalAdminPermissions { public const string Prefix = "warehouse.wms.portalaccess"; public const string View = Prefix + ".view", Edit = Prefix + ".edit", Delete = Prefix + ".delete"; }
public sealed record PortalAccessCell(Guid RoleId, string Function, bool IsEnabled);
public sealed record PortalAccessMatrixDto(Guid ClientId, uint Version, IReadOnlyList<PortalRoleDto> Roles, IReadOnlyList<PortalFunctionInfo> Functions,
    IReadOnlyList<PortalAccessCell> Cells);
public sealed record GetPortalAccessMatrix(Guid ClientId) : IQuery<PortalAccessMatrixDto>;
public sealed record SavePortalAccessMatrix(Guid ClientId, uint? Version, IReadOnlyList<PortalAccessCell> Changes) : ICommand<uint>;   // WR-P16
public sealed record ListPortalRolesAdmin(bool IncludeInactive = true) : IQuery<IReadOnlyList<PortalRoleDto>>;
public sealed record SavePortalRole(Guid? Id, uint? Version, int Number, string Name, string Description, bool IsActive) : ICommand<Guid>;
public sealed record PortalClientSettingsDto(Guid ClientId, uint Version, bool IsEnabled, IReadOnlyList<string> ConfirmationRecipients,
    RichTextModel? ConfirmationText, bool ShowItemPrices);
public sealed record GetPortalClientSettings(Guid ClientId) : IQuery<PortalClientSettingsDto>;
public sealed record SavePortalClientSettings(Guid ClientId, uint? Version, bool IsEnabled, IReadOnlyList<string> ConfirmationRecipients,
    RichTextModel? ConfirmationText, bool ShowItemPrices) : ICommand<uint>;                                // Sperre beendet Sitzungen (WR-P07)
public sealed record PortalAccountAdminDto(Guid Id, uint Version, string Email, PortalContactData Contact, Guid RoleId, string RoleName,
    PortalAccountStatus Status, DateTimeOffset? LastSignInAt, DateTimeOffset? InvitedAt, bool HasOpenInvitation, bool IsMainAccount);
public sealed record ListPortalAccountsAdmin(Guid ClientId, bool IncludeDeactivated = false) : IQuery<IReadOnlyList<PortalAccountAdminDto>>;
public sealed record InvitePortalAccountAdmin(Guid ClientId, PortalUserInput Input, bool IsMainAccount) : ICommand<Guid>;
public sealed record UpdatePortalAccountAdmin(Guid Id, uint Version, PortalUserInput Input) : ICommand;
public sealed record LockPortalAccountAdmin(Guid Id, uint Version) : ICommand;
public sealed record UnlockPortalAccountAdmin(Guid Id, uint Version) : ICommand;
public sealed record ReactivatePortalAccount(Guid Id, uint Version) : ICommand;
public sealed record DeactivatePortalAccount(Guid Id, uint Version) : ICommand;
public sealed record ResendPortalInvitationAdmin(Guid Id) : ICommand;
public sealed record PortalEventDto(DateTimeOffset At, string Kind, string Actor, string? Detail);
public sealed record ListPortalAccountEvents(Guid Id, int Take = 100) : IQuery<IReadOnlyList<PortalEventDto>>;
public sealed record SendPendingPortalInvitations(Guid? ClientId) : ICommand<int>;                        // 5.12

// W/Infrastructure/Wms/Portal/Accounts/: PortalSessionAuthenticator, PortalCredentialLinks (IPortalCredentialLinks),
//   PortalPasswordHasher (über V-P1), PortalSessionCleanup (Aufbewahrung, WR-P61); AddWmsPortalAccounts()

// W/Api/Wms/Portal/Accounts/PortalAuthentication.cs
public static class PortalAuthentication
{
    public const string SchemeName = "HeliosPortal";
    public const string CookieName = "__Host-helios_portal", DevelopmentCookieName = "helios_portal";
    public const string SignInRateLimit = "portal-sign-in", PasswordResetRateLimit = "portal-password-reset";
    public const string RoutePrefix = "api/portal/v1";
}
public sealed class PortalAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions> { }   // Muster SessionAuthentication.cs:64-122
public static class PortalApiRegistration
{
    public static IServiceCollection AddWmsPortalApi(this IServiceCollection services, IConfiguration configuration);   // V-P3
    public static IApplicationBuilder UseWmsPortalZone(this IApplicationBuilder app);                                   // V-P4
}
// Controller: PortalAuthController, PortalMeController, PortalUsersController (api/portal/v1/…);
// W/Api/Wms/Portal/Admin/: PortalAccessAdminController, PortalAccountsAdminController, PortalClientSettingsController (api/v1/warehouse/wms/portal/…)
// I/Warehouse/Wms/Portal/: PortalTypeDirectoryAdapter, PortalStaffDirectoryAdapter, PortalCountryDirectoryAdapter (gebaut in einer
//   Datei PortalDirectoryAdapters.cs, A-154),
//   WmsPortalIntegrationRegistration.AddWarehouseWmsPortalIntegration(this IServiceCollection services)
```

### 8.4 Signaturen WP3 (Stammdaten-Schnittstelle)

```csharp
// W/Application/Wms/Portal/Catalog/PortalAddressCommands.cs
public sealed record PortalAddressDto(Guid Id, uint Version, int Number, PortalAddressData Data, string CountryName, bool IsActive);
public sealed record SearchPortalAddresses(string? Name, string? Street, string? Zip, string? City,
    int Page = 1, int PageSize = 100) : IQuery<PagedResult<PortalAddressDto>>;                        // WR-P27; IncludeInactive entfällt (A-154)
public sealed record GetPortalAddress(Guid Id) : IQuery<PortalAddressDto>;
public sealed record CreatePortalAddress(PortalAddressData Data) : ICommand<Guid>;
public sealed record UpdatePortalAddress(Guid Id, uint Version, PortalAddressData Data) : ICommand;
// DeactivatePortalAddress entfällt (A-154, WR-P26)
public sealed record PortalCountryDto(Guid Id, string IsoAlpha2, string Name);                                // neu (A-154)
public sealed record ListPortalCountries : IQuery<IReadOnlyList<PortalCountryDto>>;                     // GET countries, WR-P25

// W/Application/Wms/Portal/Catalog/PortalTypeQueries.cs
public sealed record ListPortalTypes(int Group) : IQuery<IReadOnlyList<PortalTypeValue>>;            // WR-P29

// W/Application/Wms/Portal/Catalog/PortalItemCommands.cs
public sealed record PortalItemQuery(Guid? ItemId, string? Number, Guid? GroupId, Guid? ManufacturerId, string? Search, bool OnlyAvailable,
    bool OnlyReserved, int Page = 1, int PageSize = 100, string? SortBy = null, bool Descending = false) : IQuery<PagedResult<PortalItemDto>>;
public sealed record PortalItemDto(WmsItemView Item, IReadOnlyList<WmsItemPrice>? Prices);           // Preise nur nach WR-P34
public sealed record GetPortalItem(Guid Id) : IQuery<PortalItemDto>;
public sealed record SavePortalItem(Guid? Id, uint? Version, WmsItemInput Input) : ICommand<Guid>;
public sealed record AddPortalItemPicture(Guid ItemId, string FileName, string ContentType, string Description, byte[] Content) : ICommand<Guid>; // WR-P32
public sealed record RemovePortalItemPicture(Guid ItemId, Guid PictureId) : ICommand;
public sealed record OpenPortalItemPicture(Guid ItemId, Guid PictureId, WmsPictureSize Size) : IQuery<WmsPictureContent>;
public sealed record ListPortalItemGroups(string? Search) : IQuery<IReadOnlyList<WmsNamedEntry>>;
public sealed record SavePortalItemGroup(Guid? Id, WmsNamedEntryInput Input) : ICommand<Guid>;
public sealed record ListPortalItemCategories(string? Search) : IQuery<IReadOnlyList<WmsNamedEntry>>;
public sealed record SavePortalItemCategory(Guid? Id, WmsNamedEntryInput Input) : ICommand<Guid>;
public sealed record ListPortalManufacturers(string? Company) : IQuery<IReadOnlyList<WmsManufacturerView>>;
public sealed record SavePortalManufacturer(Guid? Id, WmsManufacturerInput Input) : ICommand<Guid>;

// W/Application/Wms/Portal/Catalog/PortalPriceQueries.cs
public sealed record CalculatePortalPrices(WmsPriceRequest Request) : IQuery<IReadOnlyList<WmsPriceLine>>;   // WR-P36 (eindeutige Positions-Nr.)

// W/Infrastructure/Wms/Portal/Catalog/PortalAddressReadStore.cs (Suche, parametrisiert); AddWmsPortalCatalog()
// W/Api/Wms/Portal/Catalog/: PortalAddressesController, PortalTypesController, PortalItemsController (mit Bildern),
//   PortalItemGroupsController, PortalItemCategoriesController, PortalManufacturersController, PortalPricesController
```

### 8.5 Signaturen WP4 (Aufträge und Benachrichtigungen)

```csharp
// W/Application/Wms/Portal/Orders/PortalOrderCommands.cs
public sealed record PortalOrderQuery(WmsPortalOrderFilter Filter, int Page = 1, int PageSize = 100, string? SortBy = null, bool Descending = false)
    : IQuery<PagedResult<PortalOrderDto>>;                                                              // WR-P38
public sealed record PortalOrderDto(WmsPortalOrderView Order, int PortalStatus);                    // WR-P39
public sealed record SearchPortalOrders(PortalOrderQuery Query) : IQuery<PagedResult<PortalOrderDto>>;
public sealed record GetPortalOrder(Guid Id) : IQuery<PortalOrderDto>;
public sealed record OpenPortalOrderDocument(Guid OrderId, Guid DocumentId) : IQuery<WmsDocumentContent>;
public sealed record GetPortalOrderConfirmation(Guid OrderId) : IQuery<WmsPdf>;                     // B-10, ohne Mail
public sealed record PortalOrderSaved(Guid OrderId, uint Version, string OrderNumber, long? DossierNumber, int PortalStatus);
public sealed record CreatePortalOrder(WmsPortalOrderInput Input, Guid IdempotencyKey) : ICommand<PortalOrderSaved>;        // WR-P40 bis WR-P45, WR-P50
public sealed record UpdatePortalOrder(Guid Id, uint Version, WmsPortalOrderInput Input, Guid IdempotencyKey) : ICommand<PortalOrderSaved>;
public sealed record DeletePortalOrder(Guid Id, Guid IdempotencyKey) : ICommand;                                         // WR-P51
public sealed record ListPortalCostCenters : IQuery<IReadOnlyList<string>>;                                              // WR-P43

// W/Application/Wms/Portal/Notifications/
public sealed record PortalMail(IReadOnlyList<string> To, IReadOnlyList<string> Cc, string Subject, string HtmlBody, MailAttachment? Attachment);
public interface IPortalMailComposer { Task<Result<PortalMail>> ComposeAsync(PortalNotification notification, CancellationToken cancellationToken); } // WR-P49 bis WR-P57
public sealed record RunPortalNotifications(int Take) : ICommand<int>;                                 // ein Lauf je Mandant; Anzahl gesendet
public sealed record PortalNotificationDto(Guid Id, PortalNotificationKind Kind, PortalNotificationVariant? Variant, string? OrderNumber,
    PortalNotificationStatus Status, int Attempts, string? LastError, DateTimeOffset CreatedAt, DateTimeOffset? SentAt);
public sealed record ListPortalNotifications(Guid ClientId, PortalNotificationStatus? Status) : IQuery<IReadOnlyList<PortalNotificationDto>>;
public sealed record ResendPortalNotification(Guid Id) : ICommand;
public sealed record CancelPortalNotification(Guid Id) : ICommand;
public static class PortalNotificationPermissions { public const string JobName = "wms-portal-mail"; }     // system:wms-portal-mail
//   gebaut (A-154): JobPermissions = portalaccess.edit, Aufträge lesen, Lagerkunden lesen; Cc geht beim Senden mit in «An»
//   (IMailSender ohne Kopie); Vorgangsschlüssel über PortalOrderSupport (OperationPrefix «op:», ReplayWindow 7 Tage)

// W/Infrastructure/Wms/Portal/Notifications/PortalNotificationWorker.cs – Muster OfferFollowUpWorker
public sealed class PortalNotificationWorker(IBackgroundRunner runner, PortalSettings settings, IDateTimeProvider clock,
    ILogger<PortalNotificationWorker> logger) : BackgroundService
{
    public Task<int> RunOnceAsync(CancellationToken cancellationToken);
}
public static IServiceCollection AddWmsPortalOrders(this IServiceCollection services);   // Handler-Hilfen, Composer, Worker (AddHostedService)
// Aufrufe in den Kern: IWmsPortalOrderIntake, IWmsPortalOrderDirectory (B-4, B-5; Umsetzung WAP, A-156)

// W/Api/Wms/Portal/Orders/PortalOrdersController.cs (api/portal/v1/orders), W/Api/Wms/Portal/Notifications/PortalNotificationsController.cs (intern)
```

### 8.6 Signaturen WP5 (Oberflächen, W6)

| Datei | Inhalt |
|---|---|
| `WEB/warehouse/wms/portal-admin/PortalAccessPage.tsx` | Maske «Zugriffsberechtigung Web» nach 2.4 und 5.7: `export function PortalAccessPage(props: ScreenProps): JSX.Element` (Bildschirmschlüssel `ContextAccessWeb`) |
| `WEB/warehouse/wms/portal-admin/PortalClientPanel.tsx` | Bereich «Portal» der Maske «Lagerkunde» nach 5.1, 5.6 (B-9) |
| `WEB/warehouse/wms/portal-admin/portalAdminApi.ts` | Aufrufe der Routen 6.5 |
| `H/web/src/portal/main.tsx`, `PortalApp.tsx`, `portalApi.ts` | eigener Einstieg (V-P5), eigene Anmeldung, kein internes Menü; Farben und Aufbau nach dem Erscheinungsbild von Helios (Reg. C-084) |
| `H/web/src/portal/auth/*` | Anmelden, Passwort vergessen, Einladung annehmen, Passwort setzen |
| `H/web/src/portal/orders/*` | Auftragsliste, Auftrag erfassen/ändern (Adressen aus dem Adressbuch, Artikel mit Vorschaubild und Verfügbarkeit, Preis), Einzelansicht mit Dokumenten und Bestätigung (PDF); Einsatzstelle Teil 5 (B-11) |
| `H/web/src/portal/items/*`, `addresses/*`, `users/*`, `account/*` | Artikel mit Bildern, Gruppen, Kategorien, Hersteller; Adressbuch; Benutzer; Mein Konto |
| Variante B statt `H/web/src/portal/**`: `W/Api/Wms/Portal/Legacy/**` | Fassade 6.7 (`LegacyAccountController`, `LegacyAuthenticationController`, `LegacyAddressController`, `LegacyTypeController`, `LegacyItemController`, `LegacyOrderController`, `LegacyTokenEndpoint`), Abbildung auf die Befehle 8.3 bis 8.5 |

Sichtbar ist nur, was `GET me/permissions` erlaubt; die Rechte prüft der Server (`_auftrag-bau.md` Regel 7).

Stand 17.12.2026: WP5 ist nicht gebaut und folgt mit W7 (A-154). Vorhanden sind die Routen 6.4 und 6.5, der Menüeintrag
«Zugriffsberechtigung Web» (Bildschirm `ContextAccessWeb`, Menü «WMS») und in der Maske «Lagerkunde» die Einsatzstelle
in `WEB/warehouse/wms/clients/PortalAccessBox.tsx`. Die Seiten `/portal/einladung` und `/portal/passwort` (WR-P57) gehören
zu WP5; die Portal-Oberfläche muss bei schreibenden Anfragen `X-Helios-Request` senden (6.4).

### 8.7 Signaturen WP6 (Übernahme)

```csharp
// Muster IMP/CustomerImport.cs:279-301 und Eintrag in tableImports (IMP/Program.cs:62-80)
public static class PortalAccessImport   { public const string Command = "portal-access";    public static Task<int> RunAsync(IServiceProvider services, string dir, Guid tenantId, bool dryRun, string? reportPath, CancellationToken ct); }
public static class PortalAccountImport  { public const string Command = "portal-accounts";  public static Task<int> RunAsync(IServiceProvider services, string dir, Guid tenantId, bool dryRun, string? reportPath, CancellationToken ct); }
public static class PortalAddressImport  { public const string Command = "portal-addresses"; public static Task<int> RunAsync(IServiceProvider services, string dir, Guid tenantId, bool dryRun, string? reportPath, CancellationToken ct); }
public static class PortalSettingsImport { public const string Command = "portal-settings";  public static Task<int> RunAsync(IServiceProvider services, string dir, Guid tenantId, bool dryRun, string? reportPath, CancellationToken ct); }
// Dateien: WMS_PortalRoles.json, WMS_PortalFunctions.json, WMS_PortalPermissions.json | WMS_PortalAccounts.json, WMS_PortalIdentityRoles.json |
//          WMS_PortalAddresses.json | WMS_PortalClientSettings.json, WMS_PortalClientTexts.json
// Berichte: portal-access-report.json, portal-accounts-report.json, portal-addresses-report.json, portal-settings-report.json
```

### 8.8 Gemeinsame Dateien (ändert nur der Koordinator; die Pakete nennen die Zeilen im Bericht)

| Datei | Zeile / Inhalt | Paket |
|---|---|---|
| V-P1: `IPasswordHasher`, `Pbkdf2PasswordHasher`, `SessionTokens` nach `Helios.Shared` | Verschiebung, Verweise im Modul Stammdaten anpassen | Koordinator vor W4 (S2 von Teil 3 in W4 benutzt sie) |
| `W/Infrastructure/DependencyInjection.cs` | `services.AddWmsPortalFoundation(configuration);` · `services.AddWmsPortalAccounts();` · `services.AddWmsPortalCatalog();` · `services.AddWmsPortalOrders();` | WP1 · WP2 · WP3 · WP4 |
| Migration Schema `warehouse` | eine Migration der Welle W5 mit den drei Tabellen von Teil 3 (S1) und den zehn Tabellen 3.2, Indizes 3.7 (`GL` 7.3); gebaut als `20261217121858_WarehouseWmsDevicesPortal` (W6) mit zusätzlich `wms_order_portal_data` (A-154, A-156) | WP1 |
| `I/Warehouse/Wms/WmsIntegrationRegistration.cs` (gemeinsame Datei nach Teil 1, `WK` 8.2) | `services.AddWarehouseWmsPortalIntegration();` | WP2 |
| `H/src/Helios.Api/Program.cs` | `builder.Services.AddWmsPortalApi(builder.Configuration);` nach `AddSystemAdminApi`; `app.UseWmsPortalZone();` nach `UseForwardedHeaders` | WP2 (V-P3, V-P4) |
| `H/src/Helios.Api/Background/HostCurrentUser.cs` (+ neue Datei `PortalSystemUser.cs`) | dritte Quelle «Portal» (V-P2) | Koordinator nach WP1 |
| `…SystemAdmin.Application/Navigation/MenuCatalog.cs` | `["ContextAccessWeb"] = "warehouse.wms.portalaccess",` | WP2 |
| `menu.json` (Menükatalog) | Eintrag «Zugriffsberechtigung Web» unter «Extra» nach «Zugriffsberechtigung», Context-GUID `4ae5b225-d235-4f4d-9dd2-7e1246ae2966` (`WIDX`, `WCTX/Dispo:186`); die Maske gibt es nur im WMS, das Skript `scripts/18_export_menu_catalog.py` liest das ERP-Menü. ~~unter «Extra» nach «Zugriffsberechtigung»~~ Gebaut: der Eintrag steht im Menü «WMS» (W6) | WP5 |
| `H/web/src/app/screens.tsx` | `['ContextAccessWeb', { component: PortalAccessPage }],` | WP5 |
| Maske «Lagerkunde» (Teil 2) | Einsatzstelle `{/* WMS-Portal: PortalClientPanel (WP5) */}` mit `<PortalClientPanel clientId={…} canEdit={…} canDelete={…} />`; gebaut steht die Einsatzstelle in `WEB/warehouse/wms/clients/PortalAccessBox.tsx` | WP5 → Koordinator nach W7 |
| `H/web/vite.config.ts`, neue Datei `H/web/portal.html` | zweiter Einstieg (V-P5) | WP5 |
| `H/src/Helios.Api/appsettings.json` | Abschnitt `Helios:Warehouse:Wms:Portal` mit den Vorgaben aus `PortalSettings` (8.2); ~~`Notifications:Enabled` in der Entwicklung `false`~~ `Notifications:Enabled` nicht eintragen (ungesetzt: Entwicklung aus, sonst an; A-154); `DispositionMail`, `PublicHost`, `PublicBaseUrl` trägt der Auftraggeber ein; `TypeGroups` `{ "1092": [14, 15, 21, 99], "1072": null, "1106": null }`; `ModulePermissions` nach B-7 | WP1 |
| `IMP/Program.cs` | vier Einträge in `tableImports`: `[PortalAccessImport.Command] = ("portal-access-report.json", PortalAccessImport.RunAsync),` usw.; Befehle in der Hilfe | WP6 |

---

## 9. Weggelassen und Abweichungen

Beim Bau ins Register übernehmen (Abschnitt D bzw. A); Nummern hier vorläufig.

Stand 17.12.2026: Die Abweichungen 9.2 stehen im Register unter A-154 (WP1-WP4, WP6), A-156 (WAP), A-160 (WPT), A-161
(WAK) und A-163 (WUP); die Spalte «Status» nennt die Zeile. Die Weglassungen 9.1 gelten im Bau unverändert; eine eigene
D-Zeile hat bisher nur die interne Anlage über `RegisterIntern` (D-035).

### 9.1 Weggelassen, weil unnötig (Stil Register Abschnitt D)

| Nr. | Bereich | Was | Begründung | Status |
|---|---|---|---|---|
| W-P01 | Portal, Anmeldung | Mastertoken (`strToken`), Knopf «Erstellen» der Maske «Mandant», Anmeldung mit Mastertoken | ersetzt durch Hauptkonto mit Einladung; Mastertoken ist Zugangsdaten-Ersatz ohne Schutz (S7, S10) | vorgesehen |
| W-P02 | Portal, Anmeldung | `/Token`, `LoginPost`, `RegisterIntern`, `nretnIretsigeR`, `ExternalLogin` | Sicherheitsmängel S1, S4, S10 bzw. ohne Aktion (`API/Startup.cs:29`) | vorgesehen |
| W-P03 | Portal, Listen | Feldauswahl `Attributes`, Miniatur in frei wählbarer Grösse (`intThumbSize`) | typisierte Antworten; eine Vorschaugrösse (B-8) | vorgesehen |
| W-P04 | Portal, Technik | GET mit Körper und `X-HTTP-Method-Override` | nur für Variante B (6.7) | vorgesehen |
| W-P05 | Rechte | `IsReadOnly`, `IsDelete` | weder gezeigt noch ausgewertet (WR-P15) | vorgesehen |
| W-P06 | Rechte, Aufträge, Benutzer | Sonderfälle Rolle «303», Lagerkunde `20004053` (durch WR-P44 allgemein ersetzt), Benutzer 178 | fest codiert (WR-P21, WF-P12) | vorgesehen |
| W-P07 | Fassaden | RAPAPI, Storganise, Absenzio (ohne Controller, Prozeduren teils nicht vorhanden); Tracking-Fassade (Teil 5) | `A24` 7, 8 | vorgesehen |
| W-P08 | API v2 | Beschriftungen (`Caption`, `xst_WMSTextKey`/`…Value` 0 Zeilen), Unterkategorien, Lieferanten, Benutzergruppen, Cross-Docking, mehrere Lagerkunden je Benutzer, `IsShopRequest` | von `wmsapi` nicht aufgerufen; Prozeduren teils nicht in der Datenbank (`A24` 2.6; `BL2:572-611`, `:686-705`, `:919-975`) | Kandidat (kommt mit F-1 wieder, falls ein neueres Frontend sie braucht) |
| W-P09 | Portal, Technik | Zwei-Faktor- und SMS-Vorlagen, Hilfeseiten, combit-Report-Handler, Auslieferung von `apk`-Dateien | Vorlagenreste bzw. nicht benutzt (nach `A24` 1, 3.1) | vorgesehen |
| W-P10 | Portal, Ablage | PDF-Ablage in `WorkingPath\Pdf`, Logdateien `xsWMSApi.log`, `xsWMSApiUserRegister.log` | PDF beim Versand erzeugt (E-P7), Protokoll in `wms_portal_events` und im Host | vorgesehen |
| W-P11 | Adressen, Artikel | Importprozeduren `usp_WEBAPI_ADDR_Import*`, `usp_WEBAPI_ITEM_Import*`, `usp_WEBAPI_ORDE_GetOrder_New` | ohne Aufrufer (`COV`; nach `A24` 2.6), einmalige Importe je Lagerkunde (`GL` 2.2) | Kandidat |
| W-P12 | Aufträge | Abschalten der Spiegel-Trigger (`xst_TriggerExecution`) | eine Datenbank, keine Trigger (WF-P09) | vorgesehen |

### 9.2 Abweichungen und Berichtigungen (Stil Register Abschnitt A)

| Nr. | Bereich | Original | Nachbau | Status |
|---|---|---|---|---|
| A-P01 | Portalkonten | in `tblUser` neben den Mitarbeitenden; Identity-Rolle = Lagerkunde | eigene Konten des Bereichs `Wms`, eigenes Anmeldeschema, keine internen Rechte (E-P1) | umgesetzt (A-154) |
| A-P02 | Benutzer anlegen | der Anlegende setzt das Passwort | Einladung per Mail-Link, niemand kennt das Passwort (WR-P02) | umgesetzt (A-154) |
| A-P03 | Anmeldung | 6 Zeichen, Sperre unwirksam, Token 28 Jahre bzw. 72 h, HTTP erlaubt | 12 Zeichen, Sperre 5/15 min, Sitzung 60 min / 12 h, nur HTTPS (WR-P05 bis WR-P07) | umgesetzt (A-154) |
| A-P04 | Passwort vergessen | Token in der Antwort | Mail-Link, neutrale Antwort (WR-P08) | umgesetzt (A-154) |
| A-P05 | Datenbereich | Ändern und Löschen fremder Daten über die Id möglich | 404 für fremde Ids (WR-P23) | umgesetzt (A-154) |
| A-P06 | Rollen | beliebige Rolle vergebbar | nur Teilmenge der eigenen Funktionen (WR-P03) | umgesetzt (A-154) |
| A-P07 | Löschmeldung | Disposition nur ohne Lagerkunden-Adresse | Disposition immer (WR-P51) | umgesetzt nach der Annahme (A-154); Frage P-F2 |
| A-P08 | Rechte | Hersteller lesen verlangt «Hersteller bearbeiten» | eigene Funktion, gleich übernommen (WR-P17) | umgesetzt (A-154) |
| A-P09 | Adressbuch | `tblAddress` der WMS-Datenbank | Tabelle `wms_portal_addresses` im Bereich `Wms`, nicht im Modul Adresse (E-P3; Abweichung von `GL` 3.3) | umgesetzt (A-154) |
| A-P10 | Adressen | neu inaktiv, kein Löschen | neu aktiv, ~~Deaktivieren~~ im Portal kein Löschen und kein Deaktivieren (WR-P26) | umgesetzt (A-154) |
| A-P11 | Artikelbilder | Speichern löscht und ersetzt alle Bilder; Base64 im JSON | eigene Endpunkte, Speichern lässt Bilder unberührt (WR-P32) | umgesetzt (A-154) |
| A-P12 | Auftragsstatus | Status des Portals ungeprüft gespeichert | nur 14, 15, 99 (WR-P40) | umgesetzt (A-154, A-156) |
| A-P13 | Gesperrte Aufträge | Scheinerfolg mit Mail, WMS und ERP laufen auseinander | 409 mit Grund, keine Mail (WR-P41) | umgesetzt (A-156) |
| A-P14 | Doppeltes Absenden | zwei Aufträge | Vorgangsschlüssel (WR-P42) | umgesetzt (A-154, A-156) |
| A-P15 | Bemerkungen | wachsen bei jedem Ändern um den Titel | unverändert (WR-P46) | umgesetzt (A-156, A-163) |
| A-P16 | Mails | sofort, Fehler verschluckt, «Sofort!» doppelt, Reservation beim Erfassen nicht erkannt | Hintergrund mit Wiederholung, Fehlerstand sichtbar; Texte berichtigt (WR-P49 bis WR-P55) | umgesetzt (A-154) |
| A-P17 | Antworten | 400 für alles, Zahlen als Text, Gesamtzahl in `Message` | Statuscodes nach WR-P58, typisiert, `totalCount` | umgesetzt in Variante A (A-154, A-160) |
| A-P18 | Typen | ohne Gruppe alle 411 Typen | nur freigegebene Gruppen (WR-P29) | umgesetzt (A-154) |
| A-P19 | Portalrollen | gepflegt in der Maske «Rolle» (Kennzeichen «Rolle für WebAPI») | eigene Liste in der Maske «Zugriffsberechtigung Web» (WR-P20) | umgesetzt (A-154); Maske mit WP5 (W7) |
| A-P20 | Portalfelder des Lagerkunden | Felder der Maske «Mandant» mit fremden Spaltennamen (`strOtherPagesTray`, `intPriceID`) | eigene Einstellungen je Lagerkunde, angezeigt im Bereich «Portal» der Maske «Lagerkunde», Recht `warehouse.wms.portalaccess.edit` | umgesetzt (A-154); Bereich «Portal» mit WP5 (W7) |
| A-P21 | Positionen | Artikel-Nr. im Feld «Raum» nur für einen Lagerkunden | Artikel-Id oder -Nr. für alle (WR-P44) | umgesetzt (A-154) |
| A-P22 | Dokumente | ohne Grenze (bis 3 GB je Anfrage) | 10 Dokumente zu je 10 MB, PDF/JPEG/PNG, zu gross 413; höchstens 100 je Auftrag (WR-P45, WR-P60) | umgesetzt (A-154, A-160) |
| A-P23 | Fehler beim PDF | Bestätigung entfällt still | Wiederholung, sichtbar (WR-P54, WR-P55) | umgesetzt (A-154) |
| A-P24 | Portalstatus | «erledigt» (99) nur bei Filter 99 angezeigt, sonst der Etappenstatus | 99 immer, sobald das Dossier abgeschlossen ist (WR-P39) | umgesetzt (A-154, A-161) |

---

## 10. Fragen an den Auftraggeber

Nur Fragen, die das Material nicht entscheidet; nach Wichtigkeit, je mit vorläufiger Annahme. F-1, F-2 und F-10 stammen
aus der Gliederung (`GL` 5).

| Nr. | Frage | Warum | Vorläufige Annahme |
|---|---|---|---|
| F-1 | **Portal-Frontend.** Wer betreibt die Web-Oberfläche, die die Lagerkunden heute benutzen (Firma, Quellcode, Vertrag), und muss sie am Stichtag unverändert weiterlaufen? Gibt es daneben einen «Webshop» (Kennzeichen «alle Preise im Webshop anzeigen» in der Maske «Mandant», `IsShopRequest` der neueren API)? | Das Frontend liegt nicht vor (`A24` O1); davon hängt ab, ob Helios die alte Schnittstelle samt Schreibfehlern nachbaut (Variante B, 6.7) oder eine eigene Portal-Oberfläche baut (Variante A, WP5). Auch in Variante B ändern sich Registrierung und Passwort-Rücksetzung | **Variante A:** neue Schnittstelle, Helios baut die Portal-Oberfläche; die alte wird nicht nachgebaut |
| F-2 | **Erreichbarkeit aus dem Internet.** Darf ein Teil von Helios über einen eigenen Portal-Host aus dem Internet erreichbar sein? Welcher Name (neu, z. B. «portal…», oder weiter `wmsapi.welti-furrer.ch`), wer betreibt den vorgeschalteten Server mit Zertifikat? | Lagerkunden greifen von aussen zu; heute eigene Hosts der Web-API (`A24` 1) | Eigener Host vor Helios im Netz der Firma, lässt nur `/portal/**` und `/api/portal/**` durch (V-P4); neuer Name, der alte zeigt eine Hinweisseite |
| F-10 | **Portalkonten am Stichtag.** Ist es zumutbar, dass alle Portalbenutzer (126 Konten) am Stichtag per Mail-Link ein neues Passwort setzen? Wer informiert die Lagerkunden vorher? | Passwörter werden aus Sicherheitsgründen nicht übernommen (7.5) | Ja; Konten, Rollen und Rechte werden übernommen, die Einladungen gehen am Stichtag (5.12); der Auftraggeber informiert die Lagerkunden; die Master-Konten (höchstens zehn) werden deaktiviert übernommen |
| P-F1 | **Zweiter Faktor.** Genügt für Konten aus dem Internet Passwort mit Sperre (wie heute), oder verlangt die Firma einen zweiten Faktor (z. B. Einmalcode per Mail)? | Externe Konten mit Zugriff auf Aufträge, Adressen und Bestände | Nein; der Einmalcode lässt sich später ergänzen (Konto und Sitzung sind dafür vorbereitet) |
| P-F2 | **Mailadressen.** An welche Adresse gehen die Hinweise an die Disposition (heute eine Adresse in der Konfiguration der Web-API), welcher Absender gilt, und soll die Disposition auch die Löschmeldungen erhalten (heute nur, wenn der Lagerkunde keine Bestätigungsadresse hat)? | Die Werte stehen in einer nicht geöffneten Konfiguration (Zugangsdaten vorhanden) | Der Auftraggeber trägt Disposition und Absender in die Einstellungen ein; Löschmeldungen auch an die Disposition (A-P07) |
| P-F3 | **Sitzungsdauer im Portal.** Abmeldung nach 60 Minuten ohne Aktivität, spätestens nach 12 Stunden – passt das (intern gelten 12 Stunden und 7 Tage, Reg. C-009)? | Externe Geräte, öffentliche Netze | Ja, als Einstellung |

Nach den Grundsätzen entschieden (keine Frage; bei der Abnahme zu bestätigen): Portal und Mails auf Deutsch, Artikel-
und Gruppennamen weiter in de/en/fr (Kontosprache de, fr, it, en; Sprache 4 des Originals kommt in den Daten nicht
vor, übernommen wird sonst `de`, 7.3); Konten werden nie gelöscht, nur deaktiviert; Lagerkunden ohne übernommenes Konto
sind im Portal gesperrt; der Lagerkunde selbst darf wie heute über «Benutzer anlegen» Konten einladen; Rechte und
Rollen werden 1:1 übernommen (nur «berechtigt»); Sonderfälle einzelner Lagerkunden und Benutzer entfallen.

Offen ohne Frage (für den Koordinator): ~~Verschiebung der Passwort- und Token-Hilfen nach `Helios.Shared` (V-P1);
Bildbibliothek für Vorschaubilder oder Erzeugung im Browser (B-8, keine neuen Pakete ohne Entscheid); Eintrag der
WMS-Maske in `menu.json`; Abgleich der Signaturen B-1 bis B-5 mit `wms-kern-entwurf.md` und B-10 mit
`wms-masken-entwurf.md`~~ erledigt (V-P1, 6.6; B-8 ohne gespeicherte Vorschau, 6.1; Menü «WMS», 8.8; Signaturen gebaut,
A-154, A-156); Inhalt der zwei Methoden ohne Prüfer und Anzahl der Portalrollen zeigt erst der Export.
Stand 17.12.2026 offen: WP5 mit den Seiten `/portal/einladung` und `/portal/passwort` (W7); `PortalUserDto.CanManage`
(die Oberfläche erfährt nicht, welche Konten sie mit `users.edit` verwalten darf, WR-P09); Leseseite des Archivs für
Dokumente und Nachführen von Adressen der Etappe 1 und Ausführungsdatum aus der Maske «Auftrag» (W7, A-161);
`WmsOrderPortalData` liegt in der Anwendungsschicht statt in der Domäne; Betrieb: der vorgeschaltete Server muss den Host
weitergeben (`Location`, WR-P58, A-160).

---

## Quellen

Für diesen Entwurf gelesen:

- `H/docs/geschaeft/wms-gliederung.md` (ganz), `warehouse-gesamtplan.md` (ganz), `kundenlager-entwurf.md` (Kopf, 4.1-4.3,
  4.8, 8.1, 8.2, 9, 10 als Muster), `_auftrag-bau.md` (Welle 8, Lager-Wellen, Muster für Ports, harte Regeln),
  `auftrag-entwurf.md` (Statusmodell 3.9), `dossier-entwurf.md` (Abschlussdatum), `H/docs/abweichungen-vom-original.md`
  (A-010 bis A-017, A-035, C-006, C-009, C-079 bis C-089, D).
- `A24` ganz; `A25`, `A27` nur über die Gliederung.
- `decompiled_x/wmsapi/XS2.WMSWebApi/XS2/AbsenzioAPI/`: `Startup.cs`, `CustomMessageHandler.cs`, `ApplicationUserManager.cs`,
  `Providers/ApplicationOAuthProvider.cs`, `Controllers/AuthenticationController.cs` (15-157), `AccountController.cs`
  (134-290 und Fundstellen), `OrderController.cs` (15-110, 419-466), `ItemController.cs` (100-145), `Models/*.cs`
  (Auftrag, Adresse, Benutzer, Artikel, Preis, Antwort, Passwort).
- `decompiled_x/wmsapi/XS2.App.BusinessLogicCS/…/clsWMSApiAccount.cs` (100-170, 236-262, 295-330, 647-677, 893-1518),
  `clsWMSApiv2.cs` (Methodenliste, 1081-1132, 1648-1664); `decompiled_x/XSWMS/…/xsCompanyDepartmentManager.cs` (95-150,
  ohne Passwortbildung).
- `WP/`: alle `usp_WEBAPI_*` (Kopf), ganz bzw. in den genannten Zeilen: `usp_WEBAPI_COMM_GetRolePermission`,
  `…GetRolePermissionList`, `…GetRole`, `…GetTypeMaster`, `usp_WEBAPI_USER_SaveUser`, `…GetUser`, `usp_WEBAPI_ADDR_SaveAddress`,
  `…GetAddress`, `usp_WEBAPI_ITEM_GetItem`, `…SaveItem`, `…SaveItemGroup`, `…SaveItemCategory`, `…SaveItemManufacturer`,
  `…GetItemGroup`, `…GetItemCategory`, `…GetItemManufacturer`, `…GetItemPrice`, `usp_WEBAPI_ORDE_SaveOrder`, `…GetOrder`,
  `…GetOrderTaskID`, `…GetCompDepEmail`, `…GetERPOrderID`, `…GetCostcenter`, `xsp_WMS_SYST_GetWMSContext`,
  `xsp_WMS_SYST_GetWMSContextAccess`, `usp_COMM_SaveCompanyDepartment` (Kopf, Identity-Teil), `usp_ORDE_DeleteOrderWithoutReference`
  (Vergleich mit ERP); `WT/AspNet*.sql`, `xst_WMSContext*.sql`, `xst_WMSText*.sql`, `tblAddress.sql`, `tblUser.sql`
  (Spaltennamen), `tblUserCompany.sql`, `tblRole.sql`, `tblCompanyDepartment.sql`, `tblTextDetail.sql`,
  `tblItemPriceModelSteps.sql`; `output/db/XS_WMS_DATA_Welti/sql/triggers/utr_ORDE_UpdOrder.sql` (Kopf, Abschaltung).
- `EP/usp_WMS_ORDE_SaveOrder.sql` (1-25, 170-345, Textfelder, 1020-1048), `EP/usp_ORDE_DeleteOrderWithoutReference.sql`
  (1-60, 225-283).
- `WCTX/ContextAccessWeb` (ganz), `WCTX/CompanyDepartment` (Befehle, Felder 95-344), `WCTX/Dispo` (176-192), `WCTX/User`,
  `WCTX/Role` (Portalfelder); `WIDX` (Einträge `ContextAccessWeb`, `CompanyDepartment`); `INV` (Zeilenzahlen).
- `EXP` (Kopf, Prüfung, Ausgabe); `IMP/` (Dateiliste, `Program.cs` 50-80, `CustomerImport.cs` Kopf, `ItemGroupImport.cs` Kopf).
- Helios-Code: `src/Helios.Api/Program.cs`, `Background/HostCurrentUser.cs`, `SystemUser.cs`, `BackgroundRunner.cs` (Kopf);
  `Modules/Helios.Modules.SystemAdmin/…/SessionAuthentication.cs`, `SystemAdminApi.cs`, `Identity/Abstractions.cs`,
  `SessionTokens.cs`, `Pbkdf2PasswordHasher.cs` (Kopf), `Domain/Identity/Session.cs`, `Types/TypeQueries.cs`,
  `Users/UserContactQueries.cs`, `Navigation/MenuCatalog.cs`; `Helios.Shared` (`IMailSender`, `IBackgroundRunner`,
  `IFileStorage`, `ICurrentUser`, Primitive, `PagedResult`, `ApiController.cs`, `Mail/MailOptions.cs`);
  `Modules/Helios.Modules.Address` (`AddressEntry.cs`, Länderabfragen); `Modules/Helios.Modules.Order` (`OrderTaskAddress.cs`,
  `OrderHeaderData.cs`, `OrderEntry.cs`, Befehlsnamen); `Modules/Helios.Modules.Quotation/…/OfferFollowUpWorker.cs`;
  `Modules/Helios.Modules.Warehouse/**` (nur Gerüst); `Directory.Packages.props`; `web/` (Aufbau, `package.json`).

Nicht geöffnet: `config/`, `src/Helios.Api/appsettings.Development.json`, `output/x/configs/`, `output/sys/**/applications.json`;
keine Datenbank, kein Netzwerk, keine Netzlaufwerke.

Für die Nachführung vom 17.12.2026 gelesen: Register A-148 bis A-163; Berichte `output/wms-w6/w6-ergebnis.json`,
`nachzug-ergebnis.json`, `nachzug2-ergebnis.json`, `abgleich-T2.md` bis `abgleich-T4.md`; Code unter `src/` (`…/Wms/Portal/**`,
`…/Wms/Orders/Portal/**`, `WmsPortalOrderContracts.cs`, `OrderWmsHeadSync.cs`, `OrderWmsOffers.cs`, `PortalSystemUser.cs`,
`PortalDirectoryAdapters.cs`, `ApiController.cs`, Migration `20261217121858_WarehouseWmsDevicesPortal`) und
`tools/Helios.LegacyImport/` (`Portal*Import.cs`, `PortalImportSupport.cs`, `WmsOrderPortalImport.cs`).
