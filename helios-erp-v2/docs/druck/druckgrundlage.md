# Druckgrundlage – verbindliche Festlegung

Stand: 25.11.2026. Entscheide des Auftraggebers: keine Word-Vorlagen mehr, Vorlagen in der
Anwendung selbst anpassbar und einfach zu handhaben, Ausgabe als PDF (C-029); PDF-Bibliothek
PDFsharp/MigraDoc 6.2.4 (MIT-Lizenz, am 25.11.2026 freigegeben).

Wie das Altsystem druckt, steht in `output/analysis/framework/09-reporting-printing.md`
(List & Label, Word-Vorlagen mit 265 fest verdrahteten Feldern, RTF-Bausteine mit
`[[Platzhaltern]]`). Der Nachbau ersetzt das durch **eine** Kette:

```
Maske (Offerte, Auftrag, Rechnung …)
  → stellt aus Daten und Druckvorlage ein PrintDocument zusammen     (je Modul)
  → IPdfRenderer macht daraus ein PDF                                (Helios.Shared.Printing)
  → Vorschau im Browser, Ablage, Mail                                (je Modul)
```

Dieses Dokument legt die Mitte fest: das neutrale Druckdokument und seine Darstellung.

## 1. Das Druckdokument (`Helios.Shared.Application`, Namensraum `Helios.Shared.Application.Printing`)

Reine Daten, keine Abhängigkeit zur PDF-Bibliothek. Längen in Millimetern, Schrift in Punkt.

```csharp
public sealed record PrintDocument
{
    public required string Title { get; init; }                 // PDF-Titel
    public string Language { get; init; } = "de";               // de, fr, it, en
    public PrintPageSetup Page { get; init; } = PrintPageSetup.A4Portrait;
    public PrintLetterhead? Letterhead { get; init; }
    public PrintAddressBlock? Address { get; init; }
    public IReadOnlyList<PrintInfoLine> Info { get; init; } = [];
    public IReadOnlyList<PrintBlock> Blocks { get; init; } = [];
}

public sealed record PrintPageSetup(
    double WidthMm, double HeightMm,
    double MarginTopMm, double MarginRightMm, double MarginBottomMm, double MarginLeftMm,
    string FontName, double FontSizePt)
{
    public static PrintPageSetup A4Portrait { get; }            // 210 × 297, Ränder 20/20/20/25, Arial 10
}

public enum PrintLogoPosition { Left, Center, Right }

/// Briefkopf: gilt für jede Seite (Logo und Kopftext auf der ersten Seite gross,
/// Fusstext und Seitenzahl auf jeder Seite).
public sealed record PrintLetterhead
{
    public PrintImage? Logo { get; init; }
    public PrintLogoPosition LogoPosition { get; init; } = PrintLogoPosition.Left;
    public double LogoWidthMm { get; init; } = 45;
    public string SenderLine { get; init; } = "";               // kleine Absenderzeile über der Adresse
    public string HeaderRichText { get; init; } = "";           // formatierter Text neben/unter dem Logo
    public string FooterRichText { get; init; } = "";           // formatierter Text in der Fusszeile
    public bool ShowPageNumbers { get; init; } = true;          // «Seite 1 von 3», in der Sprache des Dokuments
}

public sealed record PrintImage(byte[] Content, string ContentType);   // image/png oder image/jpeg
public sealed record PrintAddressBlock(IReadOnlyList<string> Lines);   // Empfänger, im Fensterbereich C5/C6
public sealed record PrintInfoLine(string Label, string Value);        // rechts neben der Adresse: Datum, Nummer …

public enum PrintAlignment { Left, Center, Right }
public enum PrintRowStyle { Normal, GroupHeader, Subtotal, Total }

public abstract record PrintBlock;
public sealed record PrintHeading(string Text, int Level = 1) : PrintBlock;            // 1 = Betreff/Titel, 2, 3
public sealed record PrintRichText(string RichText) : PrintBlock;                      // nach formatierte-texte.md
public sealed record PrintKeyValues(IReadOnlyList<PrintInfoLine> Lines) : PrintBlock;  // zweispaltige Liste
public sealed record PrintTable(
    IReadOnlyList<PrintTableColumn> Columns,
    IReadOnlyList<PrintTableRow> Rows,
    bool RepeatHeaderOnEachPage = true) : PrintBlock;
public sealed record PrintTableColumn(string Header, double WidthMm, PrintAlignment Alignment = PrintAlignment.Left); // WidthMm 0 = teilt sich den Rest
public sealed record PrintTableRow(IReadOnlyList<string> Cells, PrintRowStyle Style = PrintRowStyle.Normal);
public sealed record PrintSpacer(double HeightMm) : PrintBlock;
public sealed record PrintPageBreak : PrintBlock;
public sealed record PrintSignature(string Caption, PrintImage? Image = null) : PrintBlock; // Grusszeile mit Platz/Bild für die Unterschrift

// Schweizer QR-Zahlteil mit Empfangsschein (QR-Rechnung, SIX Implementation Guidelines 2.3, Adresstyp «S»).
// Steht am Fuss einer A4-Seite (210 × 105 mm); reicht der Platz nicht, beginnt er eine neue Seite.
// Danach darf nur ein PrintPageBreak folgen. Prüfung der Angaben: PrintPaymentSlipRules.Validate.
public sealed record PrintPaymentParty(string Name, string Street, string HouseNumber, string PostalCode, string City, string CountryIsoCode);
public sealed record PrintPaymentSlip(string Account, PrintPaymentParty Creditor, PrintPaymentParty? Debtor, decimal? Amount,
    string CurrencyIsoCode, string ReferenceType, string Reference, string ReferenceDisplay, string Message, string QrPayload) : PrintBlock;

public sealed record RenderedPdf(byte[] Content, int PageCount);

public interface IPdfRenderer
{
    /// Erzeugt das PDF. Wirft nie wegen des Inhalts von Texten (fremde Texte sind Daten);
    /// ungültige Masse oder Bilder führen zu einer PrintDocumentException mit deutscher Meldung.
    Task<RenderedPdf> RenderAsync(PrintDocument document, CancellationToken cancellationToken = default);
}

public sealed class PrintDocumentException(string message) : Exception(message);
```

