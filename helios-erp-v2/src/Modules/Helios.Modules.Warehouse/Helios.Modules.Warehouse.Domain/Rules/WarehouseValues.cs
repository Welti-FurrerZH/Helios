using System.Globalization;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Domain.Rules;

/// <summary>
/// Längen und Stellen der Felder des Lagerkerns (Entwurf «Lager» 3.1 bis 3.5). Die Konfigurationen
/// der Persistenz lesen dieselben Werte; die Domäne prüft gegen sie.
/// </summary>
public static class WarehouseValues
{
    /// <summary>Name eines Orts (Lagerhaus, Stockwerk, Gestell, Fach; bei Container/Liftvan der Text).</summary>
    public const int LocationNameMaxLength = 200;

    /// <summary>Nummer eines Containers oder Liftvans.</summary>
    public const int LocationNumberMaxLength = 50;

    /// <summary>Strasse 1 und 2 des Lagerhauses.</summary>
    public const int StreetMaxLength = 200;

    /// <summary>PLZ des Lagerhauses.</summary>
    public const int PostalCodeMaxLength = 20;

    /// <summary>Ort des Lagerhauses.</summary>
    public const int CityMaxLength = 100;

    /// <summary>Telefon und Telefax des Lagerhauses.</summary>
    public const int PhoneMaxLength = 100;

    /// <summary>Momentaufnahme des Pfads an einer Bewegung.</summary>
    public const int PathMaxLength = 400;

    /// <summary>Beschreibung einer Bewegung.</summary>
    public const int MovementTextMaxLength = 1000;

    /// <summary>Name des buchenden Benutzers (nur aus der Übernahme).</summary>
    public const int UserNameMaxLength = 100;

    /// <summary>Regelname der Ablehnung im Abgleich.</summary>
    public const int SyncNoteMaxLength = 200;

    /// <summary>Bezeichnung eines Inventurlaufs.</summary>
    public const int InventoryNameMaxLength = 200;

    /// <summary>Seriennummer einer Zählung.</summary>
    public const int SerialNumberMaxLength = 100;

    /// <summary>Prüfspalten (Benutzername).</summary>
    public const int AuditUserMaxLength = 100;

    /// <summary>Stellen einer Menge <c>decimal(12,2)</c>.</summary>
    public const int QuantityPrecision = 12;

    /// <summary>Stellen einer Abmessung bzw. eines Volumens <c>decimal(10,2)</c>.</summary>
    public const int MeasurePrecision = 10;

    /// <summary>Nachkommastellen von Mengen und Abmessungen.</summary>
    public const int Scale = 2;

    /// <summary>Grösste Menge, die <c>decimal(12,2)</c> fasst.</summary>
    public const decimal MaxQuantity = 9_999_999_999.99m;

    /// <summary>Grösste Abmessung bzw. grösstes Volumen, das <c>decimal(10,2)</c> fasst.</summary>
    public const decimal MaxMeasure = 99_999_999.99m;

    /// <summary>Die Zahl hat höchstens zwei Nachkommastellen.</summary>
    public static bool HasValidScale(decimal value) => decimal.Round(value, Scale) == value;

    /// <summary>Eine Menge &gt; 0 mit höchstens zwei Nachkommastellen.</summary>
    public static bool IsPositiveQuantity(decimal value) => value > 0m && value <= MaxQuantity && HasValidScale(value);

    /// <summary>Menge in Texten (Pfad der Quelle, Meldungen): höchstens zwei Nachkommastellen, Punkt als Trenner.</summary>
    public static string FormatQuantity(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Getrimmter Text; <c>null</c> wird leer.</summary>
    internal static string Clean(string? value) => (value ?? string.Empty).Trim();

    /// <summary>Getrimmter Text, gekürzt auf <paramref name="maxLength"/> Zeichen (Momentaufnahmen, Notizen).</summary>
    internal static string Truncate(string? value, int maxLength)
    {
        var text = Clean(value);
        return text.Length <= maxLength ? text : text[..maxLength];
    }

    /// <summary>Getrimmter Text; zu lang ergibt die Regel <paramref name="rule"/>.</summary>
    internal static string Text(string? value, int maxLength, string rule, string field)
    {
        var text = Clean(value);
        if (text.Length > maxLength)
        {
            throw new BusinessRuleViolationException(
                rule,
                string.Create(CultureInfo.InvariantCulture, $"«{field}» darf höchstens {maxLength} Zeichen lang sein."));
        }

        return text;
    }

    /// <summary>Abmessung oder Volumen ab 0 mit höchstens zwei Nachkommastellen.</summary>
    internal static decimal Measure(decimal value, string field)
    {
        if (value < 0m || value > MaxMeasure || !HasValidScale(value))
        {
            throw new BusinessRuleViolationException(
                WarehouseRuleNames.LocationValueInvalid,
                $"«{field}» muss eine Zahl ab 0 mit höchstens zwei Nachkommastellen sein.");
        }

        return value;
    }
}
