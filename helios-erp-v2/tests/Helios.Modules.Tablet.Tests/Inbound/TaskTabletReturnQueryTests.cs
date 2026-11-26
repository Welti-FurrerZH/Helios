using FluentAssertions;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Tablet.Tests.Inbound;

/// <summary>Rückmeldung und Anhänge einer Etappe (Entwurf 6.3; Reg. C-073: abgelegt für Paket X6).</summary>
public sealed class TaskTabletReturnQueryTests
{
    [Fact]
    public async Task Rueckmeldung_der_Etappe_mit_Unterzeichner_Texten_und_Anhaengen()
    {
        var host = new InboundHost();
        await host.Book((await host.ReceiveOneAsync()).Id);

        var result = await host.GetReturn(InboundHost.TaskId);

        var dto = result.Value!;
        dto.ExternalOrderId.Should().Be(InboundHost.OrderId);
        dto.SignerName.Should().Be("Kunde Muster");
        dto.WorkStart.Should().Be(new TimeOnly(7, 0));
        dto.WorkEnd.Should().Be(new TimeOnly(16, 30));
        dto.Texts.Should().ContainSingle().Which.Should().Be(new Helios.Modules.Tablet.Application.Inbound.TabletReturnTextDto(3, "Rapporttext", "Alles in Ordnung", string.Empty, null));
        dto.Attachments.Select(attachment => (attachment.Kind, attachment.FileName))
            .Should().BeEquivalentTo(new[] { (TabletAttachmentKinds.Signature, "300-00017-A2-Unterschrift.jpg"), (TabletAttachmentKinds.Document, "Bilddokumentation.pdf") });
        dto.Attachments.Should().OnlyContain(attachment => !attachment.IsFiled, "die Dokumentablage folgt mit Paket X6");
        dto.ReturnCount.Should().Be(1);
    }

    [Fact]
    public async Task Ohne_verbuchte_Rueckdatei_kommt_nichts()
    {
        var host = new InboundHost();
        await host.ReceiveOneAsync();

        var result = await host.GetReturn(InboundHost.TaskId);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeNull();
    }

    [Fact]
    public async Task Anhang_mit_Inhalt_nur_ueber_die_Etappe()
    {
        var host = new InboundHost();
        var message = await host.ReceiveOneAsync();
        var pdf = host.Attachments.Attachments.Single(attachment => attachment.Kind == TabletAttachmentKinds.Document);

        (await host.GetAttachment(pdf.Id)).Errors.Single().Should().BeOfType<NotFoundError>("noch keiner Etappe zugeordnet");

        await host.Book(message.Id);
        var result = await host.GetAttachment(pdf.Id);

        result.Value.Content.Should().Equal(InboundHost.PdfBytes);
        result.Value.MediaType.Should().Be("application/pdf");
        result.Value.TaskId.Should().Be(InboundHost.TaskId);
    }

    [Fact]
    public async Task Beide_Abfragen_verlangen_das_Recht_der_Rueckmeldung()
    {
        var host = new InboundHost();
        await host.Book((await host.ReceiveOneAsync()).Id);
        host.User = new FakeCurrentUser(TabletPermissions.Send, TabletPermissions.Admin);

        (await host.GetReturn(InboundHost.TaskId)).Errors.Single().Should().BeOfType<ForbiddenError>();
        (await host.GetAttachment(host.Attachments.Attachments[0].Id)).Errors.Single().Should().BeOfType<ForbiddenError>();
    }
}
