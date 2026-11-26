using Helios.Modules.Document.Domain.PrintLayouts;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Document.Infrastructure.Persistence.PrintLayouts;

public static class PrintLayoutRegistration
{
    /// <summary>
    /// Registriert den Datenzugriff der Maske «Drucklayout». Muss von
    /// <c>AddDocumentInfrastructure</c> aufgerufen werden.
    /// </summary>
    public static IServiceCollection AddPrintLayoutPersistence(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IPrintLayoutRepository, PrintLayoutRepository>();
        return services;
    }
}
