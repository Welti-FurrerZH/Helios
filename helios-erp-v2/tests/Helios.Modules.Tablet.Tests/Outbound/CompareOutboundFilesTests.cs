using System.Text;
using System.Text.Json;
using FluentAssertions;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Common.Ports;
using Helios.Modules.Tablet.Application.Outbound;
using Helios.Modules.Tablet.Domain.Format;
using Helios.Modules.Tablet.Tests.Outbound.Fakes;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Tablet.Tests.Outbound;

/// <summary>
/// Vergleichsläufe V1 bis V3 (7.3). Die «Originale» sind hier mit dem Schreiber erzeugt und gezielt
/// verändert; echte Originaldateien sieht kein Test.
/// </summary>
public sealed class CompareOutboundFilesTests
{
    private const string Secret = "geheim-123";

    private static readonly DateTime _old = new(2026, 11, 20, 18, 0, 0, DateTimeKind.Utc);

    /// <summary>Eine Etappe, deren Zuteilungen alle einen alten Schlüssel haben (wie bei XS:Dispo gesendet).</summary>
    private static TabletTaskSource LegacyTask() =>
        OutboundSamples.Task() with
        {
            Assignments = OutboundSamples.Task().Assignments
                .Select(assignment => assignment.AssignmentId == OutboundSamples.HelperAssignment ? assignment with { LegacyId = 7_000_002 } : assignment)
                .ToList(),
        };

    private static async Task<byte[]> OriginalAsync(OutboundTestHost host, params TabletTaskSource[] tasks)
    {
        var files = new List<TabletOrderFile>();
        foreach (var task in tasks)
        {
            var keys = await OutboundKeys.ResolveAsync(new LegacyOutboundKeyResolver(), OutboundFileBuilder.KeyRequests(task), CancellationToken.None);
            files.Add(OutboundFileBuilder.BuildOrderFile(task, keys));
        }

        // Wie das Original: Zugangsdaten im Klartext in der Wurzel (XF-01).
        return ImportXmlWriter.WriteOrders(new TabletFileHeader(host.Options.PortalCompanyId, Secret, Secret), files);
    }

    private static OutboundTestHost Host()
    {
        var host = new OutboundTestHost();
        host.Orders.Put(LegacyTask());
        return host;
    }

    private static void Put(OutboundTestHost host, string name, byte[] bytes) =>
        host.Folder.Put(TabletFolderKind.CompareOutbound, name, bytes, _old);

    private static Task<FluentResults.Result<CompareReportDto>> Compare(OutboundTestHost host, int fileKind = TabletFileKinds.Order, bool includeValues = false) =>
        host.Compare().Handle(new CompareOutboundFiles(fileKind, includeValues), CancellationToken.None);

    [Fact]
    public async Task V1_gleiche_Datei_ist_gleich_ohne_die_Zugangsdaten_zu_vergleichen_oder_auszugeben()
    {
        var host = Host();
        Put(host, "Import_1_111033.xml", await OriginalAsync(host, LegacyTask()));

        var report = (await Compare(host, includeValues: true)).Value;

        report.FilesRead.Should().Be(1);
        report.FilesCompared.Should().Be(1);
        report.FilesEqual.Should().Be(1);
        report.Attributes.Should().OnlyContain(count => count.Missing == 0 && count.Extra == 0 && count.Different == 0);
        report.Attributes.Should().Contain(count => count.Element == "ORDER" && count.Name == "PRINCIPAL_NAME1" && count.Equal == 1);
        report.Attributes.Should().NotContain(count => count.Name == "loginname" || count.Name == "password");
        report.Files.Single().BytesEqual.Should().BeFalse("die Zugangsdaten der Wurzel weichen ab (XF-01)");
        report.Form.Should().BeEmpty();
        JsonSerializer.Serialize(report).Should().NotContain(Secret);
        host.Runs.Items.Single().Kind.Should().Be(6);
        host.Keys.Keys.Should().BeEmpty("der Vergleich legt keine Schlüssel an");
        host.Files.Items.Should().BeEmpty("der Vergleich schreibt keine Hindatei");
    }

