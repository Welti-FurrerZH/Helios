using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Clients;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Printing;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Modules.Warehouse.Tests.Printing;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using NSubstitute;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Printing;

/// <summary>Lieferschein WMS (WR-M47, WR-M56, WR-M57, WR-M99) und Bestätigungs-PDF für Teil 4 mit Doppeln. Werte erfunden.</summary>
public sealed class WmsDeliveryNoteHandlerTests
{
    private readonly FakePaperSource _papers = new();
    private readonly FakeNoteData _notes = new();
    private readonly PrintLayouts _layouts = new() { Layout = WmsPrintSamples.Layout() };
    private readonly RecordingRenderer _renderer = new();
    private readonly IWmsTaskDocumentStore _documents = Substitute.For<IWmsTaskDocumentStore>();
    private readonly IWmsDocumentArchive _archive = Substitute.For<IWmsDocumentArchive>();
    private readonly IWmsOrderReader _reader = Substitute.For<IWmsOrderReader>();
    private readonly IWmsClientDirectory _clients = Substitute.For<IWmsClientDirectory>();

    public WmsDeliveryNoteHandlerTests()
    {
        _reader.GetTaskPartsAsync(default!, default).ReturnsForAnyArgs([Part(WmsPrintSamples.OrderId, WmsPrintSamples.ClientId)]);
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlySet<Guid>?)new HashSet<Guid> { WmsPrintSamples.ClientId });
    }

    [Fact]
    public async Task Ohne_Recht_der_Maske_Auftrag_403()
    {
        var result = await Handler(WmsPrintSamples.User("warehouse.wms.items.view")).Handle(new PrintWmsDeliveryNote(WmsPrintSamples.OrderId, WmsPrintSamples.TaskId, true), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _renderer.Documents.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Auftrag_meldet_der_Druck_den_fehlenden_Port()
    {
        _papers.IsAvailable = false;

        var result = await Handler().Handle(new PrintWmsDeliveryNote(WmsPrintSamples.OrderId, WmsPrintSamples.TaskId, true), CancellationToken.None);

        Rule(result.Errors).Should().Be("integration.wms_task_paper_source.unavailable");
    }

    [Fact]
    public async Task Etappe_ohne_Lagerauftrag_oder_eines_anderen_Auftrags_task_not_wms()
    {
        _notes.Answer = Result.Fail<WmsDeliveryNoteData>(new NotFoundError("Etappe", WmsPrintSamples.TaskId));
        var missing = await Handler().Handle(new PrintWmsDeliveryNote(WmsPrintSamples.OrderId, WmsPrintSamples.TaskId, true), CancellationToken.None);
        _notes.Answer = Result.Ok(WmsPrintSamples.Data(orderId: Guid.NewGuid()));
        var foreign = await Handler().Handle(new PrintWmsDeliveryNote(WmsPrintSamples.OrderId, WmsPrintSamples.TaskId, true), CancellationToken.None);

        Rule(missing.Errors).Should().Be(WmsPrintRuleNames.TaskNotWms);
        Rule(foreign.Errors).Should().Be(WmsPrintRuleNames.TaskNotWms);
        await _documents.DidNotReceiveWithAnyArgs().StoreAsync(default, default, default, default!, default!, default!, default);
    }

    [Fact]
    public async Task Ablage_ohne_Dokumentablage_in_der_Ersatz_Ablage_mit_Hinweis_Layout_des_Lagerkunden()
    {
        var documentId = Guid.NewGuid();
        _archive.IsAvailable.Returns(false);
        _documents.StoreAsync(default, default, default, default!, default!, default!, default).ReturnsForAnyArgs(Result.Ok(documentId));

        var result = await Handler().Handle(new PrintWmsDeliveryNote(WmsPrintSamples.OrderId, WmsPrintSamples.TaskId, true), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Stored.Should().BeTrue();
        result.Value.DocumentId.Should().Be(documentId);
        result.Value.Pdf.FileName.Should().Be("Lieferschein-300-00001-M1.pdf");
        result.Value.Pdf.Warnings.Should().Equal(PrintWmsDeliveryNoteHandler.FallbackStoreWarning);
        await _documents.Received(1).StoreAsync(
            WmsPrintSamples.OrderId,
            WmsPrintSamples.TaskId,
            WmsTaskDocumentKind.DeliveryNote,
            "Lieferschein-300-00001-M1.pdf",
            "application/pdf",
            Arg.Any<byte[]>(),
            Arg.Any<CancellationToken>());
        _layouts.Requests.Should().Equal(WmsPrintSamples.ClientDepartmentId);
        _notes.Languages.Should().Equal("de");
        _renderer.Documents.Single().Blocks[0].Should().Be(new PrintHeading("Rüstschein", 1));
    }

    [Fact]
    public async Task Lagerkunde_ausserhalb_des_Sichtbereichs_nicht_gefunden_weder_gesetzt_noch_abgelegt()
    {
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlySet<Guid>?)new HashSet<Guid> { Guid.NewGuid() });

        var result = await Handler().Handle(new PrintWmsDeliveryNote(WmsPrintSamples.OrderId, WmsPrintSamples.TaskId, true), CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _renderer.Documents.Should().BeEmpty();
        _notes.Languages.Should().BeEmpty("vor dem Lesen der Texte des Lagerkunden geprüft");
        await _documents.DidNotReceiveWithAnyArgs().StoreAsync(default, default, default, default!, default!, default!, default);
        await _reader.Received(1).GetTaskPartsAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Count == 1 && ids.Contains(WmsPrintSamples.TaskId)), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ohne_WMS_Teil_oder_WMS_Teil_eines_anderen_Auftrags_task_not_wms_ohne_Satz()
    {
        _reader.GetTaskPartsAsync(default!, default).ReturnsForAnyArgs([]);
        var missing = await Handler().Handle(new PrintWmsDeliveryNote(WmsPrintSamples.OrderId, WmsPrintSamples.TaskId, false), CancellationToken.None);
        _reader.GetTaskPartsAsync(default!, default).ReturnsForAnyArgs([Part(Guid.NewGuid(), WmsPrintSamples.ClientId)]);
        var foreign = await Handler().Handle(new PrintWmsDeliveryNote(WmsPrintSamples.OrderId, WmsPrintSamples.TaskId, false), CancellationToken.None);

        Rule(missing.Errors).Should().Be(WmsPrintRuleNames.TaskNotWms);
        Rule(foreign.Errors).Should().Be(WmsPrintRuleNames.TaskNotWms);
        _renderer.Documents.Should().BeEmpty();
    }

    [Fact]
    public async Task Alle_Lagerkunden_sichtbar_ohne_Einschraenkung_gedruckt()
    {
        _clients.GetVisibleClientIdsAsync(Arg.Any<CancellationToken>()).Returns((IReadOnlySet<Guid>?)null);

        var result = await Handler().Handle(new PrintWmsDeliveryNote(WmsPrintSamples.OrderId, WmsPrintSamples.TaskId, false), CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Scheitert_die_Ablage_kommt_das_PDF_mit_Grund_ohne_Ablage_kein_Aufruf()
    {
        _archive.IsAvailable.Returns(true);
        _documents.StoreAsync(default, default, default, default!, default!, default!, default)
            .ReturnsForAnyArgs(Result.Fail<Guid>(new BusinessRuleError("Ablage voll")));

        var failed = await Handler().Handle(new PrintWmsDeliveryNote(WmsPrintSamples.OrderId, WmsPrintSamples.TaskId, true), CancellationToken.None);
        var notWanted = await Handler().Handle(new PrintWmsDeliveryNote(WmsPrintSamples.OrderId, WmsPrintSamples.TaskId, false), CancellationToken.None);

        failed.Value.Stored.Should().BeFalse();
        failed.Value.NotStoredReason.Should().Be("Ablage voll");
        failed.Value.Pdf.Warnings.Should().ContainSingle().Which.Should().Contain("Ablage voll");
        notWanted.Value.Stored.Should().BeFalse();
        notWanted.Value.NotStoredReason.Should().BeNull();
        notWanted.Value.Pdf.Warnings.Should().BeEmpty();
        await _documents.ReceivedWithAnyArgs(1).StoreAsync(default, default, default, default!, default!, default!, default);
    }

    [Fact]
    public async Task Druck_lehnt_ab_not_printable()
    {
        _renderer.FailsWhen = _ => true;

        var result = await Handler().Handle(new PrintWmsDeliveryNote(WmsPrintSamples.OrderId, WmsPrintSamples.TaskId, false), CancellationToken.None);

        Rule(result.Errors).Should().Be(WmsPrintRuleNames.NotPrintable);
    }

    [Theory]
    [InlineData(WmsConfirmationKind.Order, "Auftragsbestätigung", "Muster Transporte AG Auftragsbestaetigung_18.12.2026_300-00001-A1.pdf")]
    [InlineData(WmsConfirmationKind.Reservation, "Reservationsbestätigung", "Muster Transporte AG Reservationsbestaetigung_18.12.2026_300-00001-A1.pdf")]
    [InlineData(WmsConfirmationKind.Change, "Änderungsbestätigung", "Muster Transporte AG Aenderungsbestaetigung_18.12.2026_300-00001-A1.pdf")]
    public async Task Bestaetigung_fuer_das_Portal_je_Art_in_der_Sprache_des_Kontos(WmsConfirmationKind kind, string title, string fileName)
    {
        var document = new WmsOrderConfirmationDocument(Printer(), new FixedClock());

        var result = await document.RenderAsync(WmsPrintSamples.OrderId, WmsPrintSamples.TaskId, kind, "FR", CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be(fileName);
        result.Value.Content.Should().NotBeEmpty();
        _renderer.Documents.Single().Blocks[0].Should().Be(new PrintHeading(title, 1));
        _notes.Languages.Should().Equal("fr");
        await _documents.DidNotReceiveWithAnyArgs().StoreAsync(default, default, default, default!, default!, default!, default);
    }

    [Fact]
    public async Task Bestaetigung_traegt_das_Etappendatum_im_Dateinamen_ohne_Datum_den_Drucktag()
    {
        var document = new WmsOrderConfirmationDocument(Printer(), new FixedClock());
        _papers.Answer = Result.Ok(WmsPrintSamples.Facts(from: new DateOnly(2027, 1, 5)));
        var dated = await document.RenderAsync(WmsPrintSamples.OrderId, WmsPrintSamples.TaskId, WmsConfirmationKind.Order, "de", CancellationToken.None);
        _papers.Answer = Result.Ok(WmsPrintSamples.Facts() with { DateFrom = null });
        var undated = await document.RenderAsync(WmsPrintSamples.OrderId, WmsPrintSamples.TaskId, WmsConfirmationKind.Order, "de", CancellationToken.None);

        dated.Value.FileName.Should().Be("Muster Transporte AG Auftragsbestaetigung_05.01.2027_300-00001-A1.pdf");
        undated.Value.FileName.Should().Be("Muster Transporte AG Auftragsbestaetigung_16.12.2026_300-00001-A1.pdf");
    }

    private WmsDeliveryNotePrinter Printer() => new(_papers, _notes, _layouts, _renderer, new FixedClock());

    private PrintWmsDeliveryNoteHandler Handler(Helios.Shared.Domain.Abstractions.ICurrentUser? user = null) =>
        new(Printer(), _reader, _clients, _documents, _archive, user ?? WmsPrintSamples.User(WmsPrintPermissions.DeliveryNote));

    private static WmsTaskPart Part(Guid orderId, Guid clientId) =>
        new(WmsPrintSamples.TaskId, orderId, Guid.NewGuid(), clientId, "Galerie Muster", null, null, null, null, null);

    private static string? Rule(IEnumerable<IError> errors) =>
        errors.OfType<BusinessRuleError>().FirstOrDefault()?.Metadata.GetValueOrDefault(BusinessRuleError.RuleMetadataKey) as string;
}
