# Verwaltungsmasken: Benutzer, Rolle, Firmenbenutzer, Zugriffsberechtigung

Stand: 11.11.2026 · Modul: Systemverwaltung · Original: Contexts `User`, `Role`,
`UserCompany`, `ContextAccess`

Grundlagen (Anmeldung, Sitzung, die vier Schalter der Rechte) stehen in
[`anmeldung-und-menue.md`](anmeldung-und-menue.md).

## Die vier Masken

| Maske | Menü | Original | Im Nachbau |
|---|---|---|---|
| Benutzer | Stammdaten | `tblUser` | Liste mit Suche, Formular, «Passwort setzen» |
| Rolle | Stammdaten | `tblRole` | Liste mit Anzahl Benutzer, Formular |
| Firmenbenutzer | Stammdaten | `tblUserCompany` | Benutzer einer Firma mit Rolle, Kennzeichen «Administrator», drei Druckern |
| Zugriffsberechtigung | Extra | `xst_ContextAccess` | Zwei Sichten: je Rolle alle Masken, je Maske alle Rollen |

Ort im Code: `src/Modules/Helios.Modules.SystemAdmin/…Application/` mit den Ordnern `Users`,
`Roles`, `Memberships`, `Access`, die zugehörigen `…AdminRepository.cs` und Controller,
`web/src/features/systemadmin/`, Tests unter `tests/Helios.Modules.SystemAdmin.Tests/`.

## Regeln

**Benutzer**

1. Der Benutzername ist Pflicht und eindeutig (A-014).
2. Die Maske zeigt die Benutzer der eigenen Firma und Benutzer ohne Zuordnung. Wer auch
   einer anderen Firma angehört, ist nur lesbar.
3. Ein Benutzer mit dem Kennzeichen «Administrator» wird nur von einem Administrator
   geändert. Niemand sperrt oder löscht sich selbst.
4. Sperren und Löschen beenden die Sitzungen des Benutzers sofort.
5. «Passwort setzen» nur durch Administratoren und nur für Benutzer mit Zuordnung zur
   eigenen Firma (A-017). Ein neuer Benutzer wird also zuerst zugeordnet und erhält dann
   sein Startpasswort.
6. Das Passwort und sein Hash erscheinen in keiner Liste (A-010).

**Rolle**

1. Name Pflicht und je Firma eindeutig; eine neue Rolle hat keine Rechte.
2. Eine Rolle mit Benutzern und die eigene Rolle lassen sich nicht löschen (A-018).

**Firmenbenutzer**

1. Je Benutzer und Firma eine Zuordnung mit genau einer Rolle (A-015).
2. Die eigene Zuordnung ist geschützt; «Administrator» vergibt nur ein Administrator (A-019).
3. Eine Änderung wirkt für den betroffenen Benutzer bei seiner nächsten Anfrage.

**Zugriffsberechtigung**

1. Ohne Eintrag kein Zugriff; das Öffnen der Maske ändert nichts (A-012, A-020).
2. Gespeichert wird je Rolle. Ändert jemand anderes dieselbe Rolle, gibt es eine
   Konfliktmeldung, und die eigenen Eingaben bleiben erhalten.
3. Die eigene Rolle behält den Zugang zu dieser Maske. Rechte der eigenen Rolle und Rechte
   auf den vier Verwaltungsmasken ändert nur ein Administrator.

## Felder der Maske «Benutzer»

| Original (`tblUser`) | Nachbau | Bemerkung |
|---|---|---|
| `strUserName` | Benutzername | |
| `strUserFirstName`, `strUserLastName` | Vorname, Nachname | |
| `strState` | Initiale | Im Original ein zweckentfremdetes Feld; rund 60 Prozeduren lesen es als Kürzel |
| `intAbacusID` | Mitarbeiter-Nummer | 0 gilt als «keine» |
| `strEMail`, `strPhone`, `strFax`, `strURL` | E-Mail, Telefon, Fax, Website | |
| `strAddress1`, `strZip`, `strCity` | Strasse, PLZ, Ort | |
| `strFunction`, `strOccupation` | Funktion, Kaderstufe | |
| `intLanguageID`, `intWorkLangID` | Sprache, Arbeits-Sprache | |
| `IsUserLocked` | Gesperrt | |
| `IsUserAway` | Aussendienst | Feldname im Original irreführend |
| `IsUserOnline` | Auftragstransfer | Feldname im Original irreführend |
| `IsMiddleman`, `IsCanLockCustomer` | Vermittler, Kann Kunde sperren | |
| `intEditToolbar` | Valutadatum (Rechnung) mutierbar | Feldname im Original irreführend |
| `strPassword` | – | durch den Hash ersetzt, nie ausgeliefert |
| `intSalutationID`, `picSignature` | – | folgen mit Anrede-Stammdaten und Dokumenten |
| `strAddress2`, `intCountryID` | – | Kandidaten zum Weglassen (D-009) |

## Geprüft am 11.11.2026

- 946 Tests laufen durch, davon 493 in der Systemverwaltung.
- 37 Aufrufe der API gegen die echte Datenbank mit einem eigens angelegten Testbenutzer und
  einer Testrolle: Anlegen, doppelte Namen, ungültige E-Mail, Zuordnung, zweite Zuordnung,
  Rechte setzen, veraltete Versionsmarke, unbekannte Maske, Startpasswort, Anmeldung,
  Nur-Lesen-Rolle (lesen ja, ändern und löschen nein), fehlende Rechte, Sperren mit
  sofortigem Sitzungsende, Löschsperren, Aufräumen. Danach stimmen die Bestände wieder mit
  der Übernahme überein (664 Benutzer, 23 Rollen, 612 Zuordnungen).
- Im Browser: alle vier Masken öffnen sich aus dem Menü als Reiter und zeigen die
  übernommenen Daten (664 Benutzer, 23 Rollen, 612 Zuordnungen, Rechte von 23 Rollen auf
  67 Masken).
- Nicht geprüft: Bearbeiten und Speichern in den vier Masken von Hand im Browser, der Dialog
  «Passwort setzen», die erneute Anmeldung nach Sitzungsverlust, das Verhalten mit zwei
  Browser-Reitern, die Bedienung nur mit der Tastatur.

Ein Zwischenfall beim Prüfen: Ein fehlerhafter Schritt des Prüfskripts löschte in der
lokalen Entwicklungsdatenbank eine übernommene Firmenzuordnung (alte Nummer 637) statt die
Löschsperre zu prüfen. Die Zeile ist wiederhergestellt, samt ihren Änderungsangaben aus dem
Export. Die Altdatenbank war nicht betroffen.

## Offen

- Die Übernahme füllt die neuen Felder noch nicht: Initiale, Adresse, Telefon, Funktion und
  die Kennzeichen der Benutzer sowie die Drucker der Firmenbenutzer sind bei den
  übernommenen Zeilen leer. Dafür müssen Export und Übernahme erweitert werden.
- Bereich der Firmenzuordnung (folgt mit der Maske «Bereich»), Rückgriff auf die Drucker der
  Firma (folgt mit der Maske «Firma»).
- Anrede und Unterschriftsbild des Benutzers.
- Sicherheitsereignisse stehen im Protokoll des Servers, noch nicht in einer eigenen,
  unveränderlichen Tabelle.
