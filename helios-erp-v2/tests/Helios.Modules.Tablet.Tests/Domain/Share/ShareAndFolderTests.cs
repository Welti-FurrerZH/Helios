#if HELIOS_TABLET_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Infrastructure.Share;
using Helios.Shared.Domain.Abstractions;
using NSubstitute;

namespace Helios.Modules.Tablet.Tests.Domain.Share;

/// <summary>
/// Zugriff auf die Ablage (Reg. C-072) ohne Netz: Verbindung mit Dienstkonto über eine ersetzte
/// Windows-Schnittstelle; Ordner in einem eigenen Verzeichnis unter <c>%TEMP%</c>.
/// </summary>
public sealed class ShareAndFolderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "helios-tablet-tests", Guid.NewGuid().ToString("N"));

    public ShareAndFolderTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Ein Rest im Temp-Ordner stört keinen Test.
        }
    }

    [Fact]
    public async Task Ohne_Konto_keine_Verbindung()
    {
        var api = new FakeNetworkApi();
        using var connector = new WindowsShareConnector(new TabletOptions(), api);

        await using (await connector.ConnectAsync(@"\\server\transfer\AG\Dispo2XOR", CancellationToken.None))
        {
        }

        connector.HasAccount.Should().BeFalse();
        api.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Mit_Konto_wird_die_Freigabe_einmal_verbunden_und_nach_der_letzten_Nutzung_getrennt()
    {
        var api = new FakeNetworkApi();
        using var connector = new WindowsShareConnector(new TabletOptions { ShareUserName = "FIRMA\\dienst", SharePassword = "pw" }, api);

        var first = await connector.ConnectAsync(@"\\server\transfer\AG\Dispo2XOR", CancellationToken.None);
        var second = await connector.ConnectAsync(@"\\SERVER\transfer\AG\XOR2Dispo", CancellationToken.None);
        await using (await connector.ConnectAsync(@"C:\lokal\Archiv", CancellationToken.None))
        {
        }

        api.Calls.Should().Equal(@"add \\server\transfer FIRMA\dienst");
        await first.DisposeAsync();
        await first.DisposeAsync();
        api.Calls.Should().HaveCount(1);
        await second.DisposeAsync();
        api.Calls.Should().Equal(@"add \\server\transfer FIRMA\dienst", @"cancel \\server\transfer");
    }

    [Fact]
    public async Task Abgelehnte_Verbindung_nennt_den_Code_aber_weder_Konto_noch_Passwort()
    {
        var api = new FakeNetworkApi { Result = 1326 };
        using var connector = new WindowsShareConnector(new TabletOptions { ShareUserName = "FIRMA\\dienst", SharePassword = "streng-geheim" }, api);

        var act = () => connector.ConnectAsync(@"\\server\transfer\x", CancellationToken.None);

        var error = (await act.Should().ThrowAsync<TabletShareException>()).Which;
        error.NativeErrorCode.Should().Be(1326);
        error.Message.Should().Contain("1326").And.NotContain("streng-geheim").And.NotContain("dienst");
    }

    [Theory]
    [InlineData(@"\\server\transfer\AG", @"\\server\transfer")]
    [InlineData(@"//server/transfer", @"\\server\transfer")]
    public void Freigabe_eines_UNC_Pfads(string path, string expected)
    {
        WindowsShareConnector.TryGetShareRoot(path, out var root).Should().BeTrue();
        root.Should().Be(expected);
    }

    [Theory]
    [InlineData(@"C:\Ablage")]
    [InlineData(@"\\server")]
    [InlineData(@"\\?\C:\Ablage")]
    [InlineData("")]
    public void Keine_Freigabe_bei_lokalen_und_Geraete_Pfaden(string path) =>
        WindowsShareConnector.TryGetShareRoot(path, out _).Should().BeFalse();

    [Theory]
    [InlineData("..\\boot.ini")]
    [InlineData("a/../../x.xml")]
    [InlineData("C:\\Windows\\x.xml")]
    [InlineData("CON")]
    [InlineData("nul.xml")]
    [InlineData("a:b.xml")]
    [InlineData("x.xml.")]
    [InlineData("")]
    public void Unerlaubte_Namen_werden_abgewiesen(string name) =>
        FluentActions.Invoking(() => TabletPathGuard.Combine(@"C:\Ablage", name, allowSubfolders: true)).Should().Throw<ArgumentException>();

    [Fact]
    public void Unterordner_nur_in_eigenen_Ordnern()
    {
        TabletPathGuard.Combine(@"C:\Ablage", "XOR2Dispo/2026/11/export_1.xml", allowSubfolders: true)
            .Should().Be(@"C:\Ablage\XOR2Dispo\2026\11\export_1.xml");
        FluentActions.Invoking(() => TabletPathGuard.Combine(@"C:\Ablage", "sub/x.xml", allowSubfolders: false)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public async Task XR11_Schreibt_unteilbar_und_ueberschreibt_nie()
    {
        var folder = Folder(new TabletOptions { DryRun = false, OutboundFolder = Path.Combine(_root, "out") });
        Directory.CreateDirectory(Path.Combine(_root, "out"));

        await folder.WriteAtomicAsync(TabletFolderKind.Outbound, "Import_1_5.xml", "<IMPORT />"u8.ToArray(), CancellationToken.None);

        File.ReadAllBytes(Path.Combine(_root, "out", "Import_1_5.xml")).Should().Equal("<IMPORT />"u8.ToArray());
        File.Exists(Path.Combine(_root, "out", "Import_1_5.tmp")).Should().BeFalse();
        (await folder.ListAsync(TabletFolderKind.Outbound, CancellationToken.None)).Select(entry => entry.Name).Should().Equal("Import_1_5.xml");
        await FluentActions.Awaiting(() => folder.WriteAtomicAsync(TabletFolderKind.Outbound, "Import_1_5.xml", new byte[1], CancellationToken.None))
            .Should().ThrowAsync<IOException>();
        await FluentActions.Awaiting(() => folder.WriteAtomicAsync(TabletFolderKind.Outbound, "sub\\Import_1_6.xml", new byte[1], CancellationToken.None))
            .Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Probelauf_schreibt_nie_in_die_fremden_Ordner()
    {
        var folder = Folder(new TabletOptions
        {
            DryRun = true,
            OutboundFolder = Path.Combine(_root, "out"),
            InboundFolder = Path.Combine(_root, "in"),
            DryRunFolder = Path.Combine(_root, "probe"),
            ArchiveFolder = Path.Combine(_root, "archiv"),
        });

        await FluentActions.Awaiting(() => folder.WriteAtomicAsync(TabletFolderKind.Outbound, "Import_1_5.xml", new byte[1], CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => folder.MoveAsync(TabletFolderKind.Inbound, "export_300-00017-A2.xml", TabletFolderKind.Archive, "x.xml", CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(() => folder.DeleteAsync(TabletFolderKind.Outbound, "Import_1_5.xml", CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>();

        await folder.WriteAtomicAsync(TabletFolderKind.DryRun, "Import_1_5.xml", new byte[1], CancellationToken.None);
        File.Exists(Path.Combine(_root, "probe", "Import_1_5.xml")).Should().BeTrue();
        File.Exists(Path.Combine(_root, "out", "Import_1_5.xml")).Should().BeFalse();
        await FluentActions.Awaiting(() => folder.ListAsync(TabletFolderKind.Inbound, CancellationToken.None))
            .Should().ThrowAsync<DirectoryNotFoundException>("ein fehlender fremder Ordner ist ein Fehler, nicht leer");
    }

    [Fact]
    public async Task Ein_fehlender_fremder_Ordner_ist_ein_Fehler_und_wird_nie_angelegt()
    {
        var outbound = Path.Combine(_root, "fehlt", "Dispo2XOR");
        var folder = Folder(new TabletOptions
        {
            DryRun = false,
            OutboundFolder = outbound,
            InboundFolder = Path.Combine(_root, "fehlt", "XOR2Dispo"),
            ArchiveFolder = Path.Combine(_root, "archiv"),
            DryRunFolder = Path.Combine(_root, "probe"),
        });

        await FluentActions.Awaiting(() => folder.ListAsync(TabletFolderKind.Outbound, CancellationToken.None)).Should().ThrowAsync<DirectoryNotFoundException>();
        await FluentActions.Awaiting(() => folder.ListAsync(TabletFolderKind.Inbound, CancellationToken.None)).Should().ThrowAsync<DirectoryNotFoundException>();
        await FluentActions.Awaiting(() => folder.WriteAtomicAsync(TabletFolderKind.Outbound, "Import_1_5.tmp", new byte[1], CancellationToken.None))
            .Should().ThrowAsync<DirectoryNotFoundException>();
        await FluentActions.Awaiting(() => folder.DeleteAsync(TabletFolderKind.Outbound, "Import_1_5.xml", CancellationToken.None))
            .Should().ThrowAsync<DirectoryNotFoundException>();
        Directory.Exists(outbound).Should().BeFalse("Helios legt einen fremden Ordner nie an (falscher Pfad, Netzunterbruch)");

        (await folder.ListAsync(TabletFolderKind.Archive, CancellationToken.None)).Should().BeEmpty("eigene Ordner dürfen fehlen");
        await folder.DeleteAsync(TabletFolderKind.DryRun, "Import_1_5.xml", CancellationToken.None);
        await folder.WriteAtomicAsync(TabletFolderKind.DryRun, "Import_1_5.xml", new byte[1], CancellationToken.None);
        File.Exists(Path.Combine(_root, "probe", "Import_1_5.xml")).Should().BeTrue("ein eigener Ordner entsteht beim ersten Schreiben");
    }

    [Fact]
    public async Task Bereitlegen_und_Umbenennen_im_fremden_Ordner()
    {
        var outbound = Path.Combine(_root, "out");
        Directory.CreateDirectory(outbound);
        var folder = Folder(new TabletOptions { DryRun = false, OutboundFolder = outbound });

        await folder.WriteAtomicAsync(TabletFolderKind.Outbound, "Import_1_5.tmp", "<IMPORT />"u8.ToArray(), CancellationToken.None);
        (await folder.ListAsync(TabletFolderKind.Outbound, CancellationToken.None)).Select(entry => entry.Name).Should().Equal("Import_1_5.tmp");
        await folder.MoveAsync(TabletFolderKind.Outbound, "Import_1_5.tmp", TabletFolderKind.Outbound, "Import_1_5.xml", CancellationToken.None);

        (await folder.ListAsync(TabletFolderKind.Outbound, CancellationToken.None)).Select(entry => entry.Name).Should().Equal("Import_1_5.xml");
        File.ReadAllBytes(Path.Combine(outbound, "Import_1_5.xml")).Should().Equal("<IMPORT />"u8.ToArray());
    }

    [Fact]
    public async Task Liest_nur_ruhende_Dateien_und_verschiebt_ins_Archiv_mit_Unterordner()
    {
        var inbound = Path.Combine(_root, "in");
        Directory.CreateDirectory(inbound);
        var path = Path.Combine(inbound, "export_300-00017-A2.xml");
        await File.WriteAllBytesAsync(path, [1, 2, 3]);
        var clock = Substitute.For<IDateTimeProvider>();
        var folder = new FileSystemTabletFolder(
            new TabletOptions { DryRun = false, InboundFolder = inbound, ArchiveFolder = Path.Combine(_root, "archiv") },
            new WindowsShareConnector(new TabletOptions(), new FakeNetworkApi()),
            clock);

        clock.UtcNow.Returns(new DateTimeOffset(File.GetLastWriteTimeUtc(path).AddSeconds(1), TimeSpan.Zero));
        (await folder.TryReadStableAsync(TabletFolderKind.Inbound, "export_300-00017-A2.xml", CancellationToken.None)).Should().BeNull();

        clock.UtcNow.Returns(new DateTimeOffset(File.GetLastWriteTimeUtc(path).AddSeconds(10), TimeSpan.Zero));
        await using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
        {
            (await folder.TryReadStableAsync(TabletFolderKind.Inbound, "export_300-00017-A2.xml", CancellationToken.None)).Should().BeNull("XOR schreibt noch");
        }

        (await folder.TryReadStableAsync(TabletFolderKind.Inbound, "export_300-00017-A2.xml", CancellationToken.None)).Should().Equal(1, 2, 3);
        (await folder.TryReadStableAsync(TabletFolderKind.Inbound, "export_fehlt.xml", CancellationToken.None)).Should().BeNull();

        await folder.MoveAsync(TabletFolderKind.Inbound, "export_300-00017-A2.xml", TabletFolderKind.Archive, "XOR2Dispo/2026/11/export_300-00017-A2.xml", CancellationToken.None);
        File.Exists(Path.Combine(_root, "archiv", "XOR2Dispo", "2026", "11", "export_300-00017-A2.xml")).Should().BeTrue();
        File.Exists(path).Should().BeFalse();
    }

    [Fact]
    public void Nicht_eingestellter_Ordner_wird_gemeldet()
    {
        var folder = Folder(new TabletOptions());

        FluentActions.Invoking(() => folder.Root(TabletFolderKind.Error)).Should().Throw<InvalidOperationException>();
        Folder(new TabletOptions { CompareFolder = _root }).Root(TabletFolderKind.CompareInbound).Should().Be(Path.Combine(_root, "XOR2Dispo"));
    }

    private static FileSystemTabletFolder Folder(TabletOptions options)
    {
        var clock = Substitute.For<IDateTimeProvider>();
        clock.UtcNow.Returns(DateTimeOffset.UtcNow.AddMinutes(1));
        return new FileSystemTabletFolder(options, new WindowsShareConnector(options, new FakeNetworkApi()), clock);
    }

    private sealed class FakeNetworkApi : IWindowsNetworkApi
    {
        public List<string> Calls { get; } = [];

        public int Result { get; init; }

        public int AddConnection(string remoteName, string userName, string password)
        {
            Calls.Add($"add {remoteName} {userName}");
            return Result;
        }

        public int CancelConnection(string remoteName)
        {
            Calls.Add($"cancel {remoteName}");
            return 0;
        }
    }
}
#endif
