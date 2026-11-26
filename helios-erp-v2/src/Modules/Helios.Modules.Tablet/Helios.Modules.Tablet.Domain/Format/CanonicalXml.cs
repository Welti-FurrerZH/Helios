using System.Xml;
using System.Xml.Linq;

namespace Helios.Modules.Tablet.Domain.Format;

/// <summary>Art einer Abweichung zweier Dateien (Vergleich 7.3).</summary>
public enum XmlDifferenceKind
{
    /// <summary>Eine der Dateien ist kein lesbares XML.</summary>
    Unreadable = 1,

    /// <summary>Die Wurzeln heissen verschieden.</summary>
    RootDiffers = 2,

    /// <summary>Ein Element der erwarteten Datei fehlt in der erzeugten.</summary>
    MissingElement = 3,

    /// <summary>Die erzeugte Datei hat ein Element zusätzlich.</summary>
    ExtraElement = 4,

    /// <summary>Ein Attribut bzw. Kindelement mit Text fehlt.</summary>
    MissingAttribute = 5,

    /// <summary>Ein Attribut bzw. Kindelement mit Text ist zusätzlich.</summary>
    ExtraAttribute = 6,

    /// <summary>Ein Attribut bzw. Kindelement hat einen anderen Wert.</summary>
    DifferentValue = 7,

    /// <summary>Die Bytes sind verschieden (strenger Vergleich, <see cref="XmlCompareOptions.CompareBytes"/>).</summary>
    BytesDiffer = 8,
}

/// <summary>
/// Eine Abweichung. <see cref="Path"/> und <see cref="Name"/> enthalten nur Namen und laufende Nummern,
/// nie Werte; sie dürfen in Berichte. <see cref="ExpectedValue"/> und <see cref="ActualValue"/> tragen
/// Inhalte (Namen, Telefonnummern): nur für Benutzer mit <c>tablet.transfer.admin</c>, nie in ein
/// Protokoll oder einen Bericht (<see cref="WithoutValues"/>).
/// </summary>
/// <param name="Kind">Art der Abweichung.</param>
/// <param name="Path">Pfad, z. B. <c>IMPORT/POSITION[3]</c> (Nummer in der erwarteten Datei, ab 1).</param>
/// <param name="Name">Attribut oder Kindelement; leer bei Abweichungen ganzer Elemente.</param>
/// <param name="ExpectedValue">Wert der erwarteten Datei oder <c>null</c>.</param>
/// <param name="ActualValue">Wert der erzeugten Datei oder <c>null</c>.</param>
public sealed record XmlDifference(XmlDifferenceKind Kind, string Path, string Name, string? ExpectedValue = null, string? ActualValue = null)
{
    /// <summary>Dieselbe Abweichung ohne Werte (für Berichte).</summary>
    public XmlDifference WithoutValues() => this with { ExpectedValue = null, ActualValue = null };
}

/// <summary>Einstellungen des Vergleichs.</summary>
public sealed record XmlCompareOptions
{
    /// <summary>Vorgabe: alle Attribute zählen, Elemente nach Reihenfolge, kein Bytevergleich.</summary>
    public static XmlCompareOptions Default { get; } = new();