    [Fact]
    public async Task V1_Abweichungen_nur_als_Namen_und_Zahlen_Werte_nur_auf_Wunsch()
    {
        var host = Host();
        var text = Encoding.UTF8.GetString(await OriginalAsync(host, LegacyTask()))
            .Replace("PRINCIPAL_NAME1=\"Muster, Anna (12345)\"", "PRINCIPAL_NAME1=\"Muster, Anna (99999)\"", StringComparison.Ordinal)
            .Replace(" MAIL=\"kontakt@example.invalid\"", string.Empty, StringComparison.Ordinal);
        Put(host, "Import_1_111033.xml", Encoding.UTF8.GetBytes(text));

        var report = (await Compare(host)).Value;

        report.FilesEqual.Should().Be(0);
        report.Attributes.Single(count => count.Element == "ORDER" && count.Name == "PRINCIPAL_NAME1").Different.Should().Be(1);
        report.Attributes.Single(count => count.Element == "ORDER" && count.Name == "MAIL").Extra.Should().Be(1);
        report.Samples.Should().BeEmpty();
        JsonSerializer.Serialize(report).Should().NotContain("99999").And.NotContain("Muster");

        var withValues = (await Compare(host, includeValues: true)).Value;
        withValues.Samples.Should().Contain(sample => sample.Name == "PRINCIPAL_NAME1" && sample.Original == "Muster, Anna (99999)");
    }

    [Fact]
    public async Task V1_Datei_mit_mehreren_Auftraegen_und_unbekannter_Etappe()
    {
        var host = Host();
        var unknown = OutboundSamples.Task(Guid.NewGuid(), taskNumber: 7);
        Put(host, "Import_1_111034.xml", await OriginalAsync(host, LegacyTask(), unknown));

        var report = (await Compare(host)).Value;

        report.FilesWithoutTask.Should().Be(1);
        report.Files.Single().Problem.Should().Be("1 von 2 Etappen nicht gefunden.");
        report.Files.Single().Elements.Should().Be(2);
        report.Attributes.Single(count => count.Element == "ORDER" && count.Name.Length == 0).Missing.Should().Be(1);
    }

    [Fact]
    public async Task V3_Form_Kennung_Zeilenende_und_Reihenfolge_der_Attribute()
    {
        var host = Host();
        var text = Encoding.UTF8.GetString(await OriginalAsync(host, LegacyTask()))
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("<ORDER ORDER_ID=\"300-00017-A2\" ORDERTYPE=\"1\"", "<ORDER ORDERTYPE=\"1\" ORDER_ID=\"300-00017-A2\"", StringComparison.Ordinal);
        Put(host, "Import_1_111033.xml", [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(text)]);

        var report = (await Compare(host)).Value;

        report.FilesEqual.Should().Be(1, "kanonisch gleich");
        report.Form.Should().Contain(new CompareFormFindingDto("Kennung am Dateianfang", "mit", "ohne", 1));
        report.Form.Should().Contain(new CompareFormFindingDto("Zeilenende", "LF", "CRLF", 1));
        report.Form.Should().Contain(finding => finding.Check == "Reihenfolge ORDER" && finding.Original.StartsWith("ORDERTYPE ORDER_ID", StringComparison.Ordinal));
    }

    [Fact]
    public async Task V2_Listen_als_Menge_ueber_den_Schluessel()
    {
        var host = Host();
        var users = OutboundFileBuilder.BuildUsers(OutboundSamples.Employees()).Users.Reverse().ToList();
        users.RemoveAt(0);
        users.Add(new TabletUser("999999", "Nur", "Original", "301", "Festangestellter", true));
        Put(host, "Userlist_1_111038.xml", ImportXmlWriter.WriteUsers(host.Options.FileHeader, users));
        Put(host, "Vehicle_1_111037.xml", [1, 2, 3]);

        var report = (await Compare(host, TabletFileKinds.Users)).Value;

        report.FilesRead.Should().Be(1, "nur Dateien der Art");
        var user = report.Attributes.Single(count => count.Element == "USER" && count.Name.Length == 0);
        user.Missing.Should().Be(1, "999999 fehlt bei Helios");
        user.Extra.Should().Be(1, "345678 fehlt im Original");
        report.Attributes.Single(count => count.Element == "USER" && count.Name == "LASTNAME").Different.Should().Be(0, "die Reihenfolge der Einträge zählt nicht");
    }

    [Fact]
    public async Task Nicht_lesbare_Datei_wird_gezaehlt()
    {
        var host = Host();
        Put(host, "Import_1_111035.xml", Encoding.UTF8.GetBytes("<IMPORT><ORDER"));

        var report = (await Compare(host)).Value;

        report.FilesUnreadable.Should().Be(1);
        report.Files.Single().Problem.Should().NotBeNull();
    }

    [Fact]
    public async Task Ohne_Vergleichsordner_scheitert_mit_Regel()
    {
        var host = Host();
        host.Options = host.Options with { CompareFolder = string.Empty };

        var result = await Compare(host);

        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletOutboundRules.CompareFolderMissing);
    }

    [Fact]
    public async Task Nur_mit_Recht_Einfuehrung()
    {
        var host = Host();
        host.User = new FakeCurrentUser(TabletPermissions.Send);

        var result = await Compare(host);

        result.Errors.Single().Should().BeOfType<ForbiddenError>();
    }
}
