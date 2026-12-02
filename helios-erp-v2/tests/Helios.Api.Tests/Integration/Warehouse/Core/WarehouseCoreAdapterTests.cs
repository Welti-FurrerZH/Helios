using FluentAssertions;
using FluentResults;
using Helios.Api.Integration.Warehouse;
using Helios.Api.Integration.Warehouse.Core;
using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Document.Application.PrintLayouts;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.SystemAdmin.Application.Companies;
using Helios.Modules.SystemAdmin.Application.Departments;
using Helios.Modules.SystemAdmin.Application.Users;
using Helios.Modules.Warehouse.Application.Common;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Application.Printing;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.Extensions;

namespace Helios.Api.Tests.Integration.Warehouse.Core;

/// <summary>
/// Modulweite Adapter des Lagers im Host (Gesamtplan 3.1, Paket LK): Namen, Artikel, Drucklayout und
/// die Einstellungen. Die Adapter kommen über ihren Port aus dem Container, den
/// <see cref="WarehouseIntegrationRegistration.AddHeliosWarehouseIntegration"/> füllt.
/// </summary>
public sealed class WarehouseCoreAdapterTests : IDisposable
{
    private static readonly Guid Department = Guid.Parse("0a5e0000-0000-4000-8000-0000000000d1");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public WarehouseCoreAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosWarehouseIntegration(IntegrationTestServices.Configuration());
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private T Port<T>()
        where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    private void Answer<TQuery, TResponse>(Func<TQuery, TResponse> answer)
        where TQuery : IRequest<Result<TResponse>> =>
        _sender.Send<Result<TResponse>>(Arg.Any<TQuery>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(Result.Ok(answer(call.Arg<TQuery>()))));

