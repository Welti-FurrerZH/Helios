using FluentAssertions;
using Helios.Modules.Warehouse.Api.Wms.DeskBookings;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Wms.Common;
using Helios.Modules.Warehouse.Application.Wms.DeskBookings;
using Helios.Modules.Warehouse.Domain.Rules;
using Helios.Modules.Warehouse.Domain.Wms;
using Helios.Shared.Application.Extensions;
using Helios.Shared.Domain.Abstractions;
using Helios.Shared.Domain.Primitives;
using MediatR;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.DeskBookings;

/// <summary>
/// Nachprüfung W5, Paket WH: Die zehn Routen der Handbuchung über den echten Ablauf von MediatR
/// (<c>AddSharedApplication</c>: Prüfer vor dem Handler) und die echten Handler. Ohne das Recht der Maske «Lager»
/// (<c>warehouse.stock.view</c> bzw. <c>.edit</c>) und ohne das Recht der Handbuchung
/// (<c>warehouse.wms.deskbookings.view</c> bzw. <c>.edit</c>) antwortet jede Route mit 403; Verstösse gegen die
/// Grenzen mit 400. Die Abhängigkeiten der Handler sind Attrappen, die vor der Rechteprüfung nie gefragt werden;
/// alle Werte sind erfunden.
/// </summary>
public sealed class WmsDeskBookingsControllerTests : IDisposable
{
    private static readonly Guid ClientId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000a1");
    private static readonly Guid ItemId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000a2");
    private static readonly Guid LocationId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000a3");
    private static readonly Guid TaskId = Guid.Parse("7d7d0000-0000-4000-8000-0000000000a4");

    private static readonly Type[] Handlers =
    [
        typeof(BookWmsDeskHandler),
        typeof(ListWmsDeskClientsHandler),
        typeof(ListWmsDeskItemsHandler),
        typeof(GetWmsDeskItemHandler),
        typeof(ListWmsDeskSourcesHandler),
        typeof(ListWmsDeskTargetsHandler),
        typeof(ListWmsDeskSerialsHandler),
        typeof(CheckWmsDeskSerialsHandler),
        typeof(ListWmsDeskTasksHandler),
        typeof(ProposeWmsDeskLinesHandler),
        typeof(ListWmsDeskGroupsHandler),
    ];

    private readonly List<ServiceProvider> _providers = [];

    /// <summary>Lesende Routen: je ein gültiger Aufruf.</summary>
    public static TheoryData<string> ViewRoutes => new() { "clients", "items", "item", "sources", "targets", "serials", "check", "tasks", "lines", "groups" };

    public void Dispose()
    {
        foreach (var provider in _providers)
        {
            provider.Dispose();
        }
    }

    [Theory]
    [MemberData(nameof(ViewRoutes))]
    public async Task Lesende_Route_ohne_Recht_der_Maske_Lager_antwortet_403(string route)
    {
        var response = await CallAsync(route, WmsPermissions.DeskBookingsView);

        ShouldBeForbidden(response, WarehousePermissions.StockView);
    }

    [Theory]
    [MemberData(nameof(ViewRoutes))]
    public async Task Lesende_Route_ohne_deskbookings_view_antwortet_403(string route)
    {
        var response = await CallAsync(route, WarehousePermissions.StockView, WmsPermissions.DeskBookingsEdit, WarehousePermissions.StockEdit);

        ShouldBeForbidden(response, WmsPermissions.DeskBookingsView);
    }

    [Fact]
    public async Task Buchen_ohne_Recht_der_Maske_Lager_antwortet_403()
    {
        var response = await CallAsync("book", WarehousePermissions.StockView, WmsPermissions.DeskBookingsView, WmsPermissions.DeskBookingsEdit);

        ShouldBeForbidden(response, WarehousePermissions.StockEdit);
    }

    [Fact]
    public async Task Buchen_ohne_deskbookings_edit_antwortet_403()
    {
        var response = await CallAsync("book", WarehousePermissions.StockView, WarehousePermissions.StockEdit, WmsPermissions.DeskBookingsView);

        ShouldBeForbidden(response, WmsPermissions.DeskBookingsEdit);
    }

