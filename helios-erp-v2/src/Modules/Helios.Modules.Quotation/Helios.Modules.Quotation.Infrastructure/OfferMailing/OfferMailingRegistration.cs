using System.Globalization;
using Helios.Modules.Quotation.Application.OfferMailing;
using Helios.Modules.Quotation.Domain.OfferMailing;
using Helios.Modules.Quotation.Infrastructure.Persistence.OfferMailing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace Helios.Modules.Quotation.Infrastructure.OfferMailing;

/// <summary>
/// Registrierung von Mail und Nachfassen der Offerte (Paket 5). <c>AddQuotationInfrastructure</c>
/// ruft <see cref="AddQuotationOfferMailing"/> auf (eine Zeile in der gemeinsamen <c>DependencyInjection.cs</c>).
/// </summary>
public static class OfferMailingRegistration
{
    /// <summary>
    /// Ausgang, Speichern im Lauf, Planung, Ausführung und Versand des Nachfassens, die Einstellungen
    /// aus <c>Helios:Quotation:Mail</c> und <c>Helios:Quotation:FollowUp</c> und der Hintergrunddienst
    /// <see cref="OfferFollowUpWorker"/>. Er braucht <c>IBackgroundRunner</c> aus dem Host
    /// (<c>AddHeliosBackground</c>).
    /// </summary>
    public static IServiceCollection AddQuotationOfferMailing(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<IOfferFollowUpRepository, OfferFollowUpRepository>();
        services.AddScoped<IOfferMailingTransaction, OfferMailingTransaction>();
        services.AddScoped<OfferFollowUpPlanner>();
        services.AddScoped<OfferFollowUpExecutor>();
        services.AddScoped<OfferFollowUpDispatcher>();

        // Einstellungen: einmal gelesen und geprüft; ein unzulässiger Wert verhindert den Start.
        services.TryAddSingleton(provider => OfferMailingSettingsReader.ReadMail(provider.GetService<IConfiguration>()));
        services.TryAddSingleton(provider => OfferMailingSettingsReader.ReadFollowUp(
            provider.GetService<IConfiguration>(),
            provider.GetService<IHostEnvironment>()?.IsDevelopment() ?? true));

        services.AddHostedService<OfferFollowUpWorker>();
        return services;
    }
}

/// <summary>
/// Liest die Einstellungen von Mail und Nachfassen. Fehlende Schlüssel erhalten die Vorgaben;
/// unzulässige Werte führen zu einer Meldung, die den Schlüssel nennt, nie den Wert.
/// </summary>
public static class OfferMailingSettingsReader
{
    /// <summary>Abschnitt <c>Helios:Quotation:Mail</c>.</summary>
    public static OfferMailSettings ReadMail(IConfiguration? configuration)
    {
        if (configuration is null)
        {
            return OfferMailSettings.Default;
        }

        var section = configuration.GetSection(OfferMailSettings.SectionName);
        return new OfferMailSettings(Flag(section, OfferMailSettings.SectionName, nameof(OfferMailSettings.SendAsClerk)) ?? false);
    }

    /// <summary>
    /// Abschnitt <c>Helios:Quotation:FollowUp</c>. Ohne <c>Enabled</c> läuft der Hintergrunddienst
    /// ausserhalb der Entwicklung und ist in der Entwicklung aus.
    /// </summary>
    /// <param name="configuration">Konfiguration des Hosts; ohne: die Vorgaben.</param>
    /// <param name="isDevelopment">Der Host läuft in der Entwicklung (oder seine Umgebung ist unbekannt).</param>
    /// <exception cref="InvalidOperationException">Ein Wert ist unzulässig.</exception>
    public static OfferFollowUpSettings ReadFollowUp(IConfiguration? configuration, bool isDevelopment)
    {
        var defaults = OfferFollowUpSettings.Default;
        if (configuration is null)
        {
            return defaults with { Enabled = !isDevelopment };
        }

        const string name = OfferFollowUpSettings.SectionName;
        var section = configuration.GetSection(name);
        var settings = new OfferFollowUpSettings
        {
            Enabled = Flag(section, name, nameof(OfferFollowUpSettings.Enabled)) ?? !isDevelopment,
            CreatedAfter = Date(section, name, nameof(OfferFollowUpSettings.CreatedAfter)) ?? defaults.CreatedAfter,
            WindowFrom = Time(section, name, nameof(OfferFollowUpSettings.WindowFrom)) ?? defaults.WindowFrom,
            WindowTo = Time(section, name, nameof(OfferFollowUpSettings.WindowTo)) ?? defaults.WindowTo,
            IntervalMinutes = Number(
                section,
                name,
                nameof(OfferFollowUpSettings.IntervalMinutes),
                OfferFollowUpSettings.MinimumIntervalMinutes,
                OfferFollowUpSettings.MaximumIntervalMinutes) ?? defaults.IntervalMinutes,
            MaxAttempts = Number(section, name, nameof(OfferFollowUpSettings.MaxAttempts), 1, OfferFollowUpSettings.MaximumAttempts) ?? defaults.MaxAttempts,
            AttachPdf = Flag(section, name, nameof(OfferFollowUpSettings.AttachPdf)) ?? defaults.AttachPdf,
            IncludeFlatRateOffers = Flag(section, name, nameof(OfferFollowUpSettings.IncludeFlatRateOffers)) ?? defaults.IncludeFlatRateOffers,
        };

        if (settings.WindowFrom == settings.WindowTo)
        {
            throw Invalid($"{name}:{nameof(OfferFollowUpSettings.WindowFrom)} und {nameof(OfferFollowUpSettings.WindowTo)} dürfen nicht gleich sein (das Versandfenster wäre leer).");
        }

        return settings;
    }

    private static bool? Flag(IConfigurationSection section, string sectionName, string key)
    {
        var value = section[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return bool.TryParse(value.Trim(), out var parsed)
            ? parsed
            : throw Invalid($"{sectionName}:{key} muss true oder false sein.");
    }

    private static int? Number(IConfigurationSection section, string sectionName, string key, int minimum, int maximum)
    {
        var value = section[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed >= minimum && parsed <= maximum
            ? parsed
            : throw Invalid($"{sectionName}:{key} muss eine ganze Zahl von {minimum} bis {maximum} sein.");
    }

    private static DateOnly? Date(IConfigurationSection section, string sectionName, string key)
    {
        var value = section[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return DateOnly.TryParseExact(value.Trim(), ["yyyy-MM-dd", "dd.MM.yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : throw Invalid($"{sectionName}:{key} muss ein Datum der Form JJJJ-MM-TT sein.");
    }

    private static TimeOnly? Time(IConfigurationSection section, string sectionName, string key)
    {
        var value = section[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return TimeOnly.TryParseExact(value.Trim(), ["HH:mm", "H:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed)
            ? parsed
            : throw Invalid($"{sectionName}:{key} muss eine Uhrzeit der Form HH:mm sein.");
    }

    private static InvalidOperationException Invalid(string message) => new(message);
}
