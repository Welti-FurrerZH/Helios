namespace Helios.Modules.Document.Domain.Templates;

/// <summary>
/// Verwendung einer Druckvorlage: das Dokument, für das sie zur Auswahl steht
/// (Altsystem: Feld «Anwendung», <c>tblTemplate.intSchemaTableID</c>).
/// </summary>
/// <remarks>
/// Das Altsystem verweist auf eine Zeile der Systemtabelle <c>xst_SchemaTable</c> (118 Tabellen
/// und Masken). Ausgewertet wird der Wert nur als Filter, wenn ein Dokument seine Vorlagen
/// sucht (<c>usp_COMM_GetTemplate</c>, <c>@intSchemaTableID</c>); der einzige Aufrufer ist der
/// Druck der Offerte. Hier stehen die Dokumente zur Wahl, die eine Vorlage wählen: Offerte,
/// Auftrag und Rechnung.
/// </remarks>
public enum TemplateUsage
{
    /// <summary>Für alle Dokumente: Die Vorlage steht bei jeder Verwendung zur Auswahl.</summary>
    General = 0,

    /// <summary>Offerte.</summary>
    Quotation = 1,

    /// <summary>Auftrag.</summary>
    Order = 2,

    /// <summary>Rechnung.</summary>
    Invoice = 3,
}

/// <summary>Schreibweise der Verwendung in der API und Zuordnung zum Wert des Altsystems.</summary>
public static class TemplateUsageCodes
{
    public const string General = "general";
    public const string Quotation = "quotation";
    public const string Order = "order";
    public const string Invoice = "invoice";

    /// <summary>Alle Schreibweisen in der Reihenfolge der Auswahlliste.</summary>
    public static IReadOnlyList<string> All { get; } = [General, Quotation, Order, Invoice];

    public static string ToCode(this TemplateUsage usage) => usage switch
    {
        TemplateUsage.Quotation => Quotation,
        TemplateUsage.Order => Order,
        TemplateUsage.Invoice => Invoice,
        _ => General,
    };

    public static bool TryParse(string? code, out TemplateUsage usage)
    {
        switch (code)
        {
            case General:
                usage = TemplateUsage.General;
                return true;
            case Quotation:
                usage = TemplateUsage.Quotation;
                return true;
            case Order:
                usage = TemplateUsage.Order;
                return true;
            case Invoice:
                usage = TemplateUsage.Invoice;
                return true;
            default:
                usage = TemplateUsage.General;
                return false;
        }
    }

    /// <summary>
    /// Verwendung zur «Anwendung» des Altsystems, erkannt am Namen der Tabelle oder der Maske in
    /// <c>xst_SchemaTable</c> (<c>tblQuotation</c> / <c>Quotation</c> usw.). Ohne Angabe gilt die
    /// Vorlage für alle Dokumente. Ein unbekannter Name liefert <c>false</c> und gilt ebenfalls
    /// als «für alle Dokumente».
    /// </summary>
    /// <param name="tableName"><c>xst_SchemaTable.strTableName</c>.</param>
    /// <param name="contextName"><c>xst_SchemaTable.strContextName</c>.</param>
    public static bool TryFromLegacy(string? tableName, string? contextName, out TemplateUsage usage)
    {
        var table = Normalize(tableName);
        var context = Normalize(contextName);
        if (table.Length == 0 && context.Length == 0)
        {
            usage = TemplateUsage.General;
            return true;
        }

        foreach (var name in new[] { table, context })
        {
            switch (name)
            {
                case "QUOTATION":
                    usage = TemplateUsage.Quotation;
                    return true;
                case "ORDER":
                    usage = TemplateUsage.Order;
                    return true;
                case "INVOICE":
                    usage = TemplateUsage.Invoice;
                    return true;
                default:
                    break;
            }
        }

        usage = TemplateUsage.General;
        return false;
    }

    /// <summary>Name ohne Leerraum und ohne den Vorsatz <c>tbl</c>, in Grossbuchstaben.</summary>
    private static string Normalize(string? name)
    {
        var text = (name ?? string.Empty).Trim();
        if (text.StartsWith("tbl", StringComparison.OrdinalIgnoreCase))
        {
            text = text[3..];
        }

        return text.ToUpperInvariant();
    }
}
