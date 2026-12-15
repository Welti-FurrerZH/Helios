using FluentAssertions;
using Helios.Api.Tests.Integration.Business;
using Helios.Modules.Order.Application.Integration.Wms;
using Helios.Modules.Order.Infrastructure.Persistence.Wms;
using Helios.Modules.Project.Application.DossierIntegration;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Helios.Api.Tests.Integration.Warehouse.Wms.Orders;

/// <summary>
/// Paket WA: Mit der Zeile <c>services.AddOrderWms();</c> (gemeinsame Datei <c>O/Infrastructure/DependencyInjection.cs</c>,
/// trägt der Koordinator ein) baut der Container des Hosts jeden Handler der Angebote an das WMS in Auftrag und Dossier.
/// </summary>
public sealed class WmsOrderHostRegistrationTests
{
    [Fact]
    public void Mit_der_Zeile_baut_der_Container_jeden_Handler_der_WMS_Angebote_von_Auftrag_und_Dossier()
    {
        var services = HostServices.Create();
        services.AddOrderWms();
        using var provider = HostServices.Build(services);
        using var scope = provider.CreateScope();

        var handlers = new[] { typeof(CreateWarehouseOrder).Assembly, typeof(EnsureWarehouseMonthDossier).Assembly }
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false }
                && (type.Namespace == typeof(CreateWarehouseOrder).Namespace || type == typeof(EnsureWarehouseMonthDossierHandler)
                    || type == typeof(GetDefaultWarehouseOrderChecklistHandler)))
            .SelectMany(type => type.GetInterfaces()
                .Where(contract => contract.IsGenericType
                    && (contract.GetGenericTypeDefinition() == typeof(IRequestHandler<,>)
                        || contract.GetGenericTypeDefinition() == typeof(IRequestHandler<>)))
                .Select(contract => (Handler: type, Contract: contract)))
            .ToList();

        var failures = new List<string>();
        foreach (var (handler, contract) in handlers)
        {
            try
            {
                var instance = scope.ServiceProvider.GetService(contract);
                if (instance?.GetType() != handler)
                {
                    failures.Add($"{handler.Name}: {instance?.GetType().Name ?? "nicht eingetragen"}");
                }
            }
            catch (InvalidOperationException exception)
            {
                failures.Add($"{handler.Name}: {exception.Message}");
            }
        }

        handlers.Should().HaveCount(11, "neun Angebote des Auftrags, zwei des Dossiers");
        failures.Should().BeEmpty();
    }
}
