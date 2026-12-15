using System.Globalization;
using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Domain.Wms;

/// <summary>
/// Längen und Stellen der Felder des WMS-Kerns (Entwurf «WMS-Kern» 3.3 bis 3.12). Die Konfigurationen der
/// Persistenz lesen dieselben Werte; die Domäne prüft gegen sie.
/// </summary>
public static class WmsValues
{
    /// <summary>Kürzel (Lagerkunde, Sparte, Lagerort).</summary>
    public const int AbbreviationMaxLength = 50;

    /// <summary>Name eines Lagerkunden, einer Sparte, eines Herstellers, Dateiname.</summary>
    public const int NameMaxLength = 255;

    /// <summary>E-Mail-Adresse.</summary>
    public const int EmailMaxLength = 255;

    /// <summary>Auftragsgruppe (Standort) des Lagerkunden bzw. des Benutzers.</summary>
    public const int OrderGroupMaxLength = 100;

    /// <summary>Artikelnummer und Zusatznummern 1 bis 4.</summary>
    public const int ItemNumberMaxLength = 50;

    /// <summary>Bezeichnung eines Kundenartikels.</summary>
    public const int ItemNameMaxLength = 500;

    /// <summary>Farbe, Material, Besitzer, Asset-Nr., Seriennummer, Platzcode.</summary>
    public const int ShortTextMaxLength = 200;

    /// <summary>Nummer einer Gruppe oder Kategorie (<c>strNo</c>).</summary>
    public const int GroupNumberMaxLength = 50;

    /// <summary>Name einer Gruppe, Kategorie, Auftragsart, Stufe, Distanz, eines Preismodells.</summary>
    public const int GroupNameMaxLength = 200;

    /// <summary>Strasse, Ort, Telefon, Website eines Herstellers.</summary>
    public const int AddressLineMaxLength = 200;

    /// <summary>PLZ eines Herstellers.</summary>
    public const int PostalCodeMaxLength = 20;

    /// <summary>Medientyp einer Datei.</summary>
    public const int ContentTypeMaxLength = 100;

    /// <summary>SHA-256 als Hex-Text.</summary>
    public const int Sha256Length = 64;

    /// <summary>Seriennummer bzw. Artikelcode (WR-20).</summary>
    public const int SerialNumberMaxLength = 200;

    /// <summary>Raum einer Kundenartikel-Zeile.</summary>
    public const int RoomMaxLength = 200;

    /// <summary>Buchstabe einer Auftragsart.</summary>
    public const int LetterMaxLength = 10;

    /// <summary>Notiz des Abgleichs (Regelname) an der Etappe.</summary>
    public const int SyncNoteMaxLength = 200;

    /// <summary>Name des Buchenden im Seriennummer-Journal.</summary>
    public const int UserNameMaxLength = 100;

    /// <summary>Entität eines Altschlüssels (<c>location</c>, <c>stock</c>, …).</summary>
    public const int LegacyEntityMaxLength = 40;

    /// <summary>Prüfspalten (Benutzername).</summary>
    public const int AuditUserMaxLength = 100;

    /// <summary>Sprachen der Texte des Lagerkunden (WR-05).</summary>
    public static readonly IReadOnlyList<string> Languages = ["de", "fr", "it", "en"];

    /// <summary>Rückfallsprache (WR-05).</summary>
    public const string DefaultLanguage = "de";

    /// <summary>Stellen einer Menge <c>decimal(12,2)</c>.</summary>
    public const int QuantityPrecision = 12;

    /// <summary>Stellen einer Abmessung bzw. eines Volumens <c>decimal(10,2)</c>.</summary>
    public const int MeasurePrecision = 10;

    /// <summary>Stellen eines Betrags <c>decimal(18,2)</c>.</summary>
    public const int MoneyPrecision = 18;

    /// <summary>Stellen und Nachkommastellen eines Gewichts <c>decimal(18,4)</c>.</summary>
    public const int WeightPrecision = 18;

    /// <summary>Nachkommastellen eines Gewichts.</summary>
    public const int WeightScale = 4;

    /// <summary>Nachkommastellen von Mengen, Abmessungen und Beträgen.</summary>
    public const int Scale = 2;

    /// <summary>Grösste Menge, die <c>decimal(12,2)</c> fasst.</summary>
    public const decimal MaxQuantity = 9_999_999_999.99m;

