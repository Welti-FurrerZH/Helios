using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using FluentResults;
using Helios.Modules.Warehouse.Application.Wms.Orders;
using Helios.Modules.Warehouse.Application.Wms.Portal.Catalog;
using Helios.Modules.Warehouse.Application.Wms.Portal.Common;
using Helios.Modules.Warehouse.Application.Wms.Portal.Orders;
using Helios.Modules.Warehouse.Domain.Wms.Portal;
using NSubstitute;
using static Helios.Api.Tests.Integration.Warehouse.Wms.Portal.PortalHttpSamples;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Portal;

/// <summary>
/// Anlegen über HTTP (Abgleich T4; WR-P58: 201 mit Daten): Adresse (WR-P25, WR-P26) und Auftrag (WR-P40 bis WR-P42, WR-P50,
/// WR-P61) antworten 201 mit <c>Location</c> der Einzelansicht. Die Aufträge laufen über die Controller und die Handler des
/// Portals, Teil 1 ist ein Ersatz-Port (nicht die Kernumsetzung).
/// </summary>
public sealed class PortalCreatedHttpTests
{
    [Fact]
    public async Task Eine_neue_Adresse_antwortet_201_mit_Location_und_der_Adresse()
    {
        await using var host = await PortalHttpHost.StartAsync();
        host.SignIn(PortalFunctions.AddressesEdit, PortalFunctions.AddressesRead);
        host.Addresses.NextNumberAsync(PortalHttpHost.ClientId, Arg.Any<CancellationToken>()).Returns(7);
        PortalAddress? added = null;
        host.Addresses.When(addresses => addresses.Add(Arg.Any<PortalAddress>())).Do(call => added = call.Arg<PortalAddress>());
        host.AddressReads.FindAsync(PortalHttpHost.ClientId, Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => added is not null && added.Id.Value == call.ArgAt<Guid>(1) ? added : null);

        var response = await host.Client().PostAsJsonAsync("api/portal/v1/addresses", AddressInput(), Json);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        added.Should().NotBeNull();
        response.Headers.Location.Should().Be(new Uri($"https://{PortalHttpHost.PortalHost}/api/portal/v1/addresses/{added!.Id.Value}"));
        var body = await response.Content.ReadFromJsonAsync<PortalAddressDto>(Json);
        body.Should().NotBeNull();
        body!.Id.Should().Be(added.Id.Value);
        body.Number.Should().Be(7);
        body.IsActive.Should().BeTrue("eine neue Adresse ist aktiv (WF-P15)");
        body.Data.CountryId.Should().Be(PortalHttpHost.SwitzerlandId, "ohne Land gilt die Schweiz (WR-P25)");
        body.CountryName.Should().Be("Schweiz");
        added.WmsClientId.Should().Be(PortalHttpHost.ClientId);
        await host.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Eine_neue_Adresse_mit_unbekanntem_Land_ergibt_400_und_wird_nicht_gespeichert()
    {
        await using var host = await PortalHttpHost.StartAsync();
        host.SignIn(PortalFunctions.AddressesEdit, PortalFunctions.AddressesRead);

        var response = await host.Client().PostAsJsonAsync(
            "api/portal/v1/addresses",
            AddressInput() with { CountryId = Guid.Parse("0190c000-0000-7000-8000-0000000000d9") },
            Json);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        host.Addresses.DidNotReceiveWithAnyArgs().Add(default!);
        await host.UnitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Ein_neuer_Auftrag_antwortet_201_mit_Location_und_Mails_Protokoll_in_einer_Speicherung()
    {
        await using var host = await PortalHttpHost.StartAsync();
        var principal = host.SignIn(PortalFunctions.OrdersEdit);
        host.AcceptOrders();
        var key = Guid.Parse("0190c000-0000-7000-8000-0000000000f7");

        using var request = CreateOrder(OrderInput(), key);
        var response = await host.Client().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location.Should().Be(new Uri($"https://{PortalHttpHost.PortalHost}/api/portal/v1/orders/{OrderId}"));
        var body = await response.Content.ReadFromJsonAsync<PortalOrderSaved>(Json);
        body.Should().NotBeNull();
        body!.OrderId.Should().Be(OrderId);
        body.Version.Should().Be(3u);
        body.OrderNumber.Should().Be("300-00012");
        body.DossierNumber.Should().Be(2_261_103_101L);
        await host.Intake.Received(1).CreateAsync(
            PortalHttpHost.ClientId,
            Arg.Is<WmsPortalOrderInput>(input => input.Title == "Umzug Büro 3" && input.Status == 15),
            new WmsOrderOrigin(principal.AccountId.Value, key),
            Arg.Any<CancellationToken>());
        host.Notifications.Received(2).Add(Arg.Is<PortalNotification>(notification => notification.OrderId == OrderId));
        host.Events.Received(1).Append(PortalOrderEvents.Created, PortalHttpHost.ClientId, principal.AccountId, OrderId,
            Arg.Is<string>(detail => detail.Contains(PortalOrderEvents.OperationMarker(key), StringComparison.Ordinal)));
        await host.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("kein-schluessel")]
    public async Task Ein_Auftrag_ohne_gueltigen_Vorgangsschluessel_ergibt_400_ohne_Auftrag(string? header)
    {
        await using var host = await PortalHttpHost.StartAsync();
        host.SignIn(PortalFunctions.OrdersEdit);
        host.AcceptOrders();

        using var request = CreateOrder(OrderInput(), idempotencyKey: null);
        if (header is not null)
        {
            request.Headers.TryAddWithoutValidation(IdempotencyHeader, header);
        }

        var response = await host.Client().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("Idempotency-Key");
        await host.Intake.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default!, default);
        await host.UnitOfWork.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Eine_wiederholte_Anfrage_liefert_denselben_Auftrag_mit_201_ohne_zweiten_Auftrag()
    {
        await using var host = await PortalHttpHost.StartAsync();
        var principal = host.SignIn(PortalFunctions.OrdersEdit);
        host.AcceptOrders();
        var key = Guid.Parse("0190c000-0000-7000-8000-0000000000f8");
        host.Replays.FindAsync(principal.AccountId, PortalOrderEvents.Created, key, Arg.Any<CancellationToken>()).Returns(OrderId);
        host.Orders.GetAsync(PortalHttpHost.ClientId, OrderId, Arg.Any<CancellationToken>()).Returns(OrderView());

        using var request = CreateOrder(OrderInput(), key);
        var response = await host.Client().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        response.Headers.Location.Should().Be(new Uri($"https://{PortalHttpHost.PortalHost}/api/portal/v1/orders/{OrderId}"));
        await host.Intake.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default!, default);
        host.Notifications.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Fact]
    public async Task Ohne_Funktion_orders_edit_antwortet_der_Auftrag_403_im_Portalformat()
    {
        await using var host = await PortalHttpHost.StartAsync();
        host.SignIn(PortalFunctions.OrdersRead);

        using var request = CreateOrder(OrderInput(), Guid.NewGuid());
        var response = await host.Client().SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await response.ProblemRuleAsync()).Should().Be(PortalErrors.Code(PortalResultCodes.FunctionMissing), "403 trägt den Portal-Code in «rule»");
        await host.Intake.DidNotReceiveWithAnyArgs().CreateAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task Ohne_Portalsitzung_antwortet_das_Anlegen_401_im_Portalformat()
    {
        await using var host = await PortalHttpHost.StartAsync();

        var response = await host.Client(withCookie: false).PostAsJsonAsync("api/portal/v1/addresses", AddressInput(), Json);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await response.ProblemCodeAsync()).Should().Be(PortalErrors.Code(PortalResultCodes.SignInFailed));
        host.Addresses.DidNotReceiveWithAnyArgs().Add(default!);
    }
}
