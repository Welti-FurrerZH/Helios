using System.Text.Json;
using System.Text.Json.Nodes;
using Helios.Modules.Warehouse.Domain.Wms;

namespace Helios.Modules.Warehouse.Application.Wms.Items;

/// <summary>
/// Texte je Sprache der Kundenartikel, Gruppen und Kategorien: Deutsch steht im Feld selbst, Französisch, Italienisch und
/// Englisch in der Spalte <c>translations</c> als JSON-Objekt «Sprache → Feld → Text» (Kern 3.4; gelesen von
/// <see cref="WmsTranslations.Pick"/>).
/// </summary>
public static class WmsItemTexts
{
    /// <summary>Feld der Bezeichnung.</summary>
    public const string NameField = "Name";

    /// <summary>Feld der Beschreibung.</summary>
    public const string DescriptionField = "Description";

    /// <summary>Die Fremdsprachen der Übersetzungen.</summary>
    public static readonly IReadOnlyList<string> ForeignLanguages = ["fr", "it", "en"];

    /// <summary>Texte eines Felds: Deutsch aus <paramref name="german"/>, die übrigen aus dem JSON (fehlend = leer).</summary>
    public static WmsTexts Read(string german, string? json, string field)
    {
        var root = Parse(json);
        return new WmsTexts(german, Value(root, "en", field), Value(root, "fr", field), Value(root, "it", field));
    }

    /// <summary>Text eines Felds in der Sprache, sonst Deutsch.</summary>
    public static string Pick(string german, string? json, string field, string? language) =>
        WmsTranslations.Pick(json, language, field, german);

    /// <summary>
    /// Setzt die Fremdsprachen eines Felds in den Übersetzungen; die übrigen Felder und Sprachen bleiben. Italienisch
    /// <c>null</c> bleibt unverändert. Leere Texte und Sprachen entfallen; ohne Inhalt <c>null</c>.
    /// </summary>
    public static string? Write(string? existing, string field, WmsTexts texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        var root = Parse(existing);
        Set(root, "en", field, texts.En);
        Set(root, "fr", field, texts.Fr);
        if (texts.It is not null)
        {
            Set(root, "it", field, texts.It);
        }

        return root.Count == 0 ? null : root.ToJsonString();
    }

    private static JsonObject Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonNode.Parse(json) as JsonObject ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static string Value(JsonObject root, string language, string field) =>
        root[language] is JsonObject texts
        && texts[field] is JsonValue value
        && value.TryGetValue<string>(out var text)
            ? text
            : string.Empty;

    private static void Set(JsonObject root, string language, string field, string? text)
    {
        var clean = (text ?? string.Empty).Trim();
        if (root[language] is not JsonObject texts)
        {
            if (clean.Length == 0)
            {
                root.Remove(language);
                return;
            }

            texts = [];
            root[language] = texts;
        }

        if (clean.Length == 0)
        {
            texts.Remove(field);
        }
        else
        {
            texts[field] = clean;
        }

        if (texts.Count == 0)
        {
            root.Remove(language);
        }
    }
}