Regeln der Darstellung:

1. Zellen, Überschriften, Adress- und Infozeilen sind **reiner Text** und werden nie als
   Formatierung gedeutet. Formatiert sind nur `PrintRichText`, `HeaderRichText`, `FooterRichText`.
2. Formatierter Text wird über `RichText.Parse` gelesen (Absatz, Aufzählung «•», Nummerierung,
   fett, kursiv, unterstrichen, Zeilenumbruch, Tabulator).
3. Erste Seite: Briefkopf oben, darunter links der Adressblock im Fensterbereich (Oberkante
   45 mm, links 25 mm, bei rechtem Logo; die Absenderzeile klein darüber), rechts daneben die
   Infozeilen. Danach die Blöcke im Fluss. Folgeseiten beginnen am oberen Rand.
4. Tabellen: Kopfzeile fett mit Linie darunter und auf jeder Seite wiederholt;
   `GroupHeader` fett über die ganze Breite; `Subtotal` mit Linie darüber; `Total` fett mit
   doppelter Linie. Zeilen werden nicht mitten im Text getrennt. Zahlen kommen fertig
   formatiert als Text und stehen in rechtsbündigen Spalten.
5. Schrift: Vorgabe Arial. Unter Windows werden die Systemschriften benutzt; für andere
   Betriebssysteme ein Schriftordner aus der Einstellung `Helios:Printing:FontDirectory`.
   Eine unbekannte Schrift fällt auf die Vorgabe zurück, statt den Druck abzubrechen.
