namespace Helios.Modules.Project.Domain.DossierOrders;

/// <summary>Ein Auftrag, wie der Baum der Auftragsliste ihn braucht.</summary>
/// <param name="OrderId">Id des Auftrags.</param>
/// <param name="Number">Auftragsnummer.</param>
/// <param name="ParentOrderId">Übergeordneter Auftrag; <c>null</c> = Hauptauftrag.</param>
public sealed record DossierOrderTreeNode(Guid OrderId, int Number, Guid? ParentOrderId);

/// <summary>Ein Auftrag an seiner Stelle im Baum.</summary>
/// <param name="OrderId">Id des Auftrags.</param>
/// <param name="Level">Tiefe: 0 = oberste Ebene, 1 = Unterauftrag, 2 = dessen Unterauftrag usw.</param>
public sealed record DossierOrderTreeEntry(Guid OrderId, int Level);

/// <summary>
/// Ordnet die Aufträge eines Dossiers als Baum (Altsystem: <c>usp_PROJ_GetProjectDetail.sql:169-263</c>;
/// Entwurf 8.4, Paket 3; Vertrag 2.5).
/// </summary>
public static class DossierOrderTree
{
    /// <summary>
    /// Hauptaufträge nach Auftragsnummer, darunter ihre Unteraufträge, ebenfalls nach Nummer und über
    /// beliebig viele Ebenen. Ein Unterauftrag, dessen übergeordneter Auftrag nicht in der Liste steht,
    /// steht auf oberster Ebene. Bei gleicher Nummer entscheidet die Id; doppelte Ids zählen einmal.
    /// </summary>
    /// <remarks>
    /// Ein Ring (A unter B unter A) kommt im Auftrag nicht vor; träte er doch auf, begänne er mit
    /// seinem kleinsten Auftrag auf oberster Ebene, und jeder Auftrag erschiene trotzdem genau einmal.
    /// </remarks>
    /// <returns>Jeder Auftrag genau einmal, in der Reihenfolge der Anzeige.</returns>
    public static IReadOnlyList<DossierOrderTreeEntry> Arrange(IEnumerable<DossierOrderTreeNode> orders)
    {
        ArgumentNullException.ThrowIfNull(orders);

        var nodes = new Dictionary<Guid, DossierOrderTreeNode>();
        foreach (var node in orders)
        {
            nodes.TryAdd(node.OrderId, node);
        }

        var children = nodes.Values
            .Where(node => IsChild(node, nodes))
            .GroupBy(node => node.ParentOrderId!.Value)
            .ToDictionary(group => group.Key, group => InOrder(group));

        var result = new List<DossierOrderTreeEntry>(nodes.Count);
        var visited = new HashSet<Guid>();
        foreach (var root in InOrder(nodes.Values.Where(node => !IsChild(node, nodes))))
        {
            Visit(root, 0, children, visited, result);
        }

        // Nur bei einem Ring bleibt etwas übrig: er beginnt auf oberster Ebene, jeder Auftrag einmal.
        foreach (var rest in InOrder(nodes.Values.Where(node => !visited.Contains(node.OrderId))))
        {
            Visit(rest, 0, children, visited, result);
        }

        return result;
    }

    private static bool IsChild(DossierOrderTreeNode node, IReadOnlyDictionary<Guid, DossierOrderTreeNode> nodes) =>
        node.ParentOrderId is { } parent && parent != node.OrderId && nodes.ContainsKey(parent);

    private static List<DossierOrderTreeNode> InOrder(IEnumerable<DossierOrderTreeNode> nodes) =>
        nodes.OrderBy(node => node.Number).ThenBy(node => node.OrderId).ToList();

    private static void Visit(
        DossierOrderTreeNode node,
        int level,
        IReadOnlyDictionary<Guid, List<DossierOrderTreeNode>> children,
        HashSet<Guid> visited,
        List<DossierOrderTreeEntry> result)
    {
        if (!visited.Add(node.OrderId))
        {
            return;
        }

        result.Add(new DossierOrderTreeEntry(node.OrderId, level));
        if (!children.TryGetValue(node.OrderId, out var below))
        {
            return;
        }

        foreach (var child in below)
        {
            Visit(child, level + 1, children, visited, result);
        }
    }
}
