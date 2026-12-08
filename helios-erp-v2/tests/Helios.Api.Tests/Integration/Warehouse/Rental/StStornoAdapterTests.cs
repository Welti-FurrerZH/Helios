using FluentAssertions;
using FluentResults;
using Helios.Modules.Invoice.Application.Common.Ports;
using Helios.Modules.Warehouse.Application.Rental.Common;
using Helios.Shared.Application.Errors;
using MediatR;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Warehouse.Rental;

/// <summary>
/// Paket ST, Reg. C-092: Der Adapter der Rechnung zum Mietkonto (<c>Invoice/Rental/InvoiceRentSourceAdapter.cs</c>)
/// reicht die Freigabe einer Storno-Gutschrift Feld für Feld als <see cref="ReleaseRentInvoiced"/> weiter, mit der
/// stornierten Rechnung, je Periode ihrer Rechnung und dem Kennzeichen «übernommen verbucht» (Nachprüfung ST, offen 1
/// und 3), in einem Aufruf, gibt das Ergebnis Feld für Feld und Fehler unverändert zurück. Alle Werte sind erfunden.
/// </summary>
public sealed class StStornoAdapterTests : IDisposable
{
    private static readonly Guid Invoice = Guid.Parse("7f330000-0000-4000-8000-0000000000f2");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly RentalAdapterTestServices _services;

    public StStornoAdapterTests()
    {
        _services = RentalAdapterTestServices.Create(_sender);
    }

    private IInvoiceRentSource Source => _services.Get<IInvoiceRentSource>();

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task Freigabe_gleichnamig_Feld_fuer_Feld_mit_unveraenderten_Fehlern()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var older = Guid.NewGuid();
        ReleasedRentPeriod[] periods =
        [
            new(first, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), Invoice, false),
            new(second, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 15), older, true),
        ];
        _sender.Send(Arg.Any<ReleaseRentInvoiced>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Ok(new RentReleaseResultDto(2, 1))));

        var released = await Source.ReleaseCreditedAsync(Invoice, periods, CancellationToken.None);

        released.IsSuccess.Should().BeTrue();
        released.Value.Should().Be(new RentReleaseOutcome(2, 1), "das Ergebnis des Mietkontos kommt Feld für Feld zurück (Warnung an der Gutschrift)");
        _sender.ReceivedCalls().Single().GetArguments()[0].Should().BeEquivalentTo(
            new ReleaseRentInvoiced(
                Invoice,
                [
                    new RentReleasedPeriodInput(first, new DateOnly(2026, 10, 1), new DateOnly(2026, 10, 31), Invoice, false),
                    new RentReleasedPeriodInput(second, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 15), older, true),
                ]),
            options => options.WithStrictOrdering());

        var unauthorized = new UnauthorizedError();
        _sender.Send(Arg.Any<ReleaseRentInvoiced>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(Result.Fail<RentReleaseResultDto>(unauthorized)));

        (await Source.ReleaseCreditedAsync(Invoice, periods, CancellationToken.None)).Errors.Should().ContainSingle().Which.Should().BeSameAs(unauthorized);
    }

    [Fact]
    public async Task Freigabe_ohne_Perioden_verlangt_eine_Liste()
    {
        var act = () => Source.ReleaseCreditedAsync(Invoice, null!, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>();
        _sender.ReceivedCalls().Should().BeEmpty();
    }
}
