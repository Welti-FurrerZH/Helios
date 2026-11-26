using FluentResults;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Messaging;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Item.Application.Items;

// Lesezugriff für die Disposition (Entwurf Disposition 6.3, R-08):
//
//   var functions = await sender.Send(new ListItemFunctionsByIds(itemIds), cancellationToken);   // höchstens 200 Ids
//
// Der Bedarf einer Etappe entsteht aus ihren Dienstleistungs-Positionen: Jeder Artikel nennt die
// Funktion des Mitarbeiters und den Fahrzeugtyp, die er verlangt. Die Abfrage setzt wie die
// Artikelsuche nur eine Anmeldung voraus, nicht das Leserecht der Maske «Artikel».

/// <summary>Was ein Artikel an Ressourcen verlangt.</summary>
/// <param name="ItemId">Der Artikel.</param>
/// <param name="EmployeeFunctionId">Funktion des Mitarbeiters (Id einer Funktion der Maske «Funktion»); <c>null</c> ohne.</param>
/// <param name="VehicleFunctionId">Fahrzeugtyp (Id einer Funktion der Art «Fahrzeugtyp»); <c>null</c> ohne.</param>
public sealed record ItemFunctionsDto(Guid ItemId, Guid? EmployeeFunctionId, Guid? VehicleFunctionId);

/// <summary>
/// Funktion des Mitarbeiters und Fahrzeugtyp mehrerer Artikel, gebündelt nach Ids (Vertrag K-2,
/// K-6). Die Antwort folgt der Reihenfolge der Anfrage, jede Id einmal. Unbekannte Ids (auch die
/// leere Id, gelöschte Artikel und Artikel anderer Mandanten) fehlen in der Antwort.
/// </summary>
/// <param name="Ids">
/// Höchstens <see cref="MaxIds"/> Ids, doppelte mitgezählt; grössere Mengen teilt der Aufrufer auf.
/// </param>
public sealed record ListItemFunctionsByIds(IReadOnlyList<Guid> Ids) : IQuery<IReadOnlyList<ItemFunctionsDto>>
{
    /// <summary>Obergrenze der Ids je Aufruf (Vertrag 2.1, K-6).</summary>
    public const int MaxIds = 200;
}

public sealed class ListItemFunctionsByIdsHandler(
    IItemRepository repository,
    ICurrentUser currentUser)
    : IQueryHandler<ListItemFunctionsByIds, IReadOnlyList<ItemFunctionsDto>>
{
    public async Task<Result<IReadOnlyList<ItemFunctionsDto>>> Handle(ListItemFunctionsByIds query, CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated)
        {
            return Result.Fail<IReadOnlyList<ItemFunctionsDto>>(new UnauthorizedError());
        }

        var ids = query.Ids ?? [];
        if (ids.Count > ListItemFunctionsByIds.MaxIds)
        {
            return Result.Fail<IReadOnlyList<ItemFunctionsDto>>(new ValidationError(
                nameof(ListItemFunctionsByIds.Ids),
                $"Es sind höchstens {ListItemFunctionsByIds.MaxIds} Ids je Abfrage erlaubt; grössere Mengen bitte aufteilen.",
                ids.Count));
        }

        // Jede Id einmal, in der Reihenfolge der Anfrage; ohne Ids kein Datenbankzugriff. Das
        // Repository der Artikel kennt (noch) keinen gebündelten Zugriff: je Artikel ein Zugriff.
        var result = new List<ItemFunctionsDto>();
        foreach (var id in ids.Where(id => id != Guid.Empty).Distinct())
        {
            var item = await repository.GetByIdAsync(ItemId.From(id), cancellationToken);
            if (item is not null)
            {
                result.Add(new ItemFunctionsDto(item.Id.Value, item.EmployeeFunctionId, item.VehicleFunctionId));
            }
        }

        return Result.Ok<IReadOnlyList<ItemFunctionsDto>>(result);
    }
}