    [Theory]
    [InlineData("items", 1, 0)]
    [InlineData("items", 1, 201)]
    [InlineData("items", 0, 50)]
    [InlineData("tasks", 1, 0)]
    [InlineData("tasks", 1, 201)]
    [InlineData("tasks", 0, 50)]
    public async Task Seite_0_und_Seitengroesse_0_oder_201_antworten_400(string route, int page, int pageSize)
    {
        var controller = Controller(AllRights());

        var response = route == "items"
            ? await controller.Items(ClientId, null, null, page, pageSize, CancellationToken.None)
            : await controller.Tasks(ClientId, WmsDirection.Issue, null, page, pageSize, CancellationToken.None);

        ShouldBeBadRequest(response);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(201)]
    public async Task Take_0_oder_201_der_Quellen_und_Ziele_antwortet_400(int take)
    {
        var controller = Controller(AllRights());

        ShouldBeBadRequest(await controller.Sources(ItemId, null, take, CancellationToken.None));
        ShouldBeBadRequest(await controller.Targets(null, take, CancellationToken.None));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2_001)]
    public async Task Vorpruefung_mit_0_oder_2001_Nummern_antwortet_400(int count)
    {
        var numbers = Enumerable.Range(1, count).Select(number => $"SN-{number}").ToList();

        var response = await Controller(AllRights()).CheckSerials(Check(numbers), CancellationToken.None);

        ShouldBeBadRequest(response);
    }

    [Fact]
    public async Task Vorpruefung_mit_einer_Nummer_von_201_Zeichen_antwortet_400()
    {
        var response = await Controller(AllRights()).CheckSerials(Check(["SN-1", new string('x', 201)]), CancellationToken.None);

        ShouldBeBadRequest(response);
    }

    [Fact]
    public async Task Buchung_mit_einer_Seriennummer_von_201_Zeichen_antwortet_400()
    {
        var response = await Controller(AllRights()).Book(Book(new string('x', 201)), CancellationToken.None);

        ShouldBeBadRequest(response);
    }

    // ---- Aufbau ------------------------------------------------------------------------------------

    private static string[] AllRights() =>
        [WarehousePermissions.StockView, WarehousePermissions.StockEdit, WmsPermissions.DeskBookingsView, WmsPermissions.DeskBookingsEdit];

    private Task<IActionResult> CallAsync(string route, params string[] permissions)
    {
        var controller = Controller(permissions);
        var ct = CancellationToken.None;
        return route switch
        {
            "book" => controller.Book(Book("SN-1"), ct),
            "clients" => controller.Clients(ct),
            "items" => controller.Items(ClientId, null, null, 1, 50, ct),
            "item" => controller.Item(ItemId, ct),
            "sources" => controller.Sources(ItemId, null, 200, ct),
            "targets" => controller.Targets(null, 100, ct),
            "serials" => controller.Serials(ItemId, LocationId, ct),
            "check" => controller.CheckSerials(Check(["SN-1"]), ct),
            "tasks" => controller.Tasks(ClientId, WmsDirection.Issue, null, 1, 50, ct),
            "lines" => controller.TaskLines(TaskId, WmsDirection.Issue, ct),
            "groups" => controller.Groups(ClientId, ct),
            _ => throw new ArgumentOutOfRangeException(nameof(route), route, "Unbekannte Route."),
        };
    }

    private static BookWmsDeskRequest Book(string serial) =>
        new(Guid.NewGuid(), ClientId, BookingMode.Store, null, false, [new WmsDeskLineInput(1, ItemId, 1m, [serial], null, LocationId, "Eingang")]);

    private static CheckWmsDeskSerialsRequest Check(IReadOnlyList<string> numbers) =>
        new(ClientId, ItemId, BookingMode.Store, null, false, true, numbers);

    private WmsDeskBookingsController Controller(params string[] permissions)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSharedApplication(typeof(BookWmsDesk).Assembly);
        var user = Substitute.For<ICurrentUser>();
        user.IsAuthenticated.Returns(true);
        user.Id.Returns(new UserId(Guid.Parse("7d7d0000-0000-4000-8000-0000000000d1")));
        user.HasPermission(Arg.Any<string>()).Returns(call => permissions.Contains(call.Arg<string>()));
        services.AddSingleton(user);
        foreach (var dependency in Handlers
            .SelectMany(handler => handler.GetConstructors().Single().GetParameters())
            .Select(parameter => parameter.ParameterType)
            .Where(type => type.IsInterface && !type.IsGenericType && type != typeof(ICurrentUser))
            .Distinct())
        {
            services.TryAddSingleton(dependency, _ => Substitute.For([dependency], []));
        }

        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return new WmsDeskBookingsController(provider.GetRequiredService<ISender>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = provider } },
        };
    }

    private static void ShouldBeForbidden(IActionResult response, string missing)
    {
        var problem = response.Should().BeOfType<ObjectResult>().Subject;
        problem.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        problem.Value.Should().BeOfType<ProblemDetails>().Which.Detail.Should().Be($"Die Berechtigung '{missing}' fehlt.");
    }

    private static void ShouldBeBadRequest(IActionResult response)
    {
        var problem = response.Should().BeOfType<ObjectResult>().Subject;
        problem.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }
}
