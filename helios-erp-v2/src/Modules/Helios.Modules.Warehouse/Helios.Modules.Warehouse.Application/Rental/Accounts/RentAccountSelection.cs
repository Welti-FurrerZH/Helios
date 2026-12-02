using System.Globalization;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Integration;
using Helios.Modules.Warehouse.Domain.Rental;
using Helios.Shared.Domain.Abstractions;

namespace Helios.Modules.Warehouse.Application.Rental.Accounts;

/// <summary>Eine geladene Auswahl (R-25): Konten mit ihren Positionen und Namen; gemeinsam für Maske und Druck.</summary>
/// <param name="Accounts">Konten nach Kundenname und Kundennummer.</param>
/// <param name="Items">Artikel der Positionen (leer, wenn der Artikelstamm nicht angeschlossen ist).</param>
public sealed record RentLoadedSelection(IReadOnlyList<RentLoadedAccount> Accounts, IReadOnlyDictionary<Guid, WarehouseItem> Items);

/// <summary>Ein Konto der Auswahl.</summary>
/// <param name="Lines">Positionen nach Auftrag, Etappe, Artikeltext.</param>
public sealed record RentLoadedAccount(Guid AccountId, Guid CustomerId, int CustomerNumber, string CustomerName, IReadOnlyList<RentLoadedLine> Lines);

/// <summary>Eine Position der Auswahl mit Artikel und «fakturiert bis».</summary>
public sealed record RentLoadedLine(RentAccountLine Line, string ItemNumber, string ItemName, DateOnly? InvoicedThrough);

/// <summary>
/// Laden der Auswahl, Bereich des Benutzers und Namen (R-21, R-25, R-26). Ohne eigene Registrierung: die Handler
/// reichen ihre Abhängigkeiten herein.
/// </summary>
public static class RentAccountSelection
{
    /// <summary>Sprache der Artikeltexte.</summary>
    public const string Language = RentIntegrationSupport.Language;

    /// <summary>Reihenfolge der Texte (Kunden, Artikel) wie in der Maske.</summary>
    public static StringComparer TextOrder { get; } = StringComparer.Create(CultureInfo.GetCultureInfo("de-CH"), ignoreCase: true);

    /// <summary>
    /// R-21: Bereich, auf den der Benutzer beschränkt ist; <c>null</c> = alle (Administrator, oder Bereich des
    /// Benutzers unbekannt wie in <see cref="WarehouseAccess"/>).
    /// </summary>
    public static async Task<Guid?> RestrictedDepartmentAsync(ICurrentUser currentUser, IWarehouseNames names, CancellationToken cancellationToken)
    {
        var scope = await WarehouseAccess.GetScopeAsync(currentUser, names, cancellationToken).ConfigureAwait(false);
        return scope.SeesAll ? null : scope.DepartmentId;
    }

    /// <summary>R-21: Eine Position trifft den Bereich, wenn er Bereich des Auftrags oder Dispositionsbereich der Etappe ist.</summary>
    public static bool MatchesDepartment(RentAccountLine line, Guid? departmentId)
    {
        ArgumentNullException.ThrowIfNull(line);
        return departmentId is not { } department || line.DepartmentId == department || line.SchedulingDepartmentId == department;
    }

    /// <summary>
    /// R-21 für eine einzelne Position (Journal, Befehle der Maske): sichtbar, wenn sie selbst oder eine Position
    /// derselben Zeile (Konto, Auftrag, Artikel) den Bereich trifft – dieselbe Bedingung wie beim Laden. Die
    /// Geschwister liest die Lesesicht über (tenant, order_id).
    /// </summary>
    public static async Task<bool> IsVisibleAsync(RentAccountLine line, Guid? departmentId, IRentAccountReadStore store, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(store);
        if (MatchesDepartment(line, departmentId))
        {
            return true;
        }

        var key = KeyOf(line);
        var siblings = await store.ListLinesAsync([line.OrderId], cancellationToken).ConfigureAwait(false);
        return siblings.Any(view => KeyOf(view.Line) == key && MatchesDepartment(view.Line, departmentId));
    }

