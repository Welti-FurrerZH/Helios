using FluentAssertions;
using FluentResults;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferPrinting;
using Helios.Modules.Quotation.Application.Offers;
using Helios.Modules.Quotation.Domain.Contracts;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.ValueObjects;
using NSubstitute;

namespace Helios.Modules.Quotation.Tests.OfferPrinting;

public sealed class OfferPdfBuilderTests
{
    private static readonly OfferId _offerId = OfferId.New();
    private static readonly Guid _templateId = Guid.NewGuid();
    private static readonly Guid _departmentId = Guid.NewGuid();

    private readonly IOfferPrintModelLoader _loader = Substitute.For<IOfferPrintModelLoader>();
    private readonly IOfferTemplateSource _templates = Substitute.For<IOfferTemplateSource>();
    private readonly IOfferPrintLayoutSource _layouts = Substitute.For<IOfferPrintLayoutSource>();
    private readonly IContractRepository _contracts = Substitute.For<IContractRepository>();
    private readonly IPdfRenderer _renderer = Substitute.For<IPdfRenderer>();
    private readonly Contract _contract;
    private readonly ContractBlock _contractBlock;
    private PrintDocument? _rendered;

    public OfferPdfBuilderTests()
    {
        _loader.LoadAsync(_offerId, Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new OfferPrintSource(OfferPrintTestData.Model(), _departmentId, ["Hinweis vom Laden"])));
        _templates.GetContentAsync(_templateId, "de", Arg.Any<CancellationToken>()).Returns(Result.Ok(Content("quotation")));
        _layouts.IsAvailable.Returns(true);
        _layouts.GetEffectiveAsync(_templateId, _departmentId, Arg.Any<CancellationToken>())
            .Returns(Result.Ok<OfferPrintLayout?>(OfferPrintTestData.Layout(new PrintLetterhead { SenderLine = "Muster Umzüge AG" })));
        _renderer.RenderAsync(Arg.Do<PrintDocument>(document => _rendered = document), Arg.Any<CancellationToken>())
            .Returns(new RenderedPdf([0x25, 0x50, 0x44, 0x46], 2));

