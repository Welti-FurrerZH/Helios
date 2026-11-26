using System.Text.RegularExpressions;
using Helios.Shared.Domain.Text;

namespace Helios.Modules.Quotation.Domain.MailTexts;

/// <summary>Ein Platzhalter, den der Mailversand beim Erzeugen der Mail ersetzt.</summary>
/// <param name="Name">Name ohne Klammern, z. B. <c>BriefAnrede</c>. Gross- und Kleinschreibung zählen.</param>
/// <param name="Description">Bedeutung für die Hilfe in der Maske.</param>
/// <param name="InQuotationMail">Wird beim Versand einer Offerte ersetzt.</param>
/// <param name="InFollowUpMail">Wird in der Nachfass-Mail ersetzt.</param>
public sealed record MailTextPlaceholder(string Name, string Description, bool InQuotationMail, bool InFollowUpMail)
{
    /// <summary>Schreibweise im Text: <c>[[Name]]</c>.</summary>
    public string Token => MailTextPlaceholders.TokenOf(Name);
}

/// <summary>Ergebnis des Füllens eines Titels oder eines Mailtextes.</summary>
/// <param name="Text">
/// Der Text mit den ersetzten Platzhaltern: nach <see cref="MailTextPlaceholders.FillBody"/>
/// formatierter Text, nach <see cref="MailTextPlaceholders.FillTitle"/> reiner Text.
/// </param>
/// <param name="Unresolved">
/// Namen der Platzhalter, für die kein Wert vorlag, in der Reihenfolge ihres ersten Auftretens.
/// Sie stehen unverändert im Text.
/// </param>
/// <param name="Split">
/// Namen der Platzhalter, die im Mailtext durch Formatierung zerrissen sind (z. B. nur ein Teil
/// des Namens ist fett). Sie werden nicht ersetzt und stehen unverändert im Text. Beim Titel
/// immer leer.
/// </param>
public sealed record MailTextFillResult(string Text, IReadOnlyList<string> Unresolved, IReadOnlyList<string> Split);

