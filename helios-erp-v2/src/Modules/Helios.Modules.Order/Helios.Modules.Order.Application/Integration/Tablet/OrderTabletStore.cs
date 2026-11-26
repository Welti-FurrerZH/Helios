using Helios.Modules.Order.Domain.Orders;

namespace Helios.Modules.Order.Application.Integration.Tablet;

/// <summary>
/// Datenzugriff der Angebote an die Schnittstelle zum Tablet (Entwurf XOR 6.2). Nur Zeilen des
/// aktuellen Mandanten, nur nicht gelöschte. Die beiden Auswahlen laufen über den Teilindex
/// «Übertragungsstatus = 1» (<c>ix_order_tasks_tablet_marked</c> auf Mandant und «Datum von»);
/// die feste Zahl 1 steht deshalb als Wert in der Abfrage.
/// </summary>
public interface IOrderTabletStore
{
    /// <summary>
    /// XR-01 ohne Dossier: nicht gelöschte Etappen nicht gelöschter Aufträge mit «In Disposition
    /// anzeigen», Status 25 bis 99, mindestens einer nicht gelöschten Zuteilung und Übertragungsstatus
    /// 1; ohne Datumsgrenze; nach «Datum von» und Id, höchstens <paramref name="take"/>.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListMarkedTaskIdsAsync(int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Wie <see cref="ListMarkedTaskIdsAsync"/>, zusätzlich «Datum von» bis und mit
    /// <paramref name="upTo"/> (XR-14).
    /// </summary>
    Task<IReadOnlyList<Guid>> ListAutoCloseTaskIdsAsync(DateOnly upTo, int take, CancellationToken cancellationToken = default);

    /// <summary>Die nicht gelöschten Etappen mit diesen Ids in einer Abfrage, zum Ändern verfolgt.</summary>
    Task<IReadOnlyList<OrderTask>> LoadTasksAsync(IReadOnlyCollection<Guid> taskIds, CancellationToken cancellationToken = default);
}
