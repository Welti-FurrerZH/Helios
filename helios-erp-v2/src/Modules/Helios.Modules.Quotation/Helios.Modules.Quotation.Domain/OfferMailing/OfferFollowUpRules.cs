using System.Globalization;
using Helios.Modules.Quotation.Domain.Offers;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Quotation.Domain.OfferMailing;

/// <summary>Warum eine Offerte beim Nachfassen übergangen wird (Entwurf «Offerte» 5.9).</summary>
/// <remarks>Gespeichert wird nichts davon; die Werte erscheinen im Ergebnis eines Laufs.</remarks>
public enum OfferFollowUpSkipReason
{
    /// <summary>Nichts spricht dagegen: Die Offerte ist fällig.</summary>
    None = 0,

    /// <summary>Die Offerte ist gelöscht.</summary>
    Deleted,

    /// <summary>Der Status ist nicht «Offerte erfasst» (1).</summary>
    NotOpen,

    /// <summary>Die Offerte ist in einen Auftrag umgewandelt.</summary>
    Ordered,

    /// <summary>Die Offerte ist nicht nach dem eingestellten Stichdatum erstellt (F-21).</summary>
    CreatedTooEarly,

    /// <summary>Samstag oder Sonntag: kein Nachfassen (Original <c>…4Recalculation.sql:30-31</c>, F-26).</summary>
    Weekend,

    /// <summary>Das Offertdatum liegt weniger als die eingestellten Tage zurück.</summary>
    NotYetDue,

    /// <summary>Der Bereich hat keinen Mailtext mit der Verwendung «Nachfass-Mail».</summary>
    NoMailText,

    /// <summary>Der Mailtext des Bereichs hat keinen Textblock.</summary>
    NoTextBlock,

    /// <summary>Pauschalofferten sind durch die Einstellung vom Nachfassen ausgenommen (C-043).</summary>
    FlatRateExcluded,

    /// <summary>Das Total der Offerte ist 0 (F-23): Es gibt nichts zu rabattieren.</summary>
    ZeroTotal,

    /// <summary>Die Kundenadresse (oder ihre Kontaktperson) hat keine E-Mail.</summary>
    NoRecipientEmail,

    /// <summary>Der Textblock enthält Platzhalter, die die Nachfass-Mail nicht ersetzen kann (A-034).</summary>
    MailTextInvalid,
}

/// <summary>Was über eine Offerte bekannt sein muss, um zu entscheiden, ob sie nachgefasst wird.</summary>
/// <param name="StatusNumber">Status der Offerte (Typgruppe 1092).</param>
/// <param name="IsDeleted">Gelöscht.</param>
/// <param name="IsOrdered">In einen Auftrag umgewandelt.</param>
/// <param name="CreatedAt">Erstellt (bei übernommenen Offerten: im Altsystem).</param>
/// <param name="OfferDate">Offertdatum.</param>
/// <param name="DaysBack">Tage der Nachfass-Gruppe des Bereichs; <c>null</c>, wenn der Bereich keine hat.</param>
/// <param name="TextBlockCount">Anzahl nicht gelöschter Textblöcke der Nachfass-Gruppe.</param>
/// <param name="IsFlatRate">Modus «Pauschal».</param>
/// <param name="Total">Gesamtbetrag ohne MwSt. (bei «Pauschal» der Pauschalbetrag).</param>
/// <param name="HasRecipientEmail">Die Kundenadresse oder ihre Kontaktperson hat eine E-Mail.</param>
public sealed record OfferFollowUpFacts(
    int StatusNumber,
    bool IsDeleted,
    bool IsOrdered,
    DateTimeOffset CreatedAt,
    DateOnly OfferDate,
    int? DaysBack,
    int TextBlockCount,
    bool IsFlatRate,
    decimal Total,
    bool HasRecipientEmail);

/// <summary>Einstellungen, die über die Fälligkeit mitentscheiden.</summary>
/// <param name="CreatedAfter">Nur Offerten, die danach erstellt sind (F-21; Vorgabe 27.04.2026).</param>
/// <param name="IncludeFlatRateOffers">Pauschalofferten werden nachgefasst (C-043 vorläufig: ja, mit Rabatt auf den Pauschalbetrag).</param>
public sealed record OfferFollowUpPolicy(DateTimeOffset CreatedAfter, bool IncludeFlatRateOffers);

/// <summary>Die Preisrechnung einer Offerte, soweit der Zusatzrabatt sie braucht.</summary>
/// <param name="IsFlatRate">Modus «Pauschal».</param>
/// <param name="FlatTotal">Pauschalbetrag in Hauswährung.</param>
/// <param name="HeaderDiscountPercent">Gesamtrabatt des Kopfs.</param>
/// <param name="HomeCurrencyIsChf">Hauswährung CHF: der Pauschalbetrag wird auf 5 Rappen gerundet.</param>
public sealed record OfferFollowUpPricing(bool IsFlatRate, decimal FlatTotal, decimal HeaderDiscountPercent, bool HomeCurrencyIsChf);

