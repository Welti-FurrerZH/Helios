# Formatierte Texte («RichText») – verbindliche Festlegung

Stand: 25.11.2026. Entscheid des Auftraggebers (C-018): «Formatierung wäre schön». Umgesetzt
wird einfache Formatierung in **Textblock, Vertrag, Mailtext und Druckvorlage**. Alle übrigen
Texte bleiben reiner Text.

Dieses Dokument ist der Vertrag zwischen der gemeinsamen Grundlage und den Masken. Wer eine
Maske baut, programmiert gegen die Signaturen in Abschnitt 3 und 4, auch wenn die Grundlage
gleichzeitig entsteht.

## 1. Format

Ein formatierter Text ist ein **HTML-Bruchstück als Zeichenkette** mit einem festen, kleinen
Vorrat an Elementen. Er wird in denselben Spalten gespeichert wie bisher der reine Text.

| Erlaubt | Bedeutung |
|---|---|
| `p` | Absatz. Ein leerer Absatz `<p></p>` ist eine Leerzeile. |
| `br` | Zeilenumbruch im Absatz |
| `strong`, `em`, `u` | fett, kursiv, unterstrichen |
| `ul`, `ol`, `li` | Aufzählung, Nummerierung, Eintrag |

Regeln:

1. **Keine Attribute**, an keinem Element. Kein `style`, kein `class`, keine Links, keine Bilder.
2. Auf oberster Ebene stehen nur `p`, `ul`, `ol`. `li` enthält nur Text, `br`, `strong`, `em`,
   `u` (keine verschachtelten Listen; sie werden in die äussere Liste eingeebnet).
3. Im Text sind genau `&`, `<`, `>` maskiert (`&amp;`, `&lt;`, `&gt;`). Alle anderen Zeichen
   stehen als sie selbst (auch Umlaute, Anführungszeichen, geschütztes Leerzeichen U+00A0).
4. Tabulatoren und mehrere Leerzeichen bleiben erhalten; angezeigt wird mit
   `white-space: pre-wrap`.
5. Platzhalter `[[Name]]` sind gewöhnlicher Text.
6. Der leere Text ist die leere Zeichenkette `""`. Text ohne sichtbares Zeichen wird zu `""`.
   Leere Absätze am Ende entfallen.
7. Die Ausgabe der Prüfung ist eindeutig: gleiche Eingabe, gleiche Ausgabe, und
   `Sanitize(Sanitize(x)) == Sanitize(x)`.

## 2. Prüfung («Sanitize») – was mit fremdem HTML geschieht

Die Prüfung wirft nie eine Ausnahme und lässt nie etwas ausserhalb der Tabelle oben durch.

| Eingabe | Ergebnis |
|---|---|
| `b`, `i` | `strong`, `em` |
| `div`, `h1`–`h6`, `blockquote`, `pre`, `td`, `th`, `tr` (Blockelemente) | je ein `p`; Überschriften zusätzlich fett |
| `span`, `font`, `a`, `small`, `sub`, `sup` und jedes andere unbekannte Element | das Element entfällt, sein Inhalt bleibt |
| `script`, `style`, `head`, `title`, `iframe`, `object`, `svg`, `math`, Kommentare | entfallen **samt Inhalt** |
| Attribute | entfallen alle |
| Zeichenreferenzen (`&nbsp;`, `&#228;`, `&#x3C;` …) | werden zum Zeichen aufgelöst und nach Regel 3 neu maskiert |
| Text oder Inline-Elemente auf oberster Ebene | werden in ein `p` gestellt |
| reiner Text ohne jedes Element | ein `p`; Zeilenumbrüche bleiben als Zeichen erhalten |
| nicht geschlossene oder falsch verschachtelte Elemente | werden sinnvoll geschlossen |

Der Server prüft bei jedem Speichern (die Domäne ruft `RichText.Sanitize`). Die Oberfläche
prüft vor dem Anzeigen und vor dem Senden. Massgebend ist der Server.

## 3. Server: `Helios.Shared.Domain`, Namensraum `Helios.Shared.Domain.Text`

```csharp
public static class RichText
{
    /// Prüft und normalisiert nach Abschnitt 1 und 2. null → "".
    public static string Sanitize(string? html);

    /// Reiner Text → formatierter Text: je Zeile ein Absatz, Zeichen maskiert.
    /// "" und Text ohne sichtbares Zeichen → "". Leerzeilen am Ende entfallen.
    public static string FromPlainText(string? text);

    /// Formatierter Text → reiner Text: Absatz und br → Zeilenumbruch,
    /// Aufzählung «• », Nummerierung «1. », Zeichenreferenzen aufgelöst.
    public static string ToPlainText(string? richText);

    /// Wahr, wenn kein sichtbares Zeichen enthalten ist.
    public static bool IsEmpty(string? richText);

    /// Maskiert einen Wert (& < >), damit er in einen formatierten Text eingesetzt werden kann.
    public static string Encode(string? value);
}

/// Ergebnis der Umwandlung eines Textes aus dem Altsystem.
public sealed record LegacyRichText(
    string RichText,                       // nach Abschnitt 1
    bool WasRtf,                           // Quelle war RTF
    IReadOnlyList<string> LostFormatting,  // z. B. "Schriftfarbe", "Schriftart", "Schriftgrösse", "Ausrichtung", "Tabelle", "Bild"
    bool HadPictures);

public static class LegacyRtf
{
    public static bool IsRtf(string? source);

    /// RTF, HTML oder reiner Text aus dem Altsystem → formatierter Text.
    /// Erhalten: Zeichen, Absätze, Zeilenumbrüche, Tabulatoren, fett, kursiv, unterstrichen,
    /// Aufzählungen und Nummerierungen, Adresse eines Links (in Klammern hinter dem Linktext).
    /// Verloren und gemeldet: Schriftart, Schriftgrösse, Farbe, Ausrichtung, Tabellenraster, Bilder.
    public static LegacyRichText ToRichText(string? source);
}
```

