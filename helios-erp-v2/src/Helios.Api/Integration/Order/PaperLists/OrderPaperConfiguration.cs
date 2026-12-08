using System.Globalization;
using Helios.Modules.Order.Application.Papers.MaterialSlips;

namespace Helios.Api.Integration.Order.PaperLists;

/// <summary>
/// Liest <see cref="MaterialSlipSettings"/> aus <c>Helios:Order:Papers</c> (Entwurf Materialschein
/// MS-03, MS-12, 6.2). Fehlt ein Wert, gilt der des Originals (Bereiche 305 und 307, «FM-062»,
/// «00/17.01.2012», ohne Firmenname). Muster:
/// <c>Integration/Order/Feedback/OrderFeedbackConfiguration.cs</c>. Eingetragen in
/// <c>AddHeliosIntegration</c> (die Zeile steht im Bericht des Pakets PL).
/// </summary>
/// <remarks>
/// Die Texte dürfen leer sein (leer = die Zeile entfällt auf dem Schein); eine vorhandene, aber leere
/// Liste der Bereiche (<c>[]</c> oder leerer Text) heisst «kein Bereich zeigt die bestellte Menge».
/// In <c>appsettings.json</c> steht die Liste als JSON-Liste; eine Umgebungsvariable darf sie auch als
/// Text «305, 307» liefern.
/// </remarks>
public static class OrderPaperConfiguration
{
    /// <summary>Schlüssel der Bereichsnummern (MS-03).</summary>
    public const string DepartmentNumbersKey = "OrderedQuantityDepartmentNumbers";

    /// <summary>Schlüssel der Formularnummer (MS-12).</summary>
    public const string FormNumberKey = "FormNumber";

    /// <summary>Schlüssel des Ausgabestands (MS-12).</summary>
    public const string FormEditionKey = "FormEdition";

    /// <summary>Schlüssel des Firmennamens über der mittleren Unterschrift.</summary>
    public const string CompanyNameKey = "CompanyName";

    /// <summary>Längste Formularnummer, längster Ausgabestand und längster Firmenname.</summary>
    public const int MaxTextLength = 100;

    /// <summary>Die Einstellungen aus der Konfiguration.</summary>
    /// <param name="configuration">Konfiguration des Hosts.</param>
    /// <exception cref="InvalidOperationException">
    /// Eine Bereichsnummer ist keine ganze Zahl ab 1 oder ein Text ist zu lang: Der Start bricht ab,
    /// statt Lieferscheine mit einer falschen Menge zu drucken.
    /// </exception>
    public static MaterialSlipSettings Read(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var section = configuration.GetSection(MaterialSlipSettings.SectionName);
        var original = MaterialSlipSettings.Original;
        return new MaterialSlipSettings(
            ReadDepartmentNumbers(section, original.OrderedQuantityDepartmentNumbers),
            ReadText(section, FormNumberKey, original.FormNumber),
            ReadText(section, FormEditionKey, original.FormEdition),
            ReadText(section, CompanyNameKey, original.CompanyName));
    }

    private static IReadOnlyList<int> ReadDepartmentNumbers(IConfigurationSection papers, IReadOnlyList<int> fallback)
    {
        // JSON-Liste: je Nummer ein Kind; Text: ein Wert mit Kommas oder Strichpunkten.
        var section = papers.GetSection(DepartmentNumbersKey);
        var children = section.GetChildren().ToList();
        IEnumerable<string?> values;
        if (children.Count > 0)
        {
            values = children.Select(child => child.Value);
        }
        else if (section.Value is { } text)
        {
            values = text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
        else if (papers.GetChildren().Any(child => string.Equals(child.Key, DepartmentNumbersKey, StringComparison.OrdinalIgnoreCase)))
        {
            // Der Schlüssel steht da, aber ohne Inhalt (leere JSON-Liste): kein Bereich.
            return [];
        }
        else
        {
            return fallback;
        }

        var numbers = new List<int>();
        foreach (var value in values)
        {
            if (!int.TryParse(value?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number <= 0)
            {
                throw new InvalidOperationException(
                    $"{MaterialSlipSettings.SectionName}:{DepartmentNumbersKey} enthält keine Bereichsnummer (ganze Zahl ab 1): «{value}».");
            }

            if (!numbers.Contains(number))
            {
                numbers.Add(number);
            }
        }

        return numbers;
    }

    private static string ReadText(IConfigurationSection section, string key, string fallback)
    {
        var value = section[key];
        if (value is null)
        {
            return fallback;
        }

        var text = value.Trim();
        return text.Length <= MaxTextLength
            ? text
            : throw new InvalidOperationException(
                $"{MaterialSlipSettings.SectionName}:{key} ist länger als {MaxTextLength} Zeichen.");
    }
}
