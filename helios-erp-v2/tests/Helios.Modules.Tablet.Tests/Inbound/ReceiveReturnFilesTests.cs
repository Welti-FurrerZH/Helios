using System.Text;
using FluentAssertions;
using Helios.Modules.Tablet.Application.Common;
using Helios.Modules.Tablet.Domain;
using Helios.Modules.Tablet.Domain.Inbound;
using Helios.Modules.Tablet.Domain.Outbound;
using Helios.Modules.Tablet.Domain.Runs;
using Helios.Modules.Tablet.Domain.Transfers;
using Helios.Modules.Tablet.Tests.Domain;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Tablet.Tests.Inbound;

/// <summary>Rückdateien einlesen (Entwurf 5.5 Schritte 1 bis 4; XR-21, XR-29, XR-30, XR-32; XF-08).</summary>
public sealed class ReceiveReturnFilesTests
{
    [Fact]
    public async Task Neue_Rueckdatei_wird_mit_Positionen_Infos_und_Anhaengen_aufgenommen_und_bleibt_bis_zur_Verbuchung_liegen()
    {
        var host = new InboundHost();
        host.Put(InboundHost.ReturnFile());

        var result = await host.Receive();

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(1);
        var message = host.Inbound.Messages.Should().ContainSingle().Subject;
        message.State.Should().Be(TabletInboundStates.Read);
        message.ExternalOrderId.Should().Be(InboundHost.OrderId);
        message.FileName.Should().Be(InboundHost.FileName);
        message.ContentHash.Should().Be(TabletOutboundFile.Sha256(InboundHost.ReturnFile()));
        message.SignerName.Should().Be("Kunde Muster");
        message.WorkStart.Should().Be(new TimeOnly(7, 0));
        message.Positions.Should().HaveCount(3);
        message.Infos.Should().HaveCount(2);

        host.Attachments.Attachments.Should().HaveCount(2);
        var signature = host.Attachments.Attachments.Single(attachment => attachment.Kind == TabletAttachmentKinds.Signature);
        signature.FileName.Should().Be("300-00017-A2-Unterschrift.jpg");
        signature.MediaType.Should().Be("image/jpeg");
        signature.TaskId.Should().BeNull("die Etappe ist beim Einlesen noch nicht gesucht");
        var pdf = host.Attachments.Attachments.Single(attachment => attachment.Kind == TabletAttachmentKinds.Document);
        pdf.FileName.Should().Be("Bilddokumentation.pdf");
        pdf.Content.Should().Equal(InboundHost.PdfBytes);
        message.Infos.Single(info => info.InfoType == 5).AttachmentId.Should().Be(pdf.Id);
        message.Infos.Single(info => info.InfoType == 5).Answer.Should().BeNull("ein Anhang steht nie in der Antwort");

        host.Folder.Contains(TabletFolderKind.Inbound, InboundHost.FileName).Should().BeTrue("XOR schreibt keine neue Datei, solange sie liegt; verschoben wird nach der Verbuchung");
        host.Events.Events.Should().BeEmpty();
        var run = host.Runs.Runs.Should().ContainSingle().Subject;
        run.Kind.Should().Be(TabletRunKinds.Inbound);
        run.Trigger.Should().Be(TabletRunTriggers.Schedule);
        run.BusinessDate.Should().Be(new DateOnly(2026, 11, 26));
        message.RunId.Should().Be(run.Id);
        host.UnitOfWork.Saves.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task Ein_Lauf_je_Tag_auch_ueber_mehrere_Schritte()
    {
        var host = new InboundHost();
        await host.ReceiveOneAsync();
        host.Advance(TimeSpan.FromMinutes(5));
        await host.Folder.DeleteAsync(TabletFolderKind.Inbound, InboundHost.FileName, CancellationToken.None);
        await host.ReceiveOneAsync(InboundHost.ReturnFile(hours: "7.25"));

        host.Runs.Runs.Should().ContainSingle();
        host.Inbound.Messages.Select(message => message.RunId).Distinct().Should().ContainSingle();
    }

    [Fact]
    public async Task XR21_Dieselbe_Datei_nochmals_ist_ein_Duplikat_mit_Ereignis_9_und_kommt_ins_Archiv()
    {
        var host = new InboundHost();
        var message = await host.ReceiveOneAsync();
        (await host.Book(message.Id)).Value.Booked.Should().BeTrue();
        host.Advance(TimeSpan.FromHours(2));

        host.Put(InboundHost.ReturnFile());
        var result = await host.Receive();

        result.Value.Should().Be(0);
        host.Inbound.Messages.Should().ContainSingle();
        host.Writer.Bookings.Should().ContainSingle("dieselbe Datei wird nie zweimal verbucht");
        host.Folder.Names(TabletFolderKind.Inbound).Should().BeEmpty();
        host.Folder.Names(TabletFolderKind.Archive).Should().HaveCount(2).And.OnlyContain(name => name.StartsWith("XOR2Dispo/2026/11/export_300-00017-A2_", StringComparison.Ordinal));
        var duplicate = host.Events.Events.Should().ContainSingle(entry => entry.Kind == TabletTransferEventKinds.Duplicate).Subject;
        duplicate.TaskId.Should().Be(InboundHost.TaskId);
        duplicate.ExternalOrderId.Should().Be(InboundHost.OrderId);
    }

    [Fact]
    public async Task Unlesbare_Datei_kommt_in_den_Fehlerordner_ohne_Rueckdatei_und_mit_Ereignis_7()
    {
        var host = new InboundHost();
        host.Put(Encoding.UTF8.GetBytes("kein XML"));

        var result = await host.Receive();

        result.Value.Should().Be(0);
        host.Inbound.Messages.Should().BeEmpty();
        host.Folder.Names(TabletFolderKind.Inbound).Should().BeEmpty();
        host.Folder.Names(TabletFolderKind.Error).Should().ContainSingle().Which.Should().StartWith("XOR2Dispo/2026/11/export_300-00017-A2_");
        var error = host.Events.Events.Should().ContainSingle().Subject;
        error.Kind.Should().Be(TabletTransferEventKinds.Error);
        error.Rule.Should().Be(TabletRules.ReturnUnreadable);
        error.ExternalOrderId.Should().Be(InboundHost.OrderId);
        host.Runs.Runs.Single().State.Should().Be(TabletRunStates.FinishedWithErrors);
    }

    [Fact]
    public async Task XML_mit_DTD_und_externer_Entitaet_wird_nicht_gelesen()
    {
        var host = new InboundHost();
        var text = "<?xml version=\"1.0\"?><!DOCTYPE EXPORT [<!ENTITY x SYSTEM \"file:///c:/windows/win.ini\">]>"
            + "<EXPORT comp_id=\"10000001\" version=\"1\"><ORDER ORDER_ID=\"300-00017-A2\" SIGNER=\"&x;\" /></EXPORT>";
        host.Put(Encoding.UTF8.GetBytes(text));

        await host.Receive();

        host.Inbound.Messages.Should().BeEmpty();
        host.Folder.Names(TabletFolderKind.Error).Should().ContainSingle();
        host.Events.Events.Single().Rule.Should().Be(TabletRules.ReturnUnreadable);
    }

    [Fact]
    public async Task XR32_Rueckdatei_einer_fremden_Firma_wird_nicht_gespeichert()
    {
        var host = new InboundHost();
        host.Put(InboundHost.ReturnFile(companyId: 10_000_002));

        await host.Receive();

        host.Inbound.Messages.Should().BeEmpty();
        host.Attachments.Attachments.Should().BeEmpty("fremde Inhalte werden nicht gespeichert");
        host.Folder.Names(TabletFolderKind.Error).Should().ContainSingle();
        host.Events.Events.Single().Rule.Should().Be(TabletRules.ReturnForeignCompany);
    }

    [Fact]
    public async Task Eine_Menge_ausserhalb_der_Spalte_macht_die_Datei_unlesbar()
    {
        var host = new InboundHost();
        host.Put(InboundHost.ReturnFile(hours: "12345678901"));

        await host.Receive();

        host.Inbound.Messages.Should().BeEmpty();
        host.Folder.Names(TabletFolderKind.Error).Should().ContainSingle();
    }

    [Fact]
    public async Task XF08_Eine_fehlerhafte_Datei_haelt_die_uebrigen_nicht_auf()
    {
        var host = new InboundHost();
        host.Put(Encoding.UTF8.GetBytes("<EXPORT"), "export_300-00001-A1.xml");
        host.Put(InboundHost.ReturnFile());

        var result = await host.Receive();

        result.Value.Should().Be(1);
        host.Inbound.Messages.Should().ContainSingle().Which.ExternalOrderId.Should().Be(InboundHost.OrderId);
        host.Folder.Names(TabletFolderKind.Error).Should().ContainSingle().Which.Should().Contain("export_300-00001-A1_");
    }

    [Fact]
    public async Task Datei_die_XOR_noch_schreibt_oder_die_juenger_als_5_Sekunden_ist_wartet()
    {
        var host = new InboundHost();
        host.Folder.Put(TabletFolderKind.Inbound, InboundHost.FileName, InboundHost.ReturnFile(), host.Folder.Now);
        host.Put(InboundHost.ReturnFile(hours: "1"), "export_300-00001-A1.xml");
        host.Folder.Lock(TabletFolderKind.Inbound, "export_300-00001-A1.xml");

        var result = await host.Receive();

        result.Value.Should().Be(0);
        host.Folder.Names(TabletFolderKind.Inbound).Should().HaveCount(2);
        host.Runs.Runs.Should().BeEmpty();
    }

    [Fact]
    public async Task Andere_Dateien_im_Ordner_werden_nicht_angefasst()
    {
        var host = new InboundHost();
        host.Put(InboundHost.ReturnFile(), "notiz.txt");
        host.Put(InboundHost.ReturnFile(), "export_300-00017-A2.xml.tmp");

        var result = await host.Receive();

        result.Value.Should().Be(0);
        host.Folder.Names(TabletFolderKind.Inbound).Should().HaveCount(2);
    }

    [Fact]
    public async Task Probelauf_beruehrt_XOR2Dispo_nicht()
    {
        var host = new InboundHost { Options = new InboundHost().Options with { DryRun = true } };
        host.Put(InboundHost.ReturnFile());
        host.Folder.FailNext = new InvalidOperationException("Der Ordner darf im Probelauf nicht gelesen werden.");

        var result = await host.Receive();

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(0);
        host.Inbound.Messages.Should().BeEmpty();
        host.Folder.FailNext.Should().NotBeNull("der Ordner wurde nicht berührt");
    }

    [Fact]
    public async Task Ausgeschaltet_scheitert_mit_dem_Regelnamen()
    {
        var host = new InboundHost { Options = new InboundHost().Options with { InboundEnabled = false } };

        var result = await host.Receive();

        result.IsFailed.Should().BeTrue();
        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(TabletRules.TransferDisabled);
    }

    [Fact]
    public async Task Ohne_Recht_der_Schnittstelle_verboten()
    {
        var host = new InboundHost { User = new FakeCurrentUser(TabletPermissions.View) };

        var result = await host.Receive();

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public void Gleiche_Bytes_derselben_Art_ergeben_einen_Anhang_mit_mehreren_Infos()
    {
        var pdf = Convert.ToBase64String(InboundHost.PdfBytes);
        var bytes = TabletSamples.ReturnFile(
            $"<ORDER ORDER_ID=\"{InboundHost.OrderId}\" SIGNER=\"\" />"
            + $"<INFO ORDER_ID=\"{InboundHost.OrderId}\" INFOTYPE_ID=\"5\" DESCRIPTION1=\"Rapport\" DESCRIPTION2=\"{pdf}\" />"
            + $"<INFO ORDER_ID=\"{InboundHost.OrderId}\" INFOTYPE_ID=\"5\" DESCRIPTION1=\"..\\..\\boese.pdf\" DESCRIPTION2=\"{pdf}\" />");
        var content = Helios.Modules.Tablet.Domain.Format.ExportXmlReader.Read(bytes).Value;

        var attachments = Helios.Modules.Tablet.Application.Inbound.ReceiveReturnFilesHandler.CollectAttachments(content);

        var attachment = attachments.Should().ContainSingle().Subject;
        attachment.InfoSequences.Should().Equal(1, 2);
        attachment.FileName.Should().Be("300-00017-A2-Anhang.pdf", "ohne Endung im Namen gilt der Name aus der Kennung und dem Inhalt (XF-18)");
    }
}
