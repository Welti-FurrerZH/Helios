using System.Globalization;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Item.Domain.Prices;

/// <summary>
/// Preis eines Artikels in einer Gültigkeitsperiode einer Preisliste, in Hauswährung
/// (Altsystem: <c>tblItemPriceDetail</c>, Raster «Preise» der Maske «Artikelpreise»).
/// </summary>
/// <remarks>
/// Eine Mengenstaffel kennt das Altsystem nicht: Je Periode und Artikel gibt es genau einen
/// Preis je Einheit. Ein Preis von 0 gilt in der Preisfindung als «kein Preis»
/// (<c>udf_ITEM_GetItemPrice</c>: <c>ISNULL(@decPrice, 0) = 0</c>), siehe <see cref="PriceFinder"/>.
/// </remarks>
public sealed class ItemPrice : AuditableEntity<ItemPriceId>
{
    /// <summary>Grösster Betrag (Altsystem: <c>decimal(10,2)</c>).</summary>
    public const decimal PriceMax = 99_999_999.99m;

    /// <summary>Kleinster Betrag. Negative Preise sind wie im Altsystem möglich (z. B. Abzüge).</summary>
    public const decimal PriceMin = -PriceMax;

    private ItemPrice(ItemPriceId id)
        : base(id)
    {
    }

    private ItemPrice()
    {
    }

    /// <summary>Periode, in der der Preis gilt.</summary>
    public PriceListPeriodId PeriodId { get; private set; }

    /// <summary>Artikel, für den der Preis gilt.</summary>
    public ItemId ItemId { get; private set; }

    /// <summary>Preis je Einheit in Hauswährung, zwei Nachkommastellen (Altsystem: <c>decPrice</c>).</summary>
    public decimal Price { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblItemPriceDetail.intPriceDID</c>), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public static ItemPrice Create(ItemPriceId id, PriceListPeriodId periodId, ItemId itemId, decimal price, int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id des Preises darf nicht leer sein.", nameof(id));
        }

        if (periodId.IsEmpty)
        {
            throw new ArgumentException("Der Preis braucht eine Periode.", nameof(periodId));
        }

        if (itemId.IsEmpty)
        {
            throw new ArgumentException("Der Preis braucht einen Artikel.", nameof(itemId));
        }

        var entry = new ItemPrice(id) { PeriodId = periodId, ItemId = itemId, LegacyId = legacyId };
        entry.ChangePrice(price);
        return entry;
    }

    /// <summary>Ändert den Preis.</summary>
    public void ChangePrice(decimal price)
    {
        EnsurePrice(price);
        Price = price;
    }

    /// <summary>Prüft Wertebereich und Genauigkeit eines Preises.</summary>
    public static void EnsurePrice(decimal price)
    {
        if (price < PriceMin || price > PriceMax)
        {
            throw new BusinessRuleViolationException(
                "item.price.out_of_range",
                $"Der Preis muss zwischen {PriceMin.ToString("0.##", CultureInfo.InvariantCulture)} und {PriceMax.ToString("0.##", CultureInfo.InvariantCulture)} liegen.");
        }

        if (decimal.Round(price, 2) != price)
        {
            throw new BusinessRuleViolationException(
                "item.price.precision",
                "Der Preis darf höchstens zwei Nachkommastellen haben.");
        }
    }
}
