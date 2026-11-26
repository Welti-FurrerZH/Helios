using FluentAssertions;
using Helios.Modules.Customer.Application.Customers;
using Helios.Modules.Customer.Domain.Customers;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Customer.Tests.Customers;

/// <summary>Kunden gebündelt nach Ids für die Listen anderer Masken (Vertrag 5, V-05).</summary>
public sealed class CustomerOptionsByIdsTests
{
    private static readonly DateTimeOffset DeletedAt = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    private readonly InMemoryCustomerEntryRepository _repository = new();

    private ListCustomerOptionsByIdsHandler Handler(CustomerTestUser? user = null) =>
        new(_repository, user ?? CustomerTestUser.SignedInOnly());

    private async Task<CustomerEntry> SeedAsync(string name, int number, CustomerData? data = null)
    {
        var customer = CustomerEntry.Create(CustomerEntryId.New(), number, data ?? new CustomerData());
        customer.AssignAddress(Guid.NewGuid(), name, 800 + number);
        await _repository.AddAsync(customer);
        return customer;
    }

    [Fact]
    public async Task Verlangt_eine_Anmeldung_aber_kein_Recht_auf_die_Maske()
    {
        var customer = await SeedAsync("Muster AG", 1);

        var anonymous = await Handler(CustomerTestUser.Anonymous()).Handle(new ListCustomerOptionsByIds([customer.Id.Value]), default);
        var signedIn = await Handler(CustomerTestUser.SignedInOnly()).Handle(new ListCustomerOptionsByIds([customer.Id.Value]), default);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        signedIn.IsSuccess.Should().BeTrue();
        signedIn.Value.Should().ContainSingle().Which.Name.Should().Be("Muster AG");
        _repository.ByIdsCalls.Should().Be(1, "ohne Anmeldung wird nichts gelesen");
    }

    [Fact]
    public async Task Leere_Liste_ergibt_eine_leere_Antwort_ohne_Datenbankzugriff()
    {
        await SeedAsync("Muster AG", 1);

        var result = await Handler().Handle(new ListCustomerOptionsByIds([]), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
        _repository.ByIdsCalls.Should().Be(0);
    }

    [Fact]
    public async Task Liefert_jeden_Kunden_einmal_in_der_Reihenfolge_der_Anfrage_mit_einem_Zugriff()
    {
        var first = await SeedAsync("Erste AG", 1);
        var second = await SeedAsync("Zweite AG", 2);
        var third = await SeedAsync("Dritte AG", 3);

        var result = await Handler().Handle(
            new ListCustomerOptionsByIds([second.Id.Value, first.Id.Value, second.Id.Value, third.Id.Value, first.Id.Value]),
            default);

        result.Value.Select(option => option.Number).Should().Equal(2, 1, 3);
        _repository.ByIdsCalls.Should().Be(1);
        _repository.LastIds.Should().BeEquivalentTo(new[] { second.Id, first.Id, third.Id });
    }

    [Fact]
    public async Task Unbekannte_und_leere_Ids_fehlen_ohne_Fehler()
    {
        var known = await SeedAsync("Muster AG", 1);

        var result = await Handler().Handle(
            new ListCustomerOptionsByIds([Guid.NewGuid(), known.Id.Value, Guid.Empty]),
            default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle().Which.Id.Should().Be(known.Id.Value);
    }

    [Fact]
    public async Task Liefert_auch_inaktive_gesperrte_und_geloeschte_Kunden_mit_ihren_Kennzeichen()
    {
        var inactive = await SeedAsync("Inaktiv AG", 1, new CustomerData { IsActive = false });
        var blocked = await SeedAsync("Gesperrt AG", 2, new CustomerData { IsBlocked = true });
        var deleted = await SeedAsync("Geloescht AG", 3, new CustomerData { PaymentTermNumber = 30 });
        deleted.MarkDeleted(DeletedAt, "anna");
        _repository.Remove(deleted);

        var result = await Handler().Handle(
            new ListCustomerOptionsByIds([inactive.Id.Value, blocked.Id.Value, deleted.Id.Value]),
            default);

        result.Value.Select(option => (option.Name, option.IsActive, option.IsBlocked, option.IsDeleted)).Should().Equal(
            ("Inaktiv AG", false, false, false),
            ("Gesperrt AG", true, true, false),
            ("Geloescht AG", true, false, true));
        result.Value[2].PaymentTermNumber.Should().Be(30);
        result.Value[2].AddressNumber.Should().Be(803);
    }

    [Fact]
    public async Task Mehr_als_die_Obergrenze_wird_abgelehnt_ohne_Datenbankzugriff()
    {
        var customer = await SeedAsync("Muster AG", 1);
        var tooMany = Enumerable.Range(0, ListCustomerOptionsByIds.MaxIds).Select(_ => Guid.NewGuid()).Append(customer.Id.Value).ToList();
        var exactlyMax = tooMany.Skip(1).ToList();

        var rejected = await Handler().Handle(new ListCustomerOptionsByIds(tooMany), default);
        var accepted = await Handler().Handle(new ListCustomerOptionsByIds(exactlyMax), default);

        ListCustomerOptionsByIds.MaxIds.Should().Be(200);
        rejected.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be(nameof(ListCustomerOptionsByIds.Ids));
        accepted.IsSuccess.Should().BeTrue();
        accepted.Value.Should().ContainSingle().Which.Id.Should().Be(customer.Id.Value);
        _repository.ByIdsCalls.Should().Be(1, "nur die zulässige Anfrage liest");
    }
}
