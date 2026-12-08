using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Invoices;
using Helios.Modules.Warehouse.Application.CustomerStorage.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Warehouse.CustomerStorage;

/// <summary>
/// Adapter Kundenlager → Rechnung (<c>Integration/Warehouse/CustomerStorage/CustomerStorageInvoiceLookupAdapter.cs</c>;
/// P-W4, Suchfeld «Re.-Nr.»). Alle Werte frei erfunden.
/// </summary>
public sealed class CustomerStorageInvoiceLookupAdapterTests : IDisposable
{
    private static readonly Guid Dossier1 = Guid.Parse("7f410000-0000-4000-8000-0000000000d1");
    private static readonly Guid Dossier2 = Guid.Parse("7f410000-0000-4000-8000-0000000000d2");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly CustomerStorageAdapterTestServices _services;

    public CustomerStorageInvoiceLookupAdapterTests()
    {
        _services = CustomerStorageAdapterTestServices.Create(_sender);
    }

    private ICustomerStorageInvoiceLookup Lookup => _services.Get<ICustomerStorageInvoiceLookup>();

    public void Dispose() => _services.Dispose();

    [Fact]
    public void Der_Adapter_meldet_verfuegbar()
    {
        Lookup.IsAvailable.Should().BeTrue();
        Lookup.GetType().Name.Should().Be("CustomerStorageInvoiceLookupAdapter");
    }

    [Fact]
    public async Task Bereich_und_Grenze_gehen_unveraendert_an_die_Rechnung()
    {
        _sender.Send(new FindDossierIdsByInvoiceNumber(250_100, 250_199, 200), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<Guid>>([Dossier1, Dossier2, Dossier1, Guid.Empty])));

        var found = await Lookup.FindDossierIdsByInvoiceNumberAsync(250_100, 250_199, 200, CancellationToken.None);

        found.IsSuccess.Should().BeTrue();
        found.Value.Should().Equal(Dossier1, Dossier2);
        _sender.ReceivedCalls().Should().ContainSingle();
    }

    [Fact]
    public async Task Fehler_der_Rechnung_kommen_unveraendert_zurueck()
    {
        var error = new ValidationError(nameof(FindDossierIdsByInvoiceNumber.Limit), "Die Grenze liegt zwischen 1 und 10'000.");
        _sender.Send(Arg.Any<FindDossierIdsByInvoiceNumber>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<Guid>>(error)));

        var found = await Lookup.FindDossierIdsByInvoiceNumberAsync(1, 2, 0, CancellationToken.None);

        found.IsFailed.Should().BeTrue();
        found.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }
}
