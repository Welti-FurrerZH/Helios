using Helios.Modules.Disposition.Application.Common.Ports;
using Helios.Modules.Item.Application.Items;
using MediatR;

namespace Helios.Api.Integration.Disposition;

/// <summary>
/// Adapter des Ports <see cref="IDispositionItemFunctions"/> (Disposition → Artikel; Entwurf
/// Disposition 8.2, Geschäftskern-Vertrag M-4): <see cref="ListItemFunctionsByIds"/> über MediatR,
/// ein Aufruf für alle Ids, über 200 Ids in Paketen (K-6). Eine Fachregel enthält er nicht.
/// </summary>
/// <remarks>
/// Der Port hat keinen Fehlerkanal. Scheitert die Abfrage, fehlen die Artikel des Pakets in der
/// Antwort (der Bedarf entsteht dann nur aus den Bedarfszeilen), und der Adapter protokolliert eine
/// Warnung.
/// </remarks>
internal sealed class DispositionItemFunctionsAdapter(ISender sender, ILogger<DispositionItemFunctionsAdapter> logger)
    : IDispositionItemFunctions
{
    /// <inheritdoc />
    public bool IsAvailable => true;

    /// <inheritdoc />
    public async Task<IReadOnlyList<DispoItemFunctions>> GetAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(itemIds);

        var functions = new List<DispoItemFunctions>(itemIds.Count);
        foreach (var chunk in DispositionOrderMapping.InChunks(itemIds))
        {
            var result = await sender.Send(new ListItemFunctionsByIds(chunk), cancellationToken);
            if (result.IsFailed)
            {
                logger.LogWarning(
                    "Disposition: Die Abfrage {Request} des Moduls Artikel ist gescheitert: {Errors}",
                    nameof(ListItemFunctionsByIds),
                    string.Join("; ", result.Errors.Select(error => error.Message)));
                continue;
            }

            functions.AddRange(result.Value.Select(item => new DispoItemFunctions(item.ItemId, item.EmployeeFunctionId, item.VehicleFunctionId)));
        }

        return functions;
    }
}
