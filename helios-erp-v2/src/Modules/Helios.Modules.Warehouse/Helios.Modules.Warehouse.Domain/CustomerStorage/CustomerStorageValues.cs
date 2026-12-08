using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Warehouse.Domain.CustomerStorage;

/// <summary>
/// Bewegungsart einer Zeile des Güterjournals (Altsystem <c>intMoveType</c>; Entwurf Kundenlager 3.6).
/// Die Altdaten kennen zusätzlich die Werte 5 bis 7 ohne bekannte Bedeutung; sie bleiben als Zahl
/// erhalten (<see cref="GoodsJournalEntry.Movement"/>).
/// </summary>
public enum GoodsMovement
{
    /// <summary>«Einlagerung»: das Gut kommt an einen Lagerort bzw. die Menge steigt.</summary>
    StoreIn = 1,

    /// <summary>«Auslagerung»: die Rücknahme steigt; ganz ausgelagert verlässt das Gut den Lagerort.</summary>
    Remove = 2,

    /// <summary>«Umlagerung»: anderer Lagerort, Menge unverändert (Typliste 1009 ohne Text, F-KL-10).</summary>
    Relocate = 3,
}

/// <summary>Art im Dialog «Buchung» am Gut (Typliste 1009, R-KL-27).</summary>
public enum GoodsBookingKind
{
    /// <summary>«Einlagerung»: Menge erhöhen.</summary>
    StoreIn = 1,

    /// <summary>«Auslagerung»: Rücknahme erhöhen.</summary>
    Remove = 2,
}

/// <summary>Stellen, Längen und Prüfungen des Kundenlagers (Entwurf Kundenlager 3.6).</summary>
public static class CustomerStorageValues
{
    /// <summary>Mengen: <c>numeric(10,2)</c> wie im Original.</summary>
    public const int QuantityPrecision = 10;

    /// <summary>Gewichte: <c>numeric(18,2)</c> wie im Original.</summary>
    public const int WeightPrecision = 18;

    /// <summary>Nachkommastellen von Mengen und Gewichten.</summary>
    public const int Scale = 2;

    /// <summary>Grösste Menge in <c>numeric(10,2)</c>.</summary>
    public const decimal QuantityMax = 99_999_999.99m;

    /// <summary>Grösstes Gewicht in <c>numeric(18,2)</c>.</summary>
    public const decimal WeightMax = 9_999_999_999_999_999.99m;

    /// <summary>Höchstlänge einer neuen Beschreibung (das Original kennt keine Grenze; Übernommenes bleibt ungekürzt).</summary>
    public const int DescriptionMaxLength = 1000;

    /// <summary>Höchstlänge neuer Bemerkungen.</summary>
    public const int RemarksMaxLength = 4000;

    /// <summary>Höchstlänge eines neuen Eigentümers.</summary>
    public const int OwnerMaxLength = 500;

    /// <summary>Höchstlänge eines neuen Journaltexts (wie das Mietkonto, <c>RentalValues.TextMaxLength</c>).</summary>
    public const int TextMaxLength = 1000;

    /// <summary>Höchstlänge der Audit-Namen.</summary>
    public const int AuditUserMaxLength = 100;

    /// <summary>R-KL-30: höchstens so viele neue Güter auf einmal.</summary>
    public const int MaxNewGoods = 1000;

    /// <summary>Die Zahl hat höchstens zwei Nachkommastellen.</summary>
    public static bool HasValidScale(decimal value) => decimal.Round(value, Scale) == value;

    /// <summary>Eine Menge grösser als 0 mit höchstens zwei Nachkommastellen, die in <c>numeric(10,2)</c> passt.</summary>
    public static bool IsPositiveQuantity(decimal value) => value > 0m && value <= QuantityMax && HasValidScale(value);

