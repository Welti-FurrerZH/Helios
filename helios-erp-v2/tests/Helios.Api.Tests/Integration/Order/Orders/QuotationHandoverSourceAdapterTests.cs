using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Api.Integration.Order.Orders;
using Helios.Modules.Order.Application.Common.Ports;
using Helios.Modules.Quotation.Application.OfferHandover;
using Helios.Shared.Application.Business;
using Helios.Shared.Application.Errors;
using Helios.Shared.Domain.Exceptions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Helios.Api.Tests.Integration.Order.Orders;

/// <summary>
/// Adapter von Port P-1 (<c>QuotationHandoverSourceAdapter</c>, Paket V3-A): Attrappe für
/// <see cref="ISender"/>, Adapter über seinen Port aus dem Container (Muster
/// <c>UserNameLookupAdapterTests</c>). Die Zuordnung selbst prüft <see cref="QuotationHandoverMappingTests"/>.
/// </summary>
/// <remarks>
/// Bis die Zeile der Registrierung bei der Zusammenführung in <c>AddHeliosIntegration</c> steht,
/// trägt der Test den Adapter selbst ein (<c>TryAdd</c>); danach tut das nichts mehr, und der Test
/// prüft auch die Registrierung.
/// </remarks>
public sealed class QuotationHandoverSourceAdapterTests : IDisposable
{
    private static readonly Guid Offer = Guid.Parse("5a7c0000-0000-4000-8000-000000000001");
    private static readonly Guid NewOrder = Guid.Parse("5a7c0000-0000-4000-8000-000000000002");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public QuotationHandoverSourceAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        var adapterType = typeof(IntegrationRegistration).Assembly.GetType("Helios.Api.Integration.Order.Orders.QuotationHandoverSourceAdapter", throwOnError: true)!;
        services.TryAdd(ServiceDescriptor.Scoped(typeof(IQuotationHandoverSource), adapterType));
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private IQuotationHandoverSource Source => _scope.ServiceProvider.GetRequiredService<IQuotationHandoverSource>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private void SnapshotIs(Result<OfferSnapshotDto> result) =>
        _sender.Send(Arg.Any<GetOfferSnapshot>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(result));

    private void MarkReturns(Task<Result> result) =>
        _sender.Send(Arg.Any<MarkOfferOrdered>(), Arg.Any<CancellationToken>()).Returns(result);

    private void ReleaseReturns(Task<Result> result) =>
        _sender.Send(Arg.Any<ReleaseOfferOrder>(), Arg.Any<CancellationToken>()).Returns(result);

    [Fact]
    public void Der_Adapter_ist_eingetragen_und_meldet_verfuegbar()
    {
        Source.IsAvailable.Should().BeTrue();
        Source.GetType().Name.Should().Be("QuotationHandoverSourceAdapter");
    }

    // ---- Lesen -----------------------------------------------------------------------------------

