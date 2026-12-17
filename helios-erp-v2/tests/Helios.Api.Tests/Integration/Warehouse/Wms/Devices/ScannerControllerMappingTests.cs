using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Api.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Api.Wms.Devices.Setup;
using Helios.Modules.Warehouse.Application.Wms.Devices.Drafts;
using Helios.Modules.Warehouse.Application.Wms.Devices.Setup;
using Helios.Modules.Warehouse.Domain.Wms.Devices;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Devices;

/// <summary>
/// Abbildung der Körper und Abfragewerte der Handscanner-Routen auf die Befehle (Nachzug W6b): das gewählte Quellfach
/// (Fachwahl am Gerät, FW) und die Versionsmarke der Barcode-Regeln (BRV). Der Sender ist ein Ersatz, der den Befehl abfängt.
/// </summary>
public sealed class ScannerControllerMappingTests
{
    private static readonly Guid DraftId = Guid.Parse("5c5c0000-0000-4000-8000-0000000000b1");
    private static readonly Guid RuleId = Guid.Parse("5c5c0000-0000-4000-8000-0000000000b2");
    private static readonly Guid SourceId = Guid.Parse("5c5c0000-0000-4000-8000-0000000000b3");

    private readonly ISender _sender = Substitute.For<ISender>();

    [Fact]
    public async Task Scan_gibt_das_gewaehlte_Quellfach_an_den_Befehl()
    {
        SubmitScan? sent = null;
        _sender.Send(Arg.Do<SubmitScan>(command => sent = command), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<ScanResultDto>(new NotFoundError("Ersatz")));

        await Drafts().Scan(DraftId, new SubmitScanRequest(Guid.NewGuid(), "4711", null, 2m, ScanConfirmation.None, SourceId), CancellationToken.None);

        sent.Should().NotBeNull();
        (sent!.DraftId, sent.SourceLocationId, sent.Quantity).Should().Be((DraftId, (Guid?)SourceId, (decimal?)2m));
    }

    [Fact]
    public async Task Scan_ohne_Quellfach_laesst_es_leer()
    {
        SubmitScan? sent = null;
        _sender.Send(Arg.Do<SubmitScan>(command => sent = command), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<ScanResultDto>(new NotFoundError("Ersatz")));

        await Drafts().Scan(DraftId, new SubmitScanRequest(Guid.NewGuid(), "4711", null, null, ScanConfirmation.None), CancellationToken.None);

        sent!.SourceLocationId.Should().BeNull();
    }

    [Theory]
    [InlineData(7u, 7u)]
    [InlineData(null, ScannerSetupLimits.NoVersion)]
    public async Task Aendern_nimmt_die_Versionsmarke_aus_dem_Koerper(uint? version, uint expected)
    {
        SaveBarcodeRule? sent = null;
        _sender.Send(Arg.Do<SaveBarcodeRule>(command => sent = command), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<Guid>(new NotFoundError("Ersatz")));

        await Setup().UpdateRule(RuleId, Rule(version), CancellationToken.None);

        (sent!.Id, sent.ExpectedVersion).Should().Be(((Guid?)RuleId, expected));
    }

    [Fact]
    public async Task Anlegen_kennt_keine_Versionsmarke()
    {
        SaveBarcodeRule? sent = null;
        _sender.Send(Arg.Do<SaveBarcodeRule>(command => sent = command), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<Guid>(new NotFoundError("Ersatz")));

        await Setup().CreateRule(Rule(7), CancellationToken.None);

        (sent!.Id, sent.ExpectedVersion).Should().Be(((Guid?)null, ScannerSetupLimits.NoVersion));
    }

    [Theory]
    [InlineData(7u, 7u)]
    [InlineData(null, ScannerSetupLimits.NoVersion)]
    public async Task Loeschen_nimmt_die_Versionsmarke_aus_der_Abfrage(uint? version, uint expected)
    {
        DeleteBarcodeRule? sent = null;
        _sender.Send(Arg.Do<DeleteBarcodeRule>(command => sent = command), Arg.Any<CancellationToken>())
            .Returns(Result.Fail(new NotFoundError("Ersatz")));

        await Setup().DeleteRule(RuleId, version, CancellationToken.None);

        sent.Should().Be(new DeleteBarcodeRule(RuleId, expected));
    }

    private static BarcodeRuleRequest Rule(uint? version) =>
        new(null, 10, BarcodeMatchKind.Contains, "ima", BarcodeTransform.None, true, null, version);

    private ScannerDraftsController Drafts() =>
        new(_sender) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };

    private ScannerSetupController Setup() =>
        new(_sender) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
}
