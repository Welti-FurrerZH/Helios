using System.Globalization;
using Helios.Shared.Application.Spreadsheets;

namespace Helios.Shared.Printing.Spreadsheets;

/// <summary>
/// Prüft Blätter, bevor geschrieben wird: Name nach den Regeln von Excel, Spalten. Die Zeilen prüft das Schreiben, denn
/// sie werden nur einmal gelesen (<see cref="XlsxSheetWriter"/>). Jeder Mangel führt zu einer
/// <see cref="SpreadsheetException"/> mit deutscher Meldung.
/// </summary>
internal static class XlsxRules
{
    /// <summary>Zeichen, die Excel in einem Blattnamen nicht zulässt.</summary>
    private const string ForbiddenNameCharacters = "[]:*?/\\";

    /// <summary>Höchste Breite einer Spalte in Zeichen.</summary>
    public const double MaxColumnWidthChars = 255;

    /// <summary>Prüft Namen und Spalten aller Blätter.</summary>
    public static void CheckSheets(IReadOnlyList<SpreadsheetSheet> sheets)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < sheets.Count; index++)
        {
            var sheet = sheets[index] ?? throw new SpreadsheetException($"Das {Number(index + 1)}. Blatt fehlt.");
            CheckName(sheet.Name);
            if (!names.Add(sheet.Name))
            {
                throw new SpreadsheetException($"Der Name des Blatts «{sheet.Name}» kommt mehrmals vor; Excel unterscheidet Gross- und Kleinschreibung dabei nicht.");
            }

            CheckColumns(sheet);
        }
    }

    /// <summary>Prüft den Namen eines Blatts.</summary>
    public static void CheckName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new SpreadsheetException("Ein Blatt hat keinen Namen.");
        }

        if (name.Length > SpreadsheetFormats.MaxSheetNameLength)
        {
            throw new SpreadsheetException(
                $"Der Name des Blatts «{name}» hat {Number(name.Length)} Zeichen; erlaubt sind höchstens {Number(SpreadsheetFormats.MaxSheetNameLength)}.");
        }

        foreach (var character in name)
        {
            if (ForbiddenNameCharacters.Contains(character, StringComparison.Ordinal))
            {
                throw new SpreadsheetException(
                    $"Der Name des Blatts «{name}» enthält das Zeichen «{character}»; nicht erlaubt sind [ ] : * ? / \\.");
            }

            if (char.IsControl(character) || char.IsSurrogate(character))
            {
                throw new SpreadsheetException($"Der Name des Blatts «{name}» enthält ein Steuerzeichen oder ein unvollständiges Zeichen.");
            }
        }

        if (name[0] == '\'' || name[^1] == '\'')
        {
            throw new SpreadsheetException($"Der Name des Blatts «{name}» darf nicht mit einem Hochkomma beginnen oder enden.");
        }

        if (string.Equals(name, "History", StringComparison.OrdinalIgnoreCase))
        {
            throw new SpreadsheetException("Der Name «History» ist in Excel für den Änderungsverlauf reserviert.");
        }
    }

    private static void CheckColumns(SpreadsheetSheet sheet)
    {
        var columns = sheet.Columns;
        if (columns is null || columns.Count == 0)
        {
            throw new SpreadsheetException($"Das Blatt «{sheet.Name}» hat keine Spalte.");
        }

        if (columns.Count > SpreadsheetFormats.MaxColumnsPerSheet)
        {
            throw new SpreadsheetException(
                $"Das Blatt «{sheet.Name}» hat {Number(columns.Count)} Spalten; erlaubt sind höchstens {Number(SpreadsheetFormats.MaxColumnsPerSheet)}.");
        }

        for (var index = 0; index < columns.Count; index++)
        {
            var column = columns[index]
                ?? throw new SpreadsheetException($"Die {Number(index + 1)}. Spalte des Blatts «{sheet.Name}» fehlt.");
            if (!Enum.IsDefined(column.Kind))
            {
                throw new SpreadsheetException(
                    $"Die Spalte «{column.Header}» des Blatts «{sheet.Name}» hat eine unbekannte Art ({((int)column.Kind).ToString(CultureInfo.InvariantCulture)}).");
            }

            if (!double.IsFinite(column.WidthChars) || column.WidthChars < 0 || column.WidthChars > MaxColumnWidthChars)
            {
                throw new SpreadsheetException(
                    $"Die Breite der Spalte «{column.Header}» des Blatts «{sheet.Name}» ist ungültig; erlaubt sind 0 bis {Number(255)} Zeichen.");
            }
        }
    }

    /// <summary>Zahl in Schweizer Schreibweise für Meldungen: 1'048'576.</summary>
    public static string Number(long value) => value.ToString("#,0", CultureInfo.InvariantCulture).Replace(',', '\'');
}
