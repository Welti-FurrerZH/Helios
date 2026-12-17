#if HELIOS_LEGACY_IMPORT
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using FluentAssertions;

namespace Helios.Modules.Warehouse.Tests.Wms.Devices.Import;

/// <summary>
/// Die Export-Abfragen der Scanner-Berichte (<c>exports/wms-scanner-users.*.sql</c>, <c>exports/wms-scan-drafts-check.*.sql</c>,
/// Paket S5): nur lesend, nur aus der WMS-Datenbank, ohne gesperrte Spalten, und jede Spalte, die der Bericht liest,
/// liefert der Export.
/// </summary>
public sealed partial class WmsScannerExportQueriesTests
{
    public static TheoryData<string, string[]> Exports => new()
    {
        { "wms-scanner-users.WMS_ScannerUsers.sql", ["intUserID", "intAbacusID", "strOccupation", "dbStatus", "intCompanyLinks"] },
        { "wms-scanner-users.WMS_ScannerUsage.sql", ["intUserID", "intRows", "dtmLast"] },
        { "wms-scan-drafts-check.WMS_trtWMSOrderTask.sql", ["intOrderTaskID", "intLines", "intOpenLines", "dtmLast", "intLockedBy", "intMaxStatus"] },
        { "wms-scan-drafts-check.WMS_trtWMSOrderTaskMoveIn.sql", ["intOrderTaskID", "intLines", "intOpenLines", "dtmLast", "intLockedBy", "intMaxStatus"] },
    };

    [Theory]
    [MemberData(nameof(Exports))]
    public void Abfrage_liest_nur_aus_der_WMS_Datenbank_und_liefert_die_Spalten_des_Berichts(string file, string[] columns)
    {
        var text = File.ReadAllText(Path.Combine(ExportDirectory, file));
        var code = WithoutComments(text);

        code.TrimStart().Should().MatchRegex("^(SELECT|WITH)\\b", file);
        WritingKeyword().IsMatch(code).Should().BeFalse($"{file} schreibt nicht");
        code.Count(character => character == ';').Should().Be(1, "genau eine Anweisung");
        code.Should().Contain("DB_NAME() AS strSourceDb");
        code.Should().Contain("WHERE DB_NAME() = N'XS_WMS_DATA_Welti'");
        code.Should().Contain("ORDER BY");
        SelectAll().IsMatch(code).Should().BeFalse("feste Spaltenliste");
        Forbidden().IsMatch(text).Should().BeFalse("weder in Spalten noch in Kommentaren");
        foreach (var column in columns)
        {
            code.Should().MatchRegex($"\\b{column}\\b", $"{file} liefert {column}");
        }
    }

    /// <summary>
    /// Nachprüfung W6: Der Zustand der Etappe zählt je Richtung (Auslagern 1, Einlagern 2) und nur mit nicht gelöschtem
    /// Artikel, wie <c>usp_WMS_SD_ORDE_GetOrderList.sql:56</c>, <c>:72-73</c>; sonst verdeckt eine abgeschlossene Richtung
    /// die offene Scanliste der anderen.
    /// </summary>
    [Theory]
    [InlineData("wms-scan-drafts-check.WMS_trtWMSOrderTask.sql", 1)]
    [InlineData("wms-scan-drafts-check.WMS_trtWMSOrderTaskMoveIn.sql", 2)]
    public void Zustand_der_Etappe_je_Richtung_und_nur_mit_gueltigem_Artikel(string file, int orderType)
    {
        var code = WithoutComments(File.ReadAllText(Path.Combine(ExportDirectory, file)));
        var start = code.IndexOf("Details AS (", StringComparison.Ordinal);
        start.Should().BeGreaterThan(0, "Teilabfrage der Positionen");
        var details = code[start..code.IndexOf("\n)", start, StringComparison.Ordinal)];

        details.Should().Contain("MAX(OD.intStatus)");
        details.Should().MatchRegex($@"\bOD\.intOrderTyp\s*=\s*{orderType}\b", "nur die Richtung der Datei");
        details.Should().NotMatchRegex($@"\bOD\.intOrderTyp\s*=\s*{3 - orderType}\b");
        details.Should().MatchRegex(@"INNER\s+JOIN\s+dbo\.tblItem\s+AS\s+ITM\s+ON\s+ITM\.intItemID\s*=\s*OD\.intItemID\s+AND\s+ITM\.dbStatus\s*<>\s*'D'");
        details.Should().MatchRegex(@"OD\.dbStatus\s*<>\s*'D'");
    }

    private static string ExportDirectory => Path.GetFullPath(Path.Combine(TestDirectory(), "..", "..", "..", "..", "..", "tools", "Helios.LegacyImport", "exports"));

    private static string TestDirectory([CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

    private static string WithoutComments(string sql) =>
        string.Join('\n', sql.Replace("\r", string.Empty, StringComparison.Ordinal)
            .Split('\n')
            .Where(line => !line.TrimStart().StartsWith("--", StringComparison.Ordinal)));

    [GeneratedRegex(@"\b(INSERT|UPDATE|DELETE|MERGE|EXEC|EXECUTE|CREATE|ALTER|DROP|TRUNCATE|INTO|DECLARE|GRANT|OPENROWSET|OPENQUERY|SET|USE)\b", RegexOptions.IgnoreCase)]
    private static partial Regex WritingKeyword();

    [GeneratedRegex(@"select\s+(\w+\.)?\*|,\s*(\w+\.)?\*", RegexOptions.IgnoreCase)]
    private static partial Regex SelectAll();

    [GeneratedRegex("password|passwort|picsignature|strpsw|mobilepsw", RegexOptions.IgnoreCase)]
    private static partial Regex Forbidden();
}
#endif
