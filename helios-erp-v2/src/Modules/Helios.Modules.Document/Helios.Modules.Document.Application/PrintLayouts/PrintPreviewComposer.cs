using System.Globalization;
using System.Text;
using Helios.Modules.Document.Domain.Templates;
using Helios.Shared.Application.Printing;
using Helios.Shared.Domain.Text;
using Helios.Shared.Domain.ValueObjects;

namespace Helios.Modules.Document.Application.PrintLayouts;

/// <summary>
/// Stellt die Druckdokumente der Vorschau zusammen: Drucklayout mit Musteradresse, Mustertext und
/// Mustertabelle; Druckvorlage zusätzlich mit ihren Texten, in denen die Platzhalter durch
/// Musterwerte ersetzt sind. Reine Funktion ohne Datenzugriff.
/// </summary>
/// <remarks>
/// Aufbau der Vorschau einer Druckvorlage: Briefkopf des wirksamen Layouts, Musteradresse und
/// Infozeilen, Haupttext, Mustertabelle, Grussformel, Werbetext, Fusstext der Vorlage. Der Fusstext
/// der Vorlage steht als letzter Baustein im Fluss und nicht in der Fusszeile: Er darf bis zu
/// 100'000 Zeichen lang sein, die Fusszeile jeder Seite teilt die PDF-Bibliothek aber nicht. In der
/// Fusszeile steht der Fusstext des Layouts.
/// </remarks>
public static class PrintPreviewComposer
{
    /// <summary>Platz zwischen Werbetext und Fusstext der Vorlage.</summary>
    private const double FooterGapMm = 6;

    /// <summary>Höchstlänge eines vorgeschlagenen Dateinamens ohne Endung.</summary>
    private const int FileNameMaxLength = 100;

    /// <summary>Vorschau eines Drucklayouts.</summary>
    /// <param name="name">Bezeichnung des Layouts für den Titel des PDF.</param>
    /// <param name="layout">Seiteneinrichtung und Briefkopf.</param>
    /// <param name="language">Sprache der Mustertexte und der Seitenzahl.</param>
    /// <param name="date">Datum in den Infozeilen.</param>
    public static PrintDocument ForLayout(string name, EffectivePrintLayoutDto layout, LanguageCode language, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var sample = PrintPreviewSamples.For(language);
        var values = new SampleValues(sample, date);

        return new PrintDocument
        {
            Title = $"Vorschau Drucklayout {name}",
            Language = language.Value,
            Page = layout.Page,
            Letterhead = FillLetterhead(layout.Letterhead, values),
            Address = new PrintAddressBlock(sample.Address),
            Info = InfoLines(sample, date),
            Blocks =
            [
                new PrintHeading(sample.Subject),
                new PrintRichText(RichText.Sanitize(sample.Body)),
                new PrintHeading(sample.TableTitle, 2),
                SampleTable(sample),
                new PrintRichText(RichText.Sanitize(sample.Outro)),
                new PrintSignature(sample.Closing),
            ],
        };
    }

    /// <summary>Vorschau einer Druckvorlage mit ihrem wirksamen Layout.</summary>
    /// <param name="template">Die Vorlage (gespeichert oder als ungespeicherter Entwurf).</param>
    /// <param name="layout">Das wirksame Layout.</param>
    /// <param name="language">Sprache der Texte (ersatzweise Deutsch) und der Mustertexte.</param>
    /// <param name="date">Datum in den Infozeilen und in Platzhaltern für ein Datum.</param>
    public static PrintDocument ForTemplate(Template template, EffectivePrintLayoutDto layout, LanguageCode language, DateOnly date)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(layout);
        var sample = PrintPreviewSamples.For(language);
        var values = new SampleValues(sample, date);

        var blocks = new List<PrintBlock>();
        var body = values.Fill(template.GetBody().TextIn(language));
        blocks.Add(new PrintRichText(RichText.IsEmpty(body) ? RichText.Sanitize($"<p><em>{RichText.Encode(sample.NoBody)}</em></p>") : body));
        blocks.Add(new PrintHeading(sample.TableTitle, 2));
        blocks.Add(SampleTable(sample));

        var closing = values.Fill(template.GetClosing().TextIn(language));
        if (!RichText.IsEmpty(closing))
        {
            blocks.Add(new PrintSignature(RichText.ToPlainText(closing)));
        }

        var advertisement = values.Fill(template.GetAdvertisement().TextIn(language));
        if (!RichText.IsEmpty(advertisement))
        {
            blocks.Add(new PrintRichText(advertisement));
        }

        var footer = values.Fill(template.GetFooter().TextIn(language));
        if (!RichText.IsEmpty(footer))
        {
            blocks.Add(new PrintSpacer(FooterGapMm));
            blocks.Add(new PrintRichText(footer));
        }

