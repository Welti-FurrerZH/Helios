# Entwurf Schnittstelle zum Tablet-System «XOR Mobile» (Bauplan)

Stand: 26.11.2026. Grundlage: `docs/geschaeft/_auftrag-entwurf.md`, sinngemäss auf eine
Schnittstelle statt einer Maske angewandt. Dieser Entwurf ist der verbindliche Bauplan für das neue
Modul `Helios.Modules.Tablet` (Schema `tablet`). Gebaut wird danach in den Paketen aus Abschnitt 8,
nach den Regeln von `docs/geschaeft/_auftrag-bau.md`.

**Entscheid des Auftraggebers** (Reg. C-059, C-062): Die heutige Tablet-Lösung bleibt im Einsatz.
Helios bedient dieselbe Schnittstelle wie XS:Dispo; XOR soll von der Ablösung nichts merken. Die
Arbeitszeiten kommen von XOR zurück; den Lohn beliefert XOR selbst, Helios liefert dem Lohn nichts.

**Vertrag.** Die Mechanik zwischen Modulen (Ports, Ersatz-Umsetzung, Adapter) folgt
`docs/geschaeft/geschaeftskern-vertrag.md` Abschnitt 1 bis 3 und dem «Muster für Ports» in
`_auftrag-bau.md`. Für die Etappe, ihre Zuteilungen und die Rückmeldung gilt der gebaute Code des
Moduls Auftrag; er geht diesem Entwurf vor.

Kürzel der Fundstellen (alle Pfade unter `C:\Users\M Konrad\Desktop\Development\XS Analyzer\`):

| Kürzel | Pfad |
|---|---|
| `XM:` | `decompiled/XOR_XSDispo_Sync/XOR_XSDispo_Sync/MainSync.cs` (XOR-Seite) |
| `XD:` | `decompiled/XOR_XSDispo_Sync/XOR_XSDispo_Sync/XSDispo.cs` (XOR-Seite, Rückdatei) |
| `XE:` | `decompiled/XOR_XSDispo_Sync/XOR_XSDispo_Sync/Settings.cs` |
| `K:` | `output/xor-sync/struktur/` (`konfiguration.txt`, `Dispo2XOR-NN.txt`, `XOR2Dispo-NN.txt`) |
| `MI:` | `decompiled_x/XS2.mobileObjectsService/XS2.mobileObjectsService/XS2/mobileObjectsService/clsImportOrder.cs` (XS-Seite, Stand 2018) |
| `ME:`, `MW:`, `MWE:` | ebenda `clsExportOrder.cs`, `clsWorker.cs`, `clsWorkerExport.cs` |
| `MS:` | `decompiled_x/XS2.mobileObjectsService/XS2.mobileObjectsService/` (erzeugte Schemaklassen `IMPORT.cs`, `ORDER.cs`, `POSITION.cs`, `USER.cs`, `VEHICLE.cs`, `ORDER_SUPPLEMENT.cs`) |
| `BL:` | `decompiled/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsOrder.cs` |
| `SM:` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsSchedulingManager.cs` |
| `EM:` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsExportMasterManager.cs` |
| `XS:` | `output/sys/XS_SYS_V250_Welti/contexts/Scheduling.resolved.xml` |
| `P/`, `T/` | `output/db/XS_ERP_V250_Welti/sql/procedures/`, `…/tables/` |
| `S22`, `S30`, `A10` | `output/analysis/satellites/22-mobile-and-sms-services.md`, `…/30-jobs-maintenance-unassigned.md`, `output/analysis/framework/10-integrations.md` (unbestätigte Analysen) |
| `H/` | `helios-erp-v2/` |
| `Reg.` | `H/docs/abweichungen-vom-original.md` |
| `RE`, `DE` | `H/docs/geschaeft/rueckmeldung-entwurf.md`, `…/disposition-entwurf.md` |

Kennzeichnung: «Annahme» = nach den Grundsätzen entschieden, nicht belegt. «Vermutet» = aus dem
Code gelesen, nicht an Daten geprüft. «laut S22/S30/A10» = aus der Analyse übernommen, nicht selbst
nachgelesen. «am Original zu bestätigen» = die Vergleichsläufe aus 7.3 entscheiden. Eine Fundstelle
ohne Zusatz ist für diesen Entwurf gelesen.

Begriffe: «Etappe» = `OrderTask`. «Zuteilung» = `OrderTaskAssignment`. «Hindatei» = Datei im
Ordner «Dispo2XOR» (ERP zu XOR). «Rückdatei» = Datei im Ordner «XOR2Dispo» (XOR zu ERP).
«XOR-Abgleich» = das Programm `XOR_XSDispo_Sync.exe` auf dem XOR-Server.

Inhalt: 1 Zweck · 2 Aufbau des Originals und Dateiformate · 3 Datenmodell · 4 Regeln ·
5 Abläufe · 6 Schnittstellen · 7 Übernahme, Einführung, Prüfbarkeit · 8 Baupakete ·
9 Weggelassen und Abweichungen · 10 Fragen.

---

## 1. Zweck und Ablauf

1. Eine disponierte Etappe wird als «mobiler Auftrag» an das Tablet des Teamleiters geschickt:
   ein Auftrag je Etappe, mit Auftragstext, den zugeteilten Personen und Fahrzeugen und dem Material.
2. Die Übergabe ist eine Datei-Schnittstelle: Das ERP schreibt XML-Dateien in den Ordner «Dispo2XOR»,
   der XOR-Abgleich liest sie jede Minute und überträgt sie über den Webdienst von XOR.
3. Jeden Abend gehen die Stammdaten (Mitarbeiter, Fahrzeuge, Artikel) als ganze Listen und alle zur
   Übertragung markierten Etappen hinaus; tagsüber schickt der Disponent einzelne Etappen mit
   «Transfer manuell» aus der Tafel.
4. Die Tafel zeigt je Etappe den Übertragungsstatus: T (markiert), P (in Portal), G (automatisch
   geschlossen), X (abgelehnt), A (wird ausgeführt), F (abgeschlossen).
5. Ist der Auftrag auf dem Tablet abgeschlossen, schreibt der XOR-Abgleich eine Rückdatei
   `export_<Auftrag>.xml` in den Ordner «XOR2Dispo»: Unterschriften, Stunden je Person, Kilometer je
   Fahrzeug, Material, Zusatzangaben, Notizen und PDF-Anhänge.
6. Das ERP liest die Rückdatei, setzt die Etappe auf F, schreibt Stunden und Kilometer als
   Rückmeldung der Etappe (Herkunft «Schnittstelle»), führt die Liefermengen nach und legt die
   Anhänge zur Etappe ab.
7. Daraus entsteht die Grundlage für die Rechnung (Stunden je Funktion, RE 6.6); die Erfassung von
   Hand bleibt möglich (Reiter «Arbeitszeiten»).
8. Jeder Lauf, jede Datei und jeder Fehler werden protokolliert; ein Fehler an einer Datei hält die
   übrigen nicht auf, und nichts wird doppelt gesendet oder doppelt verbucht.
9. Bedient wird die Schnittstelle aus der Tafel («Transfer manuell», «Transferstatus») und aus der
   Maske «Export Stammdaten für Tablet», die im Nachbau zusätzlich Protokoll und Fehler zeigt.
10. Im Original erledigt das ein Windows-Dienst neben dem ERP; im Nachbau zwei Hintergrunddienste
    im Host über `IBackgroundRunner`.

---

## 2. Aufbau des Originals: Beteiligte, Ordner, Dateien

### 2.1 Wer schreibt, wer liest (Befund der Suche)

| Baustein | Rolle | Quelle liegt vor? | Fundstelle |
|---|---|---|---|
| Client (Tafel, Maske «Export Stammdaten für Tablet») | ruft den Dienst über WCF: `SendData(OrderTaskID, CompanyID, CnnKey)`, `SendUser`, `SendVehicle`, `SendItem`, `SendBuilding` | ja | `SM:605-683` (Aufruf `:664-665`); `EM:107-165`; Vertrag `decompiled/XS2.Controller/XS2/Controller/xsDataImportService/IxsDataImportService.cs:8-51` |
| **Windows-Dienst `XS.mobileObjectsService`** (Rechner in der DMZ, WCF-Port 8755) | **schreibt die Hindateien und liest die Rückdateien**; zwei Zeitgeber: Sammelversand zur eingestellten Uhrzeit, Abholen der Rückdateien alle n Minuten | **nur die Vorgängerversion von 2018** (dekompiliert unter `decompiled_x/XS2.mobileObjectsService/`). **Die produktive Version fehlt.** | `MI:30-68`, `ME:27-109`, `MW:85-119`, `MWE:85-117`; Endpunkt `decompiled/Dispo/app.config:139-141` |
| `clsOrder` (dieselbe Klasse wie im Client) | liefert dem Dienst die Daten und verbucht die Rückmeldung | ja (heutiger Stand) | `BL:3345-3364`, `:3517-3684`, `:3717-3803`, `:3982-4019`, `:5109-5481` |
| Prozeduren `xsp_MOBJ_*`, `usp_ORDE_GetOrderPaperListService`, `usp_ORDE_LL_InitOrderTaskAll` | Auswahl, Daten, Protokoll, Status, Verbuchung | ja | `P/…` |
| SQL-Agent-Job «XSDispo set StatusTransfer OrderTask», täglich 23:00 | setzt alte, nie gesendete Etappen auf 9 | Prozedur ja, Job laut S30 | `P/usp_SYST_JOB_SetStatusTransferOrderTask.sql:17-44`; S30 Zeile 52 |
| XOR-Abgleich `XOR_XSDispo_Sync.exe` (XOR-Server, je Firma eine Instanz) | liest «Dispo2XOR», schreibt «XOR2Dispo» | ja | `XM:86-206`, `:1495-1940` |

Keine Prozedur erzeugt XML für diese Schnittstelle: Die Prozeduren mit `MOBJ` im Namen schreiben
nur Protokoll, Status und Verbuchung (`P/xsp_MOBJ_SetLog.sql:27-45`, `…SetLogDetail.sql:46-67`,
`…SetTransferStatus.sql:37-123`, `…SetPostOrder.sql:64-779`); die XML-Datei entsteht im Dienst
(`MI:49-58`).

**Was die Vorgängerversion von der heutigen unterscheidet** (aus dem Vergleich von `MI:` mit den
erhobenen Strukturen `K:` und mit dem, was der XOR-Abgleich liest):

| Thema | Dienst 2018 | heute beobachtet | Folge |
|---|---|---|---|
| Ziel | Portal «mobileObjects» über Ordner `DataImport` / `DataExport` | XOR über «Dispo2XOR» / «XOR2Dispo» | Das Dateiformat ist das Import-/Export-Schema von mobileObjects; XOR ahmt dessen Gegenstelle nach |
| Dateiname | `Import_<Protokoll-Nr.>.xml`, `Vehiclelist_…`, `Userlist_…`, `Itemlist_…` (`MI:51-58`, `:535-540`, `:594-598`, `:655-659`) | `Import_#_#.xml`, `Vehicle_#_#.xml`, `Userlist_#_#.xml`, `Itemlist_#_#.xml`, `Buildinglist_#_#.xml` (`K:konfiguration.txt:26-31`) | zweite Zahl vermutlich weiter die Protokoll-Nr. (`xst_trtMOLog.intMOlogID`); erste die Firma |
| Fahrzeugliste | alle Mitarbeiter als «Fahrzeug» vom Typ `PER` (`MI:550-573`) | echte Fahrzeuge mit `SIGN`, `USERGROUP_ID`, `NOTE` (`K:Dispo2XOR-13.txt`); dazu passt `P/usp_VEHI_GetVehicleAndTempresourceList.sql` (erstellt 18.11.2020) | Feldbelegung aus Prozedur und XOR-Code geschlossen |
| Mitarbeiterliste | ohne `COMMISSION_BASE`, Gruppe fest `88` (`MI:607-636`) | mit `COMMISSION_BASE` (`K:Dispo2XOR-10.txt`) | dito |
| Auftrag | ohne `MAIL`, `SIGNATURE`; `COMMISSION_ID` leer (`MI:88-201`) | mit `MAIL`, `SIGNATURE` (`K:Dispo2XOR-04.txt`) | dito |
| Abendlauf | nur die markierten Aufträge, zur eingestellten Uhrzeit (Vorgabe im Code 23:00); Listen nur auf Knopfdruck (`MW:99-119`; `…/clsGeneral.cs:8`) | laut Auftraggeber gegen 18 Uhr Aufträge **und** Listen (Reg. C-059); in der Ablage je Listenart 30 Dateien unter den neusten 400 (`K:konfiguration.txt:24-31`) | Abendlauf mit Listen (5.1); Uhrzeit einstellbar |
| Abholen der Rückdateien | alle n Minuten, Vorgabe 5 (`MWE:98-102`) | unbekannt | einstellbar, Vorgabe 60 Sekunden |

Der Auftraggeber liefert die produktive Version oder der Vergleich gegen die Ablage (7.3) klärt die
Feldbelegung; beides ist in Frage 1 und in 10.2 festgehalten. Der Bau kann vorher beginnen, weil
(a) das Schema bekannt ist, (b) bekannt ist, was XOR liest, und (c) die Feldbelegung in einer
Tabelle des Schreibers liegt (4.2), die der Vergleich bestätigt oder berichtigt.

### 2.2 Ordner und was der XOR-Abgleich mit den Dateien tut

Einstellungen der XOR-Seite (`K:konfiguration.txt:1-23`): Abfrage alle 60 Sekunden
(`SyncIntervalSec`), Ordner `…\transfer\<Firma>\Dispo2XOR` (`ImportPath`) und `…\XOR2Dispo`
(`ExportPath`), `WaitForDispoSec = 120`, `WaitForUpdateByDispocom = True`,
`AlwaysAllowTakeback = True`, `UseTimeSheet = False`, `UseTimeSheetAdditionalEmployee = False`,
`UseZSpalte1 = True`, `XSDispo_Version = 1`; `XSDispo_CompanyID` ist der Firmenschlüssel (Wert hier
nicht wiedergegeben).

| Schritt des XOR-Abgleichs je Durchgang | Fundstelle |
|---|---|
| 1. Anmelden am Webdienst; scheitert es, geschieht in diesem Durchgang nichts | `XM:97-100`, `:192-195` |
| 2. Jede `*.imp` im Ordner wird zu `<Name>retry.xml` umbenannt (Wiederholung einer früher gescheiterten Datei) | `XM:103-118` |
| 3. Jede `*.xml` (nur oberste Ebene) wird zu `<Name>.xml.imp` umbenannt und geladen | `XM:119-143` |
| 4. Art der Datei nach Inhalt, nicht nach Name: Wurzel `IMPORT` mit erstem Kind `VEHICLE` → Fahrzeuge, `USER` → Mitarbeiter, sonst Auftrag; Wurzel `DocumentElement` mit erstem Kind `Artikelstamm` → Artikel; leere Wurzel → nichts | `XM:146-154` |
| 5. Erfolg: Kopie nach `ArchivePath` (falls gesetzt), Datei gelöscht. Misserfolg: Datei bleibt als `.imp` und wird im nächsten Durchgang wiederholt, unbegrenzt | `XM:155-167` |
| 6. Danach Rückweg: abgeschlossene Aufträge seit dem letzten Stand als `export_<ORDER_ID>.xml` schreiben | `XM:175-178`, `:1495-1940` |

Folgen für den Schreiber: Der Dateiname ist für XOR ohne Bedeutung. Eine Datei darf erst als
`*.xml` sichtbar werden, wenn sie vollständig ist. Bei der Itemlist muss die Wurzel das erste
Kind des Dokuments sein (`xmlDocument.FirstChild`, `XM:151-153`): **keine XML-Deklaration**, sonst
gilt die Datei als gescheitert und wird jede Minute wiederholt. Die Reihenfolge im Ordner ist
alphabetisch: `Import_…` kommt vor `Userlist_…` (4.3, XF-11).

Wer in den Ordner `Save` ablegt, ist offen: Der XOR-Abgleich kopiert nur, wenn `ArchivePath` gesetzt
ist (`XM:158-161`); der Wert fehlt in `K:konfiguration.txt`. Der Dienst von 2018 legt selbst eine
Kopie jeder Hindatei ab (`MI:51-54`) und verschiebt gelesene Rückdateien nach `…\Save`
(`ME:57-83`).

### 2.3 Hindateien (Ordner «Dispo2XOR»): Gemeinsames

| Punkt | Original | Fundstelle |
|---|---|---|
| Erzeugung | `XmlSerializer` über die Schemaklasse `IMPORT`, geschrieben mit `StreamWriter(pfad)`; Itemlist mit `DataTable.WriteXml` | `MI:49-58`, `:655-662` |
| Zeichensatz | UTF-8 (Vorgabe von `StreamWriter`; ohne Kennung am Dateianfang – am Original zu bestätigen) | `MI:51`, `:55` |
| Wurzel | `<IMPORT>` mit `xsi:noNamespaceSchemaLocation="import.xsd"`, `comp_id`, `loginname`, `password`, `version`; `overwrite` und `geocoding_type` fehlen, weil ihr Kennzeichen «gesetzt» nicht gesetzt wird | `MS:IMPORT.cs:108-109`, `:618-709`; `MI:37-45`; `K:Dispo2XOR-04.txt` |
| Kinder der Wurzel, in dieser Reihenfolge | `ORDER`* , `ORDER_SUPPLEMENT`*, `USER`*, `POSITION`*, `VEHICLE`* (Reihenfolge der Schemaklasse); alle ohne Inhalt, nur Attribute | `MS:IMPORT.cs:345`, `:358`, `:423`, `:475`, `:514` |
| Leere und fehlende Werte | Text `null` → Attribut fehlt; leerer Text → `ATTR=""`; Zahl, Datum, Ja/Nein mit Kennzeichen «gesetzt» erscheinen nur, wenn das Kennzeichen gesetzt ist | Schemaklassen; bestätigt durch `K:Dispo2XOR-04.txt` gegen `-06.txt` (die sechs Adressattribute `PRINCIPAL_STREET` … fehlen ohne Ladeadresse, `MI:101-112`) |
| Zahlen, Datum | Schreibweise von `XmlSerializer`: Dezimalpunkt, Datum `yyyy-MM-ddTHH:mm:ss`, Ja/Nein `true`/`false` | Annahme aus der Erzeugung; am Original zu bestätigen |
| Zugangsdaten | `loginname` und `password` des früheren Portals stehen im Klartext in jeder Datei | `MI:42-44`; `K:Dispo2XOR-04.txt` |
| Was XOR davon liest | nur Kindelemente und deren Attribute nach Namen; die Attribute der Wurzel liest der XOR-Abgleich nicht | `XM:146-150`, `:1982-1997` |

### 2.4 Hindatei «Auftrag» (`Import_<Firma>_<Nr>.xml`)

Auswahl der Etappen: 4.1. Je Etappe ein `ORDER`, null bis n `ORDER_SUPPLEMENT`, null bis n
`POSITION` (`MI:70-211`). In den drei erhobenen Dateien steht je genau ein `ORDER`
(`K:Dispo2XOR-04…06.txt`).

**`ORDER`** – Spalte «XOR» nennt, was der XOR-Abgleich mit dem Attribut tut; «–» heisst: wird
nicht gelesen. Spalte «Original» ist der Stand 2018; «heute» nur, wo er erkennbar abweicht.

| Attribut | XOR | Original (2018) | Herkunft im Nachbau |
|---|---|---|---|
| `ORDER_ID` | **Schlüssel**: `ReferenceID` von Auftrag und Teilauftrag (`XM:446`, `:476-483`, `:528-534`) | `<strOrderNo>-A<intTaskNumber>` (`MI:89`), Form `300-00001-A1` (`output/db/XS_ERP_V250_Welti/sql/functions/udf_ORDE_FormatOrderNo.sql:9-31`; `K:konfiguration.txt:36`) | `ExternalOrderId.Format(order.Number, task.Number)` (4.4) |
| `ORDERTYPE`, `COMPLETE`, `NEEDSIGN` | – | fest 1, 1, 1 (`MI:90-92`, `:186`) | fest |
| `ORDERDATE` | Auftrags- und Teilauftragsdatum (`XM:492-496`, `:608`) | `tblOrderTask.dtmDateFrom` (`MI:93`) | `task.DateFrom`, Uhrzeit 00:00:00 |
| `TOUR_ID`, `USERGROUP_ID`, `PRINCIPAL_APP`, `PRINCIPAL_POBOX`, `LASTUSER_ID`, `SIGNER`, `SHORTNAME`, `FREE1`, `FREE2`, `ADDRESS_ID`, `PICKUP_ID`, `DELIVERY_ID`, `SUBCOMPANY`, `ORDER_FENCE_NAME` | – | leer (`MI:94-100`, `:187-199`) | leer |
| `PRINCIPAL_NAME1` | Name der Adresse des Auftrags in XOR (`XM:507`) | Auftraggeber «Name, Vorname (Debitor-Nr.)», mit Vorsatz «nicht Fix, » beim Gelegenheitsschein, auf 40 Zeichen gekürzt (`MI:97`; `P/usp_ORDE_LL_InitOrderTaskAll.sql:149-159`) | Kunde und Rechnungsadresse des Auftrags (6.1) |
| `PRINCIPAL_NAME2` | Auftragsbezeichnung in XOR; enthält sie «Zeit:», werden die fünf Zeichen danach als Uhrzeit des Teilauftrags gelesen (`XM:490`, `:508-515`, `:610-618`) | `<Dossier-Nr.> Zeit: <Kunden-Zeit von>` (`MI:98`) | Dossier-Nr. formatiert + ` Zeit: ` + `task.CustomerTimeFrom` als `HH:mm` |
| `PRINCIPAL_STREET`, `_ZIP`, `_CITY`, `_COUNTRY`, `_HOUSENUMBER`, `_STATE` | Strasse, PLZ, Ort, Land der XOR-Adresse (`XM:507`); Hausnummer und Kanton nicht gelesen | erste Adresse der Etappe mit Art 1 (Laden): Strasse (40), PLZ (10), Ort (40), Land fest `CH`, Rest leer; **ohne solche Adresse fehlen alle sechs Attribute** (`MI:101-112`) | erste Ladeadresse der Etappe; sonst weglassen |
| `PICKUP_*` (Name, Adresse, `PICKUP_SIGNER`, `PICKUP_SHORTNAME`, `PICKUP_LONGITUDE`, `PICKUP_LATITUDE`), `DELIVERY_*`, `LONGITUDE`, `LATITUDE` | – | leer (`MI:114-149`) | leer |
| `PICKUP_NOTES` | Dispositionstext des Teilauftrags (`XM:606`) | leer (`MI:126`); heute unbekannt | leer, bis der Vergleich anderes zeigt |
| `VEHICLE_ID` | **Personalnummer des Verantwortlichen**, zehnstellig aufgefüllt; fehlt der Mitarbeiter in XOR, wird der Auftrag nicht aufs Gerät gesendet (`XM:549-555`, `:687-700`) | `intAbacusID` des Teamleiters der Etappe, ohne Teamleiter `-9` (`MI:153-162`) | Personalnummer des Teamleiters (Zuteilung mit «TL»); ohne Teamleiter wird nicht gesendet (XR-04) |
| `NOTES` | Arbeitsbeschrieb auf dem Tablet (`XM:605`) | Fliesstext, Aufbau 4.5 (`MI:173-185`, `:213-352`) | `OrderNotesComposer.Compose` |
| `EXTERNALORDER_ID` | «Ihr Sachbearbeiter» des XOR-Auftrags, nur beim ersten Anlegen (`XM:448`, `:479-482`) | leer (`MI:193`); heute unbekannt | leer, bis der Vergleich anderes zeigt |
| `COMMISSION_ID` | Gebiet und Filiale in XOR; unbekannte werden angelegt («Gebiet n», «Filiale n»); der Wert 315 wird fest in 303 gewandelt (`XM:447`, `:454-475`) | leer (`MI:194`); heute vermutlich die Nummer des Dispositionsbereichs (`P/usp_ORDE_LL_InitOrderTaskAll.sql:245-247`, «14.05.2019 ms new») | Nummer des Dispositionsbereichs der Etappe |
| `MAIL` | Zusatzfeld `RTEXT2` des XOR-Auftrags (`XM:491`, `:497-506`) | fehlt 2018; heute vorhanden (`K:Dispo2XOR-04.txt`), Inhalt unbekannt | E-Mail des Auftragskontakts (Annahme), bis der Vergleich anderes zeigt |
| `SIGNATURE` | – | fehlt 2018; heute vorhanden | leer |
| `TYPE` | Auftragsart über eine Zuordnungsliste (`XM:449`, `:537-548`) | fehlt 2018 und in den erhobenen Dateien | nicht geschrieben |

Nicht geschrieben (2018 wie heute, weil das Kennzeichen «gesetzt» fehlt): `TOUR_SORT_ID`,
`STATUS_ID`, alle Zeitstempel (`START_TS`, `LEAVE_TS`, …), `MILAGE`, `ONVEHICLE`, `DELETE`
(`MS:ORDER.cs`; `K:Dispo2XOR-04.txt`).

**`ORDER_SUPPLEMENT`** (`ORDER_ID`, `ID`, `VALUE`): 2018 je Dokument der Etappe ein Eintrag mit
`ID = URL<n>` und `VALUE = <Adresse des Dokumentdienstes><strURL>/<Base64 der Personalnummer des
Teamleiters>` (`MI:354-387`; `strURL` = `/Document/<Firma>/<Dokument>`,
`P/usp_ORDE_LL_InitOrderTaskAll.sql:721-731`). Der XOR-Abgleich lädt eine Adresse herunter oder
nimmt einen Base64-Wert direkt und hängt das Ergebnis als PDF an den Teilauftrag; das Attribut
`FILEDESCRIPTION` (Dateiname) liest er zusätzlich (`XM:1082-1166`). Heute ein Eintrag je Datei
(`K:Dispo2XOR-04…06.txt`), Inhalt unbekannt. Vermutlich das Blatt «Auftragsnummer», das vor jedem
Versand als PDF zur Etappe abgelegt wird (`BL:3537-3574`).

**`POSITION`** – drei Arten, in dieser Reihenfolge; `POS_ID` zählt über alle Arten von 1 an
(`MI:389-514`). Immer geschrieben: `ORDER_ID`, `POS_ID`, `POSTYPE_ID`, `ITEM_ID`, `DESCRIPTION1`,
`DESCRIPTION2`, `UNIT`, `QUANTITY`, `QUANTITY_REAL` = 0, `QUANTITY_GET` = 0, `ORDERNUMBER` = leer,
`FREE1`, `FREE2`, `NOTES`, `ACTION_TYPE` = `0`.

| Art | XOR | Original | Herkunft im Nachbau |
|---|---|---|---|
| 3 Fahrzeug (zuerst) | Artikel `V.<DESCRIPTION2>` (Art «R»); bei `NOTES` = `AGENTUR` / `AGENTUR-INTERN` wird 100'000 abgezogen und `A` / `AI` angehängt, bei `PARTNER` ein `P`; Materialzeile mit Kennung `<ORDER_ID>.<ITEM_ID>.<POS_ID>` (`XM:794-886`) | 2018: `ITEM_ID` = `intTaskResourceID`, `DESCRIPTION1` = Name, `DESCRIPTION2` leer, Einheit «Stunden», Menge 1 (`MI:393-431`). Heute (geschlossen aus `XM:799-815` und `P/xsp_MOBJ_SetPostOrder.sql:180-189`, `:258-297`): `DESCRIPTION2` = Fahrzeugschlüssel (Agentur + 100'000), `NOTES` = Vertragsart `Intern` / `Partner` / `Agentur` / `Agentur-intern` (`P/usp_ORDE_LL_InitOrderTaskAll.sql:436`, `:470`) | je disponierte Fahrzeug-Zuteilung; Schlüssel nach 4.4 |
| 2 Person | Mitarbeiter über `DESCRIPTION2` (zehnstellig), sonst über `DESCRIPTION1` «Name, Vorname»; unbekannte werden in XOR angelegt. Ist es der Verantwortliche: `FREE1`/`FREE2` als Beginn und Ende, daraus Soll-Stunden; Kennung des Teilauftrags `<ORDER_ID>.<ITEM_ID>.<POS_ID>`. Sonst Zusatzmitarbeiter mit Kennung `<ITEM_ID>.<POS_ID>` (`XM:888-1051`) | 2018: `ITEM_ID` = `intTaskResourceID`, `DESCRIPTION1` = Funktion + «Name, Vorname», Einheit «Stunden», Menge 1 (`MI:433-471`). Heute vermutlich zusätzlich `DESCRIPTION2` = Personalnummer und `FREE1`/`FREE2` = Depot-Zeit der Zuteilung (`P/usp_ORDE_LL_InitOrderTaskAll.sql:561-564`, `:650-660`, `:676-679`, «for tablet XOR») | je disponierte Personen-Zuteilung mit Funktion |
| 1 Artikel | Artikel über `ITEM_ID`, fehlt er, wird er angelegt; `UNIT` «Stunden» wird «Std»; Menge **nur beim ersten Anlegen** übernommen; Kennung `<ORDER_ID>.<POS_ID>` (`XM:710-792`) | `ITEM_ID` = `intItemID`, `DESCRIPTION1` = Artikeltext, Einheit «Stück» (heute vermutlich die Einheit des Artikels, `P/usp_ORDE_LL_InitOrderTaskAll.sql:784`), Menge `decQty` (`MI:473-513`); nur Verkaufs- und Mietartikel ohne Lagermiete (`P/usp_ORDE_GetOrderDetailSalesRent.sql:65-70`) | Positionen der Etappe mit Gruppentyp 1 oder 3 ohne Lagermiete |

