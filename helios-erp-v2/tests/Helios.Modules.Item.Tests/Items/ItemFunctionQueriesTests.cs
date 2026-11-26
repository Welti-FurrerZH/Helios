using FluentAssertions;
using Helios.Modules.Item.Application.Items;
using Helios.Modules.Item.Domain.Items;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Item.Tests.Items;

/// <summary>
/// <see cref="ListItemFunctionsByIds"/>: Funktion des Mitarbeiters und Fahrzeugtyp der Artikel,
/// gebündelt nach Ids, für den Bedarf der Disposition (Entwurf Disposition 6.3, R-08).
/// </summary>
public sealed class ItemFunctionQueriesTests
{
    private static readonly Guid Packer = Guid.Parse("f1000000-0000-4000-8000-000000000001");
    private static readonly Guid Truck = Guid.Parse("f1000000-0000-4000-8000-000000000004");

    private readonly InMemoryItemRepository _repository = new(new ItemTestGroups());

    private async Task<ItemDefinition> SeedAsync(string number, Guid? employeeFunction = null, Guid? vehicleFunction = null)
    {
        var item = ItemDefinition.Create(
            ItemId.New(),
            new ItemValues { Number = number, Name = "Dienstleistung " + number, EmployeeFunctionId = employeeFunction, VehicleFunctionId = vehicleFunction });
        await _repository.AddAsync(item);
        return item;
    }

    private ListItemFunctionsByIdsHandler Handler(ItemTestUser? user = null) => new(_repository, user ?? ItemTestUser.WithoutRights());

    [Fact]
    public async Task Liefert_Funktion_und_Fahrzeugtyp_in_der_Reihenfolge_der_Anfrage_jede_Id_einmal()
    {
        var crew = await SeedAsync("1000", employeeFunction: Packer);
        var transport = await SeedAsync("2000", employeeFunction: Packer, vehicleFunction: Truck);
        var material = await SeedAsync("3000");
        await SeedAsync("4000", vehicleFunction: Truck);

        var result = await Handler().Handle(
            new ListItemFunctionsByIds([transport.Id.Value, Guid.Empty, crew.Id.Value, Guid.NewGuid(), transport.Id.Value, material.Id.Value]),
            CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Equal(
            new ItemFunctionsDto(transport.Id.Value, Packer, Truck),
            new ItemFunctionsDto(crew.Id.Value, Packer, null),
            new ItemFunctionsDto(material.Id.Value, null, null));
    }

    [Fact]
    public async Task Verlangt_nur_eine_Anmeldung_nicht_das_Leserecht_der_Maske_Artikel()
    {
        var crew = await SeedAsync("1000", employeeFunction: Packer);

        var signedIn = await Handler(ItemTestUser.WithoutRights()).Handle(new ListItemFunctionsByIds([crew.Id.Value]), CancellationToken.None);
        var anonymous = await Handler(ItemTestUser.Anonymous()).Handle(new ListItemFunctionsByIds([crew.Id.Value]), CancellationToken.None);

        signedIn.Value.Should().ContainSingle();
        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
    }

    [Fact]
    public async Task Ohne_Ids_ist_die_Antwort_leer()
    {
        await SeedAsync("1000", employeeFunction: Packer);

        var empty = await Handler().Handle(new ListItemFunctionsByIds([]), CancellationToken.None);
        var missing = await Handler().Handle(new ListItemFunctionsByIds(null!), CancellationToken.None);

        empty.Value.Should().BeEmpty();
        missing.Value.Should().BeEmpty();
    }

    [Fact]
    public async Task Mehr_als_200_Ids_werden_abgelehnt()
    {
        var ids = Enumerable.Range(0, ListItemFunctionsByIds.MaxIds + 1).Select(_ => Guid.NewGuid()).ToList();

        var tooMany = await Handler().Handle(new ListItemFunctionsByIds(ids), CancellationToken.None);
        var atLimit = await Handler().Handle(new ListItemFunctionsByIds(ids.Take(ListItemFunctionsByIds.MaxIds).ToList()), CancellationToken.None);

        tooMany.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>();
        atLimit.IsSuccess.Should().BeTrue();
        atLimit.Value.Should().BeEmpty();
    }
}
