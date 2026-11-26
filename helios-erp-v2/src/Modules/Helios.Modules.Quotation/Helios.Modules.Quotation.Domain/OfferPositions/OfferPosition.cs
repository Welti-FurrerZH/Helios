using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.OfferPositions;

/// <summary>
/// Position der Offerte: ein Artikel in einer Etappe mit Menge, Stunden bzw. Periode, Preis und
/// Rabatt, dazu die gerechneten Beträge in Haus- und Fremdwährung (Entwurf Offerte 3.4; Altsystem
/// <c>tblQuotationDetail</c>).
/// </summary>
/// <remarks>
/// <para>
/// Eigene Wurzel: Jede Position wird für sich und sofort gespeichert und trägt ihre eigene
/// Versionsmarke. Eine Änderung an einer Position ändert die Zeile der Offerte nicht.
/// </para>
/// <para>
/// Die Beträge rechnet nie die Position selbst, sondern der gemeinsame Rechenkern
/// <see cref="PriceCalculator"/> über die Abbildung <see cref="OfferPricingMapping"/>; die
/// Position übernimmt das Ergebnis mit <see cref="ApplyCalculation"/>.
/// </para>
/// </remarks>
public sealed class OfferPosition : AuditableEntity<OfferPositionId>
{
    public const int ItemNumberMaxLength = 50;
    public const int ItemNameMaxLength = 500;

    /// <summary>Grösster Betrag einer Menge oder Periode (Spalte decimal(10,2)).</summary>
    public const decimal QuantityMax = 99_999_999.99m;

    /// <summary>Grösster Preis je Einheit, den die Eingabe annimmt (wie die Maske «Artikel»).</summary>
    public const decimal UnitPriceMax = 99_999_999.99m;

    /// <summary>Grösster Betrag, den eine Spalte decimal(18,2) fasst.</summary>
    public const decimal AmountMax = 9_999_999_999_999_999.99m;

    /// <summary>Stellen nach dem Komma von Menge, Periode, Preis und Rabatt.</summary>
    public const int Decimals = 2;

    private OfferPosition(OfferPositionId id)
        : base(id)
    {
    }

    private OfferPosition()
    {
    }

    /// <summary>Die Offerte (gleiches Modul; Altsystem <c>intQuotationID</c>).</summary>
    public Guid OfferId { get; private set; }

    /// <summary>Die Etappe der Offerte (Altsystem <c>intQuotationTaskID</c>).</summary>
    public Guid StageId { get; private set; }

    /// <summary>Art der Position; beim Einfügen festgehalten (Entwurf 3.4, Vertrag 4.2).</summary>
    public PriceLineKind Kind { get; private set; }

    /// <summary>Reihenfolge innerhalb der Etappe.</summary>
    public int SortOrder { get; private set; }

    public Guid ItemId { get; private set; }

    public string ItemNumber { get; private set; } = string.Empty;

    public string ItemName { get; private set; } = string.Empty;

    public int UnitNumber { get; private set; }

    public bool IsDiscountAllowed { get; private set; }

    public bool IsFlatPrice { get; private set; }

    public Guid? VatCodeId { get; private set; }

    /// <summary>Stunden (Dienstleistung) bzw. Periode (Miete, Lagermiete); bei anderen Arten ohne Wirkung.</summary>
    public decimal Period { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal UnitPriceForeign { get; private set; }

    /// <summary>
    /// Rabatt der Zeile in Prozent. Nach jeder Rechnung steht hier der wirksame Rabatt
    /// <c>r*</c> (Vertrag 4.3, RK-4).
    /// </summary>
    public decimal DiscountPercent { get; private set; }

    /// <summary>Netto <c>N</c> (Altsystem <c>decNetAmount</c>).</summary>
    public decimal NetAmount { get; private set; }

    /// <summary>Rabattbetrag <c>D</c> (Altsystem <c>decDiscAmount</c>).</summary>
    public decimal DiscountAmount { get; private set; }

    /// <summary>Zeilentotal <c>T</c> (Altsystem <c>decGrossAmount</c>).</summary>
    public decimal TotalAmount { get; private set; }

    public decimal NetAmountForeign { get; private set; }

    public decimal DiscountAmountForeign { get; private set; }

    public decimal TotalAmountForeign { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblQuotationDetail.intQuotationDetailID</c>), nur für übernommene Zeilen.</summary>
    public int? LegacyId { get; private set; }

    /// <summary>Stunden bzw. Periode gehen in die Zeile ein (Vertrag 4.3, RK-2).</summary>
    public bool UsesFactor => PriceLineKinds.UsesFactor(Kind) && !IsFlatPrice;

    /// <summary>
    /// Legt eine neue Position an. Prüft Art, Artikelangaben und Eingaben; die Beträge bleiben 0,
    /// bis die Offerte neu gerechnet ist.
    /// </summary>
    public static OfferPosition Create(
        OfferPositionId id,
        Guid offerId,
        Guid stageId,
        PriceLineKind kind,
        int sortOrder,
        OfferPositionItem item,
        OfferPositionValues values)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(values);
        EnsureIdentity(id, offerId, stageId);
        if (!Enum.IsDefined(kind))
        {
            throw new BusinessRuleViolationException("quotation.offer_position.kind_invalid", "Die Art der Position ist ungültig.");
        }

        if (item.ItemId == Guid.Empty)
        {
            throw new BusinessRuleViolationException("quotation.offer_position.item_required", "Der Artikel ist erforderlich.");
        }

        CheckValues(values);

        var position = new OfferPosition(id)
        {
            OfferId = offerId,
            StageId = stageId,
            Kind = kind,
            SortOrder = sortOrder,
        };
        position.ApplyItem(item, truncate: false);
        position.ApplyValues(values);
        return position;
    }

