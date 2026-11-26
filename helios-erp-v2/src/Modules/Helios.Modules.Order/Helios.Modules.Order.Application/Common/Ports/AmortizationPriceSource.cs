namespace Helios.Modules.Order.Application.Common.Ports;

/// <summary>
/// Interner Preis eines Artikels für die Amortisation («Menge Amort.», Entwurf Rückmeldung RF-04,
/// 6.2): Preis in der internen Preisliste der Firma am Stichtag. Adapter (Paket R2):
/// <c>Integration/Order/Feedback/AmortizationPriceSourceAdapter.cs</c> mit
/// <c>FindItemPrice(itemId, date, PriceListLegacyId: …)</c>; die Preisliste ist eine Einstellung der
/// Firma (<c>Helios:Order:Feedback:InternalPriceListLegacyId</c>, Vorgabe 83 wie im Original,
/// <c>usp_ORDE_GetPostOrderDetail.sql:42-46</c>; Reg. C-063).
/// </summary>
public interface IAmortizationPriceSource
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist (Vertrag 1.1, M-5).</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Interner Preis je Artikel am Stichtag; Artikel ohne Preis fehlen im Ergebnis (gilt als 0).
    /// </summary>
    /// <param name="itemIds">
    /// Die Artikel. Bis das Modul Artikel eine gebündelte Preisabfrage anbietet, höchstens
    /// <see cref="AmortizationPriceLimits.MaxItemsPerCall"/> verschiedene je Aufruf; weitere bleiben
    /// ohne Preis (Entwurf 6.2, «Was fehlt»).
    /// </param>
    /// <param name="date">Stichtag (heute).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<IReadOnlyDictionary<Guid, decimal>> FindAsync(IReadOnlyCollection<Guid> itemIds, DateOnly date, CancellationToken cancellationToken);
}

/// <summary>Grenzen der Preisabfrage der Amortisation.</summary>
public static class AmortizationPriceLimits
{
    /// <summary>
    /// Höchstens so viele verschiedene Artikel erhalten je Aufruf einen Preis (Übergangslösung aus
    /// Entwurf 6.2: ein Aufruf von <c>FindItemPrice</c> je Artikel).
    /// </summary>
    public const int MaxItemsPerCall = 200;
}

/// <summary>
/// Ersatz-Umsetzung, solange das Modul Artikel nicht angeschlossen ist (Entwurf 6.2): kein Preis.
/// Die Maske zeigt dann Preis 0, und der Benutzer tippt den Preis.
/// </summary>
public sealed class UnavailableAmortizationPriceSource : IAmortizationPriceSource
{
    private static readonly IReadOnlyDictionary<Guid, decimal> _none = new Dictionary<Guid, decimal>();

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, decimal>> FindAsync(IReadOnlyCollection<Guid> itemIds, DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult(_none);
}
