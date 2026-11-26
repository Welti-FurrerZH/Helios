# Entwurf Geschäftsmasken «Disposition», «Planung» und «Agentur Bestellung» (Bauplan)

Stand: 26.11.2026. Grundlage: `docs/geschaeft/_auftrag-entwurf.md`. Dieser Entwurf ist der
verbindliche Bauplan für das Modul `Helios.Modules.Disposition` (Schema `disposition`). Gebaut
wird danach in den Paketen aus Abschnitt 8, nach den Regeln von `docs/geschaeft/_auftrag-bau.md`.

**Vertrag.** Die Mechanik zwischen Modulen (Ports, Ersatz-Umsetzung, Adapter, Kurzangaben,
Schreibaufrufe) folgt `docs/geschaeft/geschaeftskern-vertrag.md` Abschnitte 1 bis 3 (kurz «V»);
die Regeln M-1 bis M-10, S-1 bis S-6 und K-1 bis K-6 gelten hier unverändert. Was die Etappe und
ihre Zuteilungen betrifft, gilt `docs/geschaeft/auftrag-entwurf.md` (kurz «AE») und der gebaute
Code des Auftrags; er geht diesem Entwurf vor.

**Grundentscheid.** Die Zuteilung gehört der Etappe und bleibt im Modul Auftrag. Das Modul
Disposition speichert keine Zuteilung, keinen Status und keine Zeit einer Etappe: Es liest über
Ports und schreibt ausschliesslich über die Befehle des Auftrags. Eigene Daten der Disposition
sind nur die Agentur-Bestellungen (3.2).

