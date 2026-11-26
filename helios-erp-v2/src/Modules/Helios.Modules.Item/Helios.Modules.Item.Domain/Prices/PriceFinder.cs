using Helios.Shared.Domain.Exceptions;

namespace Helios.Modules.Item.Domain.Prices;

/// <summary>
/// Rundung von Geldbeträgen. Gerechnet wird immer mit <see cref="decimal"/>; gerundet wird
/// kaufmännisch (ab 5 vom Nullpunkt weg), nie «zur geraden Zahl».
/// </summary>
public static class PriceRounding
{
    /// <summary>Anzahl Nachkommastellen eines Geldbetrags.</summary>
    public const int Decimals = 2;

    /// <summary>Rundet kaufmännisch auf zwei Nachkommastellen.</summary>
    public static decimal Round(decimal amount) => Math.Round(amount, Decimals, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Rundet kaufmännisch auf 5 Rappen (Altsystem: <c>udf_SYST_RoundAmountTo5</c>, Zeile 18).
    /// </summary>
    /// <remarks>
    /// Das Altsystem rundet in den verwendeten Prozeduren nur Summen von Rechnung, Offerte und
    /// Auftrag auf 5 Rappen (<c>usp_INVO_SaveInvoice.sql:833</c>,
    /// <c>usp_QUOT_WORD_InitQuotation.sql:1419</c>), nie den Preis je Einheit. Die Rundung je Zeile
    /// ist dort auskommentiert (<c>usp_INVO_SaveInvoice.sql:788-791</c>) und steht sonst nur in
    /// einer Prozedur ohne Aufrufer (<c>usp_SYST_CalcInvoiceAmount.sql:62-67</c>). Die Preisfindung
    /// ruft diese Funktion deshalb nicht auf; sie steht hier für die Belege bereit.
    /// </remarks>
    public static decimal RoundToFiveCentimes(decimal amount) =>
        Math.Round(amount * 20m, 0, MidpointRounding.AwayFromZero) / 20m;

    /// <summary>
    /// Rechnet einen Betrag in Hauswährung in die Fremdwährung um und rundet kaufmännisch auf zwei
    /// Nachkommastellen. Der Kurs ist der Wert einer Einheit der Fremdwährung in Hauswährung
    /// (Maske «Währung»); umgerechnet wird deshalb durch Teilen
    /// (Altsystem: <c>usp_INVOv4_InitNewInvoiceSeries.sql:936</c>, <c>usp_ORDE_CopyOrder.sql:615</c>).
    /// </summary>
    public static decimal ToForeignCurrency(decimal amount, decimal exchangeRate)
    {
        if (exchangeRate <= 0m)
        {
            throw new BusinessRuleViolationException(
                "item.price.exchange_rate_invalid",
                "Der Kurs muss grösser als 0 sein.");
        }

        return Round(amount / exchangeRate);
    }
}

/// <summary>Ein Preis eines Artikels mit der Periode und der Preisliste, in denen er gilt.</summary>
/// <param name="PriceListId">Preisliste der Periode.</param>
/// <param name="PeriodId">Periode des Preises.</param>
/// <param name="ValidFrom">Erster Tag der Periode.</param>
/// <param name="ValidTo">Letzter Tag der Periode.</param>
/// <param name="Price">Preis je Einheit in Hauswährung.</param>
public sealed record PriceCandidate(
    PriceListId PriceListId,
    PriceListPeriodId PeriodId,
    DateOnly ValidFrom,
    DateOnly ValidTo,
    decimal Price);

/// <summary>Wonach die Preisfindung sucht.</summary>
public sealed record PriceRequest
{
    /// <summary>Stichtag (Datum des Belegs bzw. Valutadatum der Rechnung).</summary>
    public required DateOnly Date { get; init; }

    /// <summary>
    /// Preisliste des Belegs. Der Aufrufer bestimmt sie wie das Altsystem: die Preisliste der
    /// Offerte bzw. des Auftrags, sonst jene des Kunden.
    /// </summary>
    public PriceListId? PriceListId { get; init; }

    /// <summary>
    /// Preisliste, in der gesucht wird, wenn die Preisliste des Belegs keinen Preis liefert: die
    /// Standardpreisliste der Firma.
    /// </summary>
    public PriceListId? FallbackPriceListId { get; init; }

