#if HELIOS_LEGACY_IMPORT
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using FluentAssertions;
using Helios.LegacyImport;

namespace Helios.Modules.Warehouse.Tests.Rental.Import;

/// <summary>
/// Die Export-Abfragen des Mietkontos (<c>tools/Helios.LegacyImport/exports/rent-*.sql</c>, Paket MU): reine
/// Abfragen ohne Schreiben, und jede Spalte, die die Übernahme der Positionen liest, liefert der Export auch
/// (sonst läse sie stillschweigend 0 oder leer). Für «fakturiert bis» (Prüfbericht Mietperioden, Fehler A und
/// C) prüft der Test die Bausteine der Abfrage, ohne Datenbank.
/// </summary>
public sealed partial class RentExportQueriesTests
{
    private const string LineExport = "rent-accounts.tblCustRentAccountDetail.sql";

    [Fact]
    public void Jede_Abfrage_des_Mietkontos_liest_nur()
    {
        var files = Directory.GetFiles(ExportDirectory, "rent-*.sql");

        files.Should().NotBeEmpty();
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            var code = WithoutComments(text);

            code.TrimStart().Should().StartWith("SELECT", Path.GetFileName(file));
            WritingKeyword().IsMatch(code).Should().BeFalse($"{Path.GetFileName(file)} schreibt nicht");
            code.Count(character => character == ';').Should().Be(1, "genau eine Anweisung");
            code.TrimEnd().Should().EndWith(";");
            code.Should().Contain("ORDER BY");
            text.Should().NotContainEquivalentOf("passw");
        }
    }

    [Fact]
    public void Der_Export_der_Positionen_liefert_jede_Spalte_die_die_Uebernahme_liest()
    {
        var columns = SelectedColumns(File.ReadAllText(Path.Combine(ExportDirectory, LineExport)));
        var read = ColumnsReadBy(File.ReadAllText(Path.Combine(ToolDirectory, "RentImportRows.cs")), nameof(LegacyRentAccountLineRow));

        read.Should().Contain(new[] { "dtmLastDateTo", "IsLastDateToFallback", "intUndatedPeriodCount", "dtmLastLineDateFrom", "decLastLineFactor", "dtmUnbookedLastDateTo", "intOtherCompanyPeriodCount" });
        columns.Should().Contain(read);
    }

    [Fact]
    public void Fakturiert_bis_zaehlt_nur_verbuchte_Rechnungen_und_nimmt_das_Ersatzdatum()
    {
        var code = Normalized(WithoutComments(File.ReadAllText(Path.Combine(ExportDirectory, LineExport))));

        // Fehler A: «bis» der Periode, sonst der Rechnungszeile, sonst Periodenende der Rechnung; 01.01.1900 ist leer.
        code.Should().Contain(
            "COALESCE(CASE WHEN IIP.dtmDateTo >= '19010101' THEN IIP.dtmDateTo END, CASE WHEN ID.dtmDateTo >= '19010101' THEN ID.dtmDateTo END, " +
            "CASE WHEN I.dtmPeriodEndDate >= '19010101' THEN I.dtmPeriodEndDate END) AS dtmTo");
        code.Should().Contain("MAX(CASE WHEN W.IsBooked = 1 THEN W.dtmTo END) AS dtmLastDateTo");

        // Fehler C: verbucht = Status 40 oder 45, sonst wie die Rechnungsübernahme (mit Nummer verbucht); 35 ist Entwurf.
        code.Should().Contain("WHEN I.intInvoiceID IS NULL OR I.dbStatus = 'D' OR ID.dbStatus = 'D' THEN 0");
        code.Should().Contain("WHEN I.intStatus IN (40, 45) THEN 1 WHEN I.intStatus = 35 THEN 0 WHEN I.intInvoiceNo > 0 THEN 1 ELSE 0");
        code.Should().Contain("MAX(CASE WHEN W.IsBooked = 0 AND W.IsOtherCompany = 0 THEN W.dtmTo END) AS dtmUnbookedLastDateTo");
        code.Should().Contain("WHERE IIP.dbStatus <> 'D'");
    }

    [Fact]
    public void Fakturiert_bis_zaehlt_nur_Perioden_derselben_Firma()
    {
        var code = Normalized(WithoutComments(File.ReadAllText(Path.Combine(ExportDirectory, LineExport))));

        // Wie das Original (usp_INVOv3_InitInvoiceMakeRentItem.sql:276, IIP.intCompanyID = @intCompanyID): DD fehlt,
        // wenn die Periode einer anderen oder keiner Firma gehört; sie zählt dann nie und wird gezählt (Befund).
        code.Should().Contain(
            "LEFT OUTER JOIN dbo.tblCustRentAccountDetail AS DD ON DD.intRentAccountDID = IIP.intRentAccountDID AND DD.intCompanyID = IIP.intCompanyID");
        code.Should().Contain("CASE WHEN DD.intRentAccountDID IS NULL THEN 1 ELSE 0 END AS IsOtherCompany");
        code.Should().Contain("CASE WHEN DD.intRentAccountDID IS NULL THEN 0 WHEN I.intInvoiceID IS NULL");
        code.Should().Contain("SUM(W.IsOtherCompany) AS intOtherCompanyPeriodCount");
        code.Should().Contain("B.IsOtherCompany,");
    }

    [Fact]
    public void Der_Faktor_kommt_nur_von_einer_Rechnungszeile_der_Position()
    {
        var code = Normalized(WithoutComments(File.ReadAllText(Path.Combine(ExportDirectory, LineExport))));

        // Gleicher Artikel und keine andere Auftragsposition; sonst leer (Wert bleibt, Befund «Abdeckung nicht nachgewiesen»).
        code.Should().Contain(
            "CASE WHEN ID.intItemID = DD.intItemID AND (ISNULL(ID.intOrderDID, 0) <= 0 OR ISNULL(DD.intOrderDID, 0) <= 0 " +
            "OR ID.intOrderDID = DD.intOrderDID) THEN ID.decHRPeriod END AS decLineFactor");
        code.Should().NotContain("ID.decHRPeriod AS decLineFactor");
        code.Should().Contain("MAX(CASE WHEN W.intBookedRank = 1 AND W.IsBooked = 1 THEN W.decLineFactor END) AS decLastLineFactor");
    }

    private static string ToolDirectory => Path.GetFullPath(Path.Combine(TestDirectory(), "..", "..", "..", "..", "tools", "Helios.LegacyImport"));

    private static string ExportDirectory => Path.Combine(ToolDirectory, "exports");

    private static string TestDirectory([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

    /// <summary>Die Abfrage ohne Kommentarzeilen, mit Zeilenende «\n».</summary>
    private static string WithoutComments(string sql) =>
        string.Join('\n', sql.Replace("\r", string.Empty, StringComparison.Ordinal)
            .Split('\n')
            .Where(line => !line.TrimStart().StartsWith("--", StringComparison.Ordinal)));

    /// <summary>Jede Folge von Leerraum als ein Leerzeichen, ohne Leerraum nach «(».</summary>
    private static string Normalized(string sql) => Whitespace().Replace(sql, " ").Replace("( ", "(", StringComparison.Ordinal);

    /// <summary>Die Namen der Spalten der äusseren Abfrage: der Alias nach «AS», sonst der Name nach dem letzten Punkt.</summary>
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

    /// <summary>Die Spaltennamen, die <c>Parse</c> des Typs liest.</summary>
    private static List<string> ColumnsReadBy(string text, string rowType)
    {
        var source = text.Replace("\r", string.Empty, StringComparison.Ordinal);
        var type = source.IndexOf($"class {rowType}", StringComparison.Ordinal);
        type.Should().BeGreaterThanOrEqualTo(0, $"{rowType} steht in der Quelldatei");
        var parse = source.IndexOf("Parse(JsonElement row)", type, StringComparison.Ordinal);
        var end = source.IndexOf("};", parse, StringComparison.Ordinal);
        return [.. ColumnLiteral().Matches(source[parse..end])
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)];
    }

    [GeneratedRegex(@"\b(INSERT|UPDATE|DELETE|MERGE|EXEC|EXECUTE|CREATE|ALTER|DROP|TRUNCATE|INTO|DECLARE|GRANT|OPENROWSET|OPENQUERY)\b", RegexOptions.IgnoreCase)]
    private static partial Regex WritingKeyword();

    [GeneratedRegex(@"\bAS\s+(\w+)$")]
    private static partial Regex AliasColumn();

    [GeneratedRegex("\"((?:int|str|dtm|dec|de|Is|db)\\w*)\"")]
    private static partial Regex ColumnLiteral();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
#endif
