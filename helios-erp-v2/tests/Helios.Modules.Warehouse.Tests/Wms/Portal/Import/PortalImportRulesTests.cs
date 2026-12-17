#if HELIOS_LEGACY_IMPORT
using System.Text;
using FluentAssertions;
using Helios.LegacyImport;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using static Helios.Modules.Warehouse.Tests.Wms.Import.WmsImportTestFiles;

namespace Helios.Modules.Warehouse.Tests.Wms.Portal.Import;

/// <summary>Die reinen Regeln der Übernahme des Portals (Entwurf «Kundenportal» 7.3). Alle Werte frei erfunden.</summary>
public sealed class PortalImportRulesTests
{
    private static readonly Dictionary<int, PortalClientRef> _clients = new()
    {
        [4] = new(Id(40), 301, "lager@example.test"),
        [5] = new(Id(50), 302, string.Empty),
    };

    [Theory]
    [InlineData(2, "de")]
    [InlineData(1, "en")]
    [InlineData(3, "fr")]
    [InlineData(4, "de")]
    [InlineData(0, "de")]
    public void Sprache_2_de_1_en_3_fr_sonst_de(int languageId, string expected) =>
        PortalImportRules.Language(languageId).Should().Be(expected);

    [Theory]
    [InlineData(false, false, true, false, PortalAccountStatus.Invited)]
    [InlineData(false, true, true, false, PortalAccountStatus.Locked)]
    [InlineData(false, false, false, false, PortalAccountStatus.Locked)]
    [InlineData(false, false, true, true, PortalAccountStatus.Locked)]
    [InlineData(true, false, true, false, PortalAccountStatus.Deactivated)]
    [InlineData(true, true, false, true, PortalAccountStatus.Deactivated)]
    public void Zustand_nie_aktiv_Hauptkonto_deaktiviert(bool main, bool locked, bool online, bool deleted, PortalAccountStatus expected) =>
        PortalImportRules.Status(main, locked, online, deleted).Should().Be(expected);

    [Fact]
    public void Master_Konto_am_Anmeldenamen_oder_an_Admin_mit_Rolle_6()
    {
        PortalImportRules.LooksLikeMainAccount(" Lager@Example.test ", "lager@example.test", "Muster", 3).Should().BeTrue();
        PortalImportRules.LooksLikeMainAccount("x@example.test", "lager@example.test", "Admin ", 6).Should().BeTrue();
        PortalImportRules.LooksLikeMainAccount("x@example.test", "lager@example.test", "Admin ", 3).Should().BeFalse("nur mit Fachrolle 6");
        PortalImportRules.LooksLikeMainAccount("x@example.test", string.Empty, "Muster", 6).Should().BeFalse();
    }

    [Fact]
    public void Zuordnung_eine_gilt()
    {
        var result = PortalImportRules.Assign([Account(11, client: 4, role: 3)], "999", _clients);

        result.Should().Be(new PortalAccountAssignment(4, 3, null, false));
    }

    [Fact]
    public void Mehrere_Zuordnungen_die_zur_Identity_Rolle_passende_sonst_keine()
    {
        var rows = new[] { Account(11, client: 4, role: 3), Account(12, client: 5, role: 2) };

        PortalImportRules.Assign(rows, "302", _clients).Should().Be(new PortalAccountAssignment(5, 2, null, false));
        PortalImportRules.Assign(rows, "999", _clients).Problem.Should().Be(PortalImportRules.AmbiguousClient);
    }

    [Fact]
    public void Ohne_Zuordnung_der_Lagerkunde_der_Identity_Rolle_Rolle_aus_der_Zuordnung_ohne_Lagerkunde()
    {
        var result = PortalImportRules.Assign([Account(14, client: 0, role: 3), Account(15, client: 4, role: 5, deleted: true)], "302", _clients);

        result.Should().Be(new PortalAccountAssignment(5, 3, null, true), "die gelöschte Zuordnung zählt nicht");
    }

    [Fact]
    public void Identity_Rolle_303_ohne_Zuordnung_kein_Sonderfall()
    {
        PortalImportRules.Assign([Account(0, client: 0, role: 0)], "303", _clients).Problem.Should().Be(PortalImportRules.NoClient303);
        PortalImportRules.Assign([Account(0, client: 0, role: 0)], null, _clients).Problem.Should().Be(PortalImportRules.NoClient);
    }

    [Fact]
    public void Ohne_Fachrolle_keine_Uebernahme()
    {
        PortalImportRules.Assign([Account(11, client: 4, role: 0)], "301", _clients).Problem.Should().Be(PortalImportRules.NoRole);
    }

    [Fact]
    public void Empfaenger_gueltig_ohne_Doppel_hoechstens_fuenf()
    {
        var (valid, invalid, overLimit) = PortalImportRules.Recipients("a@example.test; kaputt ;A@example.test,b@example.test;c@example.test;d@example.test;e@example.test;f@example.test");

        valid.Should().Equal("a@example.test", "b@example.test", "c@example.test", "d@example.test", "e@example.test");
        invalid.Should().Be(1);
        overLimit.Should().Be(1);
        PortalImportRules.Recipients(null).Valid.Should().BeEmpty();
    }

    [Fact]
    public void Adressnummer_alte_wenn_frei_sonst_naechste()
    {
        PortalImportRules.AddressNumber(7, new HashSet<int> { 1, 2 }).Should().Be((7, true));
        PortalImportRules.AddressNumber(2, new HashSet<int> { 1, 2 }).Should().Be((3, false));
        PortalImportRules.AddressNumber(0, new HashSet<int>()).Should().Be((1, false));
    }

    [Fact]
    public void Zu_lange_Texte_gekuerzt()
    {
        PortalImportRules.Fit(" abcdef ", 3).Should().Be(("abc", true));
        PortalImportRules.Fit(null, 3).Should().Be((string.Empty, false));
    }

    [Theory]
    [InlineData("""[{"strSourceDb":"XS_WMS_DATA_Welti","PasswordHash":"x"}]""", "PasswordHash")]
    [InlineData("""[{"SecurityStamp":"x"}]""", "SecurityStamp")]
    [InlineData("""[{"strToken":"x"}]""", "strToken")]
    [InlineData("""[{"strMobilePsw":"x"}]""", "strMobilePsw")]
    [InlineData("""[{"UserName":"x@example.test","intUserID":1}]""", null)]
    public void Spalten_mit_Zugangsdaten_werden_erkannt(string json, string? expected) =>
        PortalImportSource.FindSecretColumn(Encoding.UTF8.GetBytes(json)).Should().Be(expected);

    private static PortalAccountRow Account(int assignment, int client, int role, bool deleted = false) => new()
    {
        Id = assignment,
        IdentityId = "id-x",
        UserId = 1,
        ClientId = client,
        RoleId = role,
        IsAssignmentDeleted = deleted,
        SourceDb = WmsImportSource.WmsDatabase,
    };
}
#endif
