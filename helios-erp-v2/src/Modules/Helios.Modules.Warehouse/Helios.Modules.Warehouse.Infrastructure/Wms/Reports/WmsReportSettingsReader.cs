using System.Globalization;
using Helios.Modules.Warehouse.Application.Wms.Reports;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Helios.Modules.Warehouse.Infrastructure.Wms.Reports;

/// <summary>
/// Liest den Abschnitt <c>Helios:Warehouse:Wms:Desk:Reports</c> (Entwurf «WMS-Masken» 3.4) einmal und prüft ihn:
/// <c>MaxExportRows</c> von 1 bis <see cref="WmsReportSettings.MaxExportRowsLimit"/>, <c>PageSize</c> von 1 bis
/// <see cref="WmsReportSettings.MaxPageSize"/>, <c>ExportCommandTimeoutSeconds</c> von
/// <see cref="WmsReportSettings.MinExportCommandTimeoutSeconds"/> bis <see cref="WmsReportSettings.MaxExportCommandTimeoutSeconds"/>. Fehlende Schlüssel erhalten die Vorgaben; ein unzulässiger Wert verhindert
/// den Start mit einer Meldung, die den Schlüssel nennt, nie den Wert (Muster <c>PortalSettingsReader</c>).
/// </summary>
public static class WmsReportSettingsReader
{
    /// <summary>Liest die Einstellungen; ohne Konfiguration oder ohne Abschnitt die Vorgaben.</summary>
    /// <exception cref="InvalidOperationException">Ein Wert ist unzulässig.</exception>
    public static WmsReportSettings Read(IConfiguration? configuration)
    {
        var defaults = WmsReportSettings.Default;
        if (configuration is null)
        {
            return defaults;
        }

        var section = configuration.GetSection(WmsReportSettings.SectionName);
        return new WmsReportSettings
        {
            MaxExportRows = Number(section, nameof(WmsReportSettings.MaxExportRows), defaults.MaxExportRows, 1, WmsReportSettings.MaxExportRowsLimit),
            PageSize = Number(section, nameof(WmsReportSettings.PageSize), defaults.PageSize, 1, WmsReportSettings.MaxPageSize),
            ExportCommandTimeoutSeconds = Number(
                section,
                nameof(WmsReportSettings.ExportCommandTimeoutSeconds),
                defaults.ExportCommandTimeoutSeconds,
                WmsReportSettings.MinExportCommandTimeoutSeconds,
                WmsReportSettings.MaxExportCommandTimeoutSeconds),
        };
    }

    private static int Number(IConfigurationSection section, string key, int fallback, int min, int max)
    {
        var text = (section[key] ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return fallback;
        }

        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value >= min && value <= max
            ? value
            : throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"{WmsReportSettings.SectionName}:{key} muss eine ganze Zahl von {min} bis {max} sein."));
    }
}

/// <summary>
/// Liest die Einstellungen der Listen beim Start des Hosts (Muster <c>PortalSettingsStartupCheck</c>): ein unzulässiger
/// Wert verhindert den Start selbst, nicht erst die erste Liste.
/// </summary>
internal sealed class WmsReportSettingsStartupCheck(IServiceProvider services) : IHostedService
{
    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">Ein Wert der Einstellungen ist unzulässig.</exception>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _ = services.GetRequiredService<WmsReportSettings>();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
