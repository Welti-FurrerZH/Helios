# Auftrag: Masken auf das neue Aussehen umstellen

Helios ERP V2, Ordner `web/` (React 19, TypeScript, Tailwind 4). Auftrag des Auftraggebers,
wörtlich: «Die ganze App soll viel moderner und professioneller aussehen als jetzt – aber alles
soll am gleichen Ort auffindbar sein (die Leute wollen nichts Neues lernen, aber es soll einfach
viel moderner aussehen)».

Die Gestaltungsgrundlage und die gemeinsamen Bausteine sind gebaut:
`web/src/index.css` (benannte Werte), `web/src/components/ui/` (Bausteine, Einstieg
`index.ts`) und die Anleitung `docs/gestaltung/gestaltungsgrundlage.md`. Der Rahmen der
Anwendung ist bereits umgestellt. Du stellst die dir zugeteilten Masken um.

## Zuerst lesen

`docs/gestaltung/gestaltungsgrundlage.md` vollständig, besonders die Zuordnungstabelle
«heute in den Masken → künftig» (Abschnitt 5), die erlaubten Ausnahmen (Abschnitt 4) und die
Liste dessen, was eine umgestellte Maske nicht mehr enthalten darf. Dazu die Quelltexte der
Bausteine unter `web/src/components/ui/`, die du verwendest.

## Harte Regeln

1. **Nur Darstellung.** Keine Änderung an Zustand, Abfragen, Befehlen, Rechten, Prüfungen,
   Tastenkürzeln, Texten. Kein Umbenennen von Feldern der API. Keine neuen Funktionen.
2. **Nichts wandert.** Reihenfolge der Schaltflächen der Werkzeugleiste, Anordnung
   Liste/Formular, Reiter, Reihenfolge und Beschriftung der Felder, Spalten der Listen und ihre
   Reihenfolge, Texte der Meldungen bleiben. Wo ein Baustein eine andere Reihenfolge nahelegt,
   gilt die heutige Reihenfolge der Maske.
3. Örtliche Kopien von Werkzeugleiste, Schaltfläche, Label, Feld, Abschnitt, Meldung usw.
   entfallen zugunsten der Bausteine. Feste Grau- und Farbklassen (`slate-*`, `gray-*`,
   `red-*`, `amber-*`, `green-*`, `blue-*`, `brand-*` für Flächen/Linien/Schrift) entfallen
   zugunsten der benannten Werte und Bausteine. Bleibt eine örtliche Hilfskomponente nötig
   (weil sie fachlich etwas Eigenes tut), benutzt sie innen die Bausteine und die benannten Werte.
4. Fehlt ein Baustein oder eine Eigenschaft, die du für eine saubere Umstellung brauchst:
   Ändere die Bausteine NICHT (mehrere Agenten arbeiten gleichzeitig). Löse es in der Maske mit
   den benannten Werten und nenne es im Bericht, damit es zentral ergänzt wird.
5. Zugänglichkeit bleibt mindestens wie heute: `role`, `aria-*`, `id`/`htmlFor`,
   Tastaturbedienung, sichtbarer Fokus.
6. Kein `dangerouslySetInnerHTML` (formatierte Texte nur über `components/richtext`).
7. Kein `dotnet`, keine Datenbank, kein Netzwerk, kein `npm install`. Erlaubt:
   `npx --no-install tsc --noEmit` im Ordner `web/`. Fehler in Dateien, die dir nicht zugeteilt
   sind, gehören anderen Agenten; nenne sie nur.
8. Dateien nur mit dem Schreib-/Bearbeiten-Werkzeug ändern, nie über die Shell. Achtung: Das
   Werkzeug wandelt die Schreibweise `\uXXXX` in das rohe Zeichen um; schreibe solche Stellen
   nicht neu.
9. Du änderst nur die dir zugeteilten Dateien (`*.tsx` der genannten Ordner; die `*Api.ts`
   nur, wenn dort Darstellungs-Konstanten liegen).
10. Deutsch in Schweizer Schreibweise («ss» statt «ß»).

## Vorgehen je Maske

1. Maske lesen und ihre örtlichen Helfer und wiederkehrenden Klassenfolgen feststellen.
2. Nach der Zuordnungstabelle umstellen: Importe aus `../../../components/ui`, örtliche Helfer
   löschen, Aufrufe anpassen (z. B. meldet `Checkbox.onChange` einen `boolean`).
3. Feste Breiten und Raster ansehen (die Anleitung warnt: Breiten neben der bisherigen
   Eingabeklasse wirkten nicht und wirken jetzt), damit Felder dieselbe Stelle und eine
   sinnvolle Breite behalten.
4. Zustände prüfen: nur lesen (ohne Recht), gesperrt während des Speicherns, Fehler am Feld,
   Konflikt (409) mit «Aktuellen Stand laden», leere Liste, Laden.
5. Typprüfung. Danach die Maske noch einmal gegen die ursprüngliche Reihenfolge der Felder und
   Schaltflächen vergleichen.

## Bericht (höchstens 30 Zeilen)

Umgestellte Dateien; was sich nicht nach der Tabelle zuordnen liess und wie du es gelöst hast;
fehlende Bausteine oder Eigenschaften; Stellen, an denen sich Breiten oder Umbrüche sichtbar
ändern könnten; Ergebnis der Typprüfung für deine Dateien. Nicht behaupten, es sehe richtig
aus: Du siehst die Oberfläche nicht; angesehen wird zentral.
