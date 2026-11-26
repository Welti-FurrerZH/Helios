# Stammdaten, Paket 5: Kunde, Mitarbeiter, Artikelpreise, Agenturmitarbeiter, Agenturfahrzeug

Stand: 12.11.2026 · Auftragsvorlage für die Agenten: [`_auftrag-maske.md`](_auftrag-maske.md)

## Übersicht

| Maske | Menü | Original | Modul, Pfad der API | Übernommen |
|---|---|---|---|---|
| Kunde | Stammdaten › Kunde | `Customer`, `tblCustomer` | Kunden, `api/v1/customer/customers` | 37'376 (62 gelöscht); 3 nicht übernommen |
| Mitarbeiter | Stammdaten › Ressource | `Employee`, fünf Tabellen | Ressourcen, `api/v1/employee/employees` | 1'348 Mitarbeiter (870 gelöscht), 1'624 Führerscheine/Bewilligungen, 3'731 Qualifikationen, 284'024 Absenzen |
| Artikelpreise | Stammdaten › Artikel | `ItemPrice`, `tblItemPrice`, `tblItemPriceDetail` | Artikel, `api/v1/item/prices` | 56 aktive Preislisten mit Perioden, rund 17'900 Preise; 33 nicht übernommen |
| Agenturmitarbeiter | Stammdaten › Ressource › Agentur | `TmpEmployee`, `tblTempResource` | Ressourcen, `api/v1/employee/agency-employees` | 3'298 (2'181 gelöscht), 9'288 Zeiträume |
| Agenturfahrzeug | Stammdaten › Ressource › Agentur | `TmpVehicle`, `tblTempResource` | Ressourcen, `api/v1/employee/agency-vehicles` | 384 (135 gelöscht), 3'077 Zeiträume |

Dazu angeschlossen: das Feld «Dokument» an Druckvorlage (3 Vorlagen verknüpft) und
Projektcheckliste (1'674 Punkte verknüpft, 162 verweisen auf Dokumente, die nicht übernommen
sind) sowie «Fahrer» und «Stlv. Fahrer» am Fahrzeug (44 Fahrzeuge verknüpft).

Damit sind 37 der 67 Menüpunkte gebaut; alle Masken unter «Stammdaten» stehen.

## Entscheide je Maske