/// <summary>
/// Platzhalter der Mailtexte: Schreibweise, bekannte Namen, Suchen und Füllen.
/// </summary>
/// <remarks>
/// <para>
/// Ein Textblock hat zwei Felder mit Platzhaltern, und für jedes gibt es eigene Funktionen:
/// </para>
/// <list type="bullet">
/// <item>
/// <b>Titel</b> – reiner Text; er wird zum Betreff der Mail. <see cref="FindInTitle"/>,
/// <see cref="FindUnknownInTitle"/>, <see cref="FillTitle"/>. Die Werte werden unverändert
/// eingesetzt (kein HTML, also keine Maskierung).
/// </item>
/// <item>
/// <b>Mailtext (Body)</b> – formatierter Text nach <c>docs/druck/formatierte-texte.md</c>.
/// <see cref="FindInBody"/>, <see cref="FindUnknownInBody"/>, <see cref="FindSplitInBody"/>,
/// <see cref="FillBody"/>. Gesucht wird im reinen Text des Felds; eingesetzt werden die Werte
/// maskiert (<see cref="RichText.Encode"/>), das Ergebnis ist wieder formatierter Text.
/// </item>
/// </list>
/// <para>
/// Schreibweise im Altsystem: <c>[[Name]]</c>, ersetzt mit <c>string.Replace</c> (Gross- und
/// Kleinschreibung zählen). Belege:
/// </para>
/// <list type="bullet">
/// <item>
/// Versand der Offerte, <c>clsQuotation.SendMail</c>
/// (<c>decompiled/XS2.App.BusinessLogicCS/.../clsQuotation.cs:739-743</c>): <c>BriefAnrede</c>,
/// <c>TelDirekt</c>, <c>EMail</c>, <c>Sachbearbeiter</c>, <c>Zahlungskondition</c>.
/// </item>
/// <item>
/// Nachfass-Mail, <c>clsQuotation.SendMailQuotation4Recalculation</c>
/// (<c>decompiled_x/TestClient/XS2.App.BusinessLogicCS/.../clsQuotation.cs:1055-1063</c>):
/// <c>BriefAnrede</c>, <c>TelDirekt</c>, <c>EMail</c>, <c>Sachbearbeiter</c>, <c>Rabatt</c>;
/// <c>Rabatt</c> auch im Betreff (Titel des Textblocks).
/// </item>
/// </list>
/// <para>
/// Das Altsystem ersetzte die Platzhalter nacheinander im bereits nach HTML gewandelten Text und
/// ohne die Werte zu maskieren: Ein Kundenname mit <c>&lt;</c> oder <c>&amp;</c> wurde als HTML
/// gedeutet. Das ist berichtigt (<see cref="FillBody"/> maskiert). Ersetzt wird hier in einem
/// Durchgang: Ein eingesetzter Wert, der selbst wie ein Platzhalter aussieht, wird nicht noch
/// einmal ersetzt.
/// </para>
/// <para>
/// Zerrissene Platzhalter: Ist nur ein Teil eines Platzhalters ausgezeichnet, etwa
/// <c>[[Brief&lt;strong&gt;Anrede&lt;/strong&gt;]]</c>, steht er im reinen Text vollständig da
/// (<see cref="FindInBody"/> nennt ihn, er gilt nicht als unbekannt), in der gespeicherten
/// Zeichenkette aber nicht am Stück. <see cref="FillBody"/> ersetzt ihn nicht – wie das
/// Altsystem, dessen <c>string.Replace</c> ihn im HTML ebenfalls nicht fand – und meldet ihn in
/// <see cref="MailTextFillResult.Split"/>; die Maske warnt mit <see cref="FindSplitInBody"/>. Ein
/// Platzhalter, der als Ganzes ausgezeichnet ist (<c>&lt;strong&gt;[[BriefAnrede]]&lt;/strong&gt;</c>),
/// wird ersetzt, und der Wert trägt die Auszeichnung.
/// </para>
/// </remarks>
public static partial class MailTextPlaceholders
{
    public const string LetterSalutation = "BriefAnrede";
    public const string DirectPhone = "TelDirekt";
    public const string Email = "EMail";
    public const string ClerkName = "Sachbearbeiter";
    public const string PaymentTerms = "Zahlungskondition";
    public const string Discount = "Rabatt";

    /// <summary>Die Platzhalter, die das Altsystem ersetzt.</summary>
    public static IReadOnlyList<MailTextPlaceholder> Known { get; } =
    [
        new(LetterSalutation, "Briefanrede des Empfängers, z. B. «Sehr geehrter Herr Muster»", true, true),
        new(ClerkName, "Vor- und Nachname des Sachbearbeiters der Offerte", true, true),
        new(DirectPhone, "Telefonnummer des Sachbearbeiters", true, true),
        new(Email, "E-Mail-Adresse des Sachbearbeiters", true, true),
        new(PaymentTerms, "Zahlungskondition der Offerte", true, false),
        new(Discount, "Neuer Rabatt in ganzen Prozent (Spalte «Rabatt»); auch im Titel", false, true),
    ];

    /// <summary>Schreibweise eines Platzhalters im Text: <c>[[Name]]</c>.</summary>
    public static string TokenOf(string name) => "[[" + name + "]]";

    /// <summary>Ob der Name zu den bekannten Platzhaltern gehört (Gross- und Kleinschreibung zählen).</summary>
    public static bool IsKnown(string? name) =>
        name is not null && Known.Any(placeholder => string.Equals(placeholder.Name, name, StringComparison.Ordinal));

    // ---------------------------------------------------------------------------
    // Titel: reiner Text; er wird zum Betreff der Mail
    // ---------------------------------------------------------------------------

