# Handscanner – Betriebsanleitung

Stand: W6, Paket S6 (Entwurf `docs/geschaeft/wms-scanner-entwurf.md`, Abschnitte 5.1, 5.2, 5.11, 5.12, 8.5).

Die Scanner-App ist eine Web-App von Helios. Sie ersetzt die XSLagerApp (APK) auf den Android-Handgeräten. Es gibt
keine Installation, keine APK-Versionsdatei und keine Einstellungsseite am Gerät: Das Gerät öffnet die Startadresse im
Browser, neue Versionen lädt die App selbst (WR-S52).

## 1. Voraussetzungen

| Punkt | Vorgabe |
|---|---|
| Gerät | Android-Handgerät mit eingebautem Scanner (Zebra, Datalogic), aktueller Chrome |
| Startadresse | `https://<Helios-Adresse>/scanner.html` – je Umgebung eine eigene Adresse (Test und Produktion sind getrennte Installationen, WR-S53) |
| Zertifikat | Gültiges Zertifikat der Firma für die Helios-Adresse. Ohne HTTPS setzt der Server das Gerätecookie nicht (`__Host-…`, Secure) und der Browser gibt die Kamera nicht frei |
| Auslieferung | `scanner.html` ohne Zwischenspeicher ausliefern (`Cache-Control: no-cache`); die Dateien unter `/assets/` dürfen lange zwischengespeichert werden (ihr Name ändert sich mit jeder Version) |
| Netz | WLAN im ganzen Lager; die Scanlisten liegen auf dem Server, nichts geht bei einem Unterbruch verloren |

## 2. Geräteprofil (Geräteverwaltung bzw. Scanner-Einstellungen)

Die Bezeichnungen der Menüs hängen von Hersteller und Firmware ab (Zebra: DataWedge-Profil für Chrome; Datalogic:
Scanner-Einstellungen, Tastatur-Ausgabe).

| Einstellung | Wert | Grund |
|---|---|---|
| Ausgabe | Tastatur (Keystroke / Keyboard Wedge) | Die App liest den Scan aus dem Scanfeld |
| Abschluss | Enter (Tab geht auch) | Enter schliesst einen Scan ab |
| Kennung der Symbologie | AIM-Kennung voranstellen, falls möglich | `]C` Code 128 = Lagerplatz, `]Q` QR und `]d` DataMatrix = Code, `]A` Code 39 = Seriennummer nur in der Lagerinformation (WR-S11). Ohne Kennung entscheidet das Muster |
| Symbologien | Code 128, Code 39, QR, DataMatrix ein | wie heute |
| Zeichenverzögerung | 0 (höchstens 40 ms) | Die App erkennt einen Scan während einer Rückfrage an der Geschwindigkeit der Tasten |
| Dauerlesen | nach Wunsch (heute Schalter «Continious Scan») | in der App gibt es keinen Schalter mehr |
| Browser | Vollbild (Kiosk), Startadresse als Startseite bzw. Lesezeichen | |
| Chrome-Richtlinie (Geräteverwaltung) | Passwortmanager und automatisches Ausfüllen aus: `PasswordManagerEnabled = false`, `AutofillAddressEnabled = false` | Das Gerät ist gemeinsam benutzt. Chrome darf Personal-Nr. und PIN weder speichern noch dem nächsten Mitarbeiter anbieten («Touch to fill»), sonst meldet sich dieser als Kollege an. Die App sperrt das Ausfüllen auch in ihren Feldern, Chrome hält sich bei Passwortfeldern aber nicht immer daran. Schon gespeicherte Angaben in den Chrome-Einstellungen löschen |
| Ton | Medienlautstärke hörbar | Die App gibt Töne über den Browser aus; bei Fehlern vibriert das Gerät, wenn es das kann |

Die Kamera (Symbol am Scanfeld) erscheint nur, wenn der Browser die Barcode-Erkennung kennt und die Seite über HTTPS
läuft. Sie ist ein Ersatz, wenn der Scanner einen Code nicht liest.

## 3. Gerät einrichten (einmal je Gerät und Umgebung)

1. Administrator, Maske «Handgeräte»: «Neu» (Name, Modell, Geräte-Nr., Bemerkung) → «Einmalcode erzeugen». Der Code hat
   8 Zeichen und gilt 15 Minuten, einmal.
2. Am Gerät die Startadresse öffnen. Meldet die Anmeldung «Dieses Gerät ist nicht eingerichtet oder gesperrt …», öffnet
   die App «Gerät einrichten» (sonst über den Verweis «Gerät einrichten» unter der Anmeldung).
3. Einmalcode eingeben → «Einrichten» → «Gerät ‹Name› eingerichtet» → «Weiter zur Anmeldung».

Das Gerät bleibt eingerichtet, solange das Gerätecookie besteht (400 Tage, bei jeder Anmeldung verlängert). Nach dem
Löschen der Browserdaten, nach dem Sperren des Geräts in «Handgeräte» oder in einer anderen Umgebung: erneut einrichten.