/// <summary>Eine Position, soweit der Zusatzrabatt sie braucht.</summary>
public sealed record OfferFollowUpLine(Guid Id, PriceLineKind Kind, bool IsDiscountAllowed, decimal DiscountPercent);

/// <summary>Worauf der Zusatzrabatt wirkt.</summary>
public enum OfferFollowUpDiscountTarget
{
    /// <summary>Pauschalofferte: der Pauschalbetrag sinkt.</summary>
    FlatTotal,

    /// <summary>Gesamtrabatt ≠ 0: er steigt um den Satz.</summary>
    HeaderDiscount,

    /// <summary>Gesamtrabatt 0: der Rabatt jeder berechtigten Zeile steigt um den Satz.</summary>
    LineDiscounts,
}

/// <summary>Ergebnis von <see cref="OfferFollowUpRules.ApplyDiscount"/>.</summary>
/// <param name="Target">Worauf der Satz wirkt.</param>
/// <param name="FlatTotal">Neuer Pauschalbetrag (bei den anderen Zielen unverändert).</param>
/// <param name="HeaderDiscountPercent">Neuer Gesamtrabatt (bei den anderen Zielen unverändert).</param>
/// <param name="LineDiscounts">Neuer Rabatt je geänderter Zeile; Zeilen ohne Änderung fehlen.</param>
public sealed record OfferFollowUpDiscount(
    OfferFollowUpDiscountTarget Target,
    decimal FlatTotal,
    decimal HeaderDiscountPercent,
    IReadOnlyDictionary<Guid, decimal> LineDiscounts);

/// <summary>
/// Regeln des automatischen Nachfassens (Entwurf «Offerte» 5.9; Register C-022, C-043) als reine
/// Funktionen: Fälligkeit, Zeitfenster, Zusatzrabatt und die Schreibweise des Satzes.
/// </summary>
/// <remarks>
/// Ersetzt <c>usp_QUOT_RECA_GetQuotation4Recalculation</c> (Kandidaten) und den Rabattteil von
/// <c>usp_QUOT_RECA_CopyQuotationWithRecalculation</c>. Abweichungen: F-21 (ein einstellbares
/// Stichdatum), F-23 (Pauschal), F-24 (Zusatzrabatt in Prozentpunkten), F-25 (Satz ohne
/// überflüssige Nullen), F-26 (Wochentag aus dem Datum, Zeitfenster).
/// </remarks>
public static class OfferFollowUpRules
{
    /// <summary>Höchster Rabatt in Prozent.</summary>
    public const decimal MaximumPercent = 100m;

    /// <summary>Montag bis Freitag.</summary>
    public static bool IsWorkday(DateOnly day) => day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    /// <summary>
    /// Die Uhrzeit liegt im Versandfenster: ab <paramref name="from"/> (eingeschlossen) bis
    /// <paramref name="to"/> (ausgeschlossen). Liegt «bis» vor «von», reicht das Fenster über
    /// Mitternacht; sind beide gleich, ist es leer.
    /// </summary>
    public static bool IsInWindow(TimeOnly time, TimeOnly from, TimeOnly to) =>
        from <= to
            ? time >= from && time < to
            : time >= from || time < to;

    /// <summary>Der erste Tag, an dem eine Offerte fällig ist: Offertdatum plus Tage der Nachfass-Gruppe.</summary>
    public static DateOnly DueDate(DateOnly offerDate, int daysBack) => offerDate.AddDays(Math.Max(0, daysBack));

    /// <summary>
    /// Prüft die Fälligkeit (Entwurf 5.9): Status 1, nicht gelöscht, nicht umgewandelt, nach dem
    /// Stichdatum erstellt, Werktag, Offertdatum mindestens die Tage der Nachfass-Gruppe zurück,
    /// Gruppe mit Textblock, Pauschal zugelassen, Total &gt; 0, E-Mail beim Empfänger. Geprüft wird
    /// in dieser Reihenfolge; gemeldet wird der erste Grund.
    /// </summary>
    public static OfferFollowUpSkipReason Check(OfferFollowUpFacts facts, DateOnly today, OfferFollowUpPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(facts);
        ArgumentNullException.ThrowIfNull(policy);

        if (facts.IsDeleted)
        {
            return OfferFollowUpSkipReason.Deleted;
        }

        if (facts.StatusNumber != OfferStatus.Captured)
        {
            return OfferFollowUpSkipReason.NotOpen;
        }

        if (facts.IsOrdered)
        {
            return OfferFollowUpSkipReason.Ordered;
        }

        if (facts.CreatedAt <= policy.CreatedAfter)
        {
            return OfferFollowUpSkipReason.CreatedTooEarly;
        }

        if (!IsWorkday(today))
        {
            return OfferFollowUpSkipReason.Weekend;
        }

        if (facts.DaysBack is not { } daysBack)
        {
            return OfferFollowUpSkipReason.NoMailText;
        }

        if (facts.TextBlockCount <= 0)
        {
            return OfferFollowUpSkipReason.NoTextBlock;
        }

        if (DueDate(facts.OfferDate, daysBack) > today)
        {
            return OfferFollowUpSkipReason.NotYetDue;
        }

        if (facts.IsFlatRate && !policy.IncludeFlatRateOffers)
        {
            return OfferFollowUpSkipReason.FlatRateExcluded;
        }

        if (facts.Total <= 0m)
        {
            return OfferFollowUpSkipReason.ZeroTotal;
        }

        return facts.HasRecipientEmail ? OfferFollowUpSkipReason.None : OfferFollowUpSkipReason.NoRecipientEmail;
    }

