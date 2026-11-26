using FluentAssertions;
using Helios.Modules.Document.Application.PrintLayouts;
using Helios.Modules.Document.Application.Templates;
using Helios.Modules.Document.Domain.PrintLayouts;
using Helios.Modules.Document.Domain.Templates;
using Helios.Modules.Document.Tests.Templates;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Text;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Document.Tests.PrintLayouts;

/// <summary>Die Vorschau erzeugt ein gültiges Druckdokument und gibt es an den Druck.</summary>
public sealed class PrintPreviewTests
{
    private readonly InMemoryPrintLayoutRepository _layouts = new();
    private readonly InMemoryTemplateRepository _templates = new();
    private readonly CapturingPdfRenderer _renderer = new();
    private readonly FixedClock _clock = new();

    private static EffectivePrintLayoutDto PartsOf(PrintLayout layout) => PrintLayoutPrinting.ToEffective(layout, PrintLayoutSources.Template);

    private static string RuleOf(FluentResults.ResultBase result) =>
        (string)result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Subject.Metadata[BusinessRuleError.RuleMetadataKey];

    private static PreviewPrintLayoutDraft Draft(Guid? id = null, string name = "Entwurf Transport", decimal marginTopMm = 12, string fontName = "Georgia") =>
        new(id, null, name, false, "center", 40, "Absender", "<p>Kopf</p>", "<p>Fuss</p>", marginTopMm, 20, 20, 25, "right", fontName, 11, true, "de");

    // ---- Zusammenstellung ---------------------------------------------------

    [Fact]
    public void Vorschau_des_Layouts_ist_ein_gueltiges_Druckdokument_mit_Mustern()
    {
        var layout = PrintLayout.Create(
            PrintLayoutId.New(),
            PrintLayoutSamples.Settings(name: "Standard", addressWindow: PrintLayoutAddressWindow.Right, marginLeftMm: 22, fontName: "Calibri"));
        layout.ReplaceLogo(TestImages.Png(width: 300, height: 90));

        var document = PrintPreviewComposer.ForLayout(layout.Name, PartsOf(layout), LanguageCode.De, FixedClock.Day);

        document.ShouldBePrintable();
        document.Title.Should().Be("Vorschau Drucklayout Standard");
        document.Language.Should().Be("de");
        document.Page.MarginLeftMm.Should().Be(22);
        document.Page.FontName.Should().Be("Calibri");
        document.Page.AddressWindowSide.Should().Be(PrintAddressWindowSide.Right);
        document.Letterhead!.Logo.Should().NotBeNull();
        document.Letterhead.HeaderRichText.Should().Be(layout.HeaderText);
        document.Address!.Lines.Should().Equal("Muster AG", "Frau Anna Muster", "Musterstrasse 12", "8000 Zürich");
        document.Info.Select(line => line.Label).Should().Equal("Datum", "Nummer", "Sachbearbeiter");
        document.Info[0].Value.Should().Be("25.11.2026");
        document.Blocks.Select(block => block.GetType()).Should().Equal(
            typeof(PrintHeading), typeof(PrintRichText), typeof(PrintHeading), typeof(PrintTable), typeof(PrintRichText), typeof(PrintSignature));

        var table = document.Blocks.OfType<PrintTable>().Single();
        table.Columns.Select(column => column.Header).Should().Equal("Menge", "Bezeichnung", "Preis", "Betrag");
        table.Columns.Select(column => column.Alignment).Should().Equal(PrintAlignment.Right, PrintAlignment.Left, PrintAlignment.Right, PrintAlignment.Right);
        table.Rows.Select(row => row.Style).Should().Equal(
            PrintRowStyle.Normal, PrintRowStyle.Normal, PrintRowStyle.Normal, PrintRowStyle.Subtotal, PrintRowStyle.Normal, PrintRowStyle.Total);
        table.Rows[^1].Cells[^1].Should().Be("739.40");
    }

