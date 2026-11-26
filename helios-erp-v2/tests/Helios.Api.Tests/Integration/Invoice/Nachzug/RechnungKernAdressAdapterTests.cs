using FluentAssertions;
using Helios.Modules.Address.Application.Addresses;
using Helios.Modules.Invoice.Application.Common.Ports;

namespace Helios.Api.Tests.Integration.Invoice.Nachzug;

/// <summary>
/// Nachzug N1, Punkt 3 (zahlteil/B4): Der Adapter des Adressbuchs der Rechnung reicht Strasse und
/// Hausnummer getrennt durch, wie die Adresse sie führt; «Strasse Hausnummer» bleibt für den Adressblock.
/// Alle Namen und Angaben sind erfunden.
/// </summary>
public sealed class RechnungKernAdressAdapterTests : IDisposable
{
    private readonly InvoiceAdapterTestServices _services = new();

    public void Dispose() => _services.Dispose();

    private static AddressOptionDto Option(Guid id, string street, string houseNumber) =>
        new(id, null, 9002, null, "", "Muster", "Lea", "Muster Lea", "", "", $"{street} {houseNumber}".Trim(), "", "1000", "Lausanne",
            null, "fr", "", "", "", IsBusiness: false, IsActive: true, IsDeleted: false, [])
        {
            Street = street,
            HouseNumber = houseNumber,
        };

    [Fact]
    public async Task Strasse_und_Hausnummer_kommen_getrennt_in_einem_Aufruf()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        _services.Answer<ListAddressOptionsByIds, IReadOnlyList<AddressOptionDto>>(query =>
            query.Ids.Select(id => id == first ? Option(id, "Rue du Lac", "3 bis") : Option(id, " Beispielweg ", " 12a ")).ToList());
        var book = _services.Get<IInvoiceAddressBook>();

        var addresses = await book.GetManyAsync([first, second], CancellationToken.None);

        addresses.Should().HaveCount(2);
        addresses[0].Street.Should().Be("Rue du Lac");
        addresses[0].HouseNumber.Should().Be("3 bis");
        addresses[0].StreetAndNumber.Should().Be("Rue du Lac 3 bis");
        addresses[0].BlockLines.Should().Contain("Rue du Lac 3 bis");
        addresses[1].Street.Should().Be("Beispielweg");
        addresses[1].HouseNumber.Should().Be("12a");
        _services.SentCount.Should().Be(1, "ohne Land und Kontakte nur die Adressen");
    }
}
