# Auftrag für den Bau eines Pakets der Geschäftsmasken (Offerte, Dossier, Auftrag)

Helios ERP V2 ist der Nachbau des ERP «XS:Dispo»: .NET 9, C# 13, EF Core 9 mit PostgreSQL,
MediatR, FluentValidation, FluentResults; Oberfläche React 19, TypeScript, TanStack Query 5,
Tailwind 4. Repo: `C:\Users\M Konrad\Desktop\Development\XS Analyzer\helios-erp-v2`.

Die drei Geschäftsmasken werden in Wellen gebaut; in jeder Welle arbeiten mehrere Agenten
gleichzeitig, jeder an einem Paket in eigenen Ordnern. Du baust das Paket, das dein Auftrag nennt.

## Zuerst lesen (verbindlich)

1. Den Entwurf deiner Maske: `docs/geschaeft/offerte-entwurf.md`, `dossier-entwurf.md` oder
   `auftrag-entwurf.md` – vollständig die Abschnitte 3 (Datenmodell), 4 (Regeln), 5 (Abläufe)
   und 8 (Baupakete; dein Paket und die Signaturen der anderen Pakete), den Rest soweit nötig.
2. `docs/geschaeft/geschaeftskern-vertrag.md` – er geht dem Entwurf vor, wo sie sich
   widersprechen. Besonders: Abschnitt 1 (Mechanik zwischen Modulen), 2 (Schnittstellen),
   3 (gemeinsame Datentypen), 4 (Rechenkern), 6 (Wellen).
3. Wie eine Maske im Projekt gebaut wird: `docs/masken/_auftrag-maske.md` (Abschnitt «Was zu
   einer Maske gehört») und als Vorbild eine gebaute Maske mit Unterzeilen, z. B. das Fahrzeug
   (`src/Modules/Helios.Modules.Employee/**/Vehicles/`, `web/src/features/employee/vehicles/`)
   oder das Kalkulationsschema (`src/Modules/Helios.Modules.Quotation/**/CalculationTemplates/`).
4. Oberfläche: `docs/gestaltung/gestaltungsgrundlage.md` und die Bausteine unter
   `web/src/components/ui/` (Pflicht für jede neue Maske; keine örtlichen Kopien von
   Werkzeugleiste, Feld, Label usw.). Formatierte Texte über `web/src/components/richtext/`
   (`docs/druck/formatierte-texte.md`). Druck über `docs/druck/druckgrundlage.md`.
5. Grundsätze und Entscheide: `docs/abweichungen-vom-original.md` (Abschnitt C enthält die
   Entscheide des Auftraggebers; sie gelten).

## Bereits gebaut, darauf baust du auf

- Gemeinsame Datentypen `Helios.Shared.Application/Business/`, Rechenkern
  `Helios.Shared.Domain.Pricing`, Integrationsgerüst `src/Helios.Api/Integration/` mit dem
  Muster für Ports, Ersatz-Umsetzung und Adapter (Anleitung in Abschnitt 1 des Vertrags und im
  Code), Druckdokument `Helios.Shared.Application/Printing/` mit `IPdfRenderer`,
  Platzhalter `Helios.Shared.Domain.Text.RichTextPlaceholders`.
- Auswahlabfragen der Stammdaten (nur Anmeldung): Kunden, Adressen (auch gebündelt nach Ids),
  Benutzer (`ListUserOptions`, nach Ids), Artikel (mit Sprache), Preisfindung `FindItemPrice`,
  Preislisten, Wechselkurs am Stichtag `GetExchangeRate`, Vorgaben der Preisliste
  `GetCompanyPricingDefaults`, Textblöcke, Verträge, Mailtexte, Druckvorlagen, Dokumente,
  Kalkulationsschemas mit `QuotationCalculationPlan`, Projektchecklisten, Mitarbeiter, Fahrzeuge,
  Agentur-Ressourcen. Lies die Signaturen im Code nach, rate sie nicht.
- Rahmen: `ScreenProps` mit `request` und `openScreen`, Hook `useScreenRequest`
  (`web/src/app/useScreenRequest.ts`).

## Stand nach Welle 1 (25.11.2026)

Gebaut, eingetragen und gegen die Datenbank migriert: Offerte O1–O4 (Maske «Offerte» unter
Geschäft), Dossier D1, D2, D5, D6-Checkliste (Maske «Dossier»), Auftrag A1, A2 (ohne Maske),
Mailversand `IMailSender` (`AddHeliosMail`, ohne Server nur Aufzeichnung), Hintergrunddienste
`IBackgroundRunner` (Mandant und Systembenutzer `system:<job>`), Maske «Drucklayout» mit
`GetEffectivePrintLayout(TemplateId?, DepartmentId?)` und `.ApplyTo(document)`, PDF über
`IPdfRenderer`. Die gemeinsamen Dateien (`DependencyInjection.cs` der Module,
`IntegrationRegistration.cs`, `MenuCatalog.cs`, `screens.tsx`, `offerTabRegistry.ts`) enthalten
die Zeilen aller Welle-1-Pakete – lies sie, bevor du deine Zeilen nennst.

Benutzer-Kennzeichen: `IsFieldStaff` ist «Aussendienst» (im Original irreführend `IsUserAway`),
nicht «abwesend». Gebündelte Abfragen: `ListCustomerOptionsByIds`, `ListAddressOptionsByIds`,
`ListUserOptionsByIds`, `GetUserOption` (je höchstens 200 Ids).

## Stand nach Welle 2 (25.11.2026)

Zusätzlich gebaut, eingetragen und migriert: Offerte O5 (Mail, Nachfassen mit `OfferFollowUpWorker`),
O6 (Übernahme `offers`, `offer-positions`, `offer-calculations`), O7 (Übergabe: `GetOfferSnapshot`,
`GetOfferSummaries`, `SearchOfferOptions`, `MarkOfferOrdered`, `ReleaseOfferOrder`,
`AssignOfferCustomer`, `IOfferDeletionGuard`; Port P-8 `IOfferDossierDirectory` und
`IOfferAddresseeNames` mit Ersatz-Umsetzung); Dossier D3 (Aufträge im Dossier, Port P-3
`IDossierOrderGateway` mit Ersatz-Umsetzung), D4 (Abschluss, `GetDossierCapabilities`,
`GetDossierSummaries`, `FindDossiersByQuotation`, Port P-5 `IDossierClosingFacts`), D6
(Auftragsteil der Oberfläche); Auftrag A3 (Kopf, `OrderAccessGuard`, Angebote nach Vertrag 2.4;
Ports P-1/P-2 mit Ersatz-Umsetzung), A4 (Etappen, Positionen, Neuberechnung), A5 (Maske «Auftrag»
im Menü), A8 (Übernahme `orders` … `order-links`). Kontaktangaben der Benutzer für Dokumente:
`ListUserContactsByIds` (Reg. C-051). Schreibweise der Auftragsnummer in der Oberfläche:
`web/src/lib/orderNumber.ts` (`formatOrderNumber`, «300-00001»). Die Ersatz-Umsetzungen der
Verbund-Ports (P-1 bis P-8) ersetzt Welle 3 durch Adapter.

Achtung beim ersten Controller eines Moduls: Der Host antwortet 404, bis
`src/Helios.Api/obj/Debug/net9.0/Helios.Api.MvcApplicationPartsAssemblyInfo.*` neu erzeugt ist
(zentral erledigt, nur zur Kenntnis).

## Oberfläche: kompakt, nichts überlappt (Auftraggeber, 25.11.2026)

Wörtlich: «schaue, dass alles passt, kompakt, die Texte dürfen nicht überlappen». Und: Masken
öffnet man wie im Original über das Menü oben, nicht über eine Liste auf der Startseite.

1. Listen (Trefferlisten, reine Anzeige-Tabellen) mit `Table singleLine`: eine Zeile je Eintrag,
   kurze Spalten mit fester, knapper Breite (Nr., Datum, Ja/Nein, Kennzeichen), Namen bekommen den
   Rest. Den ganzen Text eines gekürzten Eintrags zeigt der Rahmen beim Darüberfahren von selbst.
2. Kein Auswahlfeld schmaler als sein üblicher Inhalt; zwei Felder in einer Zeile nur, wenn beide
   bei 1280 px Breite ihren Inhalt zeigen. Beschriftung und Feld bleiben beim Umbruch zusammen
   (gemeinsamer Behälter).
3. Kennzeichen-Raster mit `@container` (Vorbild Adresse: drei Spalten nur, wenn sie Platz haben).
4. In Eingabetabellen bekommt die Bezeichnung den Platz; Kästchen-Spalten sind schmal (`w-14`).
5. Prüfe deine Maske im Kopf bei 1280 × 760 und 1440 × 900 (ohne Browser: rechne die Breiten
   nach). Angesehen und automatisch geprüft wird zentral.

## Stand nach Welle 4 und Welle 5: Disposition (26.11.2026)

Welle 4 (Übernahme der Altdaten) ist abgeschlossen: Die lokale Datenbank trägt die Offerten ab
2020, alle Dossiers und alle Aufträge des Altsystems (Reg. A-088). Listen müssen mit sehr vielen
Zeilen umgehen: immer auf dem Server suchen und blättern, einzeilige Tabellen (`Table singleLine`).