    /// <summary>
    /// Übernahme aus dem Altsystem: Eingaben und Beträge werden unverändert übernommen und nicht
    /// neu gerechnet (Entwurf 7). Zu lange Texte werden gekürzt; Grenzen der Eingabe gelten nicht.
    /// </summary>
    public static OfferPosition FromLegacy(
        OfferPositionId id,
        Guid offerId,
        Guid stageId,
        int legacyId,
        PriceLineKind kind,
        int sortOrder,
        OfferPositionItem item,
        OfferPositionValues values,
        PriceAmounts home,
        PriceAmounts foreign)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(foreign);
        EnsureIdentity(id, offerId, stageId);

        var position = new OfferPosition(id)
        {
            OfferId = offerId,
            StageId = stageId,
            Kind = Enum.IsDefined(kind) ? kind : PriceLineKind.Other,
            SortOrder = sortOrder,
            LegacyId = legacyId,
        };
        position.ApplyItem(item, truncate: true);
        position.ApplyValues(values);
        position.ApplyAmounts(home, foreign);
        return position;
    }

    /// <summary>Ändert Menge, Periode, Preise und Rabatt. Die Beträge folgen mit der nächsten Rechnung.</summary>
    public void Change(OfferPositionValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        CheckValues(values);
        ApplyValues(values);
    }

    /// <summary>Setzt den Rabatt der Zeile (Leiste «Rabatt (%)», RK-7).</summary>
    public void ChangeDiscountPercent(decimal discountPercent)
    {
        CheckDiscount(discountPercent);
        DiscountPercent = discountPercent;
    }

    /// <summary>Setzt den Preis in Fremdwährung neu, z. B. nach einem Wechsel von Währung oder Kurs (Entwurf 4.5).</summary>
    public void ChangeUnitPriceForeign(decimal unitPriceForeign)
    {
        CheckNumber(unitPriceForeign, AmountMax, "quotation.offer_position.price_invalid", "Der Preis in Fremdwährung");
        UnitPriceForeign = unitPriceForeign;
    }

    /// <summary>
    /// Übernimmt das Ergebnis des Rechenkerns: wirksamer Rabatt und Beträge (Vertrag 4.3, RK-4:
    /// gespeichert wird <c>r*</c>). Die Rabattstufen 2 bis 4 sind bei der Offerte 0; ihr Betrag
    /// zählt trotzdem zum Rabattbetrag, damit <c>T = N − D</c> immer gilt.
    /// </summary>
    /// <exception cref="ArgumentException">Das Ergebnis gehört zu einer anderen Position.</exception>
    public void ApplyCalculation(PriceLineResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Key != Id.Value)
        {
            throw new ArgumentException("Das Ergebnis gehört zu einer anderen Position.", nameof(result));
        }

        DiscountPercent = result.EffectiveDiscountPercent;
        ApplyAmounts(result.Home, result.Foreign);
    }

    /// <summary>
    /// Kopie in eine andere Etappe oder Offerte: Artikelangaben, Eingaben und Beträge bleiben,
    /// Preise werden nicht neu bestimmt (Entwurf 5.5).
    /// </summary>
    public OfferPosition CopyTo(OfferPositionId id, Guid offerId, Guid stageId)
    {
        EnsureIdentity(id, offerId, stageId);
        var copy = new OfferPosition(id)
        {
            OfferId = offerId,
            StageId = stageId,
            Kind = Kind,
            SortOrder = SortOrder,
            ItemId = ItemId,
            ItemNumber = ItemNumber,
            ItemName = ItemName,
            UnitNumber = UnitNumber,
            IsDiscountAllowed = IsDiscountAllowed,
            IsFlatPrice = IsFlatPrice,
            VatCodeId = VatCodeId,
            Period = Period,
            Quantity = Quantity,
            UnitPrice = UnitPrice,
            UnitPriceForeign = UnitPriceForeign,
            DiscountPercent = DiscountPercent,
            NetAmount = NetAmount,
            DiscountAmount = DiscountAmount,
            TotalAmount = TotalAmount,
            NetAmountForeign = NetAmountForeign,
            DiscountAmountForeign = DiscountAmountForeign,
            TotalAmountForeign = TotalAmountForeign,
        };
        return copy;
    }

    /// <summary>Prüft Eingaben, ohne etwas zu ändern. Wirft <see cref="BusinessRuleViolationException"/>.</summary>
    public static void CheckValues(OfferPositionValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        CheckNumber(values.Quantity, QuantityMax, "quotation.offer_position.quantity_invalid", "Die Menge");
        CheckNumber(values.Period, QuantityMax, "quotation.offer_position.period_invalid", "Die Periode");
        CheckNumber(values.UnitPrice, UnitPriceMax, "quotation.offer_position.price_invalid", "Der Preis");
        CheckNumber(values.UnitPriceForeign, AmountMax, "quotation.offer_position.price_invalid", "Der Preis in Fremdwährung");
        CheckDiscount(values.DiscountPercent);
    }

    /// <summary>Eine Zahl hat höchstens zwei Nachkommastellen (Spalten decimal(…,2)).</summary>
    public static bool HasValidDecimals(decimal value) => decimal.Round(value, Decimals) == value;

    private static void CheckNumber(decimal value, decimal max, string rule, string fieldName)
    {
        if (!HasValidDecimals(value))
        {
            throw new BusinessRuleViolationException(rule, fieldName + " darf höchstens zwei Nachkommastellen haben.");
        }

        if (Math.Abs(value) > max)
        {
            throw new BusinessRuleViolationException(rule, fieldName + " ist zu gross.");
        }
    }

    private static void CheckDiscount(decimal discountPercent)
    {
        if (discountPercent is < 0m or > 100m || decimal.Round(discountPercent, Decimals) != discountPercent)
        {
            throw new BusinessRuleViolationException(
                "quotation.offer_position.discount_invalid",
                "Der Rabatt muss zwischen 0 und 100 % liegen und darf höchstens zwei Nachkommastellen haben.");
        }
    }

    private static void EnsureIdentity(OfferPositionId id, Guid offerId, Guid stageId)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Position darf nicht leer sein.", nameof(id));
        }

        if (offerId == Guid.Empty)
        {
            throw new ArgumentException("Die Offerte der Position darf nicht leer sein.", nameof(offerId));
        }

        if (stageId == Guid.Empty)
        {
            throw new ArgumentException("Die Etappe der Position darf nicht leer sein.", nameof(stageId));
        }
    }

    private void ApplyItem(OfferPositionItem item, bool truncate)
    {
        ItemId = item.ItemId;
        ItemNumber = Text(item.ItemNumber, ItemNumberMaxLength, truncate, "Die Artikelnummer");
        ItemName = Text(item.ItemName, ItemNameMaxLength, truncate, "Die Bezeichnung des Artikels");
        UnitNumber = item.UnitNumber;
        IsDiscountAllowed = item.IsDiscountAllowed;
        IsFlatPrice = item.IsFlatPrice;
        VatCodeId = item.VatCodeId is { } vatCodeId && vatCodeId != Guid.Empty ? vatCodeId : null;
    }

    private void ApplyValues(OfferPositionValues values)
    {
        Quantity = values.Quantity;
        Period = values.Period;
        UnitPrice = values.UnitPrice;
        UnitPriceForeign = values.UnitPriceForeign;
        DiscountPercent = values.DiscountPercent;
    }

    private void ApplyAmounts(PriceAmounts home, PriceAmounts foreign)
    {
        foreach (var amount in new[] { home.Net, home.Discount, home.Total, foreign.Net, foreign.Discount, foreign.Total })
        {
            if (Math.Abs(amount) > AmountMax)
            {
                throw new BusinessRuleViolationException(
                    "quotation.offer_position.amount_too_large",
                    "Der Betrag der Position ist zu gross. Bitte Menge, Periode oder Preis prüfen.");
            }
        }

        NetAmount = home.Net;
        DiscountAmount = home.Discount;
        TotalAmount = home.Total;
        NetAmountForeign = foreign.Net;
        DiscountAmountForeign = foreign.Discount;
        TotalAmountForeign = foreign.Total;
    }

    private static string Text(string? value, int maxLength, bool truncate, string fieldName)
    {
        var trimmed = (value ?? string.Empty).Trim();
        if (trimmed.Length <= maxLength)
        {
            return trimmed;
        }

        return truncate
            ? trimmed[..maxLength]
            : throw new BusinessRuleViolationException(
                "quotation.offer_position.text_too_long",
                $"{fieldName} darf höchstens {maxLength} Zeichen lang sein.");
    }
}
