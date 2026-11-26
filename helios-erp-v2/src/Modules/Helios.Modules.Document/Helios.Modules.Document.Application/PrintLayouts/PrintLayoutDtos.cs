using Helios.Modules.Document.Domain.PrintLayouts;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Document.Application.PrintLayouts;

/// <summary>Drucklayout, wie die Maske «Drucklayout» es zeigt (ohne die Bytes des Logos).</summary>
/// <remarks>
/// <c>DepartmentId</c>: Bereich oder <c>null</c> für alle Bereiche. <c>LogoPosition</c>:
/// <c>left</c>, <c>center</c> oder <c>right</c>; <c>AddressWindow</c>: <c>left</c> oder <c>right</c>.
/// <c>HeaderText</c> und <c>FooterText</c> sind formatierter Text. Das Logo selbst liefert
/// <c>GetPrintLayoutLogo</c>. Masse in Millimetern, Schrift in Punkt. <c>Version</c>: Versionsmarke
/// für die Erkennung gleichzeitiger Änderungen.
/// </remarks>
public sealed record PrintLayoutDto(
    Guid Id,
    Guid? DepartmentId,
    string Name,
    bool IsDefault,
    bool HasLogo,
    string LogoContentType,
    int LogoPixelWidth,
    int LogoPixelHeight,
    int LogoByteCount,
    string LogoPosition,
    decimal LogoWidthMm,
    string SenderLine,
    string HeaderText,
    string FooterText,
    decimal MarginTopMm,
    decimal MarginRightMm,
    decimal MarginBottomMm,
    decimal MarginLeftMm,
    string AddressWindow,
    string FontName,
    decimal FontSizePt,
    bool ShowPageNumbers,
    uint Version);

/// <summary>Drucklayout für die Auswahl in anderen Masken (Druckvorlage).</summary>
public sealed record PrintLayoutOptionDto(Guid Id, Guid? DepartmentId, string Name, bool IsDefault, bool HasLogo);

/// <summary>Das Logo eines Layouts als Datei.</summary>
/// <param name="Content">Die Bytes (PNG oder JPEG, geprüft).</param>
/// <param name="ContentType"><c>image/png</c> oder <c>image/jpeg</c>.</param>
public sealed record PrintLayoutLogoFileDto(byte[] Content, string ContentType);

/// <summary>Ein erzeugtes PDF der Vorschau.</summary>
/// <param name="Content">Die Bytes der PDF-Datei.</param>
/// <param name="PageCount">Anzahl Seiten.</param>
/// <param name="FileName">Vorgeschlagener Dateiname, ohne Zeichen, die ein Dateiname nicht enthalten darf.</param>
public sealed record PrintPreviewDto(byte[] Content, int PageCount, string FileName);

/// <summary>Woher das wirksame Drucklayout stammt.</summary>
public static class PrintLayoutSources
{
    /// <summary>Das Layout, das die Druckvorlage nennt.</summary>
    public const string Template = "template";

    /// <summary>Die Vorgabe des Bereichs.</summary>
    public const string Department = "department";

    /// <summary>Die Vorgabe der Firma (Layout ohne Bereich).</summary>
    public const string Company = "company";

    /// <summary>Kein Layout erfasst: die eingebaute Vorgabe (A4, Arial 10, Seitenzahlen, ohne Briefkopf).</summary>
    public const string BuiltIn = "builtIn";
}

/// <summary>
/// Das wirksame Drucklayout als fertige Teile des Druckdokuments: Seiteneinrichtung und Briefkopf
/// (mit Logo, Absenderzeile, Kopftext, Fusstext und Seitenzahl).
/// </summary>
/// <param name="LayoutId">Das Layout; <c>null</c> bei der eingebauten Vorgabe.</param>
/// <param name="Name">Bezeichnung des Layouts bzw. «Eingebaute Vorgabe».</param>
/// <param name="Source">Herkunft nach <see cref="PrintLayoutSources"/>.</param>
/// <param name="Page">Seitenformat, Ränder, Adressfenster und Grundschrift.</param>
/// <param name="Letterhead">Briefkopf; der Fusstext steht in <see cref="PrintLetterhead.FooterRichText"/>.</param>
public sealed record EffectivePrintLayoutDto(Guid? LayoutId, string Name, string Source, PrintPageSetup Page, PrintLetterhead Letterhead)
{
    /// <summary>Fusstext jeder Seite (formatierter Text); derselbe wie im Briefkopf.</summary>
    public string FooterRichText => Letterhead.FooterRichText;