Welle 5 baut die Masken «Disposition», «Planung» und «Agentur Bestellung» im Modul
`Helios.Modules.Disposition` nach `docs/geschaeft/disposition-entwurf.md` (Pakete D1 bis D6,
Abschnitt 8; Signaturen 8.2 bis 8.5). Für diese Welle gilt dieser Auftrag sinngemäss: «der
Entwurf deiner Maske» ist `disposition-entwurf.md`; der Vertrag gilt für die Mechanik zwischen
Modulen (Abschnitt 1 bis 3). Ergänzend:

- Die Fragen 1 bis 6 des Entwurfs sind entschieden bzw. vorläufig entschieden (Reg. C-053 bis
  C-058, Stand 26.11.2026): Disponenten mit `disposition.board.view` sehen die Absenzart wie im
  Original (freie Bemerkungen nur Administratoren); SMS folgt als eigenes Paket über einen
  Anbieter, die Knöpfe bleiben in dieser Welle ausgeblendet, die SMS-Felder der Zuteilung werden
  vollständig mitgeführt; Konflikte warnen mit Bestätigung; Restmenge der Planung zieht den Bedarf
  nur einmal ab; Partnerbereich als Einstellung, vorbelegt mit dem heutigen Paar; kein
  automatischer Besetzungsvorschlag (später Anbindung an ein externes System).
- Paket D2 ändert vier benannte Dateien des Moduls Auftrag (Entwurf 6.2, G-1 bis G-6) und legt die
  neuen Abfragen unter `…Order.Application/Integration/Board/` an; die Tests dazu gehören nach
  `tests/Helios.Modules.Order.Tests/Integration/Board/`. Kein anderes Paket ändert Dateien des
  Auftrags.
- Paket D1 legt die Zulieferungen in den Modulen Mitarbeiter und Artikel an (Entwurf 6.3) und
  testet sie in `tests/Helios.Modules.Employee.Tests/Board/` bzw. `tests/Helios.Modules.Item.Tests/Items/`.
- Rechte: Präfixe `disposition.board`, `disposition.planning`, `disposition.agencyorders` (aus den
  Menüschlüsseln `Scheduling`, `Planning`, `TmpResourceGroupSendOrder`); die Zeilen für
  `MenuCatalog.cs` nennt das Paket im Bericht.
- Die Tafel wird ohne neue Abhängigkeit gebaut (Zeiger-Ereignisse, CSS Grid). Sie muss bei 1280
  und bei 1920 Pixeln Breite benutzbar sein; nichts überlappt, lange Texte enden mit «…».
- Der Auftrags-Import hat die Zuteilungen bereits übernommen; `AgencyOrderId` der Zuteilungen
  trägt der Befehl `order-links` nach, sobald Paket D5 die Bestellungen übernimmt.

### Stand nach Welle 5 (26.11.2026)

Gebaut, eingetragen, migriert und mit den Altdaten geprüft: Masken «Disposition», «Planung» und
«Agentur Bestellung» (Pakete D1 bis D6), neun Drucklisten, Übernahme `agency-orders`. Im Auftrag
neu: `…Order.Application/Integration/Board/` (`ListUntimedSchedulableTasks`,
`GetSchedulingTaskDetails`, `ListSchedulableTasksByIds`), Zusatzfelder der Zuteilung (SMS-Bemerkung,
Mobil, Standort, «benachrichtigt»), `IOrderTaskRepository.Touch` (jede Änderung an Zuteilungen
wechselt die Versionsmarke der Etappe). Regeln der Tafel liegen rein und getestet in
`…Disposition.Domain/Rules/`. Offen aus Welle 5: Auftragsliste nach Erfassungs-/Änderungsdatum,
«Bereich der Etappe» als zweiter Filter der Planung, SMS (D8), Tablet.

## Welle 6: Rückmeldung (26.11.2026)

Welle 6 baut die Maske «Auftragsdetail rückmelden» (Menüschlüssel `PostOrderDetail`) im Modul
`Helios.Modules.Order`, Ordner `Feedback`, nach `docs/geschaeft/rueckmeldung-entwurf.md` (Pakete R1
bis R5, Abschnitt 8; Signaturen 8.2 und 8.3). Für diese Welle gilt dieser Auftrag sinngemäss: «der
Entwurf deiner Maske» ist `rueckmeldung-entwurf.md`. Ergänzend:

- Entscheide des Auftraggebers (Reg. C-059 bis C-063): Die Stunden kommen im Betrieb vom Tablet
  (XOR Mobile); dessen Schnittstelle ist ein späteres Paket – die Andockstelle aus Entwurf 6.4 wird
  vorbereitet, nicht gebaut. Die Erfassung von Hand bleibt als Reiter «Arbeitszeiten» möglich.
  Zuschläge und Spesen entfallen. Keine Freigabe zur Fakturierung (wie heute). Für den Lohn liefert
  Helios nichts. Preisliste und Satz der Amortisation sind Einstellungen der Firma, vorbelegt mit
  den heutigen Werten.
- Fehler des Originals werden berichtigt, ohne Rückfrage (Auftraggeber, 26.11.2026): die 16
  vermuteten Fehler aus Entwurf 4.5 baut jedes Paket nach dem dortigen Vorschlag und belegt die
  Berichtigung mit einem Test.
- Die Disposition (Welle 5) ist gebaut: Zuteilungen ändert die Rückmeldung nur über die
  vorhandenen Befehle des Auftrags; die Zusatzfelder der Zuteilung (SMS, Mobil, Standort,
  «benachrichtigt») bleiben beim Speichern erhalten.
- Die lokale Datenbank trägt 422'000 Etappen und 786'000 Zuteilungen: Suchen immer mit Bereich und
  Zeitraum, auf dem Server geblättert; nenne jeden zusätzlich nötigen Index im Bericht.

### Stand nach Welle 6 (26.11.2026)

Gebaut, eingetragen, migriert und mit den Altdaten geprüft: Maske «Auftragsdetail rückmelden»
(Pakete R1 bis R5), Übernahme `order-task-reports`, `order-position-reports`; `order-report-links`
wartet auf die Rechnungen. Neu im Auftrag: `…Order.Domain/Feedback/`, `…Application/Feedback/`
(`ITaskReportWriter` als Speicherdienst ohne Benutzer für die spätere Tablet-Schnittstelle),
Port `IAmortizationPriceSource`. Bezeichnung von Auftrags- und Etappenstatus in der Oberfläche über
`web/src/lib/orderStatus.ts` (auch die Druck-Status 20, 22, 26).

Aufbau von Masken (Auftraggeber, 26.11.2026): Der Aufbau einer Geschäftsmaske folgt dem Original –
eine Maske, die dort ein einzelner Datensatz mit Suche und Blättern ist, bekommt im Nachbau keine
dauernd sichtbare Liste. Die Maske «Dossier» ist entsprechend umgebaut (Formular links,
Auftrags-Checkliste rechts, Schnellsuche mit aufklappender Trefferliste). Die Stammdaten-Masken
behalten ihre Liste links.

Lokale Datenbank: parallele Abfragen sind abgeschaltet (`scripts/dev-db.ps1`), weil das Starten der
Hilfsprozesse unter Windows jede kurze Abfrage um rund 100 ms verlängert.

## Welle 7: Rechnung und Serienfakturierung (26.11.2026)

Welle 7 baut die Masken «Rechnung» und «Serienfakturierung» im Modul `Helios.Modules.Invoice`
nach `docs/geschaeft/rechnung-entwurf.md` (Pakete R1 bis R8, Abschnitt 8; Signaturen 8.3 bis 8.7).
Für diese Welle gilt dieser Auftrag sinngemäss: «der Entwurf deiner Maske» ist
`rechnung-entwurf.md`. Der Entwurf entstand vor der Rückmeldung und vor einigen Entscheiden;
wo er dem Folgenden widerspricht, gilt das Folgende:

- **Rückmeldung ist gebaut** (Stand nach Welle 6): Dienstleistungs-Positionen einer Rechnung kommen
  aus den rückgemeldeten Stunden je Funktion (Entwurf 4.4; `rueckmeldung-entwurf.md` 6.6), mit dem
  Rückfall auf die Auftragspositionen, wenn keine Rückmeldung besteht. Der Port der Rechnung zur
  Rückmeldung erhält deshalb einen echten Adapter (Paket R7) über Abfragen des Auftrags; fehlt eine
  passende Abfrage, legt R7 sie unter `…Order.Application/Integration/Invoicing/` an (nur lesen,
  gebündelt, höchstens 200 Ids je Aufruf). Mietkonto und Lager sind weiterhin nicht gebaut: dafür
  bleiben Port mit Ersatz-Umsetzung und die Übergangseinstellung aus Entwurf 8.6.
- **Entscheide des Auftraggebers:** Rechnungen werden ab 2020 übernommen, ältere bleiben im
  Altsystem (C-067; die Übernahme kennt `--from-year`, Vorgabe 2020, wie bei den Offerten). Die
  Abacus-Zwischendatenbank bleibt genau so bestehen, in beiden Richtungen (C-070): Paket R8 stellt
  die Übergabesätze so bereit, dass ein späteres Paket sie unverändert in die beiden Tabellen der
  Zwischendatenbank schreiben kann (Feld für Feld wie Entwurf 4.13); das Schreiben in die fremde
  Datenbank selbst baut diese Welle nicht. Fehler des Originals werden berichtigt, ohne Rückfrage,
  je mit einem Test (Entwurf 4.17). Der QR-Code des Zahlteils entsteht mit der Bibliothek QRCoder
  (C-064, freigegeben; steht in `Directory.Packages.props`). Vorläufig gelten C-065, C-066, C-068, C-069.
