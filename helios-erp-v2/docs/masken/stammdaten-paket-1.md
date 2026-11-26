# Stammdaten, Paket 1: Typen, MwSt., Bank, Artikelkategorie, Anrede, Text Dashboard, Stellvertreter

Stand: 12.11.2026

Sieben kleine Stammdaten-Masken nach dem Muster der Maske «Währung»
([`waehrung.md`](waehrung.md)), dazu die Ergänzung der Benutzerfelder in der Übernahme.

## Übersicht

| Maske | Menü | Original (Context, Tabelle) | Modul, Pfad der API | Übernommene Zeilen |
|---|---|---|---|---|
| Typen | Extra | `TypeMaster`, `tblTypeMaster` | Systemverwaltung, `api/v1/system/types` | 60 Typen, 368 Werte (6 davon gelöscht) |
| MwSt. | Stammdaten › Finanzen | `VAT`, `tblVAT` | Finanzen, `api/v1/finance/vat` | 6 Codes, 9 Sätze |
| Bank | Stammdaten › Finanzen | `Bank`, `tblBank` | Finanzen, `api/v1/finance/banks` | 4 (1 davon gelöscht) |
| Artikelkategorie | Stammdaten › Artikel | `ItemCategory`, `tblItemCategory` | Artikel, `api/v1/item/categories` | 30 |
| Anrede | Stammdaten | `AddressSalutation`, `tblAddrSalutation` | Adressen, `api/v1/address/salutations` | 7 |
| Text Dashboard | Extra | `TextDashboard`, `tblTextDashboard` | Systemverwaltung, `api/v1/system/notices` | 3 (keine aktiv) |
| Benutzer Stellvertreter / Gruppenleiter | Extra | `UserReplacement`, `tblUserReplacement` | Systemverwaltung, `api/v1/system/replacements` | 575 von 729 |

Die Module Artikel und Adressen haben damit ihre erste Maske und eine eigene Migration.

## Was andere Masken davon verwenden

- **Typen:** `ListTypeValues(Gruppenschlüssel)` liefert die Werte einer Gruppe. Der
  Gruppenschlüssel ist die alte `intTypeID` (z. B. 1078 Artikelgruppen-Typ); gespeichert wird
  beim Verwender die Nummer des Werts, wie im Original. HTTP: `…/system/types/lookup/{schlüssel}`.
- **MwSt.:** `GetVatRateOn(Code, Stichtag)` und `ListVatRatesOn(Stichtag)` liefern den am
  Stichtag gültigen Satz. Gilt keiner, sagt das Ergebnis das ausdrücklich; das Original
  liefert stillschweigend 0 %.
- **Anrede:** `ListSalutationOptions` mit den Texten aller vier Sprachen, weil Dokumente in
  der Sprache des Empfängers gedruckt werden.
- **Stellvertreter:** `GetRepresentedUserIds(Benutzer)` liefert, wessen Vorgänge ein Benutzer
  sieht. Richtung wie im Original: Der in der Maske gewählte Benutzer vertritt die Benutzer
  seiner Liste (`usp_DASH_InitDashboard.sql:45-54`).

Diese Abfragen verlangen nur eine Anmeldung, nicht das Recht auf die Stammdatenmaske: Wer
eine Rechnung erfasst, braucht den MwSt.-Satz, ohne die Sätze pflegen zu dürfen.

## Entscheide je Maske

**Typen.** Zwei Ebenen (Typ, Wert). Die Nummer eines Werts ist nach dem Anlegen fest und wird
nie wieder vergeben, weil andere Datensätze sie speichern. Übersetzungen bleiben bei den
Werten erhalten (sie erscheinen auf Dokumenten); bearbeitet wird vorerst nur Deutsch.

**MwSt.** Aufgebaut wie die Währung: ein Code mit datierten Sätzen. Aktive Sätze eines Codes
überschneiden sich nicht (auch die Datenbank verhindert es). Der U-St.-Schlüssel bleibt auf
Code und Satz: Abacus liest den des Codes, der Druck den des Satzes.

