using Helios.Modules.Order.Domain.Feedback;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Order.Infrastructure.Persistence.Feedback;

/// <summary>
/// Registrierung des Fundaments der Rückmeldung (Paket R1; Entwurf Rückmeldung 8.2): die beiden
/// Repositories und die Lesesicht. Aufgerufen aus <c>AddOrderInfrastructure</c> (eine Zeile bei der
/// Zusammenführung): <c>services.AddOrderFeedbackFoundation();</c>
/// </summary>
/// <remarks>
/// Die Konfigurationen der drei Tabellen findet der <see cref="OrderDbContext"/> von selbst. Die
/// Ports der Rückmeldung registrieren die Pakete, denen sie gehören (<c>AddOrderPositionReports</c>,
/// <c>AddOrderTaskReports</c>).
/// </remarks>
internal static class OrderFeedbackRegistration
{
    public static IServiceCollection AddOrderFeedbackFoundation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IOrderTaskReportRepository, OrderTaskReportRepository>();
        services.AddScoped<IOrderPositionReportRepository, OrderPositionReportRepository>();
        services.AddScoped<IOrderFeedbackReader, OrderFeedbackReader>();

        return services;
    }
}
