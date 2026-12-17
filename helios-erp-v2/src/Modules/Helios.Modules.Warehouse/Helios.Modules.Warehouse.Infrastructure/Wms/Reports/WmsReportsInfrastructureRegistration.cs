using Helios.Modules.Warehouse.Application.Wms.Reports;
using Helios.Modules.Warehouse.Infrastructure.Wms.Reports.Lists;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Reports;

/// <summary>
/// Registrierung der Listen (Paket OL; Entwurf «WMS-Masken» 8.4): Lesespeicher, Hilfen und die 16 Auswertungen
/// <see cref="IWmsReport"/>. Die Abfragen findet MediatR in der Anwendungsschicht; die Verträge von Teil 1
/// (<c>IWmsStockHistoryReader</c>, <c>IWmsTaskDirectory</c>, <c>IWmsPriceCalculator</c>, <c>IWmsLocationCodes</c>,
/// <c>IWmsClientDirectory</c>) registrieren deren Pakete. Die Einstellungen kommen aus der <see cref="IConfiguration"/>
/// des Hosts (Abschnitt <c>Helios:Warehouse:Wms:Desk:Reports</c>, <see cref="WmsReportSettingsReader"/>), beim Start
/// geprüft; ein vorher eingetragener Wert bleibt. Mehrfacher Aufruf ändert nichts. Die lange Frist des Excel-Exports
/// setzt <see cref="IWmsReportCommandTimeout"/> über den Kontext der Anfrage (Abgleich N K8).
/// </summary>
public static class WmsReportsInfrastructureRegistration
{
    /// <summary>Registriert die Listen des WMS.</summary>
    public static IServiceCollection AddWmsDeskReports(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddSingleton(provider => WmsReportSettingsReader.Read(provider.GetService<IConfiguration>()));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, WmsReportSettingsStartupCheck>());
        services.TryAddScoped<IWmsReportStore, WmsReportStore>();
        services.TryAddScoped<IWmsReportCommandTimeout, WmsReportCommandTimeout>();
        services.TryAddScoped<IWmsReportClients, WmsReportClients>();
        services.TryAddScoped<WmsReportLocations>();
        services.TryAddEnumerable(
        [
            ServiceDescriptor.Scoped<IWmsReport, L01BillingReport>(),
            ServiceDescriptor.Scoped<IWmsReport, L02PalletsDetailReport>(),
            ServiceDescriptor.Scoped<IWmsReport, L03PalletsTotalReport>(),
            ServiceDescriptor.Scoped<IWmsReport, L04PalletsByLocationReport>(),
            ServiceDescriptor.Scoped<IWmsReport, L05PalletsAtDateReport>(),
            ServiceDescriptor.Scoped<IWmsReport, L06ItemCountReport>(),
            ServiceDescriptor.Scoped<IWmsReport, L07ItemsIssuedReport>(),
            ServiceDescriptor.Scoped<IWmsReport, L08ItemsReceivedReport>(),
            ServiceDescriptor.Scoped<IWmsReport, L09ItemsDisposedReport>(),
            ServiceDescriptor.Scoped<IWmsReport, L10OpenRelocationsReport>(),
            ServiceDescriptor.Scoped<IWmsReport, L11TurnoverReport>(),
            ServiceDescriptor.Scoped<IWmsReport, L12SerialsIssuedReport>(),
            ServiceDescriptor.Scoped<IWmsReport, L13SerialStatusReport>(),
            ServiceDescriptor.Scoped<IWmsReport, L14SerialListReport>(),
            ServiceDescriptor.Scoped<IWmsReport, L15BinInformationReport>(),
            ServiceDescriptor.Scoped<IWmsReport, L16ReservedItemsReport>(),
        ]);
        return services;
    }
}
