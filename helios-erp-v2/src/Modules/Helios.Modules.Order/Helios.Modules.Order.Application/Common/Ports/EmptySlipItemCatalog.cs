using FluentResults;
using Helios.Shared.Domain.Pricing;

namespace Helios.Modules.Order.Application.Common.Ports;

/// <summary>
/// Katalog des leeren Materialscheins (Entwurf Materialschein MS-11, 6.2): die aktiven Artikel mit
/// «drucken auf Materialschein (leer)». Adapter (Paket PL):
/// <c>Integration/Order/PaperLists/EmptySlipItemCatalogAdapter.cs</c> mit
/// <c>ListEmptyMaterialSlipItems(Language)</c> des Artikelmoduls.
/// </summary>
public interface IEmptySlipItemCatalog
{
    /// <summary><c>false</c>, solange nur die Ersatz-Umsetzung eingetragen ist (Vertrag 1.1, M-5).</summary>
    bool IsAvailable { get; }

    /// <summary>Die Artikel des Katalogs in der Reihenfolge des Artikelstamms, Bezeichnung in der Sprache.</summary>
    /// <param name="language">Sprache der Bezeichnung, z. B. «de».</param>
    /// <param name="cancellationToken">Abbruchsignal.</param>
    Task<Result<IReadOnlyList<EmptySlipItem>>> ListAsync(string language, CancellationToken cancellationToken);
}

/// <summary>Ein Artikel des leeren Materialscheins.</summary>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="Number">Artikelnummer.</param>
/// <param name="Name">Bezeichnung in der verlangten Sprache.</param>
/// <param name="Kind">Art des Artikels; der Schein druckt nur Verkauf und Miete.</param>
public sealed record EmptySlipItem(Guid ItemId, string Number, string Name, PriceLineKind Kind);

/// <summary>
/// Ersatz-Umsetzung, solange der Artikelstamm nicht angeschlossen ist: leere Liste. Der Schein
/// entsteht trotzdem, ohne Materialliste und mit dem Hinweis «Artikelstamm nicht angeschlossen».
/// </summary>
public sealed class UnavailableEmptySlipItemCatalog : IEmptySlipItemCatalog
{
    /// <inheritdoc />
    public bool IsAvailable => false;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<EmptySlipItem>>> ListAsync(string language, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok<IReadOnlyList<EmptySlipItem>>([]));
}
