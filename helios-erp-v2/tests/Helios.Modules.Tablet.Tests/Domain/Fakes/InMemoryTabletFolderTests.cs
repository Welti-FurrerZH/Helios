using FluentAssertions;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Tests.Fakes;

namespace Helios.Modules.Tablet.Tests.Domain.Fakes;

/// <summary>Der Ordner im Arbeitsspeicher verhält sich wie der echte (für X3 und X4).</summary>
public sealed class InMemoryTabletFolderTests
{
    [Fact]
    public async Task Schreibt_ueberschreibt_nie_liest_erst_ruhende_Dateien_und_verschiebt()
    {
        var folder = new InMemoryTabletFolder();

        await folder.WriteAtomicAsync(TabletFolderKind.DryRun, "Import_1_5.xml", new byte[] { 1 }, CancellationToken.None);
        await FluentActions.Awaiting(() => folder.WriteAtomicAsync(TabletFolderKind.DryRun, "import_1_5.xml", new byte[] { 2 }, CancellationToken.None))
            .Should().ThrowAsync<IOException>();

        folder.Put(TabletFolderKind.Inbound, "export_300-00017-A2.xml", [7]);
        (await folder.TryReadStableAsync(TabletFolderKind.Inbound, "export_300-00017-A2.xml", CancellationToken.None)).Should().BeNull();
        folder.Now = folder.Now.AddSeconds(10);
        folder.Lock(TabletFolderKind.Inbound, "export_300-00017-A2.xml");
        (await folder.TryReadStableAsync(TabletFolderKind.Inbound, "export_300-00017-A2.xml", CancellationToken.None)).Should().BeNull();
        folder.Unlock(TabletFolderKind.Inbound, "export_300-00017-A2.xml");
        (await folder.TryReadStableAsync(TabletFolderKind.Inbound, "export_300-00017-A2.xml", CancellationToken.None)).Should().Equal(7);

        await folder.MoveAsync(TabletFolderKind.Inbound, "export_300-00017-A2.xml", TabletFolderKind.Archive, "XOR2Dispo\\2026\\11\\export_300-00017-A2.xml", CancellationToken.None);
        folder.Names(TabletFolderKind.Inbound).Should().BeEmpty();
        folder.Contains(TabletFolderKind.Archive, "XOR2Dispo/2026/11/export_300-00017-A2.xml").Should().BeTrue();
        (await folder.ListAsync(TabletFolderKind.Archive, CancellationToken.None)).Should().BeEmpty("nur die oberste Ebene zählt");

        folder.FailNext = new IOException("Netz weg");
        await FluentActions.Awaiting(() => folder.ListAsync(TabletFolderKind.DryRun, CancellationToken.None)).Should().ThrowAsync<IOException>();
        (await folder.ListAsync(TabletFolderKind.DryRun, CancellationToken.None)).Should().ContainSingle();
    }
}
