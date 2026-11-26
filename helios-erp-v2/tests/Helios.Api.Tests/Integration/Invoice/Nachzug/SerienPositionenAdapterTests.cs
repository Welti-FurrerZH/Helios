using FluentAssertions;
using Helios.Api.Integration.Invoice;
using Helios.Api.Tests.Integration.Business;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Invoice.Application.Series;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Infrastructure.Persistence.Items;
using Helios.Modules.Order.Application.Integration.Invoicing;
using Helios.Modules.Order.Infrastructure.Persistence.Invoicing;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Pricing;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Api.Tests.Integration.Invoice.Nachzug;

/// <summary>
/// Nachzug N2, Punkt 1 und 2: Der Host schliesst die Serienfakturierung an das Angebot des Auftrags an
/// (<see cref="ISeriesOrderPositionSource"/>, Befund serie/B1, B2), und die Artikel der Rechnung tragen die
/// Mindestmenge (R-82, Befund serie/B4). Übersetzen und bündeln, ohne Fachregel.
/// </summary>
public sealed class SerienPositionenAdapterTests : IDisposable
{
    private static readonly Guid OrderX = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7301");
    private static readonly Guid TaskX = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7302");
    private static readonly Guid PositionX = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7303");
    private static readonly Guid ItemX = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-1a2b3c4d7304");

    private readonly InvoiceAdapterTestServices _services = new();

    private ISeriesOrderPositionSource Source => _services.Get<ISeriesOrderPositionSource>();

    public void Dispose() => _services.Dispose();

    /// <summary>Der Host wie in <c>Program.cs</c> mit den Zeilen der Module und des Blocks «Rechnung».</summary>
    private static ServiceProvider Host()
    {
        var services = HostServices.Create();
        services.AddOrderInvoicing();
        services.AddItemBatchReader();
        services.AddHeliosInvoiceIntegration(new ConfigurationBuilder().Build());
        return HostServices.Build(services);
    }

    [Fact]
    public void Im_Host_ist_der_Port_der_Serie_der_Adapter_und_verfuegbar()
    {
        using var provider = Host();
        using var scope = provider.CreateScope();

        var source = scope.ServiceProvider.GetRequiredService<ISeriesOrderPositionSource>();

        source.GetType().Name.Should().Be("SeriesOrderPositionSourceAdapter");
        source.IsAvailable.Should().BeTrue("sonst fällt die Serie auf die fakturierbaren Positionen ohne Gebühren zurück");
    }

    [Fact]
    public void Der_Container_baut_den_Handler_des_Angebots()
    {
        using var provider = Host();
        using var scope = provider.CreateScope();

        var handler = scope.ServiceProvider.GetService<IRequestHandler<ListSeriesOrderPositions, FluentResults.Result<SeriesOrderPositionsDto>>>();

        handler.Should().BeOfType<ListSeriesOrderPositionsHandler>();
    }

    [Fact]
    public async Task Uebersetzt_Etappen_und_Positionen_mit_Reihenfolge_und_teilt_ueber_200_Auftraege()
    {
        _services.Answer<ListSeriesOrderPositions, SeriesOrderPositionsDto>(query => query.OrderIds.Contains(OrderX)
            ? new SeriesOrderPositionsDto(
                [new SeriesOrderTaskDto(TaskX, OrderX, 3)],
                [new SeriesOrderPositionDto(PositionX, OrderX, TaskX, 7, ItemX, 4, false, 2m, 12.5m, 13.1m, 5m, 99)])
            : new SeriesOrderPositionsDto([], []));

        var result = await Source.GetAsync([OrderX, OrderX, Guid.Empty, .. InvoiceAdapterTestServices.Ids(200)], CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Tasks.Should().Equal(new SeriesOrderTask(TaskX, OrderX, 3));
        result.Value.Positions.Should().Equal(new SeriesOrderPosition(PositionX, OrderX, TaskX, ItemX, PriceLineKind.Fee, 2m, 12.5m, 13.1m, 5m, 7));
        _services.Sent<ListSeriesOrderPositions>().Select(query => query.OrderIds.Count).Should().Equal(200, 1);
    }

    [Fact]
    public async Task Ein_Fehler_wird_durchgereicht_ohne_Auftraege_wird_nichts_gesendet()
    {
        _services.Fails<ListSeriesOrderPositions, SeriesOrderPositionsDto>(new UnauthorizedError());

        var failed = await Source.GetAsync([OrderX], CancellationToken.None);
        var empty = await Source.GetAsync([], CancellationToken.None);

        failed.IsFailed.Should().BeTrue();
        failed.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        empty.Value.Should().BeSameAs(SeriesOrderPositions.Empty);
        _services.Sent<ListSeriesOrderPositions>().Should().ContainSingle();
    }

    [Fact]
    public async Task Die_Artikel_der_Rechnung_tragen_die_Mindestmenge()
    {
        _services.Answer<ListItemOptionsByIds, IReadOnlyList<ItemOptionDto>>(query => query.Ids
            .Select(id => new ItemOptionDto(id, "5000", "Umzugsbox", null, 3, false, null, 1, null, null, null, null, null, null,
                IsDiscountAllowed: true, IsFlatPrice: false, IsOverwritable: false, false, false, false, IsHelperItem: false, IsActive: true, MinQuantity: 10m))
            .ToList());

        var items = await _services.Get<IInvoiceItemCatalog>().GetManyAsync([ItemX], "de", CancellationToken.None);

        items.Should().ContainSingle().Which.MinQuantity.Should().Be(10m);
    }
}
