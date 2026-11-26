using Helios.Shared.Domain.Pricing;
using Helios.Shared.Domain.Primitives;

namespace Helios.Modules.Quotation.Domain.OfferPositions;

/// <summary>
/// Die gerechneten Summen einer Offerte samt MwSt. (Entwurf Offerte 3.4; Altsystem: Betragsfelder
/// von <c>tblQuotation</c>, die MwSt. ist neu). Eine Zeile je Offerte; ihre Id ist die Id der Offerte.
/// </summary>
/// <remarks>
/// <para>
/// Die Summen liegen nicht an der Offerte selbst, damit eine Änderung an einer Position die Zeile
/// der Offerte nicht ändert und ein offenes Kopfformular nicht veraltet (Entwurf 3.1).
/// </para>
/// <para>
/// Mit den Summen wird festgehalten, mit welchem Kurs, welcher Währung und welchem Gesamtrabatt
/// gerechnet wurde. Daran erkennt die nächste Rechnung, ob die Preise in Fremdwährung neu zu
/// bilden sind (Entwurf 4.5) und ob der Gesamtrabatt von ≠ 0 auf 0 gesetzt wurde (Vertrag RK-7) –
/// gleich, welcher Befehl den Kopf geändert hat.
/// </para>
/// </remarks>
public sealed class OfferTotals : AuditableEntity<OfferTotalsId>
{
    private readonly List<OfferVatTotal> _vatTotals = [];

    private OfferTotals(OfferTotalsId id)
        : base(id)
    {
    }

    private OfferTotals()
    {
    }

    /// <summary>Die Offerte; gleich der Id der Zeile.</summary>
    public Guid OfferId => Id.Value;

    /// <summary>Nettobetrag in Hauswährung (Altsystem <c>decNetFlatRate</c>); im Pauschal-Modus 0.</summary>
    public decimal SubtotalAmount { get; private set; }

    /// <summary>Rabattbetrag in Hauswährung (Altsystem <c>decDiscAmount</c>); im Pauschal-Modus 0.</summary>
    public decimal DiscountAmount { get; private set; }

    /// <summary>Gesamtbetrag ohne MwSt. (Altsystem <c>decGrossFlatRate</c>); bei CHF auf 5 Rappen, im Pauschal-Modus der Pauschalbetrag.</summary>
    public decimal TotalExclVat { get; private set; }

    /// <summary>MwSt.-Betrag; leer nur bei übernommenen Summen (die MwSt. ist neu).</summary>
    public decimal? VatAmount { get; private set; }

    /// <summary>Total inkl. MwSt.; leer bei übernommenen Summen und im Pauschal-Modus ohne Positionen.</summary>
    public decimal? TotalInclVat { get; private set; }

    public decimal SubtotalForeign { get; private set; }

    public decimal DiscountForeign { get; private set; }

    public decimal TotalExclVatForeign { get; private set; }

    /// <summary>Summe der Positionen optionaler Etappen in Hauswährung, immer getrennt ausgewiesen (Vertrag RK-9).</summary>
    public decimal OptionTotalAmount { get; private set; }

    public decimal OptionTotalForeign { get; private set; }

    /// <summary>Anzahl zählender Positionen ohne MwSt.-Code (Meldung der Rechnung, Register A-022).</summary>
    public int LinesWithoutVatCode { get; private set; }

    /// <summary>MwSt.-Codes zählender Positionen, für die am Offertdatum kein Satz gilt (Register A-022).</summary>
    public Guid[] VatCodesWithoutRate { get; private set; } = [];

    /// <summary>Fremdwährung, mit der zuletzt gerechnet wurde; leer = Hauswährung.</summary>
    public Guid? CalculatedCurrencyId { get; private set; }

    /// <summary>Wirksamer Kurs, mit dem zuletzt gerechnet wurde.</summary>
    public decimal CalculatedExchangeRate { get; private set; } = 1m;

    /// <summary>Gesamtrabatt, mit dem zuletzt gerechnet wurde.</summary>
    public decimal CalculatedDiscountPercent { get; private set; }

    /// <summary>Die Beträge stammen aus der Übernahme und sind noch nicht neu gerechnet.</summary>
    public bool IsLegacySnapshot { get; private set; }