Die bestehenden Wandler nach reinem Text (`LegacyContractText`, `LegacyTextBlockText`,
`LegacyTextBlockTexts`, `LegacyMailTextBody`, `LegacyNoticeText`) bleiben mit unveränderter
öffentlicher Schnittstelle bestehen: Viele Übernahmen rufen sie für Felder auf, die reiner Text
bleiben.

## 4. Oberfläche

`web/src/lib/richText.ts`

```ts
export function sanitizeRichText(html: string): string      // wie RichText.Sanitize
export function plainToRichText(text: string): string       // wie RichText.FromPlainText
export function richTextToPlain(html: string): string       // wie RichText.ToPlainText
export function isRichTextEmpty(html: string): boolean
```

`web/src/components/richtext/RichTextEditor.tsx`

```ts
export interface RichTextEditorHandle {
  /** Fügt reinen Text an der Schreibmarke ein (z. B. einen Platzhalter). */
  insertText(text: string): void
  focus(): void
}

export interface RichTextEditorProps {
  value: string                       // formatierter Text
  onChange: (value: string) => void   // liefert geprüften formatierten Text
  ariaLabel: string
  disabled?: boolean                  // nur lesen: keine Werkzeugleiste, kein Eingeben
  placeholder?: string
  minHeightPx?: number                // Vorgabe 160
  invalid?: boolean                   // roter Rahmen
  id?: string
}

export const RichTextEditor: React.ForwardRefExoticComponent<
  RichTextEditorProps & React.RefAttributes<RichTextEditorHandle>>
```

`web/src/components/richtext/RichTextView.tsx`

```ts
/** Zeigt formatierten Text an. Der einzige Ort, an dem HTML aus Daten ausgegeben wird. */
export function RichTextView(props: { value: string; className?: string }): JSX.Element
```

Werkzeugleiste des Editors: fett, kursiv, unterstrichen, Aufzählung, Nummerierung, Formatierung
entfernen. Tastenkürzel Ctrl+B / Ctrl+I / Ctrl+U. Einfügen aus der Zwischenablage (auch aus
Word) läuft durch die Prüfung. Keine neuen Abhängigkeiten.

**Regel für alle Masken:** HTML aus Daten wird nie direkt ausgegeben (`dangerouslySetInnerHTML`
ist ausserhalb von `RichTextView` und `RichTextEditor` verboten).

## 5. Was die Masken tun

1. Die Domäne ruft für die betroffenen Felder `RichText.Sanitize` und prüft die Höchstlänge an
   der gespeicherten Zeichenkette. «Leer» wird mit `RichText.IsEmpty` geprüft.
2. Die Namen der Felder in Befehlen, DTOs und API bleiben. Ihr Inhalt ist jetzt formatierter
   Text. Abfragen für andere Masken liefern zusätzlich den reinen Text (`…Plain`).
3. Die Oberfläche ersetzt das Textfeld durch `RichTextEditor`; Listen und Vorschauen zeigen
   `richTextToPlain` oder `RichTextView`. Suchen laufen über den reinen Text.
4. Platzhalter: Werte werden mit `RichText.Encode` eingesetzt, wenn das Ziel ein formatierter
   Text ist.
5. Die Übernahme wandelt mit `LegacyRtf.ToRichText` und trägt die Formatierung bei bereits
   übernommenen Zeilen nach, sofern die Zeile im neuen System nicht geändert wurde
   (Muster `IsUntouchedSinceImport`). Der Bericht nennt Anzahlen und alte Nummern, je Zeile was
   verloren ging, und keine Inhalte.
6. Bestehende Daten: Vor dem Nachtragen wandelt eine Migration den heutigen reinen Text in
   formatierten Text (zentral, von Hand in die Migration, je Spalte):

   ```sql
   UPDATE <schema>.<tabelle>
   SET <spalte> = '<p>' || replace(replace(replace(replace(replace(replace(
           <spalte>, '&', '&amp;'), '<', '&lt;'), '>', '&gt;'),
           E'\r\n', E'\n'), E'\r', E'\n'), E'\n', '</p><p>') || '</p>'
   WHERE <spalte> <> '';
   ```

   Das Ergebnis entspricht `RichText.FromPlainText` (bis auf Leerzeilen am Ende, die die
   nächste Prüfung entfernt). Änderungsstempel bleiben unberührt, damit die Übernahme die Zeile
   weiter als «unverändert» erkennt.

## 6. Bewusst nicht in dieser Fassung

Überschriften, Ausrichtung, Schriftgrösse, Tabellen, Bilder, Seitenumbruch. Sie kommen, soweit
nötig, mit den anpassbaren Druckvorlagen; die Liste der erlaubten Elemente ist dafür an einer
einzigen Stelle je Seite (Server, Oberfläche) geführt.
