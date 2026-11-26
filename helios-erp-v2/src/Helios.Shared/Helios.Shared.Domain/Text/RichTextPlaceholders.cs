using System.Text;

namespace Helios.Shared.Domain.Text;

/// <summary>Ergebnis des Füllens von Platzhaltern.</summary>
/// <param name="Text">
/// Der Text mit den ersetzten Platzhaltern: nach <see cref="RichTextPlaceholders.Fill"/>
/// formatierter Text in Normalform, nach <see cref="RichTextPlaceholders.FillPlain"/> reiner Text.
/// </param>
/// <param name="Unresolved">
/// Namen der Platzhalter ohne Wert, je einmal, in der Reihenfolge ihres ersten Vorkommens. Sie
/// stehen unverändert im Text.
/// </param>
public sealed record PlaceholderFill(string Text, IReadOnlyList<string> Unresolved);

/// <summary>
/// Platzhalter <c>[[Name]]</c> in Texten der Druckvorlagen suchen und füllen. Festlegung:
/// <c>docs/druck/druckgrundlage.md</c>, Abschnitt 2.
/// </summary>
/// <remarks>
/// <para>
/// Ein Name besteht aus Buchstaben (auch Umlauten, wie <c>[[VerkäuferName]]</c> im Altsystem),
/// Ziffern und dem Unterstrich; Gross- und Kleinschreibung zählen. Alles andere zwischen den
/// Klammern ist gewöhnlicher Text.
/// </para>
/// <para>
/// Formatierter Text wird zuerst geprüft (<see cref="RichText.Sanitize"/>); gesucht wird danach
/// im Text zwischen den Elementen. Ein Platzhalter, den Formatierung zerreisst
/// (<c>[[Brief&lt;strong&gt;Anrede&lt;/strong&gt;]]</c>), gilt nicht als Platzhalter und bleibt
/// stehen. Ein Platzhalter, der als Ganzes ausgezeichnet ist
/// (<c>&lt;strong&gt;[[BriefAnrede]]&lt;/strong&gt;</c>), wird ersetzt, und der Wert trägt die
/// Auszeichnung.
/// </para>
/// <para>
/// Ersetzt wird in einem Durchgang von links nach rechts: Ein eingesetzter Wert, der selbst wie
/// ein Platzhalter aussieht, wird nicht noch einmal ersetzt. Keine der Methoden wirft wegen des
/// Inhalts eines Textes oder eines Wertes.
/// </para>
/// </remarks>
public static class RichTextPlaceholders
{
    private const string Open = "[[";
    private const string LineBreak = "<br>";

    /// <summary>
    /// Namen aller Platzhalter <c>[[Name]]</c> im sichtbaren Text, je einmal, in der Reihenfolge
    /// des ersten Vorkommens.
    /// </summary>
    /// <param name="richText">Formatierter Text; er wird vor dem Suchen geprüft.</param>
    public static IReadOnlyList<string> Find(string? richText)
    {
        var names = new NameList();
        var text = RichText.Sanitize(richText);
        var position = 0;
        while (TryFindNext(text, position, out _, out var end, out var name))
        {
            names.Add(name);
            position = end;
        }

        return names.Names;
    }

    /// <summary>
    /// Ersetzt <c>[[Name]]</c> in formatiertem Text. Werte werden mit <see cref="RichText.Encode"/>
    /// maskiert; ein Wert mit Zeilenumbrüchen wird zu <c>&lt;br&gt;</c>. Einpassig: Eingesetzte
    /// Werte werden nicht erneut ersetzt. <c>null</c> ersetzt durch nichts; ein fehlender
    /// Schlüssel lässt den Platzhalter stehen und meldet ihn. Namen unterscheiden Gross- und
    /// Kleinschreibung.
    /// </summary>
    /// <param name="richText">Formatierter Text; er wird vor dem Füllen geprüft.</param>
    /// <param name="values">Werte (reiner Text) nach Name des Platzhalters ohne Klammern.</param>
    /// <returns>Der gefüllte Text als formatierter Text in Normalform.</returns>
    public static PlaceholderFill Fill(string? richText, IReadOnlyDictionary<string, string?> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        var template = RichText.Sanitize(richText);
        if (template.Length == 0)
        {
            return new PlaceholderFill(string.Empty, []);
        }

        var (text, unresolved, replaced) = Replace(template, values, static (target, value) =>
        {
            var encoded = RichText.Encode(value);
            var start = 0;
            for (var index = 0; index < encoded.Length; index++)
            {
                var character = encoded[index];
                if (character != '\n' && character != '\r')
                {
                    continue;
                }

                target.Append(encoded, start, index - start).Append(LineBreak);
                if (character == '\r' && index + 1 < encoded.Length && encoded[index + 1] == '\n')
                {
                    index++;
                }

                start = index + 1;
            }

            target.Append(encoded, start, encoded.Length - start);
        });

        // Nach dem Einsetzen noch einmal prüfen: Ein leerer Wert kann einen leeren Absatz am Ende
        // oder eine leere Auszeichnung hinterlassen, ein Wert kann Steuerzeichen tragen. Die Werte
        // sind maskiert, die Prüfung deutet sie also nicht um.
        return new PlaceholderFill(replaced ? RichText.Sanitize(text) : text, unresolved);
    }

