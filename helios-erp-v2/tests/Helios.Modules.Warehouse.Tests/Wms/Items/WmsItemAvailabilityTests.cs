#if HELIOS_WAREHOUSE_INFRASTRUCTURE
using FluentAssertions;
using Helios.Modules.Warehouse.Application.Wms.Items;
using Helios.Modules.Warehouse.Infrastructure.Wms.Items;
using Helios.Shared.Domain.Exceptions;
using Xunit;

namespace Helios.Modules.Warehouse.Tests.Wms.Items;

/// <summary>Filter und Sortierung nach Verfügbarkeit (WR-62, Teil 4 WR-P30, WR-P31) und ihre Grenze (Paket WS, Nachbesserung).</summary>
public sealed class WmsItemAvailabilityTests
{
    private static readonly Guid ClientId = Guid.Parse("7a000000-0000-4000-8000-0000000000c1");
    private static readonly Guid Free = Guid.Parse("7a000000-0000-4000-8000-000000000a01");
    private static readonly Guid PartlyReserved = Guid.Parse("7a000000-0000-4000-8000-000000000a02");
    private static readonly Guid FullyReserved = Guid.Parse("7a000000-0000-4000-8000-000000000a03");
    private static readonly Guid Empty = Guid.Parse("7a000000-0000-4000-8000-000000000a04");
    private static readonly Guid Unknown = Guid.Parse("7a000000-0000-4000-8000-000000000a05");

    // In der Reihenfolge der Artikelnummer.
    private static readonly IReadOnlyList<Guid> ByNumber = [Free, PartlyReserved, FullyReserved, Empty, Unknown];

    private static readonly Dictionary<Guid, WmsItemStock> Stock = new()
    {
        [Free] = new(5m, 0m),
        [PartlyReserved] = new(10m, 3m),
        [FullyReserved] = new(2m, 2m),
        [Empty] = new(0m, 0m),
    };

    private static WmsItemQuery Query(WmsAvailabilityFilter filter, WmsItemSort sort = WmsItemSort.Number, bool descending = false) =>
        new(ClientId, null, null, null, null, null, null, null, false, filter, sort, descending);

    [Fact]
    public void Available_filter_keeps_items_with_stock_above_reservation()
    {
        WmsItemReadStore.ByAvailability(ByNumber, Stock, Query(WmsAvailabilityFilter.Available))
            .Should().Equal(Free, PartlyReserved);
    }

    [Fact]
    public void Reserved_filter_keeps_items_with_stock_and_reservation()
    {
        WmsItemReadStore.ByAvailability(ByNumber, Stock, Query(WmsAvailabilityFilter.Reserved))
            .Should().Equal(PartlyReserved, FullyReserved);
    }

    [Fact]
    public void Sort_by_available_keeps_number_order_for_ties_and_counts_missing_figures_as_zero()
    {
        var descending = WmsItemReadStore.ByAvailability(ByNumber, Stock, Query(WmsAvailabilityFilter.None, WmsItemSort.Available, descending: true));
        var ascending = WmsItemReadStore.ByAvailability(ByNumber, Stock, Query(WmsAvailabilityFilter.None, WmsItemSort.Available));
        var unsorted = WmsItemReadStore.ByAvailability(ByNumber, Stock, Query(WmsAvailabilityFilter.None));

        descending.Should().Equal(PartlyReserved, Free, FullyReserved, Empty, Unknown);
        ascending.Should().Equal(FullyReserved, Empty, Unknown, Free, PartlyReserved);
        unsorted.Should().Equal(ByNumber);
    }

    [Fact]
    public void Too_many_candidates_is_a_rule_and_not_a_server_error()
    {
        // Nachprüfung: vorher InvalidOperationException (HTTP 500); jetzt Regel, HTTP 422 über DomainExceptionHandler.
        var limit = () => WmsItemReadStore.EnsureAvailabilityCandidates(WmsItemReadStore.MaxAvailabilityCandidates);
        var over = () => WmsItemReadStore.EnsureAvailabilityCandidates(WmsItemReadStore.MaxAvailabilityCandidates + 1);

        limit.Should().NotThrow();
        over.Should().Throw<BusinessRuleViolationException>()
            .Where(exception => exception.Rule == WmsItemRuleNames.TooManyCandidates && exception.Message.Contains("Filter einschränken"));
    }
}
#endif