        return new PrintDocument
        {
            Title = $"Vorschau Druckvorlage {template.Name}",
            Language = language.Value,
            Page = layout.Page,
            Letterhead = FillLetterhead(layout.Letterhead, values),
            Address = new PrintAddressBlock(sample.Address),
            Info = InfoLines(sample, date),
            Blocks = blocks,
        };
    }

    /// <summary>
    /// Musterwerte für die Platzhalter eines Textes: bekannte Namen erhalten einen sprechenden Wert
    /// (Nummer, Datum, Name, Betrag), alle übrigen ihren Namen in Guillemets («Name»), damit in der
    /// Vorschau sichtbar bleibt, wo später ein Wert steht.
    /// </summary>
    public static IReadOnlyDictionary<string, string?> SampleValuesFor(string? richText, LanguageCode language, DateOnly date) =>
        new SampleValues(PrintPreviewSamples.For(language), date).For(richText);

    /// <summary>Vorgeschlagener Dateiname: «Vorschau {Bezeichnung}.pdf» ohne Zeichen, die ein Dateiname nicht enthalten darf.</summary>
    public static string FileNameFor(string name)
    {
        var text = new StringBuilder("Vorschau ");
        foreach (var character in name ?? string.Empty)
        {
            text.Append(char.IsControl(character) || "\\/:*?\"<>|".Contains(character) ? '_' : character);
        }

        var stem = text.ToString().Trim();
        if (stem.Length > FileNameMaxLength)
        {
            stem = stem[..FileNameMaxLength].TrimEnd();
        }

        return stem + ".pdf";
    }

    private static PrintLetterhead FillLetterhead(PrintLetterhead letterhead, SampleValues values) =>
        letterhead with
        {
            HeaderRichText = values.Fill(letterhead.HeaderRichText),
            FooterRichText = values.Fill(letterhead.FooterRichText),
            SenderLine = values.FillPlain(letterhead.SenderLine),
        };

    private static List<PrintInfoLine> InfoLines(PrintPreviewSamples.Texts sample, DateOnly date) =>
    [
        new PrintInfoLine(sample.DateLabel, FormatDate(date)),
        new PrintInfoLine(sample.NumberLabel, PrintPreviewSamples.DocumentNumber),
        new PrintInfoLine(sample.ContactLabel, PrintPreviewSamples.Contact),
    ];

    private static PrintTable SampleTable(PrintPreviewSamples.Texts sample)
    {
        var rows = new List<PrintTableRow>();
        for (var index = 0; index < sample.Items.Count; index++)
        {
            var (quantity, price, amount) = PrintPreviewSamples.ItemValues[index];
            rows.Add(new PrintTableRow([quantity, sample.Items[index], price, amount]));
        }

        rows.Add(new PrintTableRow(["", sample.Subtotal, "", PrintPreviewSamples.SubtotalAmount], PrintRowStyle.Subtotal));
        rows.Add(new PrintTableRow(["", sample.Vat, "", PrintPreviewSamples.VatAmount]));
        rows.Add(new PrintTableRow(["", sample.Total, "", PrintPreviewSamples.TotalAmount], PrintRowStyle.Total));

        return new PrintTable(
            [
                new PrintTableColumn(sample.Quantity, 18, PrintAlignment.Right),
                new PrintTableColumn(sample.Description, 0),
                new PrintTableColumn(sample.Price, 26, PrintAlignment.Right),
                new PrintTableColumn(sample.Amount, 28, PrintAlignment.Right),
            ],
            rows);
    }

    internal static string FormatDate(DateOnly date) => date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    /// <summary>Musterwerte einer Sprache und eines Datums.</summary>
    private sealed class SampleValues(PrintPreviewSamples.Texts sample, DateOnly date)
    {
        public string Fill(string? richText) => RichTextPlaceholders.Fill(richText, For(richText)).Text;

        public string FillPlain(string? text)
        {
            // Für reinen Text dieselbe Suche: Platzhalter im reinen Text sind dieselben wie im formatierten.
            var names = RichTextPlaceholders.Find(RichText.FromPlainText(text));
            return RichTextPlaceholders.FillPlain(text, ValuesOf(names)).Text;
        }

        public IReadOnlyDictionary<string, string?> For(string? richText) => ValuesOf(RichTextPlaceholders.Find(richText));

        private Dictionary<string, string?> ValuesOf(IReadOnlyList<string> names)
        {
            var values = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var name in names)
            {
                values[name] = ValueOf(name);
            }

            return values;
        }

        private string ValueOf(string name)
        {
            if (PrintPreviewSamples.DateNames.Contains(name))
            {
                return FormatDate(date);
            }

            if (name == "BriefAnrede")
            {
                return sample.Salutation;
            }

            return PrintPreviewSamples.Values.TryGetValue(name, out var value) ? value : $"«{name}»";
        }
    }
}