    /// <summary>
    /// Dasselbe für reinen Text (Betreff, Dateiname): ohne Maskierung. Die Werte werden
    /// unverändert eingesetzt.
    /// </summary>
    /// <param name="text">Reiner Text.</param>
    /// <param name="values">Werte nach Name des Platzhalters ohne Klammern.</param>
    /// <returns>Der gefüllte Text als reiner Text.</returns>
    public static PlaceholderFill FillPlain(string? text, IReadOnlyDictionary<string, string?> values)
    {
        ArgumentNullException.ThrowIfNull(values);

        if (string.IsNullOrEmpty(text))
        {
            return new PlaceholderFill(string.Empty, []);
        }

        var (filled, unresolved, _) = Replace(text, values, static (target, value) => target.Append(value));
        return new PlaceholderFill(filled, unresolved);
    }

    /// <summary>Zeichen eines Namens: Buchstabe, Ziffer oder Unterstrich.</summary>
    private static bool IsNameCharacter(char character) => character == '_' || char.IsLetterOrDigit(character);

    /// <summary>
    /// Sucht den nächsten Platzhalter ab <paramref name="position"/>. <paramref name="start"/>
    /// zeigt auf die erste öffnende Klammer, <paramref name="end"/> hinter die letzte schliessende.
    /// </summary>
    private static bool TryFindNext(string text, int position, out int start, out int end, out string name)
    {
        while (position < text.Length)
        {
            var open = text.IndexOf(Open, position, StringComparison.Ordinal);
            if (open < 0)
            {
                break;
            }

            var nameStart = open + Open.Length;
            var nameEnd = nameStart;
            while (nameEnd < text.Length && IsNameCharacter(text[nameEnd]))
            {
                nameEnd++;
            }

            if (nameEnd > nameStart && nameEnd + 1 < text.Length && text[nameEnd] == ']' && text[nameEnd + 1] == ']')
            {
                start = open;
                end = nameEnd + 2;
                name = text[nameStart..nameEnd];
                return true;
            }

            // Bei «[[[Name]]» beginnt der Platzhalter an der zweiten Klammer.
            position = open + 1;
        }

        start = -1;
        end = -1;
        name = string.Empty;
        return false;
    }

    /// <summary>Ersetzt in einem Durchgang; was eingesetzt wurde, wird nicht noch einmal durchsucht.</summary>
    private static (string Text, List<string> Unresolved, bool Replaced) Replace(
        string template,
        IReadOnlyDictionary<string, string?> values,
        Action<StringBuilder, string> insert)
    {
        var unresolved = new NameList();
        if (!TryFindNext(template, 0, out var start, out var end, out var name))
        {
            return (template, unresolved.Names, false);
        }

        // Eigene Suche nach genauem Namen, unabhängig vom Vergleich des übergebenen Verzeichnisses.
        var exact = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (key, value) in values)
        {
            if (key is not null)
            {
                exact[key] = value;
            }
        }

        var result = new StringBuilder(template.Length + 64);
        var copied = 0;
        var replaced = false;
        do
        {
            if (exact.TryGetValue(name, out var value))
            {
                result.Append(template, copied, start - copied);
                if (!string.IsNullOrEmpty(value))
                {
                    insert(result, value);
                }

                copied = end;
                replaced = true;
            }
            else
            {
                unresolved.Add(name);
            }
        }
        while (TryFindNext(template, end, out start, out end, out name));

        if (!replaced)
        {
            return (template, unresolved.Names, false);
        }

        result.Append(template, copied, template.Length - copied);
        return (result.ToString(), unresolved.Names, true);
    }

    /// <summary>Namen je einmal, in der Reihenfolge des ersten Vorkommens.</summary>
    private sealed class NameList
    {
        private readonly HashSet<string> _seen = new(StringComparer.Ordinal);

        public List<string> Names { get; } = [];

        public void Add(string name)
        {
            if (_seen.Add(name))
            {
                Names.Add(name);
            }
        }
    }
}