    /// <summary>Zeitpunkt der letzten Rechnung; leer bei übernommenen Summen.</summary>
    public DateTimeOffset? CalculatedAt { get; private set; }

    /// <summary>MwSt. je Code; geordnet liefert sie <see cref="VatLines"/>.</summary>
    public IReadOnlyCollection<OfferVatTotal> VatTotals => _vatTotals.AsReadOnly();

    /// <summary>Neue, leere Summen einer Offerte (alle Beträge 0).</summary>
    public static OfferTotals Create(Guid offerId)
    {
        if (offerId == Guid.Empty)
        {
            throw new ArgumentException("Die Offerte der Summen darf nicht leer sein.", nameof(offerId));
        }

        return new OfferTotals(OfferTotalsId.From(offerId));
    }

    /// <summary>
    /// Übernahme: die Kopfbeträge des Altsystems unverändert, MwSt. leer, gekennzeichnet als
    /// <see cref="IsLegacySnapshot"/> (Entwurf 7). Kurs, Währung und Gesamtrabatt der Offerte
    /// gelten als die, mit denen gerechnet wurde.
    /// </summary>
    public static OfferTotals FromLegacy(
        Guid offerId,
        PriceAmounts home,
        PriceAmounts foreign,
        Guid? currencyId,
        decimal exchangeRate,
        decimal discountPercent)
    {
        ArgumentNullException.ThrowIfNull(home);
        ArgumentNullException.ThrowIfNull(foreign);

        var totals = Create(offerId);
        totals.SubtotalAmount = home.Net;
        totals.DiscountAmount = home.Discount;
        totals.TotalExclVat = home.Total;
        totals.SubtotalForeign = foreign.Net;
        totals.DiscountForeign = foreign.Discount;
        totals.TotalExclVatForeign = foreign.Total;
        totals.VatAmount = null;
        totals.TotalInclVat = null;
        totals.CalculatedCurrencyId = currencyId;
        totals.CalculatedExchangeRate = currencyId is null ? 1m : CurrencyConversion.EffectiveRate(exchangeRate);
        totals.CalculatedDiscountPercent = discountPercent;
        totals.IsLegacySnapshot = true;
        return totals;
    }

    /// <summary>Es wurde schon einmal gerechnet, oder die Summen stammen aus der Übernahme.</summary>
    public bool HasCalculation => CalculatedAt is not null || IsLegacySnapshot;

    /// <summary>
    /// Die Angaben des Kopfs, mit denen zuletzt gerechnet wurde: Währung, Kurs und Gesamtrabatt
    /// aus dieser Zeile, alles Übrige aus <paramref name="current"/>. Wurde noch nie gerechnet,
    /// gilt <paramref name="current"/> selbst als Ausgangslage.
    /// </summary>
    public OfferPricingTerms CalculatedTerms(OfferPricingTerms current)
    {
        ArgumentNullException.ThrowIfNull(current);
        return HasCalculation
            ? current with
            {
                CurrencyId = CalculatedCurrencyId,
                ExchangeRate = CalculatedExchangeRate,
                DiscountPercent = CalculatedDiscountPercent,
            }
            : current;
    }

    /// <summary>
    /// Übernimmt das Ergebnis des Rechenkerns: Summen, MwSt. je Code und die Meldungen.
    /// </summary>
    /// <param name="terms">Die Angaben des Kopfs, mit denen gerechnet wurde.</param>
    /// <param name="prices">Ergebnis von <see cref="PriceCalculator.Calculate"/>.</param>
    /// <param name="vat">Ergebnis von <see cref="VatCalculator.Calculate"/> zu denselben Zeilen.</param>
    /// <param name="calculatedAt">Zeitpunkt der Rechnung.</param>
    public void Apply(OfferPricingTerms terms, PriceCalculation prices, VatCalculation vat, DateTimeOffset calculatedAt)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(prices);
        ArgumentNullException.ThrowIfNull(vat);

        SubtotalAmount = prices.Totals.Home.Net;
        DiscountAmount = prices.Totals.Home.Discount;
        TotalExclVat = prices.Totals.Home.Total;
        SubtotalForeign = prices.Totals.Foreign.Net;
        DiscountForeign = prices.Totals.Foreign.Discount;
        TotalExclVatForeign = prices.Totals.Foreign.Total;
        OptionTotalAmount = prices.OptionTotals.Home.Total;
        OptionTotalForeign = prices.OptionTotals.Foreign.Total;
        VatAmount = vat.VatAmount;
        TotalInclVat = vat.TotalInclVat;
        LinesWithoutVatCode = vat.LinesWithoutVatCode;
        VatCodesWithoutRate = [.. vat.VatCodesWithoutRate];

