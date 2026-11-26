using FluentAssertions;
using Helios.Modules.Document.Application.PrintLayouts;
using Helios.Modules.Document.Application.Templates;
using Helios.Modules.Document.Domain.PrintLayouts;
using Helios.Modules.Document.Domain.Templates;
using Helios.Modules.Document.Tests.Templates;
using Helios.Modules.Document.Tests.TextDocuments;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Document.Tests.PrintLayouts;

public sealed class PrintLayoutHandlerTests
{
    private static readonly Guid Transport = Guid.NewGuid();
    private static readonly Guid Storage = Guid.NewGuid();

    private readonly InMemoryPrintLayoutRepository _layouts = new();
    private readonly InMemoryTemplateRepository _templates = new();
    private readonly InMemoryTextDocumentGroupRepository _textDocuments = new();

    private static TemplateUser Editor() =>
        TemplateUser.With(PrintLayoutPermissions.View, PrintLayoutPermissions.Edit, PrintLayoutPermissions.Delete);

    private static CreatePrintLayout CreateCommand(
        string name = "Brief",
        Guid? departmentId = null,
        bool isDefault = false,
        string logoPosition = PrintLayoutOptionCodes.Left,
        string addressWindow = PrintLayoutOptionCodes.Right,
        decimal marginTopMm = 20,
        string? headerText = "<p>Beispiel AG</p>",
        decimal fontSizePt = 10) =>
        new(departmentId, name, isDefault, logoPosition, 45, "Beispiel AG", headerText, "<p>Fuss</p>", marginTopMm, 20, 20, 25, addressWindow, "Arial", fontSizePt, true);

    private static UpdatePrintLayout UpdateCommand(
        PrintLayout layout,
        uint? version = null,
        string name = "Geändert",
        Guid? departmentId = null,
        bool isDefault = false) =>
        new(layout.Id.Value, version ?? layout.Version, departmentId, name, isDefault, "center", 60, "", "", "", 15, 15, 15, 15, "left", "Verdana", 11, false);

    private static string RuleOf(FluentResults.ResultBase result) =>
        (string)result.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>()
            .Subject.Metadata[BusinessRuleError.RuleMetadataKey];

    // ---- Liste und Einzelabruf -------------------------------------------