    /// <summary>Menge einer Buchung: grösser als 0, höchstens zwei Nachkommastellen.</summary>
    public static decimal PositiveQuantity(decimal quantity) =>
        IsPositiveQuantity(quantity)
            ? quantity
            : throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.QuantityInvalid,
                "Die Menge muss grösser als 0 sein und darf höchstens zwei Nachkommastellen haben.");

    /// <summary>Menge eines Guts im Stamm: ab 0, höchstens zwei Nachkommastellen.</summary>
    public static decimal GoodQuantity(decimal quantity) =>
        quantity >= 0m && quantity <= QuantityMax && HasValidScale(quantity)
            ? quantity
            : throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.GoodQuantityInvalid,
                "Die Menge darf nicht negativ sein und höchstens zwei Nachkommastellen haben.");

    /// <summary>Nettogewicht: ab 0, höchstens zwei Nachkommastellen.</summary>
    public static decimal NetWeight(decimal netWeight) =>
        netWeight >= 0m && netWeight <= WeightMax && HasValidScale(netWeight)
            ? netWeight
            : throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.WeightInvalid,
                "Das Nettogewicht darf nicht negativ sein und höchstens zwei Nachkommastellen haben.");

    /// <summary>Eine Summe von Mengen muss in <c>numeric(10,2)</c> passen.</summary>
    public static decimal CheckedTotal(decimal total) =>
        Math.Abs(total) <= QuantityMax
            ? total
            : throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.QuantityInvalid,
                $"Die Menge darf im Betrag nicht grösser als {QuantityMax} sein.");

    /// <summary>Freitext ohne Rand, höchstens <paramref name="maxLength"/> Zeichen; <c>null</c> wird leer.</summary>
    public static string Text(string? value, int maxLength, string fieldName)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= maxLength
            ? text
            : throw new BusinessRuleViolationException(
                CustomerStorageRuleNames.TextTooLong,
                $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
    }

    /// <summary>Text mit Höchstlänge ohne Ausnahme (erzeugte Journaltexte).</summary>
    public static string Truncate(string? value, int maxLength)
    {
        var text = (value ?? string.Empty).Trim();
        return text.Length <= maxLength ? text : text[..maxLength].TrimEnd();
    }

    /// <summary>Für die Übernahme: auf zwei Stellen gerundet und in den Bereich der Spalte gekappt, nie eine Ausnahme.</summary>
    public static decimal LenientQuantity(decimal? value) => Lenient(value, QuantityMax);

    /// <summary>Für die Übernahme: Gewicht auf zwei Stellen gerundet und gekappt.</summary>
    public static decimal LenientWeight(decimal? value) => Lenient(value, WeightMax);

    /// <summary>Pflicht-Valuta.</summary>
    public static DateOnly RequiredDate(DateOnly value) =>
        value != default
            ? value
            : throw new BusinessRuleViolationException(CustomerStorageRuleNames.ValueDateRequired, "Das Datum (Valuta) ist ein Pflichtfeld.");

    /// <summary>Leere Id wird <c>null</c>.</summary>
    public static Guid? OptionalId(Guid? value) => value is { } id && id != Guid.Empty ? id : null;

    private static decimal Lenient(decimal? value, decimal max)
    {
        var rounded = decimal.Round(value ?? 0m, Scale, MidpointRounding.AwayFromZero);
        return Math.Abs(rounded) <= max ? rounded : Math.Sign(rounded) * max;
    }
}

/// <summary>
/// Namen der Regeln des Kundenlagers (<see cref="BusinessRuleViolationException.Rule"/>; Entwurf Kundenlager 8.2
/// «CustomerStorageErrors»): <c>warehouse.customerstorage.&lt;regel&gt;</c> für die Maske «Kundenlager»,
/// <c>warehouse.goods.&lt;regel&gt;</c> für «Güter», <c>warehouse.goodscorrections.&lt;regel&gt;</c> für die Korrektur.
/// </summary>
public static class CustomerStorageRuleNames
{
    public const string StoragePrefix = "warehouse.customerstorage.";

    public const string GoodsPrefix = "warehouse.goods.";

    public const string CorrectionsPrefix = "warehouse.goodscorrections.";

    /// <summary>R-KL-27, R-KL-29: Menge einer Buchung grösser als 0 mit höchstens zwei Nachkommastellen.</summary>
    public const string QuantityInvalid = StoragePrefix + "quantity_invalid";

    /// <summary>R-KL-27: Die Menge im Dialog «Buchung» ist ganzzahlig (<c>XW:743</c>).</summary>
    public const string QuantityNotWhole = StoragePrefix + "quantity_not_whole";

