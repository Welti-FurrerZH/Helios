using Helios.Shared.Application.Printing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Helios.Shared.Printing;

/// <summary>Anmeldung des Drucks im Dienstverzeichnis.</summary>
public static class PrintingServiceCollectionExtensions
{
    /// <summary>
    /// Registriert <see cref="IPdfRenderer"/> und <see cref="IPdfMerger"/>. <paramref name="fontDirectory"/>: Ordner mit
    /// Schriftdateien für Systeme ohne Windows-Schriften (Einstellung
    /// <c>Helios:Printing:FontDirectory</c>).
    /// </summary>
    /// <remarks>
    /// Unter Windows werden die Systemschriften benutzt; der Ordner kommt dazu und hat Vorrang.
    /// Eine Schrift, die nirgends vorhanden ist, fällt auf die Vorgabe (Arial) zurück.
    /// </remarks>
    public static IServiceCollection AddHeliosPrinting(this IServiceCollection services, string? fontDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton<IPdfRenderer>(_ => new MigraDocPdfRenderer(fontDirectory));
        services.TryAddSingleton<IPdfMerger, PdfMerger>();
        return services;
    }
}
