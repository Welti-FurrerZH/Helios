using Helios.Modules.Tablet.Application.Outbound;
using Helios.Modules.Tablet.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Helios.Modules.Tablet.Infrastructure.Outbound;

/// <summary>
/// Verwirft die nicht gespeicherten Änderungen im <see cref="TabletDbContext"/> (<see cref="IOutboundChangeReset"/>):
/// neue Einträge werden losgelöst, geänderte auf ihre gelesenen Werte zurückgesetzt, gelöschte wiederhergestellt.
/// Gespeichertes bleibt unberührt; ein schon weitergezählter Zähler hinterlässt eine Lücke (unschädlich).
/// </summary>
internal sealed class TabletOutboundChangeReset(TabletDbContext context) : IOutboundChangeReset
{
    public int DiscardUnsaved()
    {
        var discarded = 0;
        foreach (var entry in context.ChangeTracker.Entries().ToList())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.State = EntityState.Detached;
                    discarded++;
                    break;
                case EntityState.Modified:
                    entry.CurrentValues.SetValues(entry.OriginalValues);
                    entry.State = EntityState.Unchanged;
                    discarded++;
                    break;
                case EntityState.Deleted:
                    entry.State = EntityState.Unchanged;
                    discarded++;
                    break;
            }
        }

        return discarded;
    }
}