## 4. Benutzer, PIN, Anmelden

- Anmelden am Gerät mit **Personal-Nr.** und **PIN**. Der Benutzer braucht das Recht der Maske «Scanner» (Ansehen);
  Buchen verlangt Ändern, Entsorgen verlangt Löschen. Am Gerät gelten nur die Rechte der Scanner-App.
- Die **Start-PIN** setzt ein Administrator in der Maske «Benutzer» (nie für das eigene Konto). Sie gilt 7 Tage und muss
  bei der ersten Anmeldung ersetzt werden («Neue PIN», zweimal).
- PIN-Regeln: genau 6 Ziffern, nicht lauter gleiche Ziffern, keine auf- oder absteigende Folge, nicht die Personal-Nr.
- Nach 5 Fehlversuchen in Folge (PIN und Passwort zusammen) ist der Benutzer 15 Minuten gesperrt.
- Menü: «PIN ändern» (bisherige PIN, neue PIN zweimal) und «Abmelden».
- Die Sitzung endet nach 60 Minuten ohne Arbeit, spätestens nach 12 Stunden. Die App fragt dann «Sitzung abgelaufen»
  die PIN und arbeitet weiter; erfasste Scans bleiben erhalten. Der Scan, bei dem die Sitzung ablief, ist nach der
  Anmeldung erneut zu scannen.

## 5. Funktionen

| Menü | Recht | Kurz |
|---|---|---|
| Aufträge | Ansehen (Liste), Ändern (Annehmen, Buchen) | Reiter «Auslagern» / «Einlagern»; Zeile aufklappen → «Annehmen»; Pfeil → Positionen (ohne Annahme nur Ansicht). Auslagern: «Auslagern» \| «Löschen». Einlagern: Platz scannen, «Zwischenspeichern», «Einlagern» \| «Löschen» |
| Hinzufügen | Ändern | «Lagerkunde» wählen, dann «Gruppe» und «Artikel» wählen oder Artikelnummer scannen; Seriennummern scannen; «Hinzufügen» \| «Löschen». Danach bleibt nur der Lagerkunde gewählt |
| Einlagern | Ändern | Codes scannen, Lagerplatz scannen; «Einlagern» \| «Löschen» |
| Entsorgen | Löschen | Codes scannen; «Entsorgen» \| «Löschen» |
| Umlagern | Ändern | Reiter «Auslagern» und «Einlagern» (mit Platz) |
| Lagerinformation | Ansehen | Seriennummer oder Lagerplatzetikette scannen |

Jede Funktion arbeitet auf einer Liste auf dem Server: Wer die Seite verlässt oder das Gerät wechselt, setzt die Liste
fort («Offene Liste vom …»). Offene Listen sieht und verwirft die Lagerleitung in der Maske «Handscanner».

## 6. Meldungen und Störungen

| Meldung | Bedeutung, Vorgehen |
|---|---|
| «Keine Verbindung – bitte erneut scannen» | Die App hat den Scan einmal wiederholt, ohne Antwort. WLAN prüfen, denselben Code erneut scannen (ein schon angekommener Scan zählt nicht doppelt) |
| «Keine Verbindung – bitte erneut versuchen» (beim Abschliessen) | Erneut abschliessen: Hat die erste Buchung geklappt, meldet der Server deren Ergebnis, es wird nicht doppelt gebucht |
| «Bitte zuerst die Frage beantworten» | Während einer Rückfrage wurde gescannt; erst «Ja»/«Nein» bzw. «Ok»/«Abbrechen» tippen, dann neu scannen |
| «Nicht gebucht. Bitte die folgenden Zeilen korrigieren» | Nichts wurde gebucht; die genannten Zeilen löschen oder korrigieren, dann erneut abschliessen |
| «Neue Version wird geladen» | Nach einer neuen Version von Helios lädt die App neu, sobald keine Anfrage läuft |
| «Dieses Gerät ist nicht eingerichtet oder gesperrt …» | Abschnitt 3 |
| Kein Kamera-Symbol | Browser ohne Barcode-Erkennung oder Seite ohne HTTPS |

## 7. Umstellung am Stichtag (ohne Brücke)

Vor dem Stichtag:

1. Offene Zwischenstände in XS:Lager abschliessen (Bericht `wms-scan-drafts-check` der Übernahme).
2. Alle Geräte in der Produktivumgebung von Helios einrichten (Abschnitt 3), Start-PINs setzen, Geräteprofile prüfen
   (Abschnitt 2), Rechte der Maske «Scanner» vergeben.
3. Je Gerät eine Testbuchung aller sechs Funktionen in der Testumgebung.

Am Stichtag:

1. XSLagerApp von den Geräten entfernen.
2. Startadresse der Geräte auf `https://<Helios-Adresse>/scanner.html` umstellen.
3. Die Verbindungs- und Versionsdateien der XSLagerApp unter `/download/` löschen.
4. Das Datenbankkonto der XSLagerApp sperren (Aufgabe des Auftraggebers; Zugangsdaten stehen nicht in dieser
   Anleitung).
