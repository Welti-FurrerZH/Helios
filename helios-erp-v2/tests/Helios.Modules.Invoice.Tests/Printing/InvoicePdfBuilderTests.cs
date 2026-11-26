using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Printing;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using NSubstitute;

namespace Helios.Modules.Invoice.Tests.Printing;

public sealed class InvoicePdfBuilderTests
{
    private static readonly Guid _invoiceId = Guid.NewGuid();
    private static readonly Guid _templateId = Guid.NewGuid();
    private static readonly Guid _departmentId = InvoicePrintTestData.DepartmentId;

    private readonly IInvoicePrintModelLoader _loader = Substitute.For<IInvoicePrintModelLoader>();
    private readonly IInvoiceTemplateSource _templates = Substitute.For<IInvoiceTemplateSource>();
    private readonly IInvoicePrintLayoutSource _layouts = Substitute.For<IInvoicePrintLayoutSource>();
    private readonly IInvoicePaymentSlipSource _slips = Substitute.For<IInvoicePaymentSlipSource>();
    private readonly IPdfRenderer _renderer = Substitute.For<IPdfRenderer>();
    private readonly InvoicePrintTestData.FakePaymentSlip _slip = new("slip");
    private PrintDocument? _rendered;

    public InvoicePdfBuilderTests()
    {
        _loader.LoadAsync(_invoiceId, Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(call => Result.Ok(Source(InvoicePrintTestData.Model() with { IsCopy = call.ArgAt<bool>(1) }, ["Hinweis vom Laden"])));
        _templates.GetContentAsync(_templateId, "de", Arg.Any<CancellationToken>()).Returns(Result.Ok(Content("invoice")));
        _layouts.IsAvailable.Returns(true);
        _layouts.GetEffectiveAsync(Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<InvoicePrintLayout?>(Layout("department")));
        _slips.IsAvailable.Returns(true);
        _slips.Create(Arg.Any<InvoicePrintPaymentSlip>()).Returns(InvoicePaymentSlipBlock.Of(_slip));
        _renderer.RenderAsync(Arg.Do<PrintDocument>(document => _rendered = document), Arg.Any<CancellationToken>())
            .Returns(new RenderedPdf([0x25, 0x50, 0x44, 0x46], 2));
    }

    private static InvoicePrintSource Source(InvoicePrintModel model, IReadOnlyList<string>? warnings = null, Guid? departmentId = null) =>
        new(model, departmentId ?? _departmentId, IsFinal: true, InvoicePrintTestData.ClerkId, warnings ?? []);

    private static InvoiceTemplateContent Content(string usage) =>
        new(_templateId, "Rechnung PU", usage, "de", "<p>Haupttext, wird nicht gedruckt</p>", "<p>Werbung der Vorlage</p>", "<p>Fuss der Vorlage</p>", "<p>Freundliche Grüsse</p>", null);

    private static InvoicePrintLayout Layout(string source) =>
        new(Guid.NewGuid(), "Briefkopf", source, PrintPageSetup.A4Portrait with { MarginLeftMm = 22 }, InvoicePrintTestData.Letterhead());

    private InvoicePdfBuilder Builder() => new(_loader, _templates, _layouts, _slips, _renderer);

    private static IReadOnlyList<string> TitleHeaders(PrintDocument document) =>
        document.Blocks.OfType<PrintTable>().Where(table => table.Rows.Count == 0).Select(table => table.Columns[1].Header).ToList();

    [Fact]
    public async Task Ohne_Vorlage_gilt_das_Drucklayout_des_Bereichs()
    {
        var result = await Builder().BuildAsync(_invoiceId, null, false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Content.Should().Equal(0x25, 0x50, 0x44, 0x46);
        result.Value.PageCount.Should().Be(2);
        result.Value.FileName.Should().Be("Rechnung-1256965.pdf");
        result.Value.Warnings.Should().Equal("Hinweis vom Laden");

        await _layouts.Received(1).GetEffectiveAsync(null, _departmentId, Arg.Any<CancellationToken>());
        await _templates.DidNotReceiveWithAnyArgs().GetContentAsync(default, default!, default);
        _rendered.Should().NotBeNull();
        _rendered!.Page.MarginLeftMm.Should().Be(22, "die Seite kommt aus dem Drucklayout");
        _rendered.Letterhead!.SenderLine.Should().Be("Muster Umzüge AG, 8999 Musterwil");
        _rendered.Blocks[^1].Should().BeSameAs(_slip, "der Zahlteil des Druckbausteins ist der letzte Baustein");
    }

    [Fact]
    public async Task Mit_Vorlage_kommen_Fusstext_Werbetext_und_Grussformel_aus_der_Vorlage_der_Haupttext_nicht()
    {
        var result = await Builder().BuildAsync(_invoiceId, _templateId, false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _layouts.Received(1).GetEffectiveAsync(_templateId, _departmentId, Arg.Any<CancellationToken>());
        var texts = _rendered!.Blocks.OfType<PrintRichText>().Select(block => block.RichText).ToList();
        texts.Should().Contain("<p>Werbung der Vorlage</p>").And.Contain("<p>Freundliche Grüsse</p>");
        texts.Should().NotContain(text => text.Contains("Haupttext"));
        _rendered.Letterhead!.FooterRichText.Should().Be("<p>Fuss der Vorlage</p>");
    }

    [Fact]
    public async Task Vorlage_eines_anderen_Dokuments_wird_abgelehnt()
    {
        _templates.GetContentAsync(_templateId, "de", Arg.Any<CancellationToken>()).Returns(Result.Ok(Content("quotation")));

        var result = await Builder().BuildAsync(_invoiceId, _templateId, false, CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Should().BeOfType<BusinessRuleError>()
            .Which.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoicePrintErrors.TemplateUsageRule);
        await _renderer.DidNotReceiveWithAnyArgs().RenderAsync(default!, default);
    }

    [Fact]
    public async Task Vorlage_für_alle_Dokumente_ist_erlaubt()
    {
        _templates.GetContentAsync(_templateId, "de", Arg.Any<CancellationToken>()).Returns(Result.Ok(Content("general")));

        (await Builder().BuildAsync(_invoiceId, _templateId, false, CancellationToken.None)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Fehlt_die_Rechnung_oder_die_Vorlage_scheitert_der_Druck_mit_deren_Fehler()
    {
        var missing = Guid.NewGuid();
        _loader.LoadAsync(missing, Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<InvoicePrintSource>(InvoicePrintErrors.InvoiceNotFound(missing)));
        var unknownTemplate = Guid.NewGuid();
        _templates.GetContentAsync(unknownTemplate, "de", Arg.Any<CancellationToken>())
            .Returns(Result.Fail<InvoiceTemplateContent>(new NotFoundError("Druckvorlage", unknownTemplate)));

        (await Builder().BuildAsync(missing, null, false, CancellationToken.None)).Errors[0].Should().BeOfType<NotFoundError>();
        (await Builder().BuildAsync(_invoiceId, unknownTemplate, false, CancellationToken.None)).Errors[0].Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Ohne_Druckbaustein_des_Zahlteils_entsteht_das_PDF_mit_Hinweis()
    {
        // Host ohne Druckbaustein: die Ersatz-Umsetzung der Naht liefert keinen Zahlteil.
        var builder = new InvoicePdfBuilder(_loader, _templates, _layouts, new UnavailableInvoicePaymentSlipSource(), _renderer);

        var result = await builder.BuildAsync(_invoiceId, null, false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Warnings.Should().Contain(InvoicePrintComposer.PaymentSlipMissingWarning)
            .And.Contain(InvoicePdfBuilder.PaymentSlipFindingPrefix + UnavailableInvoicePaymentSlipSource.Finding);
        _rendered!.Blocks.OfType<PrintKeyValues>().SelectMany(block => block.Lines).Should().Contain(line => line.Label == "Referenz");
    }

    [Fact]
    public async Task Lässt_die_Norm_die_Angaben_des_Zahlteils_nicht_zu_wird_mit_Bankangaben_gedruckt_statt_zu_scheitern()
    {
        _slips.Create(Arg.Any<InvoicePrintPaymentSlip>())
            .Returns(InvoicePaymentSlipBlock.None(["Die QR-Referenz (QRR) verlangt eine QR-IBAN; das Konto ist eine gewöhnliche IBAN."]));

        var result = await Builder().BuildAsync(_invoiceId, null, false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Warnings.Should().Contain(InvoicePrintComposer.PaymentSlipMissingWarning)
            .And.Contain("QR-Zahlteil: Die QR-Referenz (QRR) verlangt eine QR-IBAN; das Konto ist eine gewöhnliche IBAN.");
        _rendered!.Blocks.Should().NotContain(block => block is InvoicePrintTestData.FakePaymentSlip);
        _rendered.Blocks.OfType<PrintKeyValues>().SelectMany(block => block.Lines).Should().Contain(line => line.Label == "Konto");
    }

    [Fact]
    public async Task Stimmt_die_geschätzte_Seitenzahl_wird_nur_einmal_dargestellt()
    {
        var result = await Builder().BuildAsync(_invoiceId, null, false, CancellationToken.None);

        result.Value.PageCount.Should().Be(2);
        TitleHeaders(_rendered!).Should().Equal("Seite 1/2");
        await _renderer.Received(1).RenderAsync(Arg.Any<PrintDocument>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Weicht_die_Seitenzahl_ab_wird_mit_der_wirklichen_Zahl_ein_zweites_Mal_dargestellt()
    {
        var pages = new Queue<int>([3, 3]);
        _renderer.RenderAsync(Arg.Do<PrintDocument>(document => _rendered = document), Arg.Any<CancellationToken>())
            .Returns(_ => new RenderedPdf([0x25, 0x50, 0x44, 0x46], pages.Dequeue()));

        var result = await Builder().BuildAsync(_invoiceId, null, false, CancellationToken.None);

        result.Value.PageCount.Should().Be(3);
        TitleHeaders(_rendered!).Should().Equal("Seite 1/3");
        await _renderer.Received(2).RenderAsync(Arg.Any<PrintDocument>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Entwurf_und_Gutschrift_fragen_den_Zahlteil_gar_nicht_an()
    {
        _loader.LoadAsync(_invoiceId, Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(Source(InvoicePrintTestData.Model() with { IsDraft = true, Number = null })));

        var result = await Builder().BuildAsync(_invoiceId, null, false, CancellationToken.None);

        result.Value.FileName.Should().Be("Rechnung-Entwurf.pdf");
        _slips.DidNotReceiveWithAnyArgs().Create(default!);
    }

    [Fact]
    public async Task Kopie_wird_an_den_Lader_weitergereicht()
    {
        var result = await Builder().BuildAsync(_invoiceId, null, true, CancellationToken.None);

        result.Value.FileName.Should().Be("Rechnung-1256965-Kopie.pdf");
        _rendered!.Blocks[0].Should().BeOfType<PrintTable>().Which.Columns[0].Header.Should().Be("Rechnungs-Nr.: 1256965 (Kopie)");
    }

    [Fact]
    public async Task Fehlendes_Drucklayout_ist_ein_Hinweis_kein_Fehler()
    {
        _layouts.GetEffectiveAsync(Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<InvoicePrintLayout?>(Layout("builtIn")));
        var builtIn = await Builder().BuildAsync(_invoiceId, null, false, CancellationToken.None);
        builtIn.Value.Warnings.Should().Contain(warning => warning.Contains("kein Drucklayout"));

        _layouts.IsAvailable.Returns(false);
        _layouts.GetEffectiveAsync(Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<InvoicePrintLayout?>(null));
        var unavailable = await Builder().BuildAsync(_invoiceId, null, false, CancellationToken.None);
        unavailable.IsSuccess.Should().BeTrue();
        unavailable.Value.Warnings.Should().Contain(warning => warning.Contains("ohne Briefkopf"));
        _rendered!.Page.AddressWindowSide.Should().Be(PrintAddressWindowSide.Right);

        _layouts.GetEffectiveAsync(Arg.Any<Guid?>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(Result.Fail<InvoicePrintLayout?>(new NotFoundError("Drucklayout", Guid.Empty)));
        var failed = await Builder().BuildAsync(_invoiceId, null, false, CancellationToken.None);
        failed.IsSuccess.Should().BeTrue();
        failed.Value.Warnings.Should().Contain(warning => warning.StartsWith("Das Drucklayout konnte nicht gelesen werden", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Nicht_ersetzte_Marken_werden_gemeldet()
    {
        _loader.LoadAsync(_invoiceId, Arg.Any<bool>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(Source(InvoicePrintTestData.Model() with { HeaderText = "<p>[[Gibtsnicht]]</p>" })));

        var result = await Builder().BuildAsync(_invoiceId, null, false, CancellationToken.None);

        result.Value.Warnings.Should().Contain("Nicht ersetzte Marken (sie fehlen im PDF): [[Gibtsnicht]]");
    }

    [Fact]
    public async Task Lässt_sich_das_Dokument_nicht_darstellen_scheitert_der_Druck_mit_einer_Regel()
    {
        _renderer.RenderAsync(Arg.Any<PrintDocument>(), Arg.Any<CancellationToken>())
            .Returns<Task<RenderedPdf>>(_ => throw new PrintDocumentException("Das Logo ist grösser als 2 MB."));

        var result = await Builder().BuildAsync(_invoiceId, null, false, CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors[0].Message.Should().Be("Das PDF lässt sich nicht erstellen: Das Logo ist grösser als 2 MB.");
        result.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoicePrintErrors.NotPrintableRule);
    }

    // ---- Sammeldruck -----------------------------------------------------------------------

    [Fact]
    public async Task Sammeldruck_liest_gebündelt_und_liefert_ein_PDF_mit_allen_Rechnungen()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        _loader.LoadManyAsync(Arg.Is<IReadOnlyList<Guid>>(ids => ids.SequenceEqual(new[] { first, second })), false, Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<InvoicePrintSource>>(
            [
                Source(InvoicePrintTestData.Model(), ["Hinweis A"]),
                Source(InvoicePrintTestData.Model() with { Number = 1_256_966 }, ["Hinweis A", "Hinweis B"]),
            ]));

        var result = await Builder().BuildManyAsync([first, second, first, Guid.Empty], false, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Rechnungen.pdf");
        result.Value.Warnings.Should().Equal("Hinweis A", "Hinweis B");
        _rendered!.Title.Should().Be("Rechnungen (2)");
        _rendered.Blocks.OfType<PrintTable>().Where(table => table.Rows.Count == 0).Select(table => table.Columns[0].Header)
            .Should().Equal("Rechnungs-Nr.: 1256965", "Rechnungs-Nr.: 1256966");
        _rendered.Blocks.Count(block => ReferenceEquals(block, _slip)).Should().Be(2, "je Rechnung ein Zahlteil");
        _rendered.Letterhead!.ShowPageNumbers.Should().BeFalse();
        await _loader.DidNotReceiveWithAnyArgs().LoadAsync(default, default, default);
        await _layouts.Received(1).GetEffectiveAsync(null, _departmentId, Arg.Any<CancellationToken>());
        await _renderer.Received(3).RenderAsync(Arg.Any<PrintDocument>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Im_Sammeldruck_nennt_jede_Rechnung_ihre_eigenen_Seiten()
    {
        _loader.LoadManyAsync(Arg.Any<IReadOnlyList<Guid>>(), false, Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<InvoicePrintSource>>(
            [
                Source(InvoicePrintTestData.Model()),
                Source(InvoicePrintTestData.Model() with { Number = 1_256_966 }),
                Source(InvoicePrintTestData.Model() with { Number = 1_256_967, AdvertisementText = "", PaymentSlip = null }),
            ]));
        // Gezählt werden die drei Rechnungen einzeln (2, 3 und 1 Seiten), dann der Sammeldruck (6 Seiten).
        var pages = new Queue<int>([2, 3, 1, 6]);
        var counted = new List<PrintDocument>();
        _renderer.RenderAsync(Arg.Do<PrintDocument>(document => counted.Add(document)), Arg.Any<CancellationToken>())
            .Returns(_ => new RenderedPdf([0x25, 0x50, 0x44, 0x46], pages.Dequeue()));

        var result = await Builder().BuildManyAsync([Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()], false, CancellationToken.None);

        result.Value.PageCount.Should().Be(6);
        counted.Should().HaveCount(4);
        counted[1].Address.Should().BeNull("gezählt wird die Rechnung so, wie sie im Sammeldruck steht");
        TitleHeaders(counted[3]).Should().Equal("Seite 1/2", "Seite 1/3", "Seite 1/1");
    }

    [Fact]
    public async Task Sammeldruck_mit_einer_Rechnung_heisst_wie_die_Rechnung()
    {
        var only = Guid.NewGuid();
        _loader.LoadManyAsync(Arg.Any<IReadOnlyList<Guid>>(), true, Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<InvoicePrintSource>>([Source(InvoicePrintTestData.Model() with { IsCopy = true })]));

        var result = await Builder().BuildManyAsync([only], true, CancellationToken.None);

        result.Value.FileName.Should().Be("Rechnung-1256965-Kopie.pdf");
    }

    [Fact]
    public async Task Sammeldruck_ist_begrenzt_und_meldet_fehlende_Rechnungen()
    {
        var tooMany = Enumerable.Range(0, InvoicePrintLimits.MaxBatch + 1).Select(_ => Guid.NewGuid()).ToList();
        var limited = await Builder().BuildManyAsync(tooMany, false, CancellationToken.None);
        limited.Errors[0].Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(InvoicePrintErrors.BatchTooLargeRule);

        var missing = Guid.NewGuid();
        _loader.LoadManyAsync(Arg.Any<IReadOnlyList<Guid>>(), false, Arg.Any<CancellationToken>())
            .Returns(Result.Fail<IReadOnlyList<InvoicePrintSource>>(InvoicePrintErrors.InvoiceNotFound(missing)));
        (await Builder().BuildManyAsync([missing], false, CancellationToken.None)).Errors[0].Should().BeOfType<NotFoundError>();

        (await Builder().BuildManyAsync([], false, CancellationToken.None)).IsFailed.Should().BeTrue();
    }
}
