# Fragen an den Auftraggeber (gestellt und beantwortet am 15.12.2026)

Gesammelt aus dem Register (`abweichungen-vom-original.md`, Abschnitt C), der WMS-Gliederung
(`geschaeft/wms-gliederung.md` § 8) und dem Prüfbericht der Mietperioden. Jede Frage hatte eine **vorläufige Annahme**,
nach der Helios gebaut war.

## Antworten vom 15.12.2026 (Register C-096 und C-097)

Alle 56 Fragen sind beantwortet. **Wie die Annahme:** 1, 2, 5, 6, 9 bis 12, 14 bis 18, 20 bis 26, 28 bis 51 und
53 bis 56; die Frage 7 (a, b) bleibt offen beim Fachbereich, Helios zeigt beide Palettenzahlen. **Anders als die
Annahme** (mit Folge):

| Nr. | Antwort | Folge |
|---|---|---|
| 3 | Serienläufe vom Januar 2026: **nachfakturieren**. | Der Fachbereich stellt die Differenz in Rechnung, am einfachsten noch im Altsystem vor dem Stichtag (in Helios sperrt «fakturiert bis» die Perioden); Liste der Positionen und Beträge mit den Fachlisten. |
| 4 | Mehrdeutige verwaiste Perioden: **paaren**. | Die Übernahme der Rechnungen paart sie über gleichwertige Zeilen (Nachzug der Übernahme). |
| 7 c | Umgelagertes Stück in «Paletten (Lagerjournal)» **nur am neuen Fach** zählen. | Einstellung `Helios:Warehouse:Wms:JournalPalletsRelocationAtBothBins` = `true` ab dem Stichtag für alle Lagerkunden. |
| 8 | Abweichungen Bestand gegen Seriennummern: **im Zweifel gilt der Bestand**. | Der Fachbereich klärt die Liste weiterhin zuerst; der Abgleich des Administrators richtet den Rest nach dem Bestand statt nach den Seriennummern (Nachzug WMS-Kern in W6). |
| 13 | Erfassung der Sendungsverfolgung am Stichtag: **nicht nötig**. | Die Tracking-Pakete der Welle W7 (TRE, TRA, TRO, TRU) rücken hinter den Stichtag; die Grundlage TRK aus W5 bleibt. |
| 19 | **Eigener Bereich «WMS»** im Menü, Aussehen wie XS:Lager; nur Funktionen und Tabellen bauen, die XS:Lager wirklich nutzt (XS:Lager ist eine Kopie von XS:Dispo mit vielen ungenutzten Teilen). | Eigenes Menü «WMS» (Paket OW, W6); im Code bleibt das WMS beim Lager, weil es Lagerorte, Bestände, Journal und Buchungen teilt (Rückfrage 15.12.2026: eigener Bereich, kein eigenes Code-Modul). |
| 27 | Absender der Mails: **persönliche Adresse** des Sachbearbeiters (auch für die Nachfass-Mail). | Einstellungen auf «senden als Sachbearbeiter»; das Mailkonto des Servers braucht in Exchange das Recht «Senden als» (Informatik). |
| 52 | **Keine eigene Maske** für Hersteller. | Wie im Original: Hersteller pflegt das Kundenportal (und die Übernahme); am Kundenartikel bleiben sie wählbar. |

**So antworten (für künftige Fragen):** Es genügt die Nummer und «wie Annahme» oder die abweichende Antwort.

Übersicht:

| Teil | Wann nötig | Fragen |
|---|---|---|
| 1 Rechnung und Miete | vor dem ersten Mietlauf in Helios | 1–6 |
| 2 WMS, Gruppe B | vor dem Stichtag | 7–22 |
| 3 Geschäftskern, vorläufige Entscheide | vor der Abnahme | 23–45 |
| 4 WMS, Gruppe C | bei der Abnahme | 46–56 |
| 5 Aufgaben für den Fachbereich | vor der Schlussübernahme | keine Frage |

---

## 1. Rechnung und Miete (vor dem ersten Mietlauf in Helios)

