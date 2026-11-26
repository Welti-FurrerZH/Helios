# Anmeldung, Rechte und Menü

Stand: 11.11.2026 · Modul: Systemverwaltung · Original: Programmstart `Dispo.exe`,
Login-Dialog, Context `Dispo` (Hauptmenü, Version 1.1.0.52), `xst_ContextAccess`

## Was das Original tut

Quelle: `output/analysis/framework/01-start-login-session.md` (Entwurf, nicht gegengeprüft;
die hier verwendeten Aussagen sind an `xsp_Authenticate.sql`, den Tabellen-Definitionen,
`Dispo.resolved.xml` und den Daten selbst nachgeprüft).

- **Anmeldung** mit Firma, Benutzer und Passwort. Aus der Firmenzuordnung des Benutzers
  (`tblUserCompany`) ergeben sich Rolle, Bereich und das Kennzeichen «Administrator».
- **Rechte** je Rolle und Maske in `xst_ContextAccess` mit vier Schaltern: «Berechtigt»,
  «Sichtbar», «Nur Lesen», «Löschen». Geprüft wird nur im Client.
- **Hauptmenü** mit 67 Menüpunkten in den Menüs Stammdaten, Geschäft, Extra und Hilfe. Jede
  Maske ist höchstens einmal offen; gewechselt wird über eine Leiste mit Reitern.
- **Bestand:** 1 Firma, 663 nicht gelöschte Benutzer (davon 159 gesperrt), 22 aktive Rollen,
  617 Firmenzuordnungen, 1'479 Rechte-Einträge. 492 Benutzer können sich heute anmelden.

## Umsetzung im Nachbau

| Schicht | Ort | Inhalt |
|---|---|---|
| Domäne | `src/Modules/Helios.Modules.SystemAdmin/…Domain/Identity/` | Firma, Benutzer, Rolle mit Rechten je Maske, Firmenzuordnung, Sitzung |
| Anwendung | `…Application/Identity/`, `…Application/Navigation/` | Anmelden, Abmelden, Sitzung prüfen, eigenes Passwort ändern, Passwort eines Benutzers setzen, Menü nach Rechten |
| Menükatalog | `…Application/Navigation/menu.json` | Aufbau und Titel des Hauptmenüs; erzeugt aus dem Original mit `scripts/18_export_menu_catalog.py` |
| Datenzugriff | `…Infrastructure/` | Tabellen im Schema `system_admin`, Migration `InitialIdentity`, Passwort-Hash |
| API | `…Api/` | `api/v1/auth/…` (Firmenliste, Anmelden, Abmelden, Sitzung, Passwort ändern), `api/v1/navigation/menu`, `api/v1/system/users/{id}/password` |
| Oberfläche | `web/src/features/auth/`, `web/src/app/` | Anmeldemaske, Passwortwechsel, Rahmen mit Menü, Reitern und Startseite |
| Datenübernahme | `scripts/19_export_identity.py`, `tools/Helios.LegacyImport/` (Befehl `identity`) | Firma, Benutzer, Rollen, Rechte, Firmenzuordnungen; ohne Passwörter |

### Wie die Anmeldung arbeitet

1. Der Browser schickt Firma, Benutzer und Passwort. Stimmen sie, legt der Server eine
   Sitzung an und gibt dem Browser ein zufälliges Sitzungs-Token als Cookie.
2. Das Cookie ist für Skripte der Seite nicht lesbar (`HttpOnly`) und wird von fremden
   Websites nicht mitgeschickt (`SameSite=Strict`). In der Datenbank steht nur sein Hash.
3. Bei jeder Anfrage liest der Server Benutzer, Firmenzuordnung und Rolle neu. Eine Sperre
   oder ein geändertes Recht wirkt deshalb sofort.
4. Ohne gültige Sitzung ist kein Endpunkt erreichbar, ausser Firmenliste und Anmeldung.
5. Jede ändernde Anfrage muss die Kopfzeile `X-Helios-Request` tragen; eine fremde Website
   kann sie nicht setzen.

Abweichung vom Architekturentwurf (`plans/architecture-helios-erp-v2.md`, Abschnitt 8.1):
Dort stehen JWT und Refresh-Token mit Redis. Gebaut ist eine serverseitige Sitzung mit
Cookie. Sie lässt sich sofort beenden, braucht keinen Schlüssel zum Signieren und kein
Token im Speicher des Browsers. Für Geräte ohne Browser (Scanner) kann dieselbe Sitzung
später auch als Kopfzeile übergeben werden.

### Von den vier Schaltern zu den Berechtigungen