    /// <summary>R-KL-27: Auslagerung über den Bestand des Guts (Original: still gekürzt).</summary>
    public const string QuantityExceedsBalance = StoragePrefix + "quantity_exceeds_balance";

    /// <summary>A-KL-22: Buchung und Auslagerung nur für Güter an Lager.</summary>
    public const string GoodNotStored = StoragePrefix + "good_not_stored";

    /// <summary>Eingelagert wird nur ein Gut mit einer Menge grösser als 0 (R-KL-20).</summary>
    public const string GoodWithoutQuantity = StoragePrefix + "good_without_quantity";

    /// <summary>Ein Lagerort oder eine Lagermiete-Zeile fehlt.</summary>
    public const string LocationRequired = StoragePrefix + "location_required";

    /// <summary>Die Lagermiete-Zeile fehlt (5.4: «Bitte die Lagermiete-Zeile wählen»).</summary>
    public const string LineRequired = StoragePrefix + "line_required";

    /// <summary>Der Lagerort ist für Güter nicht wählbar (R-KL-01 bis R-KL-03).</summary>
    public const string LocationNotSelectable = StoragePrefix + "location_not_selectable";

    /// <summary>R-KL-26: Das Gut gehört nicht dem Kunden des Auftrags.</summary>
    public const string GoodOfOtherCustomer = StoragePrefix + "good_of_other_customer";

    /// <summary>5.1: Der Auftrag hat keine Lagermiete-Position.</summary>
    public const string NoWarehouseRentPositions = StoragePrefix + "no_warehouse_rent_positions";

    /// <summary>5.1: Die Suche über die Güter ergäbe zu viele Aufträge.</summary>
    public const string TooManyHits = StoragePrefix + "too_many_hits";

    /// <summary>Das Datum (Valuta) fehlt.</summary>
    public const string ValueDateRequired = StoragePrefix + "value_date_required";

    /// <summary>R-KL-32, R-KL-33: «Eintrag ist gesperrt!» – das Gut hat Bestand an Lager.</summary>
    public const string GoodLocked = GoodsPrefix + "locked";

    /// <summary>R-KL-31: Die Menge eines Guts an Lager ändert sich nur über Buchungen (F-KL-15).</summary>
    public const string QuantityLocked = GoodsPrefix + "quantity_locked";

    /// <summary>Menge des Guts negativ oder mit mehr als zwei Nachkommastellen.</summary>
    public const string GoodQuantityInvalid = GoodsPrefix + "quantity_invalid";

    /// <summary>Nettogewicht negativ oder mit mehr als zwei Nachkommastellen.</summary>
    public const string WeightInvalid = GoodsPrefix + "weight_invalid";

    /// <summary>A-KL-16: Die Etiketten-Nr. ist beim Kunden schon vergeben.</summary>
    public const string LabelInUse = GoodsPrefix + "label_in_use";

    /// <summary>Die Etiketten-Nr. ist negativ oder liegt nicht im Bereich (Objekt bzw. Kiste).</summary>
    public const string LabelInvalid = GoodsPrefix + "label_invalid";

    /// <summary>Der Bereich der Etiketten-Nr. (Objekt bis 599'999) ist ausgeschöpft.</summary>
    public const string LabelRangeExhausted = GoodsPrefix + "label_range_exhausted";

    /// <summary>R-KL-30: 1 bis 1000 neue Güter.</summary>
    public const string CountInvalid = GoodsPrefix + "count_invalid";

    /// <summary>Kunde fehlt.</summary>
    public const string CustomerRequired = GoodsPrefix + "customer_required";

    /// <summary>R-KL-33: Transfer zum selben Kunden.</summary>
    public const string TransferSameCustomer = GoodsPrefix + "transfer_same_customer";

    /// <summary>Ein Text ist zu lang.</summary>
    public const string TextTooLong = GoodsPrefix + "text_too_long";

    /// <summary>R-KL-42: Die Valuta einer Journalzeile ist Pflicht.</summary>
    public const string CorrectionValueDateRequired = CorrectionsPrefix + "value_date_required";

    /// <summary>R-KL-42: Der korrigierte Text ist zu lang.</summary>
    public const string CorrectionTextTooLong = CorrectionsPrefix + "text_too_long";
}
