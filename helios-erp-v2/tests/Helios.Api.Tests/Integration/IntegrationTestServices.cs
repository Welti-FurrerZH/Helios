using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Helios.Api.Tests.Integration;

/// <summary>
/// Dienste, wie ein Adapter sie im Host vorfindet, aber ohne Datenbank: Protokoll und eine
/// Attrappe für <see cref="ISender"/> (Geschäftskern-Vertrag 1.3, «Tests der Adapter»).
/// </summary>
/// <remarks>
/// Adapter sind <c>internal</c>. Die Tests holen sie deshalb über ihren Port aus dem Container,
/// nachdem <c>AddHeliosIntegration</c> sie eingetragen hat; so prüft jeder Test auch die Registrierung.
/// </remarks>
internal static class IntegrationTestServices
{
    /// <summary>Konfiguration aus den genannten Schlüsseln; ohne Angabe leer.</summary>
    public static IConfiguration Configuration(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(value => new KeyValuePair<string, string?>(value.Key, value.Value)))
            .Build();

    /// <summary>Neue Service-Collection mit Protokoll und der Attrappe <paramref name="sender"/>.</summary>
    public static ServiceCollection WithSender(ISender sender)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(sender);
        return services;
    }

    /// <summary>Baut den Container so streng wie möglich: fehlende Abhängigkeiten fallen sofort auf.</summary>
    public static ServiceProvider Build(IServiceCollection services) =>
        services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
}
