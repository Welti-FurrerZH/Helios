using FluentAssertions;
using FluentResults;
using Helios.Api.Integration.Warehouse.Wms.Orders;
using Helios.Modules.Order.Application.Integration.Wms;
using Helios.Modules.Warehouse.Application.Wms.Common.Ports;
using Helios.Modules.Warehouse.Application.Wms.Orders.Portal;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Orders;

/// <summary>
/// Paket WAK: Adapter des Ports <see cref="IOrderWmsHeadSync"/> (Kopfänderungen des Auftrags → Portaldaten des WMS) und
/// die neuen Felder des Entwurfs im Adapter von <see cref="IWmsOrderGateway"/> (K2). Nur <c>sender.Send</c>; erfundene Werte.
/// </summary>
public sealed class OrderWmsHeadSyncAdapterTests : IDisposable
{
    private static readonly Guid OrderId = Guid.Parse("5b2e0000-0000-4000-8000-0000000000c1");
    private static readonly DateOnly Day = new(2026, 12, 18);

    private static readonly OrderWmsHeadChange Change = new(
        OrderId, "Leihgabe Beispiel", Day, "PO-9", "Beispiel Bea", "044 111 11 11", "078 111 11 11", "bea@example.test", "KST 0815");

    private static readonly OrderWmsHeadChange Before = Change with { Title = "Leihgabe alt" };

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public OrderWmsHeadSyncAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddScoped<IOrderWmsHeadSync, UnavailableOrderWmsHeadSync>();
        services.AddScoped<IWmsOrderGateway, UnavailableWmsOrderGateway>();
        services.AddWmsOrderAdapters();
        services.AddWmsOrderAdapters();
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private IOrderWmsHeadSync Heads => _scope.ServiceProvider.GetRequiredService<IOrderWmsHeadSync>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    [Fact]
    public void Registrierung_ersetzt_die_Ersatz_Umsetzung_des_Auftrags()
    {
        Heads.IsAvailable.Should().BeTrue();
        Heads.GetType().Name.Should().Be("OrderWmsHeadSyncAdapter");
        _scope.ServiceProvider.GetServices<IOrderWmsHeadSync>().Should().ContainSingle();
    }

    [Fact]
    public async Task Kopf_geht_Feld_fuer_Feld_mit_dem_Kopf_vor_dem_Speichern_an_den_Befehl_des_WMS()
    {
        _sender.Send(Arg.Any<SyncWmsPortalOrderHead>(), Arg.Any<CancellationToken>()).Returns(Result.Ok());

        var result = await Heads.HeadChangedAsync(Before, Change, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _sender.Received(1).Send(
            Arg.Is<SyncWmsPortalOrderHead>(command => command.OrderId == OrderId
                && command.Head == new WmsPortalOrderHead("Leihgabe Beispiel", Day, "PO-9", "Beispiel Bea", "044 111 11 11", "078 111 11 11", "bea@example.test", "KST 0815")
                && command.Previous == new WmsPortalOrderHead("Leihgabe alt", Day, "PO-9", "Beispiel Bea", "044 111 11 11", "078 111 11 11", "bea@example.test", "KST 0815")),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Fehler_des_WMS_kommen_zurueck_ein_Versionskonflikt_der_Portaldaten_als_ConflictError()
    {
        _sender.Send(Arg.Any<SyncWmsPortalOrderHead>(), Arg.Any<CancellationToken>()).Returns(Result.Fail(new UnauthorizedError()));
        var refused = await Heads.HeadChangedAsync(Before, Change, CancellationToken.None);

        _sender.Send(Arg.Any<SyncWmsPortalOrderHead>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ConcurrencyConflictException(nameof(WmsOrderPortalData), OrderId));
        var conflict = await Heads.HeadChangedAsync(Before, Change, CancellationToken.None);

        refused.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        conflict.Errors.Should().ContainSingle(error => error is ConflictError)
            .Which.Metadata["entityType"].Should().Be(nameof(WmsOrderPortalData));
    }

    /// <summary>
    /// Nachprüfung WAK Punkt 3: Scheitert in der Befehlsklammer das Speichern des Auftrags selbst (gleichzeitige Änderung),
    /// meldet der Adapter keinen Konflikt des Portals: die Ausnahme geht weiter und wird zum HTTP 409 des Auftrags.
    /// </summary>
    [Fact]
    public async Task Versionskonflikt_am_Auftrag_geht_als_Ausnahme_weiter()
    {
        _sender.Send(Arg.Any<SyncWmsPortalOrderHead>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new ConcurrencyConflictException("OrderEntry", OrderId));

        var act = () => Heads.HeadChangedAsync(Before, Change, CancellationToken.None);

        (await act.Should().ThrowAsync<ConcurrencyConflictException>()).Which.EntityType.Should().Be("OrderEntry");
    }

    [Fact]
    public async Task Entwurf_mit_Kontakt_Kostenstelle_und_unveraenderter_Notiz_geht_an_den_Auftrag()
    {
        _sender.Send(Arg.Any<UpdateWarehouseOrder>(), Arg.Any<CancellationToken>()).Returns(Result.Ok());
        var draft = new WmsOrderDraft(
            Guid.Parse("5b2e0000-0000-4000-8000-0000000000c2"),
            Guid.Empty,
            "Ausstellung",
            Day,
            "REF-1",
            null,
            null,
            null,
            new WmsTaskDraft("Etappe 1", Day, null, null, null, string.Empty, "3 m3", string.Empty, string.Empty, string.Empty, false),
            [],
            [],
            "Beispiel Bea",
            "044 111 11 11",
            "078 111 11 11",
            "bea@example.test",
            "KST 0815",
            KeepCustomerContact: true);

        var result = await _scope.ServiceProvider.GetRequiredService<IWmsOrderGateway>().UpdateOrderAsync(OrderId, draft, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        await _sender.Received(1).Send(
            Arg.Is<UpdateWarehouseOrder>(command => command.OrderId == OrderId
                && command.Order.Notes == null
                && command.Order.KeepCustomerContact
                && command.Order.ContactPerson == "Beispiel Bea"
                && command.Order.ContactPhone == "044 111 11 11"
                && command.Order.ContactMobile == "078 111 11 11"
                && command.Order.ContactEmail == "bea@example.test"
                && command.Order.CostCenter == "KST 0815"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Entwurf_ohne_Kontaktangaben_laesst_sie_im_Auftrag_unveraendert()
    {
        _sender.Send(Arg.Any<UpdateWarehouseOrder>(), Arg.Any<CancellationToken>()).Returns(Result.Ok());
        var draft = new WmsOrderDraft(
            Guid.Empty, Guid.Empty, "Ausstellung", Day, "REF-1", null, null, "intern",
            new WmsTaskDraft("Etappe 1", Day, null, null, null, string.Empty, "3 m3", string.Empty, string.Empty, string.Empty, false), [], []);

        await _scope.ServiceProvider.GetRequiredService<IWmsOrderGateway>().UpdateOrderAsync(OrderId, draft, CancellationToken.None);

        await _sender.Received(1).Send(
            Arg.Is<UpdateWarehouseOrder>(command => command.Order.Notes == "intern"
                && !command.Order.KeepCustomerContact
                && command.Order.ContactPerson == null
                && command.Order.ContactPhone == null
                && command.Order.ContactMobile == null
                && command.Order.ContactEmail == null
                && command.Order.CostCenter == null),
            Arg.Any<CancellationToken>());
    }
}
