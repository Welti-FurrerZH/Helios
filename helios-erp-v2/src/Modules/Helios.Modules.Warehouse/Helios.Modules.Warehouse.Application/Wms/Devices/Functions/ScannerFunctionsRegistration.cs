using Helios.Modules.Warehouse.Application.Wms.Devices.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Application.Wms.Devices.Functions;

/// <summary>
/// Registrierung der freien Funktionen am Scanner (Paket S4; Entwurf «Scanner-App» 8.3, 8.8): die Regeln
/// «Hinzufügen», «Einlagern», «Entsorgen», «Umlagern Ausgang» und «Umlagern Eingang». Befehle und Abfragen
/// (Auswahllisten, Artikelwahl, Lagerinformation) findet MediatR. Mehrfacher Aufruf ändert nichts.
/// </summary>
public static class ScannerFunctionsRegistration
{
    public static IServiceCollection AddWmsScannerFunctions(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanFunctionPolicy, AddSerialsPolicy>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanFunctionPolicy, StoreInPolicy>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanFunctionPolicy, DisposePolicy>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanFunctionPolicy, TransferOutPolicy>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IScanFunctionPolicy, TransferInPolicy>());
        return services;
    }
}
