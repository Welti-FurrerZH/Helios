using FluentResults;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Warehouse.Application.Rental.Integration;

/// <summary>Gemeinsames der Angebote des Mietkontos (Paket MA).</summary>
public static class RentIntegrationSupport
{
    /// <summary>Höchstens so viele Ids je Abfrage und je Aufruf eines Ports (V K-6).</summary>
    public const int MaxIds = 200;

    /// <summary>Kurzname des Ports zum Auftrag für den Fehler «nicht verfügbar».</summary>
    public const string OrderDirectoryPort = "rent_order_directory";

    /// <summary>Kurzname des modulweiten Artikelports.</summary>
    public const string ItemCatalogPort = "warehouse_item_catalog";

    /// <summary>Sprache der Artikeltexte im Mietkonto (wie das Original, Sprache 2 = Deutsch).</summary>
    public const string Language = "de";

    public const string TooManyIdsMessage = "Es sind höchstens 200 Ids je Abfrage erlaubt; grössere Mengen bitte aufteilen.";

    public static ValidationError TooManyIds(string property, int count) => new(property, TooManyIdsMessage, count);

    /// <summary>
    /// Die nicht gelöschten Aufträge des Dossiers laut Auftrag (die Wahrheit, nie die Anzeigekopie der
    /// Position; R-30, R-43), wahlweise nur die genannten. Ohne Port zum Auftrag: Fehler, denn «keine
    /// Aufträge» hiesse fälschlich «keine Mietartikel».
    /// </summary>
    public static async Task<Result<IReadOnlyList<Guid>>> OrdersOfDossierAsync(
        IRentOrderDirectory orders,
        Guid dossierId,
        IReadOnlyCollection<Guid>? only,
        CancellationToken cancellationToken)
    {
        if (!orders.IsAvailable)
        {
            return Result.Fail<IReadOnlyList<Guid>>(IntegrationErrors.Unavailable(OrderDirectoryPort));
        }

        if (dossierId == Guid.Empty)
        {
            return Result.Ok<IReadOnlyList<Guid>>([]);
        }

        var ids = (await orders.ListOrderIdsOfDossierAsync(dossierId, cancellationToken).ConfigureAwait(false))
            .Where(id => id != Guid.Empty)
            .Distinct();
        if (only is not null)
        {
            var wanted = only.ToHashSet();
            ids = ids.Where(wanted.Contains);
        }

        return Result.Ok<IReadOnlyList<Guid>>(ids.ToList());
    }

    /// <summary>Teilt Ids in Blöcke zu höchstens <see cref="MaxIds"/>, ohne leere und doppelte Ids.</summary>
    public static IEnumerable<Guid[]> Chunks(IEnumerable<Guid> ids) =>
        ids.Where(id => id != Guid.Empty).Distinct().Chunk(MaxIds);
}