**Kunde.** Kunde mit Adresse (fest nach dem Anlegen), Rechnungsadresse, Kundengruppe,
Priorität, Typ, zwei Währungen, Bank, Bereich, Kontierungsvorschlag, Zahlungskondition, Rabatt,
Abrechnungsperioden für Lager und Miete, Sperre und Bewilligungen. Die Liste sucht und blättert
auf dem Server. Der Kunde führt eine Kopie von Name und Nummer seiner Adresse (für Suche und
Sortierung); sie wird beim Speichern des Kunden erneuert, nicht beim Ändern der Adresse
(offen). Die Preisliste ist als alte Nummer aufbewahrt (30'116 Kunden) und fehlt in der
Oberfläche, bis Kunde, Bereich und Firma auf die neue Preisliste verweisen. Für Offerte,
Auftrag und Rechnung gibt es eine Suche (`…/customers/options`), die die Vorschlagswerte des
Kunden mitliefert.

**Mitarbeiter.** Mitarbeiter mit Personalien, Führerscheinen, Bewilligungen, Qualifikationen
(Funktion mit Punkten) und Absenzen. Die Person gehört zum Mitarbeiter. Heikle Angaben sind
nicht übernommen (C-032). Die Auswahl für andere Masken liefert weder Anschrift noch Telefon
noch Geburtsdatum. Nicht gebaut: Auslastungskalender, Dokumente, Druck, SMS.

**Artikelpreise.** Preisliste, Perioden (gültig von/bis) und Preise je Artikel; das Original
führt Liste und Periode in derselben Tabelle. Die Preisfindung ist eine reine, getestete
Funktion (`PriceFinder`) mit Abfrage `…/prices/lookup`: Preisliste des Belegs, sonst des
Kunden; Periode am Stichtag; fehlt der Preis oder ist er 0, gilt die Standardliste der Firma;
Fremdwährung = Preis geteilt durch Kurs, kaufmännisch auf zwei Stellen. Staffelpreise und
Preise je Kunde und Artikel kennt das Original nicht. Auf 5 Rappen rundet das Original nur
Summen; die Funktion dafür steht für die Belege bereit.

**Agenturmitarbeiter und Agenturfahrzeug.** Je eine eigene Tabelle statt der gemeinsamen
`tblTempResource`. Beide führen Agentur (Verweis und freier Text), Funktion, Führerschein,
Bereich und Zeiträume der Verfügbarkeit; die Disposition kann abfragen, was an einem Tag
verfügbar ist. Die Bedienung der Zeiträume unterscheidet sich noch (C-036).

## Befunde aus der Übernahme

- Kunde: 136 Kunden ohne Adresse; 1'774 mit Lieferadresse, die nicht übernommen ist (C-034).
- Mitarbeiter: 100 ohne Person, 235 teilen ihre Person, 67 mit Bild; 15'673 Absenzen gehören
  zu Mitarbeitern, die nicht im Export sind; 2'704 Absenzen mit ungültigen Zeiten gelten
  ganztägig.
- Agentur: 446 Agenturmitarbeiter und 51 Agenturfahrzeuge verweisen auf eine Agentur, die es
  nicht mehr gibt; 22 bzw. 7 ohne Namen.
- Artikelpreise: 33 Preise ohne Artikel, 2 überschneidende Perioden.

## Geprüft

- Build ohne Fehler; 2'916 Tests bestehen (nach den Nachbesserungen).
- Migrationen für vier Module erzeugt und angewendet.
- Übernahme: Probelauf, echter Lauf, Wiederholung (zweiter Lauf übernimmt nichts doppelt; das
  Nachtragen von Dokument und Fahrer zählt beim zweiten Lauf 0).
- Alle fünf Masken im Browser geöffnet; sie zeigen die übernommenen Daten.
- Schreibwege gegen PostgreSQL: Kunde, Mitarbeiter mit Absenzen, Agenturmitarbeiter und
  Agenturfahrzeug mit Zeiträumen, Preisliste mit Periode und Preis, Preisabfrage (mit Kurs und
  ausserhalb der Periode), Sperren für überschneidende Perioden und doppelte Preise.

Nicht geprüft: die Auswahl «Dokument» und «Fahrer» in der Oberfläche von Hand; das Kopieren
einer Preisperiode; die Bedienung der Formulare von Hand.

## Nachbesserungen nach dem Zusammenführen

- **Konflikterkennung bei Unterzeilen:** Agenturmitarbeiter, Fahrzeug und Mitarbeiter führen
  einen Zähler `revision`, der sich bei jeder echten Änderung erhöht, auch wenn nur Zeiträume,
  Führerscheine oder Qualifikationen betroffen sind. Vorher blieb die Versionsmarke gleich, und
  zwei gleichzeitige Änderungen wurden nicht als Konflikt erkannt (gegen PostgreSQL geprüft:
  vorher 200, jetzt 409).
- **Löschsperren:** Agentur mit Agenturmitarbeitern oder Agenturfahrzeugen (auch kein Wechsel
  des Bereichs); Funktion mit Fahrzeugen, Agenturfahrzeugen, Agenturmitarbeitern oder
  Qualifikationen; Kundengruppe mit Kunden. Die Sperren von Artikelgruppe und Artikelkategorie
  haben jetzt Tests.
- **Fahrer am Fahrzeug:** Ändert oder leert ein Benutzer den Fahrer, wird der alte Schlüssel
  geleert; ein späterer Übernahmelauf setzt ihn nicht wieder.
- **Währung und Bank am Kunden:** eigene Auswahllisten, die nur eine Anmeldung verlangen
  (`…/currencies/options`, `…/banks/options`); die Bank ohne IBAN und Kontonummer. Die
  Finanzmasken melden Änderungen an diese Listen weiter.

Gegen PostgreSQL geprüft: Löschsperre der Agentur, Konflikt bei reiner Zeitraum-Änderung, keine
neue Version ohne Änderung, beide Auswahllisten. Nicht gegen die Datenbank geprüft: die
Löschsperren von Funktion und Kundengruppe (durch Tests mit Speicher-Attrappen gedeckt) und
der geänderte Fahrer-Nachtrag.

## Offen für später

- Kopie des Adressnamens am Kunden wird beim Ändern der Adresse nicht erneuert (braucht ein
  Ereignis des Moduls Adressen).
- Preisliste an Kunde, Bereich und Firma ist noch die alte Nummer; mit der Umstellung auf die
  neue Preisliste kommt das Feld in die Oberfläche.
- Bedienung der Zeiträume bei Agenturmitarbeiter und Agenturfahrzeug angleichen (C-036).
- Artikel mit Preisen lässt sich löschen; die Art einer Funktion lässt sich ändern, obwohl sie
  verwendet wird.
- Abacus-Schnittstelle (im Original meldet ein Trigger jede Kundenänderung).

