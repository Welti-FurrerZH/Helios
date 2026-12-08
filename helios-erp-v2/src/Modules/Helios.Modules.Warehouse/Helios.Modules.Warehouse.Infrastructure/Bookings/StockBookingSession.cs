using System.Collections;
using Helios.Modules.Warehouse.Application.Bookings;
using Helios.Modules.Warehouse.Domain.Stock;
using Helios.Modules.Warehouse.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Helios.Modules.Warehouse.Infrastructure.Bookings;

/// <summary>
/// Blick der Buchung auf den Kontext des Lagers (eine Instanz je Anfrage). Nach einem gescheiterten Speichern
/// leert <c>HeliosDbContext</c> die Verfolgung; eine Bewegung ist dann gelöst (verworfen).
/// </summary>
internal sealed class StockBookingSession(WarehouseDbContext context) : IStockBookingSession
{
    /// <inheritdoc />
    public MovementSaveState StateOf(StockMovement movement)
    {
        ArgumentNullException.ThrowIfNull(movement);
        return context.Entry(movement).State switch
        {
            EntityState.Detached => MovementSaveState.Discarded,
            EntityState.Added => MovementSaveState.Pending,
            _ => MovementSaveState.Saved,
        };
    }

    /// <inheritdoc />
    /// <remarks>
    /// Neben den Zuständen richtet das Verwerfen auch die Sammlungen der verfolgten Objekte wieder her (z. B.
    /// <c>RentAccountLine.Entries</c>, <c>StorageLocation.Shares</c>, <c>InventoryRun.Counts</c>). Ein neues Objekt
    /// nimmt EF beim Lösen selbst aus der Sammlung seines Hauptobjekts (geprüft: keine verworfene Journalzeile bleibt
    /// in der Mietposition, die nächste Speicherung im selben Scope speichert nichts). Ein Objekt, dessen Löschung
    /// verworfen wird, legt EF dagegen nicht in die Sammlung zurück: Das Aggregat sähe es im selben Scope nicht
    /// mehr (z. B. eine Freigabe des Orts). Beides stellt <see cref="RestoreCollections"/> her.
    /// </remarks>
    public int DiscardUnsavedChanges()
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
                    // Ein Objekt kann vor dem Löschen geändert worden sein: Ein Bestand wird geleert (Menge 0) und
                    // dann entfernt. Ohne die gelesenen Werte bliebe die Menge 0 stehen, und die nächste
                    // Speicherung im selben Scope schriebe sie als Änderung (Bestand weg, ohne Bewegung).
                    entry.CurrentValues.SetValues(entry.OriginalValues);
                    entry.State = EntityState.Unchanged;
                    discarded++;
                    break;
            }
        }

        if (discarded > 0)
        {
            RestoreCollections();
        }

        return discarded;
    }

    /// <summary>
    /// Jede Sammlung eines verfolgten Objekts enthält danach genau die verfolgten abhängigen Objekte, deren
    /// Fremdschlüssel auf es zeigt: gelöste fallen heraus, fehlende kommen zurück. Ohne automatische Erkennung der
    /// Änderungen, damit EF den halb wiederhergestellten Stand nicht zwischendurch als Änderung erkennt.
    /// </summary>
    private void RestoreCollections()
    {
        var tracker = context.ChangeTracker;
        var detect = tracker.AutoDetectChangesEnabled;
        tracker.AutoDetectChangesEnabled = false;
        try
        {
            var tracked = tracker.Entries().ToList();
            var trackedEntities = new HashSet<object>(tracked.Select(entry => entry.Entity), ReferenceEqualityComparer.Instance);
            var lookups = new Dictionary<IForeignKey, ILookup<object, EntityEntry>>();
            foreach (var principal in tracked)
            {
                foreach (var navigation in principal.Metadata.GetNavigations().Where(navigation => navigation.IsCollection))
                {
                    var accessor = navigation.GetCollectionAccessor();
                    if (accessor is null)
                    {
                        continue;
                    }

                    var members = ((IEnumerable?)principal.Collection(navigation.Name).CurrentValue)?.Cast<object>().ToList() ?? [];
                    foreach (var member in members.Where(member => !trackedEntities.Contains(member)))
                    {
                        accessor.Remove(principal.Entity, member);
                    }

                    var present = new HashSet<object>(members, ReferenceEqualityComparer.Instance);
                    foreach (var dependent in DependentsOf(principal, navigation.ForeignKey, tracked, lookups).Where(dependent => !present.Contains(dependent.Entity)))
                    {
                        accessor.Add(principal.Entity, dependent.Entity, forMaterialization: false);
                    }
                }
            }
        }
        finally
        {
            tracker.AutoDetectChangesEnabled = detect;
        }
    }

    /// <summary>
    /// Die verfolgten Objekte, deren Fremdschlüssel auf <paramref name="principal"/> zeigt. Einteilige Schlüssel über
    /// eine Nachschlagetabelle je Fremdschlüssel (eine Mietposition kann Hunderte Journalzeilen haben).
    /// </summary>
    private static IEnumerable<EntityEntry> DependentsOf(
        EntityEntry principal,
        IForeignKey foreignKey,
        IReadOnlyList<EntityEntry> tracked,
        Dictionary<IForeignKey, ILookup<object, EntityEntry>> lookups)
    {
        if (foreignKey.Properties.Count != 1)
        {
            return tracked.Where(dependent => PointsTo(dependent, principal, foreignKey));
        }

        if (!lookups.TryGetValue(foreignKey, out var lookup))
        {
            var property = foreignKey.Properties[0].Name;
            lookup = tracked
                .Where(dependent => foreignKey.DeclaringEntityType.IsAssignableFrom(dependent.Metadata))
                .Select(dependent => (Key: dependent.Property(property).CurrentValue, Entry: dependent))
                .Where(row => row.Key is not null)
                .ToLookup(row => row.Key!, row => row.Entry);
            lookups[foreignKey] = lookup;
        }

        var key = principal.Property(foreignKey.PrincipalKey.Properties[0].Name).CurrentValue;
        return key is null ? [] : lookup[key];
    }

    private static bool PointsTo(EntityEntry dependent, EntityEntry principal, IForeignKey foreignKey)
    {
        if (!foreignKey.DeclaringEntityType.IsAssignableFrom(dependent.Metadata))
        {
            return false;
        }

        for (var index = 0; index < foreignKey.Properties.Count; index++)
        {
            var value = dependent.Property(foreignKey.Properties[index].Name).CurrentValue;
            var key = principal.Property(foreignKey.PrincipalKey.Properties[index].Name).CurrentValue;
            if (value is null || !value.Equals(key))
            {
                return false;
            }
        }

        return true;
    }
}
