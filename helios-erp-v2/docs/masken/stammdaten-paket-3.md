# Stammdaten, Paket 3: Buchungskonto, Kundengruppe, Textblock, Vertrag, Mailtext, Anhänge verwalten, Benutzerautorisierung

Stand: 12.11.2026 · Auftragsvorlage für die Agenten: [`_auftrag-maske.md`](_auftrag-maske.md)

## Übersicht

| Maske | Menü | Original | Modul, Pfad der API | Übernommen |
|---|---|---|---|---|
| Buchungskonto | Stammdaten › Finanzen | `LedgerAccount`, `tblLedgerAccount` | Finanzen, `api/v1/finance/ledger-accounts` | 26 (1 gelöscht) |
| Kundengruppe | Stammdaten › Kunde | `CustomerGroup`, `tblCustomerGroup` | Kunden, `api/v1/customer/groups` | 4 |
| Textblock | Stammdaten | `TextBlock`, `tblTextBlockGroup`, `tblTextBlock` | Dokumente, `api/v1/document/text-blocks` | 36 Gruppen (14 gelöscht), 315 Textblöcke (112 gelöscht) |
| Vertrag | Stammdaten › Offerte Einstellungen | `Contract`, `tblContract`, `tblContractDetail` | Offerten, `api/v1/quotation/contracts` | 2 Verträge, 2 Textblöcke |
| Mailtext | Stammdaten › Offerte Einstellungen | `MailText`, `tblMailText`, `tblMailTextDetail` | Offerten, `api/v1/quotation/mail-texts` | 4 Gruppen, 4 Textblöcke |
| Anhänge verwalten | Stammdaten › Offerte Einstellungen | `Attachment`, `tblAttachment` | Offerten, `api/v1/quotation/attachments` | 2 (1 gelöscht), ohne Dateiinhalt |
| Benutzerautorisierung | Stammdaten › Offerte Einstellungen | `UserAuditRole`, `tblUserAuditRole` | Systemverwaltung, `api/v1/system/approval-limits` | 8 |
| Bereich am Firmenbenutzer | (Maske Firmenbenutzer) | `tblUserCompany.intCompDepID` | Systemverwaltung | 598 von 612 Zuordnungen haben einen Bereich |

Damit sind 24 der 67 Menüpunkte gebaut. Die Module Kunden, Dokumente und Offerten haben ihre
ersten Masken und je ein eigenes Schema in der Datenbank.

## Entscheide je Maske

**Buchungskonto.** Kontonummer, Beschreibung, Kontoart (Wert des zentralen Typs mit
Gruppenschlüssel 1152) und Bereich. Dieselbe Kontonummer kann je Kontoart und Bereich nur
einmal vorkommen; ein Doppel weist der Server mit einer Meldung zurück. Artikel und
Zusatzleistungen werden später auf das Konto verweisen.

**Kundengruppe.** Name, Typ, Priorität und Bereich. Der Name ist einsprachig (im Original
ein mehrsprachiger Text, der nur deutsch gepflegt war). Alle vier Gruppen tragen im Original
die Typnummer 0; welcher Typ gemeint ist, ist offen (C-021).

**Textblock.** Gruppe mit ihren Textblöcken, Name, Titel und Text je Sprache (de, fr, it, en).
Im Original wird ein Textblock in das Dokument kopiert; kein Dokument verweist auf ihn. Löschen
ist deshalb ohne Sperre möglich.

**Vertrag.** Benannte Gruppe von Vertragstexten. Der Bereich ist eine Angabe, kein Filter:
Das Original zeigt seit dem 30.11.2021 alle Verträge der Firma.