6. Bilder: nur PNG und JPEG, geprüft an den ersten Bytes, höchstens 2 MB.
7. Das PDF trägt Titel, Sprache und als Ersteller «Helios ERP»; keine Namen von Benutzern.
8. Grenzen gegen Missbrauch: höchstens 5'000 Tabellenzeilen und 2'000 Blöcke je Dokument,
   höchstens 1 MB je formatiertem Text; darüber `PrintDocumentException`.

## 2. Platzhalter (`Helios.Shared.Domain`, Namensraum `Helios.Shared.Domain.Text`)

```csharp
public sealed record PlaceholderFill(string Text, IReadOnlyList<string> Unresolved);

public static class RichTextPlaceholders
{
    /// Namen aller Platzhalter [[Name]] im sichtbaren Text, in der Reihenfolge des ersten Vorkommens.
    public static IReadOnlyList<string> Find(string? richText);

    /// Ersetzt [[Name]] in formatiertem Text. Werte werden mit RichText.Encode maskiert;
    /// ein Wert mit Zeilenumbrüchen wird zu <br>. Einpassig: Eingesetzte Werte werden nicht
    /// erneut ersetzt. null ersetzt durch nichts; ein fehlender Schlüssel lässt den Platzhalter
    /// stehen und meldet ihn. Namen unterscheiden Gross- und Kleinschreibung.
    public static PlaceholderFill Fill(string? richText, IReadOnlyDictionary<string, string?> values);

    /// Dasselbe für reinen Text (Betreff, Dateiname): ohne Maskierung.
    public static PlaceholderFill FillPlain(string? text, IReadOnlyDictionary<string, string?> values);
}
```

Ein Platzhalter, den Formatierung zerreisst (`[[Brief<strong>Anrede</strong>]]`), gilt nicht als
Platzhalter und bleibt stehen.

## 3. Darstellung (`Helios.Shared.Printing`)

Eigenes Projekt, das als einziges die PDF-Bibliothek kennt:
`src/Helios.Shared/Helios.Shared.Printing` mit Tests in `tests/Helios.Shared.Printing.Tests`.

```csharp
public static class PrintingServiceCollectionExtensions
{
    /// Registriert IPdfRenderer. fontDirectory: Ordner mit Schriftdateien für Systeme ohne Windows-Schriften.
    public static IServiceCollection AddHeliosPrinting(this IServiceCollection services, string? fontDirectory = null);
}
```

## 4. Drucklayout und Vorschau (Modul Dokumente) – folgt als zweiter Schritt

- Neue Maske «Drucklayout» (Briefkopf): Name, Bereich (leer = alle), Vorgabe ja/nein, Logo
  (hochladen, PNG/JPEG), Lage und Breite des Logos, Absenderzeile, Kopftext und Fusstext
  (formatiert), Seitenränder, Schrift und Schriftgrösse, Seitenzahlen. Vorschau als PDF.
- Die Druckvorlage erhält einen Verweis auf ein Drucklayout (leer = Vorgabe des Bereichs, sonst
  der Firma) und eine Schaltfläche «Vorschau»: PDF mit Briefkopf, Musteradresse, Haupttext mit
  eingesetzten Musterwerten, Mustertabelle, Grussformel, Werbetext und Fusstext.
- Welche Platzhalter und welche Positionstabellen eine Offerte, ein Auftrag oder eine Rechnung
  liefert, legt die jeweilige Maske beim Bau fest (im Altsystem 207 Namen und rund 20
  Blockfelder in `clsFillWord`).

## 5. Bewusst nicht in dieser Fassung

Etiketten, Barcodes, PDF/A, digitale Signatur, direkter Druck auf einen Drucker mit Papierschacht.
Sie kommen mit Lager und der Frage, wie im Betrieb gedruckt wird. Der QR-Zahlteil ist seit Welle 7
gebaut (`PrintPaymentSlip`, Abschnitt 1; QR-Code mit der Bibliothek QRCoder, Reg. C-064).
