using FluentAssertions;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Outbound;
using Helios.Modules.Tablet.Tests.Outbound.Fakes;
using Helios.Modules.Tablet.Tests.XorContract;

namespace Helios.Modules.Tablet.Tests.Outbound;

/// <summary>
/// Prüfstein V5 für den ganzen Ausgang (7.3): Was Helios in den Ordner schreibt, liest der Nachbau der
/// Leseregeln des XOR-Abgleichs ohne Abbruch und ohne verlorene Zuordnung.
/// </summary>
public sealed class OutboundXorContractTests
{
    [Fact]
    public async Task Listen_und_Auftrag_aus_dem_Ausgang_liest_XOR_ohne_Problem()
    {
        var host = new OutboundTestHost();
        host.Orders.Put(OutboundSamples.Task());
        foreach (var kind in RunNightlyTransferHandler.ListOrder)
        {
            await host.SendMasterData().Handle(new SendMasterData(kind), CancellationToken.None);
        }

        await host.TransferTaskNow().Handle(new TransferTaskNow(OutboundSamples.TaskId), CancellationToken.None);
        var reader = new XorSyncReader();
        foreach (var name in host.OutboundNames.OrderBy(name => name, StringComparer.Ordinal))
        {
            reader.Read(host.Folder.Get(TabletFolderKind.Outbound, name)!);
        }

        host.OutboundNames.Should().NotContain(name => name.StartsWith("Import_", StringComparison.Ordinal), "der Auftrag wartet auf die Abholung der Listen");
        host.XorPicksUpAll();
        host.Advance(TimeSpan.FromMinutes(1));
        await host.Queue().Handle(new ProcessOutboundQueue(), CancellationToken.None);
        var order = host.OutboundNames.Single();
        reader.Read(host.Folder.Get(TabletFolderKind.Outbound, order)!).Should().Be("ORDER");

        reader.FileFailures.Should().BeEmpty();
        reader.Problems.Should().BeEmpty();
        var xorOrder = reader.Orders.Single();
        xorOrder.OrderId.Should().Be(OutboundSamples.OrderId);
        xorOrder.EmployeeNumber.Should().Be("0000123456");
        xorOrder.PartialOrderTime.Should().Be(new TimeSpan(8, 0, 0));
        xorOrder.Vehicles.Should().Equal("V.17", "V.99P", "V.4A");
        xorOrder.AdditionalEmployees.Should().HaveCount(2);
        xorOrder.LeaderHours.Should().Be(9.5);
        xorOrder.Materials.Should().HaveCount(2);
    }
}
