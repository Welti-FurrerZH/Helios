using Microsoft.Extensions.DependencyInjection;

namespace Helios.Modules.Tablet.Api;

/// <summary>Registrierung der API des Moduls Tablet (Entwurf XOR 8.4; Zeile in <c>Program.cs</c>).</summary>
public static class TabletApi
{
    /// <summary>
    /// Meldet den <see cref="TabletController"/> ausdrücklich als Teil der Anwendung an. So antwortet der
    /// Host auch dann, wenn die beim Bauen erzeugte Liste der Anwendungsteile das Modul noch nicht kennt;
    /// doppelt gefundene Controller zählen nur einmal.
    /// </summary>
    /// <param name="services">Die Dienste des Hosts.</param>
    public static IServiceCollection AddTabletApi(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddControllers().AddApplicationPart(typeof(TabletController).Assembly);
        return services;
    }
}