        ReplaceVatTotals(vat.Lines);

        CalculatedCurrencyId = terms.CurrencyId;
        CalculatedExchangeRate = terms.EffectiveExchangeRate;
        CalculatedDiscountPercent = terms.DiscountPercent;
        IsLegacySnapshot = false;
        CalculatedAt = calculatedAt;
    }

    /// <summary>
    /// Kopie für eine kopierte Offerte: dieselben Beträge und dieselbe MwSt., weil Positionen und
    /// Kopf unverändert übernommen werden (Entwurf 5.5).
    /// </summary>
    public OfferTotals CopyTo(Guid offerId)
    {
        var copy = Create(offerId);
        copy.SubtotalAmount = SubtotalAmount;
        copy.DiscountAmount = DiscountAmount;
        copy.TotalExclVat = TotalExclVat;
        copy.VatAmount = VatAmount;
        copy.TotalInclVat = TotalInclVat;
        copy.SubtotalForeign = SubtotalForeign;
        copy.DiscountForeign = DiscountForeign;
        copy.TotalExclVatForeign = TotalExclVatForeign;
        copy.OptionTotalAmount = OptionTotalAmount;
        copy.OptionTotalForeign = OptionTotalForeign;
        copy.LinesWithoutVatCode = LinesWithoutVatCode;
        copy.VatCodesWithoutRate = [.. VatCodesWithoutRate];
        copy.CalculatedCurrencyId = CalculatedCurrencyId;
        copy.CalculatedExchangeRate = CalculatedExchangeRate;
        copy.CalculatedDiscountPercent = CalculatedDiscountPercent;
        copy.IsLegacySnapshot = IsLegacySnapshot;
        copy.CalculatedAt = CalculatedAt;
        copy.ReplaceVatTotals(VatLines());
        return copy;
    }

    /// <summary>Die MwSt.-Zeilen in der Form des Rechenkerns, höchster Satz zuerst (Reihenfolge des Rechenkerns).</summary>
    public IReadOnlyList<VatLine> VatLines() =>
        _vatTotals
            .OrderBy(line => line.SortOrder)
            .Select(line => new VatLine(line.VatCodeId, line.RatePercent, line.BaseAmount, line.VatAmount))
            .ToList()
            .AsReadOnly();

    private void ReplaceVatTotals(IReadOnlyList<VatLine> lines)
    {
        _vatTotals.Clear();
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            _vatTotals.Add(new OfferVatTotal(Guid.CreateVersion7(), line.VatCodeId, line.RatePercent, line.BaseAmount, line.VatAmount, index + 1));
        }
    }
}

/// <summary>
/// MwSt. eines MwSt.-Codes einer Offerte (Entwurf Offerte 3.4, Tabelle <c>quotation.offer_vat_totals</c>).
/// Gehört zu <see cref="OfferTotals"/> und wird bei jeder Rechnung ersetzt.
/// </summary>
public sealed class OfferVatTotal
{
    internal OfferVatTotal(Guid id, Guid vatCodeId, decimal ratePercent, decimal baseAmount, decimal vatAmount, int sortOrder)
    {
        Id = id;
        VatCodeId = vatCodeId;
        RatePercent = ratePercent;
        BaseAmount = baseAmount;
        VatAmount = vatAmount;
        SortOrder = sortOrder;
    }

    private OfferVatTotal()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>Der MwSt.-Code (Modul Finanzen, nur als Id).</summary>
    public Guid VatCodeId { get; private set; }

    /// <summary>Satz am Offertdatum in Prozent.</summary>
    public decimal RatePercent { get; private set; }

    /// <summary>Basis: Summe der Zeilentotale des Codes; im Pauschal-Modus der Anteil am Pauschalbetrag.</summary>
    public decimal BaseAmount { get; private set; }

    public decimal VatAmount { get; private set; }

    /// <summary>Reihenfolge des Rechenkerns (höchster Satz zuerst).</summary>
    public int SortOrder { get; private set; }
}
