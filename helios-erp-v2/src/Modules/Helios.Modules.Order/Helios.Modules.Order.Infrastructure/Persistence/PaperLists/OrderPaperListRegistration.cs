using Helios.Modules.Order.Domain.PaperLists;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Order.Infrastructure.Persistence.PaperLists;

/// <summary>
/// Registrierung der Lesesicht und des Sammelzugriffs der Masken rund um den Materialschein (Paket
/// M2/PL; Entwurf Materialschein 8.3). Aufgerufen aus <c>AddOrderInfrastructure</c> (eine Zeile bei
/// der Zusammenführung): <c>services.AddOrderPaperListReader();</c>
/// </summary>
/// <remarks>
/// Keine eigene Tabelle und keine Migration: Die Listen lesen Aufträge, Etappen, Positionen und
/// Zuteilungen über die vorhandenen Indizes. Die Ports des Pakets trägt <c>AddOrderPaperLists</c> ein.
/// Öffentlich wie die übrigen Registrierungen des Moduls (der Host prüft die Zeile in seinen Tests);
/// mit <c>TryAdd…</c>, ein zweiter Aufruf trägt nichts doppelt ein.
/// </remarks>
public static class OrderPaperListRegistration
{
    public static IServiceCollection AddOrderPaperListReader(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IOrderPaperListReader, OrderPaperListReader>();
        services.TryAddScoped<IOrderPaperTaskStore, OrderPaperTaskStore>();

        return services;
    }
}