    /// <summary>
    /// Stichtag für die Suche in der Standardpreisliste; ohne Angabe der Stichtag des Belegs.
    /// Das Altsystem sucht dort immer mit dem Tagesdatum (<c>udf_ITEM_GetItemPrice.sql:38</c>).
    /// </summary>
    public DateOnly? FallbackDate { get; init; }

    /// <summary>Menge; sie bestimmt nur den Zeilenbetrag, nicht den Preis je Einheit.</summary>
    public decimal Quantity { get; init; } = 1m;

    /// <summary>
    /// Kurs der Währung des Belegs am Stichtag (Wert einer Einheit der Fremdwährung in
    /// Hauswährung); ohne Angabe 1, also Hauswährung.
    /// </summary>
    public decimal? ExchangeRate { get; init; }
}

/// <summary>Woher der gefundene Preis stammt.</summary>
public enum PriceSource
{
    /// <summary>Kein Preis gefunden; der Preis ist 0.</summary>
    None = 0,

    /// <summary>Aus der Preisliste des Belegs.</summary>
    PriceList = 1,

    /// <summary>Aus der Standardpreisliste, weil die Preisliste des Belegs keinen Preis liefert.</summary>
    FallbackPriceList = 2,
}

/// <summary>Ergebnis der Preisfindung.</summary>
/// <param name="Source">Woher der Preis stammt.</param>
/// <param name="PriceListId">Preisliste, aus der der Preis stammt.</param>
/// <param name="PeriodId">Periode, aus der der Preis stammt.</param>
/// <param name="ValidFrom">Erster Tag dieser Periode.</param>
/// <param name="ValidTo">Letzter Tag dieser Periode.</param>
/// <param name="UnitPrice">Preis je Einheit in Hauswährung; 0 ohne Preis.</param>
/// <param name="UnitPriceForeign">Preis je Einheit in der Währung des Belegs.</param>
/// <param name="ExchangeRate">Verwendeter Kurs; 1 ohne Fremdwährung.</param>
/// <param name="Quantity">Menge der Anfrage.</param>
/// <param name="Amount">Menge mal Preis je Einheit in Hauswährung, kaufmännisch gerundet.</param>
/// <param name="AmountForeign">Menge mal Preis je Einheit in der Währung des Belegs, kaufmännisch gerundet.</param>
public sealed record PriceQuote(
    PriceSource Source,
    PriceListId? PriceListId,
    PriceListPeriodId? PeriodId,
    DateOnly? ValidFrom,
    DateOnly? ValidTo,
    decimal UnitPrice,
    decimal UnitPriceForeign,
    decimal ExchangeRate,
    decimal Quantity,
    decimal Amount,
    decimal AmountForeign)
{
    /// <summary>Gibt an, ob ein Preis gefunden wurde.</summary>
    public bool HasPrice => Source != PriceSource.None;
}

/// <summary>
/// Preisfindung: bestimmt den Preis eines Artikels an einem Stichtag aus seinen Preisen. Reine
/// Funktion ohne Zugriff auf Datenbank oder Uhr.
/// </summary>
/// <remarks>
/// <para>Regeln des Altsystems (<c>udf_ITEM_GetItemPrice.sql</c>, aufgerufen von
/// <c>usp_ITEM_GetItemList.sql:120</c> für Offerte, Auftrag und Rechnung):</para>
/// <list type="number">
/// <item>
/// Gesucht wird in den Perioden der Preisliste des Belegs, die den Stichtag einschliessen
/// (Von- und Bis-Datum zählen mit, Zeile 32).
/// </item>
/// <item>
/// Ein fehlender Preis und ein Preis von 0 gelten gleich: Dann wird in der Standardpreisliste
/// der Firma gesucht (Zeilen 35 bis 51).
/// </item>
/// <item>Findet sich auch dort nichts, ist der Preis 0 (Zeile 53).</item>
/// <item>
/// Eine Mengenstaffel gibt es nicht; die Menge bestimmt nur den Zeilenbetrag. Kundenpreise gibt
/// es nur als Preisliste des Kunden, die der Aufrufer als Preisliste des Belegs übergibt.
/// </item>
/// <item>
/// Der Preis in Fremdwährung ist der Preis geteilt durch den Kurs; ohne Kurs gilt 1
/// (<c>usp_INVOv4_InitNewInvoiceSeries.sql:936</c>).
/// </item>
/// </list>
/// <para>Berichtigt gegenüber dem Altsystem:</para>
/// <list type="bullet">
/// <item>
/// Überschneiden sich Perioden, nimmt das Altsystem die zufällig erste Zeile (<c>TOP 1</c> ohne
/// Sortierung, Zeilen 23 und 40). Hier gewinnt die Periode mit dem jüngsten Von-Datum, bei
/// Gleichstand jene mit dem früheren Bis-Datum, dann die kleinere Id.
/// </item>
/// <item>
/// In der Standardpreisliste sucht das Altsystem mit dem Tagesdatum statt mit dem Stichtag
/// (Zeile 38). Hier gilt der Stichtag, ausser der Aufrufer gibt ein anderes Datum vor.
/// </item>
/// <item>
/// Beträge werden kaufmännisch auf zwei Nachkommastellen gerundet; der Kurs wird nie auf zwei
/// Stellen gekürzt (<c>usp_ITEM_GetItemList.sql:44</c> hält ihn in <c>decimal(10,2)</c>) und der
/// Preis wird nie mit dem Kurs vervielfacht (<c>usp_ITEM_GetItemList.sql:135</c>).
/// </item>
/// </list>
/// </remarks>
public static class PriceFinder
{
    /// <summary>Bestimmt den Preis.</summary>
    /// <param name="request">Stichtag, Preislisten, Menge und Kurs.</param>
    /// <param name="candidates">
    /// Die nicht gelöschten Preise des Artikels in nicht gelöschten Perioden. Preise anderer
    /// Preislisten dürfen enthalten sein; sie werden nicht beachtet.
    /// </param>
    public static PriceQuote Find(PriceRequest request, IEnumerable<PriceCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(candidates);

        var rate = request.ExchangeRate ?? 1m;
        if (rate <= 0m)
        {
            throw new BusinessRuleViolationException(
                "item.price.exchange_rate_invalid",
                "Der Kurs muss grösser als 0 sein.");
        }

        var all = candidates as IReadOnlyCollection<PriceCandidate> ?? candidates.ToList();

        var source = PriceSource.PriceList;
        var hit = request.PriceListId is { IsEmpty: false } listId
            ? Pick(all, listId, request.Date)
            : null;

        if (hit is null && request.FallbackPriceListId is { IsEmpty: false } fallbackId)
        {
            source = PriceSource.FallbackPriceList;
            hit = Pick(all, fallbackId, request.FallbackDate ?? request.Date);
        }

        if (hit is null)
        {
            return new PriceQuote(PriceSource.None, null, null, null, null, 0m, 0m, rate, request.Quantity, 0m, 0m);
        }

        var unitPrice = PriceRounding.Round(hit.Price);
        var unitPriceForeign = PriceRounding.ToForeignCurrency(unitPrice, rate);

        return new PriceQuote(
            source,
            hit.PriceListId,
            hit.PeriodId,
            hit.ValidFrom,
            hit.ValidTo,
            unitPrice,
            unitPriceForeign,
            rate,
            request.Quantity,
            PriceRounding.Round(request.Quantity * unitPrice),
            PriceRounding.Round(request.Quantity * unitPriceForeign));
    }

    /// <summary>
    /// Der Preis der Liste am Stichtag; <c>null</c>, wenn keine Periode der Liste den Stichtag
    /// einschliesst oder der Preis dort 0 ist.
    /// </summary>
    private static PriceCandidate? Pick(IEnumerable<PriceCandidate> candidates, PriceListId priceListId, DateOnly date) =>
        candidates
            .Where(candidate =>
                candidate.PriceListId == priceListId
                && candidate.Price != 0m
                && date >= candidate.ValidFrom
                && date <= candidate.ValidTo)
            .OrderByDescending(candidate => candidate.ValidFrom)
            .ThenBy(candidate => candidate.ValidTo)
            .ThenBy(candidate => candidate.PeriodId.Value)
            .FirstOrDefault();
}
