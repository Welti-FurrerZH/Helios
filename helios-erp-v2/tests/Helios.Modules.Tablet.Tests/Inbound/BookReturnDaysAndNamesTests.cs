using FluentAssertions;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Application.Inbound;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Returns;
using Helios.Modules.Tablet.Tests.Domain;

namespace Helios.Modules.Tablet.Tests.Inbound;

/// <summary>
/// Verbuchung über den ganzen Eingang: Tage einer mehrtägigen Etappe (Schlussprüfung Welle 8, Befund 4;
/// RF-36 wie der Auftrag) und Name eines gelieferten Dokuments nach XR-30 (Befund 12).
/// </summary>
public sealed class BookReturnDaysAndNamesTests
{
    private static readonly Guid TuesdayAssignment = Guid.Parse("00000000-0000-0000-0000-0000000000b2");
    private static readonly DateOnly Monday = new(2026, 11, 26);
    private static readonly DateOnly Tuesday = new(2026, 11, 27);

    [Fact]
    public async Task Befund4_Zwei_Tage_derselben_Person_ergeben_zwei_Ist_Zeilen_mit_den_Stunden_beider_Tage()
    {
        var host = TwoDayHost();
        var message = await host.ReceiveOneAsync(TabletSamples.ReturnFile($"""
            <ORDER ORDER_ID="{InboundHost.OrderId}" SIGNER="Kunde Muster" FREE1="07:00:00" FREE2="16:30:00" />
            <POSITION ORDER_ID="{InboundHost.OrderId}" POSTYPE_ID="2" POS_ID="1" ITEM_ID="XS-7777001" DESCRIPTION2="123456" QUANTITY_REAL="8.5" QUANTITY_GET="0.5" FREE1="07:00:00" FREE2="16:30:00" />
            <POSITION ORDER_ID="{InboundHost.OrderId}" POSTYPE_ID="2" POS_ID="2" ITEM_ID="XS-7777002" DESCRIPTION2="123456" QUANTITY_REAL="6" QUANTITY_GET="0.25" FREE1="08:00:00" FREE2="14:15:00" />
            """));

        var result = await host.Book(message.Id);

        result.IsSuccess.Should().BeTrue();
        result.Value.Booked.Should().BeTrue();
        host.Writer.Bookings.Should().ContainSingle().Which.Resources
            .Select(row => (row.AssignmentId, row.DateFrom, row.Hours, row.BreakHours))
            .Should().Equal(
                ((Guid?)InboundHost.LeaderAssignment, Monday, (decimal?)8.5m, (decimal?)0.5m),
                ((Guid?)TuesdayAssignment, Tuesday, (decimal?)6m, (decimal?)0.25m));
        message.Positions.Should().OnlyContain(position => position.State == TabletInboundPositionStates.Booked);
        result.Value.Warnings.Should().NotContain(TabletRules.ReturnDuplicateResource, "die Stunden vom Dienstag gehen nicht verloren");
    }

    [Fact]
    public async Task Befund4_Dieselbe_Zuteilung_zweimal_wird_zusammengezaehlt_wie_im_Auftrag()
    {
        var host = TwoDayHost();
        var message = await host.ReceiveOneAsync(TabletSamples.ReturnFile($"""
            <ORDER ORDER_ID="{InboundHost.OrderId}" SIGNER="Kunde Muster" FREE1="07:00:00" FREE2="16:30:00" />
            <POSITION ORDER_ID="{InboundHost.OrderId}" POSTYPE_ID="2" POS_ID="1" ITEM_ID="XS-7777001" DESCRIPTION2="123456" QUANTITY_REAL="4" QUANTITY_GET="0.25" FREE1="07:00:00" FREE2="11:15:00" />
            <POSITION ORDER_ID="{InboundHost.OrderId}" POSTYPE_ID="2" POS_ID="1" ITEM_ID="XS-7777001" DESCRIPTION2="123456" QUANTITY_REAL="3.5" QUANTITY_GET="0.25" FREE1="12:00:00" FREE2="15:45:00" />
            """));

        var result = await host.Book(message.Id);

        var row = host.Writer.Bookings.Should().ContainSingle().Which.Resources.Should().ContainSingle().Subject;
        row.AssignmentId.Should().Be(InboundHost.LeaderAssignment);
        row.DateFrom.Should().Be(Monday);
        row.Hours.Should().Be(7.5m);
        row.BreakHours.Should().Be(0.5m);
        row.TimeFrom.Should().Be(new TimeOnly(7, 0));
        row.TimeTo.Should().Be(new TimeOnly(15, 45));
        result.Value.Warnings.Should().Contain(TabletReturnRules.ResourceMerged);
        message.Positions.Should().OnlyContain(position => position.State == TabletInboundPositionStates.Booked, "zusammengezählt ist nicht übersprungen");
    }