Nicht gelesen wird das Attribut `ML` (`XM:895`), das den Verantwortlichen ausdrücklich
kennzeichnen könnte; es fehlt in den erhobenen Dateien (`K:Dispo2XOR-04.txt`).

### 2.5 Hindateien «Stammdaten»

Alle drei Listen sind immer vollständig (kein Unterschiedsabgleich, kein Löschen).

**`Userlist_…`** – Wurzel `IMPORT`, je Mitarbeiter ein `USER` (beobachtet 1600, `K:Dispo2XOR-10.txt`).

| Attribut | XOR | Original | Herkunft im Nachbau |
|---|---|---|---|
| `USER_ID` | Personalnummer, zehnstellig aufgefüllt; legt Adresse, Mitarbeiter und – wenn noch keines besteht – ein Tablet-Login an, **Name und Passwort des Logins = `USER_ID`** (`XM:1278`, `:1290`, `:1334-1364`) | `intAbacusID` bzw. bei Agenturmitarbeitern `intTempResourceNo` (`MI:622`; `P/usp_EMPL_GetEmployeeAndTempresourceList.sql:34`, `:50`) | `StaffMember.PersonnelNumber`, `AgencyEmployee.EmployeeNumber` |
| `FIRSTNAME`, `LASTNAME` | Name der Adresse (`XM:1279-1280`, `:1334`) | Vor- und Nachname, je 40 Zeichen; Agentur: Vorname = Name der Agentur (`MI:623-624`; Prozedur `:32-33`, `:48-49`) | gleich |
| `USERGROUP_ID` | Gebiet und Filiale; 315 wird 303 (`XM:1281-1287`, `:1318-1331`) | 2018 fest `88`; heute vermutlich Nummer des Bereichs (Prozedur `:35`, `:51`) | Nummer des Bereichs des Mitarbeiters |
| `COMMISSION_BASE` | Personaltyp: `TAGLÖHNER` → T, `FESTANGESTELLT(ER)` → F, `AGENTUR`/`PARTNER` → E, `AGENTUR-INTERN` → I, sonst P (`XM:1282`, `:1292-1317`) | heute vermutlich Art des Mitarbeiters als Text (Typ 1012) bzw. `Agentur` / `Agentur-intern` (Prozedur `:38`, `:54`) | Text der Art (Typ 1012); Agentur nach `IsInternal` |
| `LOGINNAME`, `PW`, `EMPLOYEE_NUMBER` | – | alle drei = Personalnummer (`MI:625-629`) | `LOGINNAME`, `EMPLOYEE_NUMBER` = Personalnummer; `PW` leer (XF-02) |
| `COUNTRY`, `LANG_ID` | – | fest `CH`, `DE` (`MI:627`, `:630`) | fest |
| `ENABLED` | – | 2018 fest 1 (`MI:631`); heute unbekannt | 1 wenn aktiv, sonst 0 |

**`Vehicle_…`** – Wurzel `IMPORT`, je Fahrzeug ein `VEHICLE` (beobachtet 407, `K:Dispo2XOR-13.txt`).
Feldbelegung vermutet aus `P/usp_VEHI_GetVehicleAndTempresourceList.sql:25-54` und dem, was XOR liest.

| Attribut | XOR | Original (vermutet) | Herkunft im Nachbau |
|---|---|---|---|
| `VEHICLE_ID` | Artikel `V.<VEHICLE_ID>` mit Anhang `AI` / `A` / `P` nach `NOTE`; Einheit km (`XM:1410-1439`). **Kein Abzug von 100'000** wie beim Auftrag | `intVehicleID` bzw. `intTempResourceID` (Prozedur `:28`, `:41`) | Fahrzeugschlüssel nach 4.4, Agenturfahrzeug **ohne** 100'000 |
| `NAME` | Bezeichnung; erstes Wort als Zusatzspalte (`XM:1411`, `:1441-1448`) | `<Nummer> <Bezeichnung>` (Prozedur `:29`, `:42`) | `VehicleNumber` + Leerzeichen + `Description`; Agentur: `Number` + `Name` |
| `VEHICLETYPE_ID` | **Pflicht**: ohne Wert wird das Fahrzeug übergangen; Zusatzfeld `DIMENSION` (`XM:1412-1417`, `:1451-1455`) | Name der Funktion des Fahrzeugs (Prozedur `:32`, `:45`) | Name der Funktion (Deutsch) |
| `NOTE` | Anhang am Schlüssel und Zusatzfeld `FARBE` (`XM:1413`, `:1421-1432`, `:1456-1460`) | `Intern`, `Partner` (Fahrzeugnummer 99999), `Agentur`, `Agentur-intern` (Prozedur `:33`, `:46`) | gleich |
| `SIGN`, `USERGROUP_ID`, `VEHICLESTATUS_ID` | – | Kontrollschild, Nummer des Bereichs; Status 2018 fest `100_OK` (`MI:568`) | Kontrollschild, Bereichsnummer, `100_OK` |

