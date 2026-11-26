using System.Globalization;
using System.Text;
using Helios.Modules.Quotation.Application.Common.Ports;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Quotation.Application.OfferPrinting;

/// <summary>
/// Die vier Texte einer Druckvorlage in der Sprache des Dokuments, formatiert
/// (<c>GetTemplateContent</c> des Moduls Dokumente).
/// </summary>
/// <param name="Id">Die Druckvorlage.</param>
/// <param name="Language">Sprache, in der die Texte geliefert wurden.</param>
/// <param name="Body">Haupttext («Word Vorlage»).</param>
/// <param name="Advertisement">Werbetext.</param>
/// <param name="Footer">Fusstext.</param>
/// <param name="Closing">Grussformel.</param>
public sealed record OfferPrintTemplate(Guid Id, string Language, string Body, string Advertisement, string Footer, string Closing);

/// <summary>Ergebnis der Zusammenstellung.</summary>
/// <param name="Document">Das Druckdokument.</param>
/// <param name="Unresolved">Marken, die nicht ersetzt werden konnten; sie sind aus dem Druck entfernt (A-034).</param>
/// <param name="Warnings">Hinweise für die Vorschau.</param>
public sealed record OfferPrintComposition(PrintDocument Document, IReadOnlyList<string> Unresolved, IReadOnlyList<string> Warnings);

/// <summary>
/// Stellt aus Offerte und Druckvorlage das <see cref="PrintDocument"/> zusammen (Entwurf «Offerte»
/// 5.7). Ersetzt <c>FillRTFTextBlock</c>, <c>FillRTFTextMarkerLL</c> und <c>PrepareRTFTemplate</c>
/// (<c>FW:138-223</c>, <c>:225-1233</c>, <c>LLQ:268-431</c>), dazu <c>PrepareRTFContract</c> für den
/// Vertrag (<c>LLQ:451-476</c>).
/// </summary>
/// <remarks>
/// <para>Regeln der Zerlegung (Entwurf 5.7):</para>
/// <list type="number">
/// <item>Haupttext, Grussformel und Werbetext werden absatzweise gelesen. Ein Absatz, der genau eine
/// Text- oder Blockmarke und sonst nichts enthält, wird durch den Text bzw. Block ersetzt. Ist der
/// Text leer oder liefert der Block keine Zeile, entfällt der Absatz.</item>
/// <item>Alle übrigen Absätze laufen durch <c>RichTextPlaceholders.Fill</c> mit den Wertmarken; die
/// Werte werden maskiert. Wertmarken in den eingesetzten Texten der Offerte werden ebenso gefüllt
/// (Original: zuerst die Texte, dann die Marken im ganzen Dokument, <c>LLQ:272-273</c>).</item>
/// <item>Marken, die danach noch stehen, werden entfernt und als «nicht ersetzt» gemeldet. Eine
/// Text- oder Blockmarke mitten in einem Absatz gilt als nicht ersetzt.</item>
/// </list>
/// <para>
/// Aufbau: Titel «Offerte {Nummer}», Adressblock der Kundenadresse, Infozeilen (Datum, Offerte-Nr.,
/// Referenz, Sachbearbeiter, Telefon direkt, E-Mail; leere entfallen), danach Haupttext,
/// Grussformel und auf einer neuen Seite der Werbetext.
/// </para>
/// <para>
/// Briefkopf (Stufe 2): Das wirksame Drucklayout der Vorlage bringt Seiteneinrichtung, Logo,
/// Absenderzeile, Kopf- und Fusstext; es wird mit <see cref="OfferPrintLayout.ApplyTo"/>
/// eingesetzt. Wertmarken in Absenderzeile, Kopf- und Fusstext des Layouts werden mit den Werten
/// der Offerte gefüllt (wie in der Vorschau des Moduls Dokumente mit Musterwerten). Der Fusstext der
/// Vorlage steht in der Fusszeile, wenn das Layout keinen eigenen hat; sonst als letzter Baustein im
/// Fluss, wie in der Vorschau der Druckvorlage. Ohne Layout (Modul Dokumente nicht angeschlossen)
/// trägt der Briefkopf wie in Stufe 1 nur den Fusstext der Vorlage und die Seitenzahl.
/// </para>
/// </remarks>
public static class OfferPrintComposer
{
    /// <summary>Abstand zwischen Haupttext und Grussformel.</summary>
    private const double ClosingGapMm = 5;

    /// <summary>Abstand vor dem Fusstext der Vorlage, wenn er im Fluss steht.</summary>
    private const double FooterGapMm = 6;

