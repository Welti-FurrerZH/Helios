using FluentAssertions;
using FluentResults;
using Helios.Api.Integration;
using Helios.Api.Integration.Warehouse.Wms.Tracking;
using Helios.Modules.SystemAdmin.Application.Types;
using Helios.Modules.Warehouse.Application.Wms.Tracking.Common.Ports;
using Helios.Shared.Application.Errors;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Tracking;

/// <summary>
/// Adapter des Ports der Stufentexte (Entwurf «WMS-Tracking» 6.1), wie im Muster <c>UserNameLookupAdapterTests</c>:
/// Attrappe für <see cref="ISender"/>, Adapter über seinen Port aus dem Container.
/// </summary>
/// <remarks>
/// Bis der Koordinator <c>AddWarehouseWmsTrackingIntegration</c> in <c>WmsIntegrationRegistration.cs</c> einträgt, ruft der
/// Test die Registrierung selbst auf (<c>Replace</c>; danach ändert das nichts mehr).
/// </remarks>
public sealed class WmsTrackingStageTextsAdapterTests : IDisposable
{
    private static readonly Guid ValueId = Guid.Parse("0f3c2a61-8d1e-4b7a-9c55-7a0000000201");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public WmsTrackingStageTextsAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosIntegration(IntegrationTestServices.Configuration());
        services.AddWarehouseWmsTrackingIntegration();
        services.AddWarehouseWmsTrackingIntegration();
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    private IWmsTrackingStageTexts Port => _scope.ServiceProvider.GetRequiredService<IWmsTrackingStageTexts>();

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private void ValuesAre(params TypeValueItem[] values) =>
        _sender.Send(Arg.Any<ListTypeValues>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Ok<IReadOnlyList<TypeValueItem>>(values)));

    private void QueryFails(IError error) =>
        _sender.Send(Arg.Any<ListTypeValues>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(Result.Fail<IReadOnlyList<TypeValueItem>>(error)));

    [Fact]
    public void Der_Adapter_meldet_verfuegbar()
    {
        Port.IsAvailable.Should().BeTrue();
        Port.GetType().Name.Should().Be("WmsTrackingStageTextsAdapter");
    }

    [Fact]
    public async Task Liest_alle_Werte_des_Typs_1675_nach_Nummer_auch_geloeschte()
    {
        ValuesAre(
            new TypeValueItem(ValueId, 31, "Chargé", "CH", IsDeleted: false),
            new TypeValueItem(ValueId, 35, "Monté", "MO", IsDeleted: true));

        var texts = await Port.ListAsync(" fr ", CancellationToken.None);

        texts.Should().Equal(new WmsTrackingStageText(31, "Chargé", false), new WmsTrackingStageText(35, "Monté", true));
        _sender.ReceivedCalls().Should().ContainSingle()
            .Which.GetArguments()[0].Should().Be(new ListTypeValues(1675, "fr", TypeValueOrder.Number, IncludeDeleted: true));
    }

    [Fact]
    public async Task Ohne_Sprache_fragt_er_ohne_Sprache_also_Deutsch()
    {
        ValuesAre();

        await Port.ListAsync("  ", CancellationToken.None);

        _sender.ReceivedCalls().Should().ContainSingle()
            .Which.GetArguments()[0].Should().Be(new ListTypeValues(1675, null, TypeValueOrder.Number, IncludeDeleted: true));
    }

    [Fact]
    public async Task Fehlt_der_Typ_ergibt_das_eine_leere_Liste()
    {
        QueryFails(new NotFoundError("Typ", 1675));

        var texts = await Port.ListAsync("de", CancellationToken.None);

        texts.Should().BeEmpty();
    }

    [Fact]
    public async Task Ohne_Anmeldung_ergibt_das_eine_leere_Liste()
    {
        QueryFails(new UnauthorizedError());

        var texts = await Port.ListAsync("de", CancellationToken.None);

        texts.Should().BeEmpty();
    }

    [Fact]
    public async Task Eine_abgelehnte_Abfrage_ergibt_eine_leere_Liste()
    {
        QueryFails(new ValidationError(nameof(ListTypeValues.Language), "Der Sprachcode ist zu lang."));

        var texts = await Port.ListAsync("de", CancellationToken.None);

        texts.Should().BeEmpty();
    }

    [Fact]
    public async Task Ein_zu_langer_Sprachcode_fragt_auf_Deutsch()
    {
        ValuesAre();

        await Port.ListAsync("de-CH-1996", CancellationToken.None);
        await Port.ListAsync(" fr-CH-x-welti ", CancellationToken.None);

        _sender.ReceivedCalls().Select(call => call.GetArguments()[0]).Should().Equal(
            new ListTypeValues(1675, "de-CH-1996", TypeValueOrder.Number, IncludeDeleted: true),
            new ListTypeValues(1675, null, TypeValueOrder.Number, IncludeDeleted: true));
    }

    [Fact]
    public async Task Andere_Fehler_sind_unerwartet()
    {
        QueryFails(new ConflictError("Erfundener Konflikt."));

        var read = () => Port.ListAsync("de", CancellationToken.None);

        await read.Should().ThrowAsync<InvalidOperationException>().WithMessage("*ListTypeValues*");
    }
}