| Nr. | Frage | Vorläufige Annahme (so gebaut) |
|---|---|---|
| 1 | **Merkmal «Storno»** (C-092): Helios erkennt eine Storno-Gutschrift daran, dass ihre Zeilen eine unveränderte Abschrift der Rechnungszeilen sind (gleiche Menge, gleicher Faktor, Preis und Rabatte). Nur dann werden die Mietperioden wieder frei. Genügt das, oder braucht die Gutschrift ein ausdrückliches Kennzeichen «Storno»? | Die unveränderte Abschrift genügt. Eine Teil-Gutschrift gibt nur ihre Perioden frei, eine Kulanz- oder Preisgutschrift nichts. |
| 2 | **Bestätigung der Vorausfakturierung** (C-093): Wer über 12 Monate im Voraus verrechnet, muss bestätigen. Diese Bestätigung steht heute im Protokoll (Benutzer, Dossier, Datum). Soll sie zusätzlich im Rechnungsjournal sichtbar sein? | Nur im Protokoll. |
| 3 | **Serienläufe vom 21./23. Januar 2026:** Die Faktoren wurden nach dem Entwurf von Hand gesetzt. Nach der Regel C-078 ergäbe sich gut CHF 76'000 mehr; dazu kommen nie verbuchte Entwürfe aus dem Sommer 2025 von rund CHF 36'700. Belassen (abschreiben) oder nachfakturieren? Vorher wäre lesend zu prüfen, ob die Beträge anderswo verrechnet wurden. | Belassen: Helios fakturiert vor «fakturiert bis» nichts nach. |
| 4 | **Mehrdeutige verwaiste Mietperioden:** 1'733 übernommene Perioden (1'492 mit mehreren gleichen Perioden derselben Position, 241 mit mehreren passenden Rechnungszeilen) lassen sich keiner Rechnungszeile eindeutig zuordnen. Auf verbuchten Rechnungen (1'550) sperren sie ihre Zeit trotzdem, es gibt also keine Doppelfaktura. Weil sie an keiner Zeile stehen, gibt ein Storno sie aber nicht frei. Darf Helios sie über gleichwertige Zeilen paaren? Welche der gleichen Zeilen eine Periode erhält, ändert am Betrag nichts. | Heute nicht zugeordnet. Empfehlung: paaren. |
| 5 | **77 Lücken an 45 Positionen:** Zwischen verbuchten Perioden liegt Zeit, für die nie eine Rechnung gestellt wurde. Nach der Regel wären das 4'704 Einheiten bzw. CHF 85'110.60. Sollen diese Lücken geprüft und von Hand nachfakturiert werden, oder gelten sie als erledigt? | Erledigt: Helios fakturiert vor «fakturiert bis» nichts nach. Die Liste der Lücken liegt aus dem Prüflauf vor. |
| 6 | **Zur Kenntnis bestätigen:** (a) Die Mindestmenge 5 gilt wie im Altsystem. (b) Zwei Positionen sind lange im Voraus verbucht (bis 31.10.2032 bzw. 30.11.2030); Helios übernimmt sie so und verrechnet bis dahin nichts. | wie beschrieben |

## 2. WMS: vor dem Stichtag (Gruppe B)

| Nr. | Frage | Vorläufige Annahme (so gebaut) |
|---|---|---|
| 7 | **Zwei Palettenzahlen** (Q-WK-7): XS:Lager zählt «Paletten» auf zwei Arten, die für denselben Lagerkunden und Tag verschieden ausfallen (Beispiel: 4 gegen 5). (a) Welche Zahl ist Grundlage der Lagergebühren: «Paletten (Seriennummern)» (Nachtlauf, Liste «Paletten heute») oder «Paletten (Lagerjournal)» (Liste «Anzahl Paletten am Tag»)? (b) Ist gewollt, dass die erste Zahl Stücke auslässt, die über einen Auftrag eingelagert wurden, und einen Mengenartikel höchstens als eine Palette zählt? (c) Darf Helios in der zweiten Zahl ein umgelagertes Stück nur noch am neuen Fach zählen? Heute zählt es am alten und am neuen Fach, bis es am alten Fach abgeht. | Helios zeigt beide Zahlen mit eigenem Namen. (a) offen; (b) wie bisher; (c) wie bisher, die Berichtigung ist eingebaut und abgeschaltet. |
| 8 | **Abweichungen aus den bisherigen Handbuchungen** (Q-WK-8): Die Desktop-Maske von XS:Lager ändert den Bestand, ohne die Seriennummern zu ändern. Nach der Übernahme stimmen Bestand und Seriennummern dort nicht überein. Wer klärt die Abweichungsliste vor dem Stichtag, und gilt im Zweifel der Bestand oder die Seriennummer? | Der Probelauf liefert die Liste; der Fachbereich klärt sie vor dem Stichtag. Den Rest gleicht der Administrator am Stichtag an die Seriennummern an. |
| 9 | **Portalkonten** (F-10): Alle 126 Portalbenutzer setzen am Stichtag per Mail-Link ein neues Passwort. Ist das zumutbar, und wer informiert die Lagerkunden? | Ja; Welti-Furrer informiert. Master-Konten werden deaktiviert übernommen. |
| 10 | **Zweiter Faktor** für die Anmeldung am Kundenportal (P-F1)? | Nein, aber vorbereitet. |
| 11 | **Mailadressen des Portals** (P-F2): Adresse der Disposition und Absender? Sollen Meldungen über gelöschte Aufträge auch an die Disposition gehen? | Die Adressen trägt der Auftraggeber ein; Löschmeldungen gehen auch an die Disposition. |
| 12 | **Sitzungsdauer im Portal** (P-F3): 60 Minuten ohne Aktivität, höchstens 12 Stunden? | Ja, als Einstellung. |
| 13 | **Sendungsverfolgung** (F-6): Wer erfasst die Stufen 21–29 und 31–39 heute, mit welchem Gerät und welchen Texten? Muss das am Stichtag laufen? | Ja, als Seite der Scanner-App. |
| 14 | **Box-Tracking** (F-7, Relocation Utility): Ist es noch in Gebrauch, und wie lange sind die Daten aufzubewahren? | Nicht in Gebrauch; die Daten werden archiviert, nicht übernommen. |
| 15 | **Bestandshistorie** (F-9): Genügt es, nur die 11'268 Tagessummen zu übernehmen statt der 2,5 Mio. Detailzeilen? | Ja; die Detailzeilen lassen sich bei Bedarf übernehmen. |
| 16 | **Seriennummern-Journal des ERP-Mietmaterials** (Q-WK-3, 3,3 Mio. Zeilen): Genügen die Zeilen ab 2020, alle Zeilen offener Mietpositionen und die letzte Zeile je Seriennummer? | Ja. |
| 17 | **Excel-Mappen** (F-12): Die 16 Excel-Mappen und «Tracking» durch Listen in Helios mit Excel-Export ersetzen? | Ja. |
| 18 | **Rechte der 8 WMS-Rollen** auf den neuen Masken (F-WM-6)? | Der Administrator vergibt sie nach einem Bericht der heutigen Rechte. |
| 19 | **Menü** (F-WM-7): WMS-Masken an ihren Plätzen wie in XS:Lager oder in einem eigenen Untermenü «WMS»? | An ihren Plätzen wie in XS:Lager. |
| 20 | **Barcode-Sonderregeln** (F-S5): Welche Lagerkunden haben Etiketten mit «ima», «uzh» oder mit Endung «87…»/«71…» (Artikelnummer statt Seriennummer)? | Die Regeln gelten wie heute für alle, bis sie zugeordnet sind. |
| 21 | **Standort der Scanner-Benutzer** (F-S7, heute «Kaderstufe»): Bleibt er je Benutzer? Was bedeutet «IET»? | Standort je Benutzer wie heute; «IET» ohne Datumsgrenze. |
| 22 | **Gesperrten Auftrag am Scanner freigeben** (F-S9), wenn der Bearbeiter fehlt: Wer darf das? | Die Lagerleitung in der Maske «Handscanner» mit dem Recht «Löschen». |

## 3. Geschäftskern: vorläufig umgesetzte Entscheide (vor der Abnahme bestätigen)

**Offerte**

| Nr. | Frage | Vorläufige Annahme (so gebaut) |
|---|---|---|
| 23 | **Optionale Etappen** (C-038): Zählen sie zum Total von Offerte und Auftrag (wie heute in der Maske) oder nicht (wie im Druck)? | Sie zählen wie in der Maske zur Summe und werden zusätzlich getrennt ausgewiesen. |
| 24 | **Gesamtrabatt auf Gebühren** (C-039): Soll ein Gesamtrabatt auf Gebührenartikel wirken, die als rabattberechtigt markiert sind? | Ja, wie im Original. Ein Zeilenrabatt gilt für Gebühren nie. |
| 25 | **Eine Offerte für mehrere Dossiers** (C-040): Darf dieselbe Offerte zu mehreren Dossiers gehören? | Ja, wie im Original, mit Hinweis beim Wählen. |
| 26 | **Fest eingebaute Vorgaben** (C-041): Heute füllt das Programm bestimmte Benutzer (Berater, Verkäufer) und für einen Bereich eine Zahlungskondition fest vor. Sollen solche Vorgaben bleiben? | Keine fest eingebauten Benutzer; in der Offerte eine einstellbare Vorgabe; die Zahlungskondition kommt vom Kunden. |
| 27 | **Absender der Mails** (C-042): Offerten und Rechnungen versendet neu der Server. Mit der persönlichen Adresse des Sachbearbeiters (das Mailkonto braucht dafür das Recht «Senden als») oder mit einer gemeinsamen Adresse und Antwort an den Sachbearbeiter? Gilt das auch für die Nachfass-Mail? | Gemeinsame Adresse, Antwort an den Sachbearbeiter; per Einstellung umschaltbar. |
| 28 | **Nachfass-Mail** (C-043): Soll die neue Offerte als PDF beiliegen? Passt das Versandfenster Montag bis Freitag 08:00–17:00? Wie wird bei Pauschalofferten nachgefasst? | Ohne Anhang; Versandfenster wie genannt, einstellbar; bei Pauschalofferten Rabatt auf den Pauschalbetrag. |
| 29 | **Genehmigung je Verkehrsträger** (C-050): Steigt der Verkauf später über den freigegebenen Betrag, soll die Genehmigung dann von selbst fallen? | Nein, sie bleibt stehen wie im Original. |

**Dossier**

| Nr. | Frage | Vorläufige Annahme (so gebaut) |
|---|---|---|
| 30 | **Dokumente aus Checklistenpunkten** (C-045): 1'042 Punkte erzeugen heute ein Dokument (meist aus Word- oder List-&-Label-Vorlagen, die es nicht mehr gibt). Welche Dokumente werden gebraucht und sollen als neue Druckvorlagen entstehen? | Der Schritt zeigt die Aktion gesperrt mit «folgt». |
| 31 | **Abgeschlossene Altdossiers** (C-046): (a) Dossiers mit Abschlussdatum, aber anderer Abschlussart: als abgeschlossen oder als offen übernehmen? (b) Wofür werden Dossiers «inaktiv» gesetzt? | (a) wie sie sind, also abgeschlossen; (b) inaktive Dossiers bleiben lesbar, der Administrator kann sie wieder aktivieren. |
| 32 | **Listen «Transferierte Aufträge» und «offene Akonto»** (C-047): Werden sie benutzt? | Nicht Teil des Dossiers. |
| 33 | **Abschlussdatum ändern** (C-052): Wer darf es setzen, ändern oder entfernen? | Setzen: wer das Dossier ändern darf. Ändern oder entfernen: wer bei «Dossier» das Recht «Löschen» hat, dazu Benutzer mit «Kann Kunde sperren». |

**Auftrag und Disposition**

| Nr. | Frage | Vorläufige Annahme (so gebaut) |
|---|---|---|
| 34 | **Auftrag in einen anderen Bereich kopieren** (C-048): Wird das noch gebraucht? Ohne diese Funktion entfällt die aufwendigste Regel des Auftrags. | Gebaut sind nur das Kopieren im selben Bereich und der Unterauftrag. |
| 35 | **Disponieren in der Auftragsmaske** (C-049): Wer darf das? | Wer die Maske «Auftrag» ändern darf; ein eigenes Recht liesse sich nachrüsten. |
| 36 | **Restmenge in der Planung** (C-056): Der Bedarf disponierter Etappen wird heute vermutlich doppelt abgezogen. Weiter doppelt oder nur einmal? | Nur einmal (berichtigt). |
| 37 | **Gekoppelte Dispositionsbereiche** (C-057): Zwei Bereiche sehen gegenseitig ihre Ressourcen. Gilt die Kopplung weiter, und gibt es weitere Paare? | Kopplung als Einstellung, vorbelegt mit dem heutigen Paar. |

**Rückmeldung**

| Nr. | Frage | Vorläufige Annahme (so gebaut) |
|---|---|---|
| 38 | **Zuschläge und Spesen** (C-060): Entfallen sie in der Rückmeldung (heute ohne Zeile bzw. immer 0)? | Weggelassen. |
| 39 | **Freigabe der Rückmeldung** (C-061): Soll eine Rechnung künftig eine abgeschlossene Rückmeldung voraussetzen? | Nein, wie heute ohne Freigabe. |
| 40 | **Amortisation** (C-063): Gelten die interne Preisliste 83 und der Satz 75 % weiter, je Firma oder je Bereich? | Einstellung der Firma, vorbelegt mit den heutigen Werten. |

**Rechnung und Tablet**

| Nr. | Frage | Vorläufige Annahme (so gebaut) |
|---|---|---|
| 41 | **Storno und Auftragspositionen** (C-065): Soll eine Storno-Gutschrift die Auftragspositionen wieder fakturierbar machen? | Ja, genau die Positionen der stornierten Rechnung. |
| 42 | **Pauschalaufträge** (C-066): Soll die Rechnung den Pauschalbetrag eines Auftrags vorschlagen? | Wie heute nach Positionen; der Pauschalbetrag erscheint als Hinweis. |
| 43 | **Vorschlag und Serie** (C-068): Welche Standardartikel soll eine neue Rechnung vorschlagen? Wird die «Aborechnung» gebraucht, bleibt die Serie ein Mietlauf je Dossier, und wird das Kästchen «Mengen/Stunden wie Auftrag» benutzt? | Standardartikel als Einstellung (wie heute vorbelegt); alles Übrige wie heute. |
| 44 | **Druckbilder und Archiv** (C-069): Braucht es eigene Druckbilder für Lager- und Akontorechnung? Wird das Archiv «Therefore» weiter beliefert? | Ein Druckbild mit Varianten; Archiv als späteres Paket. Für die Abnahme bitte weitere Muster-Rechnungen. |
| 45 | **Alte Rohdaten des Tablets** (C-076, rund 4,6 GB mit Unterschriften): Stunden und Mengen daraus sind übernommen. Die Rohdaten nicht übernehmen? | Nicht übernehmen. |

## 4. WMS: bei der Abnahme (Gruppe C)

| Nr. | Frage | Vorläufige Annahme (so gebaut) |
|---|---|---|
| 46 | **Etiketten** (F-WM-1): als PDF 100 × 50 mm mit QR-Code, das Lagerplatz-Etikett 200 × 65 mm mit Code 128? | Ja; die Masse sind einstellbar. |
| 47 | **Mengenartikel in den Bewegungslisten** mitzählen (F-WM-2)? | Ja, mit Spalte «davon Seriennummern». |
| 48 | **Distanz in der Abrechnungsliste** (F-WM-3)? | Vorgabe-Distanz des Lagerkunden, im Filter wählbar. |
| 49 | **Lagerauftrag abschliessen** (F-WM-4): Beim Auslagern automatisch? Und soll eine Handbuchung «aus Auftrag» die Lieferung bzw. Rücknahme der Etappe abschliessen (wie am Scanner), oder sollen Teillieferungen in mehreren Handbuchungen möglich sein? | Positionen nur auf Knopf mit Rückfrage; die Handbuchung «aus Auftrag» schliesst die Richtung der Etappe nach Rückfrage ab. |
| 50 | **Lieferschein WMS** (F-WM-5): bei jeder Ausgabe ablegen, Status setzen? | Ablegen ja, kein Statusvermerk. |
| 51 | **Lagerplatz-Information** (F-WM-8): Gibt es einen Grund für die fest eingebauten Lagerkunden 4, 5, 6 und 8? | Nein; Auswahl eines Lagerkunden oder «alle». |
| 52 | **Hersteller** in einer eigenen Maske pflegen (F-WM-9)? | Ja. |
| 53 | **Druck je Scannerbuchung** (F-S6, «Smart Device Journal»): noch nötig? | Nein; Beleg auf Abruf. |
| 54 | **Tracking im Kundenportal** (F-T1): zeigen, und mit welchen Angaben? | Ja: Stufe, Text, Zeitpunkt, ohne Namen. |
| 55 | **Falsch erfasste Tracking-Stufe zurücknehmen** (F-T2)? | Ja, nur die aktuelle Stufe, mit dem Recht «Löschen». |
| 56 | **Tracking-Stufen über 30 vor dem Ausbuchen im Lager** (F-T3)? | Ja, mit Rückfrage. |

## 5. Aufgaben für den Fachbereich (keine Frage, vor der Schlussübernahme)

Die Listen dazu erzeugt `scripts/21_fachlisten_mietdaten.py` nach jedem Export neu (Arbeitsmappe ausserhalb des Git).

- 183 Perioden auf 9 übernommenen Rechnungsentwürfen sperren ihre Zeit nicht: Die Entwürfe sind vor dem Abschliessen zu
  prüfen.
- 19 Entwurfsperioden überschneiden eine verbuchte Periode.
- 128 Güter im Kundenlager (11 Kunden) haben keine gültige Lagermiete-Position und lassen sich in Helios nicht auslagern.
- Drei Mietpositionen mit negativem Saldo im Altsystem korrigieren (C-094, entschieden).
- WMS: die Abweichungsliste Bestand gegen Seriennummern klären (Frage 8).