    /// <summary>Zeichen, die in Dateinamen nicht stehen dürfen; sie werden zu «-».</summary>
    private const string FileNameReplaced = @"\/:*?""<>|";

    /// <summary>Stellt das Druckdokument der Offerte zusammen.</summary>
    /// <param name="model">Die Offerte.</param>
    /// <param name="template">Die Texte der Druckvorlage.</param>
    /// <param name="layout">Wirksames Drucklayout der Vorlage; <c>null</c>, solange es keines gibt (ohne Briefkopf).</param>
    public static OfferPrintComposition Compose(OfferPrintModel model, OfferPrintTemplate template, OfferPrintLayout? layout)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(template);

        var diagnostics = new OfferPrintDiagnostics();
        var labels = OfferPrintLabels.For(model.Language);
        var values = OfferPlaceholderCatalog.Values(model);

        var blocks = new List<PrintBlock>();
        blocks.AddRange(Expand(template.Body, model, values, diagnostics));

        var closing = Expand(template.Closing, model, values, diagnostics);
        if (closing.Count > 0)
        {
            if (blocks.Count > 0)
            {
                blocks.Add(new PrintSpacer(ClosingGapMm));
            }

            blocks.AddRange(closing);
        }

        var advertisement = Expand(template.Advertisement, model, values, diagnostics);
        if (advertisement.Count > 0)
        {
            if (blocks.Count > 0)
            {
                blocks.Add(new PrintPageBreak());
            }

            blocks.AddRange(advertisement);
        }

        var address = model.Recipient is { } recipient && recipient.AddressLines.Any(line => !string.IsNullOrWhiteSpace(line))
            ? new PrintAddressBlock(recipient.AddressLines.Where(line => !string.IsNullOrWhiteSpace(line)).ToList())
            : null;

        foreach (var warning in OfferTemplateReview.Warnings(template.Body, template.Closing, address is not null))
        {
            diagnostics.AddWarning(warning);
        }

        var document = new PrintDocument
        {
            Title = string.Format(CultureInfo.InvariantCulture, labels.DocumentTitle, model.Number),
            Language = OfferPrintFormat.Language(model.Language),
            Address = address,
            Info = InfoLines(model, labels),
        };