    /// <summary>
    /// Die Namen der Platzhalter im Titel (reiner Text), je einmal, in der Reihenfolge ihres
    /// ersten Auftretens.
    /// </summary>
    public static IReadOnlyList<string> FindInTitle(string? title) => DistinctNames(Occurrences(title));

    /// <summary>Die Platzhalter im Titel (reiner Text), die nicht zu den bekannten gehören.</summary>
    public static IReadOnlyList<string> FindUnknownInTitle(string? title) =>
        FindInTitle(title).Where(name => !IsKnown(name)).ToList();

    /// <summary>
    /// Füllt die Platzhalter des Titels für den Betreff der Mail. Der Titel ist reiner Text: Die
    /// Werte werden unverändert eingesetzt, nichts wird maskiert. Für den Mailtext gilt
    /// <see cref="FillBody"/>.
    /// </summary>
    /// <param name="title">Titel eines Textblocks (reiner Text).</param>
    /// <param name="values">
    /// Werte nach Name des Platzhalters (ohne Klammern; Gross- und Kleinschreibung zählen). Ein
    /// Eintrag mit <c>null</c> ersetzt den Platzhalter durch nichts. Ein Platzhalter ohne Eintrag
    /// bleibt stehen und wird in <see cref="MailTextFillResult.Unresolved"/> gemeldet.
    /// </param>
    /// <returns>
    /// Der gefüllte Titel als reiner Text, einzeilig wie der Titel selbst: Zeilenumbrüche und
    /// Tabulatoren aus eingesetzten Werten werden zu einem Leerzeichen, damit der Betreff eine
    /// Zeile bleibt.
    /// </returns>
    public static MailTextFillResult FillTitle(string? title, IReadOnlyDictionary<string, string?> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        if (string.IsNullOrEmpty(title))
        {
            return new MailTextFillResult(string.Empty, [], []);
        }

        var (text, unresolved) = Replace(title, values, static value => value ?? string.Empty);
        return new MailTextFillResult(MailTextBlock.NormalizeTitle(text), unresolved, []);
    }

    // ---------------------------------------------------------------------------
    // Mailtext (Body): formatierter Text
    // ---------------------------------------------------------------------------

    /// <summary>
    /// Die Namen der Platzhalter im Mailtext (formatierter Text), je einmal, in der Reihenfolge
    /// ihres ersten Auftretens. Gesucht wird im reinen Text des Felds: Auszeichnung innerhalb
    /// eines Platzhalters verbirgt ihn nicht.
    /// </summary>
    public static IReadOnlyList<string> FindInBody(string? body) =>
        DistinctNames(Occurrences(RichText.ToPlainText(RichText.Sanitize(body))));

    /// <summary>Die Platzhalter im Mailtext (formatierter Text), die nicht zu den bekannten gehören.</summary>
    public static IReadOnlyList<string> FindUnknownInBody(string? body) =>
        FindInBody(body).Where(name => !IsKnown(name)).ToList();

    /// <summary>
    /// Die Platzhalter im Mailtext (formatierter Text), die durch Formatierung zerrissen sind:
    /// Im reinen Text stehen sie vollständig da, in der gespeicherten Zeichenkette liegt ein
    /// Element der Formatierung dazwischen. <see cref="FillBody"/> ersetzt sie nicht.
    /// </summary>
    public static IReadOnlyList<string> FindSplitInBody(string? body) => SplitNames(RichText.Sanitize(body));

