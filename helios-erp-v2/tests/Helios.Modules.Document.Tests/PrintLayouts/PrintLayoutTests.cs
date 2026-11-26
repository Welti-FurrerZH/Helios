using FluentAssertions;
using Helios.Modules.Document.Domain.PrintLayouts;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Document.Tests.PrintLayouts;

public sealed class PrintLayoutTests
{
    private static PrintLayout NewLayout() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings());

    private static string RuleOf(Func<PrintLayout> act) =>
        act.Should().Throw<BusinessRuleViolationException>().Which.Rule;

    private static string RuleOf(Action act) =>
        act.Should().Throw<BusinessRuleViolationException>().Which.Rule;

    /// <summary>Formatierter Text mit so vielen Absätzen.</summary>
    private static string Paragraphs(int count, string text = "Zeile") =>
        string.Concat(Enumerable.Range(1, count).Select(index => $"<p>{text} {index}</p>"));

    [Fact]
    public void Create_uebernimmt_die_Angaben_und_bereinigt_sie()
    {
        var department = Guid.NewGuid();

        var layout = PrintLayout.Create(
            PrintLayoutId.New(),
            PrintLayoutSamples.Settings(
                name: "  Brief \n Transport  ",
                departmentId: department,
                isDefault: true,
                logoPosition: PrintLayoutLogoPosition.Right,
                logoWidthMm: 52.5m,
                senderLine: "  Beispiel AG \n Beispielweg 1  ",
                headerText: "Beispiel AG",
                footerText: "<div>Fuss <b>fett</b></div><script>alert(1)</script>",
                marginTopMm: 15,
                marginRightMm: 18.5m,
                marginBottomMm: 22,
                marginLeftMm: 24,
                addressWindow: PrintLayoutAddressWindow.Right,
                fontName: "  Times   New Roman ",
                fontSizePt: 10.5m,
                showPageNumbers: false));

        layout.DepartmentId.Should().Be(department);
        layout.Name.Should().Be("Brief Transport");
        layout.NameKey.Should().Be("BRIEF TRANSPORT");
        layout.IsDefault.Should().BeTrue();
        layout.LogoPosition.Should().Be(PrintLayoutLogoPosition.Right);
        layout.LogoWidthMm.Should().Be(52.5m);
        layout.SenderLine.Should().Be("Beispiel AG Beispielweg 1");
        // Reiner Text wird ein Absatz; fremdes HTML wird bereinigt.
        layout.HeaderText.Should().Be("<p>Beispiel AG</p>");
        layout.FooterText.Should().Be("<p>Fuss <strong>fett</strong></p>");
        layout.MarginTopMm.Should().Be(15);
        layout.MarginRightMm.Should().Be(18.5m);
        layout.MarginBottomMm.Should().Be(22);
        layout.MarginLeftMm.Should().Be(24);
        layout.AddressWindow.Should().Be(PrintLayoutAddressWindow.Right);
        layout.FontName.Should().Be("Times New Roman");
        layout.FontSizePt.Should().Be(10.5m);
        layout.ShowPageNumbers.Should().BeFalse();
        layout.HasLogo.Should().BeFalse();
        layout.Logo.Should().BeNull();
        layout.LogoContentType.Should().BeEmpty();
        layout.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Standard_entspricht_der_eingebauten_Vorgabe()
    {
        var layout = PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSettings.Standard("Firma", isDefault: true));

        layout.DepartmentId.Should().BeNull();
        layout.IsDefault.Should().BeTrue();
        (layout.MarginTopMm, layout.MarginRightMm, layout.MarginBottomMm, layout.MarginLeftMm).Should().Be((20m, 20m, 20m, 25m));
        layout.FontName.Should().Be("Arial");
        layout.FontSizePt.Should().Be(10);
        layout.LogoWidthMm.Should().Be(45);
        layout.ShowPageNumbers.Should().BeTrue();
        layout.HeaderText.Should().BeEmpty();
        layout.FooterText.Should().BeEmpty();
    }

    [Fact]
    public void Text_ohne_sichtbares_Zeichen_wird_leer()
    {
        var layout = PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(headerText: "<p> </p><p></p>", footerText: null));

        layout.HeaderText.Should().BeEmpty();
        layout.FooterText.Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n ")]
    public void Ohne_Bezeichnung_wird_abgelehnt(string? name)
    {
        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(name: name)))
            .Should().Be(PrintLayout.NameRequiredRule);
    }

    [Fact]
    public void Zu_lange_Bezeichnung_wird_abgelehnt()
    {
        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(name: new string('A', PrintLayout.NameMaxLength + 1))))
            .Should().Be(PrintLayout.NameTooLongRule);
    }

    [Fact]
    public void Leere_Id_des_Bereichs_wird_abgelehnt()
    {
        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(departmentId: Guid.Empty)))
            .Should().Be(PrintLayout.ReferenceInvalidRule);
    }

    [Fact]
    public void Unbekannte_Lage_von_Logo_und_Adressfenster_wird_abgelehnt()
    {
        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(logoPosition: (PrintLayoutLogoPosition)7)))
            .Should().Be(PrintLayout.LogoPositionInvalidRule);
        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(addressWindow: (PrintLayoutAddressWindow)3)))
            .Should().Be(PrintLayout.AddressWindowInvalidRule);
    }

    [Theory]
    [InlineData(4.9)]
    [InlineData(60.1)]
    [InlineData(20.25)]
    [InlineData(-1)]
    public void Rand_ausserhalb_der_Grenzen_wird_abgelehnt(double margin)
    {
        var value = (decimal)margin;
        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(marginTopMm: value))).Should().Be(PrintLayout.MarginInvalidRule);
        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(marginRightMm: value))).Should().Be(PrintLayout.MarginInvalidRule);
        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(marginBottomMm: value))).Should().Be(PrintLayout.MarginInvalidRule);
        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(marginLeftMm: value))).Should().Be(PrintLayout.MarginInvalidRule);
    }

    [Fact]
    public void Raender_an_den_Grenzen_sind_zulaessig()
    {
        var layout = PrintLayout.Create(
            PrintLayoutId.New(),
            PrintLayoutSamples.Settings(marginTopMm: 5, marginRightMm: 60, marginBottomMm: 5, marginLeftMm: 60));

        // Auch mit den grössten Rändern bleiben 90 mm Breite und 287 mm Höhe – mehr, als der Druck verlangt.
        (PrintLayout.PageWidthMm - layout.MarginLeftMm - layout.MarginRightMm).Should().Be(90);
    }

    [Theory]
    [InlineData(9.9)]
    [InlineData(150.5)]
    [InlineData(45.25)]
    public void Breite_des_Logos_ausserhalb_der_Grenzen_wird_abgelehnt(double width)
    {
        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(logoWidthMm: (decimal)width)))
            .Should().Be(PrintLayout.LogoWidthInvalidRule);
    }

    [Theory]
    [InlineData(6.5)]
    [InlineData(16.5)]
    [InlineData(10.3)]
    [InlineData(0)]
    public void Ungueltige_Schriftgroesse_wird_abgelehnt(double size)
    {
        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(fontSizePt: (decimal)size)))
            .Should().Be(PrintLayout.FontSizeInvalidRule);
    }

    [Theory]
    [InlineData(null, PrintLayout.FontNameRequiredRule)]
    [InlineData("  ", PrintLayout.FontNameRequiredRule)]
    [InlineData("Arial;Bold", PrintLayout.FontNameInvalidRule)]
    [InlineData("<script>", PrintLayout.FontNameInvalidRule)]
    public void Ungueltige_Schrift_wird_abgelehnt(string? fontName, string rule)
    {
        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(fontName: fontName))).Should().Be(rule);
    }

    [Fact]
    public void Zu_langer_Name_der_Schrift_wird_abgelehnt()
    {
        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(fontName: new string('A', PrintLayout.FontNameMaxLength + 1))))
            .Should().Be(PrintLayout.FontNameInvalidRule);
    }

    [Fact]
    public void Zu_lange_Absenderzeile_wird_abgelehnt()
    {
        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(senderLine: new string('x', PrintLayout.SenderLineMaxLength + 1))))
            .Should().Be(PrintLayout.SenderLineTooLongRule);
    }

    [Fact]
    public void Kopftext_hat_hoechstens_zehn_Zeilen()
    {
        PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(headerText: Paragraphs(PrintLayout.HeaderTextMaxLines)))
            .HeaderText.Should().NotBeEmpty();

        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(headerText: Paragraphs(PrintLayout.HeaderTextMaxLines + 1))))
            .Should().Be(PrintLayout.HeaderTextTooLongRule);
    }

    [Fact]
    public void Zeilenumbrueche_und_Listen_zaehlen_als_Zeilen()
    {
        // «a», «b», «• c», «• d»: Das Zeichen der Aufzählung zählt mit.
        PrintLayout.MeasureText("<p>a<br>b</p><ul><li>c</li><li>d</li></ul>").Should().Be((8, 4));
        PrintLayout.MeasureText("").Should().Be((0, 0));

        // Leere Absätze bestehen aus wenigen Zeichen, nehmen auf dem Papier aber je eine Zeile ein.
        RuleOf(() => PrintLayout.Create(
                PrintLayoutId.New(),
                PrintLayoutSamples.Settings(footerText: "<p>Fuss</p>" + string.Concat(Enumerable.Repeat("<p></p>", 6)) + "<p>Ende</p>")))
            .Should().Be(PrintLayout.FooterTextTooLongRule);
    }

    [Fact]
    public void Kopftext_mit_zu_vielen_Zeichen_wird_abgelehnt()
    {
        var text = $"<p>{new string('x', PrintLayout.HeaderTextMaxCharacters + 1)}</p>";

        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(headerText: text)))
            .Should().Be(PrintLayout.HeaderTextTooLongRule);
    }

    [Fact]
    public void Fusstext_mit_zu_viel_Formatierung_wird_abgelehnt()
    {
        // 300 sichtbare Zeichen, aber jedes einzeln fett, kursiv und unterstrichen: über 3000 Zeichen gespeichert.
        var text = "<p>" + string.Concat(Enumerable.Repeat("<strong><em><u>x</u></em></strong> ", 150)) + "</p>";

        RuleOf(() => PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(footerText: text)))
            .Should().Be(PrintLayout.FooterTextTooLongRule);
    }

    [Fact]
    public void Abgelehnte_Aenderung_laesst_das_Layout_unberuehrt()
    {
        var layout = NewLayout();
        var before = layout.GetSettings();

        RuleOf(() => layout.Change(PrintLayoutSamples.Settings(name: "Neu", fontSizePt: 99)))
            .Should().Be(PrintLayout.FontSizeInvalidRule);

        layout.GetSettings().Should().Be(before);
    }

    [Fact]
    public void GetSettings_ergibt_mit_Change_denselben_Stand()
    {
        var layout = PrintLayout.Create(PrintLayoutId.New(), PrintLayoutSamples.Settings(departmentId: Guid.NewGuid(), isDefault: true));
        var settings = layout.GetSettings();

        layout.Change(settings);

        layout.GetSettings().Should().Be(settings);
    }

    [Fact]
    public void Logo_ersetzen_und_entfernen()
    {
        var layout = NewLayout();
        var png = TestImages.Png(width: 300, height: 100);

        var info = layout.ReplaceLogo(png);

        info.Should().Be(new PrintLayoutLogoInfo("image/png", 300, 100));
        layout.HasLogo.Should().BeTrue();
        layout.Logo.Should().Equal(png);
        layout.Logo.Should().NotBeSameAs(png, "das Layout hält eine eigene Kopie");
        layout.LogoContentType.Should().Be("image/png");
        (layout.LogoPixelWidth, layout.LogoPixelHeight).Should().Be((300, 100));

        layout.RemoveLogo();

        layout.HasLogo.Should().BeFalse();
        layout.Logo.Should().BeNull();
        layout.LogoContentType.Should().BeEmpty();
        (layout.LogoPixelWidth, layout.LogoPixelHeight).Should().Be((0, 0));
    }

    [Fact]
    public void Abgelehntes_Logo_laesst_das_bisherige_stehen()
    {
        var layout = NewLayout();
        var jpeg = TestImages.Jpeg(width: 640, height: 200);
        layout.ReplaceLogo(jpeg);

        RuleOf(() => layout.ReplaceLogo([0x47, 0x49, 0x46, 0x38, 0x39, 0x61])).Should().Be(PrintLayoutLogoImage.FormatInvalidRule);

        layout.Logo.Should().Equal(jpeg);
        layout.LogoContentType.Should().Be("image/jpeg");
        (layout.LogoPixelWidth, layout.LogoPixelHeight).Should().Be((640, 200));
    }

    [Fact]
    public void Aenderung_der_Angaben_behaelt_das_Logo()
    {
        var layout = NewLayout();
        layout.ReplaceLogo(TestImages.Png());

        layout.Change(PrintLayoutSamples.Settings(name: "Anders", logoPosition: PrintLayoutLogoPosition.Center));

        layout.HasLogo.Should().BeTrue();
        layout.Name.Should().Be("Anders");
    }

    [Theory]
    [InlineData("left", PrintLayoutLogoPosition.Left)]
    [InlineData("center", PrintLayoutLogoPosition.Center)]
    [InlineData("right", PrintLayoutLogoPosition.Right)]
    public void Lage_des_Logos_hat_eine_feste_Schreibweise(string code, PrintLayoutLogoPosition position)
    {
        PrintLayoutOptionCodes.TryParseLogoPosition(code, out var parsed).Should().BeTrue();
        parsed.Should().Be(position);
        position.ToCode().Should().Be(code);
    }

    [Fact]
    public void Unbekannte_Schreibweisen_werden_nicht_erkannt()
    {
        PrintLayoutOptionCodes.TryParseLogoPosition("Left", out _).Should().BeFalse();
        PrintLayoutOptionCodes.TryParseAddressWindow("center", out _).Should().BeFalse();
        PrintLayoutOptionCodes.TryParseAddressWindow(null, out _).Should().BeFalse();
        PrintLayoutOptionCodes.TryParseAddressWindow("right", out var window).Should().BeTrue();
        window.Should().Be(PrintLayoutAddressWindow.Right);
    }
}
