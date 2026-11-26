using FluentAssertions;
using Helios.Modules.Address.Application.Addresses;

namespace Helios.Modules.Address.Tests.Addresses;

/// <summary>
/// Nachzug N1 der Rechnung (zahlteil/B4): Die Adresse für andere Module nennt Strasse und Hausnummer auch
/// getrennt, damit der QR-Zahlteil die strukturierte Adresse ohne Abtrennen der Hausnummer bildet.
/// </summary>
public sealed class AddressOptionStreetTests
{
    private readonly InMemoryAddressEntryRepository _repository = new();

    [Fact]
    public async Task Strasse_und_Hausnummer_stehen_getrennt_und_zusammen_in_der_Auswahl()
    {
        var address = _repository.Seed(1, "Muster AG", configure: builder =>
        {
            builder.Street = "Rue du Lac";
            builder.HouseNumber = "3 bis";
        });
        var withoutNumber = _repository.Seed(2, "Beispiel GmbH", configure: builder => builder.Street = "Postfach");

        var result = await new ListAddressOptionsByIdsHandler(_repository, AddressTestUser.With())
            .Handle(new ListAddressOptionsByIds([address.Id.Value, withoutNumber.Id.Value]), default);

        result.IsSuccess.Should().BeTrue();
        var first = result.Value[0];
        first.Street.Should().Be("Rue du Lac");
        first.HouseNumber.Should().Be("3 bis");
        first.StreetAndNumber.Should().Be("Rue du Lac 3 bis");
        result.Value[1].Street.Should().Be("Postfach");
        result.Value[1].HouseNumber.Should().BeEmpty();
    }
}