    /// <summary>Grösste Abmessung, die <c>decimal(10,2)</c> fasst.</summary>
    public const decimal MaxMeasure = 99_999_999.99m;

    /// <summary>Grösster Betrag, den <c>decimal(18,2)</c> fasst.</summary>
    public const decimal MaxMoney = 9_999_999_999_999_999.99m;

    /// <summary>Grösstes Gewicht, das <c>decimal(18,4)</c> fasst.</summary>
    public const decimal MaxWeight = 99_999_999_999_999.9999m;

    /// <summary>Getrimmter Text; <c>null</c> wird leer.</summary>
    public static string Clean(string? value) => (value ?? string.Empty).Trim();

    /// <summary>Getrimmter Text, gekürzt auf <paramref name="maxLength"/> Zeichen (Momentaufnahmen, Notizen).</summary>
    public static string Truncate(string? value, int maxLength)
    {
        var text = Clean(value);
        return text.Length <= maxLength ? text : text[..maxLength];
    }

    /// <summary>Getrimmter Text; zu lang ergibt die Regel <see cref="WmsRuleNames.TextTooLong"/>.</summary>
    public static string Text(string? value, int maxLength, string field)
    {
        var text = Clean(value);
        if (text.Length > maxLength)
        {
            throw new BusinessRuleViolationException(
                WmsRuleNames.TextTooLong,
                string.Create(CultureInfo.InvariantCulture, $"«{field}» darf höchstens {maxLength} Zeichen lang sein."));
        }

        return text;
    }

    /// <summary>Getrimmter Pflichttext; leer ergibt <paramref name="requiredRule"/>.</summary>
    public static string RequiredText(string? value, int maxLength, string requiredRule, string field)
    {
        var text = Text(value, maxLength, field);
        return text.Length > 0
            ? text
            : throw new BusinessRuleViolationException(requiredRule, $"Bitte «{field}» eingeben.");
    }

    /// <summary>Langer Text ohne Grenze (Notizen, Beschreibung); nur getrimmt.</summary>
    public static string LongText(string? value) => Clean(value);

    /// <summary>Wert ab 0 mit höchstens <paramref name="scale"/> Nachkommastellen bis <paramref name="max"/>.</summary>
    public static decimal NonNegative(decimal value, decimal max, int scale, string field)
    {
        if (value < 0m || value > max || decimal.Round(value, scale) != value)
        {
            throw new BusinessRuleViolationException(
                WmsRuleNames.ValueInvalid,
                string.Create(CultureInfo.InvariantCulture, $"«{field}» muss eine Zahl ab 0 mit höchstens {scale} Nachkommastellen sein."));
        }

        return value;
    }

    /// <summary>Menge ab 0 (<c>decimal(12,2)</c>).</summary>
    public static decimal Quantity(decimal value, string field) => NonNegative(value, MaxQuantity, Scale, field);

    /// <summary>Menge &gt; 0 (<c>decimal(12,2)</c>).</summary>
    public static decimal PositiveQuantity(decimal value, string field)
    {
        if (value <= 0m)
        {
            throw new BusinessRuleViolationException(WmsRuleNames.QuantityInvalid, $"«{field}» muss grösser als 0 sein.");
        }

        return Quantity(value, field);
    }

    /// <summary>Abmessung oder Volumen ab 0 (<c>decimal(10,2)</c>).</summary>
    public static decimal Measure(decimal value, string field) => NonNegative(value, MaxMeasure, Scale, field);

    /// <summary>Betrag ab 0 (<c>decimal(18,2)</c>).</summary>
    public static decimal Money(decimal value, string field) => NonNegative(value, MaxMoney, Scale, field);

    /// <summary>Leere Guid wird <c>null</c>.</summary>
    public static Guid? OptionalId(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    /// <summary>Pflicht-Id; leer ergibt <paramref name="rule"/>.</summary>
    public static Guid RequiredId(Guid value, string rule, string field) =>
        value != Guid.Empty
            ? value
            : throw new BusinessRuleViolationException(rule, $"Bitte «{field}» wählen.");

    /// <summary>Menge in Texten: höchstens zwei Nachkommastellen, Punkt als Trenner.</summary>
    public static string FormatQuantity(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
