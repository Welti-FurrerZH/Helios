using FluentAssertions;
using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Address.Domain.Addresses;
using Helios.Shared.Application.Errors;

namespace Helios.Modules.Address.Tests.Addresses;

/// <summary>Adressen gebündelt nach Ids für die Listen anderer Masken (Vertrag 5, V-05).</summary>
public sealed class AddressOptionsByIdsTests
{
    private readonly InMemoryAddressEntryRepository _repository = new();

    private ListAddressOptionsByIdsHandler Handler(AddressTestUser? user = null) =>
        new(_repository, user ?? AddressTestUser.With());

    [Fact]
    public async Task Verlangt_eine_Anmeldung_aber_kein_Recht_auf_die_Maske()
    {
        var address = _repository.Seed(1, "Muster AG");

        var anonymous = await Handler(AddressTestUser.Anonymous()).Handle(new ListAddressOptionsByIds([address.Id.Value]), default);
        var signedIn = await Handler(AddressTestUser.With()).Handle(new ListAddressOptionsByIds([address.Id.Value]), default);

        anonymous.Errors.Should().ContainSingle().Which.Should().BeOfType<UnauthorizedError>();
        signedIn.IsSuccess.Should().BeTrue();
        signedIn.Value.Should().ContainSingle().Which.DisplayName.Should().Be("Muster AG");
        _repository.ByIdsCalls.Should().Be(1, "ohne Anmeldung wird nichts gelesen");
    }

    [Fact]
    public async Task Leere_Liste_ergibt_eine_leere_Antwort_ohne_Datenbankzugriff()
    {
        _repository.Seed(1, "Muster AG");

        var result = await Handler().Handle(new ListAddressOptionsByIds([]), default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEmpty();
        _repository.ByIdsCalls.Should().Be(0);
    }

    [Fact]
    public async Task Liefert_jede_Adresse_einmal_in_der_Reihenfolge_der_Anfrage_mit_einem_Zugriff()
    {
        var first = _repository.Seed(1, "Erste");
        var second = _repository.Seed(2, "Zweite");
        var third = _repository.Seed(3, "Dritte");

        var result = await Handler().Handle(
            new ListAddressOptionsByIds([third.Id.Value, first.Id.Value, third.Id.Value, second.Id.Value]),
            default);

        result.Value.Select(option => option.Number).Should().Equal(3, 1, 2);
        _repository.ByIdsCalls.Should().Be(1);
        _repository.LastIds.Should().BeEquivalentTo(new[] { third.Id, first.Id, second.Id });
    }

    [Fact]
    public async Task Unbekannte_und_leere_Ids_fehlen_ohne_Fehler()
    {
        var known = _repository.Seed(1, "Muster AG");

        var result = await Handler().Handle(
            new ListAddressOptionsByIds([Guid.Empty, Guid.NewGuid(), known.Id.Value]),
            default);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().ContainSingle().Which.Id.Should().Be(known.Id.Value);
    }

    [Fact]
    public async Task Liefert_auch_inaktive_und_geloeschte_Adressen_ohne_Kontaktpersonen()
    {
        var inactive = _repository.Seed(1, "Inaktiv", configure: builder => builder.IsActive = false);
        var deleted = _repository.Seed(2, "Muster", "Anna", "Bern");
        deleted.AddContact(AddressContactId.New(), new AddressContactData { Name = "Eins", IsActive = true }, legacyId: 9);
        _repository.Remove(deleted);

        var result = await Handler().Handle(
            new ListAddressOptionsByIds([deleted.Id.Value, inactive.Id.Value]),
            default);

        result.Value.Select(option => (option.DisplayName, option.City, option.IsActive, option.IsDeleted)).Should().Equal(
            ("Muster Anna", "Bern", true, true),
            ("Inaktiv", string.Empty, false, false));
        result.Value.Should().AllSatisfy(option => option.Contacts.Should().BeEmpty());
    }

    [Fact]
    public async Task Mehr_als_die_Obergrenze_wird_abgelehnt_ohne_Datenbankzugriff()
    {
        var address = _repository.Seed(1, "Muster AG");
        var tooMany = Enumerable.Range(0, ListAddressOptionsByIds.MaxIds).Select(_ => Guid.NewGuid()).Append(address.Id.Value).ToList();
        var exactlyMax = tooMany.Skip(1).ToList();

        var rejected = await Handler().Handle(new ListAddressOptionsByIds(tooMany), default);
        var accepted = await Handler().Handle(new ListAddressOptionsByIds(exactlyMax), default);

        ListAddressOptionsByIds.MaxIds.Should().Be(200);
        rejected.Errors.Should().ContainSingle().Which.Should().BeOfType<ValidationError>()
            .Which.PropertyName.Should().Be(nameof(ListAddressOptionsByIds.Ids));
        accepted.IsSuccess.Should().BeTrue();
        accepted.Value.Should().ContainSingle().Which.Id.Should().Be(address.Id.Value);
        _repository.ByIdsCalls.Should().Be(1, "nur die zulässige Anfrage liest");
    }
}