**Bank.** IBAN, QR-IBAN, BIC und Postkonto werden geprüft und ohne Leerzeichen gespeichert.
Altdaten, die die neuen Regeln verletzen, werden unverändert übernommen und im Bericht
genannt; sie sind beim nächsten Speichern zu berichtigen.

**Artikelkategorie.** Nummer und Bezeichnung; die Bezeichnung ist je Firma eindeutig.

**Anrede.** Anrede und Briefanrede in Deutsch, Französisch, Italienisch und Englisch. Neu ist
das Kennzeichen «Unpersönlich»: Das Original behandelt die Anrede mit der festen Nummer 6
gesondert (Briefanrede ohne Namen); die Übernahme setzt das Kennzeichen für diese Zeile.

**Text Dashboard.** Die Mitteilungen erscheinen auf der Startseite. Angezeigt wird wie im
Original jede aktive Mitteilung; das Datum ist eine Angabe, keine Gültigkeit. Der Text ist
reiner Text; die Formatierung des Originals (RTF) entfällt bei der Übernahme.

**Stellvertreter.** Hinzufügen und Entfernen wirken sofort. Niemand vertritt sich selbst,
und dasselbe Paar gibt es nur einmal.

## Übernahme

Jede Maske bringt ihre Abfrage als Datei mit
(`tools/Helios.LegacyImport/exports/<befehl>.<Tabelle>.sql`, je ein SELECT mit fester
Spaltenliste). `scripts/20_export_masterdata.py` führt sie nur lesend aus und lehnt
`SELECT *` sowie Passwort-Spalten ab. Die Befehle `types`, `vat`, `banks`,
`item-categories`, `salutations`, `notices` und `replacements` des Werkzeugs lesen
ausschliesslich die exportierten Dateien. Ein zweiter Lauf übernimmt nichts mehr.

Auffälligkeiten aus den Berichten (`output/import/`):

- Stellvertreter: 154 von 729 Zeilen nicht übernommen. 63 waren im Altsystem gelöscht, 62
  betreffen Benutzer ohne Zuordnung zur Firma (meist frühere Mitarbeitende), 14 verweisen
  auf sich selbst, 7 auf gelöschte oder unbekannte Benutzer, 5 haben keinen vertretenen
  Benutzer, 3 sind doppelt.
- MwSt.: Beim Code 1 steht im Altsystem ein Satz (7.60) auf dem Code selbst; er wird nicht
  übernommen, weil ihn niemand liest (D-010).
- Benutzerfelder: bei 658 übernommenen Benutzern ergänzt (4'963 Feldwerte), bei 5
  Firmenzuordnungen die Drucker. Ein Benutzer wurde im neuen System schon geändert und
  blieb unberührt.

## Geprüft am 12.11.2026

- 1'284 Tests laufen durch.
- Über die API als Entwicklungsbenutzer gelesen: alle sieben Masken liefern die übernommenen
  Mengen; ohne Anmeldung gibt es nichts.
- Im Browser öffnen sich alle sieben Masken aus dem Menü und zeigen ihre Listen.
- Nicht geprüft: Anlegen, Ändern und Löschen in diesen sieben Masken gegen die echte
  Datenbank und von Hand im Browser. Die Regeln dazu sind nur durch die Tests belegt.

## Ein Stolperstein beim Zusammenbau

Die beiden neuen Module antworteten zuerst mit «nicht gefunden»: Der Server merkt sich in
`src/Helios.Api/obj/…/Helios.Api.MvcApplicationPartsAssemblyInfo.cs`, welche Module
Schnittstellen enthalten, und erneuert die Datei nicht von selbst. Bekommt ein Modul seine
erste Maske, ist diese Datei (und die zugehörige `.cache`) vor dem Bauen zu löschen.

## Offen

- Fragen C-011 bis C-016 im Abweichungsregister.
- Löschsperren «wird noch verwendet» für Typen, Bank, Anrede und Artikelkategorie, sobald
  die verwendenden Masken gebaut sind.
- Die Maske «Kundengruppe» ruft im Original eine Typ-Gruppe mit dem Schlüssel 1 auf, die es
  nicht gibt; ihre Auswahl ist dort leer.
