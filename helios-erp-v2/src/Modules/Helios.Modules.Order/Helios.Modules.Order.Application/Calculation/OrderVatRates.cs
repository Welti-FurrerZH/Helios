using FluentResults;

namespace Helios.Modules.Order.Application.Calculation;

/// <summary>
/// MwSt.-Sätze am Stichtag aus dem Modul Finanzen (Entwurf Auftrag 4.6; Vertrag 4.2, RK-12): Der
/// Auftrag speichert keine MwSt.; die Summenabfrage und die Papiere bilden sie zur Laufzeit mit
/// <c>VatCalculator</c> und dem Satz am Auftragsdatum. Adapter (Paket 4):
/// <c>Integration/Order/Tasks/OrderVatRatesAdapter.cs</c> mit <c>ListVatRatesOn(Date)</c>.
/// </summary>
/// <remarks>
/// Der Port gehört nach Vertrag M-2 nach <c>Common/Ports/</c>; er liegt hier, weil Paket 4 jenen
/// Ordner nicht ändert (Bericht A4). Ohne Adapter gilt <see cref="UnavailableOrderVatRates"/>.
/// </remarks>
public interface IOrderVatRates
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist (Vertrag 1.1, M-5).</summary>
    bool IsAvailable { get; }

    /// <summary>
    /// Satz in Prozent je MwSt.-Code am Stichtag, alle Codes in einem Aufruf; <c>null</c> = am
    /// Stichtag kein Satz.
    /// </summary>
    /// <param name="date">Stichtag (Auftragsdatum, Reg. C-037).</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyDictionary<Guid, decimal?>>> GetRatesOnAsync(DateOnly date, CancellationToken cancellationToken);
}

/// <summary>
/// Ersatz-Umsetzung, solange das Modul Finanzen nicht angeschlossen ist: keine Sätze. Die
/// Summenabfrage meldet die Codes dann als «ohne Satz» und weist die MwSt. mit 0 aus.
/// </summary>
public sealed class UnavailableOrderVatRates : IOrderVatRates
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyDictionary<Guid, decimal?>>> GetRatesOnAsync(DateOnly date, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyDictionary<Guid, decimal?>>(new Dictionary<Guid, decimal?>()));
}
