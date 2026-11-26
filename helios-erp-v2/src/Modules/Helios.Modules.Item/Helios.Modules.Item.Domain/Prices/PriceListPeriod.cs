using Helios.Shared.Domain.Exceptions;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Item.Domain.Prices;

/// <summary>
/// Gültigkeitsperiode einer Preisliste: Die Preise der Periode gelten vom Von- bis zum Bis-Datum,
/// beide Tage inklusive (Altsystem: Zeile in <c>tblItemPrice</c> mit <c>intParentID</c> = Id der
/// Preisliste, Knoten «Artikel-Preislistendetail»).
/// </summary>
/// <remarks>
/// Das Altsystem hat die Perioden 2015 nachträglich eingeführt
/// (<c>usp_SYST_CreateItemPriceListChild</c>): Jede Liste erhielt eine Periode 01.01.2007 bis
/// 31.12.2030, an die ihre Preise umgehängt wurden. Die Preisfindung
/// (<c>udf_ITEM_GetItemPrice</c>) sucht seither in den Perioden der Liste.
/// </remarks>
public sealed class PriceListPeriod : AuditableEntity<PriceListPeriodId>
{
    public const int NameMaxLength = 200;

    private PriceListPeriod(PriceListPeriodId id)
        : base(id)
    {
        Name = string.Empty;
    }

    private PriceListPeriod()
    {
        Name = string.Empty;
    }

    /// <summary>Preisliste, zu der die Periode gehört.</summary>
    public PriceListId PriceListId { get; private set; }

    /// <summary>Bezeichnung der Periode; darf leer sein (dann zeigt die Maske den Zeitraum).</summary>
    public string Name { get; private set; }

    /// <summary>Erster Tag, an dem die Preise gelten.</summary>
    public DateOnly ValidFrom { get; private set; }

    /// <summary>Letzter Tag, an dem die Preise gelten.</summary>
    public DateOnly ValidTo { get; private set; }

    /// <summary>Schlüssel im Altsystem (<c>tblItemPrice.intPriceID</c> der Kindzeile), nur für migrierte Zeilen.</summary>
    public int? LegacyId { get; private set; }

    public static PriceListPeriod Create(
        PriceListPeriodId id,
        PriceListId priceListId,
        string? name,
        DateOnly validFrom,
        DateOnly validTo,
        int? legacyId = null)
    {
        if (id.IsEmpty)
        {
            throw new ArgumentException("Die Id der Periode darf nicht leer sein.", nameof(id));
        }

        if (priceListId.IsEmpty)
        {
            throw new ArgumentException("Die Periode braucht eine Preisliste.", nameof(priceListId));
        }

        var period = new PriceListPeriod(id) { PriceListId = priceListId, LegacyId = legacyId };
        period.Change(name, validFrom, validTo);
        return period;
    }

    /// <summary>Ändert Bezeichnung und Gültigkeit der Periode.</summary>
    public void Change(string? name, DateOnly validFrom, DateOnly validTo)
    {
        var newName = PriceList.NormalizeName(name);
        if (newName.Length > NameMaxLength)
        {
            throw new BusinessRuleViolationException(
                "item.price_period.name_too_long",
                $"Die Bezeichnung darf höchstens {NameMaxLength} Zeichen lang sein.");
        }

        if (validTo < validFrom)
        {
            throw new BusinessRuleViolationException(
                "item.price_period.validity_invalid",
                "Das Bis-Datum darf nicht vor dem Von-Datum liegen.");
        }

        Name = newName;
        ValidFrom = validFrom;
        ValidTo = validTo;
    }

    /// <summary>Gibt an, ob die Periode am Stichtag gilt (Von- und Bis-Datum zählen mit).</summary>
    public bool Covers(DateOnly date) => date >= ValidFrom && date <= ValidTo;

    /// <summary>Gibt an, ob sich die Periode mit dem Zeitraum überschneidet (Randtage zählen mit).</summary>
    public bool Overlaps(DateOnly from, DateOnly to) => ValidFrom <= to && from <= ValidTo;

    /// <summary>
    /// Stellt sicher, dass sich ein Zeitraum mit keiner anderen Periode derselben Preisliste
    /// überschneidet. Das Altsystem prüft das nicht; seine Preisfindung nimmt bei einer
    /// Überschneidung die zufällig erste Zeile (<c>TOP 1</c> ohne Sortierung).
    /// </summary>
    /// <param name="others">Die (nicht gelöschten) Perioden der Preisliste.</param>
    /// <param name="except">Die Periode, die gerade geändert wird; <c>null</c> beim Anlegen.</param>
    public static void EnsureNoOverlap(
        IEnumerable<PriceListPeriod> others,
        PriceListPeriodId? except,
        DateOnly validFrom,
        DateOnly validTo)
    {
        ArgumentNullException.ThrowIfNull(others);

        var conflict = others.FirstOrDefault(other =>
            !other.IsDeleted
            && (except is null || other.Id != except.Value)
            && other.Overlaps(validFrom, validTo));

        if (conflict is not null)
        {
            throw new BusinessRuleViolationException(
                "item.price_period.overlap",
                $"Die Gültigkeit überschneidet sich mit der Periode {conflict.ValidFrom:dd.MM.yyyy} bis {conflict.ValidTo:dd.MM.yyyy} derselben Preisliste.");
        }
    }
}