Ohne Filter auf «aktiv» (Prozedur `:37`, `:51` auskommentiert).

**`Itemlist_…`** – Wurzel `DocumentElement`, **ohne XML-Deklaration**, je Artikel ein
`Artikelstamm` mit sieben Kindelementen in dieser Reihenfolge (`MI:645-653`; beobachtet 223,
`K:Dispo2XOR-07.txt`).

| Element | XOR | Original | Herkunft im Nachbau |
|---|---|---|---|
| `ExtKeyArtikel` | **Artikelnummer in XOR**, wenn nicht leer (`XM:1214-1230`) | `intItemID` (`MI:680`) | Artikelschlüssel nach 4.4 |
| `Fahrzeugkennung` | – | leer (`MI:681`) | leer |
| `Artikelnummer` | Artikelnummer in XOR nur, wenn `ExtKeyArtikel` leer ist (`XM:1199-1201`, `:1223-1226`) | `strItemNo` (`MI:682`) | `ItemDefinition.Number` |
| `Bezeichnung` | Name und Suchbegriff (`XM:1231-1232`) | Artikeltext mit Zusatz «(V)» / «(M)» und Einheit in Klammern (`MI:683`; `P/usp_ITEM_GetItemListWithoutWarehouse.sql:78-86`, Aufruf `BL:3775-3779`) | gleich gebildet, Sprache Deutsch |
| `Mengeneinheit` | Einheit (`XM:1205-1207`, `:1233`) | 2018 fest «Stück» (`MI:684`); heute Text bis 10 Zeichen (`K:Dispo2XOR-07.txt`), vermutlich die Einheit des Artikels | Text der Einheit |
| `Typ` | `ARTICLE` → Art «A», alles andere «R» (`XM:1208-1213`) | fest `ARTICLE` (`MI:685`) | fest `ARTICLE` |
| `Gruppe` | – | 2018 leer (`MI:686`); heute Text bis 10 Zeichen | leer, bis der Vergleich anderes zeigt |

Auswahl: aktive Artikel ohne Hilfsartikel-Nummer 4, Gruppe nicht «Lagermiete», Gruppentyp 1 oder 3
(`P/usp_ITEM_GetItemListWithoutWarehouse.sql:137-143`; `MI:673`).

**`Buildinglist_…`** – genau 19 Bytes `<DocumentElement />` (`K:Dispo2XOR-01.txt`); die Tabelle
`tblBuilding` ist leer (`T/tblBuilding.sql:2`). Der XOR-Abgleich tut damit nichts (`XM:151-153`).

### 2.6 Rückdatei (Ordner «XOR2Dispo»): `export_<ORDER_ID>.xml`

Wann: in jedem Durchgang des XOR-Abgleichs für jeden Auftrag, den der Webdienst seit dem letzten
Stand als abgeschlossen meldet, der eine Kennung hat und mindestens einen Lieferschein (Rapport);
nicht, solange eine gleichnamige Datei noch im Ordner liegt (`XM:1502-1524`). Danach sperrt XOR den
Auftrag gegen weitere Hindateien (`XM:1908-1910`, `:484-488`). Der Stand («seit wann») wird nur
beim sauberen Beenden des XOR-Abgleichs gespeichert (`XM:1926-1929`, `:1974-1980`; `XE:44-62`):
Dieselbe Rückdatei kann mehrfach kommen (4.3, XR-21).

Form: XML-Deklaration `utf-8`, Wurzel `EXPORT` mit `comp_id`, `version` (`XM:1509-1512`;
`XD:27-37`); Kinder in dieser Reihenfolge: ein `ORDER`, dann `POSITION`*, dann `INFO`*.

