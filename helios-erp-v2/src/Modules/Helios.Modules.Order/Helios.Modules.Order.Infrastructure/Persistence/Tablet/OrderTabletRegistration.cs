using Helios.Modules.Order.Application.Integration.Tablet;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Order.Infrastructure.Persistence.Tablet;

/// <summary>
/// Registrierung des Datenzugriffs der Angebote an die Schnittstelle zum Tablet (Welle 8, Paket X2).
/// Aufgerufen aus <c>AddOrderInfrastructure</c> (eine Zeile bei der Zusammenführung):
/// <c>services.AddOrderTablet();</c>
/// </summary>
/// <remarks>
/// Die Abfragen und Befehle selbst (<c>Integration/Tablet/</c>, <c>Feedback/Integration/</c>) findet
/// MediatR in der Anwendungsschicht von selbst. Neue Tabellen gibt es nicht; nötig ist der Teilindex
/// <c>ix_order_tasks_tablet_marked</c> (Zeile für <c>OrderTaskConfigurations</c> im Bericht).
/// </remarks>
public static class OrderTabletRegistration
{
    /// <summary>Name des Teilindex der markierten Etappen.</summary>
    public const string MarkedIndexName = "ix_order_tasks_tablet_marked";

    /// <summary>Bedingung des Teilindex der markierten Etappen.</summary>
    public const string MarkedIndexFilter = "transfer_status = 1 AND is_deleted = false";

    /// <summary>Trägt den Datenzugriff ein (<see cref="IOrderTabletStore"/>).</summary>
    public static IServiceCollection AddOrderTablet(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IOrderTabletStore, OrderTabletStore>();

        return services;
    }
}
