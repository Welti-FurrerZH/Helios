using FluentResults;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Domain.Locations;
using Helios.Shared.Application.Printing;

namespace Helios.Modules.Warehouse.Application.Printing;

/// <summary>
/// «Lagerfach Etiketten» (A-L14): je Fach, Container und Liftvan am gewählten Ort und darunter ein Etikett
/// mit dem Pfad gross (R-L10), in der Reihenfolge des Baums. Aus eigenen Daten, weil die Prozedur des
/// Originals nur in der WMS-Datenbank besteht (F-L27); ein QR-Code mit der Id des Orts folgt mit VL-5.
/// </summary>
internal static class BinLabelList
{
    /// <summary>Titel der Liste.</summary>
    public const string Title = "Lagerfach Etiketten";

    /// <summary>Abstand nach einem Etikett.</summary>
    public const double LabelSpacingMm = 9;

    /// <summary>Baut die Liste.</summary>
    public static async Task<Result<WarehouseListDocument>> BuildAsync(WarehouseListSources sources, WarehouseListRequest request, CancellationToken ct)
    {
        var locationId = request.Filter.LocationId ?? throw new ArgumentException("Ort fehlt.", nameof(request));
        var tree = await sources.Trees.LoadAsync(ct).ConfigureAwait(false);
        var id = StorageLocationId.From(locationId);
        var root = tree.Find(id);
        if (root is null)
        {
            return Result.Fail<WarehouseListDocument>(WarehouseErrors.LocationNotFound(locationId));
        }

        if (!request.Scope.CanSee(tree, id))
        {
            return Result.Fail<WarehouseListDocument>(WarehouseErrors.NotVisible());
        }

        var labels = Labels(tree, root, request.Scope);
        if (labels.Count > WarehouseListRules.MaxLabels)
        {
            return Result.Fail<WarehouseListDocument>(WarehouseErrors.Rule(
                WarehouseListRules.TooManyLabels,
                $"Unter diesem Ort liegen {labels.Count} Fächer, Container und Liftvans; gedruckt werden höchstens {WarehouseListRules.MaxLabels}. Bitte einen tieferen Ort wählen."));
        }

        var body = new List<PrintBlock>(labels.Count * 2);
        if (labels.Count == 0)
        {
            body.Add(WarehouseListLayout.Note("Unter diesem Ort gibt es kein Fach, keinen Container und keinen Liftvan."));
        }

        foreach (var label in labels)
        {
            body.Add(new PrintHeading(tree.PathOf(label.Id), 1));
            body.Add(new PrintSpacer(LabelSpacingMm));
        }

        var path = tree.PathOf(id);
        var head = new[] { $"Ort: {path}", $"Etiketten: {labels.Count}" };
        var document = WarehouseListLayout.Compose(Title, head, request.Printed, WarehouseListLayout.Portrait, body);
        return Result.Ok(new WarehouseListDocument(document, WarehouseListFormat.FileName(Title, path.Replace('/', ' '))));
    }

    /// <summary>Fächer, Container und Liftvans am Ort und darunter, im Sichtbereich, in der Reihenfolge des Baums.</summary>
    public static IReadOnlyList<LocationNode> Labels(LocationTree tree, LocationNode root, WarehouseScope scope)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(scope);

        var result = new List<LocationNode>();
        var seen = new HashSet<StorageLocationId>();
        var pending = new Stack<LocationNode>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (!seen.Add(node.Id))
            {
                continue;
            }

            if (node.IsStockLocation && scope.CanSee(tree, node.Id))
            {
                result.Add(node);
            }

            var children = tree.ChildrenOf(node.Id);
            for (var index = children.Count - 1; index >= 0; index--)
            {
                pending.Push(children[index]);
            }
        }

        return result;
    }
}