| Element, Attribut | Inhalt | Fundstelle |
|---|---|---|
| `ORDER` `ORDER_ID` | die Kennung aus der Hindatei | `XD:42-44` |
| `ORDER` `SIGNER`, `SIGNATURE` | Name des Unterzeichners und Unterschrift als Base64-Bild, aus dem ersten unterschriebenen Rapport, sonst dem ersten | `XD:45-50`; `XM:1525-1539` |
| `ORDER` `SIGNER2`, `SIGNATURE2` | zweiter Unterzeichner und dessen Unterschrift (JPEG 180 × 72), nur wenn im Rapport vorhanden | `XD:51-90` |
| `ORDER` `FREE1`, `FREE2` | Arbeitsbeginn (abgerundet) und Arbeitsende (aufgerundet) auf 5 Minuten, Form `hh:mm:ss` | `XD:93-98`, `:405-412` |
| `ORDER` `RISKANALYSES` | `ja` / `nein`; nur wenn die XOR-Einstellung `RiskAnalysesFieldID` gesetzt ist; fehlt in den erhobenen Dateien (`K:XOR2Dispo-01.txt`) | `XD:99-123` |
| `POSITION` Art 1 (Material) | `POS_ID` aus der Hindatei (leer bei Artikeln, die auf dem Tablet dazukamen), `ITEM_ID` = Artikelnummer in XOR, `QUANTITY_REAL` = Liefermenge, übrige leer | `XD:134-182`; `XM:1581-1603` |
| `POSITION` Art 3 (Fahrzeug) | `POS_ID`, `ITEM_ID` aus der Hindatei; `DESCRIPTION2` = Fahrzeugschlüssel (Agentur wieder + 100'000); `QUANTITY_REAL` = Kilometer | `XD:184-261`; `XM:1554-1580` |
| `POSITION` Art 2 (Person) | `POS_ID`, `ITEM_ID` aus der Hindatei; `DESCRIPTION2` = Personalnummer ohne führende Nullen; `QUANTITY_REAL` = Stunden, auf 5 Minuten aufgerundet, 3 Stellen; `QUANTITY_GET` = Pause = Ende − Beginn − Stunden (leer, wenn Beginn oder Ende 0 ist); `FREE1`, `FREE2` = erster Beginn und letztes Ende der Stempelungen, auf 5 Minuten | `XD:263-311`; `XM:1612-1729`, `:1942-1962` |
| `POSITION`/`TIMESTAMP` | einzelne Stempelungen; nur bei `UseTimeSheet` (heute aus) | `XD:360-380`; `K:konfiguration.txt:20-21` |
| `INFO` `INFOTYPE_ID` 3 | Rapporttext (`DESCRIPTION1`) | `XM:1736-1739` |
| `INFO` 4 | Bedingungstext | `XM:1750-1753` |
| `INFO` 5 | Bemerkung eines Mitarbeiters (`DESCRIPTION1` = Text, `DESCRIPTION2` = Personalnummer) **oder** Anhang (`DESCRIPTION1` = Dateiname bzw. Titel, `DESCRIPTION2` = Datei als Base64: Bilddokumentation als `<ORDER_ID>-Anhang.pdf`, sonst der Rapport) | `XM:1764-1772`, `:1821-1867` |
| `INFO` 1, 2 | Zusatzangaben des Rapports: Frage (`DESCRIPTION1`) und Antwort (`DESCRIPTION2`); 2 = erscheint auf dem Kundenbeleg, 1 = intern | `XM:1783-1800` |
| `INFO` 10 | «Verlegung Start» / «Verlegung Ende» | `XM:1790-1793` |
| `INFO` 6 | Notiz einer Ressource (`DESCRIPTION2` = Personalnummer) | `XM:1888-1896` |

Beobachtet (`K:XOR2Dispo-01…03.txt`): je Datei ein `ORDER` und 25 `INFO`, **kein `POSITION`**. Ob
das drei Aufträge ohne Stunden sind oder die Regel, entscheidet die Auszählung in 10.2.

### 2.7 Verbuchung der Rückdatei im Original

| Schritt | Wirkung | Fundstelle |
|---|---|---|
| Einlesen | alle `*.xml` des Ordners mit `DataSet.ReadXml`; je Datei verbuchen, PDF erzeugen, nach `…\Save` verschieben. Ein Fehler beendet den Lauf, die Datei bleibt liegen | `ME:37-107` |
| Rohdaten | je `ORDER` eine Zeile `xst_trtMOExportOrder` (Unterschriften als Bild; fehlt die zweite, ein fest hinterlegtes Platzhalterbild), je `POSITION` eine Zeile `…Position`, je `INFO` eine Zeile `…Info`, alle mit Status 1; das SQL wird aus den Werten zusammengesetzt, Hochkommas werden entfernt | `BL:5250-5438` |
| Status | `xsp_MOBJ_SetTransferStatus -9, ORDER_ID` setzt die Etappe auf 54 | `BL:5439`; `P/xsp_MOBJ_SetTransferStatus.sql:80-110` |
| Stunden, Kilometer | `xsp_MOBJ_SetPostOrder`: nur der jüngste Rohsatz; je Position Art 2/3 eine Ist-Zeile anlegen oder ändern (Stunden bzw. Kilometer = `QUANTITY_REAL`, Pause = `QUANTITY_GET`, Zeit = `FREE1`/`FREE2`); Zuteilung aus `ITEM_ID`, Ressource ohne Zuteilung aus `DESCRIPTION2` (Personalnummer, sonst Agentur-Nr. + 100'000; Fahrzeug über den Schlüssel); fehlt die Rückmeldung der Etappe, entsteht sie mit Status 30 | `P/xsp_MOBJ_SetPostOrder.sql:63-67`, `:164-189`, `:203-249`, `:254-377`, `:383-457`, `:470-485` |
| Material | Liefermenge der betroffenen Artikel zuerst 0, dann je Position erhöht; fehlt der Artikel in der Etappe, neue Position mit Status 30 und Preis aus der Preisliste des Kunden, sonst der Firma | `:99-115`, `:494-590` |
| Anhänge | `INFO` 5 mit Datei: Dateityp aus den ersten fünf Zeichen, Titel «Kunde_Datum_Auftrag-A<n>-Anhang.pdf», Ablage als Dokument der Etappe | `:684-779` |
| Status der Etappe | **nicht** auf 30 gehoben (kein `UPDATE tblOrderTask … intStatus` in der Datei) | `P/xsp_MOBJ_SetPostOrder.sql` (ganze Datei) |
| Unterschriebener Auftragsschein | danach erzeugt der Dienst aus Rohdaten und Auftrag ein PDF («Auftragsschein», bei Material zusätzlich «Materialschein»), legt es zur Etappe ab und mailt es (Empfänger aus den Auftragsdaten, sonst Vorgabe; Kopie an den Sachbearbeiter) | `ME:56`; `BL:4587-4616`, `:4679-4701`, `:4756-4773`, `:4989-5052`; `P/usp_ORDE_LL_GetOrderForPDF.sql:29-73`; `P/usp_ORDE_LL_InitOrderTaskPDF.sql:136-197` |

### 2.8 Betriebsmasken des Originals

| Ort | Inhalt | Fundstelle |
|---|---|---|
| Tafel, Spalte «Mobil transfer» | Klick wechselt 0 ↔ 1, solange der Status unter 54 liegt | `SM:808-843` |
| Tafel, Knopf «Transfer manuell» | speichert die Tafel, ruft `SendData` für die gewählte Etappe; bei «… erfolgreich übermittelt!» wird die Zelle 5; aktiv nur bei Status > 0 | `SM:605-683`, `:2790-2797` |
| Tafel, Knopf «Transferstatus» | Dialog mit den Spalten ID, Auftrags-Nr., Datum, Bemerkung, Typ, Fehler aus `xsp_MOBJ_GetLogAndError` | `XS:104-113`, `:333-368`; `P/xsp_MOBJ_GetLogAndError.sql:33-61` |
| Maske «Export Stammdaten für Tablet» (Hauptmenü) | vier Knöpfe: Mitarbeiter, Fahrzeug, Artikel, Gebäude; ohne Rückmeldung an den Benutzer | `output/sys/XS_SYS_V250_Welti/contexts/Dispo.resolved.xml:198`; `…/ExportMaster.resolved.xml:91-102`; `EM:107-165` |

Der Dialog «Transferstatus» zeigt nie einen Fehlertext: Die Fehlertabelle `xst_trtMOError` ist
leer (`T/xst_trtMOError.sql:2`), ihr Schreiber hat keinen Aufrufer (`MI:736-762`; laut S22 1.4).

### 2.9 Kern, Zusatz, tot

| Teil | Einstufung | Grund |
|---|---|---|
| Hindateien Auftrag, Mitarbeiter, Fahrzeuge, Artikel; Rückdatei; Status; Protokoll | Kern | – |
| Unterschriebener Auftragsschein als PDF mit Mail | Zusatz, eigenes Paket nach Frage 3 | braucht Druckvorlage, Ablage und Mail |
| `Buildinglist` und Knopf «Gebäude» | tot | Tabelle leer, Datei ohne Wirkung in XOR (2.5) |
| Importergebnis des Portals (`xst_trtMOImportResult`, `xst_trtMOError`, Status 50 «wird ausgeführt», Status 10 «Abgelehnt») | tot | Tabellen leer; kein Schreiber für 10; 50 seit 2019 unerreichbar, weil `xsp_MOBJ_SetLogDetail` sofort 5 setzt (`P/xsp_MOBJ_SetLogDetail.sql:45-49` gegen `…SetTransferStatus.sql:67-71`) |
| `ORDER_SUPPLEMENT` der Rückrichtung, `POSITION_SUPPLEMENT` | tot | Tabellen leer (`T/xst_trtMOExportOrderSup.sql:2`, `…PositionSup.sql:2`); XOR schreibt sie nicht |
| Zweiter Weg «Rapport-App» mit Push | tot für diese Firma | laut S22 1.8; `SM:623-661` nur bei gesetztem Hub-Namen |

---

## 3. Datenmodell für den Nachbau

### 3.1 Zielmodul: Entscheid

Eigenes Modul `Helios.Modules.Tablet` mit den Projekten `…Domain`, `…Application`,
`…Infrastructure`, `…Api` und dem Testprojekt `tests/Helios.Modules.Tablet.Tests`; Schema `tablet`.
Begründung:

- Die Schnittstelle hat eigene Daten (Läufe, Dateien, Rückmeldungen, Anhänge, Schlüssel), eigene
  Rechte, eine eigene Maske und zwei Hintergrunddienste. Ein Ordner im Host hätte weder Schema noch
  Migrationen noch ein Testprojekt nach den Regeln der Module.
- Sie braucht Daten aus Auftrag, Mitarbeiter, Artikel, Kunde, Adresse, Dossier und Systemverwaltung.
  Module kennen einander nicht: Das Modul beschreibt seinen Bedarf als Ports; der Host, der alle
  kennt, erfüllt sie mit Adaptern unter `src/Helios.Api/Integration/Tablet/`.
- Stunden, Liefermengen und Übertragungsstatus bleiben im Modul Auftrag. Das Modul Tablet speichert
  davon nichts; es schreibt ausschliesslich über Befehle des Auftrags (6.2).

Der Name ist bewusst nicht «XOR»: Das Format ist das Import-/Export-Schema von mobileObjects, XOR
ist die heutige Gegenstelle.

### 3.2 Tabellen

Alle Tabellen tragen die üblichen Änderungsfelder und den Mandanten wie die übrigen Module.

**`tablet.runs`** – `TabletRun`, ein Lauf.

| Feld | Typ | Pflicht | Bemerkung (Vorbild `xst_trtMOLog`, `P/xsp_MOBJ_SetLog.sql:27-42`) |
|---|---|---|---|
| `Id` | `Guid` | ja | |
| `RunNumber` | `int`, eindeutig | ja | fortlaufend aus `tablet.run_number_seq`; erscheint im Dialog «Transferstatus» als «ID» |
| `Kind` | `int` | ja | 1 Aufträge (Abend), 2 Auftrag (einzeln), 3 Stammdaten, 4 Einlesen, 5 automatisch schliessen, 6 Vergleich |
| `Trigger` | `int` | ja | 1 Zeitplan, 2 Benutzer, 3 Wiederholung |
| `BusinessDate` | `DateOnly?` | nein | Tag des Abendlaufs (Schweizer Zeit); **eindeutig je (`Kind`, `BusinessDate`) für `Trigger` = 1**: der Abendlauf entsteht je Tag genau einmal, auch bei Neustart oder zwei Instanzen |
| `State` | `int` | ja | 1 läuft, 2 beendet, 3 beendet mit Fehlern, 4 gescheitert |
| `StartedAt`, `FinishedAt` | `DateTime`, `DateTime?` | ja, nein | |
| `RequestedByUserId` | `Guid?` | nein | leer beim Zeitplan |
| `Remarks` | `string(400)` | nein | z. B. «Abendlauf 26.11.2026: 3 Listen, 41 Etappen, 1 ohne Teamleiter» |

**`tablet.outbound_files`** – `TabletOutboundFile`, eine Hindatei.

| Feld | Typ | Pflicht | Bemerkung |
|---|---|---|---|
| `Id`, `RunId` | `Guid` | ja | |
| `FileKind` | `int` | ja | 1 Auftrag, 2 Mitarbeiter, 3 Fahrzeuge, 4 Artikel |
| `FileNumber` | `int`, eindeutig | ja | aus `tablet.file_number_seq`; zweite Zahl im Dateinamen |
| `FileName` | `string(120)`, eindeutig | ja | 4.2, XR-10 |
| `Content` | `bytea?` | nein | die geschriebenen Bytes; nach `KeepContentDays` geleert |
| `ContentHash` | `string(64)` | ja | SHA-256 der Bytes |
| `SizeBytes`, `ElementCount` | `int` | ja | Zahl der `ORDER` / `USER` / `VEHICLE` / `Artikelstamm` |
| `State` | `int` | ja | 1 erzeugt, 2 geschrieben, 3 abgeholt, 4 hängt, 5 zurückgezogen, 6 gescheitert |
| `WrittenAt`, `PickedUpAt`, `LastSeenName` | `DateTime?`, `DateTime?`, `string(160)?` | nein | 5.4 |
| `ErrorText` | `string(1000)?` | nein | ohne Inhalte der Datei |

**`tablet.task_transfers`** – `TabletTaskTransfer`, Stand je Etappe (Vorbild
`xst_trtMOLogDetail`, `P/xsp_MOBJ_SetLogDetail.sql:51-67`).

| Feld | Typ | Pflicht | Bemerkung |
|---|---|---|---|
| `Id` | `Guid` | ja | |
| `TaskId` | `Guid`, eindeutig | ja | Etappe (Modul Auftrag) |
| `ExternalOrderId` | `string(30)`, eindeutig | ja | `ORDER_ID` |
| `OrderNumber`, `TaskNumber` | `int` | ja | Abschrift für Anzeige und Suche |
| `PendingFileId` | `Guid?` | nein | Datei erzeugt, Status der Etappe noch nicht 5 (5.2 Schritt 6) |
| `LastSentFileId`, `LastSentAt`, `LastSentHash`, `SendCount` | `Guid?`, `DateTime?`, `string(64)?`, `int` | nein | Hash über `ORDER`, `ORDER_SUPPLEMENT` und `POSITION` der Etappe |
| `LastReturnMessageId`, `LastReturnAt`, `ReturnCount` | `Guid?`, `DateTime?`, `int` | nein | |
| `WithdrawNeeded` | `bool` | ja | 4.6, XR-41 |
| `LastError` | `string(1000)?` | nein | z. B. «Kein Teamleiter» |

**`tablet.transfer_events`** – `TabletTransferEvent`, Zeile des Dialogs «Transferstatus»:
`Id`, `RunId`, `TaskId?`, `ExternalOrderId?`, `OccurredAt`, `Kind` (1 gesendet, 2 nicht gesendet,
3 abgeholt, 4 hängt, 5 Rückmeldung verbucht, 6 Rückmeldung mit Warnung, 7 Fehler, 8 automatisch
geschlossen, 9 Duplikat), `Text string(500)`. Index (`TaskId`, `OccurredAt`).

**`tablet.inbound_messages`** – `TabletInboundMessage`, eine Rückdatei (Vorbild
`xst_trtMOExportOrder`).

| Feld | Typ | Pflicht | Bemerkung |
|---|---|---|---|
| `Id`, `RunId` | `Guid` | ja | |
| `FileName` | `string(160)` | ja | |
| `ContentHash` | `string(64)`, **eindeutig** | ja | SHA-256 der Dateibytes: dieselbe Datei wird nie zweimal verbucht |
| `ExternalOrderId` | `string(30)` | ja | Index |
| `TaskId` | `Guid?` | nein | leer, solange die Etappe nicht gefunden ist |
| `State` | `int` | ja | 1 gelesen, 2 verbucht, 3 verbucht mit Warnungen, 4 Fehler (wiederholbar), 5 Duplikat, 6 ersetzt (eine jüngere Rückdatei derselben Etappe gilt) |
| `Attempts`, `ReceivedAt`, `BookedAt` | `int`, `DateTime`, `DateTime?` | | |
| `SignerName`, `Signer2Name` | `string(200)?` | nein | |
| `WorkStart`, `WorkEnd` | `TimeOnly?` | nein | `FREE1`, `FREE2` des `ORDER` |
| `RiskAnalysis` | `bool?` | nein | |
| `Warnings` | `string(2000)?` | nein | Regelnamen, keine Inhalte |

**`tablet.inbound_positions`** – `MessageId`, `Sequence`, `PositionType` (1, 2, 3), `PosId int?`,
`ItemKey string(60)`, `ResourceKey string(60)` (`DESCRIPTION2`), `Quantity decimal(12,3)`,
`BreakHours decimal(12,3)?`, `TimeFrom`, `TimeTo` `TimeOnly?`, `State` (1 neu, 2 verbucht,
3 übersprungen, 4 Fehler), `Note string(300)?`. Vorbild `xst_trtMOExportPosition`.

**`tablet.inbound_infos`** – `MessageId`, `Sequence`, `InfoType int`, `Question string`,
`Answer string?`, `EmployeeNumber int?`, `AttachmentId Guid?`. Vorbild `xst_trtMOExportInfo`.
Ein Anhang steht nie in `Answer`.

**`tablet.attachments`** – `Id`, `MessageId`, `TaskId?`, `Kind` (1 Unterschrift, 2 zweite
Unterschrift, 3 Dokument), `FileName string(200)`, `MediaType string(80)`, `Content bytea`,
`Sha256 string(64)`, `SizeBytes int`, `DocumentId Guid?` (gesetzt, sobald eine Dokumentablage
angeschlossen ist, 6.4). Eindeutig (`TaskId`, `Kind`, `Sha256`): ein Anhang, der mit einer
wiederholten Rückdatei erneut kommt, entsteht nicht doppelt.

**`tablet.external_keys`** – `TabletExternalKey`: `Kind` (1 Fahrzeug, 2 Agenturfahrzeug,
3 Artikel, 4 Zuteilung), `EntityId Guid`, `ExternalKey int`, `IsLegacy bool`. Eindeutig
(`Kind`, `EntityId`) und (`Kind`, `ExternalKey`). **`tablet.key_counters`** – `Kind`, `NextValue int`.

**`tablet.known_employee_numbers`** – `Number int` (Schlüssel), `FirstSentAt`, `LastSentAt`: welche
Personalnummern XOR aus einer Mitarbeiterliste kennt (XR-06).

### 3.3 Einstellungen (keine Tabelle)

Abschnitt `Helios:Tablet` der Host-Konfiguration, gelesen von
`src/Helios.Api/Integration/Tablet/TabletConfiguration.cs` nach dem Vorbild
`Integration/Disposition/DispositionConfiguration.cs` (ungültiger Wert bricht den Start ab).
Zugangsdaten gehören in den Geheimnisspeicher, nie in die Datenbank oder in ein Protokoll.

| Einstellung | Typ, Vorgabe | Bedeutung |
|---|---|---|
| `Enabled` | `bool`, `false` | Hauptschalter; ohne ihn meldet `IMobilePaperTransfer.IsAvailable` `false` |
| `OutboundEnabled`, `InboundEnabled` | `bool`, `false` | je Richtung; für die Einführung (7.2) |
| `DryRun` | `bool`, `true` | Hindateien gehen nach `DryRunFolder`, nie in den echten Ordner; Rückdateien werden gelesen, aber nicht verschoben und nicht verbucht |
| `OutboundFolder`, `InboundFolder` | Pfad | «Dispo2XOR», «XOR2Dispo» |
| `ArchiveFolder`, `ErrorFolder`, `DryRunFolder`, `CompareFolder` | Pfad | eigene Ablage von Helios (nicht der Ordner `Save` der XOR-Seite) |
| `CompanyFileKey` | `string` | erste Zahl im Dateinamen |
| `PortalCompanyId` | `uint` | `comp_id` der Wurzel; muss in der Rückdatei gleich sein |
| `RootLoginName`, `RootPassword` | Geheimnis, leer | Attribute der Wurzel (XF-01) |
| `NightlyTime` | `TimeOnly`, `18:00` | Abendlauf, Schweizer Zeit (Frage 1) |
| `MasterDataLeadMinutes` | `int`, 5 | Abstand zwischen Listen und Aufträgen (XF-11) |
| `InboundIntervalSeconds` | `int`, 60 | Abholen der Rückdateien (2018: 5 Minuten, `MWE:98-102`) |
| `StuckAfterMinutes` | `int`, 30 | ab wann eine nicht abgeholte Hindatei «hängt» |
| `AutoCloseAfterMonths` | `int`, 2 | `P/usp_SYST_JOB_SetStatusTransferOrderTask.sql:33` |
| `RaiseStatusOnReturn` | `bool`, `false` | XR-27, Frage 5 |
| `MaxInboundAttempts` | `int`, 3 | dann Fehlerordner |
| `KeepContentDays` | `int`, 90 | Inhalt geschriebener Hindateien |
| `DocumentBaseUrl` | `string?`, leer | Adresse für `ORDER_SUPPLEMENT` (XR-09) |

### 3.4 Verweise über Modulgrenzen (nur Ids)

`TaskId`, `RequestedByUserId`, `EntityId` der Schlüsseltabelle. Namen, Nummern und Texte der
Hindatei werden bei jedem Schreiben frisch über Ports geholt; gespeichert ist nur die geschriebene
Datei selbst (zeitlich begrenzt) und der Hash.

### 3.5 Statusmodell

Der fachliche Übertragungsstatus ist und bleibt `OrderTask.TransferStatus` im Auftrag (gebaut;
`H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Domain/Orders/OrderTask.cs:85`, `:239-240`).
Das Modul Tablet führt nur den technischen Stand von Datei und Rückmeldung (3.2).

| Wert | Kürzel der Tafel | Text | Wer setzt im Nachbau |
|---|---|---|---|
| 0 | – | nicht markiert | Tafel (Klick), gebaut |
| 1 | T | Transfer | «Disponieren» und Klick in der Tafel, gebaut (`OrderTask.MarkScheduled`) |
| 5 | P | in Portal | Tablet: Hindatei geschrieben (XR-12) |
| 9 | G | automatisch geschlossen | Tablet: Abendlauf (XR-14) |
| 10 | X | Abgelehnt | niemand (2.9); bleibt in der Legende |
| 50 | A | wird ausgeführt | niemand (2.9); bleibt in der Legende |
| 54 | F | Abgeschlossen | Tablet: Rückdatei verbucht (XR-26) |

---

## 4. Regeln

### 4.1 Auswahl der Etappen (XR-01 bis XR-06)

| Nr. | Regel | Fundstelle |
|---|---|---|
| XR-01 | Gesendet wird eine Etappe, wenn alles gilt: Auftrag und Etappe nicht gelöscht; `IsShowInScheduling`; Status 25 bis 99; mindestens eine nicht gelöschte Zuteilung; Dossier aktiv; `TransferStatus` = 1. Der Abendlauf kennt **keine Datumsgrenze** | `P/usp_ORDE_GetOrderPaperListService.sql:71-106` mit `@IsCopy = 2` (`BL:3355`) |
| XR-02 | «Transfer manuell» nimmt dieselbe Regel für genau eine Etappe | `:103`; `MW:51-56` |
| XR-03 | Eine Etappe mit `TransferStatus` ≥ 54 wird nie mehr gesendet (XOR hat den Auftrag gesperrt, `XM:484-488`) | `SM:824-834` |
| XR-04 | Ohne Teamleiter mit Personalnummer > 0 wird die Etappe nicht gesendet; `TransferStatus` bleibt 1, Ereignis «Kein Teamleiter» (Original: Meldung «Kein TL in Auftrag!») | `MI:153-166`, `:62-65` |
| XR-05 | Personen-Zuteilungen erscheinen nur disponiert und mit Funktion; Fahrzeuge nur disponiert | `P/usp_ORDE_LL_InitOrderTaskAll.sql:446`, `:481`, `:627-634` |
| XR-06 | Vor einem Auftrag muss XOR den Teamleiter kennen: Steht dessen Personalnummer nicht in `tablet.known_employee_numbers`, schreibt derselbe Lauf zuerst eine Mitarbeiterliste und den Auftrag erst nach `MasterDataLeadMinutes` | neu; Grund `XM:554-555`, `:697-700` |

### 4.2 Schreiben der Hindateien und automatisches Schliessen (XR-07 bis XR-14)

| Nr. | Regel |
|---|---|
| XR-07 | **Eine Datei je Etappe**, auch im Abendlauf. XOR bricht eine Auftragsdatei beim ersten Fehler an einer Position ganz ab und wiederholt sie jede Minute (`XM:264-268`, `:164-167`); so trifft ein Fehler nur eine Etappe. Für XOR ist es gleich, ob ein `ORDER` oder viele in einer Datei stehen (`XM:217-299`) |
| XR-08 | Form: UTF-8 ohne Kennung am Dateianfang; `IMPORT`-Dateien mit Deklaration `<?xml version="1.0" encoding="utf-8"?>`, Einzug zwei Leerzeichen, Zeilenende CR LF; Wurzel und Attribute nach 2.3; Attribute in der Reihenfolge der Schemaklassen (`MS:`); `null` → Attribut fehlt, leer → `=""`; Dezimalpunkt; Datum `yyyy-MM-ddTHH:mm:ss`. Itemlist ohne Deklaration. Zeichen, die XML 1.0 nicht erlaubt, werden entfernt (XF-05). Alles am Original zu bestätigen (7.3) |
| XR-09 | `ORDER_SUPPLEMENT`: wird nur geschrieben, wenn `DocumentBaseUrl` gesetzt ist und die Etappe Dokumente hat; bis dahin keines. Der Vergleich (7.3) zeigt, was heute darin steht; danach wird die Regel festgelegt |
| XR-10 | Dateiname: `Import_<CompanyFileKey>_<FileNumber>.xml`, `Userlist_…`, `Vehicle_…`, `Itemlist_…`. `FileNumber` beginnt über der höchsten alten Protokoll-Nr. (7.2), damit in keiner Ablage ein Name doppelt vorkommt |
| XR-11 | Schreiben ist unteilbar: zuerst `<Name>.tmp` im Zielordner, dann umbenennen zu `<Name>.xml`. XOR sieht nur `*.xml` und `*.imp` (`XM:103`, `:119`) |
| XR-12 | Erst wenn die Datei als `*.xml` im Ordner liegt, wird die Etappe 5; und nur, wenn sie noch 1 ist |
| XR-13 | Die Feldbelegung liegt als eine Tabelle im Code (`OrderFileMapping`, `UserFileMapping`, `VehicleFileMapping`, `ItemFileMapping`): je Attribut Name, Reihenfolge, Quelle, Höchstlänge. Der Vergleich berichtigt Zeilen dieser Tabelle, nicht den Schreiber |
| XR-14 | Automatisch schliessen: Eine Etappe, die XR-01 erfüllt und deren Datum mindestens `AutoCloseAfterMonths` Monate zurückliegt, wird statt gesendet auf 9 gesetzt (`P/usp_SYST_JOB_SetStatusTransferOrderTask.sql:22-41`). Der Schritt läuft im Abendlauf **vor** der Auswahl der Aufträge; im Original läuft der Job um 23:00, also nach dem Sammelversand (laut S30) – eine alte, neu markierte Etappe geht dort noch einmal hinaus, bevor sie geschlossen wird |

### 4.3 Vermutete Fehler des Originals (aus dem Code gelesen, nicht an Daten geprüft)

Berichtigt wird, was XOR nicht bemerkt. Jede Berichtigung erhält einen Test.

| Nr. | Vermuteter Fehler | Fundstelle | Nachbau |
|---|---|---|---|
| XF-01 | Jede Hindatei trägt Benutzername und Passwort des früheren Portals im Klartext in der Wurzel; XOR liest die Wurzel nicht | `MI:42-44`; `XM:146-150` | Attribute bleiben, Werte leer (Vorgabe); einstellbar über den Geheimnisspeicher |
| XF-02 | Die Mitarbeiterliste trägt je Person ein Passwort gleich der Personalnummer; XOR liest `PW` nicht | `MI:626`; `XM:1278-1282` | `PW=""` |
| XF-03 | Status 5 («in Portal») wird gesetzt, **bevor** die Datei geschrieben ist; scheitert das Schreiben, zeigt die Tafel trotzdem P | `MI:86` gegen `:49-58`; `P/xsp_MOBJ_SetLogDetail.sql:45-49` | XR-12 |
| XF-04 | Im Sammelversand entscheidet der Teamleiter der **letzten** Etappe, ob die Datei für alle geschrieben wird; die Status sind dann schon 5 | `MI:79-87`, `:163-166`, `:46-65` | je Etappe entschieden (XR-04, XR-07) |
| XF-05 | Der Versand hat keine Fehlerbehandlung: ein unerlaubtes Zeichen im Text oder ein Datenfehler an einer Etappe bricht den ganzen Lauf ab | `MI:30-68`; `MW:99-119` | je Etappe ein Versuch; Fehler als Ereignis, übrige laufen weiter; unerlaubte Zeichen entfernt |
| XF-06 | Vor dem Versand werden in allen Textfeldern die Zeichen `'`, `´` und `` ` `` gelöscht (Namen wie «D'…» werden verändert) | `BL:3658-3659` | Zeichen bleiben; im Vergleich als bekannte Abweichung geführt |
| XF-07 | Mitarbeiter ohne Personalnummer gehen mit `USER_ID` 0 in die Liste; XOR legt dafür einen gemeinsamen Mitarbeiter «0000000000» an | `P/usp_EMPL_GetEmployeeAndTempresourceList.sql:34`; `XM:1288-1290` | Personen mit Nummer 0 werden nicht geschrieben; Hinweis im Lauf |
| XF-08 | Ein Fehler an einer Rückdatei beendet den Lauf; die Datei bleibt liegen und sperrt alle folgenden, bis jemand sie von Hand entfernt | `ME:37-107` | je Datei eigene Behandlung; nach `MaxInboundAttempts` in den Fehlerordner, sichtbar in der Maske, wiederholbar |
| XF-09 | Das SQL der Verbuchung wird aus den Werten der Rückdatei zusammengesetzt; Hochkommas werden entfernt statt maskiert; Zahlen stehen roh im SQL | `BL:5264-5438` | Werte nur als Parameter; Texte unverändert |
| XF-10 | Zahlen der Rückdatei hängen von der Sprache des XOR-Servers ab (`Conversions.ToString`): Ein Dezimalkomma stünde roh im zusammengesetzten SQL und liesse die ganze Verbuchung der Datei scheitern. Eine auf 5 Minuten aufgerundete Zeit nach 23:55 wird `1.00:00:00`; daran scheitert die Position (Status 3), ihre Stunden fehlen dann still | `XD:153`, `:283`, `:305-308`, `:405-412`; `BL:5347-5362`, `:5456-5458`; `P/xsp_MOBJ_SetPostOrder.sql:274-275`, `:660-675` | `TabletNumbers`: Punkt und Komma; `d.hh:mm:ss` gilt als Tagesende; nie stiller Verlust (Warnung) |
| XF-11 | Im Ordner steht `Import_…` alphabetisch vor `Userlist_…`: Ein Auftrag für einen neuen Mitarbeiter wird vor der Liste gelesen und nicht aufs Gerät gesendet; die Datei gilt trotzdem als erledigt | `XM:119-123`, `:687-700`, `:155-163` | Listen zuerst, Aufträge nach `MasterDataLeadMinutes` bzw. sobald die Listen abgeholt sind (XR-06, 5.2) |
| XF-12 | Hat ein Mitarbeiter nicht gestempelt, liefert XOR Beginn 23:55:00 und Ende 00:00:00; das Original speichert diese Zeiten | `XM:1944-1961`; `XD:285-286`; `P/xsp_MOBJ_SetPostOrder.sql:356-357` | dieses Paar gilt als «keine Zeit» |
| XF-13 | Fehlt die zweite Unterschrift, speichert das Original ein Platzhalterbild als Unterschrift | `BL:5292-5299` | nichts gespeichert |
| XF-14 | Verweist `ITEM_ID` auf eine Zuteilung, die es nicht mehr gibt, entsteht keine Ist-Zeile; die Position gilt trotzdem als verbucht | `P/xsp_MOBJ_SetPostOrder.sql:345-377`, `:652-655` | Ressource aus `DESCRIPTION2` (XR-23); sonst Warnung |
| XF-15 | Bei jeder Position werden alle Ist-Zeilen der Etappe ohne Zuteilung gelöscht – auch von Hand erfasste | `P/xsp_MOBJ_SetPostOrder.sql:117-121` | ersetzt werden nur Zeilen der Herkunft «Schnittstelle» (XR-24) |
| XF-16 | Stunden und Kilometer einer Position werden immer beide geschrieben: eine Fahrzeugzeile setzt die Stunden auf 0, eine Personenzeile die Kilometer | `:480-481` | Person: nur Stunden und Pause; Fahrzeug: nur Kilometer |
| XF-17 | Die Etappe wird über die Auftragsnummer **ohne Firma** gesucht und bei mehreren Treffern die erste genommen | `:96-97`, `:160-162` | Suche im Mandanten; genau ein Treffer verlangt |
| XF-18 | Der Dateityp eines Anhangs wird nur an acht Anfangsfolgen erkannt; alles andere wird ohne Endung abgelegt | `:715-723` | Erkennung an den entschlüsselten Bytes (PDF, JPEG, PNG, MP4); Unbekanntes als `.bin` mit Warnung |
| XF-19 | Der Job, der alte Etappen auf 9 setzt, gilt fest für Firma 1 | `P/usp_SYST_JOB_SetStatusTransferOrderTask.sql:32` | je Mandant (XR-14) |

Nicht in unserer Hand, dem Auftraggeber zur Weitergabe an XOR gemeldet (10.3): Tablet-Logins mit
Passwort gleich Personalnummer (`XM:1359-1360`); die Menge einer bestehenden Materialzeile wird
bei einer erneuten Hindatei nicht nachgeführt (`XM:753-775`); der feste Bereichswechsel 315 → 303
(`XM:454-457`, `:1284-1287`); der Stand der Rückmeldungen wird nur beim sauberen Beenden
gespeichert (`XM:1977`).

### 4.4 Schlüssel und ihre Stabilität (XR-15 bis XR-19)

XOR kennt die alten Schlüssel. Sie bleiben über die Ablösung gleich:

| Gegenstand | Schlüssel in den Dateien | Art im Original | Nachbau: übernommene Datensätze | Nachbau: neue Datensätze |
|---|---|---|---|---|
| Etappe | `ORDER_ID` | fachlich: Auftragsnummer + `-A` + Etappennummer | gleich gebildet aus `OrderEntry.Number` und `OrderTask.Number`; **kein alter Schlüssel nötig** | gleich |
| Mitarbeiter | `USER_ID`, `VEHICLE_ID` des Auftrags, `DESCRIPTION2` Art 2 | fachlich: Personalnummer (Abacus) | `StaffMember.PersonnelNumber` | gleich; ohne Nummer nicht übertragbar (XF-07) |
| Agenturmitarbeiter | dieselben | fachlich: `intTempResourceNo` | `AgencyEmployee.EmployeeNumber` | gleich |
| Bereich | `COMMISSION_ID`, `USERGROUP_ID` | fachlich: Bereichsnummer | `Department.Number` | gleich |
| Fahrzeug | `VEHICLE_ID` der Liste, `DESCRIPTION2` Art 3 | **Datenbankschlüssel** `intVehicleID` | `Vehicle.LegacyId` | Zähler der Art 1 |
| Agenturfahrzeug | dieselben (im Auftrag + 100'000) | **Datenbankschlüssel** `intTempResourceID` | `AgencyVehicle.LegacyId` | Zähler der Art 2 |
| Artikel | `ExtKeyArtikel`, `ITEM_ID` Art 1 | **Datenbankschlüssel** `intItemID` | `ItemDefinition.LegacyId` | Zähler der Art 3 |
| Zuteilung | `ITEM_ID` Art 2 und 3 | **Datenbankschlüssel** `intTaskResourceID` | `OrderTaskAssignment.LegacyId` | Zähler der Art 4 |
| Zeile | `POS_ID` | laufende Nummer in der Datei | laufende Nummer | gleich |

| Nr. | Regel |
|---|---|
| XR-15 | `ExternalKeys.Resolve(kind, entityId, legacyId)`: Gibt es einen Eintrag in `tablet.external_keys`, gilt er. Sonst wird einer angelegt: mit `LegacyId`, wenn vorhanden (`IsLegacy = true`), sonst mit dem nächsten Wert des Zählers. Der Eintrag ändert sich nie mehr |
| XR-16 | Die Zähler werden einmal bei der Einführung gesetzt (Befehl `InitializeExternalKeys`, 5.6): je Art höchster alter Schlüssel + 1; bei Artikeln zusätzlich über der grössten rein numerischen Artikelnummer (XOR führte Artikel zeitweise unter der Artikelnummer, `P/xsp_MOBJ_SetPostOrder.sql:101-105`). Fahrzeuge bleiben unter 100'000 (ab 100'000 gilt ein Schlüssel als Agenturfahrzeug, `:402-404`; `XD:203-224`); der Befehl scheitert, wenn das nicht einzuhalten ist |
| XR-17 | Rückweg: Ein Schlüssel wird zuerst in `tablet.external_keys` gesucht, dann als `LegacyId` im Modul der Sache. So werden auch Etappen verbucht, die noch XS:Dispo gesendet hat |
| XR-18 | `ExternalOrderId.TryParse`: Muster `^\d{3}-\d{1,7}-A\d{1,3}$`; Auftragsnummer = Ziffern vor `-A` ohne Bindestrich, Etappennummer = Ziffern danach. Das Original schneidet am ersten Buchstaben `A` (`P/xsp_MOBJ_SetPostOrder.sql:93-95`) |
| XR-19 | `ITEM_ID` der Art 2/3 im Rückweg: Enthält der Wert einen Bindestrich, zählen nur die Ziffern dahinter (`:166-173`) |

### 4.5 Auftragstext `NOTES` (XR-20)

Reine Funktion `OrderNotesComposer.Compose`; Zeilenende CR LF, Trenner `\r\n --------- \r\n`.
Aufbau nach `MI:174-185` und `MI:213-351`:

1. Kopf: «Dossier-Nr.: …», «Auftrags-Nr.: <ORDER_ID>», «Fahrzeuge: …» und «Mitarbeiter: …» (Bedarf
   aus den Dienstleistungspositionen: Menge und Kurzbezeichnung bzw. Funktionsname,
   `P/usp_ORDE_LL_InitOrderTaskAll.sql:47-62`), «Sachbearbeiter: Name / Telefon», «Berater: Name /
   Telefon», «Auftraggeber: …», «Kontakt: Name / Telefon», «Referenz: …», «Transportgut: …».
2. Trenner, dann «Ausführungsdatum: <langes Datum>», «Zeit Depot: … Kunden Zeit: …»,
   «Dauer ca: <Stunden> Std.» (Depot-Zeit bis − von, abzüglich Pause, `:337`).
3. Adressen der Etappe nach Reihenfolge: `L<n>: ` (Laden) bzw. `A<n>: ` (Abladen), dahinter PLZ,
   Ort, Strasse, Zusatz, Name, Vorname, Firma, Stockwerk, Distanz, Bemerkung, Telefon – je nur,
   wenn nicht leer.
4. «Hilfsmaterial:», «Instruktionen:», «Schwercolis:», «Montage:», «Verpacken:» – je nur, wenn
   nicht leer.
5. Artikelzeilen: Text, bei Menge > 0 «, Menge: <Menge>».

Formatierte Texte werden als reiner Text übergeben (`BL:3631-3656`). Der Text enthält Namen und
Telefonnummern von Kunden und Mitarbeitern: Er wird nie protokolliert.

### 4.6 Änderung und Löschung (XR-40 bis XR-43)

| Nr. | Regel | Grund |
|---|---|---|
| XR-40 | Eine Änderung wird übertragen, indem die Etappe **ganz neu** gesendet wird (wieder markieren, dann Abendlauf oder «Transfer manuell»). XOR gleicht ab: neue Zeilen kommen dazu, fehlende Material- und Personenzeilen werden entfernt; wechselt der Teamleiter oder fällt Material weg, zieht XOR den Auftrag vom Gerät zurück und stellt ihn neu zu | `XM:302-375`, `:549-604` |
| XR-41 | **Eine Löschung kennt die Schnittstelle nicht** (`DELETE` wird nie geschrieben und von XOR nie gelesen). Wird eine Etappe mit Status 5 gelöscht, entsperrt oder verliert sie alle Zuteilungen, setzt der Abendlauf `WithdrawNeeded`; die Maske führt sie unter «Auf dem Tablet zurückziehen», bis ein Benutzer sie abhakt | `MS:ORDER.cs` (`DELETE` mit Kennzeichen); `XM:229-242` |
| XR-42 | Stammdaten: immer ganze Listen; XOR legt an und ändert, löscht nie und liest `ENABLED` nicht | `XM:1266-1493` |
| XR-43 | Kommt für eine Etappe mit Status 54 nochmals eine Markierung, wird sie verworfen (XR-03) | `XM:484-488` |

### 4.7 Einlesen und Verbuchen (XR-21 bis XR-33)

| Nr. | Regel | Fundstelle |
|---|---|---|
| XR-21 | Dieselbe Datei (gleicher Hash) wird nie zweimal verbucht: Zustand «Duplikat», Datei ins Archiv. Eine andere Datei zur selben Etappe ersetzt die frühere: **die jüngste gilt** | `P/xsp_MOBJ_SetPostOrder.sql:63-64`, `:470-485` |
| XR-22 | Art 2 (Person): Zuteilung aus `ITEM_ID` (XR-17, XR-19); Ressource und Funktion aus der Zuteilung; Datum von/bis aus der Zuteilung, sonst das Datum der Etappe; Stunden = `QUANTITY_REAL`, Pause = `QUANTITY_GET`, beide kaufmännisch auf 2 Stellen; Zeit von/bis = `FREE1`/`FREE2` (XF-10, XF-12) | `:254-377`, `:470-485` |
| XR-23 | Ohne (gültige) Zuteilung: Person über `DESCRIPTION2` als Personalnummer, sonst als Nummer eines Agenturmitarbeiters; Fahrzeug über `DESCRIPTION2` als Fahrzeugschlüssel (≥ 100'000: Agenturfahrzeug, Schlüssel − 100'000). Unbekannt → Position «übersprungen», Warnung | `:383-457` |
| XR-24 | Art 3 (Fahrzeug): Zuteilung dieses Fahrzeugs in der Etappe (über `ITEM_ID`, sonst über die Ressource); Kilometer = `QUANTITY_REAL` | `:180-189`, `:256-334` |
| XR-25 | Abgleich mit der bestehenden Rückmeldung der Etappe: Zeilen mit Zuteilung werden über die Zuteilung gefunden und geändert, sonst angelegt; Zeilen der Herkunft «Schnittstelle» ohne Zuteilung werden durch die der neuen Datei ersetzt; **von Hand erfasste Zeilen, verrechnete Zeilen und an den Lohn übertragene Zeilen bleiben unberührt** (verrechnete: Warnung statt Änderung) | `:117-121`, `:470-485`; RE RF-45 |
| XR-26 | Nach dem Verbuchen wird die Etappe 54, aus jedem Status | `P/xsp_MOBJ_SetTransferStatus.sql:105-110` |
| XR-27 | Etappe, Auftrag und Positionen werden **nicht** auf 30 gehoben (`RaiseStatusOnReturn = false`); die Rückmeldung selbst trägt 30 | 2.7; RE 6.4 |
| XR-28 | Art 1 (Material): Artikel über `ITEM_ID` als Schlüssel (XR-17), sonst als Artikelnummer; Mengen je Artikel summieren; hat die Etappe eine Position mit dem Artikel, wird deren Liefermenge **gesetzt** (nicht erhöht); sonst entsteht eine Position mit Menge = max(Summe, 0), Liefermenge = Summe, Status 30, Preis aus der Preisliste des Kunden, sonst der Firma. Unbekannter Artikel → übersprungen, Warnung | `:99-115`, `:494-590` |
| XR-29 | `ORDER`: Namen der Unterzeichner, Arbeitsbeginn und -ende an die Rückmeldung; Unterschriften als Anhänge der Art 1 und 2 | `BL:5264-5301` |
| XR-30 | `INFO` mit Datei (Art 5, `DESCRIPTION2` ist gültiges Base64 von mindestens 64 Zeichen): Anhang der Art 3; Dateiname = `DESCRIPTION1`, wenn er eine Endung hat, sonst «<Kunde>_<Datum der Etappe>_<ORDER_ID>-Anhang» + Endung nach dem Inhalt (XF-18) | `P/xsp_MOBJ_SetPostOrder.sql:715-760` |
| XR-31 | Übrige `INFO` als Text: Art 1/2 Frage und Antwort, 3 Rapporttext, 4 Bedingungstext, 5 Bemerkung mit Personalnummer, 6 Notiz, 10 Verlegung | `P/usp_ORDE_LL_InitOrderTaskPDF.sql:153-193` |
| XR-32 | Wurzel: `comp_id` muss `PortalCompanyId` sein, sonst Fehler «fremde Firma» ohne Verbuchung | neu |
| XR-33 | Etappe nicht gefunden: Zustand 4 (wiederholbar), nach `MaxInboundAttempts` Fehlerordner; nichts wird verbucht | neu (Original: stille Nullwerte, `:96-97`) |

### 4.8 Reine, getestete Funktionen (Paket X1, `…Tablet.Domain/`)

`ExternalOrderId` (Format, TryParse); `TabletNumbers` (Dezimal mit Punkt oder Komma, Zeit
`hh:mm:ss` und `d.hh:mm:ss`, Paar 23:55/00:00); `OrderNotesComposer`; `ImportXmlWriter`
(Auftrag, Mitarbeiter, Fahrzeuge, Artikel; aus fertigen Datensätzen zu Bytes);
`ExportXmlReader` (Bytes zu `TabletReturn`); `AttachmentSniffer` (Dateityp aus Bytes);
`ReturnPlanner` (aus `TabletReturn` und dem Stand der Etappe die Liste der Buchungen und Warnungen,
XR-22 bis XR-31, ohne Datenbank); `CanonicalXml` (Vergleich zweier Dateien ohne Rücksicht auf
Reihenfolge der Attribute und Leerraum, 7.3); `OutboundFileState` (aus den Dateinamen im Ordner
der Zustand einer Hindatei, 5.4).

---

## 5. Abläufe im Nachbau

Zwei Hintergrunddienste im Modul (`BackgroundService` wie `OfferFollowUpWorker`), beide über
`IBackgroundRunner.RunForEachTenantAsync`: `tablet-outbound` (Takt 60 Sekunden) und
`tablet-inbound` (Takt `InboundIntervalSeconds`). Systembenutzer `system:tablet-outbound` bzw.
`system:tablet-inbound` mit genau den Rechten `tablet.transfer.run` und den in 6.2 genannten
Rechten der Zulieferungen. Je Mandant und Dienst läuft höchstens ein Schritt zugleich
(Sitzungssperre der Datenbank mit festem Schlüssel; wer sie nicht bekommt, überspringt den Schritt).

### 5.1 Abendlauf (Auslöser: Zeitplan, `NightlyTime`, Schweizer Zeit)

| Schritt | Zeitpunkt | Tun |
|---|---|---|
| 1 | T | Lauf «Stammdaten» anlegen (eindeutig je Tag, 3.2); scheitert das Anlegen an der Eindeutigkeit, ist der Lauf schon erfolgt: Ende |
| 2 | T | Mitarbeiter-, Fahrzeug- und Artikelliste erzeugen und schreiben (5.3); `tablet.known_employee_numbers` nachführen |
| 3 | T | Lauf «automatisch schliessen»: Etappen mit Status 1 und Datum ≤ heute − `AutoCloseAfterMonths` werden 9, Ereignis 8 (XR-14, Vorbild `P/usp_SYST_JOB_SetStatusTransferOrderTask.sql:22-41`) |
| 4 | T | `WithdrawNeeded` nachführen (XR-41) |
| 5 | sobald die drei Listen abgeholt sind, spätestens T + `MasterDataLeadMinutes` | Lauf «Aufträge (Abend)»: alle Etappen nach XR-01; je Etappe 5.3 |
| 6 | danach | Lauf beenden; Zusammenfassung in `Remarks` |

Fällt der Host zur Zeit T aus, holt der erste Schritt nach dem Start den Lauf des Tages nach,
solange der Tag (Schweizer Zeit) nicht vorbei ist.

### 5.2 Eine Etappe senden (Abendlauf und «Transfer manuell»)

| Schritt | Tun | Wenn es hier abbricht |
|---|---|---|
| 1 | Daten der Etappe über `ITabletOrderSource` lesen; XR-01 bis XR-05 prüfen. Nicht sendbar → Ereignis 2 mit Grund, Ende | nichts geschehen |
| 2 | XR-06: Teamleiter unbekannt → zuerst Mitarbeiterliste (5.3), Auftrag wird für «frühestens in `MasterDataLeadMinutes`» vorgemerkt | Liste doppelt möglich, unschädlich (ganze Liste) |
| 3 | Schlüssel auflösen (XR-15), Datei erzeugen (reine Funktion) | nichts geschehen |
| 4 | **Eine Transaktion im Modul Tablet:** `outbound_files` (Zustand 1, mit Inhalt), `task_transfers.PendingFileId`, neue `external_keys` | nichts geschehen |
| 5 | Datei in den Ordner schreiben (XR-11); Zustand 2 | Wiederanlauf: Dateien im Zustand 1 werden geschrieben; liegt die Datei schon mit gleichem Hash, nur Zustand 2 |
| 6 | Auftrag: `SetTaskTransferStatus(TaskId, nur wenn 1 → 5)`; danach `PendingFileId` leeren, `LastSent…` setzen, Ereignis 1 | Wiederanlauf: Etappen mit `PendingFileId` und Datei im Zustand ≥ 2 holen Schritt 6 nach |

Kein doppeltes Senden: Eine Etappe mit `PendingFileId` wird von keinem Lauf gewählt; nach Schritt 6
ist sie 5 und fällt aus XR-01. «Transfer manuell» liefert der Tafel sofort das Ergebnis der
Schritte 1 bis 6 («300-00001-A1 erfolgreich übermittelt!» bzw. den Grund).

### 5.3 Eine Liste schreiben

Daten über `ITabletResourceSource` bzw. `ITabletItemSource` lesen, Schlüssel auflösen, Datei
erzeugen, Schritte 4 und 5 aus 5.2. Auslöser: Abendlauf, XR-06 oder Knopf der Maske.

### 5.4 Abholung überwachen (jeder Schritt von `tablet-outbound`)

Für jede Hindatei im Zustand 2 oder 4 wird der Ordner nach Namen durchsucht, die mit dem Namen
ohne Endung beginnen (`<Name>.xml`, `<Name>.xml.imp`, `<Name>retry.xml`, `<Name>retryretry.xml` …,
2.2):

| Befund | Zustand | Ereignis |
|---|---|---|
| keine Datei mehr | 3 abgeholt, `PickedUpAt` | 3 |
| Datei noch da, jünger als `StuckAfterMinutes` | bleibt 2 | – |
| Datei noch da, älter, oder Name enthält `retry` | 4 hängt | 4 (einmal) |

Liegt im Ordner eine `*.xml` oder `*.imp`, die Helios nicht geschrieben hat, schreibt Helios in
diesem Schritt nichts und meldet «fremder Schreiber im Ordner» (Schutz gegen Parallelbetrieb, 7.2).
Eine hängende Datei rührt Helios nicht von selbst an; die Maske bietet «Zurückziehen» (löscht alle
Namensformen der Datei, Zustand 5) und «Neu senden».

### 5.5 Rückdateien einlesen (jeder Schritt von `tablet-inbound`)

| Schritt | Tun | Wenn es hier abbricht |
|---|---|---|
| 1 | `export_*.xml` im Ordner, nach Namen; nur Dateien, die sich seit 5 Sekunden nicht geändert haben und sich ausschliesslich öffnen lassen (XOR schreibt direkt in die Zieldatei, `XM:1908`) | – |
| 2 | Bytes lesen, Hash bilden. Hash bekannt → Ereignis 9, Datei ins Archiv, weiter | Datei bleibt, nächster Schritt wiederholt |
| 3 | Lesen (`ExportXmlReader`), XR-32. Nicht lesbar → Fehlerordner, Ereignis 7 | dito |
| 4 | **Eine Transaktion im Modul Tablet:** `inbound_messages` (Zustand 1), Positionen, Infos, Anhänge | Hash noch unbekannt → wie neu |
| 5 | Etappe suchen (`FindTask`, XR-18, XR-33); `ReturnPlanner` bildet die Buchung | Zustand 1 → nächster Schritt setzt bei 5 fort |
| 6 | **Ein Befehl im Auftrag:** `ApplyTabletReturn` (Stunden, Kilometer, Pause, Material, Status 54; 6.2). Der Befehl ist wiederholbar: Derselbe Inhalt ändert nichts | Zustand 1 → Schritt 6 wird wiederholt |
| 7 | Zustand 2 oder 3, frühere Nachricht derselben Etappe 6 «ersetzt», `task_transfers` nachführen, Ereignis 5 oder 6; Datei ins Archiv (`ArchiveFolder\XOR2Dispo\<jjjj>\<mm>\`) | Zustand 2, Datei noch da → beim nächsten Schritt Duplikat, Datei ins Archiv |

Fehler in Schritt 5 oder 6: `Attempts` + 1, Zustand 4; nach `MaxInboundAttempts` wandert die Datei
in den Fehlerordner und bleibt in der Maske stehen («Erneut verbuchen»). Die übrigen Dateien
laufen weiter (XF-08). Solange eine Rückdatei im Ordner liegt, schreibt XOR sie nicht neu
(`XM:1515`); deshalb verlässt jede Datei den Ordner, auch die fehlerhafte.

### 5.6 Aktionen der Benutzer

| Aktion | Ort | Recht | Wirkung |
|---|---|---|---|
| Markieren (Klick «Mobil transfer») | Tafel | wie heute (gebaut) | 0 ↔ 1 |
| «Transfer manuell» | Tafel, an ihrem Ort (`XS:611`) | Recht der Tafel zum Ändern **und** `tablet.transfer.send` | Tafel speichern, dann 5.2; Ergebnistext unter dem Knopf wie im Original (`XS:612`) |
| «Transferstatus» | Tafel (`XS:613`) | `tablet.transfer.view` | Dialog mit den Ereignissen der Etappe: ID (Lauf-Nr.), Auftrags-Nr., Datum, Bemerkung, Typ, Fehler |
| «Mitarbeiter», «Fahrzeug», «Artikel» | Maske «Export Stammdaten für Tablet» | `tablet.transfer.send` | 5.3, mit Ergebnismeldung |
| Protokoll ansehen | dieselbe Maske, darunter | `tablet.transfer.view` | Läufe, Hindateien mit Zustand, Rückmeldungen mit Zustand, Liste «Auf dem Tablet zurückziehen» |
| «Zurückziehen», «Neu senden», «Erneut verbuchen», «Erledigt» (Rückzug) | dieselbe Maske | `tablet.transfer.send` | 5.4, 5.5, XR-41 |
| `InitializeExternalKeys`, Vergleichsläufe (7.3) | dieselbe Maske, Abschnitt «Einführung» | `tablet.transfer.admin` | XR-16; 7.3 |

Rechte: `tablet.transfer.view`, `tablet.transfer.send`, `tablet.transfer.admin`,
`tablet.transfer.run` (nur Systembenutzer). Menüschlüssel der Maske wie im Original
`ExportMaster`. Die Maske zeigt nie Dateiinhalte, Unterschriften oder Stunden; Anhänge und
Unterschriften sind nur über die Etappe mit `order.feedback.view` abrufbar (6.3).

### 5.7 Löschen

Nichts in diesem Modul wird von Benutzern gelöscht. `Content` geschriebener Hindateien wird nach
`KeepContentDays` geleert; Läufe, Ereignisse, Rückmeldungen und Anhänge bleiben.

---

## 6. Schnittstellen zu gebauten Modulen

### 6.1 Was das Modul braucht (Ports in `…Tablet.Application/Common/Ports/`)

Jeder Port mit `IsAvailable`, Ersatz-Umsetzung `Unavailable…` und Adapter im Host
(`src/Helios.Api/Integration/Tablet/`). Ohne Adapter ist die Schnittstelle «nicht verfügbar»; die
Dienste tun dann nichts.

| Port | Zweck | Adapter ruft (über `ISender`) |
|---|---|---|
| `ITabletOrderSource` | markierte Etappen, Daten einer Etappe für die Hindatei, Etappe zu `ORDER_ID`, Kandidaten für 9 und für den Rückzug | Auftrag: neue Abfragen 6.2. Namen dazu gebündelt über gebaute Abfragen: `ListCustomerOptionsByIds`, `ListAddressOptionsByIds`, `ListUserContactsByIds`, `GetDossierSummaries`, Bereiche über die Abfrage hinter `IDepartmentDirectory`, Artikel über `ListItemOptionsByIds`, Ressourcen über 6.2 |
| `ITabletOrderWriter` | Übertragungsstatus setzen; Rückmeldung verbuchen | Auftrag: neue Befehle 6.2 |
| `ITabletResourceSource` | Mitarbeiter- und Fahrzeugliste; Ressource zu Personalnummer bzw. altem Schlüssel | Mitarbeiter: neue Abfragen 6.2 |
| `ITabletItemSource` | Artikelliste; Artikel zu altem Schlüssel oder Nummer | Artikel: neue Abfrage 6.2 |
| `ITabletDocumentSink` | Anhang in eine allgemeine Dokumentablage geben | **kein Anbieter gebaut**: nur Ersatz-Umsetzung; die Anhänge liegen bis dahin in `tablet.attachments` |

### 6.2 Was den Modulen dafür fehlt (Paket X2; je Modul ein neuer Ordner `Integration/Tablet/`)

Alle Abfragen verlangen das Recht `tablet.transfer.send` oder `tablet.transfer.run` (Name als
Konstante im jeweiligen Modul; Personalnummern und Namen sind heikel), sind auf höchstens 200 Ids
je Aufruf gebündelt und liefern keine gelöschten Datensätze.

**Auftrag** (`…Order.Application/Integration/Tablet/`):

| Signatur | Inhalt |
|---|---|
| `ListTabletMarkedTasks() : IQuery<IReadOnlyList<Guid>>` | XR-01 ohne Etappe; braucht einen Index auf `TransferStatus` (Teilindex «= 1») |
| `GetTabletTaskExports(IReadOnlyList<Guid> TaskIds) : IQuery<IReadOnlyList<TabletTaskExportDto>>` | je Etappe alles für `ORDER`, `NOTES` und `POSITION`: Nummern, Status, Kennzeichen aus XR-01 einzeln (damit der Grund genannt werden kann), Daten und Zeiten, Texte der Etappe, Adressen, Zuteilungen (Id, `LegacyId`, Art, Ressource, Funktion, «TL», disponiert, Depot-Zeit), Positionen (Id, Artikel, Gruppentyp, Menge, Text), Ids von Kunde, Rechnungsadresse, Dossier, Sachbearbeiter, Berater, Dispositionsbereich; Kontakt, Referenz, Volumen |
| `FindTabletTask(int OrderNumber, int TaskNumber) : IQuery<TabletTaskStateDto?>` | Etappe mit Zuteilungen (Id, `LegacyId`, Ressource), Positionen (Id, Artikel-Id, Liefermenge) und bestehenden Ist-Zeilen (Id, Zuteilung, Ressource, Herkunft, gesperrt) |
| `ListTabletAutoCloseTasks(DateOnly UpTo) : IQuery<IReadOnlyList<Guid>>` | Status 1, Datum ≤ `UpTo`, sonst XR-01 |
| `ListTabletWithdrawTasks(IReadOnlyList<Guid> TaskIds) : IQuery<IReadOnlyList<Guid>>` | von den genannten jene, die XR-41 erfüllen |
| `SetTaskTransferStatus(IReadOnlyList<TaskTransferStatusChange> Changes) : ICommand<int>` mit `TaskTransferStatusChange(Guid TaskId, IReadOnlyList<int>? OnlyIfIn, int NewStatus)` | setzt nur, wenn der heutige Wert in `OnlyIfIn` liegt (leer = immer); Rückgabe: Zahl der geänderten Etappen |
| `ApplyTabletReturn(TabletReturnInput Input) : ICommand<TabletReturnResultDto>` im Ordner `…Order.Application/Feedback/Integration/` (RE 6.4) | eine Klammer: Ist-Zeilen über `ITaskReportWriter.SaveAsync` (`Origin = FeedbackOrigins.Interface`, `CheckVersion = false`, `RaiseStatus` aus der Eingabe) nach XR-25; Liefermengen und neue Positionen nach XR-28; `TransferStatus` 54. Eingabe: `TaskId`, `IReadOnlyList<TabletResourceRow>` (Zuteilung?, Art, Ressource, Datum, Zeit, Stunden?, Kilometer?, Pause?), `IReadOnlyList<TabletMaterialRow>` (Artikel-Id, Menge), `RaiseStatus`. Ergebnis: Id der Rückmeldung, Zahl geänderter Zeilen, Warnungen als Regelnamen |

Dazu zwei benannte Änderungen an gebauten Dateien des Auftrags, nur durch Paket X2:
`…Order.Domain/Feedback/OrderTaskReport.cs` – `TaskReportResourceData` erhält
`decimal? BreakHours` (`null` = gespeicherte Pause bleibt), `ApplyResources` übernimmt sie;
`…Order.Domain/Feedback/OrderTaskReportResource.cs` – Setzen der Pause. Die Maske bleibt
unverändert (sie sendet `null`). Grund: Die Pause schreibt nur die Schnittstelle (RE 3.4), der
gebaute Speicherdienst kann sie heute nicht setzen
(`H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Domain/Feedback/OrderTaskReport.cs:11-41`).

**Mitarbeiter** (`…Employee.Application/Integration/Tablet/`):
`ListTabletEmployees() : IQuery<IReadOnlyList<TabletEmployeeDto>>` (Id, Art Mitarbeiter/Agentur,
Nummer, Vorname, Nachname bzw. Agentur und Name, Bereich-Id, Art des Mitarbeiters als Text bzw.
intern/extern, aktiv); `ListTabletVehicles() : IQuery<IReadOnlyList<TabletVehicleDto>>` (Id, Art
Fahrzeug/Agentur, `LegacyId`, Nummer, Bezeichnung, Kontrollschild, Bereich-Id, Name der Funktion,
Vertragsart, aktiv); `FindTabletResources(TabletResourceLookup Lookup) : IQuery<…>` (zu
Personalnummern, Agentur-Nummern und alten Fahrzeugschlüsseln die Ids).

**Artikel** (`…Item.Application/Integration/Tablet/`):
`ListTabletItems() : IQuery<IReadOnlyList<TabletItemDto>>` (Id, `LegacyId`, Nummer, Bezeichnung
Deutsch, Einheit als Text, Gruppentyp, Auswahl nach 2.5);
`FindTabletItems(IReadOnlyList<int> LegacyIds, IReadOnlyList<string> Numbers) : IQuery<…>`.

### 6.3 Was das Modul anbietet

| Angebot | Für wen |
|---|---|
| Adapter `MobilePaperTransferAdapter` für den gebauten Port `IMobilePaperTransfer` der Disposition (`H/src/Modules/Helios.Modules.Disposition/Helios.Modules.Disposition.Application/Common/Ports/MobilePaperTransfer.cs:11-21`): `SendAsync(taskId, …)` → `TransferTaskNow(taskId)`; `IsAvailable` = `Enabled` | Tafel: `GetBoardCapabilities.MobileTransfer` wird `true`, die Knöpfe erscheinen (DE 5.7) |
| Neuer Port der Disposition `IMobileTransferLog` (`ListAsync(Guid taskId) : IReadOnlyList<MobileTransferLogRow>`) mit Ersatz-Umsetzung (leere Liste) und Adapter auf `ListTaskTransferEvents(taskId)` | Dialog «Transferstatus» |
| `GetTaskTabletReturn(Guid TaskId) : IQuery<TaskTabletReturnDto?>` (Unterzeichner, Arbeitsbeginn/-ende, Texte, Liste der Anhänge) und `GetTabletAttachment(Guid AttachmentId)`; Recht `order.feedback.view` | spätere Anzeige in der Maske «Auftragsdetail rückmelden» und der unterschriebene Auftragsschein (Paket X6) |

### 6.4 Was fehlt und nicht Teil dieses Entwurfs ist

- **Dokumentablage zur Etappe**: Das Original legt Anhänge und PDF als Dokument der Etappe ab
  (`usp_COMM_SaveDocument`, Tabelle 64). Im Nachbau gibt es dafür noch keinen Anbieter; die Anhänge
  bleiben im Modul und wandern später über `ITabletDocumentSink`.
- **Unterschriebener Auftragsschein mit Mail** (2.7, letzte Zeile): eigenes Paket X6 nach Frage 3,
  auf `BuildOrderPaper` (Auftrag), `IPdfRenderer` und `IMailSender`.

---

## 7. Übernahme der Altdaten, Einführung, Prüfbarkeit

### 7.1 Altdaten

| Bestand | Menge | Übernahme |
|---|---|---|
| `tblOrderTask.intStatusTransfer` | – | bereits übernommen (`H/tools/Helios.LegacyImport/OrderTaskImport.cs:102`, `:361`) |
| Ist-Zeilen, Liefermengen aus früheren Rückmeldungen | – | bereits übernommen (Reg. A-094) |
| `xst_trtMOExportOrder`, `…Position`, `…Info` (Rohdaten mit Unterschriften und Anhängen) | 141'257 / 628'894 / 2'637'108 Zeilen, zusammen rund 4,6 GB (`T/…:2`) | **nicht** übernommen: Rohprotokoll; die Wirkung ist übernommen, die Dokumente gehören zur Übernahme der Dokumentablage (Frage 6) |
| `xst_trtMOLog`, `…LogDetail` | 110'467 / 210'918 | nicht übernommen; der Dialog «Transferstatus» zeigt Ereignisse ab der Einführung |
| Alte Schlüssel | – | stehen als `LegacyId` in den Modulen; `InitializeExternalKeys` setzt nur die Zähler (XR-16) |

Kein Importbefehl. Voraussetzung der Einführung: Die letzte Übernahme der Aufträge, Zuteilungen,
Mitarbeiter, Fahrzeuge und Artikel ist gelaufen, bevor Helios die erste Datei schreibt (XR-17).

### 7.2 Einführung ohne Parallelbetrieb (nur ein System schreibt)

1. **Trockenlauf** (Wochen vorher): `Enabled`, `DryRun = true`. Helios schreibt nach `DryRunFolder`
   und liest Kopien alter Rückdateien aus `CompareFolder`; die echten Ordner werden nie berührt.
   Vergleichsläufe 7.3 bis ohne unerklärte Abweichung.
2. **Stichtag, abends nach dem letzten Sammelversand von XS:Dispo:** den Windows-Dienst
   `XS.mobileObjectsService` anhalten und auf «deaktiviert» stellen; den SQL-Agent-Job «XSDispo set
   StatusTransfer OrderTask» abschalten. Prüfen, dass «Dispo2XOR» leer ist und «XOR2Dispo» keine
   ungelesene Rückdatei enthält (sonst liest sie Helios nach Schritt 4).
3. Letzte Übernahme der Altdaten; `InitializeExternalKeys`; `tablet.file_number_seq` und
   `tablet.run_number_seq` über die höchste alte Protokoll-Nr. setzen.
4. `DryRun = false`, zuerst `InboundEnabled`, dann `OutboundEnabled`.
5. Schutz im Betrieb: Findet Helios im Ordner «Dispo2XOR» eine fremde Datei, schreibt es nicht und
   meldet es (5.4). Etappen, die noch XS:Dispo gesendet hat, kommen mit den alten Schlüsseln zurück
   und werden über `LegacyId` verbucht (XR-17).
6. Zurück geht es nur, solange XS:Dispo noch führt: beide Schalter aus, alten Dienst starten.

Der XOR-Abgleich wird nicht angefasst.

### 7.3 Prüfbarkeit ohne Zugriff auf XOR

Die Agenten haben keinen Zugriff auf die Ablage; der Koordinator fährt die Läufe und gibt die
Berichte (ohne Werte) zurück.

| Lauf | Wie | Beweist |
|---|---|---|
| **V1 Hinrichtung, Aufträge** | Der Koordinator kopiert abgelegte `Import_…`-Dateien nach `CompareFolder\Dispo2XOR`. Befehl `CompareOutboundFiles`: je Datei die `ORDER_ID` lesen, die Etappe in der übernommenen Datenbank suchen, die Hindatei mit dem Schreiber von Helios erzeugen und mit `CanonicalXml` vergleichen (Reihenfolge der Attribute und Leerraum zählen nicht; zusätzlich ein zweiter, strenger Vergleich der Bytes). Bericht je Attribut: gleich / fehlt / zusätzlich / anderer Wert – **nur Namen und Zahlen, keine Werte**; die Werte sieht nur der Benutzer mit `tablet.transfer.admin` in der Maske | gleiche Elemente, Attribute, Schlüssel und Texte. Etappen, die seit dem Versand geändert wurden, weichen zu Recht ab: verglichen wird deshalb die Ablage der letzten Tage vor einer frischen Übernahme |
| **V2 Hinrichtung, Listen** | dieselbe Art für `Userlist_…`, `Vehicle_…`, `Itemlist_…` der letzten Nacht: Vergleich als Menge über den Schlüssel (`USER_ID`, `VEHICLE_ID`, `ExtKeyArtikel`) | gleiche Auswahl (Anzahl), gleiche Schlüssel, gleiche Felder |
| **V3 Form** | erste Bytes, Deklaration, Zeilenenden, Reihenfolge der Attribute einer Originaldatei je Art gegen XR-08 | Zeichensatz und Form |
| **V4 Rückrichtung** | Der Koordinator kopiert abgelegte `export_…`-Dateien nach `CompareFolder\XOR2Dispo`. Befehl `CompareInboundFiles`: lesen, Etappe suchen, `ReturnPlanner` rechnen und **mit den übernommenen Ist-Zeilen und Liefermengen vergleichen** (die XS:Dispo aus derselben Datei erzeugt hat); verbucht wird nichts | gleiche Wirkung: Stunden, Kilometer, Pause, Zeiten, Liefermengen; Abweichungen nur dort, wo 4.3 berichtigt |
| **V5 XOR-Seite als Prüfstein** | Tests in `tests/Helios.Modules.Tablet.Tests/XorContract/`: ein kleiner Nachbau der Leseregeln des XOR-Abgleichs aus `XM:` (welche Attribute er verlangt, wie er Kennungen bildet, Itemlist ohne Deklaration) liest die von Helios erzeugten Dateien | XOR findet, was es sucht |
| **V6 Wiederholbarkeit** | Tests: dieselbe Rückdatei zweimal, zwei verschiedene zur selben Etappe, Abbruch nach jedem Schritt aus 5.2 und 5.5 | kein doppeltes Senden, kein doppeltes Verbuchen |

Abnahme der Hinrichtung: V1 bis V3 ohne unerklärte Abweichung. Bekannte, gewollte Abweichungen:
XF-01, XF-02, XF-06, XF-07, die Dateinummer und – bis zur Klärung – `ORDER_SUPPLEMENT`.

---

## 8. Baupakete

### 8.1 Übersicht

| Paket | Aufgabe | Eigene Ordner | Wartet auf |
|---|---|---|---|
| **X1 Fundament und Format** | Modul anlegen; Domäne (alle Aggregate aus 3.2, alle reinen Funktionen aus 4.8, Feldtabellen XR-13); Persistenz (DbContext `TabletDbContext`, Konfigurationen, Repositories); `TabletOptions`; Ports mit Ersatz-Umsetzung; `ExternalKeys`; Prüfstein V5 | `src/Modules/Helios.Modules.Tablet/Helios.Modules.Tablet.Domain/**`, `…Application/Common/**`, `…Infrastructure/Persistence/**`, `…Infrastructure/DependencyInjection.cs`; `tests/Helios.Modules.Tablet.Tests/Domain/**`, `…/XorContract/**` | – |
| **X2 Zulieferungen und Adapter** | 6.2 in Auftrag, Mitarbeiter, Artikel (nur die neuen Ordner `Integration/Tablet/` und `Feedback/Integration/` sowie die zwei benannten Dateien); Adapter und `TabletConfiguration` im Host | `…Order.Application/Integration/Tablet/**`, `…Order.Application/Feedback/Integration/**`, `…Employee.Application/Integration/Tablet/**`, `…Item.Application/Integration/Tablet/**`; `src/Helios.Api/Integration/Tablet/**`; Tests `tests/Helios.Modules.Order.Tests/Integration/Tablet/**`, `…Employee.Tests/Integration/Tablet/**`, `…Item.Tests/Integration/Tablet/**`, `tests/Helios.Api.Tests/Integration/Tablet/**` | Signaturen der Ports aus X1 (8.2) |
| **X3 Ausgang** | 5.1 bis 5.4: Läufe, Auswahl, Dateien schreiben, Abholung, Abendlauf, `TransferTaskNow`, `SendMasterData`, `WithdrawOutboundFile`, `ResendTask`, `InitializeExternalKeys`, Dienst `TabletOutboundWorker`; Vergleich V1 bis V3 | `…Tablet.Application/Outbound/**`, `…Tablet.Infrastructure/Outbound/**`; `tests/Helios.Modules.Tablet.Tests/Outbound/**` | X1 |
| **X4 Eingang** | 5.5: Ordner lesen, `ReceiveReturnFile`, `BookReturnMessage`, Anhänge, Wiederholung, Dienst `TabletInboundWorker`; Abfragen 6.3 Zeile 3; Vergleich V4, V6 | `…Tablet.Application/Inbound/**`, `…Tablet.Infrastructure/Inbound/**`; `tests/Helios.Modules.Tablet.Tests/Inbound/**` | X1 |
| **X5 Oberfläche und Betrieb** | API (`TabletController`), Abfragen des Protokolls; Maske «Export Stammdaten für Tablet» mit Protokoll; in der Tafel die Knöpfe «Transfer manuell» und «Transferstatus» mit Dialog; Port `IMobileTransferLog` und Befehl `TransferTaskToTablet` in der Disposition | `…Tablet.Api/**`, `…Tablet.Application/Monitoring/**`; `web/src/features/tablet/**`; in der Disposition **nur**: neu `…Disposition.Application/Common/Ports/MobileTransferLog.cs`, neu `…Disposition.Application/Board/TabletTransfer.cs`, geändert `…Disposition.Api/DispositionBoardController.cs` (zwei Routen), geändert `web/src/features/disposition/board/TaskDetailPanel.tsx`, neu `web/src/features/disposition/board/TransferLogDialog.tsx`, geändert `web/src/features/disposition/api/boardApi.ts`; `tests/Helios.Modules.Tablet.Tests/Monitoring/**`, `tests/Helios.Modules.Disposition.Tests/Board/TabletTransferTests.cs` | X1; Befehle aus X3/X4 nach Signatur |
| X6 (später) | unterschriebener Auftragsschein als PDF, Ablage, Mail | nach Frage 3 | X4 |

Fünf Pakete arbeiten gleichzeitig; X2 bis X5 programmieren gegen die Signaturen aus 8.2 bis 8.4.
Wer sicher gehen will, baut X1 und X2 in einer ersten und X3 bis X5 in einer zweiten Welle.
**Erster nutzbarer Stand:** X1 bis X4 mit `DryRun = true` – Helios erzeugt Dateien in den
Probeordner, und die Vergleichsläufe V1 bis V4 können gefahren werden. Gemeinsame Dateien
(`Program.cs`, `IntegrationRegistration.cs`, `MenuCatalog.cs`, `screens.tsx`, Projektdateien,
Solution, Migrationen) führt der Koordinator zusammen; jedes Paket nennt seine Zeilen.

### 8.2 Signaturen X1

```csharp
// …Tablet.Domain/Format/
public static class ExternalOrderId
{
    public static string Format(int orderNumber, int taskNumber);          // «300-00001-A1»
    public static bool TryParse(string? value, out int orderNumber, out int taskNumber);
}
public sealed record TabletFileHeader(uint CompanyId, string LoginName, string Password);
public sealed record TabletOrder(string OrderId, DateOnly OrderDate, string PrincipalName1, string PrincipalName2,
    TabletPrincipalAddress? LoadAddress, string LeaderNumber, string Notes, string CommissionId,
    string ExternalOrderRef, string Mail, string PickupNotes);
public sealed record TabletPrincipalAddress(string Street, string Zip, string City, string Country);
public sealed record TabletOrderSupplement(string OrderId, string Id, string Value);
public sealed record TabletPosition(string OrderId, int PosId, int PositionType, string ItemId, string Description1,
    string Description2, string Unit, decimal Quantity, string Free1, string Free2, string Notes);
public sealed record TabletOrderFile(TabletOrder Order, IReadOnlyList<TabletOrderSupplement> Supplements,
    IReadOnlyList<TabletPosition> Positions);
public sealed record TabletUser(string UserId, string FirstName, string LastName, string UserGroupId,
    string CommissionBase, bool Enabled);
public sealed record TabletVehicle(string VehicleId, string Name, string Sign, string VehicleTypeId,
    string UserGroupId, string Note);
public sealed record TabletItem(string ExternalKey, string Number, string Description, string Unit, string Group);

public static class ImportXmlWriter
{
    public static byte[] WriteOrders(TabletFileHeader header, IReadOnlyList<TabletOrderFile> orders);
    public static byte[] WriteUsers(TabletFileHeader header, IReadOnlyList<TabletUser> users);
    public static byte[] WriteVehicles(TabletFileHeader header, IReadOnlyList<TabletVehicle> vehicles);
    public static byte[] WriteItems(IReadOnlyList<TabletItem> items);       // ohne Deklaration
}
public static class TabletFileNames { public static string Build(int fileKind, string companyFileKey, int fileNumber); }

public sealed record TabletReturn(uint CompanyId, string OrderId, string Signer, byte[]? Signature, string? Signer2,
    byte[]? Signature2, TimeOnly? WorkStart, TimeOnly? WorkEnd, bool? RiskAnalysis,
    IReadOnlyList<TabletReturnPosition> Positions, IReadOnlyList<TabletReturnInfo> Infos);
public sealed record TabletReturnPosition(int PositionType, int? PosId, string ItemId, string Description2,
    decimal Quantity, decimal? BreakHours, TimeOnly? TimeFrom, TimeOnly? TimeTo, IReadOnlyList<string> Warnings);
public sealed record TabletReturnInfo(int InfoType, string Description1, string? Text, byte[]? File);
public static class ExportXmlReader { public static Result<TabletReturn> Read(ReadOnlyMemory<byte> file); }

public static class OrderNotesComposer { public static string Compose(TabletOrderNotesInput input); }
public static class TabletNumbers
{
    public static bool TryParseDecimal(string? text, out decimal value);
    public static bool TryParseTime(string? text, out TimeOnly? time);     // «1.00:00:00» → 23:59:59 mit Warnung des Aufrufers
    public static bool IsNoStampPair(TimeOnly? from, TimeOnly? to);        // 23:55 / 00:00
}
public static class AttachmentSniffer { public static (string Extension, string MediaType) Detect(ReadOnlySpan<byte> content); }
public static class CanonicalXml
{
    public static IReadOnlyList<XmlDifference> Compare(ReadOnlyMemory<byte> expected, ReadOnlyMemory<byte> actual,
        XmlCompareOptions options);
}
public static class ReturnPlanner
{
    public static TabletReturnPlan Plan(TabletReturn message, TabletTaskState task, TabletReturnLookups lookups);
}
public static class OutboundFileState { public static int Evaluate(string fileName, IReadOnlyList<TabletFolderEntry> folder,
    DateTime writtenAt, DateTime now, int stuckAfterMinutes); }
```

```csharp
// …Tablet.Application/Common/Ports/ – je mit bool IsAvailable und Unavailable…-Klasse
public interface ITabletOrderSource
{
    Task<Result<IReadOnlyList<Guid>>> ListMarkedTaskIdsAsync(CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<TabletTaskSource>>> GetTasksAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken);
    Task<Result<TabletTaskState?>> FindTaskAsync(int orderNumber, int taskNumber, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<Guid>>> ListAutoCloseTaskIdsAsync(DateOnly upTo, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<Guid>>> ListWithdrawTaskIdsAsync(IReadOnlyList<Guid> taskIds, CancellationToken cancellationToken);
}
public interface ITabletOrderWriter
{
    Task<Result<int>> SetTransferStatusAsync(IReadOnlyList<TabletStatusChange> changes, CancellationToken cancellationToken);
    Task<Result<TabletBookingResult>> ApplyReturnAsync(TabletBooking booking, CancellationToken cancellationToken);
}
public interface ITabletResourceSource
{
    Task<Result<IReadOnlyList<TabletEmployeeSource>>> ListEmployeesAsync(CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<TabletVehicleSource>>> ListVehiclesAsync(CancellationToken cancellationToken);
    Task<Result<TabletResourceMatches>> FindAsync(TabletResourceLookup lookup, CancellationToken cancellationToken);
}
public interface ITabletItemSource
{
    Task<Result<IReadOnlyList<TabletItemSource>>> ListItemsAsync(CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<TabletItemSource>>> FindAsync(IReadOnlyList<int> legacyIds, IReadOnlyList<string> numbers, CancellationToken cancellationToken);
}
public interface ITabletDocumentSink
{
    Task<Result<Guid>> StoreAsync(Guid taskId, string fileName, string mediaType, byte[] content, CancellationToken cancellationToken);
}
// Kurznamen der Fehler: tablet_order_source, tablet_order_writer, tablet_resource_source, tablet_item_source, tablet_document_sink.

// …Tablet.Application/Common/
public interface ITabletFolder                     // Umsetzung in Infrastructure; in Tests ein Ordner im Arbeitsspeicher
{
    Task<IReadOnlyList<TabletFolderEntry>> ListAsync(TabletFolderKind folder, CancellationToken cancellationToken);
    Task WriteAtomicAsync(TabletFolderKind folder, string fileName, ReadOnlyMemory<byte> content, CancellationToken cancellationToken);
    Task<byte[]?> TryReadStableAsync(TabletFolderKind folder, string fileName, CancellationToken cancellationToken);
    Task MoveAsync(TabletFolderKind from, string fileName, TabletFolderKind to, string targetName, CancellationToken cancellationToken);
    Task DeleteAsync(TabletFolderKind folder, string fileName, CancellationToken cancellationToken);
}
public interface IExternalKeys
{
    Task<int> ResolveAsync(int kind, Guid entityId, int? legacyId, CancellationToken cancellationToken);
    Task<Guid?> FindEntityAsync(int kind, int externalKey, CancellationToken cancellationToken);
}
```

Repositories (X1, `…Application/Common/`): `ITabletRunRepository`, `ITabletOutboundFileRepository`,
`ITabletTaskTransferRepository`, `ITabletEventRepository`, `ITabletInboundRepository`,
`ITabletAttachmentRepository`, `IKnownEmployeeNumbers` – je mit `AddAsync`, `Update`, den in 5.x
gebrauchten Suchen (`ListByStateAsync`, `FindByHashAsync`, `FindByTaskAsync`,
`FindByExternalOrderIdAsync`) und `CancellationToken` zuletzt. `ITabletStepLock.TryAcquireAsync(string name)`.

### 8.3 Signaturen X3 und X4 (Befehle und Abfragen des Moduls)

```csharp
// Outbound (X3)
public sealed record RunNightlyTransfer(DateOnly BusinessDate) : ICommand<Guid>;                    // Lauf-Id; 5.1
public sealed record TransferTaskNow(Guid TaskId) : ICommand<TaskTransferResultDto>;               // 5.2
public sealed record SendMasterData(int FileKind) : ICommand<Guid>;                                // 2, 3, 4; 5.3
public sealed record ProcessOutboundQueue : ICommand<int>;                                         // Nachholen 5.2, Abholung 5.4
public sealed record WithdrawOutboundFile(Guid FileId) : ICommand;
public sealed record ResendTask(Guid TaskId) : ICommand<TaskTransferResultDto>;                    // setzt 5 → 1, dann TransferTaskNow
public sealed record ConfirmWithdrawn(Guid TaskId) : ICommand;                                     // XR-41
public sealed record InitializeExternalKeys : ICommand<ExternalKeyCountersDto>;                    // XR-16
public sealed record CompareOutboundFiles(int FileKind) : ICommand<CompareReportDto>;              // V1 bis V3
public sealed record TaskTransferResultDto(bool Sent, string ExternalOrderId, string Message, string? Rule);

// Inbound (X4)
public sealed record ReceiveReturnFiles : ICommand<int>;                                           // 5.5 Schritte 1 bis 4
public sealed record BookReturnMessage(Guid MessageId) : ICommand<ReturnBookingDto>;               // 5.5 Schritte 5 bis 7
public sealed record RetryReturnMessage(Guid MessageId) : ICommand<ReturnBookingDto>;
public sealed record CompareInboundFiles : ICommand<CompareReportDto>;                             // V4
public sealed record GetTaskTabletReturn(Guid TaskId) : IQuery<TaskTabletReturnDto?>;
public sealed record GetTabletAttachment(Guid AttachmentId) : IQuery<TabletAttachmentDto>;
```

Regelnamen der Ablehnungen: `tablet.transfer.disabled`, `tablet.transfer.not_marked`,
`tablet.transfer.not_scheduled`, `tablet.transfer.no_leader`, `tablet.transfer.finished`,
`tablet.transfer.pending`, `tablet.transfer.foreign_writer`, `tablet.return.unknown_task`,
`tablet.return.foreign_company`, `tablet.return.unreadable`, `tablet.keys.vehicle_range`.

### 8.4 Signaturen X5

Routen (alle unter `/api/tablet`): `GET runs?from&to&kind&page`, `GET outbound-files?state&page`,
`GET return-messages?state&page`, `GET withdrawals`, `GET tasks/{taskId}/events`,
`POST master-data/{fileKind}`, `POST outbound-files/{id}/withdraw`, `POST tasks/{taskId}/resend`,
`POST tasks/{taskId}/withdrawn`, `POST return-messages/{id}/retry`, `POST keys/initialize`,
`POST compare/outbound/{fileKind}`, `POST compare/inbound`, `GET settings` (nur Schalter, Zeiten
und ob die Ordner erreichbar sind; keine Pfade für Benutzer ohne `tablet.transfer.admin`).
Disposition: `POST /api/disposition/board/tasks/{taskId}/tablet-transfer`,
`GET /api/disposition/board/tasks/{taskId}/tablet-log`.

```csharp
// …Disposition.Application/Common/Ports/MobileTransferLog.cs
public interface IMobileTransferLog
{
    bool IsAvailable { get; }
    Task<Result<IReadOnlyList<MobileTransferLogRow>>> ListAsync(Guid taskId, CancellationToken cancellationToken);
}
public sealed record MobileTransferLogRow(int RunNumber, string OrderNumber, DateTime OccurredAt, string Remarks, string Kind, string Error);
// …Disposition.Application/Board/TabletTransfer.cs
public sealed record TransferTaskToTablet(Guid TaskId) : ICommand<string>;      // Ergebnistext für die Tafel
public sealed record GetTaskTransferLog(Guid TaskId) : IQuery<IReadOnlyList<MobileTransferLogRow>>;
```

Oberfläche: Maske `TabletExportScreen` (Kopf mit den drei Knöpfen an ihrem Ort wie im Original,
darunter Reiter «Läufe», «Hindateien», «Rückmeldungen», «Zurückziehen», «Einführung»; Listen mit
`Table singleLine`, auf dem Server geblättert). In der Tafel erscheinen die beiden Knöpfe an der
vorgesehenen Stelle (`H/web/src/features/disposition/board/TaskDetailPanel.tsx:190`), «Transfer
manuell» nur bei Status > 0 und < 54.

Zeilen für gemeinsame Dateien (zur Zusammenführung): `services.AddTabletInfrastructure(configuration)`
und `AddTabletApi()` in `Program.cs`; in `AddHeliosIntegration` der Block «Tablet» mit
`services.Replace(ServiceDescriptor.Singleton(TabletConfiguration.Read(configuration)))`, den vier
Adaptern der Ports aus 6.1, `services.Replace(ServiceDescriptor.Scoped<IMobilePaperTransfer, MobilePaperTransferAdapter>())`
und `…<IMobileTransferLog, MobileTransferLogAdapter>()`; `MenuCatalog.cs`: Eintrag `ExportMaster`
«Export Stammdaten für Tablet» mit den Rechten aus 5.6.

---

## 9. Weggelassen und Abweichungen

### 9.1 Weggelassen, weil unnötig (Stil Register Abschnitt D)

| Bereich | Im Original | Grund |
|---|---|---|
| Tablet, Gebäudeliste | Datei `Buildinglist_…` und Knopf «Gebäude» | Tabelle leer, Datei immer `<DocumentElement />`, in XOR ohne Wirkung (`XM:151-153`) |
| Tablet, Importergebnis | Tabellen `xst_trtMOImportResult`, `xst_trtMOError`, Lesen eines Ergebnisordners | kein Aufrufer, Tabellen leer; XOR schreibt kein Ergebnis |
| Tablet, Zusatztabellen | `xst_trtMOExportOrderSup`, `…PositionSup` | leer; XOR schreibt die Elemente nicht |
| Tablet, WCF-Dienst | Endpunkt auf Port 8755 ohne Anmeldung zwischen Client und Dienst | die Oberfläche ruft die API von Helios; Rechte auf dem Server |
| Tablet, Dateiprotokolle | `XS_mobileObjectsService.log`, `…Export.log`, `XS_ServiceOrder.log` im Programmordner, mit Namen und Mailadressen | Protokoll in der Datenbank, ohne Inhalte |
| Tablet, Rohdaten | Kopie jeder Rückmeldung mit allen Texten in drei Tabellen, unbegrenzt | gespeichert wird, was gebraucht wird (Texte, Anhänge einmal); die Datei liegt im Archivordner |
| Tablet, Rapport-App und Push | zweiter Weg im Client | für diese Firma nicht verdrahtet (laut S22 1.8) |

### 9.2 Abweichungen und Berichtigungen (Stil Register Abschnitt A)

| Bereich | Original | Nachbau |
|---|---|---|
| Tablet, Versand | Status «in Portal» vor dem Schreiben; ein Fehler oder ein fehlender Teamleiter kann den ganzen Sammelversand verhindern; Zugangsdaten und Passwörter im Klartext in den Dateien; Sonderzeichen in Namen gelöscht (XF-01 bis XF-07) | eine Datei je Etappe, unteilbar geschrieben; Status erst danach; Fehler je Etappe sichtbar; Zugangsdaten leer; Listen vor den Aufträgen (XF-11) |
| Tablet, Rückmeldung | eine fehlerhafte Datei sperrt alle folgenden; zusammengesetztes SQL; stiller Verlust von Stunden bei unerwarteten Zahlen, Zeiten oder gelöschter Zuteilung; von Hand erfasste Zeilen werden gelöscht; Platzhalter statt fehlender Unterschrift (XF-08 bis XF-18) | jede Datei für sich, wiederholbar, mit Fehlerordner; nichts geht still verloren (Warnung in der Maske); von Hand Erfasstes bleibt; dieselbe Datei wird nie zweimal verbucht |
| Tablet, Löschung | gelöschte oder entsperrte Etappen bleiben unbemerkt auf dem Tablet | Liste «Auf dem Tablet zurückziehen» (XR-41) |
| Tablet, Betrieb | Dialog «Transferstatus» ohne je einen Fehlertext; Stammdaten-Knöpfe ohne Rückmeldung | Ereignisse je Etappe mit Grund; Maske mit Läufen, Dateien, Rückmeldungen und Wiederholung |
| Tablet, automatisch schliessen | SQL-Agent-Job um 23:00, fest für Firma 1 | Teil des Abendlaufs, je Mandant, Frist einstellbar |
| Tablet, Schlüssel | Datenbankschlüssel von Fahrzeug, Artikel und Zuteilung stehen in den Dateien | übernommene behalten ihren alten Schlüssel, neue erhalten einen aus einem eigenen Zähler darüber (4.4) |

---

## 10. Fragen an den Auftraggeber

### 10.1 Was nur er entscheiden oder liefern kann

1. **Produktiver Dienst.** Auf dem Rechner in der DMZ läuft der Windows-Dienst
   «XS.mobileObjectsService» (Port 8755), der die Dateien schreibt und liest; uns liegt nur eine
   Fassung von 2018 vor. Können wir den heutigen Programmordner und die Konfiguration **ohne
   Zugangsdaten** erhalten (dort stehen die Uhrzeit des Abendlaufs, der Takt des Abholens und die
   Ordner)? Ohne ihn klären wir die Feldbelegung über den Vergleich mit der Ablage; das dauert
   länger, hält den Bau aber nicht auf.
2. **Zugriff und Umstellung.** Wo liegen die Ordner «Dispo2XOR» und «XOR2Dispo» (XOR-Server)? Darf
   der Server von Helios dort lesen und schreiben, und unter welchem Dienstkonto? Wer hält am
   Stichtag den alten Dienst und den nächtlichen Job an?
3. **Unterschriebener Auftragsschein.** Heute entsteht nach dem Abschluss auf dem Tablet ein PDF
   («Auftragsschein», bei Material auch «Materialschein») mit Unterschrift, das zur Etappe abgelegt
   und per Mail verschickt wird. Wird diese Mail gebraucht, an wen geht sie, und soll Helios sie
   weiter verschicken? **Vorläufig:** Helios legt die von XOR gelieferten PDF und Unterschriften zur
   Etappe ab; ein eigenes PDF mit Mail folgt als Paket X6 nach der Antwort.
4. **Zurückziehen.** Wie wird heute ein Auftrag vom Tablet genommen, wenn die Etappe nach der
   Übertragung abgesagt oder gelöscht wird (von Hand im Büroprogramm von XOR)? Genügt eine Liste
   «Auf dem Tablet zurückziehen» in Helios? **Vorläufig:** ja.
5. **Status nach der Rückmeldung.** Heute bleibt eine Etappe nach der Rückmeldung vom Tablet
   «disponiert»; «rückgemeldet» (30) wird sie erst durch die Maske oder die Rechnung. Soll sie mit
   der Rückmeldung vom Tablet von selbst «rückgemeldet» werden? **Vorläufig:** wie heute, nein
   (einstellbar).
6. **Alte Rohdaten.** Die Rohdaten der früheren Rückmeldungen (rund 4,6 GB mit Unterschriften)
   werden nicht übernommen; Stunden und Mengen daraus sind übernommen. Einverstanden?
   **Vorläufig:** ja.
7. **Tagsüber.** Gehen frisch disponierte Etappen tagsüber nur mit «Transfer manuell» aufs Tablet,
   oder erwartet die Disposition, dass sie von selbst innert Minuten dort erscheinen?
   **Vorläufig:** abends alle markierten, tagsüber nur «Transfer manuell».

### 10.2 Was der Koordinator an der Ablage erheben kann (keine Frage an den Auftraggeber)

1. Wertformen der **Attribute** (Länge, Muster, leer/gefüllt – keine Inhalte) von `ORDER`,
   `ORDER_SUPPLEMENT`, `POSITION`, `USER`, `VEHICLE`; die bisherige Erhebung zeigt nur Elementtext.
   Besonders: `COMMISSION_ID`, `EXTERNALORDER_ID`, `MAIL`, `PICKUP_NOTES`, `SIGNATURE`,
   `ORDER_SUPPLEMENT` `ID` und `VALUE`, `POSITION` `ITEM_ID`, `DESCRIPTION2`, `FREE1`, `FREE2`,
   `NOTES`, `UNIT` je `POSTYPE_ID`; `USER` `USERGROUP_ID`, `COMMISSION_BASE`, `ENABLED`;
   `VEHICLE` `VEHICLESTATUS_ID`; `Artikelstamm` `Gruppe`, `Typ`, `Mengeneinheit` (Wertevorrat).
2. Form: erste Bytes, Deklaration, Zeilenenden, Reihenfolge der Attribute je Dateiart.
3. Zahl der `ORDER` je `Import_…`-Datei (immer 1?), Stellenzahl und Verlauf der beiden Zahlen im
   Dateinamen, Uhrzeiten der Dateien (Abendlauf; wie oft kommen die Listen; Verkehr tagsüber).
4. Rückdateien: Anteil der Dateien mit `POSITION` je `POSTYPE_ID`, Vorrat der `INFOTYPE_ID`, ob
   `SIGNER2` und `TIMESTAMP` vorkommen, Zahl mehrfach abgelegter `ORDER_ID`.
5. Wer füllt `Save` (Wert `ArchivePath` der XOR-Seite)? Höchste Protokoll-Nr. (`intMOlogID`) und
   höchste alte Schlüssel von Fahrzeug, Agenturfahrzeug, Artikel, Zuteilung (für XR-10, XR-16).

### 10.3 Offen geblieben

- Die produktive Fassung des schreibenden und lesenden Dienstes; damit die genaue Belegung der
  Attribute, die 2018 leer waren oder fehlten (`MAIL`, `SIGNATURE`, `COMMISSION_ID`,
  `EXTERNALORDER_ID`, `PICKUP_NOTES`, `ORDER_SUPPLEMENT`, `DESCRIPTION2`/`FREE1`/`FREE2`/`NOTES` der
  Positionen, `Gruppe`), der Filter der Mitarbeiterliste (1600 Zeilen) und die Uhrzeiten.
- Nicht gelesen: die Konfigurationsdateien unter `output/x/configs/` (enthalten Zugangsdaten;
  Angaben daraus nur laut S22), die Klassen des Webdienstes unter `…/XOR_XSDispo_Sync.WSSDK/`, die
  Schemaklassen der Rückrichtung unter `decompiled_x/…/Export/`, `usp_ORDE_GetOrderAddress`
  (nur die Spaltennamen), `usp_ORDE_LL_InitOrderTaskDeliveryNotePDF` (nur Fundstellen der
  Unterschrift).
- Hinweise an XOR über den Auftraggeber (nicht Teil des Baus): Tablet-Logins mit Passwort gleich
  Personalnummer; Mengenänderungen bestehender Materialzeilen kommen nicht auf dem Tablet an; der
  Bereich 315 wird fest in 303 gewandelt; neue Bereiche legt XOR als «Gebiet n» / «Filiale n» an.
