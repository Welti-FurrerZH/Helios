using FluentAssertions;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Inbound;
using Helios.Modules.Tablet.Domain.Returns;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Tablet.Tests.Inbound;

/// <summary>Vergleich V4 (Entwurf 7.3): rechnen und mit dem übernommenen Bestand vergleichen, nichts verbuchen.</summary>
public sealed class CompareInboundFilesTests
{
    private static readonly Guid _truckRow = Guid.Parse("00000000-0000-0000-0000-000000000072");
    private static readonly Guid _manualRow = Guid.Parse("00000000-0000-0000-0000-000000000073");

    [Fact]
    public async Task V4_vergleicht_Stunden_Kilometer_Pause_und_Liefermengen_ohne_zu_verbuchen()
    {
        var host = Prepared();
        host.RowSource.IsAvailable = true;
        host.RowSource.Rows.Add(new TabletReportRowValues(InboundHost.LeaderRow, InboundHost.LeaderAssignment, TabletResourceKinds.Employee, InboundHost.Leader, new DateOnly(2026, 11, 26), 8.5m, 0m, 0.75m, TabletReportOrigins.Import, true));
        host.RowSource.Rows.Add(new TabletReportRowValues(_truckRow, InboundHost.TruckAssignment, TabletResourceKinds.Vehicle, InboundHost.Truck, new DateOnly(2026, 11, 26), 0m, 120m, 0m, TabletReportOrigins.Import, true));
        host.RowSource.Rows.Add(new TabletReportRowValues(_manualRow, null, TabletResourceKinds.Employee, Guid.NewGuid(), new DateOnly(2026, 11, 26), 2m, 0m, 0m, TabletReportOrigins.Screen, false));

        var result = await host.Compare();

        result.IsSuccess.Should().BeTrue();
        var report = result.Value;
        report.Files.Should().Be(1);
        report.Compared.Should().Be(1);
        report.RowValuesCompared.Should().BeTrue();
        Count(report, InboundCompareTerms.Row, InboundCompareTerms.Equal).Should().Be(2);
        Count(report, InboundCompareTerms.Hours, InboundCompareTerms.Equal).Should().Be(1);
        Count(report, InboundCompareTerms.Kilometres, InboundCompareTerms.Equal).Should().Be(1);
        Count(report, InboundCompareTerms.Break, InboundCompareTerms.Different).Should().Be(1);
        Count(report, InboundCompareTerms.Delivered, InboundCompareTerms.Equal).Should().Be(1);
        Count(report, InboundCompareTerms.Row, InboundCompareTerms.Extra).Should().Be(0, "von Hand erfasste Zeilen zählen nicht");
        var difference = report.Differences.Should().ContainSingle().Subject;
        difference.Field.Should().Be(InboundCompareTerms.Break);
        difference.Expected.Should().Be("0.5");
        difference.Actual.Should().Be("0.75");

        host.Writer.Bookings.Should().BeEmpty("verbucht wird nichts");
        host.Inbound.Messages.Should().BeEmpty();
        host.Attachments.Attachments.Should().BeEmpty();
        host.Folder.Contains(TabletFolderKind.CompareInbound, InboundHost.FileName).Should().BeTrue("der Vergleichsordner bleibt, wie er ist");
        var run = host.Runs.Runs.Should().ContainSingle().Subject;
        run.Kind.Should().Be(TabletRunKinds.Compare);
        run.State.Should().Be(TabletRunStates.Finished);
        run.Remarks.Should().Contain("1 Abweichungen").And.NotContain("0.75", "die Bemerkung trägt keine Werte");
    }

    [Fact]
    public async Task V4_ohne_Werte_des_Auftrags_vergleicht_Zeilen_und_meldet_fehlende()
    {
        var host = Prepared();
        host.Orders.Tasks[(InboundHost.OrderNumber, InboundHost.TaskNumber)] = InboundHost.TaskState(
            new TabletStateReportRow(InboundHost.LeaderRow, InboundHost.LeaderAssignment, TabletResourceKinds.Employee, InboundHost.Leader, TabletReportOrigins.Import, true));

        var report = (await host.Compare()).Value;

        report.RowValuesCompared.Should().BeFalse();
        Count(report, InboundCompareTerms.Row, InboundCompareTerms.Equal).Should().Be(1);
        Count(report, InboundCompareTerms.Row, InboundCompareTerms.Missing).Should().Be(1, "der Lastwagen hat im Bestand keine Zeile");
        Count(report, InboundCompareTerms.Delivered, InboundCompareTerms.Different).Should().Be(1, "die übernommene Liefermenge ist 0");
    }

    [Fact]
    public async Task V4_zaehlt_unlesbare_fremde_und_Dateien_ohne_Etappe()
    {
        var host = new InboundHost();
        host.Folder.Put(TabletFolderKind.CompareInbound, "export_300-00001-A1.xml", "kaputt"u8.ToArray(), host.Folder.Now.AddDays(-1));
        host.Folder.Put(TabletFolderKind.CompareInbound, "export_300-00002-A1.xml", InboundHost.ReturnFile(companyId: 42), host.Folder.Now.AddDays(-1));
        host.Folder.Put(TabletFolderKind.CompareInbound, InboundHost.FileName, InboundHost.ReturnFile(), host.Folder.Now.AddDays(-1));
        host.Orders.Tasks.Clear();

        var report = (await host.Compare()).Value;

        report.Files.Should().Be(3);
        report.Unreadable.Should().Be(1);
        report.ForeignCompany.Should().Be(1);
        report.UnknownTask.Should().Be(1);
        report.Compared.Should().Be(0);
    }

    [Fact]
    public async Task V4_braucht_das_Recht_Einfuehrung()
    {
        var host = Prepared();
        host.User = new FakeCurrentUser(TabletPermissions.Send, TabletPermissions.View);

        var result = await host.Compare();

        result.Errors.Single().Should().BeOfType<ForbiddenError>();
        host.Runs.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task V4_laeuft_im_Probelauf_ohne_Richtung_Eingang()
    {
        var host = Prepared();
        host.Options = host.Options with { DryRun = true, InboundEnabled = false };

        var result = await host.Compare();

        result.IsSuccess.Should().BeTrue();
        result.Value.Compared.Should().Be(1);
    }

    private static InboundHost Prepared()
    {
        var host = new InboundHost();
        host.Orders.Tasks[(InboundHost.OrderNumber, InboundHost.TaskNumber)] = InboundHost.TaskState() with
        {
            Positions = [new TabletStatePosition(InboundHost.BoxPosition, InboundHost.Box, 10m)],
        };
        host.Folder.Put(TabletFolderKind.CompareInbound, InboundHost.FileName, InboundHost.ReturnFile(), host.Folder.Now.AddDays(-1));
        return host;
    }

    private static int Count(InboundCompareReportDto report, string field, string finding) =>
        report.Counts.SingleOrDefault(count => count.Field == field && count.Finding == finding)?.Count ?? 0;
}
