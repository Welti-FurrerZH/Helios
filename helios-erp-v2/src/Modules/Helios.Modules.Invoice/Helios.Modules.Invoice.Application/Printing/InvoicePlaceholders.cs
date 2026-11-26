using Helios.Shared.Domain.Text;

namespace Helios.Modules.Invoice.Application.Printing;

/// <summary>
/// Die Wertmarken <c>[[Name]]</c>, die Druck und Mail der Rechnung kennen (Entwurf «Rechnung» 5.8):
/// die fünf des Originals (<c>[[BriefAnrede]]</c>, <c>[[Sachbearbeiter]]</c>, <c>[[TelDirekt]]</c>,
/// <c>[[EMail]]</c>, <c>[[Zahlungskondition]]</c>), neu <c>[[RechnungNr]]</c> und dazu Datum,
/// Kunden- und Dossier-Nummer sowie der Betrag. Sie gelten im Mailtext und in den Texten von
/// Drucklayout, Druckvorlage und Rechnung.
/// </summary>
public static class InvoicePlaceholders
{
    public const string InvoiceNumber = "RechnungNr";
    public const string LetterSalutation = "BriefAnrede";
    public const string ClerkName = "Sachbearbeiter";
    public const string DirectPhone = "TelDirekt";
    public const string Email = "EMail";
    public const string PaymentTerms = "Zahlungskondition";
    public const string InvoiceDate = "RechnungsDatum";
    public const string CustomerNumber = "KundenNr";
    public const string DossierNumber = "DossierNr";
    public const string Amount = "Betrag";

    /// <summary>Alle Namen in der Reihenfolge der Anzeige.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        InvoiceNumber, InvoiceDate, LetterSalutation, ClerkName, DirectPhone, Email, PaymentTerms, CustomerNumber, DossierNumber, Amount,
    ];

    /// <summary>Schreibweise einer Marke im Text: <c>[[Name]]</c>.</summary>
    public static string TokenOf(string name) => "[[" + name + "]]";

    /// <summary>Die Marken als Text für Meldungen: «[[TelDirekt]], [[EMail]]».</summary>
    public static string Tokens(IEnumerable<string> names) => string.Join(", ", names.Select(TokenOf));

    /// <summary>
    /// Die Werte nach Name der Marke, als reiner Text. Jede bekannte Marke steht im Verzeichnis; ohne
    /// Wert mit <c>null</c> (sie wird im Druck durch nichts ersetzt).
    /// </summary>
    public static IReadOnlyDictionary<string, string?> Values(InvoicePrintModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var payable = model.Totals.AdvanceAmount > 0m ? model.Totals.PayableAmount : model.Totals.GrossAmount;
        return new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            [InvoiceNumber] = Empty(InvoicePrintFormat.Number(model.Number)),
            [InvoiceDate] = Empty(InvoicePrintFormat.Date(model.InvoiceDate)),
            [LetterSalutation] = Empty(model.LetterSalutation),
            [ClerkName] = Empty(model.Clerk?.DisplayName),
            [DirectPhone] = Empty(model.Clerk?.Phone),
            [Email] = Empty(model.Clerk?.Email),
            [PaymentTerms] = Empty(model.PaymentTermText),
            [CustomerNumber] = Empty(InvoicePrintFormat.Number(model.CustomerNumber)),
            [DossierNumber] = Empty(InvoicePrintFormat.DossierNumber(model.DossierNumber)),
            [Amount] = Empty($"{model.CurrencyIsoCode.Trim()} {InvoicePrintFormat.Amount(payable)}"),
        };
    }

    /// <summary>
    /// Füllt die Marken in formatiertem Text. Marken ohne Eintrag im Verzeichnis werden entfernt und
    /// in <paramref name="unresolved"/> gemeldet: Im Original gingen sie wörtlich an den Kunden.
    /// </summary>
    /// <returns>Der gefüllte, geprüfte Text; leer, wenn nichts Sichtbares bleibt.</returns>
    public static string FillRichText(string? richText, IReadOnlyDictionary<string, string?> values, ICollection<string> unresolved)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(unresolved);
        var source = RichText.Sanitize(richText);
        if (RichText.IsEmpty(source))
        {
            return string.Empty;
        }

        var fill = RichTextPlaceholders.Fill(source, values);
        if (fill.Unresolved.Count > 0)
        {
            fill = RichTextPlaceholders.Fill(source, WithBlanks(values, fill.Unresolved, unresolved));
        }

        var text = RichText.Sanitize(fill.Text);
        return RichText.IsEmpty(text) ? string.Empty : text;
    }

    /// <summary>Dasselbe für eine Zeile reinen Text (Absenderzeile): mehrzeilige Werte werden zu einer Zeile.</summary>
    public static string FillLine(string? text, IReadOnlyDictionary<string, string?> values, ICollection<string> unresolved)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(unresolved);
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var fill = RichTextPlaceholders.FillPlain(text, values);
        if (fill.Unresolved.Count > 0)
        {
            fill = RichTextPlaceholders.FillPlain(text, WithBlanks(values, fill.Unresolved, unresolved));
        }

        return string.Join(", ", fill.Text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Trim();
    }

    private static Dictionary<string, string?> WithBlanks(
        IReadOnlyDictionary<string, string?> values,
        IReadOnlyList<string> missing,
        ICollection<string> unresolved)
    {
        var merged = new Dictionary<string, string?>(values, StringComparer.Ordinal);
        foreach (var name in missing)
        {
            merged[name] = null;
            if (!unresolved.Contains(name))
            {
                unresolved.Add(name);
            }
        }

        return merged;
    }

    private static string? Empty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
