using Helios.Modules.Warehouse.Application.Rental.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Modules.Warehouse.Infrastructure.Rental.Jobs;

/// <summary>
/// Registrierung der Nachtläufe des Mietkontos (Paket MA, Entwurf «Mietkonto» 8.5): Zwischenstand und
/// Hintergrunddienst. Die Befehle findet MediatR in der Anwendungsschicht; <c>RentalSettings</c> registriert
/// <c>AddRentalPersistence()</c>, der Host ersetzt sie mit den gelesenen Werten; <c>IBackgroundRunner</c> kommt
/// vom Host.
/// </summary>
public static class RentalJobsRegistration
{
    public static IServiceCollection AddRentalJobs(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<IRentJobCheckpoint, RentJobCheckpoint>();
        services.AddHostedService<RentalJobsWorker>();
        return services;
    }
}
