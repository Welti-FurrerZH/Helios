# Auftrag für den Entwurf einer Geschäftsmaske (Offerte, Dossier, Auftrag …)

Helios ERP V2 ist der Nachbau des ERP «XS:Dispo»: .NET 9, C# 13, EF Core 9 mit PostgreSQL,
MediatR, FluentValidation, FluentResults; Oberfläche React 19, TypeScript, TanStack Query 5,
Tailwind 4. Repo: `C:\Users\M Konrad\Desktop\Development\XS Analyzer\helios-erp-v2`.

Die Stammdaten sind gebaut. Die Masken unter «Geschäft» sind zu gross für einen einzelnen
Bau-Agenten. Deshalb entsteht je Maske zuerst ein **Entwurf**: ein verbindlicher Bauplan, nach
dem danach mehrere Agenten gleichzeitig bauen. Du schreibst diesen Entwurf. Du baust nichts.

## Harte Regeln

1. Nur lesen, ausser der einen Entwurfsdatei, die dein Auftrag nennt. Kein `dotnet`, kein
   `npm`, keine Datenbank, kein Netzwerk. Der Ordner
   `C:\Users\M Konrad\Desktop\Development\XS Analyzer\config\` wird nie geöffnet. Die
   Laufwerke `X:` und `\\taurus` werden nicht gelesen.
2. Die Entwurfsdatei wird mit dem Schreib-Werkzeug angelegt, nie über die Shell.
3. Deutsch in Schweizer Schreibweise («ss» statt «ß»). Sachlich, ohne Füllsätze.
4. Jede Aussage über das Altsystem trägt eine Fundstelle (Datei und Zeile) oder ist als
   Annahme gekennzeichnet. Was du nicht gelesen hast, behauptest du nicht. Vermutete Fehler des
   Originals sind aus dem Code gelesen, nicht an Daten geprüft: so kennzeichnen.
5. Keine Personendaten, Passwörter, Schlüssel oder Lizenzangaben in den Entwurf.

## Quellen (nur lokale Dateien unter `C:\Users\M Konrad\Desktop\Development\XS Analyzer\`)

- Maske: `output/sys/XS_SYS_V250_Welti/contexts/<Context>.resolved.xml` (Felder, Listen,
  Reiter, Aktionen, Tasks, Validatoren, Vorgaben). Gross: gezielt lesen und durchsuchen.
- Datenbank: `output/db/XS_ERP_V250_Welti/sql/tables/`, `…/procedures/`, `…/triggers/`,
  `…/functions/`, `…/views/`. Der Kopf jeder Datei nennt, wer liest und schreibt.
- Client-Code: `decompiled/` (z. B. `XS2.App.BusinessLogicCS`, `XS2.Controller`),
  nur soweit die Maske Logik im Code hat.
- Vorhandene Analysen (unbestätigte Entwürfe, als Wegweiser): `output/analysis/framework/`
  (`06-logic-order-project.md`, `07-logic-invoice-quotation-rent.md`,
  `09-reporting-printing.md`, `13-manager-order-address.md`,
  `14-manager-quotation-calculation.md`, `15-manager-invoice.md`,
  `17-manager-project-documents-misc.md`).
- Nachbau: `helios-erp-v2/docs/abweichungen-vom-original.md` (Grundsätze; Abschnitt B
  Rechenfehler; Abschnitt C Entscheide des Auftraggebers – verbindlich),
  `docs/masken/_auftrag-maske.md` (wie eine Maske gebaut wird), `docs/masken/stammdaten-paket-*.md`,
  `docs/druck/formatierte-texte.md`, `docs/druck/druckgrundlage.md`, und der Code der
  gebauten Module unter `src/Modules/` (was es schon gibt und wie es heisst).

## Grundsätze des Nachbaus

- Das System soll fachlich gleich arbeiten wie das Original, mit moderner Technik.
- Was im Original falsch ist, wird berichtigt. Was unnötig ist (toter Code, Felder ohne
  Wirkung, stillgelegte Funktionen), wird weggelassen. Beides wird festgehalten.
- Module verweisen aufeinander nur über Ids (`Guid`), nie über Klassen des anderen Moduls.
  Auswahllisten lädt die Oberfläche über die API der anderen Maske.
- Geldbeträge sind `decimal`, gerundet wird kaufmännisch und nur dort, wo es fachlich
  verlangt ist; Mengen und Kurse behalten ihre Stellen.
- Rechte werden auf dem Server geprüft. Nichts Heikles in Auswahllisten.
- Listen mit vielen Zeilen werden auf dem Server gesucht und geblättert.

## Was der Entwurf enthält (in dieser Reihenfolge)

1. **Zweck und Ablauf** in zehn Sätzen: Was tut ein Benutzer mit der Maske, was entsteht
   daraus, wohin geht es weiter.
2. **Aufbau der Maske**: Reiter, Listen, Unterlisten, Dialoge, mit den Tabellen und
   Prozeduren dahinter. Was davon ist Kern, was ist Zusatz, was ist tot.
3. **Datenmodell für den Nachbau**: Aggregate und Entitäten mit Feldern (Name im Nachbau,
   Typ, Pflicht, Herkunft im Altsystem), Beziehungen, eindeutige Regeln, Statusmodell,
   Nummernvergabe. Tabellen und Schema. Was über Modulgrenzen nur als Id geführt wird.
4. **Regeln und Rechnungen**: jede fachliche Regel und jede Rechnung als Formel oder
   Entscheidungstabelle, mit Fundstelle. Vermutete Fehler des Originals einzeln, mit dem
   Vorschlag, wie der Nachbau rechnet. Was als reine, getestete Funktion gebaut wird.
5. **Abläufe und Aktionen**: Neu, Kopieren, Statuswechsel, Umwandeln (z. B. Offerte in
   Auftrag), Drucken, Mailen, Löschen – je mit Vorbedingung, Wirkung und Nebenwirkungen
   (Journal, Dokumentablage, Zähler). Wie die Aktion über Modulgrenzen läuft.
6. **Schnittstellen zu gebauten Modulen**: welche vorhandenen Abfragen gebraucht werden
   (Kunde, Adresse, Artikel, Preisfindung, Textblock, Kalkulationsschema, Druckvorlage,
   Mailtext, Checkliste, Mitarbeiter, Fahrzeug …), und was dort noch fehlt.
7. **Übernahme der Altdaten**: Tabellen, Mengen (soweit aus den Tabellenköpfen ersichtlich),
   Reihenfolge, Zuordnung alter Schlüssel, was nicht übernommen wird und warum.
8. **Baupakete**: Zerlegung in vier bis acht Pakete für gleichzeitig arbeitende Agenten, je mit
   eigenen Ordnern, die sich nicht überschneiden, klarer Aufgabe, und den Signaturen, über die
   die Pakete zusammenarbeiten (Namen von Aggregaten, Befehlen, Abfragen, Routen, Dateien).
   Was zuerst gebaut sein muss. Was der erste nutzbare Stand ist.
9. **Weggelassen** (mit Grund) und **Abweichungen** (mit Grund), als Tabellenzeilen im Stil des
   Abweichungsregisters.
10. **Fragen an den Auftraggeber**: nur, was wirklich er entscheiden muss und was den Bau
    aufhält. Alles andere entscheidest du nach den Grundsätzen und kennzeichnest es als
    Annahme.

Umfang: so lang wie nötig, damit ein Bau-Agent ohne Rückfrage bauen kann; keine Wiederholung
von Dingen, die in den Quellen stehen und für den Bau unerheblich sind.

## Bericht an den Auftraggeber dieses Entwurfs (höchstens 50 Zeilen)

Pfad der Entwurfsdatei; die Baupakete in einer Tabelle; die fünf wichtigsten Befunde; die
Fragen, die nur der Auftraggeber beantworten kann; was du nicht lesen konntest oder offen
lassen musstest.