- **Muster-Rechnung** (vom Auftraggeber geliefert, hier ohne Personendaten beschrieben; massgebend
  für Paket R4 und R3): Seite 1 – Band über die Breite mit dem Schriftzug der Firma (Briefkopf des
  Drucklayouts), darunter mittig eine Adresszeile «Firma - Strasse - PLZ Ort - Telefon». Links ein
  Angabenblock mit den Zeilen Bereich, Sachbearbeiter, Tel. direkt, E-Mail, MwSt-Nr., Ort und
  Datum («Ort, 20. November 2026»), Kunden-Nr., Dossier-Nr. (mit Punkten); rechts auf gleicher Höhe
  die Anschrift. Fett «Rechnungs-Nr.: n», rechts «Seite 1/2». Zeile «Betrifft: …». Tabelle mit den
  Spalten Menge · Bezeichnung · Einheit (Menge der Einheit und Einheit, z. B. «1.00 Std.») · Preis ·
  Betrag · MwSt (Satz in %). Summenblock rechts: «Fakturawert netto», je Satz «8.1% MwSt von
  <Basis> <Steuer>», dann fett und doppelt unterstrichen «CHF <Gesamt>». Darunter
  «Zahlungskonditionen: …» und ein Schlusssatz. Seite 2 – dasselbe Band; klein «Ihre Kunden-Nr.»,
  «Ihre Dossier-Nr.», «Rechnungs-Nr.»; der Werbetext der Firma (formatiert); unten der
  QR-Zahlteil mit Empfangsschein: Konto / Zahlbar an (QR-IBAN, Firma, Adresse), Referenz
  (27 Stellen, in Fünfergruppen; sie enthält erkennbar die Rechnungsnummer und die Kundennummer
  und endet mit der Prüfziffer), Zahlbar durch, Währung, Betrag.
- **Aufbau der Masken** folgt dem Original (Auftraggeber, 26.11.2026): «Rechnung» ist ein einzelner
  Beleg mit «Suchen» (Dialog) und Schnellsuche, ohne dauernd sichtbare Liste; lies den Aufbau im
  Context (`Invoice.resolved.xml`, `InvoiceSeries.resolved.xml`) nach, bevor du anordnest. Vorbild
  im Nachbau: die Offerte (`web/src/features/quotation/offers/`) und das umgebaute Dossier.
- **Altdaten:** Die lokale Datenbank trägt 161'000 Aufträge, 1,25 Mio. Positionen und 408'000
  Rückmeldungen; jede Abfrage ist auf Beleg, Dossier, Kunde oder Zeitraum begrenzt und läuft über
  einen Index (im Bericht nennen, was fehlt).
- **Bezeichnung der Status** in der Oberfläche über `web/src/lib/orderStatus.ts`.

## Welle 8: Tablet-Schnittstelle «XOR Mobile» (26.11.2026)

Welle 8 baut die Schnittstelle zum Tablet-System im neuen Modul `Helios.Modules.Tablet` nach
`docs/geschaeft/xor-schnittstelle-entwurf.md` (Pakete X1 bis X5, Abschnitt 8; Signaturen 8.2 bis
8.4). Für diese Welle gilt dieser Auftrag sinngemäss: «der Entwurf deiner Maske» ist
`xor-schnittstelle-entwurf.md`. Ergänzend und vorrangig:

- **Entscheide des Auftraggebers** (Reg. C-071 bis C-077, alle entschieden ausser C-076
  vorläufig): Die Belegung der Felder wird aus den abgelegten Originaldateien abgeleitet, der
  heutige Dienst wird nicht beschafft (C-071). Helios greift mit einem Dienstkonto der Firma auf die
  Übergabeordner zu; das Passwort hinterlegt der Auftraggeber selbst im Geheimnisspeicher (C-072):
  Einstellungen `ShareUserName` und `SharePassword` (Geheimnis, leer) in `Helios:Tablet`; sind sie
  gesetzt, verbindet sich der Dienst vor jedem Zugriff mit diesem Konto (Windows `WNetAddConnection2`
  über P/Invoke in `…Tablet.Infrastructure`, hinter einer Schnittstelle, damit Tests ohne Netz
  laufen); sonst gilt das Konto des Prozesses. Abgesagte Etappen nimmt man wie heute von Hand in XOR
  vom Tablet, Helios baut dafür nichts (C-074). Nach der Rückmeldung vom Tablet bleibt die Etappe
  «disponiert» (C-075, `RaiseStatusOnReturn = false`). Abends gehen alle markierten Etappen,
  tagsüber nur mit «Transfer manuell» (C-077). Der unterschriebene Auftragsschein (C-073) ist
  Paket X6 und nicht Teil dieser Welle: X4 legt die gelieferten PDF und Unterschriften nur als
  Anhang der Rückmeldung im Modul ab, damit X6 sie später zur Etappe unter «Dokumente» ablegen und
  mailen kann.
- **Erhebung an der Ablage** (nur Struktur, keine Werte): `..\output\xor-sync\struktur\ablage-erhebung.txt`
  (Attribute je Element mit Wertform und Länge, Reihenfolge der Attribute, Kopf der Datei, Anzahl
  Elemente je Datei, Uhrzeiten) und die Dateien `Dispo2XOR-*.txt`, `XOR2Dispo-*.txt`,
  `konfiguration.txt` im selben Ordner. Sie beantworten Abschnitt 10.2 des Entwurfs; wo sie dem
  Entwurf widersprechen, gilt die Erhebung (sie ist der heutige Stand), und du nennst es im Bericht.
  Die Ablage selbst (`\SRVXOR01\…`) liest du **nie**; Werte aus Originaldateien gibt es nicht.