    // Configure(): eine schon eingerichtete Antwort wird beim Ersetzen nicht ausgeführt.
    private void Fails<TQuery, TResponse>(IError error)
        where TQuery : IRequest<Result<TResponse>> =>
        _sender.Configure().Send<Result<TResponse>>(Arg.Any<TQuery>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<TResponse>(error)));

    private List<TRequest> Sent<TRequest>() =>
        [.. _sender.ReceivedCalls().Select(call => call.GetArguments()[0]).OfType<TRequest>()];

    private static List<Guid> Ids(int count) => [.. Enumerable.Range(0, count).Select(_ => Guid.NewGuid())];

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    [Fact]
    public void Die_Adapter_ersetzen_die_Ersatz_Umsetzungen()
    {
        Port<IWarehouseNames>().IsAvailable.Should().BeTrue();
        Port<IWarehouseItemCatalog>().IsAvailable.Should().BeTrue();
        Port<IWarehousePrintLayoutSource>().IsAvailable.Should().BeTrue();
        Port<WarehouseSettings>().Should().Be(WarehouseSettings.Default);
    }

    [Fact]
    public async Task Kunden_in_Abschnitten_zu_200_ohne_leere_und_doppelte_Ids()
    {
        var ids = Ids(401);
        var address = Guid.NewGuid();
        Answer<ListCustomerOptionsByIds, IReadOnlyList<CustomerOptionDto>>(query =>
            [.. query.Ids.Select(id => Customer(id, 4711, "Muster AG", address))]);

        var customers = await Port<IWarehouseNames>().GetCustomersAsync([.. ids, ids[0], Guid.Empty], CancellationToken.None);

        Sent<ListCustomerOptionsByIds>().Select(query => query.Ids.Count).Should().Equal(200, 200, 1);
        customers.Should().HaveCount(401);
        customers[0].Should().Be(new WarehouseCustomer(ids[0], 4711, "Muster AG", address, true, false));
    }

    [Fact]
    public async Task Adresse_als_Zeile_Name_Vorname_Strasse_PLZ_Ort()
    {
        var id = Guid.NewGuid();
        Answer<ListAddressOptionsByIds, IReadOnlyList<AddressOptionDto>>(_ =>
        [
            (AddressOptionDto)Sample(typeof(AddressOptionDto), new Dictionary<string, object?>
            {
                ["Id"] = id, ["Name"] = " Muster ", ["FirstName"] = "Anna", ["StreetAndNumber"] = "Bahnhofstrasse 1",
                ["Zip"] = "8001", ["City"] = "Zürich", ["Language"] = "fr",
            }),
        ]);

        var address = (await Port<IWarehouseNames>().GetAddressesAsync([id], CancellationToken.None)).Single();

        address.Should().Be(new WarehouseAddress(id, "Muster Anna Bahnhofstrasse 1 8001 Zürich", "fr"));
    }

    [Fact]
    public async Task Dossier_mit_Sachbearbeiter_und_Zustand()
    {
        var id = Guid.NewGuid();
        var responsible = Guid.NewGuid();
        Answer<GetDossierSummaries, IReadOnlyList<DossierSummaryDto>>(_ =>
        [
            (DossierSummaryDto)Sample(typeof(DossierSummaryDto), new Dictionary<string, object?>
            {
                ["Id"] = id, ["Number"] = 2261104003L, ["Name1"] = "Umzug Muster", ["DepartmentId"] = Department,
                ["Responsibles"] = new BusinessResponsibles(responsible, null, null), ["IsActive"] = true, ["IsOpen"] = true,
            }),
        ]);

        var dossier = (await Port<IWarehouseNames>().GetDossiersAsync([id], CancellationToken.None)).Single();

        dossier.Should().Be(new WarehouseDossier(id, 2261104003L, "Umzug Muster", Department, null, null, responsible, true, true, false, false));
    }

    [Fact]
    public async Task Bereich_des_Benutzers_unbekannte_und_Systembenutzer_ohne_Bereich()
    {
        var anna = Guid.NewGuid();
        Answer<GetUserOption, UserOptionDto>(query => new UserOptionDto(query.Id, "Anna Muster", "amuster", "AM", false, Department, null));
        var names = Port<IWarehouseNames>();

        (await names.GetUserDepartmentIdAsync(anna, CancellationToken.None)).Should().Be(Department);
        (await names.GetUserDepartmentIdAsync(Guid.Empty, CancellationToken.None)).Should().BeNull();
        Sent<GetUserOption>().Should().ContainSingle("ohne Benutzer wird nicht gefragt");

        Fails<GetUserOption, UserOptionDto>(new NotFoundError("Benutzer fehlt"));
        (await names.GetUserDepartmentIdAsync(anna, CancellationToken.None)).Should().BeNull();

        Fails<GetUserOption, UserOptionDto>(new ConflictError("kaputt"));
        var broken = () => names.GetUserDepartmentIdAsync(anna, CancellationToken.None);
        await broken.Should().ThrowAsync<InvalidOperationException>().WithMessage("*GetUserOption*");
    }

    [Fact]
    public async Task Benutzer_mit_Kuerzel_Bereich_und_Abacus_Nummer()
    {
        var ids = Ids(201);
        Answer<ListUserOptionsByIds, IReadOnlyList<UserOptionDto>>(query =>
            [.. query.Ids.Select(id => new UserOptionDto(id, "Anna Muster", "amuster", "AM", false, Department, null))]);
        Answer<ListUserInvoiceFlagsByIds, IReadOnlyList<UserInvoiceFlagsDto>>(query =>
            [.. query.Ids.Skip(1).Select(id => new UserInvoiceFlagsDto(id, Department, false, false, 17))]);

        var users = await Port<IWarehouseNames>().GetUsersAsync(ids, CancellationToken.None);

        Sent<ListUserOptionsByIds>().Select(query => query.Ids.Count).Should().Equal(200, 1);
        Sent<ListUserInvoiceFlagsByIds>().Select(query => query.Ids.Count).Should().Equal(200, 1);
        users.Should().HaveCount(201);
        users[0].Should().Be(new WarehouseUserName(ids[0], "Anna Muster", "AM", Department, null));
        users[1].AbacusNumber.Should().Be(17);
    }

    [Fact]
    public async Task Alle_Bereiche_auch_geloeschte_mit_allen_Sparten()
    {
        var branch = new DepartmentBranchOption(Guid.NewGuid(), 4, 2, "Privatumzug", IsDeleted: true);
        Answer<ListDepartmentOptions, IReadOnlyList<DepartmentOption>>(_ =>
            [new DepartmentOption(Department, 3, 1, "UM", "Umzug", false, true, [branch], [])]);

        var departments = await Port<IWarehouseNames>().GetDepartmentsAsync(CancellationToken.None);

        Sent<ListDepartmentOptions>().Single().IncludeDeleted.Should().BeTrue("alte Lagerhäuser verweisen auf gelöschte Bereiche");
        var department = departments.Single();
        (department.Id, department.LegacyId, department.Number, department.Name, department.IsDeleted).Should().Be((Department, 3, 1, "Umzug", true));
        department.Branches.Should().Equal(new WarehouseBranch(branch.Id, 4, 2, "Privatumzug"));
    }

    [Fact]
    public async Task Unerwartetes_Scheitern_einer_Abfrage_wird_nicht_verschwiegen()
    {
        Fails<ListCustomerOptionsByIds, IReadOnlyList<CustomerOptionDto>>(new ConflictError("kaputt"));

        var customers = () => Port<IWarehouseNames>().GetCustomersAsync(Ids(1), CancellationToken.None);

        await customers.Should().ThrowAsync<InvalidOperationException>().WithMessage("*ListCustomerOptionsByIds*");
        (await Port<IWarehouseNames>().GetCustomersAsync([], CancellationToken.None)).Should().BeEmpty();
        Sent<ListCustomerOptionsByIds>().Should().ContainSingle("ohne Ids keine Abfrage");
    }

    [Fact]
    public async Task Artikel_in_der_Sprache_gebuendelt_und_vollstaendig_zugeordnet()
    {
        var ids = Ids(201);
        var group = Guid.NewGuid();
        var category = Guid.NewGuid();
        Answer<ListItemOptionsByIds, IReadOnlyList<ItemOptionDto>>(query =>
        [
            .. query.Ids.Select(id => (ItemOptionDto)Sample(typeof(ItemOptionDto), new Dictionary<string, object?>
            {
                ["Id"] = id, ["Number"] = "3100", ["Name"] = "Umzugskarton", ["GroupId"] = group, ["GroupTypeNumber"] = 3,
                ["IsWarehouseRent"] = true, ["CategoryId"] = category, ["HasSerialNumbers"] = true, ["IsHelperItem"] = false,
                ["IsWarehouseBox"] = true, ["IsActive"] = true,
            })),
        ]);
        var catalog = Port<IWarehouseItemCatalog>();

        var items = await catalog.GetManyAsync(ids, " fr ", CancellationToken.None);
        await catalog.GetManyAsync([ids[0]], " ", CancellationToken.None);

        Sent<ListItemOptionsByIds>().Select(query => (query.Ids.Count, query.Language)).Should().Equal((200, "fr"), (1, "fr"), (1, null));
        items.Should().HaveCount(201);
        items[0].Should().Be(new WarehouseItem(ids[0], "3100", "Umzugskarton", 3, true, group, category, true, false, true, true));
    }

    [Fact]
    public async Task Drucklayout_des_Bereichs_wie_ApplyTo_des_Moduls_Dokumente()
    {
        var layoutId = Guid.NewGuid();
        var page = PrintPageSetup.A4Portrait with { MarginTopMm = 15 };
        var letterhead = new PrintLetterhead { SenderLine = "Muster AG", FooterRichText = "<p>Fuss</p>" };
        Answer<GetEffectivePrintLayout, EffectivePrintLayoutDto>(_ => new EffectivePrintLayoutDto(layoutId, "Briefkopf UM", PrintLayoutSources.Department, page, letterhead));
        var source = Port<IWarehousePrintLayoutSource>();

        var layout = (await source.GetAsync(Department, CancellationToken.None)).Value!;
        await source.GetAsync(Guid.Empty, CancellationToken.None);

        layout.Should().Be(new WarehousePrintLayout(layoutId, "Briefkopf UM", PrintLayoutSources.Department, page, letterhead));
        Sent<GetEffectivePrintLayout>().Should().Equal(new GetEffectivePrintLayout(null, Department), new GetEffectivePrintLayout(null, null));

        Fails<GetEffectivePrintLayout, EffectivePrintLayoutDto>(new ConflictError("kaputt"));
        (await source.GetAsync(Department, CancellationToken.None)).HasError<ConflictError>().Should().BeTrue();
    }

    [Fact]
    public void Einstellungen_werden_gelesen_und_geprueft()
    {
        var settings = WarehouseConfiguration.Read(IntegrationTestServices.Configuration(
            ("Helios:Warehouse:SyncEnabled", "false"),
            ("Helios:Warehouse:SyncIntervalMinutes", "5"),
            ("Helios:Warehouse:MaxListRangeDays", "731"),
            ("Helios:Warehouse:ItemStockNumberBelow", " 5000 ")));

        settings.Should().Be(WarehouseSettings.Default with { SyncEnabled = false, SyncIntervalMinutes = 5, MaxListRangeDays = 731, ItemStockNumberBelow = "5000" });
        WarehouseConfiguration.Read(IntegrationTestServices.Configuration()).Should().Be(WarehouseSettings.Default);

        foreach (var (key, value) in new[]
        {
            ("SyncIntervalMinutes", "0"),
            ("SyncIntervalMinutes", "1441"),
            ("MaxListRangeDays", "0"),
            ("MaxListRangeDays", "3661"),
            ("MaxListRows", "5001"),
        })
        {
            var read = () => WarehouseConfiguration.Read(IntegrationTestServices.Configuration(("Helios:Warehouse:" + key, value)));
            read.Should().Throw<InvalidOperationException>().WithMessage($"Helios:Warehouse:{key}*");
        }

        var services = IntegrationTestServices.WithSender(_sender);
        services.AddSingleton(WarehouseSettings.Default);
        services.AddHeliosWarehouseIntegration(IntegrationTestServices.Configuration(("Helios:Warehouse:SyncEnabled", "false")));
        using var provider = IntegrationTestServices.Build(services);
        provider.GetRequiredService<WarehouseSettings>().SyncEnabled.Should().BeFalse("der Host ersetzt die Vorgabe des Moduls");
        services.Count(descriptor => descriptor.ServiceType == typeof(WarehouseSettings)).Should().Be(1);
    }

    private static CustomerOptionDto Customer(Guid id, int number, string name, Guid? addressId) =>
        (CustomerOptionDto)Sample(typeof(CustomerOptionDto), new Dictionary<string, object?>
        {
            ["Id"] = id, ["Number"] = number, ["Name"] = name, ["AddressId"] = addressId, ["IsActive"] = true, ["IsDeleted"] = false,
        });

    /// <summary>
    /// Baut einen Datensatz eines fremden Moduls über seinen Hauptkonstruktor: die genannten Werte, für
    /// alles andere eine harmlose Vorgabe (Muster der Tests der Disposition).
    /// </summary>
    private static object Sample(Type type, Dictionary<string, object?> values)
    {
        var constructor = type.GetConstructors().OrderByDescending(candidate => candidate.GetParameters().Length).First();
        var arguments = constructor.GetParameters()
            .Select(parameter => values.TryGetValue(parameter.Name!, out var value) ? value : Default(parameter.ParameterType))
            .ToArray();
        return constructor.Invoke(arguments);
    }

    private static object? Default(Type type)
    {
        if (type == typeof(string))
        {
            return string.Empty;
        }

        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            return Array.CreateInstance(type.GetGenericArguments()[0], 0);
        }

        if (type.IsValueType)
        {
            return Activator.CreateInstance(type);
        }

        return type.GetConstructors().Any(candidate => candidate.GetParameters().Length == 0)
            ? Activator.CreateInstance(type)
            : null;
    }
}
