#if HELIOS_LEGACY_IMPORT
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using FluentAssertions;
using Helios.LegacyImport;

namespace Helios.Modules.Invoice.Tests.Import;

/// <summary>
/// Die Export-Abfragen der Übernahme der Rechnung (<c>tools/Helios.LegacyImport/exports/invoice*.sql</c>):
/// je Datei genau ein SELECT mit fester Spaltenliste, und jede Spalte, die die Übernahme liest, liefert
/// der Export auch. Fehlt eine Spalte, läse die Übernahme stillschweigend 0 oder leer.
/// </summary>
public sealed partial class InvoiceExportQueriesTests
{
    // Audit- und Löschspalten liest LegacyJson (ReadStamp, ReadIsDeleted), nicht die Zeile selbst.
    private static readonly string[] _stampColumns =
        ["dbStatus", "intCreatedBy", "strCreatedByName", "dtmCreatedDate", "intUpdatedBy", "strUpdatedByName", "dtmUpdatedDate"];

    [Theory]
    [InlineData("invoices.tblInvoice.sql", "InvoiceImportRows.cs", nameof(LegacyInvoiceRow), true)]
    [InlineData("invoices.tblInvoice.sql", "InvoiceNumberCounterImport.cs", nameof(LegacyInvoiceNumberRow), false)]
    [InlineData("invoices.tblInvoiceDetail.sql", "InvoiceImportRows.cs", nameof(LegacyInvoiceLineRow), true)]
    [InlineData("invoices.tblInvoiceItemPeriod.sql", "InvoiceImportRows.cs", nameof(LegacyInvoiceLinePeriodRow), true)]
    [InlineData("invoice-number-counter.xst_AutoId.sql", "InvoiceImportRows.cs", nameof(LegacyInvoiceCounterRow), false)]
    public void Der_Export_liefert_jede_Spalte_die_die_Uebernahme_liest(string exportFile, string sourceFile, string rowType, bool withStamp)
    {
        var columns = SelectedColumns(File.ReadAllText(Path.Combine(ExportDirectory, exportFile)));
        var read = ColumnsReadBy(File.ReadAllText(Path.Combine(ToolDirectory, sourceFile)), rowType);

        read.Should().NotBeEmpty();
        columns.Should().Contain(read, $"{rowType} liest diese Spalten aus {exportFile}");
        if (withStamp)
        {
            columns.Should().Contain(_stampColumns);
        }
    }

    [Theory]
    [InlineData("invoices.tblInvoice.sql")]
    [InlineData("invoices.tblInvoiceDetail.sql")]
    [InlineData("invoices.tblInvoiceItemPeriod.sql")]
    [InlineData("invoice-number-counter.xst_AutoId.sql")]
    public void Jede_Abfrage_ist_genau_ein_SELECT_mit_fester_Spaltenliste_und_ohne_Passwort(string exportFile)
    {
        var text = File.ReadAllText(Path.Combine(ExportDirectory, exportFile));
        var code = WithoutComments(text);

        SelectKeyword().Matches(code).Should().HaveCount(1);
        code.Should().NotContain("*", "kein SELECT * und keine Spalte mit Stern");
        text.Should().NotContainEquivalentOf("passw").And.NotContainEquivalentOf("password");
        code.Should().Contain("ORDER BY", "die Übernahme liest den Export als sortierten Strom");
    }

    [Fact]
    public void Die_Exporte_der_Rechnung_tragen_den_Namen_ihres_Befehls()
    {
        Directory.GetFiles(ExportDirectory, "invoice*.sql").Select(file => Path.GetFileName(file))
            .Should().BeEquivalentTo(
                "invoices.tblInvoice.sql",
                "invoices.tblInvoiceDetail.sql",
                "invoices.tblInvoiceItemPeriod.sql",
                "invoice-number-counter.xst_AutoId.sql");
    }

    private static string ToolDirectory => Path.GetFullPath(Path.Combine(TestDirectory(), "..", "..", "..", "tools", "Helios.LegacyImport"));

    private static string ExportDirectory => Path.Combine(ToolDirectory, "exports");

    private static string TestDirectory([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

    /// <summary>Die Abfrage ohne Kommentarzeilen, mit Zeilenende «\n».</summary>
    private static string WithoutComments(string sql) =>
        string.Join('\n', sql.Replace("\r", string.Empty, StringComparison.Ordinal)
            .Split('\n')
            .Where(line => !line.TrimStart().StartsWith("--", StringComparison.Ordinal)));

    /// <summary>Die Namen der Spalten der Abfrage: der Alias nach «AS», sonst der Name nach dem letzten Punkt.</summary>
    private static HashSet<string> SelectedColumns(string text)
    {
        var sql = WithoutComments(text);
        var start = sql.IndexOf("SELECT", StringComparison.Ordinal);
        var end = sql.IndexOf("\nFROM ", start, StringComparison.Ordinal);
        var columns = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in sql[(start + "SELECT".Length)..end].Split('\n'))
        {
            var line = raw.Trim().TrimEnd(',');
            if (line.Length == 0)
            {
                continue;
            }

            var alias = AliasColumn().Match(line);
            columns.Add(alias.Success ? alias.Groups[1].Value : line[(line.LastIndexOf('.') + 1)..]);
        }

        return columns;
    }

    /// <summary>Die Spaltennamen, die <c>Parse</c> des Typs liest (Zeichenketten zwischen «Parse(» und dem Ende des Ausdrucks).</summary>
    private static List<string> ColumnsReadBy(string text, string rowType)
    {
        var source = text.Replace("\r", string.Empty, StringComparison.Ordinal);
        var type = source.IndexOf($" {rowType}(", StringComparison.Ordinal) is var record and >= 0
            ? record
            : source.IndexOf($"class {rowType}", StringComparison.Ordinal);
        type.Should().BeGreaterThanOrEqualTo(0, $"{rowType} steht in der Quelldatei");
        var parse = source.IndexOf("Parse(JsonElement row)", type, StringComparison.Ordinal);
        var end = source.IndexOf(");\n", parse, StringComparison.Ordinal) is var call and >= 0 ? call : source.Length;
        var objectEnd = source.IndexOf("};", parse, StringComparison.Ordinal);
        if (objectEnd >= 0 && objectEnd < end)
        {
            end = objectEnd;
        }

        return [.. ColumnLiteral().Matches(source[parse..end])
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)];
    }

    [GeneratedRegex(@"\bSELECT\b")]
    private static partial Regex SelectKeyword();

    [GeneratedRegex(@"\bAS\s+(\w+)$")]
    private static partial Regex AliasColumn();

    [GeneratedRegex("\"((?:int|str|dtm|dec|de|Is|db)\\w*)\"")]
    private static partial Regex ColumnLiteral();
}
#endif
