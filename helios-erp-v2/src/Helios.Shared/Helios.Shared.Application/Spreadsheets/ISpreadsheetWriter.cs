namespace Helios.Shared.Application.Spreadsheets;

/// <summary>Art der Werte einer Spalte; sie bestimmt das Zahlenformat der Zellen.</summary>
public enum SpreadsheetValueKind
{
    /// <summary>Text; Zahlen in einer Textspalte stehen ohne Format.</summary>
    Text = 1,

    /// <summary>Ganze Zahl ohne Tausendertrennung (Nummern, Anzahl).</summary>
    Integer = 2,

    /// <summary>Zahl mit zwei Stellen und Tausendertrennung, im Schweizer Excel «1'234.50».</summary>
    Decimal = 3,

    /// <summary>
    /// Prozent: Der Wert steht in Prozent (12.5 = 12.50 %). Die Zelle enthält den Anteil (0.125) mit dem Format «0.00 %»,
    /// damit Excel damit rechnet wie mit jedem Prozentwert.
    /// </summary>
    Percent = 4,

    /// <summary>Datum «dd.MM.yyyy»; bei einem Zeitpunkt der Tag in Schweizer Ortszeit.</summary>
    Date = 5,

    /// <summary>Datum und Zeit «dd.MM.yyyy HH:mm» in Schweizer Ortszeit.</summary>
    DateTime = 6,

    /// <summary>Wahrheitswert (Excel zeigt WAHR/FALSCH).</summary>
    Boolean = 7,
}

/// <summary>Spalte eines Blatts.</summary>
/// <param name="Header">Spaltenkopf (fett, die Zeile bleibt beim Blättern stehen).</param>
/// <param name="Kind">Art der Werte.</param>
/// <param name="WidthChars">Breite in Zeichen (0 bis 255); 0 = Vorgabe von Excel.</param>
public sealed record SpreadsheetColumn(string Header, SpreadsheetValueKind Kind, double WidthChars);

/// <summary>Ein Blatt der Mappe.</summary>
/// <param name="Name">Name des Blatts: 1 bis 31 Zeichen ohne <c>[ ] : * ? / \</c>, nicht mit Hochkomma am Anfang oder Ende,
/// in der Mappe eindeutig.</param>
/// <param name="TitleLines">Zeilen über der Tabelle (Titel fett, darunter Filter und Stand); danach eine leere Zeile.</param>
/// <param name="Columns">Die Spalten, mindestens eine, höchstens 16'384.</param>
/// <param name="Rows">Die Zeilen; werden einmal und erst beim Schreiben gelesen. Zellen in der Reihenfolge der Spalten,
/// fehlende bleiben leer; Titel, Leerzeile, Kopf und Zeilen zusammen höchstens 1'048'576 (ohne Titel: 1'048'575
/// Datenzeilen).</param>
public sealed record SpreadsheetSheet(
    string Name,
    IReadOnlyList<string> TitleLines,
    IReadOnlyList<SpreadsheetColumn> Columns,
    IEnumerable<IReadOnlyList<object?>> Rows);

/// <summary>Schreibt Mappen im Format Excel (<c>.xlsx</c>).</summary>
public interface ISpreadsheetWriter
{
    /// <summary>
    /// Schreibt eine .xlsx-Datei (Office Open XML, Inline-Strings, Kopfzeile fett und fixiert, Datum dd.MM.yyyy,
    /// Zahlen #'##0.00, Prozent 0.00 %). Zellen: <see cref="string"/>, <see cref="int"/>, <see cref="long"/>,
    /// <see cref="decimal"/>, <see cref="double"/>, <see cref="DateOnly"/>, <see cref="DateTime"/>,
    /// <see cref="DateTimeOffset"/>, <see cref="bool"/>, <c>null</c> (leer); andere Werte stehen als Text.
    /// Zeitpunkte stehen in Schweizer Ortszeit (<c>Europe/Zurich</c>, mit Sommerzeit): <see cref="DateTimeOffset"/> und
    /// <see cref="DateTime"/> mit <see cref="DateTimeKind.Utc"/> oder <see cref="DateTimeKind.Local"/> werden umgerechnet,
    /// in einer Datumsspalte zählt der Tag nach der Umrechnung; <see cref="DateTime"/> ohne Zone
    /// (<see cref="DateTimeKind.Unspecified"/>) und <see cref="DateOnly"/> stehen, wie sie sind.
    /// </summary>
    /// <param name="sheets">Die Blätter in ihrer Reihenfolge, mindestens eines.</param>
    /// <returns>Der Inhalt der Datei.</returns>
    /// <exception cref="SpreadsheetException">Name, Spalten oder Zeilen verletzen eine Regel.</exception>
    byte[] Write(IReadOnlyList<SpreadsheetSheet> sheets);
}

/// <summary>Formate der Mappen.</summary>
public static class SpreadsheetFormats
{
    /// <summary>Medientyp einer <c>.xlsx</c>-Datei für die Antwort des Servers.</summary>
    public const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>Endung einer Excel-Datei samt Punkt.</summary>
    public const string XlsxExtension = ".xlsx";

    /// <summary>Höchste Anzahl Zeilen eines Blatts in Excel (Titel, Kopf und Daten zusammen).</summary>
    public const int MaxRowsPerSheet = 1_048_576;

    /// <summary>Höchste Anzahl Spalten eines Blatts in Excel.</summary>
    public const int MaxColumnsPerSheet = 16_384;

    /// <summary>Höchste Länge des Namens eines Blatts.</summary>
    public const int MaxSheetNameLength = 31;

    /// <summary>Höchste Anzahl Zeichen einer Zelle; längerer Text wird mit «…» gekürzt.</summary>
    public const int MaxCellTextLength = 32_767;
}

/// <summary>Eine Mappe lässt sich nicht schreiben: Name, Spalten oder Zeilen verletzen eine Regel. Die Meldung ist deutsch.</summary>
public sealed class SpreadsheetException(string message) : Exception(message);
