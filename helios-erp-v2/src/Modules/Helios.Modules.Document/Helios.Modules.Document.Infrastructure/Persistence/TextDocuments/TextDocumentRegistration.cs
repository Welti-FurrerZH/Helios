using Helios.Modules.Document.Domain.TextDocuments;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Document.Infrastructure.Persistence.TextDocuments;

public static class TextDocumentRegistration
{
    /// <summary>
    /// Registriert den Datenzugriff der Maske «Dokumente». Wird von
    /// <c>AddDocumentInfrastructure</c> aufgerufen.
    /// </summary>
    public static IServiceCollection AddTextDocumentPersistence(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<ITextDocumentGroupRepository, TextDocumentGroupRepository>();
        return services;
    }
}