Kürzel der Fundstellen (alle Pfade unter `C:\Users\M Konrad\Desktop\Development\XS Analyzer\`):

| Kürzel | Pfad |
|---|---|
| `XS:` | `output/sys/XS_SYS_V250_Welti/contexts/Scheduling.resolved.xml` |
| `XPL:` | `output/sys/XS_SYS_V250_Welti/contexts/Planning.resolved.xml` |
| `XA:` | `output/sys/XS_SYS_V250_Welti/contexts/TmpResourceGroupSendOrder.resolved.xml` |
| `XD:` | `output/sys/XS_SYS_V250_Welti/contexts/Dispo.resolved.xml` (Hauptmenü) |
| `SM:` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsSchedulingManager.cs` |
| `PM:` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsPlanningManager.cs` |
| `RG:` | `decompiled/XS2.Controller/XS2/Controller/Forms/xsResourceGroupManager.cs` |
| `BL:` | `decompiled/XS2.App.BusinessLogicCS/XS2/App/BusinessLogicCS/clsOrder.cs` |
| `DL:` | `decompiled/XS2.App.ReportingCS/XS2/App/ReportingCS/dlgDispoSelectPrintlist.cs` |
| `SPL:` | `output/db/XS_ERP_V250_Welti/sql/procedures/usp_ORDE_Scheduling.sql` |
| `SPS:` | `output/db/XS_ERP_V250_Welti/sql/procedures/usp_ORDE_SaveScheduling.sql` |
| `P/`, `T/` | `output/db/XS_ERP_V250_Welti/sql/procedures/`, `…/tables/` |
| `A11`, `A12` | `output/analysis/framework/11-scheduling-board.md`, `12-planning-dashboard.md` (unbestätigte Analysen) |
| `H/` | `helios-erp-v2/` |
| `Reg.` | `H/docs/abweichungen-vom-original.md` |

Kennzeichnung: «Annahme» = nach den Grundsätzen entschieden, nicht belegt. «Vermutet» = aus dem
Code gelesen, nicht an Daten geprüft. «laut A11/A12» = aus der Analyse übernommen und nicht selbst
nachgelesen. Eine Fundstelle ohne Zusatz ist für diesen Entwurf gelesen.

Begriffe: «Etappe» = `OrderTask` (im Original «Auftragsausführung», in der Maske «Bestellung»).
«Zuteilung» = `OrderTaskAssignment`. «Ressource» = Mitarbeiter, Fahrzeug, Agenturmitarbeiter,
Agenturfahrzeug (`ResourceKind` 1 bis 4, AE 3.5). «Tafel» = die Maske «Disposition».

Inhalt: 1 Zweck · 2 Aufbau · 3 Datenmodell · 4 Regeln · 5 Abläufe · 6 Schnittstellen ·
7 Übernahme · 8 Baupakete · 9 Weggelassen und Abweichungen · 10 Fragen.

---

## 1. Zweck und Ablauf

1. Der Disponent öffnet «Disposition» (Menü Geschäft, `XD:163`), wählt Tag und Dispositionsbereich
   und lädt den Tag mit «Disponieren» (mit Besetzungsvorschlag) oder «Manuelles disponieren»
   (nur Ist-Stand); vorher ist die Tafel leer (`XS:14-56`, `XS:68-89`, `XS:126-148`).
2. Oben steht je Etappe des Tages eine Zeile mit einem Balken von Depot-Zeit «von» bis «bis», unten
   stehen die Ressourcen des Bereichs in Reitern mit ihren Einsätzen und Ausfällen, rechts die
   gewählte Etappe mit ihren Zuteilungen (`XS:564-661`).
3. Er zieht Ressourcen auf die Etappe, setzt je Zuteilung Funktion, Zeit, Teamleiter, Standort,
   Bemerkung und Mobilnummer und entscheidet je Etappe: gesperrt (disponiert, Status 25), «Tmp»
   (vorläufig, Status bleibt 15) oder frei (`XS:619-635`; `SM:1530-1567`).
4. Etappen ohne Uhrzeit stehen im Reiter «Überlappender Auftrag»; mit «Zeit festlegen und
   disponieren» erhalten sie Zeiten und wandern als vorläufig disponierte Zeile in die Tafel
   (`XS:569-591`; `SM:2510-2679`).
5. «Speichern» schreibt den ganzen Tag in einem Zug: Status, Sperre, Datum, Zeiten und Zuteilungen
   der gesperrten und vorläufigen Etappen, den Kopfstatus des Auftrags und den Status der
   Dienstleistungs-Positionen (`XS:90-99`; `SPS:398-790`).
6. Aus der Tafel entstehen die Drucklisten (Vorschlag, definitiv, je Mitarbeiter, je Tag,
   Wunschliste, Lade-/Abladeliste, Auftragsliste; `DL:45-97`, `BL:190-535`), die SMS an die
   Mitarbeiter und die Übertragung an das mobile Arbeitspapier (`SM:605-716`).
7. «Agentur Bestellung» (Menü Geschäft, `XD:184`) zeigt je Tag und Bereich die Agenturen, deren
   Ressourcen auf disponierten Etappen stehen, und verschickt je Agentur ein Bestell-PDF mit den
   gewählten Arbeitspapieren per Mail (`XA:77-125`; `BL:2754-2881`, `BL:3168-3338`).
8. «Planung» (Menü Geschäft, `XD:186`) ist eine reine Leseansicht über mehrere Tage: Etappen als
   Balken, Restmenge je Funktion in 15-Minuten-Schritten und eine Übersicht des Bedarfs je
   Tagesabschnitt (`XPL:44-66`, `XPL:256-274`; `PM:1302-1392`).
9. Nach dem Disponieren geht es weiter mit «Auftragsscheine drucken», «Auftragsdetail
   rückmelden» und der Rechnung; die Disposition ist der einzige Rückweg von «disponiert» auf
   «erfasst» (AE 5.6).
10. Im Nachbau bleibt alles am gleichen Ort; gespeichert wird je Etappe mit Versionsmarke statt als
    Tagesabzug, und die Tafel erhält zusätzlich eine Wochenansicht.

---

## 2. Aufbau der Masken

### 2.1 «Disposition» (Context `Scheduling`, Fenster 1248 × 900, `XS:207`)

| Bereich | Inhalt | Dahinter | Einstufung |
|---|---|---|---|
| Menü Datei | Speichern (Ctrl+S), Drucken (Ctrl+P), Beenden (`XS:454-460`) | Action `Save` → Methode `SaveScheduling` → `usp_ORDE_SaveScheduling`; Action `Print` → Methode `PrintDispo` (`XS:57-67`, `XS:90-99`, `XS:149-159`) | Kern |
| Menü Bearbeiten | «Disponieren» (Action `Refresh`); Rückgängig, Widerrufen, Ausschneiden, Kopieren, Einfügen, Löschen, Alle auswählen, Editor öffnen (`XS:461-475`) | nur «Disponieren» hat eine eigene Action; die übrigen sind allgemeine Actions ohne Behandlung im Manager (laut A11 3.6) | «Disponieren» Kern, Rest tot |
| Menü Ansicht | Allgemein, Übersicht, Legende, Überlappender Auftrag, Ausfälle/Temporär, Ressource Zeitanzeige, 15/30 Minuten, 1/3 Stunden (`XS:476-489`) | ohne `events`; verdrahtet nur der Planungs-Manager (laut A11 3.1) | tot in dieser Maske |
| Leiste `SchedulingStrip` (`XS:666-696`) | «Optionen» (Legende, Auftragsausführung, Zeit-Informationstips anzeigen; dreimal «Fenster»; Alle auswählen, Auswahl aufheben; Auftrag disponieren, Auftragsstatus zurücksetzen; Ausführungszeit ändern) · Datum mit «Zum Vorherigen»/«Zum Nächsten» · Bereich · «Disponieren» · «Manuelles disponieren» | Bereich: nur Bereiche mit Kennzeichen Dispositionsbereich (`XS:213`); für Nicht-Administratoren gesperrt, Vorgabe Bereich des Benutzers (`XS:54-55`) | Kern; «Fenster» siehe 9.1 |
| Links: «Legende» (`XS:506-556`) | Gruppen Auftrag, Status Mobiletransfer, Ressource, Ausfälle (Mitarbeiter), Ausfälle (Fahrzeug) | Farben und Kürzel stehen im Context; Texte der Ausfallarten aus den Typen 1024 und 1155 (`XS:18-33`) | Kern (ein-/ausblendbar) |
| Mitte oben: «Auftrag» (`XS:564`) | Raster: Zeilenkopf je Etappe, Spalten «Mobil transfer», «GS», Zeitspalte des Tages mit Balken | Tabelle `tblSchedulingOrder` aus `usp_ORDE_Scheduling`; Zeilenkopf: Auftrag-Etappe, Kunde mit Priorität, Ort, Dossier-Nr., Referenz-Nr., «Kopie von» (`SPL:280-345`) | Kern |
| Mitte unten: Reiter (`XS:566-569`) | «Mitarbeiter (fix)», «Fahrzeug (fix)», «Ressource (temp)»: je Ressource eine Zeile mit Spalte «Benachrichtigt» und Zeitspalte (Einsätze, Ausfälle); «Überlappender Auftrag»: Liste Bezeichnung, Datum (Von), Datum (Bis), Info, Text; Knopf «Zeit festlegen und disponieren» (`XS:570-591`) | `tblSchedulingResource`, `tblSchedulingResourceLeave`, `tblSchedulingOrderOverlap` | Kern |
| Rechts: «Auftragsausführung» (`XS:595-661`) | Kopftext; «Transfer manuell», «Transferstatus», «Anzeige Standort»; Raster Schloss / «Tmp» / «Bestellung» (`XS:619-622`); Raster Zuteilungen: Ressource, Funktion, Zeit (Start), Zeit (Ende), «TL», «SMS», Standort, Bemerkung, Mobil (`XS:626-635`); «SMS senden», «SMS alle senden», «Antworten», Hinweis «Mit SMS senden wird die Disposition gespeichert» (`XS:652-655`) | `tblSchedulingOrder`, `tblSchedulingOrderTaskResource`; Protokolle `xsp_MOBJ_GetLogAndError`, `usp_ORDE_GetOrderTaskResourceSMSRespons` (`XS:100-125`) | Kern; SMS und Transfer zurückgestellt (9.1, Frage 2) |
| Dialog «Zeit festlegen und disponieren» (`XS:247-280`) | Depot Zeit (Start/Ende), Kunde Zeit (Start/Ende); Vorgabe Depot 07:00–18:00 (`XS:51-52`); OK nur mit einer Zeit ungleich 00:00 (`XS:168-171`) | wirkt nur im Client (`SM:2510-2679`) | Kern |
| Dialog «Ausführungszeit» (`XS:295-328`) | dieselben vier Zeiten für die gewählte Etappe | `SM:2059-2191` | Kern |
| Dialoge «Transferstatus», «Antworten» | Protokoll des mobilen Arbeitspapiers; SMS-Antworten | `XS:100-125` | zurückgestellt |

Zeitachse: eine Spalte für den gewählten Tag, 0 bis 24 Uhr, Grundraster 15 Minuten (`XS:16`),
Zoomstufen 15 und 30 Minuten, 1, 3, 6 und 12 Stunden über Plus/Minus im Spaltenkopf, Vorgabe 30
Minuten (`XS:173-199`: `OrderGridUnit`, `EmployeeFixGridUnit` usw. = 30; Stufen laut A11 3.2).
Zeilenhöhe 19 Pixel (`SM:3343`).

### 2.2 Zeilen, Gruppierung und Reihenfolge der Tafel

| Was | Regel im Original | Fundstelle |
|---|---|---|
| Etappen der Tafel | nicht gelöscht, «In Disposition anzeigen», Dispositionsbereich = gewählter Bereich, Dossier aktiv, «Datum von» = Tag, Kundenzeit «von» ungleich 00:00. Mehrtägige Etappen erscheinen nur an ihrem ersten Tag | `SPL:280-345` |
| Etappen «Überlappender Auftrag» | dieselben Bedingungen, aber «Datum von» ≤ Tag, Kundenzeit «von» = 00:00 und Status < 25: alle älteren, nie disponierten Etappen ohne Zeit bleiben in der Liste | `SPL:415-436` |
| Reihenfolge der Etappen | Kundenpriorität, Auftragsnummer | laut A11 3.2 |
| Mitarbeiter (fix) | aktive Mitarbeiter der Art 1 des Bereichs, je einmal mit der Funktion ihrer höchsten Punktzahl; sortiert nach Reihenfolge der Funktion, Punkten absteigend, Name | `SPL:6640-6760` |
| Partnerbereich | danach eine Trennzeile «------- Bereich -------» und die Mitarbeiter bzw. Fahrzeuge des gekoppelten Bereichs. Die Kopplung ist fest eingetragen: Bereich 4 ↔ 58 | `SPL:6640-6760` |
| Fahrzeug (fix) | aktive Fahrzeuge des Bereichs, deren Funktion die Art 4 hat; sortiert nach Spezifikation, Reihenfolge der Funktion, Fahrzeugnummer; Bezeichnung «Nummer Beschreibung» | `SPL:6640-6760` |
| Ressource (temp) | Mitarbeiter der Art 2 («Mitarbeiter (tmp)») und der Art 3 («Partner») des Bereichs; Agenturmitarbeiter und Agenturfahrzeuge des Bereichs, deren Gültigkeitszeitraum den Tag enthält | `SPL:6795-6965`; Zuordnung zum Reiter laut A11 3.1 |
| Ausfälle | Absenzen der aktiven Mitarbeiter der Art 1 des Bereichs (und des Partnerbereichs) am Tag, mit Art, Zeit von/bis; Fahrzeuge entsprechend (Fahrzeugteil laut A11 2.2) | `SPL:6995-7120` |
| «Einsatz in Auftrag» | disponierte Zuteilungen einer Ressource auf Etappen, die nicht in der Tafel stehen (anderer Bereich, andere Sicht), erscheinen als Ausfall der Art 99 mit Text «Einsatz in Auftrag: Nr.-Etappe – Abladeadresse – Bezeichnung – Empfänger» | `SPL:6995-7120` |
| Standort | keine Gruppierung nach Standort; der Standort ist ein Feld je Etappe («Anzeige Standort») und je Zuteilung (Spalte «Standort»), Auswahl aus den Standorten des Bereichs | `XS:614-615`, `XS:633` |
| Funktion | keine Gruppierung; die Funktion bestimmt nur die Reihenfolge der Ressourcen und ist ein Feld je Zuteilung (Personen: Funktionen der Arten 1 und 2, Fahrzeuge: Art 4) | `XS:628`; Filter laut A11 3.6 |

### 2.3 Farben und Statusanzeige (Legende `XS:506-556`)

| Wert | Text | Wann |
|---|---|---|
| 1 | Tagesauftrag | Etappe offen und vollständig |
| 5 | Unvollständig | nicht gesperrt und `IsComplete` ≠ 1 (Fehlmengen oder nicht bewertet) |
| 24 | temp. disponiert | «Tmp» gesetzt (Status 24 nur im Client) |
| 25 | Disponiert | gesperrt |
| 2, 3, 4, 99 | Wochenauftrag, Monatsauftrag, Gelegenheit, Gesperrt | nie: die Prozedur liefert `intDateType` fest 1 (`SPL:280-345`; Farbwahl `SM:1903-1926`) |
| 101–106 | Mitarbeiter (fix), Fahrzeug, Mitarbeiter (tmp), Partner, Agenturmitarbeiter, Agenturfahrzeug | Hintergrund des Zeilenkopfs der Ressource (`SM:3347-3355`) |
| 200; 1001–1014, 1099; 2001–2004, 2099 | Ausfall; Ausfallarten Mitarbeiter mit Kürzel (FT, GB, HEI, MI, TF, UMZ, DAB, KO, FE, FEU, KR, BU, NBU, RES, DA); Fahrzeug (SE, UF, GA, FP, DA) | Balken mit Kürzel in der Ressourcenzeile; 1099/2099 = «Einsatz in Auftrag» |
| 5001, 5005, 5009, 5010, 5050, 5054 | Transfer, in Portal, automatisch geschlossen, Abgelehnt, wird ausgeführt, Abgeschlossen | Zelle «Mobil transfer» nach `intStatusTransfer` |

Die genauen Farbwerte stehen als `style` an den Legendeneinträgen und werden beim Bau von dort
in die Farbtafel der Oberfläche übernommen (Paket D3). SMS-Spalte je Zuteilung: 1 hellblau,
2 gelbgrün, 3 grün, 4 dunkelblau, 5 rot (laut A11 3.3). Die Spalte «GS» (Gelegenheitsschein) ist
rosa, wenn gesetzt (`SM:845-869`). Liegen unter dem Mauszeiger mehrere Balken, zeigt der Hinweis
ein Warnzeichen mit dem Titel «Überschneidung» (laut A11 3.4).

### 2.4 «Planung» (Context `Planning`, `XPL:82`)

| Bereich | Inhalt | Dahinter |
|---|---|---|
| Leiste (`XPL:231-254`) | «Ansicht», Datum von – bis, Bereich/Sparte (Sparte unsichtbar, `XPL:234`), Auftragsstatus, «Aktualisieren» | `usp_ORDE_Planning` mit Datum von/bis, Status (beide Grenzen aus demselben Feld), Bereich, Sparte (`XPL:55-61`); der Spartenfilter ist in der Prozedur auskommentiert, ohne Status gilt 15 bis 50 (`P/usp_ORDE_Planning.sql:58-104`, `:160-216`) |
| Reiter «Allgemein» (`XPL:257-270`) | oben «Überlappender Auftrag» (Etappen ohne Zeit) und «Ausfälle/Temporär»; Mitte «Auftrag»: Zeile je Etappe, Spalte je Tag, Balken der Depot-Zeit; unten «Ressource»: Zeile je Funktion mit verfügbarer Menge, je Tag ein Farbband der Restmenge | Raster im Manager programmiert (laut A12 2.1); Rechnung `PM:1302-1392` |
| Reiter «weitere Angaben» (`XPL:272-274`) | «Ressourcen-Übersicht»: Zeile je Tag, Spalten Personen, 17 fest eingetragene Funktionen, Fahrzeuge, je mit vier Tagesabschnitten Nacht, Morgen, Nachmittag, Abend | Spalten aus der Legende (`XPL:207-225`), Abschnitte `XPL:100-113` |
| Legende (`XPL:188-229`) | Auftrag (Tagesauftrag, Disponiert), Ressource (> 10, > 5, > 0, = 0, < 0, < 5, < 10), Übersicht | zugleich Schwellwerte der Einfärbung |
| Drucken | Dialog Datum, Liste «Auftragsliste Alle» (`usp_ORDE_LL_SchedulingOrderList`) | `XPL:37-43`; laut A12 2.2 |

Die Maske ist nur lesend (keine Action `Save`, `XPL:3-67`). Doppelklick auf einen Zeilenkopf öffnet
den Auftrag (laut A12 2.5). Nach dem Öffnen ist sie leer, bis «Aktualisieren» gedrückt wird
(`XPL:4-36`). Bereich: für alle änderbar (`XPL:25`: beide Zweige der Bedingung liefern «nicht
gesperrt»).

### 2.5 «Agentur Bestellung» (Context `TmpResourceGroupSendOrder`)

| Bereich | Inhalt | Dahinter |
|---|---|---|
| Kopf (`XA:232`) | Datum, Bereich (nur Dispositionsbereiche, für Nicht-Administratoren gesperrt, `XA:35-36`, `XA:147`), «Suchen» | `usp_ORDE_GetTempResourceGroupPerDay` (`XA:77-89`) |
| Links: Liste (`XA:243-247`) | Kästchen, Agentur, Versandzeit, Status (1 hellblau, 54 grün, 9 orange; `RG:133-160`) | Agenturen mit Ressourcen auf Etappen des Tages im Status 25 bis 29, dazu gespeicherte Bestellungen (`P/usp_ORDE_GetTempResourceGroupPerDay.sql:54-126`) |
| Rechts oben (`XA:278-284`) | «Bemerkungen» (formatierter Text der Bestellung), «E-Mail senden», «Speichern», «PDF anzeigen», Versandvermerk | `XA:43-52`, `XA:90-125` |
| Rechts Mitte: «Ressourcen» (`XA:296`) | Mitarbeiter Nr., Name, Zeit, Dossier, Auftrag, Dauer, Bemerkung | `P/usp_ORDE_GetTempResourceForTempGroup.sql:59-88` |
| Rechts unten: «Arbeitspapiere» (`XA:307`) | Auftrag (Nr.-A-Etappe), Kästchen «mitsenden» | `tblOrderTaskResourceGroupDocument`; fehlende Zeilen entstehen beim Laden (`…ForTempGroup.sql:98-146`) |

Tot in dieser Maske: «Neu» und «Löschen» (Actions `AddNew` und `DeleteRows` arbeiten mit `tblRole`
und `dgrRole`, die es im Datenbestand der Maske nicht gibt, `XA:4-21`, `XA:180`), die Bedingung
`Container.Enabled` (`XA:134-138`, bezieht sich auf `grdRole` und `bndRole`) und das Löschen einer Zeile in
«Ressourcen» (löst `Save` aus, die Prozedur verarbeitet die Tabelle nicht; vermutet, `XA:296`,
`P/usp_ORDE_SaveResourceGroup.sql:19-25`).

### 2.6 Was für diese Firma tot oder ungenutzt ist

| Was | Befund | Fundstelle |
|---|---|---|
| `xsPlanningExtManager` | kein Context verwendet `PlanningManagerExt`; «Planung» nutzt `PlanningManager` | Suche über alle `*.resolved.xml`; `XPL:100` |
| Gantt-Tafel `xsSchedulingExt`, Transport-Tafel `xsSchedulingTransportExt` mit Karte | in keinem Context eingetragen (nur `SchedulingManager`, `XS:417`); ihre Speicherprozedur fehlt in der Datenbank | Suche über alle `*.resolved.xml`; laut A11 1 |
| Push-Benachrichtigung | nur bei gesetztem Hub-Namen; im Context fehlen die Aufgaben dazu | laut A11 7 |
| `usp_ORDE_Scheduling_NEW`, `_OrigWF`, `_TransLog`, `usp_ORDE_ResetScheduling` | in keinem Context und nicht im Client verwendet | laut A11 «Kann wegfallen» |
| Abwesenheits-Sperre beim Fallenlassen | sucht Balken mit dem Kennzeichen «Cancellation»; Ausfälle tragen ein leeres Kennzeichen: die Sperre greift nie | `SM:2037`, `SM:1992` |
| Spalte «Σ p.M.» (Stunden im Monat) | wird je Ressource gerechnet (`udf_EMPL_HoursWorkedPerMonth`), aber nicht angezeigt | `SPL:6640-6760`; laut A11 3.2 |
| Verarbeitung der Tabelle «Überlappender Auftrag» beim Speichern | eingelesen, Verarbeitung auskommentiert | `SPS:684-790` (Ende); laut A11 3.8 |
| Legendeneinträge 2, 3, 4, 99 (Tafel) und Wochen-, Monatsauftrag, Offerte (Planung) | nie erreicht, siehe 2.3 | `SM:1903-1926`; laut A12 2.4 |
| Rohdaten-Protokoll jedes Ladens und Speicherns (`xst_trtScheduling` usw.) | reines Fehlersuch-Werkzeug | `SPL:1-33` (Kopf: «schreibt»); laut A11 3.5 |

---

## 3. Datenmodell für den Nachbau

### 3.1 Was wo liegt

| Daten | Modul | Begründung |
|---|---|---|
| Etappe: Datum, Zeiten, Status, Sperre, «Tmp», Standort der Disposition, Übertragungsstatus, Gelegenheitsschein | Auftrag (`OrderTask`, gebaut) | Felder von `tblOrderTask`; die Auftragsmaske ändert dieselben Felder (AE 3.3) |
| Zuteilung mit Funktion, Zeit, Leiter, Wunsch, SMS-Status, Bemerkung, Mobil, Standort | Auftrag (`OrderTaskAssignment`, gebaut) | gehört der Etappe (AE 3.5) |
| Mitarbeiter, Fahrzeuge, Agenturen, Agentur-Ressourcen mit Zeiträumen, Funktionen, Absenzen | Mitarbeiter (`StaffMember`, `Vehicle`, `Agency`, `AgencyEmployee`, `AgencyVehicle`, `ResourceFunction`, `StaffLeave`, `VehicleLeave`; gebaut) | Stammdaten; die Tafel erfasst im Original keine Absenz |
| Tafel und Planung | Disposition, **ohne eigene Tabellen**: Lesemodell aus Ports, zur Laufzeit gebildet | es gibt im Original keine Tabelle der Tafel; alles wird je Aufruf berechnet |
| Agentur-Bestellung mit Arbeitspapieren | Disposition (`AgencyOrder`, 3.2) | `tblOrderTaskResourceGroup*`; AE 6.3 schliesst sie vom Auftrag aus |
| Tagesnotizen, Sperrtage | **nicht gebaut** | im Original gibt es weder Tabelle noch Feld dafür (Suche über `T/` und `XS:`) |
| Gespeicherte Filter und Ansichtseinstellungen | Browser des Benutzers (`localStorage`, Schlüssel `helios.disposition.<Maske>.<Benutzer>`), keine Tabelle | Original: 26 Parameter des Contexts (`XS:173-199`); ob und wo sie je Benutzer gespeichert werden, ist nicht belegt (laut A11 offen). Annahme; eine Tabelle lässt sich nachrüsten |
| Kopplung von Partnerbereichen | Einstellung `Helios:Disposition:PartnerDepartments` (Liste von Paaren der Bereichsnummern), keine Tabelle | Original: fest 4 ↔ 58 (`SPL:6640-6760`); Annahme, Frage 5 |
| SMS-Protokoll, Protokoll des mobilen Arbeitspapiers | zurückgestellt (Frage 2) | fremde Dienste, die nicht vorliegen |

### 3.2 `AgencyOrder` (Aggregat, Tabelle `disposition.agency_orders`)

| Feld | Typ | Pflicht | Herkunft (`tblOrderTaskResourceGroup`, `T/tblOrderTaskResourceGroup.sql`) |
|---|---|---|---|
| `Id` | `AgencyOrderId` (Guid) | ja | neu |
| `AgencyId` | `Guid` | ja | `intTempResourceGroupID` → Agentur im Modul Mitarbeiter |
| `Date` | `DateOnly` | ja | `dtmDateFrom` |
| `DepartmentId` | `Guid` | ja | `intCompDepID` (Dispositionsbereich) |
| `Status` | `int`: 1 bereit, 54 gesendet, 9 Fehler | ja | `intStatus`; Bedeutung `P/usp_ORDE_GetTempResourceGroupPerDay.sql:113` |
| `SentAt`, `SentByUserId` | `DateTimeOffset?`, `Guid?` | nein | aus `strDateSend` («Versendet am …») und `intUpdatedBy` |
| `SendNote` | `string` | nein | `strDateSend` im Wortlaut (Vermerk oder Fehlertext, `BL:2101-2124`) |
| `Remarks` | formatierter Text | nein | `strRemarks` (als RTF gebunden, `XA:278`) |
| `LegacyId` | `int?` | nein | `intOrderTaskResourceGroupID` |
| `Version` | `uint` | ja | Versionsmarke |

Unterzeilen **`AgencyOrderPaper`** (`disposition.agency_order_papers`,
`T/tblOrderTaskResourceGroupDocument.sql`): `AgencyOrderId`, `OrderId` (Guid), `TaskId` (Guid),
`Label` (`strOrderNo`, «Nr.-A-Etappe»), `IsIncluded` (`IsChecked`), `LegacyId`.

Eindeutig: je `(TenantId, AgencyId, Date, DepartmentId)` höchstens eine nicht gelöschte Bestellung
(eindeutiger Teilindex). Das Original prüft nur Agentur und Tag, ohne Bereich und ohne Rücksicht
auf gelöschte Zeilen (F-07). Je Bestellung höchstens ein Papier je `TaskId`. Index
`(Date, DepartmentId)` für die Liste.

Statusmodell: 1 → 54 (Versand gelungen) oder 9 (Versand gescheitert); 9 → 54 beim nächsten
gelungenen Versand; 54 → 54 bei erneutem Versand (neuer Vermerk). Kein Rückweg auf 1.
Nummernvergabe: keine (die Bestellung hat keine Nummer; Dateiname des PDF siehe R-41).

### 3.3 Lesemodell der Tafel (keine Tabelle; Datensätze in `…Disposition.Application/Board/BoardDtos.cs`)

```csharp
public sealed record BoardDto(DateOnly From, int Days, Guid DepartmentId, IReadOnlyList<Guid> PartnerDepartmentIds,
    IReadOnlyList<BoardTaskDto> Tasks, IReadOnlyList<BoardTaskDto> UntimedTasks, bool UntimedTruncated,
    IReadOnlyList<BoardResourceDto> Resources, IReadOnlyList<BoardAbsenceDto> Absences,
    IReadOnlyList<BoardOutsideJobDto> OutsideJobs, IReadOnlyList<BoardFunctionDto> Functions);

public sealed record BoardTaskDto
{
    Guid TaskId; uint Version; Guid OrderId; int OrderNumber; int TaskNumber; string Name; string OrderTitle;
    Guid? CustomerId; string CustomerName; int CustomerPriority; string CustomerCity; string RecipientName;   // Zeilenkopf, 2.1
    Guid? DossierId; long? DossierNumber; string CustomerReference; string CopiedFromLabel;
    DateOnly DateFrom; DateOnly? DateTo; TimeOnly? DepotTimeFrom; TimeOnly? DepotTimeTo; TimeOnly? CustomerTimeFrom; TimeOnly? CustomerTimeTo;
    int Status; int OrderStatus; BoardTaskState State /* Open, Temporary, Scheduled, Beyond */; bool IsLocked; bool IsTemporarilyScheduled;
    bool IsOption; bool IsOpportunitySlip; int TransferStatus; Guid? DispoLocationId;
    BoardCompleteness Completeness /* Complete, Incomplete, NotRated */;
    IReadOnlyList<BoardDemandDto> Demand;          // Funktion, Art (1 Person, 2 Fahrzeug), Bewilligung, Menge, zugeteilt, fehlt
    IReadOnlyList<BoardAssignmentDto> Assignments; // 3.4
    IReadOnlyList<BoardAddressDto> Addresses;      // Lade- und Abladeadressen (Art, Firma, Name, PLZ, Ort, Strasse, Stockwerk)
    string DispoRemarks; string Volume; string HeavyItems; string AuxiliaryMaterial; string Assembly; string Packing; string Instructions; string DateTimeText;
    bool CanEdit;                                  // nicht gesperrt durch Status ≥ 30 (R-12)
}
public sealed record BoardAssignmentDto(Guid? AssignmentId, int ResourceKind, Guid ResourceId, string ResourceName, Guid? FunctionId,
    TimeOnly? TimeFrom, TimeOnly? TimeTo, bool IsLeader, bool IsWish, bool IsScheduled, bool IsNotified, int SmsStatus,
    string SmsRemarks, string Mobile, Guid? LocationId, Guid? AgencyOrderId, bool IsProtected);
public sealed record BoardResourceDto(int ResourceKind, Guid ResourceId, string Name, int Group /* 101–106, 2.3 */,
    Guid? DepartmentId, bool IsPartnerDepartment, Guid? MainFunctionId, int Points, int SortOrder, string Mobile, bool IsNotified);
public sealed record BoardAbsenceDto(int ResourceKind, Guid ResourceId, DateOnly Date, TimeOnly? TimeFrom, TimeOnly? TimeTo, int? LeaveType /* nur wer ihn sehen darf, R-31 */);
public sealed record BoardOutsideJobDto(int ResourceKind, Guid ResourceId, Guid TaskId, DateOnly DateFrom, DateOnly DateTo,
    TimeOnly? TimeFrom, TimeOnly? TimeTo, bool IsWish, string Label);   // «Einsatz in Auftrag», auch Wünsche (R-23)
public sealed record BoardFunctionDto(Guid Id, string Name, int Kind, bool IsForVehicles, bool IsActive);
```

Pseudo-Schlüssel des Originals entfallen: Trennzeilen (`9999` + Bereich) werden zu einer Gruppe
(`IsPartnerDepartment`), Agentur-Ressourcen (`+ 100000`) zu `ResourceKind` 3 und 4, Fehlmengen
(«n fehlt», `intResourceID > 99999800`) zu `BoardDemandDto.Missing`, Vorschlags-Ids (ab 777777770)
zu `AssignmentId = null`.

### 3.4 Statusmodell der Etappe in der Tafel

Geführt wird es im Auftrag (AE 3.9, `OrderStatusRules`); die Tafel bildet daraus vier Zustände:

| Zustand | Bedingung | Anzeige | Übergänge in der Tafel |
|---|---|---|---|
| `Open` | Status 15 bis 24, nicht gesperrt, nicht «Tmp» | «Tagesauftrag» bzw. «Unvollständig» | → `Temporary` («Tmp», Zeit festlegen, Zeit oder Tag ändern), → `Scheduled` (Schloss) |
| `Temporary` | nicht gesperrt, «Tmp» gesetzt | «temp. disponiert» | → `Open` («Tmp» aus), → `Scheduled` (Schloss) |
| `Scheduled` | gesperrt, Status 25 bis 29 | «Disponiert» | → `Open` (Schloss aus; Status 15), → `Temporary` |
| `Beyond` | Status ≥ 30 (rückgemeldet, verrechnet) | «Disponiert», nicht änderbar | keine (Reg. A-084) |

### 3.5 Verweise über Modulgrenzen (nur Ids)

`AgencyOrder.AgencyId`, `.DepartmentId`, `.SentByUserId`; `AgencyOrderPaper.OrderId`, `.TaskId`.
Im Lesemodell stehen Namen (Kunde, Ressource, Dossier-Nr.): Sie sind Teil der eigenen API-Antwort
und werden je Antwort einmal gebündelt über Ports geholt (V K-2), nie gespeichert.

---

## 4. Regeln und Rechnungen

### 4.1 Auswahl und Anzeige

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-01 | Tafel-Etappen: «In Disposition anzeigen», Dispositionsbereich = Bereich, Dossier aktiv, Zeitraum der Etappe schneidet den Tag (Nachbau; Original: nur «Datum von» = Tag, F-03), mit Zeit | `SPL:280-345` |
| R-02 | «mit Zeit» = Depot-Zeit oder Kundenzeit «von» vorhanden. Original: Kundenzeit ungleich 00:00; der Balken zeigt aber die Depot-Zeit. Nachbau: Balken = Depot-Zeit, ohne Depot-Zeit die Kundenzeit | `SPL:280-345`; laut A11 3.2; Annahme |
| R-03 | Liste ohne Zeit: dieselben Bedingungen, «Datum von» ≤ Tag, ohne Zeit, Status < 25; älteste zuerst, höchstens 500 Zeilen mit Hinweis | `SPL:415-436`; Grenze neu |
| R-04 | Reihenfolge der Etappen: Kundenpriorität (0 zuletzt, Annahme), Auftragsnummer, Etappennummer | laut A11 3.2 |
| R-05 | Ressourcen und ihre Reihenfolge nach 2.2. Mitarbeiter ohne Funktion der Art 1 fehlen im Original (innerer Verbund); im Nachbau stehen sie am Ende ihrer Gruppe | `SPL:6640-6760`; Annahme |
| R-06 | Farbe der Etappe: gesperrt → 25; sonst `Completeness` ≠ `Complete` → 5; sonst «Tmp» → 24; sonst 1 | `SM:1903-1926` |
| R-07 | Vollständigkeit: `Complete`, wenn für jede Bedarfszeile mindestens so viele Zuteilungen mit dieser Funktion bestehen wie verlangt; `NotRated` ohne Bedarf. Original: `IsComplete` = 1 bei Status > 24, 2 bei Fehlmengen im Vorschlag, sonst 0; ohne Bewertung also «Unvollständig» | `SPL:280-345`; laut A11 2.3 |
| R-08 | Bedarf einer Etappe = (a) Positionen der Artikelgruppen-Art 2 (Dienstleistung): Funktion des Mitarbeiters und Fahrzeugtyp des Artikels, je mit der Menge der Position; dazu (b) die Bedarfszeilen der Etappe (Funktion, Bewilligung, Menge) | `SPL:440-545` |
| R-09 | Bereich: wer nicht Administrator ist, sieht nur seinen Bereich (Vorgabe: Bereich des Benutzers); Auswahl nur Dispositionsbereiche. In «Planung» wählen alle frei | `XS:54-55`, `XS:213`; `XPL:25` |

### 4.2 Zuteilen und Sperren

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-10 | Fallenlassen auf eine gesperrte Etappe: abgelehnt, «… – Eintrag ist gesperrt!»; auf Status 25: «… – Eintrag ist disponiert!» | `SM:2003-2021`; `XS:419-420` |
| R-11 | Neue Zuteilung: Datum der Etappe, Zeit = Depot-Zeit der Etappe, Art aus dem Raster (Fahrzeug bei Fahrzeug und Agenturfahrzeug, sonst Person); SMS-Status 1 bei Personen; schon zugeteilte Ressourcen werden übersprungen; Trennzeilen brechen ab | `SM:3697-3784` |
| R-12 | Etappe ab Status 30: keine Änderung in der Tafel. Original: Zurücksetzen senkt auch solche Etappen (F-01) | Reg. A-084; `SPS:398-420` |
| R-13 | Funktion ist Pflicht. Original: Zuteilungen ohne Funktion werden beim Speichern stillschweigend verworfen; neue Zuteilungen erhalten 0. Nachbau: Vorschlag = Hauptfunktion der Ressource (Fahrzeug: Fahrzeugtyp), Speichern ohne Funktion wird mit Meldung abgelehnt | `SPS:602-610`; `SM:3741-3752` |
| R-14 | Höchstens ein Teamleiter je Etappe, nur Personen | `XS:626` (`multicheck="false"`) |
| R-15 | Zeit der Zuteilung: «Start» vor «Ende», im 15-Minuten-Raster, gespeichert als Depot- und Kundenzeit zugleich | `XS:201-205`; `SPS:684-790` |
| R-16 | Ändert die Zeit der Etappe, folgen Zuteilungen, die bisher genau die Zeit der Etappe trugen; abweichende behalten ihre Zeit. Original: überschreibt Beginn und Ende einzeln, sobald sie abweichen (F-05) | `SM:2059-2191` |
| R-17 | Zeit festlegen (Liste ohne Zeit) und jede Zeit- oder Tagesänderung an einer offenen Etappe setzen «Tmp» | `SM:2600-2640` (Vorgabe `IsTemporaryScheduled` = 1); Ausdehnung auf «Zeit ändern»: Annahme (im Original geht die Änderung an einer offenen Etappe beim Speichern verloren, `SPS:421-472`) |
| R-18 | Gespeichert werden Zuteilungen nur an gesperrten oder vorläufigen Etappen; an offenen bleiben nur Wünsche. Die Tafel meldet das vor dem Speichern (Original: still verworfen) | `SPS:602-682`; laut A11 3.8 |
| R-19 | Sperren verlangt: mindestens eine Zuteilung, jede mit Funktion, eine Depot-Zeit. Original: keine Prüfung in der Tafel | Annahme, wie AE 5.6 |
| R-20 | SMS-Kennzeichen umschalten nur bis SMS-Status 1; Übertragung markieren nur bis Übertragungsstatus < 54 | `SM:722-740`, `SM:815-843` |

### 4.3 Belegung, Konflikte, Arbeitszeit

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-21 | Belegt ist eine Ressource an jedem Tag einer Zuteilung im Zeitfenster der Zuteilung; ohne Zeit den ganzen Tag; Fenster, die sich nur berühren, schneiden sich nicht. Die Funktion dafür ist gebaut: `AssignmentOccupancy.Overlaps` | `H/src/Modules/Helios.Modules.Order/Helios.Modules.Order.Application/Assignments/OrderAssignmentSupport.cs`; Reg. A-084 |
| R-22 | Konflikte einer geplanten Zuteilung (reine Funktion `BoardConflicts.Check`): (a) ganztägige Absenz am Tag, (b) Absenz, deren Zeit das Fenster schneidet, (c) andere Zuteilung derselben Ressource, die Tag und Fenster schneidet, (d) Agentur-Ressource ausserhalb ihres Gültigkeitszeitraums, (e) Ressource nicht aktiv | Original: keine Prüfung; Ausfälle und Überschneidungen sind nur sichtbar (`SM:2037`, `SM:1992`; laut A11 3.7) |
| R-23 | Als «andere Zuteilung» zählen disponierte und Wünsche (wie `usp_EMPL_GetEmployeeAvailable`, AE 5.5). Die Tafel des Originals zeigt als «Einsatz in Auftrag» nur disponierte (`SPL:6995-7120`); der Nachbau zeigt Wünsche schraffiert | AE 5.5; Annahme |
| R-24 | Wirkung der Konflikte: (a) bis (d) warnen und verlangen eine Bestätigung je Speichern («trotzdem zuteilen»); (e) wird abgelehnt (der Auftrag prüft es selbst). Umstellbar über `Helios:Disposition:ConflictPolicy` = `Warn` (Vorgabe) oder `Block` | Frage 3 |
| R-25 | Dieselbe Ressource zweimal in derselben Etappe wird abgelehnt | Reg. A-084; `SM:3707-3728` |
| R-26 | Arbeitszeiten: Das Original kennt keine Sollzeit, Ruhezeit oder Höchstarbeitszeit, nur die Vorgabe 07:00–18:00 im Dialog. Der Nachbau prüft keine Arbeitszeit | `XS:51-52`; laut A11 3.7 |
| R-27 | Fahrzeuge: verfügbar sind aktive Fahrzeuge des Bereichs mit einem Fahrzeugtyp (Funktion der Art 4); Ausfälle aus den Fahrzeug-Absenzen (Typ 1155), Belegung wie R-21. Anhänger und Fahrer eines Fahrzeugs werden nicht automatisch mit zugeteilt | `SPL:6640-6760`; `SM:3697-3784` (keine Mitnahme) |
| R-28 | Bewilligungen (Typ 1047) und Punkte prüft nur der Vorschlag der Prozedur; von Hand lässt sich jede Ressource mit jeder Funktion ihrer Art verbinden. Der Nachbau zeigt fehlende Bewilligungen als Hinweis in der Bedarfszeile | laut A11 3.7 |

### 4.4 Rechnungen der Planung (reine Funktionen, Paket D1)

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-30 | Restmenge je Funktion, Tag und Schritt (15 Minuten): `Rest = Verfügbar − Σ Bedarf der Etappen, die den Schritt überdecken − Σ Abzüge` (Abzüge: Absenzen und disponierte Einsätze positiv, Agentur-Ressourcen negativ). Eine Etappe überdeckt den Schritt, wenn Datum von ≤ Tag ≤ Datum bis, Zeit von ≤ Schrittbeginn und (Zeit bis > Schrittbeginn oder Zeit bis leer) | `PM:1302-1356`; Quellen der Mengen laut A12 2.2 |
| R-31 | Absenzart: nur wer sie sehen darf (heute: Administrator, Reg. C-032), erhält `LeaveType`; alle anderen sehen «Ausfall» ohne Art. Das betrifft Tafel, Planung und Listen | `H/…/Employees/StaffMemberQueries.cs` (`ListStaffLeavesInRange`); Frage 1 |
| R-32 | Farbband: Rest ≥ 11 grün, 6 bis 10, 1 bis 5, 0 bis < 1 gelb, −1 bis −5, −6 bis −10, ≤ −11 rot (sieben Stufen). Nachbau mit lückenlosen Grenzen: ≥ 11, ≥ 6, ≥ 1, ≥ 0, ≥ −5, ≥ −10, sonst (F-09) | `XPL:200-206`; `PM:1357-1385` |
| R-33 | Ressourcen-Übersicht: je Tag und Tagesabschnitt (Nacht 00–06, Morgen 06–12, Nachmittag 12–18, Abend 18–24) die Summe des Bedarfs aller Etappen, deren Zeit den Abschnitt schneidet; Spalten Personen, Fahrzeuge und je Funktion. Es ist ein summierter Bedarf, keine Spitzenlast | laut A12 2.4; `XPL:100-113` |
| R-34 | Etappen der Planung: Dispositionsbereich **oder** Bereich des Auftrags = gewählter Bereich, «Datum von» im Zeitraum, Kopfstatus im gewählten Bereich (ohne Wahl 15 bis 50), «In Disposition anzeigen», Dossier aktiv | `P/usp_ORDE_Planning.sql:160-216` |
| R-35 | Startraster nach Anzahl Tage: 1 Tag 15 Minuten, 2 Tage 30 Minuten, 3 bis 4 Tage 1 Stunde, ab 5 Tagen 3 Stunden; Zeitraum höchstens 92 Tage (Grenze des Auftrags) | laut A12 2.3; `OrderSchedulingRules.MaxSchedulableRangeDays` |

### 4.5 Agentur Bestellung

| Nr. | Regel | Fundstelle |
|---|---|---|
| R-40 | Zeilen der Liste: je Agentur, deren Ressourcen (Arten 3 und 4) auf Etappen des Bereichs mit «Datum von» = Tag und Status 25 bis 29 stehen; dazu jede gespeicherte Bestellung des Tages und Bereichs. Ohne gespeicherte Bestellung: Status 1, Vermerk «noch nicht gesendet» | `P/usp_ORDE_GetTempResourceGroupPerDay.sql:54-126` |
| R-41 | Bestell-PDF: Kopf mit Bereich, Sachbearbeiter (Name, Telefon, Mail des Benutzers), Anschrift der Agentur; je Etappe Auftrag, Dossier, Adressen, Agenturmitarbeiter mit Zeit und Standort, Agenturfahrzeuge. Dateiname `Agenturbestellung-<Agentur>-<Datum>.pdf` | `P/usp_ORDE_LL_InitTempResourceGroupPerDay.sql:43-263` (auszugsweise gelesen); `BL:2754-2881` (Dateiname `BL:2833`) |
| R-42 | Mail: an die Mail-Adresse der Agentur, Betreff «Agenturbestellung <Firma> vom <Datum>», Text = Mail-Text der Agentur mit Platzhalter `[[Sachbearbeiter]]`, Wichtigkeit hoch; Anhänge: Bestell-PDF, dazu je angekreuztem Arbeitspapier Auftragsschein und Lieferschein der Etappe. Absender: Mail des Benutzers oder die Absenderadresse des Systems | `BL:3168-3338`, `BL:2865-2867` |
| R-43 | Nach dem Versand: Status 54 und Vermerk «Versendet am TT.MM.JJJJ HH:MM»; bei Fehler Status 9 und «Fehler:» mit Meldung | `BL:2101-2124` |
| R-44 | Senden verlangt: Agentur mit Empfänger (`CanReceiveOrders`), mindestens eine Agentur-Ressource auf einer Etappe nach R-40 | Annahme (Original: Laufzeitfehler ohne Zeile, `BL:2833`) |
| R-45 | «Versandzeit» der Agentur wird nur angezeigt; einen zeitgesteuerten Versand gibt es in den gelesenen Quellen nicht (der Parameter `IsSeries` ist beim einzigen Aufruf 0) | `XA:246`; `BL:2867`; Suche nach `dtmTimeToSend` über `P/` |

### 4.6 Vermutete Fehler des Originals (aus dem Code gelesen, nicht an Daten geprüft)

| Nr. | Befund | Fundstelle | Nachbau |
|---|---|---|---|
| F-01 | Speichern setzt jede nicht gesperrte Etappe des Tages auf Status 15, auch rückgemeldete und verrechnete; der Kopf wird ohne Vergleich auf 25 bzw. 15 gesetzt | `SPS:398-420`, `SPS:512-560` | gebaut berichtigt (`ApplyScheduling`, `SchedulingHeaderStatus`; Reg. A-084) |
| F-02 | Gespeichert wird der ganze Tag ohne Vergleich mit dem Stand der Datenbank: Zwei Disponenten überschreiben einander vollständig | `XS:90-99` (`mode="All"`); laut A11 3.9 | Speichern je Etappe mit Versionsmarke |
| F-03 | Mehrtägige Etappen erscheinen nur am ersten Tag; an den Folgetagen fehlen sie in der Tafel, ihre Zuteilungen erscheinen dort nur als «Einsatz in Auftrag» | `SPL:280-345` | R-01 |
| F-04 | Die Ladeprozedur arbeitet mit einer globalen Hilfstabelle (`##tOrderTaskResource`); zwei gleichzeitige Aufrufe (auch der Druck «Vorschlag») können sich stören | `SPL:6640-6760`; laut A11 3.9 | entfällt |
| F-05 | «Ausführungszeit ändern» überschreibt abweichende Zeiten einzelner Zuteilungen und schreibt die Hinweistexte über feste Zeichenpositionen um | `SM:2059-2191` | R-16; Hinweise aus Daten |
| F-06 | «Auftrag disponieren»/«Auftragsstatus zurücksetzen» für mehrere Zeilen leiten den Status danach aus den Kästchen der gerade gewählten Etappe ab; die Schleife über Zuteilungen nimmt ihre Grenze aus der falschen Liste | `SM:1455-1503`, `SM:1530-1567` | Sammelbefehl je Etappe (5.4) |
| F-07 | Agentur Bestellung: Ob schon eine Bestellung besteht, wird nur nach Agentur und Tag geprüft (ohne Bereich, auch gelöschte); das Laden verbraucht je fehlender Zeile eine neue Id | `P/usp_ORDE_GetTempResourceGroupPerDay.sql:78-81`; `P/usp_ORDE_GetTempResourceForTempGroup.sql:124` | 3.2; Lesen ohne Nebenwirkung |
| F-08 | Der Versandvermerk wird als zusammengesetzter SQL-Text geschrieben; ein Hochkomma in der Fehlermeldung lässt die Anweisung scheitern, der Status bleibt dann stehen (Fehler wird verschluckt) | `BL:2101-2124` | Parameter; Status immer gesetzt |
| F-09 | Planung: Restmengen zwischen 0 und −1 (Bruchteile) treffen keine Farbstufe | `PM:1357-1385` | R-32 |
| F-10 | Planung: Disponierte Einsätze werden als Abzug gezählt, und der Bedarf ihrer Etappen wird nochmals abgezogen (mögliche Doppelzählung) | laut A12 2.4 | Bedarf zählt nur für Etappen, die nicht gesperrt sind; gesperrte zählen über ihre Zuteilungen (Annahme, Frage 4) |
| F-11 | Liste «pro Mitarbeiter» nimmt den Bereich des Benutzers statt den gewählten Bereich | `BL:408-460` | gewählter Bereich |

### 4.7 Reine, getestete Funktionen (Paket D1, `…Disposition.Domain/Rules/`)

`BoardTaskStates.From(status, isLocked, isTemporary)` (3.4) · `BoardColors.ForTask(state,
completeness)` (R-06) · `DemandCalculator.Build(requirements, servicePositions, itemFunctions)`
und `.Completeness(demand, assignments)` (R-07, R-08) · `BoardConflicts.Check(…)` (R-22) ·
`TaskTimeShift.Apply(oldWindow, newWindow, assignments)` (R-16) · `ResourceOrdering.Compare`
(R-05) · `CapacityCalculator.Remaining(…)`, `CapacityBands.For(rest)`, `DayPartTotals.Build(…)`
(R-30 bis R-33) · `PlanningGrid.StartUnit(days)` (R-35) · `AgencyOrderRules.NextStatus(…)` (3.2).

---

## 5. Abläufe und Aktionen

Jede schreibende Aktion der Tafel endet in **einem** Befehl der Disposition je Etappe:
`SaveTaskScheduling` (8.3). Er prüft Recht und Konflikte und ruft als einzigen Schreibaufruf
`ApplyScheduling` des Auftrags (V S-1: erst prüfen und lesen, dann der fremde Schreibaufruf; die
Disposition hat dabei keine eigenen Änderungen offen).

Wie die Tafel speichert: Änderungen an einer Etappe (Zuteilungen, Zeiten, Schloss, «Tmp»,
Standort, «GS», Übertragung) sammelt die Oberfläche als Entwurf je Etappe; die Zeile ist als
«geändert» markiert. «Speichern» (Ctrl+S, wie im Original) schickt je geänderter Etappe einen
Befehl; Fehler und Warnungen erscheinen je Etappe, die übrigen sind gespeichert. Wechsel von Tag
oder Bereich, «Disponieren», «Manuelles disponieren» und Schliessen fragen bei ungespeicherten
Änderungen nach (Original: verwirft ohne Rückfrage, laut A11 3.8).

### 5.1 Laden

| | |
|---|---|
| «Manuelles disponieren» | `GetBoard(Date, DepartmentId, Days)`: Ist-Stand mit Fehlmengen (R-01 bis R-08). Kein Schreibvorgang (Original: jedes Laden schreibt Protokollzeilen) |
| «Disponieren» | wie oben, dazu der Besetzungsvorschlag als ungespeicherter Entwurf (5.9). Bis der Vorschlag gebaut ist, ist der Knopf sichtbar und lädt wie «Manuelles disponieren» mit dem Hinweis «ohne Vorschlag» (`GetBoardCapabilities.Proposal = false`) |
| Öffnen der Maske | Tag = heute, Bereich = Bereich des Benutzers; die Tafel lädt sofort im manuellen Modus (Original: leer bis zum Knopfdruck, 9.2) |

### 5.2 Aktionen an der Etappe

| Aktion (Ort wie Original) | Vorbedingung | Wirkung über `ApplyScheduling` | Status Etappe | Status Auftrag (Kopf) | Nebenwirkungen |
|---|---|---|---|---|---|
| Sperren (Schloss-Kästchen) | Zustand `Open` oder `Temporary`; R-19; Recht `disposition.board.edit` | `Mode = Locked` mit Datum, Zeiten, Standort, allen Zuteilungen | mindestens 25, gesperrt, «Tmp» aus | auf 25 angehoben, wenn keine Etappe des Auftrags mehr offen ist (Status < 24 und nicht gesperrt); nie gesenkt | Zuteilungen disponiert; Dienstleistungs-Positionen mindestens 25; Übertragungsstatus nach Vorgabe |
| «Tmp» setzen | Zustand `Open` | `Mode = Temporary` mit Datum, Zeiten, Standort, Zuteilungen | 15, nicht gesperrt, «Tmp» | 15, falls er zwischen 15 und 29 liegt | Zuteilungen disponiert (Stand 1), bleiben änderbar |
| Freigeben (beide Kästchen aus) | Zustand `Scheduled` oder `Temporary`; Status < 30 (R-12) | `Mode = Reset` | 15, nicht gesperrt | 15, falls 15 bis 29 | nicht geschützte Zuteilungen ohne Wunsch-Kennzeichen entfallen, Wünsche bleiben als nicht disponierter Wunsch; Positionen 25 bis 29 zurück auf 15 |
| «Auftrag disponieren» / «Auftragsstatus zurücksetzen» (Optionen, mehrere Zeilen) | wie Sperren bzw. Freigeben, je gewählter Etappe | je Etappe ein Befehl; Ergebnis je Etappe | wie oben | wie oben | Etappen, die die Vorbedingung nicht erfüllen, werden mit Grund gemeldet |
| «Ausführungszeit ändern» (Optionen, Doppelklick) | nicht `Beyond` (wie im Original auch an gesperrten Etappen: sie bleiben gesperrt) | Zeiten der Etappe im bisherigen Modus, R-16; an offenen Etappen R-17 | unverändert bzw. «Tmp» | – | – |
| Verschieben auf einen anderen Tag (neu, Wochenansicht; im Tagesraster Verschieben und Dehnen des Balkens) | Zustand `Open`, `Temporary` oder `Scheduled` mit Status genau 25; Ziel nicht nach dem Abschlussdatum des Dossiers | `DateFrom`, `DateTo` (Dauer bleibt), Zeiten; R-17 | wie zuvor bzw. «Tmp» | – | Zuteilungen wandern mit (macht der Auftrag); Konflikte am Zieltag nach R-22 |
| «Zeit festlegen und disponieren» (Reiter ohne Zeit) | Etappe ohne Zeit, Status < 25; mindestens eine Zeit | `Mode = Temporary`, `DateFrom` = gewählter Tag (wie Original: die Zeile erscheint am Tag der Tafel), Zeiten aus dem Dialog (Vorgabe Depot 07:00–18:00) | 15, «Tmp» | – | Zeile wechselt in die Tafel |
| «GS» umschalten | nicht `Beyond` | `IsOpportunitySlip` | – | – | – |
| «Anzeige Standort» | nicht `Beyond` | `DispoLocationId` (nur bei `Locked` und `Temporary` gespeichert, wie Original) | – | – | – |
| Auftrag öffnen (Doppelklick Zeilenkopf) | – | `openScreen("Order", { id })` | – | – | – |

### 5.3 Aktionen an der Zuteilung

| Aktion | Vorbedingung | Wirkung | Statuswechsel |
|---|---|---|---|
| Zuteilen (Ressource ziehen und auf Etappe, Balken oder Detailspalte fallen lassen; Doppelklick auf den Zeilenkopf der Ressource; mehrere gewählte Ressourcen zusammen) | R-10, R-25; Ressource aktiv | neue Zeile im Entwurf der Etappe nach R-11 und R-13; Konflikte nach R-22 sofort sichtbar | keiner bis zum Speichern; dauerhaft erst mit Schloss oder «Tmp» (R-18) |
| Verschieben auf eine andere Etappe (neu: Zuteilungszeile oder Einsatzbalken auf eine andere Etappe ziehen) | beide Etappen änderbar | Entfernen in der Quelle, Zuteilen im Ziel mit derselben Funktion; zwei Befehle beim Speichern, Ziel zuerst | keiner |
| Entfernen (Zeile löschen, Taste Entf) | Etappe nicht `Beyond` (wie im Original auch an gesperrten Etappen, `SPS:602-682`); Zuteilung nicht geschützt (Stand ≥ 2) | Zeile fällt aus dem Entwurf; der Auftrag entfernt sie bzw. setzt einen Wunsch zurück | keiner |
| Kopieren | – | Im Original gibt es kein Kopieren von Zuteilungen: «Kopieren»/«Einfügen» sind allgemeine Menüpunkte ohne Wirkung auf die Tafel (laut A11 3.6). Nachbau (neu, klein): «Zuteilungen übernehmen von …» im Kopf der Detailspalte übernimmt Ressourcen, Funktionen und Leiter einer anderen Etappe desselben Auftrags in den Entwurf; Zeiten nach R-11 | keiner |
| Funktion, Zeit (Start/Ende), «TL», Standort, Bemerkung, Mobil ändern | Etappe nicht `Beyond` (wie im Original auch an gesperrten Etappen: das Raster ist nicht gesperrt, `XS:626-635`) | Felder der Zuteilung; R-13 bis R-15 | keiner |
| «SMS» markieren | R-20 | SMS-Status 0 ↔ 1; «Benachrichtigt» folgt | keiner |
| Wunsch in der Etappe | – | Wünsche aus der Auftragsmaske erscheinen als Zuteilung mit Kennzeichen «Wunsch»; Sperren oder «Tmp» macht sie disponiert, das Wunsch-Kennzeichen bleibt | – |

### 5.4 Serien

Die Tafel des Originals kennt keine Serie; Serien entstehen in der Auftragsmaske als Folge
gewöhnlicher Etappen (AE 5.7, `CreateTaskSeries`, gebaut, mit «sofort disponieren»). Die Tafel
zeigt jede Etappe einer Serie als eigene Zeile an ihrem Tag. Zusatz (neu, klein): Im Kopf der
Detailspalte öffnet «Serie …» den Seriendialog des Auftrags für die gewählte Etappe; der Befehl
bleibt `CreateTaskSeries` und verlangt das Recht des Auftrags.

### 5.5 Agentur bestellen

| Schritt | Wer | Was |
|---|---|---|
| Liste laden | Disposition | `ListAgencyOrders(Date, DepartmentId)`: Zuteilungen der Arten 3 und 4 über den Port des Auftrags, Agenturen über den Port der Mitarbeiter, gespeicherte Bestellungen (R-40) |
| Auswahl | Disposition | `GetAgencyOrderDetail(AgencyId, Date, DepartmentId)`: Ressourcen (Nr., Name, Zeit, Dossier, Auftrag, Dauer, Bemerkung), Arbeitspapiere je Etappe |
| «Speichern» | Disposition | `SaveAgencyOrder(…)`: Bemerkungen und Kästchen der Arbeitspapiere; legt die Bestellung an, falls sie noch nicht besteht |
| «PDF anzeigen» | Disposition | `BuildAgencyOrderPdf(…)` → PDF nach R-41, ohne Statuswechsel |
| «E-Mail senden» | Disposition | `SendAgencyOrder(…)`: (a) prüfen (R-44) und lesen; (b) PDF bilden, Arbeitspapiere über den Port des Auftrags holen (`BuildOrderPaper`, Arten Auftragsschein und Lieferschein, ohne «gedruckt»-Kennzeichen); (c) `IMailSender.SendAsync`; (d) eigene Änderungen: Status 54 bzw. 9, Vermerk; (e) Nachmeldung als letzter Schritt (V S-2): `LinkAssignmentsToAgencyOrder` für die bestellten Zuteilungen |
| Statuswechsel | – | Bestellung 1 → 54 oder 9. **Kein** Statuswechsel an Auftrag oder Etappe |

Im Original öffnet der Versand je nach Einstellung Outlook oder schickt über SMTP
(`BL:3168-3338`). Der Nachbau verschickt über den gebauten Mailversand des Servers (ohne Server
nur Aufzeichnung; `H/docs/geschaeft/_auftrag-bau.md`, Stand Welle 1).

### 5.6 Drucken (Dialog «Disposition Liste wählen», `DL:45-97`)

| Nr. im Original | Liste | Daten im Original | Inhalt im Nachbau |
|---|---|---|---|
| 1, 5, 4 | Disposition Vorschlag (Alles / nur mit Zeitangaben / nur ohne Zeitangaben) | `usp_ORDE_Scheduling` im Vorschlagsmodus, Vorlage `DispoVorschlag.lst` (`BL:190-289`) | Stand der Tafel (gespeicherter Stand; mit Vorschlag, sobald 5.9 gebaut ist): je Etappe Zeilenkopf, Zeiten, Adressen, Bedarf, Zuteilungen; Liste ohne Zeit |
| 2 | Disposition definitiv | `usp_ORDE_LL_SchedulingDone`, `DispoDefinitiv.lst` (`BL:292-326`) | gesperrte Etappen des Tages mit ihren Zuteilungen |
| 8 | Disposition definitiv pro Mitarbeiter («Mitarbeitereinsatzliste») | Dialog Datum von/bis und Mitarbeiter; `usp_ORDE_LL_SchedulingDoneEmployee`, `DispoDefinitivMitarbeiter.lst` (`BL:408-463`) | Einsatzplan eines Mitarbeiters oder aller im Zeitraum |
| 9 | Disposition definitiv Mitarbeiter/Fahrzeug Einsatz pro Tag | `usp_ORDE_LL_InitOrderTaskResourceList`, `DispoDefinitivRessourcen.lst` (`BL:465-520`) | je Ressource ihre Einsätze des Tages |
| 6 | Wunschpersonen und Wunschfahrzeuge | `usp_ORDE_LL_WishResourceList`, `DispoWunschliste.lst` (`BL:330-357`) | Wunsch-Zuteilungen des Tages |
| 7 | Lade- Abladeliste | Datum von/bis; `usp_ORDE_LL_SchedulingLoadCityUnloadCity`, `DispoLadeAbladeliste.lst` (`BL:360-402`) | Etappen mit Lade- und Abladeorten |
| 3 | Auftragsliste | `PrintPlanning` → `usp_ORDE_LL_SchedulingOrderList` (`BL:405-407`) | dieselbe Liste wie «Drucken» in der Planung |

Alle Listen entstehen als PDF über `PrintDocument` und `IPdfRenderer` mit dem Drucklayout des
Bereichs (`H/docs/druck/druckgrundlage.md`). Drucken ändert keinen Status. Die Spalten jeder
Liste liest Paket D6 aus der jeweiligen Prozedur (nicht Teil dieses Entwurfs, siehe «Offen» am
Schluss); die Vorlagen (`.lst`) liegen nicht vor.

### 5.7 SMS und mobiles Arbeitspapier (zurückgestellt, Frage 2)

Im Original speichern «SMS senden», «SMS alle senden» und «Transfer manuell» zuerst die Tafel und
rufen dann zwei fremde Dienste (`SM:605-716`); deren Code, Anbieter und Texte liegen nicht vor
(laut A11 7). Im ersten Stand bleiben die Felder sichtbar und änderbar (SMS-Kennzeichen,
Übertragung markieren, Farben nach Status); die Knöpfe «SMS senden», «SMS alle senden»,
«Antworten», «Transfer manuell», «Transferstatus» stehen an ihrem Ort und sind ausgeblendet,
solange `GetBoardCapabilities.Sms` bzw. `.MobileTransfer` `false` ist (V M-7). Ports dafür:
`ISmsDispatch`, `IMobilePaperTransfer` (8.2), nur mit Ersatz-Umsetzung.

### 5.8 Planung

`GetPlanning(From, To, DepartmentId, OrderStatus?)` liefert Etappen mit und ohne Zeit,
«Ausfälle/Temporär», je Funktion die verfügbare Menge und die Restmenge je Tag und Schritt
(serverseitig gerechnet, R-30), und die Ressourcen-Übersicht (R-33). «Aktualisieren» lädt neu;
Doppelklick öffnet den Auftrag; «Drucken» liefert die Auftragsliste (5.6 Nr. 3). Kein
Schreibvorgang.

### 5.9 Besetzungsvorschlag (eigenes Paket nach Antwort auf Frage 6)

Der Vorschlag ist im Original Teil von `usp_ORDE_Scheduling` (rund 7'600 Zeilen). Gelesen ist die
Reihenfolge nur aus der Analyse: Bedarf nach R-08; Kandidaten ohne Ganztagesausfall;
Wunsch-Ressourcen zuerst; Team der vorangehenden Etappe desselben Auftrags; je Bedarfszeile
Mitarbeiter mit passender Funktion nach Punkten absteigend, sofern ihr belegtes Zeitfenster die
Etappe nicht schneidet und Bewilligungen passen; Fehlmengen als «n fehlt» (laut A11 3.5; die
Zeilen 1207 bis 5030 der Prozedur sind auch dort nur stichprobenweise gelesen). Der Nachbau baut
ihn als reine Funktion `ProposalEngine.Build(tasks, resources, absences, busy)` im Modul
Disposition mit dem Ergebnis «Entwurf je Etappe», das die Tafel wie von Hand gesetzte Zuteilungen
zeigt und erst mit Schloss oder «Tmp» speichert. Vor dem Bau liest das Paket die Prozedur
vollständig und hält die Regeln als Entscheidungstabelle im Register fest.

### 5.10 Löschen

Die Tafel löscht keine Etappe und keinen Auftrag. Eine Agentur-Bestellung wird nicht gelöscht
(das Original hat keine wirksame Löschaktion, 2.5).

---

## 6. Schnittstellen zu gebauten Modulen

### 6.1 Was die Tafel vom Auftrag nutzt (gebaut)

| Angebot des Auftrags | Datei | Wofür |
|---|---|---|
| `ListSchedulableTasks(DateOnly From, DateOnly To, Guid? SchedulingDepartmentId) : IQuery<IReadOnlyList<SchedulableTaskDto>>` | `…Order.Application/Integration/ListSchedulableTasks.cs` | Etappen der Tafel und der Planung mit Bedarf und Zuteilungen (höchstens 92 Tage) |
| `ApplyScheduling(Guid TaskId, uint? ExpectedVersion, TaskScheduling Scheduling) : ICommand` mit `TaskSchedulingMode` `Reset`/`Temporary`/`Locked` und `ScheduledResource` | `…/Integration/ApplyScheduling.cs` | einziger Schreibweg der Tafel (5.2, 5.3) |
| `ListBusyResources(DateOnly From, DateOnly To, TimeOnly? TimeFrom, TimeOnly? TimeTo, int? Kind)` → `BusyResourceDto` | `…/Assignments/OrderAssignmentCommands.cs` | «Einsatz in Auftrag» und Konflikte über Bereiche hinweg (R-22, R-23) |
| `AssignmentOccupancy.Overlaps`, `.Window` (öffentlich, rein) | `…/Assignments/OrderAssignmentSupport.cs` | nur als Vorlage: die Disposition verweist nicht auf das Modul Auftrag (V M-1) und baut dieselbe Regel in `BoardConflicts` mit eigenen Tests |
| `ListAgencyAssignments(DateOnly From, DateOnly To, Guid? SchedulingDepartmentId)` → `AgencyAssignmentDto`; `LinkAssignmentsToAgencyOrder(IReadOnlyList<Guid> AssignmentIds, Guid? AgencyOrderId) : ICommand` | `…/Integration/OrderFollowUpOffers.cs` | Agentur Bestellung (5.5) |
| `BuildOrderPaper(Guid OrderId, Guid? TaskId, OrderPaperKind Kind, bool MarkPrinted = false) : ICommand<OrderPaperPdf>` | `…/Papers/OrderPaperCommands.cs` | Arbeitspapiere als Mail-Anhang (R-42) |
| `ScheduleTask`, `CreateTaskSeries`, `AddTaskAssignment`, `DeleteTaskAssignment`, `UpdateTaskAssignmentFunction` | `…/Scheduling/`, `…/Assignments/` | bleiben Befehle der Auftragsmaske; die Tafel ruft sie nicht auf (Ausnahme: Seriendialog, 5.4, über die API des Auftrags) |

### 6.2 Was dem Auftrag für die Tafel noch fehlt (Paket D2, im Modul Auftrag)

| Nr. | Lücke | Ergänzung |
|---|---|---|
| G-1 | `OrderTaskAssignmentDto` trägt weder Bemerkung noch Mobil, Standort oder «benachrichtigt». `ApplyScheduling` **schreibt** diese Felder aber aus `ScheduledResource`: Ohne Rücklesen würde jedes Speichern der Tafel sie leeren | vier zusätzliche Felder am Ende des Datensatzes: `string SmsRemarks`, `string Mobile`, `Guid? LocationId`, `bool IsBroken` (nur Ergänzung, kein bestehender Aufrufer bricht) |
| G-2 | Für Zeilenkopf, Detailspalte, Bedarf und Listen fehlen Adressen, Texte, Kundenreferenz, Empfängeradresse, «Kopie von» und die Dienstleistungs-Positionen | neu `GetSchedulingTaskDetails(IReadOnlyList<Guid> TaskIds) : IQuery<IReadOnlyList<SchedulingTaskDetailDto>>` (höchstens 200 Ids, V K-6; nur Anmeldung, ohne Route) – Felder in 8.3 |
| G-3 | Die Liste ohne Zeit (R-03) verlangt Etappen mit «Datum von» ≤ Tag ohne untere Grenze; `ListSchedulableTasks` nimmt höchstens 92 Tage | neu `ListUntimedSchedulableTasks(DateOnly UpTo, Guid? SchedulingDepartmentId, int Limit) : IQuery<IReadOnlyList<SchedulableTaskDto>>`: «In Disposition anzeigen», Status < 25, ohne Depot- und ohne Kundenzeit, älteste zuerst, `Limit` + 1 Zeilen |
| G-4 | `ApplyScheduling` führt den Referenzauftrag nicht nach (das Original tut es: Status und Sperre der Referenz-Etappe, `SPS:512-525`); `ScheduleTask` ruft `IReferenceOrderSync.SyncTaskAsync` | Aufruf von `referenceSync.SyncTaskAsync(task.Id, …)` am Ende des Handlers |
| G-5 | `AgencyAssignmentDto` trägt weder Status der Etappe noch Dossier; R-40 filtert auf Status 25 bis 29 | zwei Felder ergänzen: `int TaskStatus`, `Guid? DossierId` |
| G-6 | Die Versionsmarke, die `ApplyScheduling` prüft, ist die der Etappe. Zu prüfen beim Bau: Ändern `AddTaskAssignment`, `DeleteTaskAssignment`, `UpdateTaskAssignmentFunction` die Marke der Etappe nicht, erkennt die Tafel eine gleichzeitige Änderung der Zuteilungen in der Auftragsmaske nicht | diese drei Befehle rufen zusätzlich `tasks.Update(task)` (Marke der Etappe wechselt) |
| G-7 | `ListSchedulableTasks` filtert nicht auf aktive Dossiers | kein Eingriff: die Disposition filtert über ihren Dossier-Port (`IsActive`), den sie für die Dossier-Nr. ohnehin braucht |

Alle Ergänzungen sind neue Dateien im Ordner `…Order.Application/Integration/Board/` oder
Zusätze am Ende bestehender Datensätze; kein bestehender Aufruf ändert seine Bedeutung.

### 6.3 Mitarbeiter, Artikel und übrige Module

| Modul | Vorhanden (Abfrage, nur Anmeldung) | Wofür | Was fehlt |
|---|---|---|---|
| Mitarbeiter | `ListStaffMemberOptions(IncludeInactive, DepartmentId, FunctionId, EmployeeType)` → `StaffMemberOptionDto` (`…Employee.Application/Employees/`) | Mitarbeiter des Bereichs nach Art (Typ 1012: 1 fix, 2 tmp, 3 Partner) | Hauptfunktion mit Punkten und Mobilnummer stehen nicht in der Auswahl: neu `ListBoardStaff(IReadOnlyList<Guid> DepartmentIds) : IQuery<IReadOnlyList<BoardStaffDto>>` mit `(Id, DisplayName, PersonnelNumber, DepartmentId, EmployeeType, MainFunctionId, MainFunctionPoints, PointsTotal, Mobile, IsActive)` (Paket D1, Ordner `…Employee.Application/Board/`) |
| Mitarbeiter | `ListStaffLeavesInRange(From, To)`, `ListVehicleLeavesInRange(From, To)` (höchstens 400 Tage; Grund nur für Administratoren) | Ausfälle (R-22, R-31) | – |
| Mitarbeiter | `ListVehicleOptions(…, DepartmentId, FunctionId)` → `VehicleOptionDto` (mit `DisplayName`, `FunctionId`, `DriverEmployeeId`) | Fahrzeuge | – |
| Mitarbeiter | `ListAgencyEmployeeOptions`, `ListAgencyVehicleOptions`, `ListAgencyEmployeePeriodsInRange`, `ListAgencyVehiclePeriodsInRange` | Agentur-Ressourcen mit Gültigkeit | – |
| Mitarbeiter | `ListAgencyOptions(DepartmentId, IncludeInactive)` (mit `SendTime`, `CanReceiveOrders`), `GetAgencyContact(Id)` (Anschrift, Empfänger, Mail-Text, Versandzeit) | Agentur Bestellung | – |
| Mitarbeiter | `ListResourceFunctionOptions(…)` → `ResourceFunctionOptionDto` (`Kind`, `Specification`, `SortOrder`, `IsForVehicles`) | Funktionen, Reihenfolge | – |
| Artikel | `ItemDto` trägt `EmployeeFunctionId`, `VehicleFunctionId` | Bedarf aus Positionen (R-08) | gebündelte Abfrage: neu `ListItemFunctionsByIds(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<ItemFunctionsDto>>` mit `(ItemId, EmployeeFunctionId, VehicleFunctionId)` (Paket D1, Datei `…Item.Application/Items/ItemFunctionQueries.cs`) |
| Kunde | `ListCustomerOptionsByIds(Ids)` → `CustomerOptionDto` (`Name`, `Priority`, `AddressId`) | Zeilenkopf, Reihenfolge | – |
| Adresse | `ListAddressOptionsByIds(Ids)` | Ort des Kunden, Empfänger | – |
| Dossier | `GetDossierSummaries(Ids)` → `DossierSummaryDto` (`Number`, `IsActive`) | Dossier-Nr., Filter «aktiv» | – |
| Systemverwaltung | `ListDepartmentOptions(IncludeDeleted, SchedulingOnly)` → `DepartmentOption` (`IsSchedulingDepartment`, Standorte); `GetUserOption(Id)` → `UserOptionDto.DepartmentId`; `ListUserContactsByIds` | Bereichswahl, Standorte (lädt die Oberfläche, V M-8); Bereich des Benutzers (R-09, Server); Sachbearbeiter im Bestell-PDF | – |
| Drucklayout, PDF, Mail | `GetEffectivePrintLayout(TemplateId?, DepartmentId?)`, `IPdfRenderer`, `IMailSender` | 5.5, 5.6 | – |

Die genauen Signaturen der vorhandenen Abfragen liest jedes Paket im Code nach
(`H/docs/geschaeft/_auftrag-bau.md`: «rate sie nicht»).

### 6.4 Was die Disposition anbietet

| Abnehmer | Angebot | Inhalt |
|---|---|---|
| Dashboard (Kachel «Dispoauslastung») | `GetPlanningDayParts(DateOnly From, DateOnly To, Guid DepartmentId) : IQuery<IReadOnlyList<PlanningDayPartsDto>>` (nur Anmeldung, Route `GET api/v1/disposition/planning/day-parts`) | je Tag und Tagesabschnitt der Bedarf an Personen, Fahrzeugen und je Funktion (R-33). Das Original zeigt Personen, Fahrzeuge und eine Funktion über die Karenz des Benutzers, Vorgabe 5 Tage (laut A12 3.4) |
| Dashboard (Kachel «Disponierte Aufträge») | keine: die Liste kommt aus `usp_DASH_InitDashboard` und gehört zum Auftrag (laut A12 3.2) | – |
| Dashboard (Kachel «Absenzen MA/Fahrzeuge») | keine: `usp_DASH_GetResourceLeave` liest die Absenzen des Moduls Mitarbeiter | – |
| Auftrag (Oberfläche) | Sprung `openScreen("Scheduling", { date, departmentId, taskId })` | öffnet die Tafel am Tag der Etappe und wählt sie |

Die Maske «Dashboard» und ihre Einstellungen je Benutzer (`tblUserDashboard`) gehören nicht zu
diesem Entwurf.

---

## 7. Übernahme der Altdaten

| Was | Tabelle (Zeilen laut Tabellenkopf) | Stand |
|---|---|---|
| Etappen, Bedarf, Zuteilungen | `tblOrderTask` (444'405), `tblOrderTaskFunctionLicense` (594'806), `tblOrderTaskResource` (860'656) | Teil der Übernahme des Auftrags (`order-tasks`, `order-task-requirements`, `order-task-assignments`); nichts zusätzlich |
| Absenzen | `tblEmployeeLeaveDetail` (299'306), `tblVehicleLeaveDetail` (24'103) | Teil der Übernahme Mitarbeiter und Fahrzeug (gebaut) |
| Agenturen und Agentur-Ressourcen mit Zeiträumen | `tblTempResourceGroup` (206), `tblTempResource` (3'680), `tblTempResourceDetail` (24'039) | gebaut (`agencies`, `agency-employees`, `agency-vehicles`) |
| **Agentur-Bestellungen** (neu, Paket D5) | `tblOrderTaskResourceGroup` (9'782) | Befehl `agency-orders`: Agentur über `intTempResourceGroupID`, Bereich über `intCompDepID`, `Status` (1, 54, 9; andere Werte melden), `SendNote` = `strDateSend`, `SentAt` aus dem Vermerk «Versendet am TT.MM.JJJJ HH:MM», falls lesbar, `Remarks` aus RTF nach `H/docs/druck/formatierte-texte.md`. Mehrere Zeilen mit gleicher Agentur, Tag und Bereich: die jüngste gilt, die übrigen werden gemeldet |
| **Arbeitspapiere der Bestellungen** (neu, Paket D5) | `tblOrderTaskResourceGroupDocument` (9'327) | Befehl `agency-order-papers`, nach `agency-orders` und `order-tasks`: `OrderId`, `TaskId` über die alten Schlüssel; Zeilen ohne Bestellung oder Etappe melden |
| Verweis Zuteilung → Bestellung | `tblOrderTaskResource.intOrderTaskResourceGroupID` | Das Original füllt die Spalte nur aus den Daten des Clients beim Disponieren (`SPS:684-790`); die Prozeduren der Agentur Bestellung lesen sie nicht und leiten die Zuordnung je Aufruf aus Agentur, Tag und Bereich ab (`P/usp_ORDE_GetTempResourceForTempGroup.sql:59-88`). Übernommen wird der Wert, wo er > 0 ist und die Bestellung besteht (Befehl `agency-order-links`, nach `agency-orders`); sonst bleibt der Verweis leer |

Reihenfolge: `departments` → `agencies` → `orders` … `order-task-assignments` → `agency-orders` →
`agency-order-papers` → `agency-order-links`. Alte Schlüssel: `LegacyId` an `AgencyOrder` und
`AgencyOrderPaper`.

Nicht übernommen:

| Was | Grund |
|---|---|
| `xst_trtScheduling` (10'246 Zeilen), `xst_trtOrder`, `xst_trtOrderTaskResource`, `xst_TransactionLog` | Rohdaten-Protokolle des Ladens und Speicherns; kein fachlicher Inhalt |
| `tblOrderTaskResourceSMSRespons` (250'528), `tblOrderTaskResourceSMSMessage` (10'130), `xst_trtSMS*` | SMS zurückgestellt (Frage 2); enthalten Mobilnummern und Antworttexte. Der SMS-Status je Zuteilung ist mit `order-task-assignments` übernommen |
| Ansichtseinstellungen der Masken | nicht in der Datenbank belegt (3.1) |
| `tblUserDashboard` (8'508 laut A12) | gehört zum Dashboard |

---

## 8. Baupakete

### 8.1 Übersicht

Sechs Pakete, die gleichzeitig beginnen können; jedes baut gegen die Signaturen aus 8.2 bis 8.5
und legt nichts an, was einem anderen Paket gehört. Zuerst fertig sein müssen D1 (Ports,
Regeln) und der Auftragsteil von D2 (6.2); bis dahin bauen D3 bis D6 gegen die Signaturen.

| Paket | Aufgabe | Eigene Ordner und Dateien |
|---|---|---|
| **D1 Fundament** | reine Regeln (4.7), Ports mit Ersatz-Umsetzung, Rechte, Fähigkeiten, Einstellungen, Adapter im Host mit Tests; Zulieferungen in Mitarbeiter und Artikel (6.3) | `…Disposition.Domain/Rules/` · `…Disposition.Application/Common/` (mit `Ports/`) · `H/src/Helios.Api/Integration/Disposition/` · `H/tests/Helios.Api.Tests/Integration/Disposition/` · `H/tests/Helios.Modules.Disposition.Tests/Rules/` · `…Employee.Application/Board/` · `…Item.Application/Items/ItemFunctionQueries.cs` |
| **D2 Tafel-Server** | Lesemodell `GetBoard`, `SaveTaskScheduling`, Sammelbefehle, Controller; Ergänzungen im Auftrag G-1 bis G-6 | `…Disposition.Application/Board/` · `…Disposition.Api/DispositionBoardController.cs` · `H/tests/Helios.Modules.Disposition.Tests/Board/` · `…Order.Application/Integration/Board/` · Zusätze in `…Order.Application/Assignments/OrderAssignmentDtos.cs`, `…/Assignments/OrderAssignmentCommands.cs` (G-6), `…/Integration/ApplyScheduling.cs` (G-4), `…/Integration/OrderFollowUpOffers.cs` (G-5) |
| **D3 Tafel-Oberfläche** | Maske «Disposition» mit Tages- und Wochenansicht, Zeitachse, Ziehen und Fallenlassen, Legende, Detailspalte, Dialoge | `H/web/src/features/disposition/board/` · `H/web/src/features/disposition/timeline/` · `H/web/src/features/disposition/api/boardApi.ts` |
| **D4 Planung** | `GetPlanning`, `GetPlanningDayParts`, Controller, Maske «Planung» | `…Disposition.Application/Planning/` · `…Disposition.Api/DispositionPlanningController.cs` · `H/tests/Helios.Modules.Disposition.Tests/Planning/` · `H/web/src/features/disposition/planning/` · `H/web/src/features/disposition/api/planningApi.ts` |
| **D5 Agentur Bestellung** | Aggregat, Tabellen, Befehle, PDF, Mail, Maske, Übernahme | `…Disposition.Domain/AgencyOrders/` · `…Disposition.Application/AgencyOrders/` · `…Disposition.Infrastructure/Persistence/AgencyOrders/` · `…Disposition.Api/DispositionAgencyOrdersController.cs` · `H/tests/Helios.Modules.Disposition.Tests/AgencyOrders/` · `H/web/src/features/disposition/agencyorders/` · `H/web/src/features/disposition/api/agencyOrderApi.ts` · `H/tools/Helios.LegacyImport/AgencyOrderImport.cs` |
| **D6 Listen und Druck** | die Listen aus 5.6 als PDF, Dialog «Disposition Liste wählen», Dialog Zeitraum/Mitarbeiter | `…Disposition.Application/Printing/` · `…Disposition.Api/DispositionPrintController.cs` · `H/tests/Helios.Modules.Disposition.Tests/Printing/` · `H/web/src/features/disposition/print/` · `H/web/src/features/disposition/api/printApi.ts` |

(`…Disposition.X` = `H/src/Modules/Helios.Modules.Disposition/Helios.Modules.Disposition.X`;
`…Order.Application`, `…Employee.Application`, `…Item.Application` entsprechend.)

Später, nach den Antworten des Auftraggebers: **D7 Besetzungsvorschlag** (5.9; Ordner
`…Disposition.Domain/Proposal/`, `…Disposition.Application/Proposal/`) und **D8 SMS und mobiles
Arbeitspapier** (5.7).

Gemeinsame Dateien (nur Zeilen im Bericht nennen): `DependencyInjection.cs` und
`DispositionDbContext` des Moduls, `IntegrationRegistration.cs`, `MenuCatalog.cs`/`menu.json`
(die Einträge `Scheduling`, `Planning`, `TmpResourceGroupSendOrder` bestehen schon),
`web/src/app/screens.tsx`, `tools/Helios.LegacyImport/Program.cs`, Projektdateien, Migration.
Das Testprojekt `H/tests/Helios.Modules.Disposition.Tests` besteht.

Erster nutzbarer Stand: D1 + D2 + D3 – die Tafel im manuellen Modus mit Zuteilen, Sperren, «Tmp»,
Freigeben, Zeit festlegen und ändern, Konfliktwarnung. Zweiter Stand: D4, D5, D6.

### 8.2 Signaturen D1 (Fundament)

Rechte (`…Application/Common/DispositionPermissions.cs`): `disposition.board.view`,
`disposition.board.edit`, `disposition.planning.view`, `disposition.agencyorders.view`,
`disposition.agencyorders.edit` (auch Senden). «Alle Bereiche» = `system.administrator` (R-09).

Einstellungen (`…Application/Common/DispositionOptions.cs`, Abschnitt `Helios:Disposition`):
`PartnerDepartments` (Liste von Paaren der Bereichsnummern, Vorgabe leer), `ConflictPolicy`
(`Warn`/`Block`, Vorgabe `Warn`), `DefaultStartTime` 07:00, `DefaultStopTime` 18:00,
`UntimedLimit` 500.

Ports (je eine Datei in `…Application/Common/Ports/`, mit `IsAvailable`, Datensätzen und
`Unavailable…`; `CancellationToken` zuletzt, hier weggelassen):

| Port | Methoden | Adapter ruft | Ersatz-Umsetzung |
|---|---|---|---|
| `IDispositionOrderGateway` | `ListTasksAsync(DateOnly from, DateOnly to, Guid? departmentId) : Task<Result<IReadOnlyList<DispoTask>>>` · `ListUntimedTasksAsync(DateOnly upTo, Guid? departmentId, int limit) : Task<Result<IReadOnlyList<DispoTask>>>` · `GetTaskDetailsAsync(IReadOnlyCollection<Guid> taskIds) : Task<Result<IReadOnlyList<DispoTaskDetail>>>` · `ListBusyAsync(DateOnly from, DateOnly to) : Task<Result<IReadOnlyList<DispoBusy>>>` · `ApplyAsync(Guid taskId, uint? expectedVersion, DispoScheduling scheduling) : Task<Result>` | `ListSchedulableTasks`, `ListUntimedSchedulableTasks`, `GetSchedulingTaskDetails` (über 200 Ids aufteilen), `ListBusyResources`, `ApplyScheduling` | Lesen: leere Listen; `ApplyAsync`: Fehler `integration.disposition_order_gateway.unavailable`. `GetBoardCapabilities.Orders = false`: die Tafel zeigt nur Ressourcen und Ausfälle |
| `IDispositionAgencyAssignments` | `ListAsync(DateOnly from, DateOnly to, Guid? departmentId) : Task<Result<IReadOnlyList<DispoAgencyAssignment>>>` · `LinkAsync(IReadOnlyCollection<Guid> assignmentIds, Guid? agencyOrderId) : Task<Result>` (Nachmeldung, V S-2) · `BuildPaperAsync(Guid orderId, Guid taskId, DispoPaperKind kind) : Task<Result<DispoPaper>>` | `ListAgencyAssignments`, `LinkAssignmentsToAgencyOrder`, `BuildOrderPaper` | leere Liste; `LinkAsync` Erfolg ohne Wirkung; `BuildPaperAsync` Fehler `…unavailable` (Mail geht dann ohne Arbeitspapiere, mit Warnung) |
| `IDispositionResourceDirectory` | `ListStaffAsync(IReadOnlyCollection<Guid> departmentIds) : Task<IReadOnlyList<DispoStaff>>` · `ListVehiclesAsync(IReadOnlyCollection<Guid> departmentIds) : Task<IReadOnlyList<DispoVehicle>>` · `ListAgencyResourcesAsync(Guid departmentId, DateOnly from, DateOnly to) : Task<IReadOnlyList<DispoAgencyResource>>` · `ListAbsencesAsync(DateOnly from, DateOnly to) : Task<IReadOnlyList<DispoAbsence>>` · `ListFunctionsAsync() : Task<IReadOnlyList<DispoFunction>>` · `ListAgenciesAsync(Guid? departmentId) : Task<IReadOnlyList<DispoAgency>>` · `GetAgencyContactAsync(Guid agencyId) : Task<DispoAgencyContact?>` | `ListBoardStaff`, `ListVehicleOptions`, `ListAgencyEmployeeOptions`, `ListAgencyVehicleOptions`, `List…PeriodsInRange`, `ListStaffLeavesInRange`, `ListVehicleLeavesInRange`, `ListResourceFunctionOptions`, `ListAgencyOptions`, `GetAgencyContact` | leere Listen, `null` |
| `IDispositionItemFunctions` | `GetAsync(IReadOnlyCollection<Guid> itemIds) : Task<IReadOnlyList<DispoItemFunctions>>` | `ListItemFunctionsByIds` | leere Liste: Bedarf nur aus den Bedarfszeilen |
| `IDispositionNames` | `GetCustomersAsync(ids) : Task<IReadOnlyList<DispoCustomer>>` (`Id, Name, Priority, AddressId`) · `GetAddressesAsync(ids) : Task<IReadOnlyList<DispoAddress>>` (`Id, Name, City`) · `GetDossiersAsync(ids) : Task<IReadOnlyList<DispoDossier>>` (`Id, Number, IsActive`) · `GetUserAsync(Guid userId) : Task<DispoUser?>` (`Id, DisplayName, DepartmentId, Phone, Email`) · `GetDepartmentsAsync() : Task<IReadOnlyList<DispoDepartment>>` (`Id, Number, Name, IsSchedulingDepartment`) | `ListCustomerOptionsByIds`, `ListAddressOptionsByIds`, `GetDossierSummaries`, `GetUserOption` + `ListUserContactsByIds`, `ListDepartmentOptions(IncludeDeleted: true)` | leere Listen bzw. `null`: Namen bleiben leer; ohne Dossier-Angabe gilt jede Etappe als «Dossier aktiv» |
| `ISmsDispatch`, `IMobilePaperTransfer` | je `SendAsync(Guid taskId, Guid? assignmentId) : Task<Result>` | – (D8) | Fehler `…unavailable`; Knöpfe ausgeblendet |

Datensätze der Ports: `DispoTask` und `DispoAssignment` tragen dieselben Felder wie
`SchedulableTaskDto` und `OrderTaskAssignmentDto` (mit G-1), `DispoTaskDetail` die Felder aus 8.3,
`DispoScheduling`/`DispoScheduledResource` die Felder von `TaskScheduling`/`ScheduledResource`,
`DispoBusy` die von `BusyResourceDto`, `DispoAgencyAssignment` die von `AgencyAssignmentDto` (mit
G-5), `DispoPaper(byte[] Content, string FileName)`; `DispoPaperKind { OrderSlip, DeliveryNote }`.
Alle im Namensraum `Helios.Modules.Disposition.Application.Common.Ports`.

Fähigkeiten: `GetBoardCapabilities : IQuery<BoardCapabilitiesDto>` mit
`BoardCapabilitiesDto(bool Orders, bool Resources, bool Names, bool Proposal, bool Sms, bool MobileTransfer, bool LeaveTypesVisible)`,
Route `GET api/v1/disposition/board/capabilities` (D2 legt die Route an, D1 die Abfrage).

Zulieferungen: `ListBoardStaff` (6.3) in `…Employee.Application/Board/BoardStaffQueries.cs`;
`ListItemFunctionsByIds` (6.3).

Registrierung (Zeilen im Bericht): `services.TryAddScoped<IPort, UnavailablePort>();` je Port im
Modul; `services.Replace(ServiceDescriptor.Scoped<IPort, XAdapter>());` im Block `Disposition` von
`AddHeliosIntegration`.

### 8.3 Signaturen D2 (Tafel-Server und Ergänzungen im Auftrag)

Im Auftrag (`…Order.Application/Integration/Board/SchedulingBoardQueries.cs`, nur Anmeldung, ohne
Route):

```csharp
public sealed record ListUntimedSchedulableTasks(DateOnly UpTo, Guid? SchedulingDepartmentId, int Limit) : IQuery<IReadOnlyList<SchedulableTaskDto>>;
public sealed record GetSchedulingTaskDetails(IReadOnlyList<Guid> TaskIds) : IQuery<IReadOnlyList<SchedulingTaskDetailDto>>;
public sealed record SchedulingTaskDetailDto
{
    Guid TaskId; Guid OrderId; int OrderNumber; int TaskNumber; string TaskName; Guid? OrderAddressId; string CustomerReference;
    Guid? SourceOrderId; int? SourceOrderNumber; Guid? SourceDossierId;                    // «Kopie von»
    string DateTimeText; string Volume; string HeavyItems; string AuxiliaryMaterial; string Assembly; string Packing; string Instructions;
    IReadOnlyList<SchedulingTaskAddressDto> Addresses;       // SortOrder, Kind, Company, Name, FirstName, Street, Zip, City, CountryId, Floor
    IReadOnlyList<SchedulingServicePositionDto> ServicePositions;   // ItemId, Quantity – nur Positionen der Artikelgruppen-Art 2, nicht gelöscht
}
```

In der Disposition (`…Application/Board/`):

| Name und Signatur | Recht | Route (`api/v1/disposition/board`) |
|---|---|---|
| `GetBoard(DateOnly Date, Guid DepartmentId, int Days = 1) : IQuery<BoardDto>` (Days 1 oder 7) | `…board.view`; fremder Bereich nur Administrator | `GET ?date=&departmentId=&days=` |
| `SaveTaskScheduling(Guid TaskId, uint Version, BoardTaskChange Change, bool AcceptConflicts) : ICommand<TaskSchedulingSaved>` | `…board.edit` | `POST tasks/{taskId}/scheduling` |
| `SetTasksState(IReadOnlyList<BoardTaskRef> Tasks, BoardTaskMode Mode) : ICommand<IReadOnlyList<TaskStateResult>>` («Auftrag disponieren», «Auftragsstatus zurücksetzen»; je Etappe ein eigener Aufruf des Auftrags, Ergebnis je Etappe) | `…board.edit` | `POST tasks/state` |
| `CheckBoardConflicts(Guid TaskId, DateOnly DateFrom, DateOnly? DateTo, IReadOnlyList<BoardResourceChange> Resources) : IQuery<IReadOnlyList<BoardConflictDto>>` | `…board.view` | `POST conflicts` |

```csharp
public enum BoardTaskMode { Reset = 0, Temporary = 1, Locked = 2 }
public sealed record BoardTaskChange(BoardTaskMode Mode, DateOnly DateFrom, DateOnly? DateTo,
    TimeOnly? DepotTimeFrom, TimeOnly? DepotTimeTo, TimeOnly? CustomerTimeFrom, TimeOnly? CustomerTimeTo,
    Guid? DispoLocationId, int TransferStatus, bool IsOpportunitySlip, IReadOnlyList<BoardResourceChange> Resources);
public sealed record BoardResourceChange(int ResourceKind, Guid ResourceId, Guid? FunctionId, TimeOnly? TimeFrom, TimeOnly? TimeTo,
    bool IsLeader, bool IsNotified, int SmsStatus, string? SmsRemarks, string? Mobile, Guid? LocationId);
public sealed record BoardConflictDto(int ResourceKind, Guid ResourceId, string Kind /* absence_full_day, absence, assignment, agency_period, inactive */,
    DateOnly Date, TimeOnly? TimeFrom, TimeOnly? TimeTo, Guid? OtherTaskId, string Text);
public sealed record TaskSchedulingSaved(IReadOnlyList<BoardConflictDto> Conflicts);   // gespeichert; bestätigte Konflikte zur Anzeige
public sealed record BoardTaskRef(Guid TaskId, uint Version);
public sealed record TaskStateResult(Guid TaskId, bool Succeeded, string? Message);
```

Ablauf `SaveTaskScheduling`: Recht → Etappe und Tag über den Port lesen (Bereich prüfen, R-09;
Zustand `Beyond` ablehnen, R-12) → Regeln R-13 bis R-15, R-19, R-25 → `BoardConflicts.Check`; bei
Konflikten ohne `AcceptConflicts` (oder bei `ConflictPolicy = Block`) Fehler
`disposition.board.conflicts` mit der Liste → `ApplyAsync`. Regelnamen: `disposition.board.locked`,
`.beyond`, `.function_required`, `.leader_single`, `.time_window`, `.lock_incomplete`,
`.duplicate_resource`, `.conflicts`, `.department_not_allowed`. Fehler des Auftrags (veraltete
Versionsmarke, Abschlussdatum des Dossiers) gehen unverändert an die Oberfläche.

### 8.4 Signaturen D3 (Tafel-Oberfläche) und Vorschlag für die Tafel in React

Keine neue Abhängigkeit: Ziehen und Fallenlassen mit den Zeiger-Ereignissen des Browsers
(`pointerdown`/`pointermove`/`pointerup` mit `setPointerCapture`), Raster mit CSS Grid und
`position: sticky`, Tastatur als gleichwertiger Weg. Eine Bibliothek ist nicht nötig (siehe
Frage 7 nur für den Fall sehr grosser Bereiche).

Dateien: `board/SchedulingScreen.tsx` (Standard-Export, Schlüssel `Scheduling` in `screens.tsx`),
`board/BoardToolbar.tsx`, `board/TaskGrid.tsx`, `board/ResourceTabs.tsx`, `board/UntimedList.tsx`,
`board/TaskDetailPanel.tsx`, `board/BoardLegend.tsx`, `board/WeekView.tsx`,
`board/dialogs/TaskTimeDialog.tsx`, `board/dialogs/SetTimeDialog.tsx`,
`board/dialogs/ConflictDialog.tsx`, `board/useBoardDraft.ts` (Entwurf je Etappe, geändert-Marke,
Verwerfen), `board/boardColors.ts`, `board/useBoardSettings.ts` (`localStorage`).
Gemeinsam für D3 und D4 (`timeline/`, gehört D3):

```ts
export type TimeScale = { unitMinutes: 15 | 30 | 60 | 180 | 360 | 720; pxPerUnit: number };
export function useTimeScale(initialUnit: number): { scale: TimeScale; zoomIn(): void; zoomOut(): void };
export function TimeAxis(props: { date: string; scale: TimeScale }): JSX.Element;            // Kopf mit Datum, Skala, Plus/Minus
export function TimeBar(props: { from: string | null; to: string | null; scale: TimeScale; tone: string; label?: string;
  hatched?: boolean; title?: string; onPointerDown?: (e: React.PointerEvent) => void }): JSX.Element;
export function minutesToX(minutes: number, scale: TimeScale): number;
export function snapMinutes(minutes: number, step?: number): number;                         // Vorgabe 15
```

Anordnung (alles am Ort des Originals, 2.1):

| Ort | Original | Nachbau |
|---|---|---|
| Leiste oben | Optionen · Datum mit ◀ ▶ · Bereich · Disponieren · Manuelles disponieren | gleich; neu rechts neben dem Datum ein Umschalter «Tag / Woche» (`Segmented`); Speichern und Drucken in der Werkzeugleiste des Rahmens (Ctrl+S, Ctrl+P) |
| Links | Legende, einklappbar | gleich, Zustand in `useBoardSettings` |
| Mitte oben | Etappen: Zeilenkopf, «Mobil transfer», «GS», Zeitspalte | gleich; Zeilenkopf einzeilig «Nr.-Etappe, Kunde (Priorität), Ort», ganzer Text beim Darüberfahren; Balken farbig nach R-06, mit Zähler der Zuteilungen und Zeichen für Leiter, «geändert» und Fehlmenge |
| Mitte unten | Reiter Mitarbeiter (fix), Fahrzeug (fix), Ressource (temp), Überlappender Auftrag | gleich; je Ressource Balken der Einsätze (Farbe der Etappe), Ausfälle (grau, Kürzel bzw. «Ausfall», R-31), «Einsatz in Auftrag» (Wünsche schraffiert); Partnerbereich als eingeklappbare Gruppe statt Trennzeile; Suchfeld über der Liste (neu) |
| Rechts | Auftragsausführung: Schloss, Tmp, Bestellung; Zuteilungen; Transfer; SMS | gleich; Bedarf als Zeilen «Funktion: zugeteilt / verlangt» mit Fehlmenge; Konflikte je Zuteilung als Warnzeichen mit Text |

Bedienung: (1) Ressource (oder mehrere, mit Umschalt- und Ctrl-Taste gewählt) ziehen und auf
Etappenzeile, Balken oder Detailspalte fallen lassen; während des Ziehens sind zulässige Ziele
hervorgehoben, gesperrte zeigen den Grund (R-10). (2) Balken einer Etappe waagrecht ziehen oder an
den Enden dehnen (Raster 15 Minuten): ändert die Depot-Zeit; die Kundenzeit wandert um gleich viel
mit, Feineinstellung im Dialog «Ausführungszeit» (neu gegenüber dem Original, das Balken nicht
ziehen lässt, laut A11 3.6). (3) Wochenansicht: sieben Tagesspalten; oben je Etappe ein Kärtchen
im Tag, unten je Ressource Kärtchen ihrer Einsätze und Ausfälle; ein Etappen-Kärtchen auf einen
anderen Tag ziehen verschiebt die Etappe (5.2), eine Ressource auf ein Etappen-Kärtchen ziehen
teilt zu. (4) Tastatur: Pfeile wählen Zeile und Balken, Eingabe öffnet die Detailspalte, «Z» teilt
die gewählte Ressource der gewählten Etappe zu, Entf entfernt. (5) Nach dem Speichern lädt die
Tafel die betroffenen Etappen neu; bei veralteter Versionsmarke zeigt sie die Meldung des Auftrags
und bietet «neu laden» an.

Masse (`H/docs/geschaeft/_auftrag-bau.md`, «kompakt, nichts überlappt»): bei 1280 × 760 Legende
176 px (eingeklappt 28), Detailspalte 360 px (eingeklappt 28), Mitte mindestens 716 px, davon
Zeilenkopf 200 px (`OrderRowHeaderWidth`, `XS:176`), «Mobil transfer» und «GS» je 28 px, Zeitspalte
mindestens 460 px; bei 30 Minuten je Schritt 12 px = 576 px Tagesbreite mit waagrechtem Rollen in
der Zeitspalte allein. Zeilenhöhe 24 px; lange Listen werden nur im sichtbaren Ausschnitt
gezeichnet (eigene Fenstertechnik in `TaskGrid` und `ResourceTabs`, keine Bibliothek).

### 8.5 Signaturen D4, D5, D6

D4 (`…Application/Planning/`, Routen `api/v1/disposition/planning`):

```csharp
public sealed record GetPlanning(DateOnly From, DateOnly To, Guid DepartmentId, int? OrderStatus = null) : IQuery<PlanningDto>;   // GET ?from=&to=&departmentId=&orderStatus=   Recht disposition.planning.view
public sealed record GetPlanningDayParts(DateOnly From, DateOnly To, Guid DepartmentId) : IQuery<IReadOnlyList<PlanningDayPartsDto>>;   // GET day-parts   nur Anmeldung
public sealed record PlanningDto(IReadOnlyList<BoardTaskDto> Tasks, IReadOnlyList<BoardTaskDto> UntimedTasks,
    IReadOnlyList<PlanningFunctionRowDto> Functions, IReadOnlyList<PlanningDeductionDto> Deductions, IReadOnlyList<PlanningDayPartsDto> DayParts, int StartUnitMinutes);
public sealed record PlanningFunctionRowDto(Guid FunctionId, string Name, bool IsForVehicles, decimal Available, IReadOnlyList<PlanningDayDto> Days);
public sealed record PlanningDayDto(DateOnly Date, IReadOnlyList<PlanningRunDto> Runs);      // zusammengefasste Schritte gleicher Restmenge
public sealed record PlanningRunDto(TimeOnly From, TimeOnly To, decimal Rest, int Band /* 1 bis 7, R-32 */);
public sealed record PlanningDeductionDto(Guid FunctionId, DateOnly Date, TimeOnly? TimeFrom, TimeOnly? TimeTo, decimal Quantity);
public sealed record PlanningDayPartsDto(DateOnly Date, IReadOnlyList<PlanningColumnDto> Columns);   // Personen, Fahrzeuge, je Funktion
public sealed record PlanningColumnDto(string Key /* persons, vehicles, <FunctionId> */, decimal Night, decimal Morning, decimal Afternoon, decimal Evening);
```

Verfügbare Menge je Funktion: aktive Mitarbeiter des Bereichs, jeder bei der Funktion seiner
höchsten Punktzahl gezählt; Fahrzeuge je Fahrzeugtyp (laut A12 2.2; die Prozeduren
`usp_EMPL_GetFunctionAvailable`, `usp_EMPL_GetFunctionNotAvailable`,
`usp_EMPL_GetTempResourceFunctionAvailable`, `usp_VEHI_GetFunction*Available` liest D4 vor dem
Bau). Spalten der Übersicht: Personen, Fahrzeuge und alle aktiven Funktionen mit Bedarf im
Zeitraum (Original: 17 fest eingetragene Funktionen, `XPL:207-225`). Oberfläche:
`planning/PlanningScreen.tsx` (Schlüssel `Planning`), Reiter «Allgemein» und «weitere Angaben»,
Menü «Ansicht» als `Segmented`/Schalter in der Leiste.

D5 (`…Application/AgencyOrders/`, Routen `api/v1/disposition/agency-orders`):

| Name und Signatur | Recht | Route |
|---|---|---|
| `ListAgencyOrders(DateOnly Date, Guid DepartmentId) : IQuery<IReadOnlyList<AgencyOrderRowDto>>` mit `(Guid? Id, Guid AgencyId, string AgencyName, string? SendTime, int Status, string SendNote, bool CanReceiveOrders, uint? Version)` | `…agencyorders.view` | `GET ?date=&departmentId=` |
| `GetAgencyOrderDetail(Guid AgencyId, DateOnly Date, Guid DepartmentId) : IQuery<AgencyOrderDetailDto>` mit `Remarks`, `Resources` (`Number, Name, TimeFrom, Duration, DossierNumber, OrderLabel, Remarks, ResourceKind`), `Papers` (`TaskId, OrderId, Label, IsIncluded`) | `…view` | `GET detail?agencyId=&date=&departmentId=` |
| `SaveAgencyOrder(Guid AgencyId, DateOnly Date, Guid DepartmentId, uint? Version, string Remarks, IReadOnlyList<Guid> IncludedTaskIds) : ICommand<Guid>` | `…edit` | `PUT` |
| `BuildAgencyOrderPdf(Guid AgencyId, DateOnly Date, Guid DepartmentId) : IQuery<AgencyOrderPdf>` mit `(byte[] Content, string FileName, int PageCount)` | `…view` | `GET pdf?…` |
| `SendAgencyOrder(Guid AgencyId, DateOnly Date, Guid DepartmentId, uint? Version) : ICommand<AgencyOrderSent>` mit `(Guid Id, int Status, string SendNote, IReadOnlyList<string> Warnings)` | `…edit` | `POST send` |

Aggregat `AgencyOrder` mit `Create`, `ChangeRemarks`, `SetPapers`, `MarkSent(at, userId)`,
`MarkFailed(text)`; Repository `IAgencyOrderRepository` (`FindAsync(agencyId, date, departmentId)`,
`ListByDayAsync(date, departmentId)`). Oberfläche `agencyorders/AgencyOrderScreen.tsx` (Schlüssel
`TmpResourceGroupSendOrder`). Übernahme: Befehle `agency-orders`, `agency-order-papers`,
`agency-order-links` (7).

D6 (`…Application/Printing/`, Routen `api/v1/disposition/print`):

```csharp
public enum DispositionListKind { ProposalAll = 1, DefinitiveDay = 2, OrderList = 3, ProposalUntimed = 4, ProposalTimed = 5,
    Wishes = 6, LoadUnload = 7, DefinitiveByEmployee = 8, DefinitiveByResourceDay = 9 }   // Nummern wie DL:45-97
public sealed record BuildDispositionList(DispositionListKind Kind, DateOnly Date, DateOnly? DateTo, Guid DepartmentId, Guid? StaffMemberId = null)
    : IQuery<DispositionListPdf>;                                                         // GET {kind}?date=&dateTo=&departmentId=&staffMemberId=   Recht disposition.board.view (OrderList: auch disposition.planning.view)
public sealed record DispositionListPdf(byte[] Content, string FileName, int PageCount);
```

Oberfläche: `print/PrintListDialog.tsx` (Auswahl in der Reihenfolge des Originals: 1, 5, 4, 2, 8,
9, 6, 7, 3), `print/DateRangeDialog.tsx`; D3 und D4 öffnen den Dialog über
`openDispositionPrint(props: { date: string; departmentId: string; preset?: number })` aus
`print/index.ts`.

---

## 9. Weggelassen und Abweichungen

### 9.1 Weggelassen, weil unnötig (Stil Register Abschnitt D)

| Nr. | Bereich | Was das Original hat | Grund |
|---|---|---|---|
| W-01 | Disposition | Menüpunkte Rückgängig, Widerrufen, Ausschneiden, Kopieren, Einfügen, Löschen, Alle auswählen, Editor öffnen; Menü «Ansicht» | ohne Wirkung in dieser Maske (2.1) |
| W-02 | Disposition | Auslagern der drei Ressourcen-Reiter in eigene Fenster (Optionen «Fenster», 15 Parameter für Lage und Grösse, `XS:185-199`) | im Browser ohne Entsprechung; ersetzt durch einklappbare Bereiche und verstellbare Teilung |
| W-03 | Disposition | Spalte «Σ p.M.» und die Berechnung der Monatsstunden je Ressource | nie angezeigt (2.6) |
| W-04 | Disposition | Legendeneinträge Wochenauftrag, Monatsauftrag, Gelegenheit, Gesperrt (99) | nie erreicht (2.3) |
| W-05 | Disposition, Planung | Rohdaten-Protokolle bei jedem Laden und Speichern; globale Hilfstabelle; Unterdrückung von sechs Triggern beim Speichern | Technik des Originals; Nachvollziehbarkeit über die Änderungsangaben des Auftrags |
| W-06 | Disposition | Gantt-Tafel, Transport-Tafel mit Karte, Push-Benachrichtigung, `xsPlanningExtManager`, Prozedur-Varianten | für diese Firma nicht eingerichtet (2.6) |
| W-07 | Agentur Bestellung | «Neu», «Löschen», Löschen einer Ressourcenzeile | tot (2.5) |
| W-08 | Planung | Liste der 17 fest eingetragenen Funktionen; unsichtbares Feld Sparte | Spalten aus den Daten (8.5); Spartenfilter in der Prozedur auskommentiert |
| W-09 | alle | Tagesnotizen, Sperrtage, Erfassen von Absenzen in der Tafel | im Original nicht vorhanden; Absenzen erfasst die Maske Mitarbeiter bzw. Fahrzeug |

### 9.2 Abweichungen und Berichtigungen (Stil Register Abschnitt A)

| Nr. | Bereich | Original | Nachbau |
|---|---|---|---|
| N-01 | Disposition, Speichern | ganzer Tag in einem Zug, letzter gewinnt (F-02) | je Etappe ein Befehl mit Versionsmarke; Teilerfolg je Etappe sichtbar; Rückfrage bei ungespeicherten Änderungen |
| N-02 | Disposition, Status | Zurücksetzen senkt rückgemeldete und verrechnete Etappen und Köpfe (F-01) | ab Status 30 keine Änderung in der Tafel (Reg. A-084) |
| N-03 | Disposition, mehrtägige Etappen | nur am ersten Tag sichtbar (F-03) | an jedem Tag ihres Zeitraums sichtbar |
| N-04 | Disposition, Funktion | Zuteilung ohne Funktion wird still verworfen | Vorschlag der Hauptfunktion; Speichern ohne Funktion mit Meldung abgelehnt |
| N-05 | Disposition, Konflikte | Absenz und Doppelbelegung nur sichtbar; die Sperre für Absenzen ist toter Code | Warnung mit Bestätigung, umstellbar auf Sperre (R-24, Frage 3); Wünsche zählen mit (R-23) |
| N-06 | Disposition, offene Etappe | Zuteilungen und Zeitänderungen an Etappen ohne Schloss und «Tmp» gehen beim Speichern still verloren | Hinweis vor dem Speichern; Zeit- und Tagesänderung setzen «Tmp» (R-17, R-18) |
| N-07 | Disposition, Laden | Tafel bleibt nach dem Öffnen leer | lädt sofort den Ist-Stand |
| N-08 | Disposition, Bedienung | Balken lassen sich nicht ziehen; nur Tagesansicht | Balken ziehen und dehnen; Wochenansicht; Zuteilung zwischen Etappen verschieben; «Zuteilungen übernehmen von …» |
| N-09 | Disposition, Partnerbereich | fest 4 ↔ 58; Trennzeile mit Pseudo-Schlüssel | Einstellung; Gruppe in der Liste |
| N-10 | Disposition, Absenzart | Kürzel der Absenzart (u. a. Krankheit, Unfall) für jeden Disponenten sichtbar | nur für Berechtigte, sonst «Ausfall» (Reg. C-032, Frage 1) |
| N-11 | Agentur Bestellung | Versand über Outlook oder SMTP vom Arbeitsplatz; Prüfung auf bestehende Bestellung ohne Bereich; Laden verbraucht Ids (F-07, F-08) | Versand über den Server; eindeutig je Agentur, Tag und Bereich; Lesen ohne Nebenwirkung; Verweis der Zuteilungen auf die Bestellung beim Senden gesetzt |
| N-12 | Planung | Rechnung im Client; Lücke in den Farbstufen (F-09); mögliche Doppelzählung (F-10); Bereich des Benutzers in der Mitarbeiterliste (F-11) | Rechnung auf dem Server als reine Funktion; lückenlose Stufen; Bedarf nur nicht gesperrter Etappen; gewählter Bereich |
| N-13 | Disposition, Ansichtseinstellungen | Parameter des Contexts | im Browser je Benutzer (3.1) |

---

## 10. Fragen an den Auftraggeber

1. **Absenzart in der Tafel.** Im Original sieht jeder Disponent in der Tafel die Art der Absenz
   als Kürzel (Ferien, Militär, krank, Unfall usw.). Nach Reg. C-032 sieht den Grund heute nur ein
   Administrator. Sollen Disponenten (Recht `disposition.board.view`) die Art sehen: alle Arten,
   nur die unheiklen (Ferien, Militär, Kompensation, Weiterbildung) oder keine? Bis zur Antwort:
   nur Administratoren, sonst «Ausfall».
2. **SMS und mobiles Arbeitspapier.** Sollen der SMS-Versand an Mitarbeiter (mit Antworten) und
   die Übertragung der Etappen an das Tablet («Mobil transfer») im neuen System weiterlaufen? Wenn
   ja: Über welchen Anbieter bzw. welche bestehende Anwendung, und sollen die bisherigen
   SMS-Protokolle (rund 250'000 Zeilen) übernommen werden? Bis zur Antwort bleiben die Felder
   sichtbar, die Knöpfe ausgeblendet.
3. **Konflikte.** Soll die Tafel bei Absenz oder Doppelbelegung nur warnen (wie heute sichtbar,
   aber ohne Sperre) oder die Zuteilung verweigern? Vorgabe: warnen mit Bestätigung.
4. **Planung, Restmenge.** Soll der Bedarf bereits disponierter Etappen in der Restmenge weiter
   zusätzlich zu ihren tatsächlichen Zuteilungen abgezogen werden (heutiges Verhalten, vermutlich
   doppelt), oder nur einmal? Vorgabe: einmal.
5. **Partnerbereich.** Die Kopplung zweier Dispositionsbereiche (heute fest die Bereiche mit den
   alten Schlüsseln 4 und 58) zeigt die Ressourcen des einen in der Tafel des anderen. Gilt diese
   Kopplung weiter, und gibt es weitere Paare?
6. **Besetzungsvorschlag.** Arbeitet die Disposition im Alltag mit «Disponieren» (automatischer
   Vorschlag) oder mit «Manuelles disponieren»? Der Vorschlag ist der grösste Einzelteil (5.9).
   Wird er gebraucht, folgt er als eigenes Paket nach vollständiger Lektüre der Prozedur; die
   Tafel ist vorher schon im manuellen Modus nutzbar.
7. **Bibliothek (nur bei Bedarf).** Die Tafel kommt ohne neue Abhängigkeit aus. Sollte sich bei
   der Abnahme zeigen, dass Bereiche mit mehreren hundert Ressourcen im Wochenraster zu träge
   sind, wäre eine Bibliothek für das Zeichnen langer Listen (`@tanstack/react-virtual`) die
   Alternative zur eigenen Fenstertechnik. Kein Entscheid nötig, solange das nicht eintritt.

Offen geblieben (kein Entscheid des Auftraggebers, beim Bau nachzulesen): die Spalten der neun
Drucklisten (Rümpfe von `usp_ORDE_LL_SchedulingDone`, `…DoneEmployee`,
`…LoadCityUnloadCity`, `…OrderList`, `usp_ORDE_LL_WishResourceList`,
`usp_ORDE_LL_InitOrderTaskResourceList` nicht gelesen; Vorlagen `.lst` liegen nicht vor); der
Vorschlagsteil von `usp_ORDE_Scheduling` (Zeilen 546 bis 6639 nicht gelesen); die fünf
Mengen-Prozeduren der Planung (nur laut A12); `xsPlanningManager.cs` ausserhalb der Zeilen 1302
bis 1392; die Speicherung der Ansichtsparameter je Benutzer im Original; die Dienste für SMS und
mobiles Arbeitspapier (liegen nicht vor).
