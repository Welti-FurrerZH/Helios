using FluentAssertions;
using FluentResults;
using Helios.Api.Integration.Warehouse;
using Helios.Modules.Project.Application.DossierIntegration;
using Helios.Modules.Warehouse.Application.Common.Ports;
using Helios.Shared.Application.Business;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Orders;

/// <summary>
/// Nachzug K3 (Paket WAK): Der Adapter von <see cref="IWarehouseNames"/> gibt das Abschlussdatum des Dossiers weiter; das
/// Portal zeigt damit 99 «erledigt» (<c>usp_WEBAPI_ORDE_GetOrder.sql:310-354</c>). Erfundene Werte.
/// </summary>
public sealed class WmsOrderDossierClosingAdapterTests : IDisposable
{
    private static readonly Guid Department = Guid.Parse("0a5e0000-0000-4000-8000-0000000000d7");

    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly ServiceProvider _provider;
    private readonly IServiceScope _scope;

    public WmsOrderDossierClosingAdapterTests()
    {
        var services = IntegrationTestServices.WithSender(_sender);
        services.AddHeliosWarehouseIntegration(IntegrationTestServices.Configuration());
        _provider = IntegrationTestServices.Build(services);
        _scope = _provider.CreateScope();
    }

    public void Dispose()
    {
        _scope.Dispose();
        _provider.Dispose();
    }

    private static DossierSummaryDto Summary(Guid id, DateOnly? closingDate) =>
        new(id, 2_261_104_005, "Lager Dezember", string.Empty, string.Empty, Department, null, null, new BusinessResponsibles(null, null, null),
            null, null, true, closingDate is null, closingDate, false, false);

    [Fact]
    public async Task Abschlussdatum_des_Dossiers_kommt_mit()
    {
        var closed = Guid.NewGuid();
        var open = Guid.NewGuid();
        var closing = new DateOnly(2026, 11, 30);
        _sender.Send(Arg.Any<GetDossierSummaries>(), Arg.Any<CancellationToken>())
            .Returns(Result.Ok<IReadOnlyList<DossierSummaryDto>>([Summary(closed, closing), Summary(open, null)]));

        var dossiers = await _scope.ServiceProvider.GetRequiredService<IWarehouseNames>().GetDossiersAsync([closed, open], CancellationToken.None);

        dossiers.Single(dossier => dossier.Id == closed).ClosingDate.Should().Be(closing);
        dossiers.Single(dossier => dossier.Id == open).ClosingDate.Should().BeNull();
    }
}