- **Quelle des Originals** zum Nachlesen: `..\decompiled\XOR_XSDispo_Sync\` (XOR-Abgleich, nur
  lesen), das SQL unter `..\output\db\XS_ERP_V250_Welti\sql\` und die Stellen, die der Entwurf nennt.
  Zugangsdaten, die dort stehen, gibst du nie wieder und schreibst sie nirgends hin.
- **Neues Modul:** Die vier Projekte `src/Modules/Helios.Modules.Tablet/Helios.Modules.Tablet.{Domain,Application,Infrastructure,Api}`
  und das Testprojekt `tests/Helios.Modules.Tablet.Tests` (Symbol `HELIOS_TABLET_INFRASTRUCTURE`) sind
  angelegt (noch leer), in der Solution und im Host verwiesen. Projektdateien ändert niemand; braucht
  ein Paket einen weiteren Verweis oder ein Paket, nennt es die Zeile im Bericht. `Program.cs`,
  `IntegrationRegistration.cs` und die Migration führt der Koordinator zusammen.
- **Rückmeldung und Disposition sind gebaut:** Stunden, Kilometer und Liefermengen schreibt das
  Modul ausschliesslich über den Speicherdienst `ITaskReportWriter` des Auftrags
  (`…Order.Application/Feedback/`, Stand nach Welle 6) bzw. die Befehle, die Paket X2 unter
  `…Order.Application/Integration/Tablet/` anlegt. Verrechnete oder an den Lohn übertragene
  Ist-Zeilen sind gesperrt (A-093): eine Rückdatei dazu wird als Fehler der Verbuchung gemeldet,
  nicht still überschrieben.
- **Sicherheit:** Die Schnittstelle schreibt in eine fremde Ablage. Darum: `Enabled = false`,
  `DryRun = true` als Vorgabe; keine Zugangsdaten in Protokoll, Datenbank, Fehlermeldung oder
  Bericht; Pfade aus der Konfiguration werden geprüft (kein Schreiben ausserhalb der konfigurierten
  Ordner, keine Pfadteile aus Dateiinhalten). XML wird ohne DTD und ohne externe Entitäten gelesen.
- **Altdaten:** 422'000 Etappen und 786'000 Zuteilungen in der lokalen Datenbank; jede Abfrage ist
  begrenzt (Tag, Bereich, Etappen-Ids) und läuft über einen Index (im Bericht nennen, was fehlt).

### Stand nach Welle 7 und Welle 8 (26.11.2026, abends)

- Rechnung und Serienfakturierung gebaut, Nachprüfung in fünf Paketen und ein Nachzug (N1 Kern, N2 Serie/Auftrag/Artikel, N3 Dokumente) erledigt; Register A-096 bis A-108.
- Tablet-Schnittstelle «XOR Mobile» gebaut (Modul `Tablet`, Schema `tablet`, Migration `TabletFoundation`; Auftrag: Index `ix_order_tasks_tablet_marked`, Migration `OrderTablet`). Ohne `Helios:Tablet:TenantId` bleibt sie aus; Vorgabe Probelauf.
- Auftrag: Ändern einer Position mit Rechnung und Löschen von Position, Etappe oder Auftrag mit solchen Positionen lehnt `OrderPositionInvoiceLock` ab (Regel `order.position.invoiced`). Wer Positionen ändert oder löscht, geht über diese Prüfung.
- Abgleich der Rechnung 5.10 b liest die Rechnungsbezüge der Ist-Zeilen über `ListDraftReportedHoursInvoiceReferences` (Auftrag) und den Port `IInvoiceFeedbackSource.ListDraftInvoiceReferencesAsync`.
- Gesamtbuild ohne Fehler, 8'334 Tests grün; Übernahme `order-links` und `order-report-links` nach dem Nachzug erneut gelaufen.
- Achtung Übernahme: Ein erneutes `order-positions` oder `order-task-reports` setzt freigegebene Positionen bzw. Rückmeldungen wieder auf 35; danach `order-links` und `order-report-links` erneut laufen lassen.
- Exportskript: `--db` ohne `--only` wird abgelehnt (WMS-Exporte überschrieben sonst ERP-Exporte).
- Offen (nicht in einem Paket): Markierung der Rechnungszeile aus den Metadaten einer Meldung (`lib/api.ts` verwirft `lineSequences`/`orderPositionIds`), Zeilensperre für das Fenster «Abschliessen, Speichern, dritte Rechnung», Band auf Seite 2, Dokumentablage, «Debitor» bei 1280 px, Bankfilter nach Währung, Feld zu C-068. Frage an den Auftraggeber: Gibt eine Storno-Gutschrift die Mietperioden frei?
- WMS (XS:Lager) ist erhoben und geplant: `wms-gliederung.md` (§7 Bauwellen, Stand 08.12.2026 in §7.6: WMS-Wellen W5 bis W7 nach der Lager-Welle W4; §8 Fragen und Entscheide) und fünf Teilentwürfe `wms-kern-`, `wms-masken-`, `wms-scanner-`, `wms-portal-`, `wms-tracking-entwurf.md`. V-P1 und VW-1 erledigt (08.12.2026).

## Lager-Wellen W1 bis W4: Lager, Mietkonto, Kundenlager, Materialschein (Gesamtplan, geplant 26.11.2026)

Die Wellen W1 bis W4 bauen das Modul `Helios.Modules.Warehouse` (Lager, Mietkonto, Kundenlager) und die
Materialschein-Masken im Modul `Helios.Modules.Order` nach `docs/geschaeft/warehouse-gesamtplan.md`. Für diese
Wellen gilt dieser Auftrag sinngemäss: «der Entwurf deiner Maske» ist der Entwurf, den der Gesamtplan für dein
Paket nennt (Abschnitt 4); **der Gesamtplan geht den Einzelentwürfen vor** (Ordner, Ports, Eigentum der Tabellen,
Paketgrenzen, Fragen). Zwischen den Bereichen des Moduls gibt es keine Ports und keinen Aufruf über `ISender`; es
gelten die modulinternen Verträge aus Gesamtplan 3.3 (ein `WarehouseDbContext`, eine Speicherung je Befehl). Die
gemeinsamen Dateien nach Gesamtplan 1.2 und 4.7 führt der Koordinator zusammen.

### Stand nach Lager-Welle W1 (02.12.2026)

- Gebaut, je Paket nachgeprüft und nachgebessert, zusammengeführt: LK Lagerkern, MK Mietkonto-Kern, MA Angebote und
  Nachtläufe, MV Verbund mit Auftrag, Rechnung und Dossier, MU Übernahme und Projektbuchungen, PS Materialschein-Papier.
  Register A-109 bis A-114.
- Migration `WarehouseFoundation` (Schema `warehouse`, 16 Tabellen, darunter `warehouse_counters` und `rent_*`); der
  Index `ix_rent_history_entries_pending` führt die Spalten der Übergabe als INCLUDE.
- Registrierung: `AddWarehouseInfrastructure` ruft `AddWarehouseStockPersistence`, `AddRentalPersistence`,
  `AddRentalOffers`, `AddRentalJobs` und den Lesespeicher der Projektbuchungen; der Host ruft
  `AddHeliosWarehouseIntegration` (darin `AddWarehouseRentalIntegration`); die Rechnung hat den Adapter
  `IInvoiceRentSource`; der Auftrag `AddOrderRental` und die Ersatz-Umsetzung `IOrderRentGoods`.
- Einstellungen `Helios:Warehouse` in `appsettings.json`. Nachtläufe: «Anzeigekopien» (00:30) an; «automatisch
  schliessen» (01:00) und «Mietverlauf» (05:00) aus, bis die R-46-Kandidaten gezählt sind und der Auftraggeber freigibt
  bzw. die Abacus-Übergabe steht (A-111).
- Für LB (W3): R-03 und R-05 lehnen nicht ab. Nur `Rule != null` heisst Ablehnung; `Applied = false` mit `Rule = null`
  heisst «schon gebucht oder nicht Sache des Mietkontos». Jede Bewegung braucht eine `MovementId`. Mehrere
  `RecordAsync` vor einer Speicherung sind erlaubt.
- Für LU (W2): Übernommene Journalzeilen mit Menge 0 bleiben unverändert (R-L50), nichts überspringen.
- Für KK und KS: Altes und neues Ziel einer Belegung in einer Speicherung zu ersetzen funktioniert, weil EF die
  Löschungen einer Tabelle vor dem Einfügen ausführt.
- Für LD (W3): den Zeitraum zusätzlich in der eigenen Prüfung mit `ListRange.IsValid` und
  `WarehouseSettings.MaxListRangeDays` prüfen, damit die Meldung beim Feld steht.
- Übernahme in die Entwicklungsdatenbank (02.12.2026), Reihenfolge `rent-accounts` → `rent-journal` →
  `rent-history-counter` → `rent-links` → `rent-period-check`. `rent-accounts`: 15'972 Konten und 75'257 Positionen
  gelesen; 9'655 Konten und 74'873 Positionen übernommen; 1'687 Konten mit gleichem Kunden und gleicher Art
  zusammengelegt; 4'629 Konten ohne Kunden im neuen System nicht übernommen (4'626 davon mit Kunde 0); 384 Positionen
  nicht übernommen, Saldo zusammen 3'555.50 (Auftrag gelöscht 123, Artikel fehlt 140, Kunde fehlt 53, Auftrag fehlt
  im Altsystem 39, ohne Etappe 14, Auftrag fehlt 9, Position gelöscht 6); 2'944 Positionen, deren Menge oder Rücknahme
  von den Journalsummen abweicht, unverändert übernommen. `rent-journal`: 1'616'438 Zeilen, 1'614'532 übernommen,
  1'904 gehören zu nicht übernommenen Positionen. `rent-history-counter`: 6'278'774. `rent-links`: 27'777 Perioden mit
  der Position verknüpft, 106 ohne. R-46: 2 Kandidaten für «automatisch schliessen», keiner ohne Journal.
- Offen: Bestand gelöschter Artikel an Abacus braucht eine Erweiterung von `IWarehouseItemCatalog` bzw.
  `ListItemOptionsByIds` (heute kein Satz, nur Protokoll); die Einzelrechnung nimmt Mietperioden nur für Etappen mit
  mindestens einer fakturierbaren Position (für die Etappe eines Transfers liefert nur die Serie die Perioden);
  Storno-Frage (A-108).

### Stand nach Lager-Welle W2 (08.12.2026)

- Gebaut, je Paket nachgeprüft und nachgebessert, zusammengeführt: KK Kundenlager-Kern, LZ Zulieferungen Auftrag und
  Artikel, LS Lagerstruktur (Maske «Lager»), LU Lager-Übernahme, MM Maske Mietkonto, MT Transfer Mietartikel.
  Register A-115 bis A-120.
- Vom Koordinator nachgezogen (fremde Dateien): `IStorageLocationRepository.Touch` (Freigaben ändern schreibt den Ort),
  `IStockRepository.LocationsWithStockAsync` (Baum liest nur Ids, ohne Verfolgung), `GoodsMovementResult.RentAccountLineId`
  (Transfer eines Altguts lagert auf der Mietposition des bisherigen Kunden aus), `RentAccountLine.FollowMovedPosition`
  (auch geschlossene Mietpositionen folgen der umgezogenen Auftragsposition, R-66 wie im Original), Indizes.
- Migrationen `WarehouseCustomerStorage` (`customer_goods`, `customer_goods_journal`, `customer_storage_positions`;
  Indizes `ix_rent_account_lines_department`, `ix_rent_account_lines_scheduling_department`,
  `ix_stock_movements_tenant_id_own`) und `OrderWarehouse` (`order_warehouse_deliveries`;
  `ix_orders_tenant_id_number_deleted`, `ix_order_positions_ready_for_warehouse`, `ix_order_positions_warehouse_rent`).
- Registrierung: im Lager `AddCustomerStorageFoundation`, `IRentAccountReadStore`, `AddRentalTransfers`; im Auftrag
  `AddOrderWarehouse`, `AddOrderCustomerStorage`. Menü-Präfixe `warehouse.stock`, `warehouse.rentaccounts` (dazu
  `.manage` über das Recht «Löschen»), `warehouse.renttransfer`; Masken in `screens.tsx`; vier Übernahmebefehle in
  `Program.cs`. Artikelsuche mit `categoryId`.
- Tests: 9'331 grün (ganze Lösung), Typprüfung der Oberfläche grün.
- Browser (08.12.2026): «Lager», «Mietartikelverwaltung (Mietkonto)» und «Transfer Mietartikel» laden ohne Fehler,
  Suche und Laden eines Mietkontos geprüft. Gefunden und behoben: Ein Klick auf einen Ort unterhalb eines Lagerhauses
  wählte ihn nicht. Der gemeinsame Zieh-Helfer (`disposition/timeline/pointerDrag.ts`) band den Zeiger schon beim
  Drücken, und Chrome lenkt den Klick dann an die Zeile um. Der Zeiger wird jetzt erst beim Ziehen gebunden; das gilt
  auch für die Zeilen der Disposition.
- Übernahme in die Entwicklungsdatenbank (08.12.2026), Reihenfolge `warehouse-locations` → `warehouse-stock` →
  `warehouse-movements --from-year 2020` → `warehouse-inventories`:
  - `warehouse-locations`: 1'791 Quellzeilen; 1'773 Orte (17 Lagerhäuser, 40 Stockwerke, 113 Gestelle, 754 Fächer,
    44 Container, 2 Liftvans; 1 als gelöscht), 803 Freigaben; 17 gelöschte Freigaben und 1 Zuordnung ohne Stammzeile
    nicht übernommen.
  - `warehouse-stock`: 873 Zeilen; 618 Bestände angelegt, 204 gelöscht, 8 mit Menge 0. Menge 68'647'670.14 von
    68'699'077.14 übernommen. Nicht übernommen 51'407: «Ort fehlt» 4 Artikel mit 10'045 (davon Artikel 103: 9'860),
    «Artikel fehlt» 41'362 (Artikel 0 und 8 Artikel, die es auch im Altsystem nicht mehr gibt); 27 Zeilen ohne
    Zuordnung, 5 an einem nicht übernommenen Ort. 255 Artikel weichen von `tblItem.decQtyTotal` ab (nur Vergleich,
    W-L08).
  - `warehouse-movements`: 1'959'839 Journalzeilen; 706'566 ab 2020 übernommen, 1'237'935 vor 2020 bleiben im
    Altsystem, 14'192 gelöscht, 1'146 ohne Artikel. 253'486 Bewegungen stehen an einem nicht übernommenen Fach (ohne
    Ort, Pfad soweit bekannt), 36'335 an einer nicht übernommenen Auftragsposition (1'924 Schlüssel), 115 mit negativer
    Menge unverändert. VL-3 zur Abnahme: 3'255 Positionen Verkauf und Miete ohne Lagermiete im Status 15 oder 20 an
    Etappen der letzten 90 Tage.
  - `warehouse-inventories`: 6 Läufe (2012–2019) mit 2'970 Zählungen; Zähler auf 7. Alle Zählungen verweisen auf zwei
    Zuordnungen (123, 231), die es im Altsystem nicht mehr gibt; sie sind ohne Ort übernommen (Historie, C-088).
- Für W3: KG verarbeitet den Rückgabewert von `EnsureDeletable` und `TransferTo` (Auslagerung samt Mietposition); KS
  ruft `AddQuantity` und `Book` mit dem heutigen Datum; KV übernimmt die Güter vor dem Journal (Fremdschlüssel) und
  füllt `CustomerGoodImportData` und `GoodsJournalImportData`; wer `IOccupancyWriter.ReplaceAsync` aufruft, übergibt
  alten und neuen Ort im selben Befehl; LB und LD wiederholen nicht im selben Scope; KS und KV übergeben Dossier-Ids
  (höchstens 200); die Textsuche R-KL-34 hat keinen Index (Sache von KS/KG, z. B. `pg_trgm`). Die Einfügestellen für
  LB und LD in `WarehousePage.tsx` setzt der Koordinator.
- Bewusst nicht geändert: Die Suche des Administrators ohne Kriterium im Mietkonto bleibt gesperrt (MM, Punkt 4).

### Stand nach Lager-Welle W3 und den Mietkorrekturen (08.12.2026)

- Gebaut, je Paket nachgeprüft und nachgebessert, zusammengeführt: LB Lagerbuchungen (Reiter «Artikel-Lagerung» der
  Maske «Lager»: einlagern, auslagern, umlagern, Mietartikel Rücknahme, Buchungsbeleg), LD Lagerdruck (Dialog «Drucken»
  mit Lagerjournal, Artikel Kontoblatt, Artikel Lagerbestand, Mietartikelbestellungen, Verkaufsartikelbestellung,
  Lagerfach Etiketten), KV Kundenlager-Verbund und -Übernahme (Befehl `customer-goods`), KS Kundenlager-Server
  (`api/v1/warehouse/customer-storage`, Listen 1–3 und 12), KG Güter und Korrektur (`api/v1/warehouse/goods`,
  `goods-corrections`), PZ Zulieferungen Materialschein (`IPdfMerger`, Artikel des leeren Materialscheins).
  Register A-124 bis A-129.
- Mietkorrekturen vor dem ersten Versand, alle gebaut und geprüft: Übernahmefehler A–D (Perioden ohne Datum,
  «fakturiert bis» in der Zelle, Entwürfe in «fakturiert bis», Periodenzahl aus dem Faktor), Paket PE (verwaiste
  Perioden den Mietpositionen zuordnen, `invoices --orphan-details <datei.csv>`, A-131), C-091 Festpreis je Periode
  (Spalte `fixed_price_per_period`, Dialog «Festpreis» im Mietkonto), C-092 Paket ST (eine definitive, in Helios
  gebuchte Storno-Gutschrift gibt die Perioden unveränderter Abschriften frei; Warnung bei Lücke), C-093 Paket VF
  (Vorausfakturierung bis heute + 12 Monate, darüber Rückfrage; Obergrenze 31.12.2099; gilt für Serie, «Etappe
  ankreuzen» und das Speichern der Einzelrechnung). R-86 der Serie rechnet wie die Sperre beim Speichern (A-130).
- Vom Koordinator eingetragen: `AddWarehouseBookings`, `AddCustomerStorageScreenReads`, `AddCustomerGoodsReads` in
  `Warehouse.Infrastructure/DependencyInjection.cs`; die Adapter für Auftrag (P-L1), Bedarf (P-L5) und
  `AddWarehouseCustomerStorageIntegration` in `WarehouseIntegrationRegistration.cs`; `IPdfMerger` in
  `PrintingServiceCollectionExtensions.cs`; Reiter «Artikel-Lagerung» und «Drucken» in `WarehousePage.tsx`; Befehl
  `customer-goods` in `tools/Helios.LegacyImport/Program.cs`; `ConfirmAdvanceBilling` beim Speichern der
  Einzelrechnung (`InvoiceDraftWriter`, `InvoicesController`, `invoiceApi.ts`, `InvoicePage.tsx`).
- Migration `WarehouseRentFixedPriceAndGoodsSearch`: Erweiterung `pg_trgm`, Spalte
  `warehouse.rent_account_lines.fixed_price_per_period numeric(18,2)`, Indizes `ix_customer_goods_description_trgm`
  und `ix_customer_goods_owner_trgm` (gin, nur nicht gelöschte Güter) für die Textsuche R-KL-34.
- Tests: 10'031 grün (ganze Lösung), Typprüfung der Oberfläche grün. Neu: `scripts/test-postgres.ps1` lässt die Tests
  mit `[PostgresFact]` gegen die lokale PostgreSQL laufen (Abfragen der Sperre gegen Doppelfaktura mit 13 Fällen, in
  einer zurückgerollten Transaktion); im normalen Lauf sind sie übersprungen.
- Browser (08.12.2026): «Lager» mit Reiter «Artikel-Lagerung» und Dialog «Drucken» (Lagerjournal als PDF erzeugt),
  Mietkonto mit «Festpreis» (gesetzt und wieder entfernt), Serienfakturierung mit Rückfrage bei Periodenende über
  12 Monaten (ohne Bestätigung abgelehnt, mit Bestätigung gerechnet, über 2099 abgelehnt), Vorschlag bis 31.12.2026
  nachgerechnet, Maske «Rechnung» lädt. Gefunden und behoben: Die Dossiersuche im Dialog «Neue Serie» fand eine
  Nummer in der Schreibweise mit Punkten nicht; die Serienmaske zeigte die Dossier-Nr. als «2.261.103.101» statt
  «226.11.03.101»; ein langer Dossiername machte den Dialog breiter als sein Rahmen.
- Übernahme in die Entwicklungsdatenbank (08.12.2026):
  - `customer-goods`: 243'409 Quellzeilen (125'880 Güter, 117'529 Journalzeilen), 238'825 übernommen, zweiter Lauf
    ohne Änderung. Zähler der Güter auf 142'461. Hinweise: 26 Güter mit `intRentAccountDID` ohne Mietposition, 76
    Journalzeilen ohne Gut, 6'724 doppelte Etikettennummern je Kunde (belassen), 100 Güter «am Lager» ohne Bestand,
    412 Lagerpositionen mit mehreren Zeilen der Art 2. **128 Güter am Lager mit Bestand haben keine gültige
    Lagermiet-Position**: vor der Schlussübernahme im Altsystem bereinigen.
  - `invoices --orphan-details`: 1'906 Rechnungen nachgeführt, 2'330 verwaiste Perioden zugeordnet. Nicht zugeordnet:
    8'412 Rechnung vor dem Stichjahr, 90 Rechnung fehlt im Export, 17 Rechnung gelöscht, 1'492 mehrdeutig (mehrere
    verwaiste Perioden einer Position auf einer Zeile), 241 mehrdeutig (mehrere Zeilen), 209 ohne passende Zeile,
    8 überholt. Zur Abklärung im Fachbereich: 183 Perioden übernommener Entwürfe sperren ihre Zeit nicht («Zeit nicht
    gesperrt»), 19 Entwurfsperioden überschneiden eine verbuchte Periode.
  - `rent-accounts` (58 neu, 1'017 nachgeführt), `rent-journal` (Export vom 08.12.: 1'617'809 Zeilen, 1'334 neu,
    387 Schlüssel ohne Position im neuen System), `rent-links` (2'388 nachgeführt, 37 Schlüssel ohne Position).
    Die Periodenprüfung danach ergibt dieselben Zahlen.
  - `rent-period-check`: 900 von 8'490 Perioden weichen ab. Regel C-078: +6'617.75 Einheiten, +188'615.52 CHF (667
    von 8'026 Rechnungszeilen; Lagermiete +178'359.67, Mietartikel +10'255.85; Serie +135'607.55, Einzelrechnung
    +53'007.97). Altdaten −45'764.50 Einheiten / +23'843.30 CHF (51 Zeilen mit negativem Saldo, 44 mit von Hand
    gesetztem Faktor), Vergleich und Messung −7'276.00 / −91'449.10, Entwürfe +1'747.50 / +26'503.38, Perioden ohne
    Datum −256.00 / −3'883.25. 77 Lücken an 45 Positionen (+85'110.60 CHF, nicht in der Summe), 74 Zeiten nur von
    einem Entwurf gedeckt (+76'003.10 CHF). Einzelheiten in `output/analysis/mietperioden/` (nicht im Git).
  - Die Entwicklungsdatenbank ist ein gemischter Stand: Stammdaten 12.11., Dossiers und Aufträge 25./26.11.,
    Rechnungen 26.11., Lager, Mietkonti, Mietjournal und Güter 08.12.2026. Mietpositionen an Aufträgen nach dem
    26.11. fehlen darum zum Teil (Übernahme `rent-accounts` meldet sie). Vor der Abnahme: Generalprobe mit einem
    Export aller Tabellen am selben Tag.
- W3-Nachzug (zusammen mit W4): LD Bereichsfilter des Lagerjournals über die Lagerhäuser
  (`StockMovementFilter.WarehouseNames`, Pfadanfang von `FromPath`/`ToPath`; der Hinweis im Listenkopf entfällt) und
  `FindOrderAsync(int orderNumber)`; KV Freigabe «am Lager ohne Mietposition» (`StoredWithoutLine`, Bereinigung im
  Altsystem wie C-094); LB Versuchszähler an `stock_movements` für den Abgleich und Hinweis bei einer Valuta vor
  «fakturiert bis».
- Offen beim Auftraggeber: C-092 – genügt «unveränderte Abschrift» als Merkmal eines Stornos, oder braucht es ein
  Kennzeichen «Storno»; VF – soll die Bestätigung der Vorausfakturierung im Rechnungsjournal stehen (heute nur im
  Protokoll). Erledigt 15.12.2026: PE – mehrdeutige Perioden (1'492 + 241) über gleichwertige Zeilen gepaart (A-131);
  Serien Januar 2026 als Liste für den Fachbereich (C-096).

### Stand nach Lager-Welle W4 (08.12.2026)

- Gebaut, je Paket nachgeprüft und nachgebessert, zusammengeführt: KO Kundenlager-Oberfläche (Masken «Kundenlager»,
  «Güter», «Kunden-Güter Buchungen korrigieren», `web/src/features/warehouse/customer-storage/`), LN Lager-Inventur
  (`api/v1/warehouse/inventories`, Maske «Lager Inventur»), PL Materialschein-Listen und Druckaufträge
  (`api/v1/order/paper-lists`), PO Materialschein-Oberfläche (vier Masken in `web/src/features/order/papers/`), NZ
  Nachzug zu W3 (Bereichsfilter des Lagerjournals über die Pfade, Auftrags-Nr. allein, Versuchszähler des Abgleichs,
  Valuta-Hinweis, Prüfung der Auftrags-Id gegen den Arbeitsschritt), WD WMS-Entwürfe nach den Entscheiden vom
  08.12.2026 (F-14 Handbuchung am Desktop mit Seriennummern als Paket WH, Q-WK-2 zwei benannte Palettenzahlen; neue
  Wellen W5 bis W7, `wms-gliederung.md` 7.6). Register A-133 bis A-137, A-124 und A-125 nachgeführt.
- Vom Koordinator eingetragen: Rechte-Präfixe der acht Masken in `MenuCatalog.cs`; acht Masken in `screens.tsx`;
  `IInventoryCountWriter` in `Warehouse.Infrastructure/DependencyInjection.cs`; `AddOrderPaperListReader`,
  `AddOrderPaperLists` in `Order.Infrastructure/DependencyInjection.cs`; drei Adapter und `OrderPaperConfiguration`
  in `IntegrationRegistration.cs`; `Helios:Order:Papers` in `appsettings.json`; Druckdialog des Lagers nimmt die
  Auftrags-Nr. allein an; Route `GET api/v1/warehouse/bookings/sync/backlog`; `IDeletedWarehouseOrderReader` im
  Auftragsmodul (gelöschter Auftrag über die Nummer, mit SQL-Test); `DiscardUnsavedChanges` setzt auch gelöschte
  Einträge auf die gelesenen Werte zurück (Lager und Auftrag); `IInventoryRunRepository.Touch`; das Mietkonto liest
  ein offenes «Kundenlager» nach Aktionen neu; der einzelne Auftragsschein heisst «-A<Etappe>» wie im Original;
  `formatDossierNumber` ohne Punkt am Ende; Skript `npm run test:ko` (Testläufer von Node, keine neuen Pakete).
- Migration `WarehouseStockSyncAttempts`: `warehouse.stock_movements.sync_attempts integer NOT NULL DEFAULT 0`,
  `last_sync_attempt_at timestamptz NULL`, Index `ix_stock_movements_order_sync_sync_attempts_booked_at`
  (order_sync, sync_attempts, booked_at) WHERE order_sync = 1. In die Entwicklungsdatenbank eingespielt.
- Tests: 10'455 grün (ganze Lösung), `scripts/test-postgres.ps1` grün für Rechnung (1) und Lager (4 neue Fälle der
  Inventur: Suche mit `%`, `_`, `\`, Hochkomma, Mandant, Blättern; echte Repositories), 33 Tests der Oberfläche
  Kundenlager grün, Typprüfung grün.
- Browser (08.12.2026, 1280 px und 760 px): Lager Inventur (übernommener Lauf «Altsystem: nur Ansicht», Journal 630
  Zählungen auf 7 Seiten), Kundenlager mit Auftrag 304-00726 (1'268 Güter), Güter (1'358 Güter, 28 Seiten), Korrektur
  (Güter und Journal), Materialschein bearbeiten (Ansicht Standort, 188 Bestellungen, Server rund 0,1 s), Materialschein
  drucken (Vorschau ohne Vermerk, PDF «Lieferschein-300-09271-M4.pdf»), Materialschein (leer) drucken, Auftragsscheine
  drucken (106 Zeilen, PDF «Auftragsschein-301-34166-A4.pdf»). Gefunden und behoben: Dateiname «-M» des einzelnen
  Auftragsscheins, Punkt am Ende einer siebenstelligen Dossier-Nr.
- Offen (keinem Paket zugeteilt): geblätterter Leser für die Zählungen eines Inventurlaufs (`ListCountsAsync`, Index
  `(run_id, counted_at, id)`; heute lädt jeder Aufruf den ganzen Lauf); Logo des Drucklayouts auf Druckgrösse
  begrenzen (ab etwa 3 Mio. Bildpunkten dauern 100 Papiere über 30 s; bei der Generalprobe das echte Logo messen);
  Zwischenspeicher für Layout, Bereich und Währung im Sammeldruck (`OrderPaperBuilder`); Pfad-Indizes
  `(tenant_id, from_path text_pattern_ops)` und `(tenant_id, to_path text_pattern_ops)` nur, wenn der Bereichsfilter
  des Lagerjournals bei der Generalprobe zu langsam ist; der alte Index `(order_sync, booked_at)` und
  `ListPendingSyncAsync` können später entfallen; Kundenlager mit über 1'000 Gütern rendert im Browser einige
  Sekunden (alle Güter des Auftrags in einer Tabelle); Tests für die Verdrahtung der Oberfläche bräuchten einen
  Testläufer für Komponenten (neues Paket, nur mit Freigabe); die 2 Altköpfe im Status 21 bleiben.
- Für das WMS (W5) entschieden: Der vorgeschaltete Schritt `BookStockWmsItemGuard` (und `BookInventoryWmsItemGuard`
  für VW-5) als geschlossen typisierter `IPipelineBehavior<…>` ist zulässig; WH meldet ihn in `AddWmsDeskBookings()`
  ausdrücklich an und prüft mit einem Test, dass er vor dem Handler läuft. Die Inventur bucht Kundenartikel des WMS
  mit Seriennummern erst mit WH nicht mehr (VW-5); bis dahin gibt es keine solchen Artikel in Helios.

### Stand nach WMS-Welle W5 (15.12.2026)

- Gebaut, je Paket nachgeprüft und nachgebessert, zusammengeführt (Bereich `Wms` im Lagermodul, `wms-gliederung.md`
  7.6 und 7.7): WK Kern (Lagerkunden, Lagerplätze mit Kürzeln und Massen, Seriennummern, Zähler, Einstellungen), WS
  Stammdaten (Lagerkunden, Kundenartikel, Bilder, Preismodelle, Schrittkosten), WL Lagerplätze und Seriennummern
  (Fachgenerator, Etiketten, Nachtlauf der Historie, Abweichungsliste und Angleichung), WB Buchungen (Buchungsdienst
  des WMS über den Lager-Buchungsweg, Artikelcodes, Umlagerungen), WA Lageraufträge (Geräteliste, Annehmen,
  Freigeben, Abschliessen, Schnellerfassung über eine Anfrage-Id, Lieferschein, Abschluss der Etappe), WH Handbuchung
  der Kundenartikel am Arbeitsplatz (mit den zwei vorgeschalteten Schritten vor Lagerbuchung und Inventur), WU
  Übernahme aus dem alten WMS (elf Befehle `wms-clients` bis `wms-check`), TRK Tracking-Grundlage
  (`wms_tracking_entries`, Leser, Grundstufen), OX Strichcodes, QR, Bilder und Excel-Schreiber für alle Module, S2
  Anmeldung der Handgeräte (Maske «Handgeräte», PIN in der Maske «Benutzer»). Register A-138 bis A-147; C-097
  (Einstellung `JournalPalletsRelocationAtBothBins` = `true` ab Stichtag) umgesetzt.
- Vom Koordinator eingetragen: `AddWmsFoundation`, `AddWmsMasterData`, `AddWmsSerials`, `AddWmsTrackingFoundation`,
  `AddWmsBookings`, `AddWmsOrders`, `AddWmsDeskBookings` in `Warehouse.Infrastructure/DependencyInjection.cs`;
  `AddWarehouseWmsIntegration(configuration)` am Ende von `AddHeliosWarehouseIntegration` und darin
  `AddWmsOrderAdapters`, `AddWarehouseWmsTrackingIntegration`; `AddOrderWms` im Auftragsmodul; `ISpreadsheetWriter`
  im Druck; `ISignInDeviceStore`, Prüfung der Geräte-Einstellungen beim Start, PINs in Fehlermeldungen verborgen
  (`ValidationBehavior`, Namen auf «Pin»); Maske `SignInDevices` in Katalog, Menü (Stammdaten nach «Benutzer») und
  `screens.tsx` (69 Masken); `Helios:Warehouse:Wms` in `appsettings.json`; elf Übernahmebefehle in
  `tools/Helios.LegacyImport/Program.cs`; Indizes nach den Nachprüfungen (ein Preismodell je Lagerkunde, Artikel je
  Hersteller, Seriennummern je Kundenartikel-Zeile, offene Umlagerungen nach Beginn); ein wiederholter Abschluss einer
  Etappe liefert das gespeicherte Ergebnis (WR-40); die Übernahme der Preismodelle meldet ein zweites Modell je
  Lagerkunde, statt am Index abzubrechen.
- Migrationen: `WarehouseWms` (27 Tabellen des WMS samt `wms_tracking_entries`, sechs Spalten an `storage_locations`,
  von Hand die zwei Fremdschlüssel des Trackings und der Präfix-Index `ix_serial_numbers_number_prefix` mit
  `text_pattern_ops`), `OrderWarehouseRequests` (`orders.order_warehouse_requests`), `DeviceSignIn`
  (`system_admin.sign_in_devices`, PIN-Spalten an `users`, Gerät an `sessions`, Index der Personal-Nr.). In die
  Entwicklungsdatenbank eingespielt.
- Tests: 11'552 grün, 10 übersprungen (ganze Lösung), ohne Warnungen; Typprüfung der Oberfläche grün;
  `scripts/test-postgres.ps1` grün (Lager 9, darunter 5 des WMS; Rechnung 1).
- Browser (15.12.2026): «Handgeräte» (Gerät anlegen, Einmalcode mit Ablaufzeit, Zustand «Code offen»), «Benutzer»
  (Schaltflächen «PIN setzen», «PIN löschen»). Gefunden und behoben: Die Namen der WMS-Läufe trugen «system:» und
  scheiterten an der Prüfung des Hintergrunddiensts (Nachtlauf der Historie und Abgleich der Etappen; mit Test).
- Mietkorrekturen erledigt: PE (mehrdeutige verwaiste Perioden über gleichwertige Zeilen gepaart, A-131 Nachtrag,
  C-096 (4)); Serien Januar 2026 als Liste für den Fachbereich (Blätter 4 und 5, nicht im Git; C-096 (3)).
- Offen für W6 und später: Masken der Rechte `WmsScanner` (`warehouse.wms.scanner`) und `WmsTracking`
  (`warehouse.wms.tracking`) für die Gerätesitzung (S1, S6); `--create-missing` der Übernahme (braucht Auftrag und
  Dossier im Werkzeug); Port-Methode «WMS-Aufträge eines
  Lagerkunden im Zeitraum» für die Schrittkosten (heute über die Auftrags-Ids, höchstens 32 Aufrufe); Vorschläge an
  den Kern: `WmsDeliveryPosition` mit Status, Fenster IET in `WmsOrderRules`, `WmsItem.MoveToClient`,
  `WmsPriceModel.UpdateStepGroup`; Bestandsliste und offene Umlagerungen über 20'000 Zeilen eines Lagerkunden
  blättern in SQL; die Maske «Benutzer» warnt nicht, wenn ein entsperrtes Altkonto dieselbe Personal-Nr. trägt.
- Noch nicht gelaufen: Export der WMS-Tabellen (die Historie hat zwei neue Spalten) und die Übernahme WU gegen echte
  Daten; gehört zur Generalprobe. In der Entwicklung den Nachtlauf mit `Helios:Warehouse:Wms:HistoryEnabled` = `false`
  ausschalten, solange keine WMS-Daten übernommen sind.

### Stand nach WMS-Welle W6 (17.12.2026)

- Gebaut, je Paket nachgeprüft und nachgebessert, je Teil abgeglichen und zusammengeführt (`wms-gliederung.md` 7.7):
  Teil 2 Masken: OD Druck (Seriennummer-Etikett, Infoblatt, Lagerplatz-Etikette, Lieferschein WMS), OL
  Lager-Auswertungen L01 bis L16 mit Excel-Export, OM Masken Lagerkunde, Kundenartikel, Gruppe, Kategorie,
  Artikel-Preismodell, OA Auftrag (Reiter «Möbel», Lieferschein WMS), Schnellerfassung, Maske «Lager», OW Menü «WMS»
  auf oberster Ebene mit Rechten (C-097 F-WM-7); Teil 3 Scanner-App: S1 Scanlisten, S3 Aufträge, S4 freie
  Funktionen, S5 Verwaltung (Maske «Handscanner», Barcode-Regeln), S6 Lagerinformation; Teil 4 Kundenportal: WP1 bis
  WP4 und WP6 (Anmeldung, Konten, Rechte, Stammdaten, Aufträge, Benachrichtigungen, Übernahme); Nachzug Teil 1 WN
  (Angleichung der Seriennummern am Stichtag) und WU2 (`--create-missing`, Hersteller anderer Lagerkunden).
  Register A-148 bis A-155, D-035.
- Nachzug 1 (Lückenwelle): WAP Portalaufträge im Kern (`wms_order_portal_data`, Intake und Verzeichnis über den
  Auftrags-Port), WAZ Auftragszeile mit «Verfügbar» und Dauer vom Server, Etappenlisten, Gruppen der Handbuchung,
  OWN Schnellerfassung (Dossiers nach Kunde und Sparte), lange Exporte, Sinnbilder der Scanner-App. Register A-156 bis
  A-158.
- Nachzug W6b: FW Fachwahl am Gerät für Mengenartikel in mehreren Fächern, BRV Versionsmarke der Barcode-Regeln, WPT
  HTTP-Tests des Portals, WAK Kontakt, Kostenstelle, Referenz, Notiz und Stand «erledigt» über den Auftrags-Port samt
  Nachführen der Portaldaten bei Kopfänderungen (`IOrderWmsHeadSync`), KLN Dossiernummer in einem Format,
  Exportfrist 600 s, «Verfügbar» ohne Reparaturlager, WUP Portaldaten der übernommenen Aufträge. Register A-159 bis
  A-163.
- Vom Koordinator eingetragen (Auszug): Registrierungen in `DependencyInjection.cs`, `Program.cs` (Portal-Zone,
  Portal-Systembenutzer V-P2 in `HostCurrentUser`), Menü und Katalog («WMS»), `screens.tsx`, `appsettings.json`
  (`Helios:Warehouse:Wms:Portal`, `Desk:Reports:ExportCommandTimeoutSeconds` = 600), neue Übernahmebefehle
  `portal-*`, `wms-barcode-rules`, `wms-scanner-users`, `wms-scan-drafts-check`, `xslager-desk-*`; Abfrage
  `exports/wms-orders.WMS_tblOrderAddress.sql`; `IWmsAvailableStock` in `AddWmsOrders`; zu grosse Anfragen auf allen
  Routen 413 statt 500 (`AddHeliosApi`); Suche der Handbuchung nach Dossiernummer mit oder ohne Punkte; Kontakt und
  Kostenstelle für `--create-missing`; Skript `test:scanner-admin`.
- Migration `WarehouseWmsDevicesPortal` (14 Tabellen: Scanlisten mit Quellfach, Barcode-Regeln, zehn Tabellen des
  Portals, `wms_order_portal_data`; Index des Seriennummern-Journals für L12). In die Entwicklungsdatenbank
  eingespielt.
- Übernahme in der Entwicklung gelaufen: `portal-access` (426), `portal-accounts` (111, ohne Passwörter),
  `portal-addresses` (803), `portal-settings` (11), `wms-barcode-rules` (4), `wms-orders` mit 5'321 Portaldaten
  (wiederholbar: ein zweiter Lauf meldet alle unverändert; dabei behoben: Adressen aus `jsonb` werden nach Inhalt
  verglichen, nicht als Text).
- Tests: 12'914 grün, 10 übersprungen (ganze Lösung), ohne Warnungen; `scripts/test-postgres.ps1` grün (Lager 9,
  Rechnung 1); Oberfläche: Typprüfung, `test:wms` 58, `test:scanner` 51, `test:scanner-admin` 5, `test:ko` 33,
  Vite-Build.
- Browser (17.12.2026): Menü «WMS», Maske «Handscanner» mit den übernommenen Regeln (veraltete Versionsmarke gibt beim
  Ändern und Löschen 409, nichts geändert), Etappe mit «Verfügbar» und Dauer, Portalverwaltung (Konten, Rollen,
  Rechte, Einstellungen; Portalroute ohne Anmeldung 401 mit Portal-Code), Schnellerfassung (Kunde und Sparte aus dem
  Lagerkunden, Dossiers nach Kunde und Sparte, Seite zu 50).
- Offen: siehe Übergabe «Stand 17.12.2026». Für W7: WP5, Adressen der Etappe 1 aus der Maske ins Portal, Leseseite
  des Dokumentarchivs für das Portal, «Verfügbar» ohne Reparaturlager auch in Artikelauswahl und Portal-Katalog,
  Maske «Zugriffsberechtigung Web» (im Menü «folgt»), wahlweise `ScanVerdict.SourceRequired`.

## Muster für Ports, Ersatz-Umsetzung und Adapter (gebaut, verbindlich)

Vorlage im Code: `src/Helios.Api/Integration/IntegrationRegistration.cs`,
`src/Helios.Api/Integration/Example/` und `tests/Helios.Api.Tests/Integration/`.

1. Port im Modul: `…<Modul>.Application/Common/Ports/<Port ohne I>.cs` mit der Schnittstelle
   (zuerst `bool IsAvailable { get; }`, `CancellationToken` immer zuletzt), den eigenen
   Datensätzen und `public sealed class Unavailable<Port>`.
2. Die Ersatz-Umsetzung liefert beim Lesen eine harmlose Vorgabe (leere Liste, `null`, Erfolg
   ohne Wirkung); was ohne Anbieter nicht geht, scheitert mit
   `Result.Fail<T>(IntegrationErrors.Unavailable("<port_snake_case>"))` (Kurzname = Portname ohne
   `I` in snake_case; wo der Vertrag einen Namen nennt, gilt der Vertrag).
3. Registrierung im Modul (Zeile im Bericht nennen, `DependencyInjection.cs` nicht ändern):
   `services.TryAddScoped<IPort, UnavailablePort>();`
4. Adapter im Host: `src/Helios.Api/Integration/<Aufrufer>/<Ordner>/<Port ohne I>Adapter.cs`,
   `internal sealed class XAdapter(ISender sender) : IPort`, `IsAvailable => true`; nur
   `sender.Send(...)`, Fehler mit `Result.Fail<T>(r.Errors)` durchreichen, keine Fachregel; bei
   Listen ein Aufruf mit allen Ids, über 200 Ids aufteilen.
5. Registrierung des Adapters (Zeile im Bericht): `services.Replace(ServiceDescriptor.Scoped<IPort, XAdapter>());`
   im Block des Aufrufers in `AddHeliosIntegration`.
6. Test des Adapters nach `tests/Helios.Api.Tests/Integration/Example/UserNameLookupAdapterTests.cs`
   (`IntegrationTestServices.WithSender(Substitute.For<ISender>())`, `.AddHeliosIntegration(...)`,
   Port aus `CreateScope()` holen). Adapter, die erst in Welle 3 gebaut werden, gehören NICHT in
   dein Paket; dein Modul arbeitet bis dahin mit der Ersatz-Umsetzung.

## Harte Regeln

1. **Nur deine Ordner.** Du legst Dateien nur in den Ordnern an, die dein Paket im Entwurf
   bzw. im Vertrag hat, und änderst keine bestehende Datei ausserhalb davon. Gemeinsame Dateien
   (`DependencyInjection.cs`, `Program.cs`, DbContexts, `MenuCatalog.cs`, `menu.json`,
   `web/src/app/screens.tsx`, `tools/Helios.LegacyImport/Program.cs`, Projektdateien,
   Migrationen) führe ich nach der Welle zusammen: nenne die nötigen Zeilen im Bericht.
   Braucht dein Paket etwas aus einem Paket, das gleichzeitig gebaut wird, programmiere gegen die
   Signatur im Entwurf/Vertrag und lege es NICHT selbst an.
2. **Module kennen einander nicht.** Verweise über Modulgrenzen nur als Id; Aufrufe nur über
   Ports nach Abschnitt 1 des Vertrags.
3. **Bauen und Testen nur isoliert:** mit eigenem Artefakt-Ordner und nur die Testprojekte
   deiner Maske bzw. von `Helios.Shared.Tests`:
   ```
   dotnet test "tests\<Testprojekt>\<Testprojekt>.csproj" --artifacts-path "C:\Users\MKONRA~1\AppData\Local\Temp\claude\fa3da03e65f43029\1f9683eb-66c2-4804-9a81-7e2c006037b1\scratchpad\<dein-paket>-artifacts" --disable-build-servers -p:UseSharedCompilation=false -p:NuGetAudit=false
   ```
   Nie ohne `--artifacts-path`, nie die ganze Solution, kein `dotnet ef`, kein `dotnet run`.
   Builds können hier hängen: in PowerShell als `Start-Job` mit `Wait-Job -Timeout 900` starten,
   abbrechen statt warten. Meldet der Build Fehler in Dateien anderer Pakete (halbfertige
   Arbeit), ändere sie nicht: warte einige Minuten und versuche es erneut; hilft das nicht,
   nenne es im Bericht. Ein fehlendes Testprojekt legst du NICHT an (nenne es).
   Oberfläche: `npx --no-install tsc --noEmit` im Ordner `web/`.
4. Kein `npm install`, keine neuen Pakete, keine Datenbank, kein Netzwerk. Der Ordner
   `C:\Users\M Konrad\Desktop\Development\XS Analyzer\config\` und die Datei
   `src/Helios.Api/appsettings.Development.json` werden nicht geöffnet.
5. Dateien mit dem Schreib-/Bearbeiten-Werkzeug oder – falls deine Sitzung Änderungen über die
   Shell verlangt – mit einem Skript, das genau ersetzt und danach UTF-8 ohne BOM, Zeilenenden
   und Umlaute prüft. Achtung: Das Schreib-Werkzeug wandelt die Schreibweise `\uXXXX` in das
   rohe Zeichen um; in C# stattdessen `\xHHHH` (vier Stellen).
6. `TreatWarningsAsErrors` und Nullable sind an. Deutsch in Schweizer Schreibweise («ss» statt
   «ß») in Kommentaren, Texten und Meldungen.
7. Rechte werden auf dem Server geprüft (`ICurrentUser.HasPermission`); Berechtigungs-Präfix
   nach Vertrag/Entwurf. Kein `dangerouslySetInnerHTML` ausserhalb der Editor-Bausteine.
8. **Nichts wandert:** Anordnung, Reiter, Reihenfolge der Schaltflächen und Felder,
   Beschriftungen folgen dem Original (Entwurf Abschnitt 2), im neuen Aussehen.

## Bericht (höchstens 50 Zeilen)

1. Angelegte Dateien (Ordner genügen, wenn es viele sind).
2. Genaue Zeilen für die gemeinsamen Dateien (Registrierung, `screens.tsx`, `MenuCatalog.cs`,
   Befehle der Übernahme, Projektverweise).
3. Neue Tabellen, Spalten, Indizes, Sperren; von Hand nötiges SQL für die Migration.
4. Abweichungen vom Entwurf/Vertrag mit Grund; neue Fragen an den Auftraggeber (nur echte).
5. Wörtlich die Schlusszeilen deiner Testläufe und das Ergebnis der Typprüfung.
6. Was offen ist und auf welches andere Paket es wartet.