    [Fact]
    public async Task List_ohne_Leserecht_wird_abgelehnt()
    {
        var handler = new ListPrintLayoutsHandler(_layouts, TemplateUser.With(PrintLayoutPermissions.Edit));

        var result = await handler.Handle(new ListPrintLayouts(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    [Fact]
    public async Task List_sortiert_nach_Bezeichnung_laesst_Geloeschtes_weg_und_liefert_keine_Bildbytes()
    {
        var standard = _layouts.Seed(PrintLayoutSamples.Settings(name: "Standard", isDefault: true), TestImages.Png(width: 400, height: 120));
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Anhang"));
        _layouts.Remove(_layouts.Seed(PrintLayoutSamples.Settings(name: "Alt")));
        var handler = new ListPrintLayoutsHandler(_layouts, TemplateUser.With(PrintLayoutPermissions.View));

        var result = await handler.Handle(new ListPrintLayouts(), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Select(layout => layout.Name).Should().Equal("Anhang", "Standard");
        var dto = result.Value[1];
        dto.Id.Should().Be(standard.Id.Value);
        dto.IsDefault.Should().BeTrue();
        dto.HasLogo.Should().BeTrue();
        dto.LogoContentType.Should().Be("image/png");
        (dto.LogoPixelWidth, dto.LogoPixelHeight).Should().Be((400, 120));
        dto.LogoByteCount.Should().Be(standard.Logo!.Length);
        dto.LogoPosition.Should().Be("left");
        dto.AddressWindow.Should().Be("left");
        dto.FontName.Should().Be("Arial");
        dto.Version.Should().Be(standard.Version);
    }

    [Fact]
    public async Task Get_liefert_das_Layout_oder_nicht_gefunden()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings());
        var handler = new GetPrintLayoutHandler(_layouts, TemplateUser.With(PrintLayoutPermissions.View));

        (await handler.Handle(new GetPrintLayout(layout.Id.Value), default)).Value.Name.Should().Be("Standard");
        (await handler.Handle(new GetPrintLayout(Guid.NewGuid()), default)).Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Logo_wird_als_Datei_geliefert()
    {
        var png = TestImages.Png();
        var withLogo = _layouts.Seed(PrintLayoutSamples.Settings(name: "Mit"), png);
        var without = _layouts.Seed(PrintLayoutSamples.Settings(name: "Ohne"));
        var handler = new GetPrintLayoutLogoHandler(_layouts, TemplateUser.With(PrintLayoutPermissions.View));

        var result = await handler.Handle(new GetPrintLayoutLogo(withLogo.Id.Value), default);

        result.Value.ContentType.Should().Be("image/png");
        result.Value.Content.Should().Equal(png);
        (await handler.Handle(new GetPrintLayoutLogo(without.Id.Value), default)).Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        (await new GetPrintLayoutLogoHandler(_layouts, TemplateUser.With()).Handle(new GetPrintLayoutLogo(withLogo.Id.Value), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
    }

    // ---- Anlegen -----------------------------------------------------------

    [Fact]
    public async Task Create_ohne_Aenderungsrecht_wird_abgelehnt()
    {
        var handler = new CreatePrintLayoutHandler(_layouts, TemplateUser.With(PrintLayoutPermissions.View));

        var result = await handler.Handle(CreateCommand(), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        _layouts.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_legt_das_Layout_an()
    {
        var handler = new CreatePrintLayoutHandler(_layouts, Editor());

        var result = await handler.Handle(CreateCommand(name: "  Brief  ", departmentId: Transport, logoPosition: "right"), default);

        result.IsSuccess.Should().BeTrue();
        var layout = _layouts.All.Should().ContainSingle().Subject;
        layout.Id.Value.Should().Be(result.Value);
        layout.Name.Should().Be("Brief");
        layout.DepartmentId.Should().Be(Transport);
        layout.LogoPosition.Should().Be(PrintLayoutLogoPosition.Right);
        layout.AddressWindow.Should().Be(PrintLayoutAddressWindow.Right);
        layout.HasLogo.Should().BeFalse();
    }

    [Fact]
    public async Task Create_mit_unbekannter_Lage_wird_als_Regelverstoss_gemeldet()
    {
        var handler = new CreatePrintLayoutHandler(_layouts, Editor());

        RuleOf(await handler.Handle(CreateCommand(logoPosition: "oben"), default)).Should().Be(PrintLayout.LogoPositionInvalidRule);
        RuleOf(await handler.Handle(CreateCommand(addressWindow: "mitte"), default)).Should().Be(PrintLayout.AddressWindowInvalidRule);
    }

    [Fact]
    public async Task Create_meldet_Regeln_der_Domaene()
    {
        var handler = new CreatePrintLayoutHandler(_layouts, Editor());

        RuleOf(await handler.Handle(CreateCommand(marginTopMm: 80), default)).Should().Be(PrintLayout.MarginInvalidRule);
        RuleOf(await handler.Handle(CreateCommand(fontSizePt: 30), default)).Should().Be(PrintLayout.FontSizeInvalidRule);
        _layouts.All.Should().BeEmpty();
    }

    [Fact]
    public async Task Create_mit_gleicher_Bezeichnung_im_selben_Bereich_wird_abgelehnt()
    {
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Brief", departmentId: Transport));
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Firma"));
        var handler = new CreatePrintLayoutHandler(_layouts, Editor());

        (await handler.Handle(CreateCommand(name: "BRIEF", departmentId: Transport), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        (await handler.Handle(CreateCommand(name: "firma"), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();

        // Dieselbe Bezeichnung in einem anderen Bereich ist zulässig.
        (await handler.Handle(CreateCommand(name: "Brief", departmentId: Storage), default)).IsSuccess.Should().BeTrue();
        (await handler.Handle(CreateCommand(name: "Brief"), default)).IsSuccess.Should().BeTrue();
    }

    // ---- Vorgabe: höchstens eine je Bereich und eine für die Firma --------

    [Fact]
    public async Task Zweite_Vorgabe_im_selben_Bereich_wird_abgelehnt()
    {
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Transport", departmentId: Transport, isDefault: true));
        var handler = new CreatePrintLayoutHandler(_layouts, Editor());

        var result = await handler.Handle(CreateCommand(name: "Transport neu", departmentId: Transport, isDefault: true), default);

        RuleOf(result).Should().Be(PrintLayout.DefaultTakenRule);
        result.Errors[0].Message.Should().Contain("«Transport»");
        _layouts.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Zweite_Vorgabe_der_Firma_wird_abgelehnt()
    {
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Firma", isDefault: true));
        var handler = new CreatePrintLayoutHandler(_layouts, Editor());

        RuleOf(await handler.Handle(CreateCommand(name: "Firma 2", isDefault: true), default)).Should().Be(PrintLayout.DefaultTakenRule);
    }

    [Fact]
    public async Task Je_Bereich_und_fuer_die_Firma_darf_es_je_eine_Vorgabe_geben()
    {
        var handler = new CreatePrintLayoutHandler(_layouts, Editor());

        (await handler.Handle(CreateCommand(name: "Firma", isDefault: true), default)).IsSuccess.Should().BeTrue();
        (await handler.Handle(CreateCommand(name: "Transport", departmentId: Transport, isDefault: true), default)).IsSuccess.Should().BeTrue();
        (await handler.Handle(CreateCommand(name: "Lager", departmentId: Storage, isDefault: true), default)).IsSuccess.Should().BeTrue();
        // Ohne Vorgabe beliebig viele.
        (await handler.Handle(CreateCommand(name: "Transport 2", departmentId: Transport), default)).IsSuccess.Should().BeTrue();

        _layouts.All.Count(layout => layout.IsDefault).Should().Be(3);
    }

    [Fact]
    public async Task Geloeschte_Vorgabe_gibt_den_Platz_frei()
    {
        var old = _layouts.Seed(PrintLayoutSamples.Settings(name: "Alt", departmentId: Transport, isDefault: true));
        _layouts.Remove(old);
        var handler = new CreatePrintLayoutHandler(_layouts, Editor());

        (await handler.Handle(CreateCommand(name: "Neu", departmentId: Transport, isDefault: true), default)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Update_der_eigenen_Vorgabe_ist_zulaessig_eine_fremde_nicht()
    {
        var current = _layouts.Seed(PrintLayoutSamples.Settings(name: "Transport", departmentId: Transport, isDefault: true));
        var other = _layouts.Seed(PrintLayoutSamples.Settings(name: "Transport 2", departmentId: Transport));
        var handler = new UpdatePrintLayoutHandler(_layouts, Editor());

        (await handler.Handle(UpdateCommand(current, name: "Transport", departmentId: Transport, isDefault: true), default)).IsSuccess.Should().BeTrue();

        RuleOf(await handler.Handle(UpdateCommand(other, name: "Transport 2", departmentId: Transport, isDefault: true), default))
            .Should().Be(PrintLayout.DefaultTakenRule);
        other.IsDefault.Should().BeFalse();
    }

    [Fact]
    public async Task Vorgabe_beim_Wechsel_in_einen_anderen_Bereich_wird_dort_geprueft()
    {
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Lager", departmentId: Storage, isDefault: true));
        var transport = _layouts.Seed(PrintLayoutSamples.Settings(name: "Transport", departmentId: Transport, isDefault: true));
        var handler = new UpdatePrintLayoutHandler(_layouts, Editor());

        RuleOf(await handler.Handle(UpdateCommand(transport, name: "Transport", departmentId: Storage, isDefault: true), default))
            .Should().Be(PrintLayout.DefaultTakenRule);
        transport.DepartmentId.Should().Be(Transport);
    }

    // ---- Ändern und Löschen ------------------------------------------------

    [Fact]
    public async Task Update_aendert_alle_Angaben_und_behaelt_das_Logo()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings(), TestImages.Png());
        var handler = new UpdatePrintLayoutHandler(_layouts, Editor());

        var result = await handler.Handle(UpdateCommand(layout, name: "Geändert", departmentId: Storage), default);

        result.IsSuccess.Should().BeTrue();
        _layouts.Updates.Should().Be(1);
        layout.Name.Should().Be("Geändert");
        layout.DepartmentId.Should().Be(Storage);
        layout.LogoPosition.Should().Be(PrintLayoutLogoPosition.Center);
        layout.LogoWidthMm.Should().Be(60);
        layout.MarginLeftMm.Should().Be(15);
        layout.FontName.Should().Be("Verdana");
        layout.FontSizePt.Should().Be(11);
        layout.ShowPageNumbers.Should().BeFalse();
        layout.HeaderText.Should().BeEmpty();
        layout.HasLogo.Should().BeTrue();
    }

    [Fact]
    public async Task Update_mit_veralteter_Version_ist_ein_Konflikt()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings());
        var handler = new UpdatePrintLayoutHandler(_layouts, Editor());

        var result = await handler.Handle(UpdateCommand(layout, version: layout.Version + 1), default);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        layout.Name.Should().Be("Standard");
    }

    [Fact]
    public async Task Update_eines_unbekannten_Layouts_meldet_nicht_gefunden()
    {
        var handler = new UpdatePrintLayoutHandler(_layouts, Editor());
        var ghost = PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings());

        (await handler.Handle(UpdateCommand(ghost), default)).Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
    }

    [Fact]
    public async Task Delete_verlangt_das_Loeschrecht()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings());
        var handler = new DeletePrintLayoutHandler(_layouts, _templates, TemplateUser.With(PrintLayoutPermissions.View, PrintLayoutPermissions.Edit));

        (await handler.Handle(new DeletePrintLayout(layout.Id.Value, layout.Version), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        layout.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_loescht_weich()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings());
        var handler = new DeletePrintLayoutHandler(_layouts, _templates, Editor());

        (await handler.Handle(new DeletePrintLayout(layout.Id.Value, layout.Version), default)).IsSuccess.Should().BeTrue();

        layout.IsDeleted.Should().BeTrue();
        _layouts.All.Should().ContainSingle();
    }

    [Fact]
    public async Task Delete_eines_verwendeten_Layouts_wird_abgelehnt()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings());
        _templates.Seed(TemplateSamples.Settings(name: "Offerte Standard") with { PrintLayoutId = layout.Id.Value });
        var handler = new DeletePrintLayoutHandler(_layouts, _templates, Editor());

        var result = await handler.Handle(new DeletePrintLayout(layout.Id.Value, layout.Version), default);

        RuleOf(result).Should().Be(PrintLayout.InUseRule);
        result.Errors[0].Message.Should().Contain("«Offerte Standard»");
        layout.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public async Task Delete_mit_veralteter_Version_ist_ein_Konflikt()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings());
        var handler = new DeletePrintLayoutHandler(_layouts, _templates, Editor());

        (await handler.Handle(new DeletePrintLayout(layout.Id.Value, layout.Version + 1), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
    }

    // ---- Logo ---------------------------------------------------------------

    [Fact]
    public async Task Logo_hochladen_und_entfernen()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings());
        var jpeg = TestImages.Jpeg(width: 800, height: 240);

        (await new SetPrintLayoutLogoHandler(_layouts, Editor()).Handle(new SetPrintLayoutLogo(layout.Id.Value, layout.Version, jpeg), default))
            .IsSuccess.Should().BeTrue();

        layout.LogoContentType.Should().Be("image/jpeg");
        (layout.LogoPixelWidth, layout.LogoPixelHeight).Should().Be((800, 240));

        (await new RemovePrintLayoutLogoHandler(_layouts, Editor()).Handle(new RemovePrintLayoutLogo(layout.Id.Value, layout.Version), default))
            .IsSuccess.Should().BeTrue();

        layout.HasLogo.Should().BeFalse();
        _layouts.Updates.Should().Be(2);
    }

    [Fact]
    public async Task Kaputtes_oder_fehlendes_Logo_wird_als_Regelverstoss_gemeldet()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings(), TestImages.Png());
        var handler = new SetPrintLayoutLogoHandler(_layouts, Editor());

        RuleOf(await handler.Handle(new SetPrintLayoutLogo(layout.Id.Value, layout.Version, TestImages.PngWithBrokenChecksum()), default))
            .Should().Be(PrintLayoutLogoImage.DamagedRule);
        RuleOf(await handler.Handle(new SetPrintLayoutLogo(layout.Id.Value, layout.Version, null), default))
            .Should().Be(PrintLayoutLogoImage.EmptyRule);
        RuleOf(await handler.Handle(new SetPrintLayoutLogo(layout.Id.Value, layout.Version, "GIF89a"u8.ToArray()), default))
            .Should().Be(PrintLayoutLogoImage.FormatInvalidRule);

        layout.HasLogo.Should().BeTrue("ein abgelehntes Bild ersetzt das bisherige nicht");
        _layouts.Updates.Should().Be(0);
    }

    [Fact]
    public async Task Logo_verlangt_Aenderungsrecht_und_aktuelle_Version()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings());
        var png = TestImages.Png();

        (await new SetPrintLayoutLogoHandler(_layouts, TemplateUser.With(PrintLayoutPermissions.View)).Handle(new SetPrintLayoutLogo(layout.Id.Value, layout.Version, png), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<ForbiddenError>();
        (await new SetPrintLayoutLogoHandler(_layouts, Editor()).Handle(new SetPrintLayoutLogo(layout.Id.Value, layout.Version + 1, png), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
        (await new RemovePrintLayoutLogoHandler(_layouts, Editor()).Handle(new RemovePrintLayoutLogo(layout.Id.Value, layout.Version + 1), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
    }

    // ---- Auswahl für die Druckvorlage --------------------------------------

    [Fact]
    public async Task Options_verlangen_nur_eine_Anmeldung_und_filtern_nach_Bereich()
    {
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Firma", isDefault: true));
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Transport", departmentId: Transport));
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Lager", departmentId: Storage));
        var handler = new ListPrintLayoutOptionsHandler(_layouts, TemplateUser.With());

        (await handler.Handle(new ListPrintLayoutOptions(), default)).Value.Select(option => option.Name)
            .Should().Equal("Firma", "Lager", "Transport");
        var transport = await handler.Handle(new ListPrintLayoutOptions(Transport), default);
        transport.Value.Select(option => option.Name).Should().Equal("Firma", "Transport");
        transport.Value[0].IsDefault.Should().BeTrue();

        (await new ListPrintLayoutOptionsHandler(_layouts, TemplateUser.Anonymous()).Handle(new ListPrintLayoutOptions(), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    // ---- Wirksames Layout: Vorlage → Bereich → Firma → eingebaut ---------

    [Fact]
    public async Task Wirksam_ist_zuerst_das_Layout_der_Vorlage()
    {
        var chosen = _layouts.Seed(PrintLayoutSamples.Settings(name: "Gewählt", fontName: "Verdana"));
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Transport", departmentId: Transport, isDefault: true));
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Firma", isDefault: true));
        var template = _templates.Seed(TemplateSamples.Settings(departmentId: Transport) with { PrintLayoutId = chosen.Id.Value });

        var result = await EffectiveHandler().Handle(new GetEffectivePrintLayout(template.Id.Value), default);

        result.Value.LayoutId.Should().Be(chosen.Id.Value);
        result.Value.Source.Should().Be(PrintLayoutSources.Template);
        result.Value.Page.FontName.Should().Be("Verdana");
    }

    [Fact]
    public async Task Ohne_Layout_an_der_Vorlage_gilt_die_Vorgabe_ihres_Bereichs()
    {
        var transport = _layouts.Seed(PrintLayoutSamples.Settings(name: "Transport", departmentId: Transport, isDefault: true));
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Firma", isDefault: true));
        var template = _templates.Seed(TemplateSamples.Settings(departmentId: Transport));

        var result = await EffectiveHandler().Handle(new GetEffectivePrintLayout(template.Id.Value), default);

        result.Value.LayoutId.Should().Be(transport.Id.Value);
        result.Value.Source.Should().Be(PrintLayoutSources.Department);
    }

    [Fact]
    public async Task Der_Bereich_des_Dokuments_geht_dem_Bereich_der_Vorlage_vor()
    {
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Transport", departmentId: Transport, isDefault: true));
        var storage = _layouts.Seed(PrintLayoutSamples.Settings(name: "Lager", departmentId: Storage, isDefault: true));
        var template = _templates.Seed(TemplateSamples.Settings(departmentId: null));

        var result = await EffectiveHandler().Handle(new GetEffectivePrintLayout(template.Id.Value, Storage), default);

        result.Value.LayoutId.Should().Be(storage.Id.Value);
    }

    [Fact]
    public async Task Ohne_Vorgabe_des_Bereichs_gilt_die_Vorgabe_der_Firma()
    {
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Lager", departmentId: Storage, isDefault: true));
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Transport ohne Vorgabe", departmentId: Transport));
        var company = _layouts.Seed(PrintLayoutSamples.Settings(name: "Firma", isDefault: true));

        var result = await EffectiveHandler().Handle(new GetEffectivePrintLayout(DepartmentId: Transport), default);

        result.Value.LayoutId.Should().Be(company.Id.Value);
        result.Value.Source.Should().Be(PrintLayoutSources.Company);
        result.Value.Name.Should().Be("Firma");
    }

    [Fact]
    public async Task Ohne_jedes_Layout_gilt_die_eingebaute_Vorgabe()
    {
        _layouts.Seed(PrintLayoutSamples.Settings(name: "Kein Vorgabe"));

        var result = await EffectiveHandler().Handle(new GetEffectivePrintLayout(), default);

        result.Value.LayoutId.Should().BeNull();
        result.Value.Source.Should().Be(PrintLayoutSources.BuiltIn);
        result.Value.Page.Should().Be(PrintPageSetup.A4Portrait);
        result.Value.Letterhead.ShowPageNumbers.Should().BeTrue();
        result.Value.Letterhead.Logo.Should().BeNull();
        result.Value.FooterRichText.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_geloeschtes_Layout_der_Vorlage_wird_uebergangen()
    {
        var chosen = _layouts.Seed(PrintLayoutSamples.Settings(name: "Gewählt"));
        var company = _layouts.Seed(PrintLayoutSamples.Settings(name: "Firma", isDefault: true));
        var template = _templates.Seed(TemplateSamples.Settings() with { PrintLayoutId = chosen.Id.Value });
        _layouts.Remove(chosen);

        var result = await EffectiveHandler().Handle(new GetEffectivePrintLayout(template.Id.Value), default);

        result.Value.LayoutId.Should().Be(company.Id.Value);
        result.Value.Source.Should().Be(PrintLayoutSources.Company);
    }

    [Fact]
    public async Task Wirksames_Layout_liefert_die_fertigen_Teile_des_Druckdokuments()
    {
        var png = TestImages.Png(width: 500, height: 100);
        var layout = _layouts.Seed(
            PrintLayoutSamples.Settings(
                name: "Firma",
                isDefault: true,
                logoPosition: PrintLayoutLogoPosition.Right,
                logoWidthMm: 50,
                senderLine: "Beispiel AG, 8000 Zürich",
                headerText: "<p>Kopf</p>",
                footerText: "<p>Fuss</p>",
                marginTopMm: 15,
                marginRightMm: 18,
                marginBottomMm: 22,
                marginLeftMm: 24.5m,
                addressWindow: PrintLayoutAddressWindow.Right,
                fontName: "Calibri",
                fontSizePt: 10.5m,
                showPageNumbers: false),
            png);

        var parts = (await EffectiveHandler().Handle(new GetEffectivePrintLayout(), default)).Value;

        parts.Page.Should().Be(new PrintPageSetup(210, 297, 15, 18, 22, 24.5, "Calibri", 10.5) { AddressWindowSide = PrintAddressWindowSide.Right });
        parts.Letterhead.LogoPosition.Should().Be(PrintLogoPosition.Right);
        parts.Letterhead.LogoWidthMm.Should().Be(50);
        parts.Letterhead.SenderLine.Should().Be("Beispiel AG, 8000 Zürich");
        parts.Letterhead.HeaderRichText.Should().Be("<p>Kopf</p>");
        parts.Letterhead.FooterRichText.Should().Be("<p>Fuss</p>");
        parts.FooterRichText.Should().Be("<p>Fuss</p>");
        parts.Letterhead.ShowPageNumbers.Should().BeFalse();
        parts.Letterhead.Logo!.ContentType.Should().Be("image/png");
        parts.Letterhead.Logo.Content.Should().Equal(png);
        parts.Letterhead.Logo.Content.Should().NotBeSameAs(layout.Logo!, "der Druck erhält eine Kopie");

        var document = parts.ApplyTo(new PrintDocument { Title = "Offerte 1" });
        document.Page.Should().Be(parts.Page);
        document.Letterhead.Should().Be(parts.Letterhead);
        document.Title.Should().Be("Offerte 1");
    }

    [Fact]
    public async Task Wirksames_Layout_einer_unbekannten_Vorlage_meldet_nicht_gefunden()
    {
        (await EffectiveHandler().Handle(new GetEffectivePrintLayout(Guid.NewGuid()), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<NotFoundError>();
        (await new GetEffectivePrintLayoutHandler(_layouts, _templates, TemplateUser.Anonymous()).Handle(new GetEffectivePrintLayout(), default))
            .Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    // ---- Druckvorlage: Verweis auf das Drucklayout -------------------------

    [Fact]
    public async Task Vorlage_speichert_ein_vorhandenes_Layout()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings());
        var handler = new CreateTemplateHandler(_templates, _textDocuments, TemplateUser.Editor(), _layouts);

        var result = await handler.Handle(TemplateCommand(layout.Id.Value), default);

        result.IsSuccess.Should().BeTrue();
        _templates.All.Should().ContainSingle().Which.PrintLayoutId.Should().Be(layout.Id.Value);
        (await new GetTemplateHandler(_templates, TemplateUser.Editor()).Handle(new GetTemplate(result.Value), default))
            .Value.PrintLayoutId.Should().Be(layout.Id.Value);
    }

    [Fact]
    public async Task Vorlage_mit_unbekanntem_oder_geloeschtem_Layout_wird_abgelehnt()
    {
        var deleted = _layouts.Seed(PrintLayoutSamples.Settings());
        _layouts.Remove(deleted);
        var handler = new CreateTemplateHandler(_templates, _textDocuments, TemplateUser.Editor(), _layouts);

        RuleOf(await handler.Handle(TemplateCommand(Guid.NewGuid()), default)).Should().Be(Template.PrintLayoutNotFoundRule);
        RuleOf(await handler.Handle(TemplateCommand(deleted.Id.Value), default)).Should().Be(Template.PrintLayoutNotFoundRule);

        // Ohne Zugriff auf die Layouts (bisheriger Aufruf) lässt sich keines neu wählen; ohne Layout geht es wie bisher.
        var legacy = new CreateTemplateHandler(_templates, _textDocuments, TemplateUser.Editor());
        RuleOf(await legacy.Handle(TemplateCommand(Guid.NewGuid()), default)).Should().Be(Template.PrintLayoutNotFoundRule);
        (await legacy.Handle(TemplateCommand(null), default)).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task Unveraenderter_Verweis_auf_ein_geloeschtes_Layout_bleibt_beim_Speichern_stehen()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings());
        var template = _templates.Seed(TemplateSamples.Settings() with { PrintLayoutId = layout.Id.Value });
        _layouts.Remove(layout);
        var handler = new UpdateTemplateHandler(_templates, _textDocuments, TemplateUser.Editor(), _layouts);

        var result = await handler.Handle(
            new UpdateTemplate(template.Id.Value, template.Version, null, "Neu", "quotation", null, null, null, null, null, null, null, null, null, null, layout.Id.Value),
            default);

        result.IsSuccess.Should().BeTrue();
        template.PrintLayoutId.Should().Be(layout.Id.Value);
        template.Name.Should().Be("Neu");
    }

    [Fact]
    public async Task Leeren_des_Verweises_ist_immer_zulaessig()
    {
        var layout = _layouts.Seed(PrintLayoutSamples.Settings());
        var template = _templates.Seed(TemplateSamples.Settings() with { PrintLayoutId = layout.Id.Value });
        var handler = new UpdateTemplateHandler(_templates, _textDocuments, TemplateUser.Editor());

        var result = await handler.Handle(
            new UpdateTemplate(template.Id.Value, template.Version, null, "Offerte Standard", "quotation", null, null, null, null, null, null, null, null, null, null),
            default);

        result.IsSuccess.Should().BeTrue();
        template.PrintLayoutId.Should().BeNull();
    }

    [Fact]
    public void Validierung_der_Vorlage_lehnt_die_leere_Id_des_Layouts_ab()
    {
        var validation = new CreateTemplateValidator().Validate(TemplateCommand(Guid.Empty));

        validation.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(nameof(CreateTemplate.PrintLayoutId));
    }

    private static CreateTemplate TemplateCommand(Guid? printLayoutId) =>
        new(null, "Offerte " + Guid.NewGuid().ToString("N")[..6], "quotation", "Offerte.lst", null, null, null, null, null, null, null, null, null, printLayoutId);

    private GetEffectivePrintLayoutHandler EffectiveHandler() => new(_layouts, _templates, TemplateUser.With());
}