    [Fact]
    public void Vorschau_ohne_Layout_nutzt_die_eingebaute_Vorgabe()
    {
        var document = PrintPreviewComposer.ForLayout("Vorgabe", PrintLayoutPrinting.BuiltIn, LanguageCode.De, FixedClock.Day);

        document.ShouldBePrintable();
        document.Page.Should().Be(PrintPageSetup.A4Portrait);
        document.Letterhead!.ShowPageNumbers.Should().BeTrue();
    }

    [Theory]
    [InlineData("fr", "Date", "Tableau d'exemple", "Meilleures salutations")]
    [InlineData("it", "Data", "Tabella di esempio", "Cordiali saluti")]
    [InlineData("en", "Date", "Sample table", "Kind regards")]
    public void Mustertexte_folgen_der_Sprache(string language, string dateLabel, string tableTitle, string closing)
    {
        var layout = PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings());

        var document = PrintPreviewComposer.ForLayout(layout.Name, PartsOf(layout), LanguageCode.Parse(language), FixedClock.Day);

        document.ShouldBePrintable();
        document.Language.Should().Be(language);
        document.Info[0].Label.Should().Be(dateLabel);
        document.Blocks.OfType<PrintHeading>().Select(heading => heading.Text).Should().Contain(tableTitle);
        document.Blocks.OfType<PrintSignature>().Single().Caption.Should().Be(closing);
    }

    [Fact]
    public void Vorschau_der_Vorlage_setzt_Musterwerte_ein_und_haelt_die_Reihenfolge()
    {
        var template = Template.Create(
            TemplateId.New(),
            TemplateSamples.Settings(
                name: "Offerte Umzug",
                body: new TemplateTexts("<p>[[BriefAnrede]]</p><p>Offerte [[OffertNummer]] vom [[OffertDatum]] für <strong>[[Nachname]]</strong>; [[Unbekannt]].</p>"),
                advertisement: new TemplateTexts("<p>Jetzt neu: Lagerung</p>"),
                footer: new TemplateTexts("<p>Es gelten unsere AGB. Sachbearbeiter: [[Sachbearbeiter]]</p>"),
                closing: new TemplateTexts("<p>Freundliche Grüsse</p><p>[[Sachbearbeiter]]</p>")));
        var layout = PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(footerText: "<p>Seite der [[Bereich]]</p>"));

        var document = PrintPreviewComposer.ForTemplate(template, PartsOf(layout), LanguageCode.De, FixedClock.Day);

        document.ShouldBePrintable();
        document.Title.Should().Be("Vorschau Druckvorlage Offerte Umzug");
        document.Blocks.Select(block => block.GetType()).Should().Equal(
            typeof(PrintRichText), typeof(PrintHeading), typeof(PrintTable), typeof(PrintSignature), typeof(PrintRichText), typeof(PrintSpacer), typeof(PrintRichText));

        var body = ((PrintRichText)document.Blocks[0]).RichText;
        body.Should().Be(
            "<p>Sehr geehrte Frau Muster</p><p>Offerte Q-2026-0001 vom 25.11.2026 für <strong>Muster</strong>; «Unbekannt».</p>");
        ((PrintSignature)document.Blocks[3]).Caption.Should().Be("Freundliche Grüsse\nMax Beispiel");
        ((PrintRichText)document.Blocks[4]).RichText.Should().Be("<p>Jetzt neu: Lagerung</p>");
        ((PrintRichText)document.Blocks[6]).RichText.Should().Be("<p>Es gelten unsere AGB. Sachbearbeiter: Max Beispiel</p>");
        document.Letterhead!.FooterRichText.Should().Be("<p>Seite der Umzüge</p>");

        // Kein Platzhalter bleibt stehen.
        document.Blocks.OfType<PrintRichText>().Should().OnlyContain(block => RichTextPlaceholders.Find(block.RichText).Count == 0);
    }

    [Fact]
    public void Vorschau_der_Vorlage_nimmt_die_Sprache_und_ersatzweise_Deutsch()
    {
        var template = Template.Create(
            TemplateId.New(),
            TemplateSamples.Settings(
                body: new TemplateTexts("<p>Deutsch</p>", "<p>Français</p>"),
                closing: new TemplateTexts("<p>Freundliche Grüsse</p>")));

        var french = PrintPreviewComposer.ForTemplate(template, PrintLayoutPrinting.BuiltIn, LanguageCode.Fr, FixedClock.Day);

        french.ShouldBePrintable();
        ((PrintRichText)french.Blocks[0]).RichText.Should().Be("<p>Français</p>");
        french.Blocks.OfType<PrintSignature>().Single().Caption.Should().Be("Freundliche Grüsse");
        french.Info[0].Label.Should().Be("Date");
    }

    [Fact]
    public void Vorschau_einer_Vorlage_ohne_Texte_zeigt_einen_Hinweis_und_die_Mustertabelle()
    {
        var template = Template.Create(TemplateId.New(), TemplateSamples.Settings());

        var document = PrintPreviewComposer.ForTemplate(template, PrintLayoutPrinting.BuiltIn, LanguageCode.De, FixedClock.Day);

        document.ShouldBePrintable();
        document.Blocks.Select(block => block.GetType()).Should().Equal(typeof(PrintRichText), typeof(PrintHeading), typeof(PrintTable));
        ((PrintRichText)document.Blocks[0]).RichText.Should().Be("<p><em>Die Druckvorlage hat keinen Haupttext.</em></p>");
    }

    [Fact]
    public void Musterwerte_kennen_bekannte_Namen_und_markieren_die_uebrigen()
    {
        var values = PrintPreviewComposer.SampleValuesFor("<p>[[OffertDatum]] [[Rabatt]] [[Gibts_nicht]]</p>", LanguageCode.De, FixedClock.Day);

        values.Should().HaveCount(3);
        values["OffertDatum"].Should().Be("25.11.2026");
        values["Rabatt"].Should().Be("5");
        values["Gibts_nicht"].Should().Be("«Gibts_nicht»");
    }

    [Theory]
    [InlineData("Offerte Umzug", "Vorschau Offerte Umzug.pdf")]
    [InlineData("A/B: \"Test\"?", "Vorschau A_B_ _Test__.pdf")]
    public void Dateiname_der_Vorschau_ist_ohne_verbotene_Zeichen(string name, string expected)
    {
        PrintPreviewComposer.FileNameFor(name).Should().Be(expected);
    }

    [Fact]
    public void Dateiname_der_Vorschau_ist_begrenzt()
    {
        PrintPreviewComposer.FileNameFor(new string('x', 300)).Length.Should().Be(104);
    }

    // ---- Abfragen -------------------------------------------------------------

    [Fact]
    public async Task Vorschau_des_Layouts_gibt_das_PDF_des_Drucks_zurueck()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings(name: "Standard"), TestImages.Jpeg());
        var handler = new GetPrintLayoutPreviewHandler(_layouts, _renderer, _clock, TemplateUser.With(PrintLayoutPermissions.View));

        var result = await handler.Handle(new GetPrintLayoutPreview(layout.Id.Value, "it"), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Content.Should().Equal(CapturingPdfRenderer.FakePdf);
        result.Value.PageCount.Should().Be(1);
        result.Value.FileName.Should().Be("Vorschau Standard.pdf");
        var document = _renderer.Documents.Should().ContainSingle().Subject;
        document.ShouldBePrintable();
        document.Language.Should().Be("it");
        document.Letterhead!.Logo!.ContentType.Should().Be("image/jpeg");
    }

    [Fact]
    public async Task Vorschau_verlangt_das_Leserecht_der_Maske()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings());
        var template = _templates.Seed(TemplateSamples.Settings());

        (await new GetPrintLayoutPreviewHandler(_layouts, _renderer, _clock, TemplateUser.With(TemplatePermissions.View))
                .Handle(new GetPrintLayoutPreview(layout.Id.Value), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        (await new GetTemplatePreviewHandler(_templates, _layouts, _renderer, _clock, TemplateUser.With(PrintLayoutPermissions.View))
                .Handle(new GetTemplatePreview(template.Id.Value), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _renderer.Documents.Should().BeEmpty();
    }

    [Fact]
    public async Task Meldung_des_Drucks_kommt_als_Regelverstoss_zurueck()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings());
        _renderer.Failure = "Das Logo lässt sich nicht lesen: Die Datei ist beschädigt oder wird nicht unterstützt.";
        var handler = new GetPrintLayoutPreviewHandler(_layouts, _renderer, _clock, TemplateUser.With(PrintLayoutPermissions.View));

        var result = await handler.Handle(new GetPrintLayoutPreview(layout.Id.Value), default);

        RuleOf(result).Should().Be(PrintPreviewRules.PreviewFailedRule);
        result.Errors[0].Message.Should().Be(_renderer.Failure);
    }

    [Fact]
    public async Task Vorschau_eines_Entwurfs_zeigt_die_Eingaben_und_das_gespeicherte_Logo()
    {
        var saved = _layouts.Seed(PrintLayoutSamples.Settings(name: "Gespeichert", fontName: "Arial"), TestImages.Png(width: 200, height: 50));
        var handler = new PreviewPrintLayoutDraftHandler(_layouts, _renderer, _clock, TemplateUser.With(PrintLayoutPermissions.View));

        var result = await handler.Handle(Draft(saved.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        var document = _renderer.Documents.Should().ContainSingle().Subject;
        document.ShouldBePrintable();
        document.Page.FontName.Should().Be("Georgia");
        document.Page.MarginTopMm.Should().Be(12);
        document.Page.AddressWindowSide.Should().Be(PrintAddressWindowSide.Right);
        document.Letterhead!.LogoPosition.Should().Be(PrintLogoPosition.Center);
        document.Letterhead.Logo!.Content.Should().Equal(saved.Logo!);
        document.Title.Should().Be("Vorschau Drucklayout Entwurf Transport");

        // Nichts wurde gespeichert oder geändert.
        _layouts.All.Should().ContainSingle();
        saved.FontName.Should().Be("Arial");
        _layouts.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Entwurf_ohne_Bezeichnung_und_ohne_gespeichertes_Layout_hat_kein_Logo()
    {
        var handler = new PreviewPrintLayoutDraftHandler(_layouts, _renderer, _clock, TemplateUser.With(PrintLayoutPermissions.View));

        var result = await handler.Handle(Draft(name: ""), default);

        result.IsSuccess.Should().BeTrue();
        var document = _renderer.Documents.Should().ContainSingle().Subject;
        document.Title.Should().Be("Vorschau Drucklayout Entwurf");
        document.Letterhead!.Logo.Should().BeNull();
        _layouts.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Ungueltiger_Entwurf_wird_nicht_dargestellt()
    {
        var handler = new PreviewPrintLayoutDraftHandler(_layouts, _renderer, _clock, TemplateUser.With(PrintLayoutPermissions.View));

        RuleOf(await handler.Handle(Draft(marginTopMm: 2), default)).Should().Be(PrintLayout.MarginInvalidRule);
        (await handler.Handle(Draft(Guid.NewGuid()), default)).Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        _renderer.Documents.Should().BeEmpty();
    }

    [Fact]
    public void Validierung_des_Entwurfs_laesst_die_Bezeichnung_offen()
    {
        var validator = new PreviewPrintLayoutDraftValidator();

        validator.Validate(Draft(name: "")).IsValid.Should().BeTrue();
        validator.Validate(Draft(fontName: "Arial;")).Errors.Should().ContainSingle().Which.PropertyName.Should().Be("FontName");
        validator.Validate(Draft() with { Language = "es" }).IsValid.Should().BeFalse();
        validator.Validate(Draft() with { HeaderText = string.Concat(Enumerable.Repeat("<p>x</p>", 11)) })
            .Errors.Should().ContainSingle().Which.PropertyName.Should().Be("HeaderText");
    }

    [Fact]
    public async Task Vorschau_der_Vorlage_nimmt_ihr_wirksames_Layout()
    {
        var department = Guid.NewGuid();
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Firma", isDefault: true, fontName: "Verdana"));
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Bereich", departmentId: department, isDefault: true, fontName: "Tahoma"));
        var template = _templates.Seed(TemplateSamples.Settings(departmentId: department, body: new TemplateTexts("<p>[[BriefAnrede]]</p>")));
        var handler = new GetTemplatePreviewHandler(_templates, _layouts, _renderer, _clock, TemplateUser.With(TemplatePermissions.View));

        var result = await handler.Handle(new GetTemplatePreview(template.Id.Value, "en"), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.FileName.Should().Be("Vorschau Offerte Standard.pdf");
        var document = _renderer.Documents.Should().ContainSingle().Subject;
        document.ShouldBePrintable();
        document.Page.FontName.Should().Be("Tahoma");
        ((PrintRichText)document.Blocks[0]).RichText.Should().Be("<p>Dear Ms Sample</p>");
    }

    [Fact]
    public async Task Vorschau_einer_unbekannten_Vorlage_meldet_nicht_gefunden()
    {
        var handler = new GetTemplatePreviewHandler(_templates, _layouts, _renderer, _clock, TemplateUser.With(TemplatePermissions.View));

        (await handler.Handle(new GetTemplatePreview(Guid.NewGuid()), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Vorschau_eines_Vorlagenentwurfs_mit_gewaehltem_Layout()
    {
        var chosen = _layouts.Seed(PrintLayoutSamples.Settings(name: "Gewählt", fontName: "Cambria", marginBottomMm: 30));
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Firma", isDefault: true));
        var handler = new PreviewTemplateDraftHandler(_layouts, _renderer, _clock, TemplateUser.With(TemplatePermissions.View));

        var result = await handler.Handle(
            new PreviewTemplateDraft(
                null, "", "quotation", null, null, null, null, null, null,
                new TemplateTextsDto("<p>Entwurf [[OffertNummer]]</p>"), null, null, new TemplateTextsDto("Gruss"),
                chosen.Id.Value, "de"),
            default);

        result.IsSuccess.Should().BeTrue();
        var document = _renderer.Documents.Should().ContainSingle().Subject;
        document.ShouldBePrintable();
        document.Title.Should().Be("Vorschau Druckvorlage Entwurf");
        document.Page.FontName.Should().Be("Cambria");
        document.Page.MarginBottomMm.Should().Be(30);
        ((PrintRichText)document.Blocks[0]).RichText.Should().Be("<p>Entwurf Q-2026-0001</p>");
        document.Blocks.OfType<PrintSignature>().Single().Caption.Should().Be("Gruss");
        _templates.All.Should().BeEmpty("ein Entwurf wird nie gespeichert");
    }

    [Fact]
    public async Task Ungueltiger_Vorlagenentwurf_wird_nicht_dargestellt()
    {
        var handler = new PreviewTemplateDraftHandler(_layouts, _renderer, _clock, TemplateUser.With(TemplatePermissions.View));

        var result = await handler.Handle(
            new PreviewTemplateDraft(null, "Vorlage", "quotation", "a/b.lst", null, null, null, null, null, null, null, null, null, null),
            default);

        RuleOf(result).Should().Be(Template.FileNameInvalidRule);
        _renderer.Documents.Should().BeEmpty();
    }
}