**Mailtext.** Gruppe mit Textblöcken (Titel und Mailtext je Sprache). Neu ist das Feld
«Verwendung» (allgemein oder Nachfass-Mail zur Offerte); im Original steckt es in
`intContextType` und hat kein Feld in der Maske. «Tage» und «Rabatt» gelten nur für die
Nachfass-Mail. Die sechs Platzhalter des Originals (`[[BriefAnrede]]`, `[[TelDirekt]]`,
`[[EMail]]`, `[[Sachbearbeiter]]`, `[[Zahlungskondition]]`, `[[Rabatt]]`) lassen sich per
Knopf einfügen; die Maske warnt bei unbekannten Platzhaltern. Das Füllen der Platzhalter ist
als reine Funktion vorhanden (`MailTextPlaceholders.Fill`), der Versand selbst folgt mit der
Offerte.

**Anhänge verwalten.** Sortierung, Bereich, Sprache, Beschreibung und Dateiname. Geführt
werden vorerst nur die Angaben zur Datei. Der Inhalt braucht einen Dateispeicher, den es noch
nicht gibt; in den Altdaten ist bei keinem der zwei Anhänge ein Inhalt hinterlegt.

**Benutzerautorisierung.** Freigabegrenze je Modul, Benutzer und Bereich (Betrag, bis zu dem
der Benutzer z. B. eine Offerte freigeben darf). Je Modul, Benutzer und Bereich gibt es
höchstens eine Grenze. Nach dem Anlegen lassen sich Betrag und Beschreibung ändern.

**Bereich am Firmenbenutzer und in der Sitzung.** Die Zuordnung eines Benutzers zur Firma
trägt jetzt den Bereich. Die Sitzung kennt Bereich, Währung der Firma, die drei Drucker
(Zuordnung vor Firma) und das Exportverzeichnis (Bereich vor Firma). Ohne Bereich bleibt die
Anmeldung möglich. Ein Bereich, dem noch Firmenbenutzer zugeordnet sind, lässt sich nicht
löschen.

## Formatierte Texte

Textblöcke, Vertragstexte und Mailtexte sind im Original formatiert (RTF). Der Nachbau führt
reinen Text. Erhalten bleiben Zeichen, Absätze, Tabulatoren und Aufzählungen; verloren gehen
Schrift, Farbe, fett, kursiv und Ausrichtung. Betroffen: 313 Textblöcke, 2 Vertragstexte,
4 Mailtexte (dort: Schriftfarbe, fett, kursiv). Die Berichte der Übernahme nennen die
betroffenen Alt-Ids. Ob das genügt, ist die offene Frage C-018.

## Geprüft

- Build ohne Fehler; 2'026 Tests bestehen.
- Migrationen für fünf Module erzeugt und auf die lokale Datenbank angewendet.
- Übernahme: Probelauf, echter Lauf, Wiederholung (zweiter Lauf übernimmt nichts doppelt).
- Alle sieben Masken im Browser geöffnet; sie zeigen die übernommenen Daten.
- Schreibwege gegen PostgreSQL (anlegen, ändern, veraltete Version → 409, löschen):
  Kundengruppe, Buchungskonto (inkl. Duplikatsperre), Textblock (Gruppe und Blöcke), Vertrag
  und Mailtext (Block hinzufügen und entfernen).

Nicht geprüft: Schreibwege von «Anhänge verwalten» und «Benutzerautorisierung» gegen die
Datenbank (nur durch Tests mit Speicher-Attrappen gedeckt); Bereich in der Maske
«Firmenbenutzer» ändern; die Bedienung der Masken von Hand (Formulare ausfüllen im Browser).

## Offen für später

- Dateispeicher (`IFileStorage`) für Anhänge und Firmenlogo.
- Mailkonto: gehört in einen serverseitigen Geheimnisspeicher. Das Original schreibt
  Benutzer und Passwort des Mailkontos im Klartext in eine Logdatei; das entfällt.
- Löschsperren «wird verwendet» für Buchungskonto (Artikel) und Kundengruppe (Kunden), sobald
  diese Masken gebaut sind.
- Die Übernahme «Mailtext» überspringt eine bereits übernommene Gruppe samt Blöcken; später im
  Altsystem ergänzte Blöcke dieser Gruppe kommen bei einem erneuten Lauf nicht nach.
