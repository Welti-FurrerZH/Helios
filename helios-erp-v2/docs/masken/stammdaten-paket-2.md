# Stammdaten, Paket 2: Firma, Bereich, Artikelgruppe, Funktion, Adressen Filterbegriffe, Länder

Stand: 12.11.2026 · Auftragsvorlage für die Agenten: [`_auftrag-maske.md`](_auftrag-maske.md)

## Übersicht

| Maske | Menü | Original | Modul, Pfad der API | Übernommen |
|---|---|---|---|---|
| Firma | Stammdaten | `Company`, `tblCompany`, `tblCompanyDetail` | Systemverwaltung, `api/v1/system/company` | 18 Felder der einen Firma ergänzt |
| Bereich | Stammdaten | `CompanyDepartment`, drei Tabellen | Systemverwaltung, `api/v1/system/departments` | 27 Bereiche, 62 Sparten, 37 Standorte |
| Artikelgruppe | Stammdaten › Artikel | `ItemGroup`, `tblItemGroup` | Artikel, `api/v1/item/groups` | 10 |
| Funktion | Stammdaten › Ressource | `ResourceFunction`, `tblEmpVehFunction` | Mitarbeiter, `api/v1/employee/functions` | 65 (2 nicht aktiv) |
| Adressen Filterbegriffe | Extra | `TextFilter`, zwei Tabellen | Adressen, `api/v1/address/filter-terms` | 2 Gruppen, keine Begriffe |
| Länder (keine Maske) | – | `tblCountry` | Adressen, `api/v1/address/countries` | 234 |

Damit sind 17 der 67 Menüpunkte gebaut. Das Modul Mitarbeiter hat seine erste Maske.

## Entscheide je Maske

**Firma.** Die Firma ist der Mandant: Die Maske zeigt und ändert nur die eigene Firma, ohne
Liste, ohne Neu und Löschen. Das Original führt mehrere Angaben in Feldern, deren Name etwas
anderes sagt; im Nachbau heissen sie nach ihrem Inhalt:

| Feld im Original | Inhalt | Feld im Nachbau |
|---|---|---|
| «Drucker rotes Papier» (`strRedPaperPrinter`) | QR-IBAN | QR-IBAN; der Drucker bleibt ein eigenes Feld |
| «Ordner» (`strFolder`) | Ziffern vor der Kundennummer in der Zahlungsreferenz | Vorsatz der Zahlungsreferenz |
| «Rechnungsdrucker» mit Wert «1» | Referenz ohne Kundennummer | Schalter «Referenz ohne Kundennummer» |
| `IsWorkFlow` | Valutadatum der Rechnung änderbar | gleichnamiger Schalter |

Die Übernahme ordnet nach Inhalt zu (eine gültige IBAN im Druckerfeld wird zur QR-IBAN). Die
Firma hat genau eine Adresse; das Original erlaubte mehrere Adresszeilen, las aber immer nur
eine. «Anmeldung erlaubt» ändert nur ein Administrator, nach Rückfrage: Wer es ausschaltet,
beendet sofort alle Sitzungen der Firma, auch die eigene.

**Bereich.** Ein Bereich mit seinen Sparten und Standorten wird wie im Original gemeinsam
gespeichert. Die Texte (Kopf, Fuss, Bedingungen, Ort, Bemerkungen) gibt es in vier Sprachen.
Nummer und Abkürzung steuern die Nummernkreise von Offerte und Auftrag und bleiben
unverändert. Mehrere Bereiche dürfen dieselbe Nummer tragen (zwei tragen 260) und teilen
sich dann einen Nummernkreis.

**Artikelgruppe.** Der Typ kommt aus der Typ-Gruppe 1078. Rund 110 Prozeduren vergleichen ihn
mit festen Nummern (1, 2, 3, 4, 5, 9); gespeichert wird deshalb wie im Original die Nummer.

**Funktion.** Funktionen, Fähigkeiten, Beurteilungen (für Mitarbeitende) und Fahrzeugtypen in
einer Tabelle, unterschieden durch die «Auswahl» (Typ-Gruppe 1051) und die Spezifikation
(Typ-Gruppe 1056). Die Einsatzplanung fragt einzelne Nummern fest ab; sie bleiben erhalten.
Eine Funktion, die anderen als Ersatzfunktion dient, lässt sich nicht löschen.

**Adressen Filterbegriffe.** Zwei feste Gruppen, «Kategorie» und «Branche», mit ihren
Begriffen. Im Original ist die Maske sichtlich aus einer Dokument-Maske kopiert und nicht
fertig angepasst (mehrere Aktionen zeigen auf Tabellen, die es in der Maske nicht gibt); die
Begriffstabelle ist leer.

**Länder.** Das Original hat eine Ländertabelle ohne Pflegemaske. Im Nachbau ist sie eine
Auswahlliste für spätere Masken. Namen in Französisch, Italienisch und Englisch sind
vorgesehen, aber leer: Das Original führt nur einen Namen je Land.

## Was andere Masken davon verwenden

- `ListDepartmentOptions` (Bereiche mit Sparten und Standorten), `GetDepartment`.
- `ListItemGroupOptions(Typ)`, `ListResourceFunctionOptions(Art, Ziel)`,
  `ListFilterTermOptions`, `ListCountryOptions(Sprache)`.
- Übernahmen anderer Masken lösen alte Länder-Nummern über `CountryImport.LoadIdMapAsync` auf.

## An den Daten geprüft und berichtigt

Ein Agent schloss aus `usp_INVO_NO_GetInvoiceNo`, das Original könne für Bereiche mit einer
Nummer über 9 keine Rechnungsnummer bilden. Das trifft nicht zu: Alle 27 Bereiche tragen
dreistellige Nummern, und die 17'762 Rechnungen von 2026 haben fortlaufende siebenstellige
Nummern. Die Prozedur ist bei dieser Firma offenbar nicht im Einsatz. Wie die
Rechnungsnummer wirklich entsteht, ist beim Bau der Rechnung zu klären (C-019).

## Geprüft am 12.11.2026

- 1'558 Tests laufen durch.
- Paket 1 nachgeholt: Anlegen, Ändern, Konflikt bei veraltetem Stand und Löschen in allen
  sieben Masken gegen die echte Datenbank, mit eigens angelegten Datensätzen.
- Paket 2: Alle Masken liefern über die API die übernommenen Mengen und öffnen sich im
  Browser aus dem Menü. Ein zweiter Lauf der Übernahme ändert nichts mehr.
- Nicht geprüft: Schreiben in den Masken von Paket 2 gegen die echte Datenbank und von Hand
  im Browser.

## Offen

- **Firmenzuordnung und Bereich verbinden:** `tblUserCompany.intCompDepID` exportieren, Spalte
  `department_id` an der Firmenzuordnung, Feld in der Maske «Firmenbenutzer».
- **Sitzung erweitern:** Bereich, Hauswährung, Drucker der Firma als Rückfall, Exportpfad.
- **Löschsperren** «wird noch verwendet», sobald die verwendenden Masken stehen.
- **Preisliste, Sprache, Land der Firma** als Auswahl, sobald die Stammdaten stehen; bis dahin
  bleibt die alte Nummer erhalten.
- **Logo der Firma** und Dateiablage; **Verzeichnisse** auf dem Dateiserver brauchen im Web
  einen anderen Weg.
- **Stände der Nummernkreise** (`xst_AutoId`) für Offerte, Auftrag und Dossier.
- Fragen C-017 bis C-020 im Abweichungsregister.