| Schalter | Wirkung im Menü | Berechtigung auf dem Server |
|---|---|---|
| «Sichtbar» | Menüpunkt wird angezeigt | – |
| «Berechtigt» | Menüpunkt ist wählbar (sonst grau) | `<maske>.view` |
| «Nur Lesen» aus | – | `<maske>.edit` |
| «Löschen» ein, «Nur Lesen» aus | – | `<maske>.delete` |

Das Kennzeichen «Administrator» ersetzt die Rechte der Rolle nicht (wie im Original); es
steht als eigene Berechtigung `system.administrator` zur Verfügung. Ohne Eintrag hat eine
Rolle auf einer Maske keinen Zugriff (Abweichung A-012). Untermenüs ohne sichtbaren Eintrag
entfallen, wie im Original.

Jede Maske des Katalogs hat einen festen Schlüssel (z. B. `Currency`). Sobald ein Modul
eine Maske baut, erhält sie in `MenuCatalog.cs` ihr Berechtigungs-Präfix (z. B.
`finance.currencies`) und in `web/src/app/screens.tsx` ihre Oberfläche. Menüpunkte ohne
gebaute Maske erscheinen grau mit dem Hinweis «folgt».

### Regeln

1. Eine einzige Fehlermeldung für alle Fälle einer gescheiterten Anmeldung.
2. Nach 5 Fehlversuchen in Folge 15 Minuten Sperre; je Absender-Adresse 10 Versuche pro Minute.
3. Passwort mindestens 12, höchstens 128 Zeichen, ohne den Benutzernamen; gespeichert als
   Einweg-Hash (PBKDF2-HMAC-SHA256, 600'000 Durchgänge, eigener Zufallswert je Passwort).
4. Wer ein neues Passwort erhält, muss es nach der Anmeldung durch ein eigenes ersetzen und
   hat bis dahin keine Rechte. Seine übrigen Sitzungen enden.
5. Eine Sitzung endet nach 12 Stunden ohne Aktivität, spätestens nach 7 Tagen.
6. Ein Administrator kann nur Benutzern der eigenen Firma ein Passwort setzen.

Die Werte der Regeln 2, 3 und 5 stehen im Abschnitt `Helios:Auth` der Konfiguration.
Die Abweichungen vom Original stehen als A-010 bis A-016 und D-005 bis D-008 in
[`../abweichungen-vom-original.md`](../abweichungen-vom-original.md), die offenen Fragen
als C-006 bis C-010.

### Datenübernahme

`scripts/19_export_identity.py` liest die sechs Tabellen nur lesend und schreibt sie nach
`output/export/identity/`. Passwort und Unterschriftsbild werden nicht gelesen. Der Befehl
`identity` der Datenübernahme liest ausschliesslich diese Dateien.

- Passwörter werden nicht übernommen; niemand kann sich anmelden, bevor ein Passwort gesetzt ist.
- Fehlende Rechte-Einträge werden als «voller Zugriff» angelegt, weil das im Original so
  wirkt. Der Bericht nennt sie je Rolle.
- Benutzer ohne gültige Rolle kommen in die Rolle «Ohne Rolle (Altsystem)» mit vollem
  Zugriff (Frage C-007).
- Bei mehrfach vergebenen Benutzernamen behält das aktive Konto den Namen (Frage C-008).

### Ergebnis der Übernahme vom 11.11.2026

| | Gelesen | Übernommen | Nicht übernommen |
|---|---|---|---|
| Benutzer | 690 | 663 (davon 159 gesperrt) | 27 gelöschte |
| Rollen | 23 | 21, dazu die Sonderrolle | 1 gelöschte, 1 einer anderen Firma |
| Rechte-Einträge | 1'479 | 1'365 | 91 zu Rollen, die es nicht mehr gibt; 23 zu zwei Masken ausserhalb des Menüs («Team», eine Testvorlage) |
| Firmenzuordnungen | 643 | 611 | 26 gelöschte, 3 ohne Benutzer, 1 doppelte, 2 widersprüchliche |

- 7 Benutzer tragen einen mehrfach vergebenen Namen und heissen neu `<Name>-<alte Nummer>`.
- 11 Zuordnungen ohne gültige Rolle hängen an der Sonderrolle «Ohne Rolle (Altsystem)».
- Ein Benutzer hat zwei Zuordnungen mit verschiedenen Rollen; keine wurde übernommen. Er
  konnte sich schon im Original nicht anmelden.
- 52 Benutzer haben keine Firmenzuordnung und können sich wie bisher nicht anmelden.
- Als «voller Zugriff» ergänzt wurden je Rolle nur die beiden Hilfe-Menüpunkte, die das
  Original gar nicht über Rechte steuert.
- Ein zweiter Lauf übernimmt nichts mehr und ändert nichts.

Der Bericht mit den alten Nummern (ohne Namen) liegt in `output/import/identity-report.json`.

### Geprüft am 11.11.2026

- 282 Tests für Domäne und Anmelde-Logik; zusammen mit den bestehenden laufen 735 Tests durch.
- 16 Aufrufe der API mit dem Entwicklungsbenutzer: kein Zugriff ohne Anmeldung, dieselbe
  Meldung bei falschem Passwort, unbekanntem Benutzer und unbekannter Firma, Schutz-Kopfzeile,
  Cookie nicht lesbar, Menü, Passwortregeln, Abmelden.
- 11 Aufrufe mit einem übernommenen Benutzer einer eingeschränkten Rolle: keine Anmeldung
  ohne Passwort, Startpasswort durch den Administrator, erzwungener Wechsel ohne Rechte,
  danach genau die 35 Menüpunkte der Rolle, Maske «Währung» gesperrt, altes Passwort
  ungültig, sofortiges Ende der Sitzung beim Sperren. Der Benutzer ist danach wieder im
  übernommenen Zustand.
- Im Browser: Anmeldemaske, Fehlermeldung, Menü mit Untermenüs, Maske «Währung» als Reiter,
  Abmelden.
- Nicht geprüft: Sperre nach 5 Fehlversuchen und Begrenzung je Adresse gegen den laufenden
  Server (nur in den Tests), Ablauf einer Sitzung nach 12 Stunden, Betrieb über HTTPS hinter
  einem vorgeschalteten Server, mehrere Firmen, der Passwortwechsel-Dialog im Browser.

### Aufwand

| | Dateien | Zeilen |
|---|---|---|
| Server (Domäne, Anwendung, Datenzugriff, API, Einbindung) | 24 | rund 2'400 |
| Tests | 14 | rund 2'850 |
| Oberfläche | 15 | rund 1'450 |
| Datenübernahme | 1 | rund 1'250 |

Gebaut in rund 40 Minuten (15:52 bis 16:33 Uhr), den grösseren Teil davon mit fünf parallel
arbeitenden Agenten (Datenzugriff, Oberfläche, zwei Test-Pakete, Datenübernahme).

### Sicherheitsprüfung vom 11.11.2026

Zwei unabhängige Prüfungen (Server, Oberfläche) fanden keine Umgehung der Anmeldung.
Behoben wurden daraufhin unter anderem:

- Passwort setzen verlangt das Kennzeichen «Administrator»; Startpasswörter laufen ab (A-017).
- Gleichzeitige Fehlversuche werden einzeln gezählt; die Antwort ist immer dieselbe.
- Hinter einem vorgeschalteten Server lässt sich dessen Adresse eintragen
  (`Helios:Proxy:KnownProxies`), damit die Begrenzung je Absender-Adresse wirkt.
- Der Entwicklungszugang braucht einen ausdrücklichen Schalter und wird nicht veröffentlicht.
- Antworten der API werden nicht zwischengespeichert; Kopfzeilen gegen Einbetten und
  Typ-Raten; über HTTPS trägt das Cookie das Präfix `__Host-` und endet mit dem Browser.
- Ohne Mandant wird keine mandantengebundene Zeile gespeichert.
- Anmeldungen, Fehlversuche, Sperren und Passwort-Änderungen stehen im Protokoll, nie ein Passwort.
- Die Sitzungsabfrage der Oberfläche hält eine untätige Sitzung nicht am Leben.
- Oberfläche: bei Sitzungsverlust bleiben die Eingaben erhalten und es wird nur das Passwort
  neu verlangt; ein Fehler in einer Maske betrifft nur ihren Reiter; Abmelden erreicht auch
  andere Browser-Reiter.

Bewusst offen: Die Sperre nach Fehlversuchen lässt sich von aussen gegen ein bekanntes
Konto auslösen (15 Minuten); eine wachsende Verzögerung statt einer festen Sperre wäre
feiner. In der Produktion gehören `AllowedHosts` und die Adressen der vorgeschalteten Server
in die Konfiguration.

## Noch nicht gebaut

- Bereich der Firmenzuordnung; Wechsel der Arbeits-Sprache.
- Dashboard als Startseite, Liste der meistgenutzten Masken, Schnellsuche nach Dokumentnummer.
- Anmeldung mit dem Microsoft-Konto der Firma (Frage C-006).
- Oberfläche in weiteren Sprachen (Frage C-010).

Die Verwaltungsmasken stehen in
[`benutzer-rolle-firmenbenutzer-zugriff.md`](benutzer-rolle-firmenbenutzer-zugriff.md).
