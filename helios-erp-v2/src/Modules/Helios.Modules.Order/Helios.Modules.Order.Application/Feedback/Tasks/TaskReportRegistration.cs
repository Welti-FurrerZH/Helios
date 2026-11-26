using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Order.Application.Feedback.Tasks;

/// <summary>
/// Registrierung des Pakets «Arbeitszeiten» der Rückmeldung (Entwurf Rückmeldung 8.1, Paket R3): der
/// Speicherdienst <see cref="ITaskReportWriter"/>, den der Befehl der Maske und später die
/// Schnittstelle zum Tablet (Entwurf 6.4) benutzen. Handler und Validatoren trägt
/// <c>AddSharedApplication</c> aus der Assembly ein. Aufruf: eine Zeile in
/// <c>AddOrderInfrastructure</c> bei der Zusammenführung (<c>services.AddOrderTaskReports();</c>).
/// </summary>
/// <remarks>
/// Der Dienst braucht die Repositories des Fundaments (<c>AddOrderFeedbackFoundation</c>, Paket R1)
/// und den Port <c>IOrderResourceDirectory</c> (<c>AddOrderAssignments</c>).
/// </remarks>
public static class TaskReportRegistration
{
    public static IServiceCollection AddOrderTaskReports(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddScoped<ITaskReportWriter, TaskReportWriter>();
        return services;
    }
}