    /// <summary>Die Offerte ist fällig: <see cref="Check"/> findet keinen Grund dagegen.</summary>
    public static bool IsDue(OfferFollowUpFacts facts, DateOnly today, OfferFollowUpPolicy policy) =>
        Check(facts, today, policy) == OfferFollowUpSkipReason.None;

    /// <summary>
    /// Der Zusatzrabatt der Nachfass-Kopie in Prozentpunkten (Entwurf 5.9, F-23 und F-24).
    /// Pauschal: <c>FlatTotal = R5(FlatTotal × (1 − Satz/100))</c>, ohne CHF als Hauswährung auf
    /// Rappen. Gesamtrabatt ≠ 0: Gesamtrabatt + Satz, höchstens 100. Sonst: der Rabatt jeder
    /// rabattberechtigten Zeile + Satz, höchstens 100; Gebühren bleiben aussen vor, weil ihr
    /// Zeilenrabatt ohne Gesamtrabatt nie wirkt (Entwurf 4.2).
    /// </summary>
    /// <remarks>Zeilen und Summen rechnet danach der gemeinsame Rechenkern neu.</remarks>
    /// <param name="pricing">Preisrechnung der Offerte.</param>
    /// <param name="lines">Ihre Positionen.</param>
    /// <param name="ratePercent">Satz der Nachfass-Gruppe, 0 bis 100.</param>
    public static OfferFollowUpDiscount ApplyDiscount(OfferFollowUpPricing pricing, IReadOnlyList<OfferFollowUpLine> lines, decimal ratePercent)
    {
        ArgumentNullException.ThrowIfNull(pricing);
        ArgumentNullException.ThrowIfNull(lines);
        if (ratePercent is < 0m or > MaximumPercent)
        {
            throw new ArgumentOutOfRangeException(nameof(ratePercent), ratePercent, "Der Satz muss zwischen 0 und 100 Prozent liegen.");
        }

        var unchanged = new Dictionary<Guid, decimal>();
        if (pricing.IsFlatRate)
        {
            var reduced = pricing.FlatTotal * (MaximumPercent - ratePercent) / MaximumPercent;
            var flat = pricing.HomeCurrencyIsChf ? MoneyRounding.RoundToFiveCentimes(reduced) : MoneyRounding.Round2(reduced);
            return new OfferFollowUpDiscount(OfferFollowUpDiscountTarget.FlatTotal, flat, pricing.HeaderDiscountPercent, unchanged);
        }

        if (pricing.HeaderDiscountPercent != 0m)
        {
            return new OfferFollowUpDiscount(
                OfferFollowUpDiscountTarget.HeaderDiscount,
                pricing.FlatTotal,
                AddPoints(pricing.HeaderDiscountPercent, ratePercent),
                unchanged);
        }

        var changed = new Dictionary<Guid, decimal>();
        foreach (var line in lines)
        {
            if (!line.IsDiscountAllowed || line.Kind == PriceLineKind.Fee)
            {
                continue;
            }

            var next = AddPoints(line.DiscountPercent, ratePercent);
            if (next != line.DiscountPercent)
            {
                changed[line.Id] = next;
            }
        }

        return new OfferFollowUpDiscount(OfferFollowUpDiscountTarget.LineDiscounts, pricing.FlatTotal, pricing.HeaderDiscountPercent, changed);
    }

    /// <summary>
    /// Der Satz für den Platzhalter <c>[[Rabatt]]</c> ohne überflüssige Nullen: «5», «2.5»,
    /// «12.75» (F-25; das Original schnitt Nachkommastellen ab).
    /// </summary>
    public static string FormatRate(decimal ratePercent) =>
        ratePercent.ToString("0.##", CultureInfo.InvariantCulture);

    private static decimal AddPoints(decimal current, decimal ratePercent) =>
        Math.Min(MaximumPercent, Math.Max(0m, current) + ratePercent);
}