    [Fact]
    public async Task Befund12_Dokument_ohne_Endung_erhaelt_beim_Verbuchen_den_Namen_mit_Kunde_und_Datum()
    {
        var host = new InboundHost();
        byte[] photo = [.. "%PDF-1.7 "u8.ToArray(), .. Enumerable.Repeat((byte)7, 80)];
        var message = await host.ReceiveOneAsync(InboundHost.ReturnFile(
            $"""<INFO ORDER_ID="{InboundHost.OrderId}" INFOTYPE_ID="5" DESCRIPTION1="Foto vom Lager" DESCRIPTION2="{Convert.ToBase64String(photo)}" />"""));
        host.Attachments.Attachments.Select(attachment => attachment.FileName)
            .Should().Contain("300-00017-A2-Anhang.pdf", "beim Einlesen ist die Etappe noch nicht bekannt");

        var result = await host.Book(message.Id);

        result.Value.Booked.Should().BeTrue();
        host.Attachments.Attachments
            .Where(attachment => attachment.Kind == TabletAttachmentKinds.Document)
            .Select(attachment => attachment.FileName)
            .Should().BeEquivalentTo(["Bilddokumentation.pdf", "Muster AG_26.11.2026_300-00017-A2-Anhang.pdf"], "XR-30: ohne Endung «<Kunde>_<Datum>_<ORDER_ID>-Anhang»");
        host.Attachments.Attachments.Single(attachment => attachment.Kind == TabletAttachmentKinds.Signature)
            .FileName.Should().Be("300-00017-A2-Unterschrift.jpg", "Unterschriften behalten ihren Namen");
        host.AttachmentNames.Calls.Should().ContainSingle("nur das Dokument mit dem vorläufigen Namen wird umbenannt");
        var shown = await host.GetReturn(InboundHost.TaskId);
        shown.Value!.Attachments.Select(attachment => attachment.FileName).Should().Contain("Muster AG_26.11.2026_300-00017-A2-Anhang.pdf");
    }

    [Theory]
    [InlineData(TabletAttachmentKinds.Document, "300-00017-A2-Anhang.pdf", "Muster AG_26.11.2026_300-00017-A2-Anhang.pdf")]
    [InlineData(TabletAttachmentKinds.Document, "300-00017-A2-Anhang.bin", "Muster AG_26.11.2026_300-00017-A2-Anhang.bin")]
    [InlineData(TabletAttachmentKinds.Document, "Muster AG_26.11.2026_300-00017-A2-Anhang.pdf", null)]
    [InlineData(TabletAttachmentKinds.Document, "Bilddokumentation.pdf", null)]
    [InlineData(TabletAttachmentKinds.Signature, "300-00017-A2-Unterschrift.jpg", null)]
    public void Befund12_Nur_der_vorlaeufige_Name_eines_Dokuments_wird_ersetzt(int kind, string current, string? expected)
    {
        var summary = new TabletAttachmentSummary(Guid.NewGuid(), Guid.NewGuid(), null, kind, current, "application/pdf", "ab", 10, null);

        TabletReturnBooker.DocumentName(summary, InboundHost.TaskState(), InboundHost.OrderId).Should().Be(expected);
    }

    /// <summary>Etappe über zwei Tage: Teamleiter am Montag (alter Schlüssel 7777001) und am Dienstag (7777002).</summary>
    private static InboundHost TwoDayHost()
    {
        var host = new InboundHost();
        host.Orders.Tasks[(InboundHost.OrderNumber, InboundHost.TaskNumber)] = InboundHost.TaskState() with
        {
            DateTo = Tuesday,
            Assignments =
            [
                new TabletStateAssignment(InboundHost.LeaderAssignment, 7_777_001, TabletResourceKinds.Employee, InboundHost.Leader, InboundHost.Function, Monday, Monday),
                new TabletStateAssignment(TuesdayAssignment, 7_777_002, TabletResourceKinds.Employee, InboundHost.Leader, InboundHost.Function, Tuesday, Tuesday),
            ],
        };
        return host;
    }
}