    /// <summary>Attribute bzw. Kindelemente, die nicht verglichen werden (z. B. <c>loginname</c>, <c>password</c>, XF-01).</summary>
    public IReadOnlySet<string> IgnoredNames { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// Vergleich als Menge über einen Schlüssel (V2): Elementname zu Attribut bzw. Kindelement, das den
    /// Schlüssel trägt, z. B. <c>USER</c> zu <c>USER_ID</c>. Elemente ohne Eintrag werden in ihrer
    /// Reihenfolge verglichen.
    /// </summary>
    public IReadOnlyDictionary<string, string> KeyNames { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Zusätzlich die Bytes vergleichen (strenger Vergleich, V1, V3).</summary>
    public bool CompareBytes { get; init; }
}

/// <summary>
/// Vergleicht zwei XML-Dateien ohne Rücksicht auf Reihenfolge der Attribute und Leerraum (7.3): Name
/// der Wurzel, Attribute als Menge (ohne Namensraum-Deklarationen), Kindelemente nach Reihenfolge je
/// Name oder als Menge über einen Schlüssel, Text von Elementen ohne Kinder. Gelesen wird ohne DTD.
/// </summary>
public static class CanonicalXml
{
    /// <summary>Liefert alle Abweichungen; leer, wenn die Dateien gleich sind.</summary>
    public static IReadOnlyList<XmlDifference> Compare(ReadOnlyMemory<byte> expected, ReadOnlyMemory<byte> actual, XmlCompareOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var differences = new List<XmlDifference>();
        var expectedDocument = Load(expected);
        var actualDocument = Load(actual);
        if (expectedDocument?.Root is null || actualDocument?.Root is null)
        {
            differences.Add(new XmlDifference(XmlDifferenceKind.Unreadable, string.Empty, string.Empty));
            return differences;
        }

        if (expectedDocument.Root.Name.LocalName != actualDocument.Root.Name.LocalName)
        {
            differences.Add(new XmlDifference(XmlDifferenceKind.RootDiffers, expectedDocument.Root.Name.LocalName, string.Empty));
        }
        else
        {
            CompareElement(expectedDocument.Root, actualDocument.Root, expectedDocument.Root.Name.LocalName, options, differences);
        }

        if (options.CompareBytes && !expected.Span.SequenceEqual(actual.Span))
        {
            differences.Add(new XmlDifference(XmlDifferenceKind.BytesDiffer, string.Empty, string.Empty));
        }

        return differences;
    }

    private static void CompareElement(XElement expected, XElement actual, string path, XmlCompareOptions options, List<XmlDifference> differences)
    {
        var expectedValues = Values(expected, options);
        var actualValues = Values(actual, options);
        foreach (var (name, value) in expectedValues)
        {
            if (!actualValues.TryGetValue(name, out var other))
            {
                differences.Add(new XmlDifference(XmlDifferenceKind.MissingAttribute, path, name, value, null));
            }
            else if (!string.Equals(value, other, StringComparison.Ordinal))
            {
                differences.Add(new XmlDifference(XmlDifferenceKind.DifferentValue, path, name, value, other));
            }
        }

        foreach (var (name, value) in actualValues)
        {
            if (!expectedValues.ContainsKey(name))
            {
                differences.Add(new XmlDifference(XmlDifferenceKind.ExtraAttribute, path, name, null, value));
            }
        }

        var expectedChildren = StructuralChildren(expected);
        var actualChildren = StructuralChildren(actual);
        var names = expectedChildren.Select(child => child.Name.LocalName)
            .Concat(actualChildren.Select(child => child.Name.LocalName))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        foreach (var name in names)
        {
            var left = expectedChildren.Where(child => child.Name.LocalName == name).ToList();
            var right = actualChildren.Where(child => child.Name.LocalName == name).ToList();
            if (options.KeyNames.TryGetValue(name, out var keyName))
            {
                CompareByKey(left, right, path, name, keyName, options, differences);
            }
            else
            {
                CompareByPosition(left, right, path, name, options, differences);
            }
        }
    }

    private static void CompareByPosition(List<XElement> left, List<XElement> right, string path, string name, XmlCompareOptions options, List<XmlDifference> differences)
    {
        var common = Math.Min(left.Count, right.Count);
        for (var i = 0; i < common; i++)
        {
            CompareElement(left[i], right[i], $"{path}/{name}[{i + 1}]", options, differences);
        }

        for (var i = common; i < left.Count; i++)
        {
            differences.Add(new XmlDifference(XmlDifferenceKind.MissingElement, $"{path}/{name}[{i + 1}]", string.Empty));
        }

        for (var i = common; i < right.Count; i++)
        {
            differences.Add(new XmlDifference(XmlDifferenceKind.ExtraElement, $"{path}/{name}[+{i + 1}]", string.Empty));
        }
    }

    private static void CompareByKey(List<XElement> left, List<XElement> right, string path, string name, string keyName, XmlCompareOptions options, List<XmlDifference> differences)
    {
        var lookup = new Dictionary<string, Queue<XElement>>(StringComparer.Ordinal);
        foreach (var element in right)
        {
            var key = KeyOf(element, keyName);
            if (!lookup.TryGetValue(key, out var queue))
            {
                queue = new Queue<XElement>();
                lookup[key] = queue;
            }

            queue.Enqueue(element);
        }

        for (var i = 0; i < left.Count; i++)
        {
            var key = KeyOf(left[i], keyName);
            var elementPath = $"{path}/{name}[{i + 1}]";
            if (lookup.TryGetValue(key, out var queue) && queue.Count > 0)
            {
                CompareElement(left[i], queue.Dequeue(), elementPath, options, differences);
            }
            else
            {
                differences.Add(new XmlDifference(XmlDifferenceKind.MissingElement, elementPath, keyName));
            }
        }

        var extra = lookup.Values.Sum(queue => queue.Count);
        for (var i = 0; i < extra; i++)
        {
            differences.Add(new XmlDifference(XmlDifferenceKind.ExtraElement, $"{path}/{name}[+{i + 1}]", keyName));
        }
    }

    private static string KeyOf(XElement element, string keyName) =>
        element.Attributes().FirstOrDefault(attribute => !attribute.IsNamespaceDeclaration && attribute.Name.LocalName == keyName)?.Value
        ?? element.Elements().FirstOrDefault(child => child.Name.LocalName == keyName)?.Value
        ?? string.Empty;

    private static Dictionary<string, string> Values(XElement element, XmlCompareOptions options)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var attribute in element.Attributes())
        {
            if (attribute.IsNamespaceDeclaration || options.IgnoredNames.Contains(attribute.Name.LocalName))
            {
                continue;
            }

            values[attribute.Name.LocalName] = attribute.Value;
        }

        // Kindelemente ohne eigene Kinder und ohne Attribute zählen wie Attribute (Artikelliste).
        foreach (var group in element.Elements().Where(IsLeaf).GroupBy(child => child.Name.LocalName, StringComparer.Ordinal))
        {
            if (options.IgnoredNames.Contains(group.Key))
            {
                continue;
            }

            var index = 0;
            foreach (var child in group)
            {
                index++;
                values[index == 1 ? group.Key : $"{group.Key}[{index}]"] = child.Value;
            }
        }

        if (!element.HasElements && !element.IsEmpty && element.Value.Length > 0)
        {
            values["#text"] = element.Value;
        }

        return values;
    }

    private static List<XElement> StructuralChildren(XElement element) =>
        element.Elements().Where(child => !IsLeaf(child)).ToList();

    private static bool IsLeaf(XElement element) => !element.HasElements && !element.HasAttributes;

    private static XDocument? Load(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            return null;
        }

        try
        {
            using var stream = new MemoryStream(bytes.ToArray(), writable: false);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreWhitespace = true,
                CloseInput = false,
            });
            return XDocument.Load(reader, LoadOptions.None);
        }
        catch (XmlException)
        {
            return null;
        }
    }
}
