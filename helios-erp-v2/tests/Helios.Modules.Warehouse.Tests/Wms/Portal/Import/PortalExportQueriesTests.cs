#if HELIOS_LEGACY_IMPORT
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using FluentAssertions;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Import;

/// <summary>
/// Die Export-Abfragen des Kundenportals (<c>exports/portal-*.sql</c>, Paket WP6): nur lesend, nur aus der WMS-Datenbank,
/// ohne gesperrte Wörter (auch nicht in Kommentaren), ohne Spalten mit Zugangsdaten, und jede Spalte, die die Übernahme
/// liest, liefert der Export.
/// </summary>
public sealed partial class PortalExportQueriesTests
{
    public static TheoryData<string, string[]> Exports => new()
    {
        { "portal-access.WMS_PortalRoles.sql", ["intRoleID", "strRoleName", "strRoleDesc", "IsWebAPI", "dbStatus"] },
        { "portal-access.WMS_PortalFunctions.sql", ["intWMSContextID", "strName", "strMethod", "dbStatus"] },
        { "portal-access.WMS_PortalPermissions.sql", ["intWMSContextAccessID", "intWMSContextID", "intRoleID", "intCompDepID", "IsEnabled", "IsReadOnly", "IsDelete", "dbStatus", "dtmUpdatedDate"] },
        {
            "portal-accounts.WMS_PortalAccounts.sql",
            ["strIdentityId", "UserName", "Email", "EmailConfirmed", "strIdentityRole", "intIdentityRoleCount", "intUserID", "strUserFirstName", "strUserLastName",
             "strAddress1", "strZip", "strCity", "strState", "strPhone", "strFax", "strEMail", "intLanguageID", "IsUserLocked", "IsUserOnline", "strUserDbStatus",
             "dtmCreatedDate", "dtmUpdatedDate", "intUserCompanyID", "intCompDepID", "intRoleID", "strUserCompanyDbStatus"]
        },
        { "portal-accounts.WMS_PortalIdentityRoles.sql", ["Id", "Name"] },
        {
            "portal-addresses.WMS_PortalAddresses.sql",
            ["intAddrID", "intAddrNo", "intBuildingNo", "strShortName", "strName", "strFirstName", "strAddress1", "strAddress2", "strAddress3", "strAddress4",
             "intCountryID", "strZip", "strCity", "strPhone1", "strPhone2", "strEMail", "strWeb", "IsActive", "intCompDepID", "dbStatus"]
        },
        { "portal-settings.WMS_PortalClientSettings.sql", ["intCompDepID", "intDepNumber", "strOtherPagesTray", "intPriceID", "intText6_tx_key", "strNotes", "dbStatus"] },
        { "portal-settings.WMS_PortalClientTexts.sql", ["intTxtDID", "intTxtID", "intLanguageID", "strText", "dbStatus"] },
    };

    [Fact]
    public void Genau_acht_Abfragen_des_Portals()
    {
        Directory.GetFiles(ExportDirectory, "portal-*.sql").Select(Path.GetFileName).Should().BeEquivalentTo(Exports.Select(entry => (string)entry[0]));
    }

    [Theory]
    [MemberData(nameof(Exports))]
    public void Abfrage_liest_nur_aus_der_WMS_Datenbank_und_liefert_die_Spalten_der_Uebernahme(string file, string[] columns)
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
        Forbidden().IsMatch(text).Should().BeFalse("die Wortsperre gilt auch für Kommentare");
        foreach (var column in columns)
        {
            code.Should().MatchRegex($"\\b{column}\\b", $"{file} liefert {column}");
        }
    }

    [Theory]
    [MemberData(nameof(Exports))]
    public void Keine_Zugangsdaten_und_kein_Mastertoken(string file, string[] columns)
    {
        _ = columns;
        var code = WithoutComments(File.ReadAllText(Path.Combine(ExportDirectory, file)));

        Secret().IsMatch(code).Should().BeFalse($"{file} liest weder Hash, Sicherheitsstempel noch strToken (7.5)");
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

    [GeneratedRegex(@"Hash|SecurityStamp|strToken|PhoneNumber|psw", RegexOptions.IgnoreCase)]
    private static partial Regex Secret();
}
#endif