    /// <summary>
    /// Lädt die Positionen der gewählten Zeilen (Konto, Auftrag, Artikel) mit allen nicht gelöschten Positionen
    /// dieses Auftrags und Artikels. Ist der Benutzer auf einen Bereich beschränkt, bleibt eine Zeile nur, wenn
    /// eine ihrer Positionen den Bereich trifft (dieselbe Bedingung wie die Suche).
    /// </summary>
    public static async Task<RentLoadedSelection> LoadAsync(
        IReadOnlyCollection<RentSelectionKey> selection,
        Guid? departmentId,
        IRentAccountReadStore store,
        IWarehouseNames names,
        IWarehouseItemCatalog items,
        IRentInvoicedPeriods invoiced,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(selection);
        var keys = selection
            .Where(key => key is not null && key.AccountId != Guid.Empty && key.OrderId != Guid.Empty && key.ItemId != Guid.Empty)
            .ToHashSet();
        if (keys.Count == 0)
        {
            return new RentLoadedSelection([], new Dictionary<Guid, WarehouseItem>());
        }

        var views = await store.ListLinesAsync([.. keys.Select(key => key.OrderId).Distinct()], cancellationToken).ConfigureAwait(false);
        var chosen = views
            .Where(view => keys.Contains(KeyOf(view.Line)))
            .GroupBy(view => KeyOf(view.Line))
            .Where(group => group.Any(view => MatchesDepartment(view.Line, departmentId)))
            .SelectMany(group => group)
            .ToList();
        if (chosen.Count == 0)
        {
            return new RentLoadedSelection([], new Dictionary<Guid, WarehouseItem>());
        }

        var itemMap = await ItemsAsync(items, chosen.Select(view => view.Line.ItemId), cancellationToken).ConfigureAwait(false);
        var customerMap = await CustomersAsync(names, chosen.Select(view => view.CustomerId), cancellationToken).ConfigureAwait(false);
        var billing = await BillingAsync(invoiced, chosen.Select(view => view.Line.Id.Value), cancellationToken).ConfigureAwait(false);

        var accounts = chosen
            .GroupBy(view => (view.Line.AccountId.Value, view.CustomerId))
            .Select(group =>
            {
                customerMap.TryGetValue(group.Key.CustomerId, out var customer);
                var lines = group
                    .Select(view => Loaded(view.Line, itemMap, billing))
                    .OrderBy(line => line.Line.OrderNumber)
                    .ThenBy(line => line.Line.TaskNumber)
                    .ThenBy(line => line.ItemName, TextOrder)
                    .ThenBy(line => line.Line.EnteredAt)
                    .ToList();
                return new RentLoadedAccount(group.Key.Value, group.Key.CustomerId, customer?.Number ?? 0, customer?.Name ?? string.Empty, lines);
            })
            .OrderBy(account => account.CustomerName, TextOrder)
            .ThenBy(account => account.CustomerNumber)
            .ThenBy(account => account.AccountId)
            .ToList();
        return new RentLoadedSelection(accounts, itemMap);
    }

    /// <summary>Artikel nach Id (in Blöcken zu 200); leer, wenn der Artikelstamm nicht angeschlossen ist.</summary>
    public static async Task<IReadOnlyDictionary<Guid, WarehouseItem>> ItemsAsync(IWarehouseItemCatalog items, IEnumerable<Guid> itemIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(items);
        var result = new Dictionary<Guid, WarehouseItem>();
        if (!items.IsAvailable)
        {
            return result;
        }

        foreach (var chunk in RentIntegrationSupport.Chunks(itemIds))
        {
            foreach (var item in await items.GetManyAsync(chunk, Language, cancellationToken).ConfigureAwait(false))
            {
                result[item.Id] = item;
            }
        }

        return result;
    }

    /// <summary>Kunden nach Id (in Blöcken zu 200); leer, wenn die Namen nicht angeschlossen sind.</summary>
    public static async Task<IReadOnlyDictionary<Guid, WarehouseCustomer>> CustomersAsync(IWarehouseNames names, IEnumerable<Guid> customerIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(names);
        var result = new Dictionary<Guid, WarehouseCustomer>();
        if (!names.IsAvailable)
        {
            return result;
        }

        foreach (var chunk in RentIntegrationSupport.Chunks(customerIds))
        {
            foreach (var customer in await names.GetCustomersAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                result[customer.Id] = customer;
            }
        }

        return result;
    }

    /// <summary>Der Schlüssel einer Position in der Auswahl.</summary>
    public static RentSelectionKey KeyOf(RentAccountLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return new RentSelectionKey(line.AccountId.Value, line.OrderId, line.ItemId);
    }

    private static async Task<IReadOnlyDictionary<Guid, RentLineBilling>> BillingAsync(IRentInvoicedPeriods invoiced, IEnumerable<Guid> lineIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, RentLineBilling>();
        if (!invoiced.IsAvailable)
        {
            return result;
        }

        foreach (var chunk in RentIntegrationSupport.Chunks(lineIds))
        {
            foreach (var billing in await invoiced.GetAsync(chunk, cancellationToken).ConfigureAwait(false))
            {
                result[billing.RentAccountLineId] = billing;
            }
        }

        return result;
    }

    private static RentLoadedLine Loaded(RentAccountLine line, IReadOnlyDictionary<Guid, WarehouseItem> items, IReadOnlyDictionary<Guid, RentLineBilling> billing)
    {
        items.TryGetValue(line.ItemId, out var item);
        billing.TryGetValue(line.Id.Value, out var invoiced);
        return new RentLoadedLine(line, item?.Number ?? string.Empty, item?.Name ?? string.Empty, line.BilledThrough(invoiced?.BilledThrough));
    }
}