        _contract = Contract.Create(ContractId.New(), 1, "Vertrag Privatumzug", null);
        _contractBlock = _contract.AddBlock(
            ContractBlockId.New(),
            1,
            [
                new ContractBlockText(LanguageCode.De, "Vertrag", "<p>Vertrag ([[OffertNummer]])</p><p>Umziehende(r): [[Vorname]] [[Nachname]]</p>"),
                new ContractBlockText(LanguageCode.Fr, "Contrat", "<p>Contrat ([[OffertNummer]])</p>"),
            ]);
        _contracts.GetByIdAsync(_contract.Id, Arg.Any<CancellationToken>()).Returns(_contract);
    }

    private static OfferTemplateContent Content(string usage, Guid? contractId = null, Guid? contractBlockId = null) =>
        new(_templateId, "Offerte PU", usage, "de",
            "<p>[[BriefAnrede]]</p><p>[[Bestellung]]</p><p>[[Beilage]]</p>",
            "", "<p>Fuss</p>", "<p>Grüsse</p>", null, null, contractId, contractBlockId);

    private OfferPdfBuilder Builder() => new(_loader, _templates, _layouts, _contracts, _renderer);

    private void TemplateNamesContract(Guid? contractId = null, Guid? blockId = null) =>
        _templates.GetContentAsync(_templateId, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok(Content("quotation", contractId ?? _contract.Id.Value, blockId ?? _contractBlock.Id.Value)));

    [Fact]
    public async Task Erzeugt_das_PDF_aus_dem_zusammengestellten_Druckdokument()
    {
        var result = await Builder().BuildAsync(_offerId, _templateId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        var pdf = result.Value;
        pdf.Content.Should().Equal(0x25, 0x50, 0x44, 0x46);
        pdf.PageCount.Should().Be(2);
        pdf.FileName.Should().Be("Muster Hans 3002026-1878.pdf");
        pdf.Unresolved.Should().Equal("Beilage");
        pdf.Warnings.Should().Equal("Hinweis vom Laden");

        _rendered.Should().NotBeNull();
        _rendered!.Title.Should().Be("Offerte 3002026-1878");
        _rendered.Letterhead!.FooterRichText.Should().Be("<p>Fuss</p>", "das Layout hat keinen eigenen Fusstext");
        _rendered.Letterhead.SenderLine.Should().Be("Muster Umzüge AG", "der Briefkopf kommt aus dem Drucklayout");
        _rendered.Blocks.OfType<PrintTable>().Should().NotBeEmpty();
    }

    [Fact]
    public async Task Vorlage_eines_anderen_Dokuments_wird_abgelehnt()
    {
        _templates.GetContentAsync(_templateId, "de", Arg.Any<CancellationToken>()).Returns(Result.Ok(Content("invoice")));

        var result = await Builder().BuildAsync(_offerId, _templateId, CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(OfferPrintErrors.TemplateUsageRule);
        await _renderer.DidNotReceiveWithAnyArgs().RenderAsync(default!, default);
    }

    [Fact]
    public async Task Vorlage_fuer_alle_Dokumente_ist_erlaubt()
    {
        _templates.GetContentAsync(_templateId, "de", Arg.Any<CancellationToken>()).Returns(Result.Ok(Content("general")));

        (await Builder().BuildAsync(_offerId, _templateId, CancellationToken.None)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Fehler_der_Vorlage_werden_durchgereicht()
    {
        var builder = new OfferPdfBuilder(_loader, new UnavailableOfferTemplateSource(), _layouts, _contracts, _renderer);

        var result = await builder.BuildAsync(_offerId, _templateId, CancellationToken.None);

        result.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("integration.offer_template_source.unavailable");
    }

    [Fact]
    public async Task Ein_nicht_darstellbares_Dokument_wird_zum_Fehler_mit_der_Meldung()
    {
        _renderer.RenderAsync(Arg.Any<PrintDocument>(), Arg.Any<CancellationToken>())
            .Returns<RenderedPdf>(_ => throw new PrintDocumentException("Zu viele Tabellenzeilen."));

        var result = await Builder().BuildAsync(_offerId, _templateId, CancellationToken.None);

        var error = result.Errors.Single().Should().BeOfType<BusinessRuleError>().Subject;
        error.Message.Should().Contain("Zu viele Tabellenzeilen.");
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(OfferPrintErrors.NotPrintableRule);
    }

    [Fact]
    public async Task Abfrage_verlangt_das_Leserecht_der_Offerte()
    {
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.HasPermission(OfferPermissions.View).Returns(false);
        var handler = new GetOfferPdfHandler(Builder(), currentUser);

        var result = await handler.Handle(new GetOfferPdf(_offerId.Value, _templateId), CancellationToken.None);

        result.Errors.Single().Should().BeOfType<ForbiddenError>();

        currentUser.HasPermission(OfferPermissions.View).Returns(true);
        (await handler.Handle(new GetOfferPdf(_offerId.Value, _templateId), CancellationToken.None)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Vorlagen_zur_Auswahl_im_Bereich_der_Offerte()
    {
        var offer = Offer.FromLegacy(new OfferLegacyData
        {
            LegacyId = 1,
            Number = "N-1",
            Data = new OfferData { OfferDate = new DateOnly(2026, 11, 25), DepartmentId = Guid.NewGuid() },
        });
        var offers = Substitute.For<IOfferRepository>();
        offers.GetByIdAsync(offer.Id, Arg.Any<CancellationToken>()).Returns(offer);
        _templates.IsAvailable.Returns(true);
        _templates.ListAsync(offer.DepartmentId, Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<OfferTemplateOption>>(
            [
                new OfferTemplateOption(Guid.NewGuid(), "Offerte PU", offer.DepartmentId, "quotation", HasContract: true),
                new OfferTemplateOption(Guid.NewGuid(), "Allgemein", null, "general"),
            ]));
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.HasPermission(OfferPermissions.View).Returns(true);

        var result = await new ListOfferPrintTemplatesHandler(offers, _templates, currentUser)
            .Handle(new ListOfferPrintTemplates(offer.Id.Value), CancellationToken.None);

        result.Value.IsAvailable.Should().BeTrue();
        result.Value.Templates.Select(template => (template.Name, template.IsDepartmentTemplate, template.HasContract))
            .Should().Equal(("Offerte PU", true, true), ("Allgemein", false, false));

        var missing = await new ListOfferPrintTemplatesHandler(offers, _templates, currentUser)
            .Handle(new ListOfferPrintTemplates(Guid.NewGuid()), CancellationToken.None);
        missing.Errors.Single().Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Katalog_der_Marken_mit_Anmeldung()
    {
        var currentUser = Substitute.For<ICurrentUser>();
        var handler = new ListOfferPlaceholdersHandler(currentUser);

        (await handler.Handle(new ListOfferPlaceholders(), CancellationToken.None)).Errors.Single().Should().BeOfType<UnauthorizedError>();

        currentUser.IsAuthenticated.Returns(true);
        var result = await handler.Handle(new ListOfferPlaceholders(), CancellationToken.None);
        result.Value.Should().HaveCount(OfferPlaceholderCatalog.All.Count);
        result.Value.Should().ContainSingle(placeholder => placeholder.Name == "Bestellung").Which.Kind.Should().Be("block");
        result.Value.Should().ContainSingle(placeholder => placeholder.Name == "Einleitung").Which.Kind.Should().Be("text");
        result.Value.Should().ContainSingle(placeholder => placeholder.Name == "OffertNummer").Which.Kind.Should().Be("value");
    }

    // ---- Stufe 2: Drucklayout ---------------------------------------------------------------

    [Fact]
    public async Task Drucklayout_der_Vorlage_fuer_den_Bereich_der_Offerte()
    {
        var page = PrintPageSetup.A4Portrait with { AddressWindowSide = PrintAddressWindowSide.Right };
        _layouts.GetEffectiveAsync(_templateId, _departmentId, Arg.Any<CancellationToken>())
            .Returns(Result.Ok<OfferPrintLayout?>(OfferPrintTestData.Layout(
                new PrintLetterhead { HeaderRichText = "<p>[[Bereich]]</p>", FooterRichText = "<p>Layout</p>" },
                page,
                OfferPrintLayoutSources.Department)));

        var pdf = (await Builder().BuildAsync(_offerId, _templateId, CancellationToken.None)).Value;

        _rendered!.Page.Should().Be(page);
        _rendered.Letterhead!.HeaderRichText.Should().Be("<p>Privatumzug</p>");
        _rendered.Letterhead.FooterRichText.Should().Be("<p>Layout</p>");
        ((PrintRichText)_rendered.Blocks[^1]).RichText.Should().Be("<p>Fuss</p>");
        pdf.Warnings.Should().Equal("Hinweis vom Laden");
    }

    [Fact]
    public async Task Ohne_erfasstes_Layout_die_eingebaute_Vorgabe_mit_Hinweis()
    {
        _layouts.GetEffectiveAsync(_templateId, _departmentId, Arg.Any<CancellationToken>())
            .Returns(Result.Ok<OfferPrintLayout?>(OfferPrintTestData.Layout(new PrintLetterhead(), source: OfferPrintLayoutSources.BuiltIn)));

        var pdf = (await Builder().BuildAsync(_offerId, _templateId, CancellationToken.None)).Value;

        pdf.Warnings.Should().HaveCount(2).And.Contain(warning => warning.Contains("kein Drucklayout", StringComparison.Ordinal));
        _rendered!.Letterhead!.FooterRichText.Should().Be("<p>Fuss</p>");
    }

    [Fact]
    public async Task Ohne_Anbieter_oder_bei_Fehler_ohne_Briefkopf_mit_Hinweis()
    {
        var unavailable = new OfferPdfBuilder(_loader, _templates, new UnavailableOfferPrintLayoutSource(), _contracts, _renderer);

        var withoutProvider = (await unavailable.BuildAsync(_offerId, _templateId, CancellationToken.None)).Value;

        withoutProvider.Warnings.Should().Contain(warning => warning.Contains("nicht angeschlossen", StringComparison.Ordinal));
        _rendered!.Page.Should().Be(PrintPageSetup.A4Portrait);
        _rendered.Letterhead.Should().Be(new PrintLetterhead { FooterRichText = "<p>Fuss</p>" });

        _layouts.GetEffectiveAsync(_templateId, _departmentId, Arg.Any<CancellationToken>())
            .Returns(Result.Fail<OfferPrintLayout?>(new NotFoundError("Druckvorlage", _templateId)));
        var failed = await Builder().BuildAsync(_offerId, _templateId, CancellationToken.None);

        failed.IsSuccess.Should().BeTrue("ein fehlender Briefkopf verhindert den Druck nicht");
        failed.Value.Warnings.Should().Contain(warning => warning.StartsWith("Das Drucklayout konnte nicht gelesen werden", StringComparison.Ordinal));
    }

    // ---- Stufe 2: Vertrag -------------------------------------------------------------------

    [Fact]
    public async Task Vertrag_als_zweites_PDF_mit_Briefkopf()
    {
        TemplateNamesContract();

        var result = await Builder().BuildContractAsync(_offerId, _templateId, CancellationToken.None);

        var pdf = result.Value!;
        pdf.FileName.Should().Be("Muster Hans 3002026-1878-Vertrag.pdf");
        pdf.PageCount.Should().Be(2);
        pdf.Warnings.Should().Equal("Hinweis vom Laden");
        _rendered!.Title.Should().Be("Vertrag zur Offerte 3002026-1878");
        _rendered.Address.Should().BeNull();
        _rendered.Letterhead!.SenderLine.Should().Be("Muster Umzüge AG");
        OfferPrintTestData.PlainText(_rendered.Blocks).Should().Be("Vertrag (3002026-1878)\nUmziehende(r): Hans Muster");
    }

    [Fact]
    public async Task Vertrag_in_der_Sprache_der_Offerte()
    {
        _loader.LoadAsync(_offerId, Arg.Any<CancellationToken>())
            .Returns(Result.Ok(new OfferPrintSource(OfferPrintTestData.Model() with { Language = "fr" }, _departmentId, [])));
        TemplateNamesContract();

        var pdf = (await Builder().BuildContractAsync(_offerId, _templateId, CancellationToken.None)).Value!;

        pdf.FileName.Should().Be("Muster Hans 3002026-1878-Contrat.pdf");
        OfferPrintTestData.PlainText(_rendered!.Blocks).Should().Be("Contrat (3002026-1878)");
    }

    [Fact]
    public async Task Vertrag_nur_ueber_den_Abschnitt_wird_unter_allen_Vertraegen_gefunden()
    {
        IReadOnlyList<Contract> all = [_contract];
        _contracts.ListAsync(Arg.Any<CancellationToken>()).Returns(all);
        _templates.GetContentAsync(_templateId, "de", Arg.Any<CancellationToken>())
            .Returns(Result.Ok(Content("quotation", null, _contractBlock.Id.Value)));

        var pdf = await Builder().BuildContractAsync(_offerId, _templateId, CancellationToken.None);

        pdf.Value.Should().NotBeNull();
    }

    [Fact]
    public async Task Ohne_Vertrag_an_der_Vorlage_kein_PDF()
    {
        var result = await Builder().BuildContractAsync(_offerId, _templateId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeNull();
        await _renderer.DidNotReceiveWithAnyArgs().RenderAsync(default!, default);
    }

    [Fact]
    public async Task Geloeschter_oder_leerer_Vertrag_ist_ein_Fehler()
    {
        TemplateNamesContract(blockId: Guid.NewGuid());
        var missing = await Builder().BuildContractAsync(_offerId, _templateId, CancellationToken.None);
        missing.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(OfferPrintErrors.ContractUnavailableRule);

        var empty = _contract.AddBlock(ContractBlockId.New(), 2, [new ContractBlockText(LanguageCode.De, "Leer", "")]);
        TemplateNamesContract(blockId: empty.Id.Value);
        var blank = await Builder().BuildContractAsync(_offerId, _templateId, CancellationToken.None);
        blank.Errors.Single().Message.Should().Contain("Vertrag Privatumzug").And.Contain("keinen Text");
    }

    [Fact]
    public async Task Abfrage_des_Vertrags_verlangt_das_Leserecht_und_einen_Vertrag()
    {
        var currentUser = Substitute.For<ICurrentUser>();
        var handler = new GetOfferContractPdfHandler(Builder(), currentUser);

        (await handler.Handle(new GetOfferContractPdf(_offerId.Value, _templateId), CancellationToken.None))
            .Errors.Single().Should().BeOfType<ForbiddenError>();

        currentUser.HasPermission(OfferPermissions.View).Returns(true);
        var none = await handler.Handle(new GetOfferContractPdf(_offerId.Value, _templateId), CancellationToken.None);
        none.Errors.Single().Metadata[BusinessRuleError.RuleMetadataKey].Should().Be(OfferPrintErrors.NoContractRule);

        TemplateNamesContract();
        (await handler.Handle(new GetOfferContractPdf(_offerId.Value, _templateId), CancellationToken.None))
            .Value.FileName.Should().EndWith("-Vertrag.pdf");
    }
}