    [Fact]
    public async Task Get_liest_den_Snapshot_einmal_und_ordnet_ihn_nach_2_7_zu()
    {
        SnapshotIs(Result.Ok(Snapshot()));

        var result = await Source.GetAsync(Offer, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().BeEquivalentTo(QuotationHandoverMapping.FromSnapshot(Snapshot()));
        result.Value.QuotationId.Should().Be(Offer);
        result.Value.QuotationNumber.Should().Be("26-0815");
        result.Value.Version.Should().Be(2);
        result.Value.Tasks.Should().ContainSingle().Which.Number.Should().Be(1);
        _sender.ReceivedCalls().Should().ContainSingle()
            .Which.GetArguments()[0].Should().Be(new GetOfferSnapshot(Offer));
    }

    [Fact]
    public async Task Get_reicht_nicht_gefunden_unveraendert_durch()
    {
        var error = new NotFoundError("Offer", Offer);
        SnapshotIs(Result.Fail<OfferSnapshotDto>(error));

        var result = await Source.GetAsync(Offer, CancellationToken.None);

        result.IsFailed.Should().BeTrue();
        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    [Fact]
    public async Task Get_reicht_ein_fehlendes_Leserecht_unveraendert_durch()
    {
        var error = new ForbiddenError();
        SnapshotIs(Result.Fail<OfferSnapshotDto>(error));

        var result = await Source.GetAsync(Offer, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    // ---- Meldungen -------------------------------------------------------------------------------

    [Fact]
    public async Task MarkOrdered_schickt_MarkOfferOrdered_mit_Offerte_und_Auftrag()
    {
        MarkReturns(Task.FromResult(Result.Ok()));

        var result = await Source.MarkOrderedAsync(Offer, NewOrder, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _sender.ReceivedCalls().Should().ContainSingle()
            .Which.GetArguments()[0].Should().Be(new MarkOfferOrdered(Offer, NewOrder));
    }

    [Fact]
    public async Task MarkOrdered_reicht_den_Fehler_der_Offerte_unveraendert_durch()
    {
        var error = new NotFoundError("Offer", Offer);
        MarkReturns(Task.FromResult(Result.Fail(error)));

        var result = await Source.MarkOrderedAsync(Offer, NewOrder, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    [Fact]
    public async Task MarkOrdered_macht_aus_einem_Versionskonflikt_einen_Konfliktfehler_statt_den_Auftrag_umzuwerfen()
    {
        MarkReturns(Task.FromException<Result>(new ConcurrencyConflictException("Offer", Offer)));

        var result = await Source.MarkOrderedAsync(Offer, NewOrder, CancellationToken.None);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>().Which;
        error.Code.Should().Be(ErrorCodes.Resource.Conflict);
        error.Metadata["command"].Should().Be(nameof(MarkOfferOrdered));
        error.Metadata["entityType"].Should().Be("Offer");
        error.Message.Should().Contain("Abgleich").And.NotContain(Offer.ToString());
    }

    [Fact]
    public async Task MarkOrdered_faengt_auch_einen_Konflikt_der_schon_beim_Aufruf_geworfen_wird()
    {
        _sender.Send(Arg.Any<MarkOfferOrdered>(), Arg.Any<CancellationToken>())
            .Throws(new ConcurrencyConflictException("OfferOrderLink", Guid.NewGuid()));

        var result = await Source.MarkOrderedAsync(Offer, NewOrder, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>();
    }

    [Fact]
    public async Task MarkOrdered_laesst_jede_andere_Ausnahme_weiter()
    {
        MarkReturns(Task.FromException<Result>(new InvalidOperationException("Datenbank weg")));

        var act = () => Source.MarkOrderedAsync(Offer, NewOrder, CancellationToken.None);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("Datenbank weg");
    }

    [Fact]
    public async Task MarkOrdered_laesst_einen_Abbruch_weiter()
    {
        MarkReturns(Task.FromException<Result>(new OperationCanceledException()));

        var act = () => Source.MarkOrderedAsync(Offer, NewOrder, CancellationToken.None);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ReleaseOrdered_schickt_ReleaseOfferOrder_mit_Offerte_und_Auftrag()
    {
        ReleaseReturns(Task.FromResult(Result.Ok()));

        var result = await Source.ReleaseOrderedAsync(Offer, NewOrder, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        _sender.ReceivedCalls().Should().ContainSingle()
            .Which.GetArguments()[0].Should().Be(new ReleaseOfferOrder(Offer, NewOrder));
    }

    [Fact]
    public async Task ReleaseOrdered_reicht_den_Fehler_der_Offerte_unveraendert_durch()
    {
        var error = new UnauthorizedError();
        ReleaseReturns(Task.FromResult(Result.Fail(error)));

        var result = await Source.ReleaseOrderedAsync(Offer, NewOrder, CancellationToken.None);

        result.Errors.Should().ContainSingle().Which.Should().BeSameAs(error);
    }

    [Fact]
    public async Task ReleaseOrdered_macht_aus_einem_Versionskonflikt_einen_Konfliktfehler()
    {
        ReleaseReturns(Task.FromException<Result>(new ConcurrencyConflictException("Offer", Offer)));

        var result = await Source.ReleaseOrderedAsync(Offer, NewOrder, CancellationToken.None);

        var error = result.Errors.Should().ContainSingle().Which.Should().BeOfType<ConflictError>().Which;
        error.Metadata["command"].Should().Be(nameof(ReleaseOfferOrder));
    }

    // ---- Ersatz-Umsetzung ------------------------------------------------------------------------

    [Fact]
    public async Task Die_Ersatz_Umsetzung_lehnt_das_Lesen_ab_und_laesst_die_Meldungen_ohne_Wirkung_gelingen()
    {
        var unavailable = new UnavailableQuotationHandoverSource();

        unavailable.IsAvailable.Should().BeFalse();
        var read = await unavailable.GetAsync(Offer, CancellationToken.None);
        var error = read.Errors.Should().ContainSingle().Which.Should().BeOfType<BusinessRuleError>().Which;
        error.Code.Should().Be(ErrorCodes.BusinessRule.ResourceUnavailable);
        error.Metadata[BusinessRuleError.RuleMetadataKey].Should().Be("integration.quotation_handover.unavailable");
        (await unavailable.MarkOrderedAsync(Offer, NewOrder, CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await unavailable.ReleaseOrderedAsync(Offer, NewOrder, CancellationToken.None)).IsSuccess.Should().BeTrue();
        _sender.ReceivedCalls().Should().BeEmpty();
    }

    /// <summary>Eine kleine, vollständige Offerte mit einer Etappe.</summary>
    private static OfferSnapshotDto Snapshot() => new()
    {
        OfferId = Offer,
        Number = "26-0815",
        EditionNumber = 2,
        Language = "de",
        OfferDate = new DateOnly(2026, 11, 2),
        StatusNumber = 1,
        DepartmentId = Guid.Parse("5a7c0000-0000-4000-8000-000000000010"),
        BranchId = null,
        Title = "Umzug",
        Reference = string.Empty,
        CustomerId = Guid.Parse("5a7c0000-0000-4000-8000-000000000011"),
        AddressId = null,
        ContactId = null,
        InvoiceAddressId = null,
        InvoiceContactId = null,
        BookingAgentAddressId = null,
        BookingAgentContactId = null,
        OriginAgentAddressId = null,
        OriginAgentContactId = null,
        DestinationAgentAddressId = null,
        DestinationAgentContactId = null,
        Responsibles = new BusinessResponsibles(null, null, null),
        FirstContactDate = null,
        IsSurveyRequired = false,
        SurveyDate = null,
        ContactPerson1 = string.Empty,
        ContactPerson2 = string.Empty,
        ContactPhone1 = string.Empty,
        ContactPhone2 = string.Empty,
        ContactMobile = string.Empty,
        ContactFax = string.Empty,
        ContactEmail = string.Empty,
        ReachableFrom = null,
        ReachableTo = null,
        ContactTypeNumber = 0,
        DeliveryTypeNumber = 0,
        PaymentTermNumber = 0,
        PriceListId = null,
        CurrencyId = null,
        ExchangeRate = 1m,
        IsFlatRate = false,
        FlatTotal = 0m,
        FlatTotalForeign = 0m,
        DiscountPercent = 0m,
        IntroText = string.Empty,
        OurServicesText = string.Empty,
        YourServicesText = string.Empty,
        SpecialText = string.Empty,
        RemarksText = string.Empty,
        ClosingText = string.Empty,
        FreightText = string.Empty,
        InternalNotes = string.Empty,
        VolumeText = string.Empty,
        ObjectText = string.Empty,
        CleaningCompanyAddressId = null,
        CleaningStatusNumber = 0,
        IsLegacySnapshot = false,
        Stages =
        [
            new OfferSnapshotStage(Guid.Parse("5a7c0000-0000-4000-8000-000000000101"), 1, "Etappe 1", string.Empty, false,
                new DateOnly(2026, 12, 1), null, null, null, string.Empty, [], []),
        ],
        Carriers = [],
    };
}
