# Umsetzung der Entscheide vom 12.11.2026

Der Auftraggeber hat die 37 offenen Fragen beantwortet. Wortlaut und Entscheid je Frage stehen
im Register [abweichungen-vom-original.md](../abweichungen-vom-original.md), Abschnitt C. Dieses
Dokument hält fest, was davon sofort umgesetzt wurde und was mit späteren Paketen folgt.

## Umgesetzt

| Entscheid | Umsetzung | Nachgetragene Altdaten |
|---|---|---|
| C-020 «Aktiv» nur für Administratoren | Server lehnt die Änderung für andere ab (Funktion, Fahrzeug, Mitarbeiter, Agenturmitarbeiter, Agenturfahrzeug, Adresse, Kontaktperson, Kunde); die Oberfläche sperrt das Feld | – |
| C-032 Heikle Mitarbeiterdaten | Grund der Absenz, Führungszeugnis, Lohnart, Feriensaldo; lesbar und änderbar nur für Administratoren | 284'020 Absenzgründe, 1'098 Mitarbeiter |
| C-033 Abacus führt die Personalien | Personalien ausser bei Typ 3 gesperrt; Personalnummer ändert nur ein Administrator | – |
| C-036 Agentur-Ressourcen | Eine Nummernfolge (Zählertabelle); Zeiträume in beiden Masken sofort gespeichert, neue Überschneidungen gesperrt | – |
| C-034 Liefer- und Abholadresse | Beide Felder am Kunden | 5 Abholadressen; keine Lieferadresse (siehe unten) |
| C-035 Drei Kunden | 2 ohne Adresse, 1 mit neuer Nummer übernommen | 4 Kunden (einer war seit dem letzten Export neu) |
| C-025 Mehrsprachige Artikeltexte | Bezeichnung und Beschreibung de/fr/it/en; Auswahl liefert die Sprache des Belegs | 330 Artikel |
| C-005 Eine Hauswährung | Wechsel in einem Schritt; nicht löschbar; Sperre in der Datenbank | – |
| C-007 Benutzer ohne gültige Rolle | Ersatzrolle ohne Zugriff | 66 Rechte-Einträge entfernt, 11 Benutzer betroffen |
| C-014 Stellvertreter früherer Mitarbeitender | Übernommen, in der Maske als «früherer Benutzer» | 62 Zuordnungen |
| C-023 «Anhänge verwalten» | Maske, Menüeintrag, Übernahme und Tabelle entfernt; 23 Rechte-Einträge der Maske gelöscht | – |

Damit sind 36 von 66 Menüpunkten gebaut (vorher 37 von 67).

## Befund: «Lieferadresse» im Altsystem

`tblCustomer.intDeliveryAddrID` enthält bei 1'774 Kunden Werte zwischen 16 und 5'891. Adressen
tragen Schlüssel ab 2'000'001. Die Werte stammen aus einem einmaligen Import aus dem
Vorgängersystem Movineo (`xsp_MOVINEO_ImportAddressKunde` schreibt dessen Kundennummer in diese
Spalte; `xsp_MOVINEO_ImportLager` sucht darüber den Kunden). Echte Lieferadressen gibt es im
Bestand keine. Die Übernahme lässt Werte unter 2'000'001 weg; das Feld «Lieferadresse» steht
leer zur Verfügung.

## Abgeleitete Nummernkreise (C-019, C-031, C-035)

Quelle: Zählertabelle `xst_AutoId` und die vergebenen Nummern.

| Beleg | Regel | Stand am 12.11.2026 |
|---|---|---|
| Adresse | fortlaufend ab 2'000'001; Nummer = interne Id (bei 74'342 von 74'343 Adressen) | 2'076'546 |
| Kunde | fortlaufend ab 20'000'001; Nummer = interne Id (bei 37'372 von 37'379 Kunden) | 20'042'856 |
| Rechnung | ein Zähler `INVOICE_NO` über alle Bereiche; 2026 lückenlos eindeutig (17'778 Rechnungen) | 1'256'964 |
| Offerte | Kürzel des Bereichs + Jahr + «-» + laufende Nummer ab 1001 (`usp_QUOT_NO_GetQuotationNo`), z. B. `3002026-1878` | je Bereich und Jahr |
| Auftrag | Zähler je Bereich `ORDER_NO_<Kürzel>` | je Bereich |

Adresse und Kunde entsprechen dem Nachbau («höchste + 1»). Rechnung, Offerte und Auftrag werden
mit diesen Masken so gebaut.

## Geprüft

- Build ohne Fehler; 2'948 Tests bestehen.
- Fünf Migrationen angewendet (Ressourcen, Kunden, Artikel, Finanzen, Offerten).
- Übernahme: Probelauf, echter Lauf, Wiederholung (zweiter Lauf ändert nichts).
- Gegen PostgreSQL als Administrator: heikle Angaben und Absenzgründe werden geliefert;
  gemeinsame Nummernfolge (drei Anlagen abwechselnd: 8'004'655, …656, …657); Zeitraum am
  Agenturmitarbeiter mit Überschneidungssperre; Hauswährung nicht löschbar; Artikel in
  Französisch; «Anhänge verwalten» liefert 404 und fehlt im Menü.

Nicht geprüft: das Verhalten für Nicht-Administratoren gegen die laufende Anwendung (es gibt
lokal keinen zweiten Testbenutzer; gedeckt durch automatische Tests mit Speicher-Attrappen);
der Wechsel der Hauswährung gegen die Datenbank; die Bedienung der Formulare von Hand.

## Folgt mit späteren Paketen

- **Druck (C-018, C-029):** einfache Formatierung in Textblock, Vertrag, Mailtext und
  Druckvorlage; Vorlagen in der Anwendung anpassbar, Ausgabe als PDF. Eigenes Paket vor der
  Offerte.
- **Rechnung (C-001, C-002, C-011, C-012, C-013, C-019):** Exportkontierung bleibt aus;
  QR-Referenz an Abacus; Bankvorschlag ist die eingetragene Bank; QRR mit QR-IBAN, sonst SCOR.
- **Offerte (C-022):** automatische Nachfass-Mail.
- **Währung löschen (C-004):** mit den Belegen.
- **Bilder der Mitarbeiter (C-032):** mit dem Dateispeicher.
- **Abgleich mit Abacus (C-033):** Schnittstelle oder Importdatei ist zu klären.

## Noch offen beim Auftraggeber

- C-016 / C-021: Typ der Kundengruppe behalten oder entfernen («Ja machen wir mal» war nicht
  eindeutig; das Feld ist vorerst geblieben).
- C-024: Titel der 25 Textblöcke ohne deutschen Titel (Inhalt, den die Firma liefern muss).
- C-027: Bedeutung der Nummern 1000–1002 in der Projektcheckliste (wird beim Dossier aus dem
  Code geklärt).
- C-032: Soll der Grund für harmlose Absenzarten allgemein sichtbar sein?
- C-033: Wie liefert Abacus die Mitarbeiter; Typwechsel nur für Administratoren?
