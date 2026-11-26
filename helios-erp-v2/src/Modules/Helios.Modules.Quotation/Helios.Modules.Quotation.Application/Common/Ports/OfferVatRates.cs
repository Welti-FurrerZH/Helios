using FluentResults;

namespace Helios.Modules.Quotation.Application.Common.Ports;

/// <summary>
/// MwSt.-Sätze am Stichtag für Positionen und Kalkulation der Offerte (Port; Anbieter: Modul
/// Finanzen, <c>ListVatRatesOn</c> und <c>GetVatRateOn</c>). Stichtag ist das Offertdatum
/// (Register C-037). Benutzt von den Paketen 2 und 3 der Offerte.
/// </summary>
public interface IOfferVatRates
{
    /// <summary><c>true</c>, wenn der Adapter des Hosts angeschlossen ist; die Ersatz-Umsetzung meldet <c>false</c>.</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Der Satz jedes MwSt.-Codes am Stichtag in Prozent, mit einem Aufruf für alle Codes.
    /// <c>null</c> heisst: Am Stichtag gilt kein Satz. Codes, die es nicht gibt, fehlen.
    /// </summary>
    /// <param name="date">Stichtag.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyDictionary<Guid, decimal?>>> GetRatesOnAsync(DateOnly date, CancellationToken cancellationToken);

    /// <summary>Der Satz eines MwSt.-Codes am Stichtag; <c>null</c>, wenn keiner gilt.</summary>
    /// <param name="vatCodeId">Der MwSt.-Code.</param>
    /// <param name="date">Stichtag.</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    /// <returns>Der Satz; <c>NotFoundError</c>, wenn es den Code nicht gibt.</returns>
    Task<Result<decimal?>> GetRateOnAsync(Guid vatCodeId, DateOnly date, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange kein Adapter angeschlossen ist (Vertrag M-5): keine Sätze. Die
/// Rechnung läuft trotzdem; die Positionen tragen keine MwSt., und ihre Codes werden als «ohne
/// Satz» gemeldet.
/// </summary>
public sealed class UnavailableOfferVatRates : IOfferVatRates
{
    private static readonly IReadOnlyDictionary<Guid, decimal?> NoRates = new Dictionary<Guid, decimal?>();

    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyDictionary<Guid, decimal?>>> GetRatesOnAsync(DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok(NoRates));

    /// <inheritdoc />
    public Task<Result<decimal?>> GetRateOnAsync(Guid vatCodeId, DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<decimal?>(null));
}