    /// <summary>
    /// Füllt die Platzhalter des Mailtextes. Der Mailtext ist formatierter Text; die Werte sind
    /// reiner Text und werden maskiert eingesetzt (<see cref="RichText.Encode"/>): Ein Wert wie
    /// <c>&lt;b&gt;Muster&lt;/b&gt; &amp; Co.</c> erscheint in der Mail Zeichen für Zeichen und
    /// wird nie als HTML gedeutet. Für den Titel (Betreff) gilt <see cref="FillTitle"/>.
    /// </summary>
    /// <param name="body">Mailtext eines Textblocks (formatierter Text). Er wird vor dem Füllen geprüft.</param>
    /// <param name="values">
    /// Werte nach Name des Platzhalters (ohne Klammern; Gross- und Kleinschreibung zählen), als
    /// reiner Text. Ein Eintrag mit <c>null</c> ersetzt den Platzhalter durch nichts. Ein
    /// Platzhalter ohne Eintrag bleibt stehen und wird in
    /// <see cref="MailTextFillResult.Unresolved"/> gemeldet.
    /// </param>
    /// <returns>
    /// Der gefüllte Mailtext als formatierter Text. Zerrissene Platzhalter bleiben stehen und
    /// stehen in <see cref="MailTextFillResult.Split"/>.
    /// </returns>
    public static MailTextFillResult FillBody(string? body, IReadOnlyDictionary<string, string?> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var formatted = RichText.Sanitize(body);
        if (formatted.Length == 0)
        {
            return new MailTextFillResult(string.Empty, [], []);
        }

        // Die Elemente der Formatierung tragen keine Attribute und enthalten deshalb nie «[[»:
        // Jeder Treffer in der Zeichenkette liegt im Text.
        var (text, unresolved) = Replace(formatted, values, static value => value is null ? string.Empty : RichText.Encode(value));
        return new MailTextFillResult(text, unresolved, SplitNames(formatted));
    }

    /// <summary>
    /// Ersetzt die Platzhalter in einem Durchgang. Reine Funktion: Sie verändert nichts ausser den
    /// Platzhaltern, für die <paramref name="values"/> einen Eintrag hat.
    /// </summary>
    private static (string Text, List<string> Unresolved) Replace(
        string template,
        IReadOnlyDictionary<string, string?> values,
        Func<string?, string> insert)
    {
        // Eigene Suche nach genauem Namen, unabhängig vom Vergleich des übergebenen Verzeichnisses.
        var exact = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (name, value) in values)
        {
            exact[name] = value;
        }

        var unresolved = new List<string>();
        var text = PlaceholderRegex().Replace(template, match =>
        {
            var name = match.Groups[1].Value;
            if (exact.TryGetValue(name, out var value))
            {
                return insert(value);
            }

            if (!unresolved.Contains(name, StringComparer.Ordinal))
            {
                unresolved.Add(name);
            }

            return match.Value;
        });

        return (text, unresolved);
    }

    /// <summary>Alle Platzhalter einer Zeichenkette in der Reihenfolge ihres Auftretens, mit Wiederholungen.</summary>
    private static List<string> Occurrences(string? text)
    {
        var names = new List<string>();
        if (string.IsNullOrEmpty(text))
        {
            return names;
        }

        foreach (Match match in PlaceholderRegex().Matches(text))
        {
            names.Add(match.Groups[1].Value);
        }

        return names;
    }

    private static List<string> DistinctNames(List<string> names) => names.Distinct(StringComparer.Ordinal).ToList();

    /// <summary>
    /// Namen, die im reinen Text öfter vorkommen als am Stück in der gespeicherten Zeichenkette:
    /// Mindestens ein Vorkommen ist durch ein Element der Formatierung zerrissen.
    /// </summary>
    /// <param name="formatted">Geprüfter formatierter Text.</param>
    private static List<string> SplitNames(string formatted)
    {
        var inText = Occurrences(RichText.ToPlainText(formatted));
        var intact = Occurrences(formatted);
        return DistinctNames(inText)
            .Where(name => CountOf(inText, name) > CountOf(intact, name))
            .ToList();
    }

    private static int CountOf(List<string> names, string name) =>
        names.Count(entry => string.Equals(entry, name, StringComparison.Ordinal));

    [GeneratedRegex(@"\[\[([A-Za-z0-9_]+)\]\]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 2000)]
    private static partial Regex PlaceholderRegex();
}