    /// <summary>Setzt Seiteneinrichtung und Briefkopf in ein Druckdokument ein.</summary>
    public PrintDocument ApplyTo(PrintDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document with { Page = Page, Letterhead = Letterhead };
    }
}

internal static class PrintLayoutMapping
{
    public static PrintLayoutDto ToDto(this PrintLayout layout) =>
        new(
            layout.Id.Value,
            layout.DepartmentId,
            layout.Name,
            layout.IsDefault,
            layout.HasLogo,
            layout.LogoContentType,
            layout.LogoPixelWidth,
            layout.LogoPixelHeight,
            layout.Logo?.Length ?? 0,
            layout.LogoPosition.ToCode(),
            layout.LogoWidthMm,
            layout.SenderLine,
            layout.HeaderText,
            layout.FooterText,
            layout.MarginTopMm,
            layout.MarginRightMm,
            layout.MarginBottomMm,
            layout.MarginLeftMm,
            layout.AddressWindow.ToCode(),
            layout.FontName,
            layout.FontSizePt,
            layout.ShowPageNumbers,
            layout.Version);

    public static PrintLayoutOptionDto ToOptionDto(this PrintLayout layout) =>
        new(layout.Id.Value, layout.DepartmentId, layout.Name, layout.IsDefault, layout.HasLogo);

    /// <summary>
    /// Nach der Bezeichnung; bei gleicher Bezeichnung (in verschiedenen Bereichen) nach Alter, damit
    /// die Reihenfolge feststeht.
    /// </summary>
    public static IEnumerable<PrintLayout> Sorted(IEnumerable<PrintLayout> layouts) =>
        layouts
            .OrderBy(layout => layout.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(layout => layout.CreatedAt)
            .ThenBy(layout => layout.Id.Value);
}

/// <summary>Übersetzt ein Drucklayout in die Teile des Druckdokuments.</summary>
public static class PrintLayoutPrinting
{
    /// <summary>Bezeichnung der eingebauten Vorgabe.</summary>
    public const string BuiltInName = "Eingebaute Vorgabe";

    /// <summary>Die eingebaute Vorgabe: A4 hoch, Ränder 20/20/20/25 mm, Arial 10 Punkt, nur die Seitenzahl.</summary>
    public static EffectivePrintLayoutDto BuiltIn { get; } =
        new(null, BuiltInName, PrintLayoutSources.BuiltIn, PrintPageSetup.A4Portrait, new PrintLetterhead { ShowPageNumbers = true });

    /// <summary>Seiteneinrichtung des Layouts (A4 hoch mit seinen Rändern, seiner Schrift und seinem Adressfenster).</summary>
    public static PrintPageSetup PageSetupOf(PrintLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return new PrintPageSetup(
            (double)PrintLayout.PageWidthMm,
            (double)PrintLayout.PageHeightMm,
            (double)layout.MarginTopMm,
            (double)layout.MarginRightMm,
            (double)layout.MarginBottomMm,
            (double)layout.MarginLeftMm,
            layout.FontName,
            (double)layout.FontSizePt)
        {
            AddressWindowSide = layout.AddressWindow == PrintLayoutAddressWindow.Right
                ? PrintAddressWindowSide.Right
                : PrintAddressWindowSide.Left,
        };
    }

    /// <summary>Briefkopf des Layouts. Das Logo wird kopiert, damit der Druck die gespeicherten Bytes nicht berührt.</summary>
    public static PrintLetterhead LetterheadOf(PrintLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return new PrintLetterhead
        {
            Logo = layout.Logo is { Length: > 0 } logo ? new PrintImage(logo.ToArray(), layout.LogoContentType) : null,
            LogoPosition = layout.LogoPosition switch
            {
                PrintLayoutLogoPosition.Center => PrintLogoPosition.Center,
                PrintLayoutLogoPosition.Right => PrintLogoPosition.Right,
                _ => PrintLogoPosition.Left,
            },
            LogoWidthMm = (double)layout.LogoWidthMm,
            SenderLine = layout.SenderLine,
            HeaderRichText = layout.HeaderText,
            FooterRichText = layout.FooterText,
            ShowPageNumbers = layout.ShowPageNumbers,
        };
    }

    /// <summary>Das Layout als wirksames Layout; ohne Layout die eingebaute Vorgabe.</summary>
    public static EffectivePrintLayoutDto ToEffective(PrintLayout? layout, string source) =>
        layout is null
            ? BuiltIn
            : new EffectivePrintLayoutDto(layout.Id.Value, layout.Name, source, PageSetupOf(layout), LetterheadOf(layout));
}
