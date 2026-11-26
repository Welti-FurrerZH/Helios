using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Modules.Invoice.Domain.Invoices;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Printing;

/// <summary>Ablage des PDF der definitiven Rechnung (Entwurf 5.8): der Beleg, spätere Drucke, Kopie.</summary>
public sealed class InvoicePdfArchiveTests
{
    private readonly IInvoiceRepository _invoices = Substitute.For<IInvoiceRepository>();
    private readonly IInvoicePdfBuilder _builder = Substitute.For<IInvoicePdfBuilder>();
    private readonly IInvoiceDocumentArchive _archive = Substitute.For<IInvoiceDocumentArchive>();
    private readonly InvoiceDocument _final = InvoicePrintTestData.Final();
    private readonly InvoiceDocument _draft = InvoicePrintTestData.Draft();
    private readonly InvoicePdf _built = new([1, 2, 3], "Rechnung-1256965.pdf", 2, ["Hinweis des Drucks"]);

    public InvoicePdfArchiveTests()
    {
        _invoices.GetByIdAsync(_final.Id, Arg.Any<CancellationToken>()).Returns(_final);
        _invoices.GetByIdAsync(_draft.Id, Arg.Any<CancellationToken>()).Returns(_draft);
        _archive.IsAvailable.Returns(true);
        _archive.StoreAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(Guid.NewGuid()));
        _builder.BuildAsync(Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(_built));
    }

    private InvoicePdfArchive Archive() => new(_invoices, _builder, _archive);

    private void Stored(byte[] content) =>
        _archive.FindAsync(_final.Id.Value, Arg.Any<CancellationToken>())
            .Returns(new ArchivedInvoicePdf(Guid.NewGuid(), "Rechnung-1256965.pdf", content));

    [Fact]
    public async Task Definitive_Rechnung_kommt_als_abgelegter_Beleg_ohne_neu_erzeugt_zu_werden()
    {
        Stored([9, 9, 9]);

        var result = await Archive().GetAsync(_final.Id.Value, null, false, CancellationToken.None);

        result.Value.Content.Should().Equal(9, 9, 9);
        result.Value.FileName.Should().Be("Rechnung-1256965.pdf");
        result.Value.Warnings.Should().BeEmpty();
        await _builder.DidNotReceiveWithAnyArgs().BuildAsync(default, default, default, default);
    }

    [Fact]
    public async Task Eine_Vorlage_ändert_den_abgelegten_Beleg_nicht()
    {
        Stored([9, 9, 9]);

        var result = await Archive().GetAsync(_final.Id.Value, Guid.NewGuid(), false, CancellationToken.None);

        result.Value.Content.Should().Equal(9, 9, 9);
        result.Value.Warnings.Should().Equal(InvoicePdfArchive.ArchivedTemplateWarning);
    }

    [Fact]
    public async Task Kopie_wird_immer_neu_erzeugt_und_nie_abgelegt()
    {
        Stored([9, 9, 9]);
        var templateId = Guid.NewGuid();

        var result = await Archive().GetAsync(_final.Id.Value, templateId, true, CancellationToken.None);

        result.Value.Should().BeSameAs(_built);
        await _builder.Received(1).BuildAsync(_final.Id.Value, templateId, true, Arg.Any<CancellationToken>());
        await _archive.DidNotReceiveWithAnyArgs().StoreAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task Entwurf_wird_neu_erzeugt_und_nie_abgelegt()
    {
        var result = await Archive().GetAsync(_draft.Id.Value, null, false, CancellationToken.None);

        result.Value.Should().BeSameAs(_built);
        await _archive.DidNotReceiveWithAnyArgs().FindAsync(default, default);
        await _archive.DidNotReceiveWithAnyArgs().StoreAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task Fehlt_der_Beleg_wird_er_erzeugt_und_abgelegt()
    {
        var result = await Archive().GetAsync(_final.Id.Value, null, false, CancellationToken.None);

        result.Value.Content.Should().Equal(1, 2, 3);
        result.Value.Warnings.Should().Equal("Hinweis des Drucks");
        await _archive.Received(1).StoreAsync(
            _final.Id.Value,
            "Rechnung-1256965.pdf",
            Arg.Is<byte[]>(content => content.SequenceEqual(new byte[] { 1, 2, 3 })),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Ohne_Ablage_wird_jedes_Mal_neu_erzeugt_mit_Hinweis()
    {
        var archive = new InvoicePdfArchive(_invoices, _builder, new UnavailableInvoiceDocumentArchive());

        var result = await archive.GetAsync(_final.Id.Value, null, false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Content.Should().Equal(1, 2, 3);
        result.Value.Warnings.Should().Equal("Hinweis des Drucks", InvoicePdfArchive.ArchiveUnavailableWarning);
    }

    [Fact]
    public async Task Scheitert_die_Ablage_wird_das_PDF_trotzdem_geliefert()
    {
        _archive.StoreAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<Guid>(IntegrationErrors.Unavailable("invoice_document_archive")));

        var result = await Archive().GetAsync(_final.Id.Value, null, false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Warnings.Should().HaveCount(2).And.Contain(warning => warning.StartsWith("Das PDF konnte nicht abgelegt werden", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unbekannte_Rechnung_und_Fehler_des_Drucks_werden_durchgereicht()
    {
        (await Archive().GetAsync(Guid.NewGuid(), null, false, CancellationToken.None)).Errors[0].Should().BeOfType<NotFoundError>();

        _builder.BuildAsync(Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<InvoicePdf>(InvoicePrintErrors.NotPrintable("kaputt")));
        var failed = await Archive().GetAsync(_final.Id.Value, null, false, CancellationToken.None);
        failed.IsFailed.Should().BeTrue();
        await _archive.DidNotReceiveWithAnyArgs().StoreAsync(default, default!, default!, default);
    }

    // ---- Abschliessen (Entwurf 5.5, Schritt 5) ---------------------------------------------

    [Fact]
    public async Task Abschliessen_erzeugt_den_Beleg_ohne_Vorlage_und_legt_ihn_ab()
    {
        var result = await Archive().EnsureArchivedAsync(_final.Id.Value, CancellationToken.None);

        result.Value.Should().BeSameAs(_built);
        await _builder.Received(1).BuildAsync(_final.Id.Value, null, false, Arg.Any<CancellationToken>());
        await _archive.Received(1).StoreAsync(_final.Id.Value, "Rechnung-1256965.pdf", Arg.Any<byte[]>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Abschliessen_ist_wiederholbar_und_ersetzt_den_Beleg_nicht()
    {
        Stored([9, 9, 9]);

        var result = await Archive().EnsureArchivedAsync(_final.Id.Value, CancellationToken.None);

        result.Value.Content.Should().Equal(9, 9, 9);
        await _builder.DidNotReceiveWithAnyArgs().BuildAsync(default, default, default, default);
        await _archive.DidNotReceiveWithAnyArgs().StoreAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task Ohne_Ablage_erzeugt_das_Abschliessen_kein_PDF_auf_Vorrat()
    {
        var archive = new InvoicePdfArchive(_invoices, _builder, new UnavailableInvoiceDocumentArchive());

        var result = await archive.EnsureArchivedAsync(_final.Id.Value, CancellationToken.None);

        result.IsFailed.Should().BeTrue("das Abschliessen meldet die fehlende Ablage als Warnung");
        await _builder.DidNotReceiveWithAnyArgs().BuildAsync(default, default, default, default);
    }

    [Fact]
    public async Task Abschliessen_meldet_den_Fehler_der_Ablage_und_lehnt_Entwürfe_ab()
    {
        _archive.StoreAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<byte[]>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<Guid>(IntegrationErrors.Unavailable("invoice_document_archive")));
        (await Archive().EnsureArchivedAsync(_final.Id.Value, CancellationToken.None)).IsFailed.Should().BeTrue();

        var draft = await Archive().EnsureArchivedAsync(_draft.Id.Value, CancellationToken.None);
        draft.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoicePrintErrors.NotFinalRule);
    }
}
