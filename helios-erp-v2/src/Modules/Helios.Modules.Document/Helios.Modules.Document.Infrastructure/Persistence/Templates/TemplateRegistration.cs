using Helios.Modules.Document.Domain.Templates;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Document.Infrastructure.Persistence.Templates;

public static class TemplateRegistration
{
    /// <summary>
    /// Registriert den Datenzugriff der Maske «Druckvorlage». Muss von
    /// <c>AddDocumentInfrastructure</c> aufgerufen werden.
    /// </summary>
    public static IServiceCollection AddTemplatePersistence(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<ITemplateRepository, TemplateRepository>();
        return services;
    }
}
