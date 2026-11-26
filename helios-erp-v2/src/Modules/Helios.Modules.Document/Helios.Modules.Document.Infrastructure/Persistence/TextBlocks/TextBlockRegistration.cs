using Helios.Modules.Document.Domain.TextBlocks;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Document.Infrastructure.Persistence.TextBlocks;

public static class TextBlockRegistration
{
    /// <summary>
    /// Registriert den Datenzugriff der Maske «Textblock». Wird von
    /// <c>AddDocumentInfrastructure</c> aufgerufen.
    /// </summary>
    public static IServiceCollection AddTextBlockPersistence(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<ITextBlockGroupRepository, TextBlockGroupRepository>();
        return services;
    }
}