        document = WithLayout(document, blocks, layout, template.Footer, values, diagnostics);
        return new OfferPrintComposition(document, diagnostics.Unresolved, diagnostics.Warnings);
    }

    /// <summary>
    /// Stellt den Vertrag als eigenes Druckdokument zusammen (zweites PDF, Original <c>LLQ:127-138</c>):
    /// derselbe Briefkopf wie die Offerte, ohne Adressfeld und Infozeilen (der Vertrag ist ein
    /// Antwortschreiben an die Firma und trägt ihre Anschrift im Text), danach der Vertragstext nach
    /// den Regeln der Zerlegung.
    /// </summary>
    /// <remarks>
    /// Das Original füllt im Vertrag nur die Wertmarken (<c>LLQ:455</c>); der Nachbau ersetzt auch
    /// Text- und Blockmarken, die allein im Absatz stehen (Vertrag 1 der Altdaten enthält
    /// <c>[[Transportgut]]</c> so). Grussformel und Werbetext gehören nicht zum Vertrag
    /// (<c>LLQ:223-233</c>).
    /// </remarks>
    /// <param name="model">Die Offerte.</param>
    /// <param name="template">Die Texte der Druckvorlage (für den Fusstext).</param>
    /// <param name="contractText">Der Vertragstext in der Sprache der Offerte (formatierter Text).</param>
    /// <param name="layout">Wirksames Drucklayout der Vorlage; <c>null</c> ohne Briefkopf.</param>
    public static OfferPrintComposition ComposeContract(
        OfferPrintModel model,
        OfferPrintTemplate template,
        string? contractText,
        OfferPrintLayout? layout)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(template);

        var diagnostics = new OfferPrintDiagnostics();
        var labels = OfferPrintLabels.For(model.Language);
        var values = OfferPlaceholderCatalog.Values(model);
        var blocks = Expand(contractText, model, values, diagnostics);

        var document = new PrintDocument
        {
            Title = string.Format(CultureInfo.InvariantCulture, labels.ContractTitle, model.Number),
            Language = OfferPrintFormat.Language(model.Language),
        };

        document = WithLayout(document, blocks, layout, template.Footer, values, diagnostics);
        return new OfferPrintComposition(document, diagnostics.Unresolved, diagnostics.Warnings);
    }

    /// <summary>
    /// Dateiname des PDF: «{Name} {Vorname} {Nummer}.pdf» ohne Punkte und Apostrophe
    /// (<c>LLQ:97-99</c>) und ohne Zeichen, die in Dateinamen nicht erlaubt sind; ohne Namen
    /// «Offerte {Nummer}.pdf» in der Sprache des Dokuments.
    /// </summary>
    public static string FileName(OfferPrintModel model) => FileStem(model) + ".pdf";

    /// <summary>
    /// Dateiname des Vertrags: wie <see cref="FileName"/> mit «-Vertrag» (in der Sprache des
    /// Dokuments) vor der Endung, z. B. «Muster Hans 3002026-1878-Vertrag.pdf» (<c>LLQ:131</c>).
    /// </summary>
    public static string ContractFileName(OfferPrintModel model) =>
        FileStem(model) + "-" + OfferPrintLabels.For(model.Language).ContractFileSuffix + ".pdf";

    private static string FileStem(OfferPrintModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var name = model.Recipient?.Name?.Trim() ?? "";
        var firstName = model.Recipient?.FirstName?.Trim() ?? "";
        var text = name.Length > 0 || firstName.Length > 0
            ? string.Join(' ', new[] { name, firstName, model.Number.Trim() }.Where(part => part.Length > 0))
            : string.Format(CultureInfo.InvariantCulture, OfferPrintLabels.For(model.Language).DocumentTitle, model.Number.Trim());

        var clean = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (character is '.' or '\'' || char.IsControl(character))
            {
                continue;
            }

            clean.Append(FileNameReplaced.Contains(character) ? '-' : character);
        }

        var result = clean.ToString().Trim();
        return result.Length == 0 ? "Offerte" : result;
    }

    /// <summary>
    /// Setzt Blöcke, Briefkopf und Seiteneinrichtung ein: mit Layout über
    /// <see cref="OfferPrintLayout.ApplyTo"/>, sonst nur den Fusstext der Vorlage (Stufe 1).
    /// </summary>
    private static PrintDocument WithLayout(
        PrintDocument document,
        List<PrintBlock> blocks,
        OfferPrintLayout? layout,
        string? templateFooter,
        IReadOnlyDictionary<string, string?> values,
        OfferPrintDiagnostics diagnostics)
    {
        var footer = OfferRichTextFill.Fill(templateFooter, values, diagnostics);
        if (layout is null)
        {
            return document with
            {
                Letterhead = footer.Length == 0 ? null : new PrintLetterhead { FooterRichText = footer },
                Blocks = blocks,
            };
        }

        var letterhead = FillLetterhead(layout.Letterhead, values, diagnostics);
        if (footer.Length > 0)
        {
            if (letterhead.FooterRichText.Length == 0)
            {
                letterhead = letterhead with { FooterRichText = footer };
            }
            else
            {
                // Das Layout hat einen eigenen Fusstext: der der Vorlage geht nicht verloren, er steht
                // am Ende des Dokuments (wie in der Vorschau der Druckvorlage, Modul Dokumente).
                if (blocks.Count > 0)
                {
                    blocks.Add(new PrintSpacer(FooterGapMm));
                }

                blocks.Add(new PrintRichText(footer));
            }
        }

        return (layout with { Letterhead = letterhead }).ApplyTo(document with { Blocks = blocks });
    }

    /// <summary>Füllt die Wertmarken in Absenderzeile, Kopf- und Fusstext des Layouts.</summary>
    private static PrintLetterhead FillLetterhead(
        PrintLetterhead letterhead,
        IReadOnlyDictionary<string, string?> values,
        OfferPrintDiagnostics diagnostics) =>
        letterhead with
        {
            SenderLine = FillPlain(letterhead.SenderLine, values, diagnostics),
            HeaderRichText = OfferRichTextFill.Fill(letterhead.HeaderRichText, values, diagnostics),
            FooterRichText = OfferRichTextFill.Fill(letterhead.FooterRichText, values, diagnostics),
        };

    /// <summary>
    /// Füllt Wertmarken in reinem Text; unbekannte Marken werden entfernt und gemeldet (Regel 3).
    /// Mehrzeilige Werte werden zu einer Zeile (die Absenderzeile ist einzeilig).
    /// </summary>
    private static string FillPlain(string? text, IReadOnlyDictionary<string, string?> values, OfferPrintDiagnostics diagnostics)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return "";
        }

        var fill = RichTextPlaceholders.FillPlain(text, values);
        if (fill.Unresolved.Count > 0)
        {
            diagnostics.AddUnresolved(fill.Unresolved);
            var merged = new Dictionary<string, string?>(values, StringComparer.Ordinal);
            foreach (var name in fill.Unresolved)
            {
                merged[name] = null;
            }

            fill = RichTextPlaceholders.FillPlain(text, merged);
        }

        return string.Join(", ", fill.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Trim();
    }

    /// <summary>Haupttext, Grussformel, Werbetext oder Vertrag nach den Regeln 1 bis 3 in Bausteine zerlegt.</summary>
    private static List<PrintBlock> Expand(
        string? richText,
        OfferPrintModel model,
        IReadOnlyDictionary<string, string?> values,
        OfferPrintDiagnostics diagnostics)
    {
        var blocks = new List<PrintBlock>();
        var pending = new StringBuilder();

        void Flush()
        {
            if (pending.Length == 0)
            {
                return;
            }

            var text = OfferRichTextFill.Fill(pending.ToString(), values, diagnostics);
            pending.Clear();
            if (text.Length > 0)
            {
                blocks.Add(new PrintRichText(text));
            }
        }

        foreach (var part in TopLevelParts(RichText.Sanitize(richText)))
        {
            if (SoleMarker(part) is { } placeholder)
            {
                Flush();
                if (placeholder.Kind == OfferPlaceholderKind.Text)
                {
                    var text = OfferRichTextFill.Fill(OfferPlaceholderCatalog.TextOf(placeholder.Name, model), values, diagnostics);
                    if (text.Length > 0)
                    {
                        blocks.Add(new PrintRichText(text));
                    }
                }
                else
                {
                    blocks.AddRange(OfferBlocks.Build(placeholder.Name, model, diagnostics));
                }

                continue;
            }

            pending.Append(part);
        }

        Flush();
        return blocks;
    }

    /// <summary>
    /// Die Text- oder Blockmarke, wenn der Teil ein Absatz ist, der genau sie und sonst nichts
    /// sichtbares enthält (eine Auszeichnung um die Marke stört nicht).
    /// </summary>
    internal static OfferPlaceholder? SoleMarker(string part)
    {
        if (!part.StartsWith("<p>", StringComparison.Ordinal))
        {
            return null;
        }

        var names = RichTextPlaceholders.Find(part);
        if (names.Count != 1)
        {
            return null;
        }

        var plain = RichText.ToPlainText(part).Trim();
        return plain == "[[" + names[0] + "]]"
            && OfferPlaceholderCatalog.TryGet(names[0], out var placeholder)
            && placeholder.Kind != OfferPlaceholderKind.Value
                ? placeholder
                : null;
    }

    /// <summary>
    /// Zerlegt formatierten Text in Normalform in seine Teile oberster Ebene: je Absatz
    /// (<c>&lt;p&gt;…&lt;/p&gt;</c>) und je Liste (<c>&lt;ul&gt;</c>, <c>&lt;ol&gt;</c>) einen. In
    /// Normalform stehen nur diese drei Elemente auf oberster Ebene, ohne Attribute, und keines
    /// enthält ein gleichnamiges (<c>docs/druck/formatierte-texte.md</c>, Abschnitt 1).
    /// </summary>
    internal static IReadOnlyList<string> TopLevelParts(string normalized)
    {
        var parts = new List<string>();
        var position = 0;
        while (position < normalized.Length)
        {
            var close = StartsWith(normalized, position, "<p>") ? "</p>"
                : StartsWith(normalized, position, "<ul>") ? "</ul>"
                : StartsWith(normalized, position, "<ol>") ? "</ol>"
                : null;
            var end = close is null ? -1 : normalized.IndexOf(close, position, StringComparison.Ordinal);
            if (end < 0)
            {
                // Nicht in Normalform: der Rest bleibt ein Teil und wird gewöhnlich gefüllt.
                parts.Add(normalized[position..]);
                break;
            }

            end += close!.Length;
            parts.Add(normalized[position..end]);
            position = end;
        }

        return parts;
    }

    private static bool StartsWith(string text, int position, string value) =>
        string.CompareOrdinal(text, position, value, 0, value.Length) == 0;

    private static List<PrintInfoLine> InfoLines(OfferPrintModel model, OfferPrintLabels labels)
    {
        var lines = new List<PrintInfoLine>();

        void Add(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                lines.Add(new PrintInfoLine(label, value.Trim()));
            }
        }

        Add(labels.Date, OfferPrintFormat.Date(model.OfferDate));
        Add(labels.Number, model.Number);
        Add(labels.Reference, model.Reference);
        Add(labels.Clerk, model.Clerk?.DisplayName);
        Add(labels.DirectPhone, model.Clerk?.Phone);
        Add(labels.Email, model.Clerk?.Email);
        return lines;
    }
}
